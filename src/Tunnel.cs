using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace LinkTunnel;

internal enum SplitMode { All, Include, Exclude }

internal interface ITunnelSession : IAsyncDisposable
{
    bool Running { get; }
    Task<double> ProbeAsync(CancellationToken token);
    Task<TrafficCounters?> ReadTrafficAsync();
}

internal sealed class Tunnel : ITunnelSession
{
    public const string Version = "1.13.14";
    public const string InterfaceName = "LinkTunnel";
    public static string EnginePath => Path.Combine(AppContext.BaseDirectory, "engine", "sing-box.exe");
    private readonly int port;
    private readonly string password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    private readonly EngineLog? log;
    private readonly HttpClient probeClient;
    private long recentRealityError;
    private Process? process;
    private Process? accelerator;
    private SafeFileHandle? job;
    private CoreTrafficReader? trafficReader;

    private Tunnel(int port, EngineLog? log)
    {
        this.port = port;
        this.log = log;
        var proxy = new WebProxy($"socks5://127.0.0.1:{port}")
        {
            Credentials = new NetworkCredential("probe", password)
        };
        probeClient = new HttpClient(new SocketsHttpHandler
        {
            Proxy = proxy,
            AllowAutoRedirect = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2)
        })
        {
            Timeout = TimeSpan.FromSeconds(5)
        };
    }

    private static int[] ReservePorts(int count)
    {
        var listeners = new List<TcpListener>(count);
        try
        {
            var ports = new int[count];
            for (var i = 0; i < count; i++)
            {
                var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                listeners.Add(listener);
                ports[i] = ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            return ports;
        }
        finally
        {
            foreach (var listener in listeners)
                listener.Stop();
        }
    }

    public bool Running => process is { HasExited: false } && accelerator is not { HasExited: true };

    public static async Task<Tunnel> ConnectAsync(Dictionary<string, object> profile, SplitMode mode, AppTarget[] apps,
        bool useLowLatency, CancellationToken token = default, EngineLog? log = null, string? spiderX = null)
    {
        token.ThrowIfCancellationRequested();
        if (!File.Exists(EnginePath))
            throw new FileNotFoundException(L.F("Extract the entire Hummingbird ZIP, including the {0} engine folder.",
                L.Ltr("sing-box " + Version)));
        var ports = ReservePorts(useLowLatency ? 4 : 2);
        var tunnel = new Tunnel(ports[0], log);
        try
        {
            // Capture Windows' answer before the TUN takes over DNS. Keep the hostname
            // in the outbound so TLS, REALITY and transports still see the original name.
            var addresses = await ResolveServerAsync((string)profile["server"], token);
            token.ThrowIfCancellationRequested();
            tunnel.job = ProcessJob.Create();
            var stats = new TrafficEndpoint(ports[1], Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
            LowLatency? lowLatency = null;
            if (useLowLatency)
            {
                if (!LowLatency.Supports(profile))
                    throw new InvalidOperationException(L.T("Low latency mode requires a VLESS TCP REALITY profile without a Vision flow."));
                if (!File.Exists(LowLatency.EnginePath))
                    throw new FileNotFoundException(L.T("Extract the entire ZIP to use the Xray engine for low latency mode."));
                lowLatency = new LowLatency(ports[2], ports[3]);
                tunnel.accelerator = MakeProcess(LowLatency.EnginePath, ["run", "-c", "stdin:"]);
                await tunnel.StartAsync(tunnel.accelerator, lowLatency.MakeConfig(profile, tunnel.password, spiderX ?? "/"),
                    "Xray", " started", token);
            }
            var patterns = apps.Select(app => app.Pattern).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            async Task StartTunAsync(string interfaceName)
            {
                var config = MakeConfig(profile, mode, patterns, tunnel.port, tunnel.password, addresses,
                    lowLatency, stats, interfaceName);
                tunnel.process = MakeProcess(EnginePath, ["run", "--disable-color", "-c", "stdin"]);
                await tunnel.StartAsync(tunnel.process, config, "sing-box", "sing-box started", token);
            }
            try
            {
                await StartTunAsync(InterfaceName);
            }
            catch (TunSetupException)
            {
                // Startup has exited. A different name gives Wintun a different adapter GUID.
                tunnel.process?.Dispose();
                tunnel.process = null;
                await Task.Delay(500, token);
                try
                {
                    await StartTunAsync($"Hummingbird-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4))}");
                }
                catch (TunSetupException error)
                {
                    throw new InvalidOperationException(
                        L.T("Windows could not start Hummingbird's virtual network adapter after a retry. Restart Windows and try again.") +
                        "\r\n\r\n" + L.Ltr(error.Message), error);
                }
            }
            token.ThrowIfCancellationRequested();
            tunnel.trafficReader = new CoreTrafficReader(stats, subtractRelay: lowLatency is not null);
            return tunnel;
        }
        catch
        {
            await tunnel.DisposeAsync();
            throw;
        }
    }

    internal static string MakeConfig(Dictionary<string, object> profile, SplitMode mode, string[] patterns,
        int port, string password, IPAddress[]? serverAddresses = null, LowLatency? lowLatency = null,
        TrafficEndpoint? traffic = null, string interfaceName = InterfaceName)
    {
        var rules = new List<object>
        {
            new { inbound = "latency", action = "route", outbound = lowLatency is null ? "tunnel" : "accelerated" },
            new { inbound = "system", port = 53, action = "hijack-dns" },
            new { inbound = "system", ip_is_private = true, action = "route", outbound = "direct" },
            new { inbound = "system", network = "icmp", action = "reject" }
        };
        if (mode != SplitMode.All && patterns.Length > 0)
        {
            if (mode == SplitMode.Include && lowLatency is not null)
                rules.Add(new { inbound = "system", process_path_regex = patterns, network = "tcp", action = "route",
                    outbound = "accelerated" });
            rules.Add(new { inbound = "system", process_path_regex = patterns, action = "route",
                outbound = mode == SplitMode.Include ? "tunnel" : "direct" });
        }
        var outbound = new Dictionary<string, object>(profile) { ["domain_resolver"] = "bootstrap" };
        // Use the local/system resolver for bootstrap so server domain resolution still works
        // on networks where 1.1.1.1 is blocked or throttled.
        var dnsServers = new List<object> { new { type = "local", tag = "bootstrap" } };
        if (serverAddresses is { Length: > 0 })
        {
            outbound["domain_resolver"] = "server-addresses";
            dnsServers.Add(new { type = "hosts", tag = "server-addresses",
                predefined = new Dictionary<string, string[]> {
                    [(string)profile["server"]] = serverAddresses.Select(address => address.ToString()).ToArray()
                } });
        }
        // Windows DNS Client can issue queries on behalf of several apps. Use the
        // tunnel for that shared DNS traffic, independently of the per-app data routes.
        dnsServers.Add(new { type = "https", tag = "remote", server = "1.1.1.1", detour = "tunnel",
            tls = new { enabled = true, server_name = "cloudflare-dns.com" } });
        var inbounds = new List<object>
        {
            new { type = "tun", tag = "system", interface_name = interfaceName,
                address = new[] { "172.29.251.1/30", "fd33:8cf4:7c9c::1/126" },
                auto_route = true, strict_route = true, stack = "mixed" },
            new { type = "socks", tag = "latency", listen = "127.0.0.1", listen_port = port,
                users = new[] { new { username = "probe", password } } }
        };
        var outbounds = new List<object> { outbound, new { type = "direct", tag = "direct" } };
        if (lowLatency is not null)
        {
            if (mode != SplitMode.Include)
                rules.Add(new { inbound = "system", network = "tcp", action = "route", outbound = "accelerated" });
            rules.Add(new { inbound = "mux-egress", action = "route", outbound = "server-direct" });
            inbounds.Add(new { type = "socks", tag = "mux-egress", listen = "127.0.0.1", listen_port = lowLatency.EgressPort,
                users = new[] { new { username = "egress", password } } });
            // A dedicated direct outbound is bound to the real interface by sing-box.
            outbounds.Add(new { type = "direct", tag = "server-direct", domain_resolver = outbound["domain_resolver"] });
            outbounds.Add(new { type = "socks", tag = "accelerated", server = "127.0.0.1", server_port = lowLatency.XrayPort,
                username = "mux", password });
        }
        return JsonSerializer.Serialize(new
        {
            log = new { level = "info" },
            experimental = traffic is null ? null : new
            {
                clash_api = new { external_controller = $"127.0.0.1:{traffic.Port}", secret = traffic.Secret }
            },
            dns = new { servers = dnsServers, final = "remote" },
            inbounds,
            outbounds,
            route = new { rules, final = mode == SplitMode.Include ? "direct" : "tunnel",
                auto_detect_interface = true, default_domain_resolver = "remote" }
        });
    }

    internal static async Task<IPAddress[]> ResolveServerAsync(string host, CancellationToken token = default)
    {
        if (IPAddress.TryParse(host, out _))
            return [];
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            return await Dns.GetHostAddressesAsync(host, deadline.Token);
        }
        catch (Exception e) when (!token.IsCancellationRequested && e is (SocketException or OperationCanceledException))
        {
            return [];
        }
    }

    private static Process MakeProcess(string path, string[] args)
    {
        var child = new Process
        {
            StartInfo = new ProcessStartInfo(path)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                WorkingDirectory = Path.GetDirectoryName(path)!
            }
        };
        foreach (var arg in args)
            child.StartInfo.ArgumentList.Add(arg);
        return child;
    }

    private async Task StartAsync(Process child, string config, string name, string startMessage, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string? fatal = null;
        void ReceiveLine(object sender, DataReceivedEventArgs args)
        {
            if (args.Data is not { } line)
                return;
            log?.Append(name, line);
            if (line.Contains("FATAL", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("Failed to start", StringComparison.OrdinalIgnoreCase))
                Interlocked.Exchange(ref fatal, line);
            if (line.Contains("www.google.com:443", StringComparison.OrdinalIgnoreCase) &&
                line.Contains("reality verification failed", StringComparison.OrdinalIgnoreCase))
                Interlocked.Exchange(ref recentRealityError, DateTime.UtcNow.Ticks);
            if (line.Contains(startMessage, StringComparison.OrdinalIgnoreCase))
                ready.TrySetResult();
        }
        child.OutputDataReceived += ReceiveLine;
        child.ErrorDataReceived += ReceiveLine;
        child.Start();
        ProcessJob.Assign(job!, child);
        child.BeginOutputReadLine();
        child.BeginErrorReadLine();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(18));
        try
        {
            await child.StandardInput.WriteAsync(config.AsMemory(), deadline.Token);
            child.StandardInput.Close();
            var exit = child.WaitForExitAsync(deadline.Token);
            await await Task.WhenAny(ready.Task.WaitAsync(deadline.Token), exit);
            token.ThrowIfCancellationRequested();
            if (child.HasExited)
            {
                await child.WaitForExitAsync();
                var error = Volatile.Read(ref fatal);
                if (name == "sing-box" && error is not null &&
                    error.Contains("configure tun interface", StringComparison.OrdinalIgnoreCase))
                    throw new TunSetupException(error);
                throw new InvalidOperationException(error is null
                    ? L.F("{0} exited during startup (code {1}).", L.Ltr(name), L.Number(child.ExitCode))
                    : L.Ltr(error));
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException(L.F("{0} did not start within 18 seconds.", L.Ltr(name)));
        }
    }

    private sealed class TunSetupException(string message) : InvalidOperationException(message);

    public async Task<double> ProbeAsync(CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, "https://www.google.com/generate_204");
        var timer = Stopwatch.StartNew();
        var started = DateTime.UtcNow.Ticks;
        try
        {
            using var response = await probeClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (response.StatusCode != HttpStatusCode.NoContent)
                throw new HttpRequestException($"Google returned HTTP {(int)response.StatusCode}.");
            return timer.Elapsed.TotalMilliseconds;
        }
        catch (HttpRequestException e)
        {
            // Engine output and the socket error arrive on different threads.
            await Task.Delay(150, token);
            if (Interlocked.Read(ref recentRealityError) >= started)
                throw new HttpRequestException("REALITY verification failed", e);
            throw;
        }
    }

    public Task<TrafficCounters?> ReadTrafficAsync() => trafficReader?.ReadAsync() ?? Task.FromResult<TrafficCounters?>(null);

    private static async Task StopProcessAsync(Process? child, TimeSpan gracefulWait)
    {
        if (child is null)
            return;
        try
        {
            if (child.IdOrNull() is { } id && !child.HasExited)
            {
                if (ProcessJob.Interrupt(id))
                {
                    using var deadline = new CancellationTokenSource(gracefulWait);
                    try { await child.WaitForExitAsync(deadline.Token); }
                    catch (OperationCanceledException) { }
                }
                if (!child.HasExited)
                {
                    try { child.Kill(); }
                    catch (InvalidOperationException) when (child.HasExited) { }
                    await child.WaitForExitAsync();
                }
            }
        }
        finally
        {
            child.Dispose();
        }
    }

    public async ValueTask DisposeAsync()
    {
        trafficReader?.Dispose();
        probeClient.Dispose();
        var child = process;
        process = null;
        var mux = accelerator;
        accelerator = null;
        try
        {
            await StopProcessAsync(child, TimeSpan.FromSeconds(4));
        }
        finally
        {
            try
            {
                await StopProcessAsync(mux, TimeSpan.FromSeconds(1.5));
            }
            finally
            {
                job?.Dispose();
                job = null;
            }
        }
    }
}

internal static class ProcessJob
{
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessTime, PerJobTime;
        public uint Flags;
        public nuint MinimumWorkingSet, MaximumWorkingSet;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemory, PeakJobMemory;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle CreateJobObjectW(IntPtr attributes, IntPtr name);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int type, ref ExtendedLimits info, uint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(uint process);
    [DllImport("kernel32.dll")]
    private static extern bool FreeConsole();
    [DllImport("kernel32.dll")]
    private static extern bool SetConsoleCtrlHandler(IntPtr handler, bool add);
    [DllImport("kernel32.dll")]
    private static extern bool GenerateConsoleCtrlEvent(uint eventCode, uint group);

    public static SafeFileHandle Create()
    {
        var handle = CreateJobObjectW(IntPtr.Zero, IntPtr.Zero);
        var limits = new ExtendedLimits { Basic = new BasicLimits { Flags = 0x2000 } };
        if (!handle.IsInvalid && SetInformationJobObject(handle, 9, ref limits, (uint)Marshal.SizeOf<ExtendedLimits>()))
            return handle;
        var error = new Win32Exception(Marshal.GetLastWin32Error());
        handle.Dispose();
        throw error;
    }

    public static void Assign(SafeFileHandle job, Process process)
    {
        if (!AssignProcessToJobObject(job, process.SafeHandle))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public static int? IdOrNull(this Process process)
    {
        try { return process.Id; }
        catch (InvalidOperationException) { return null; }
    }

    public static bool Interrupt(int id)
    {
        if (!AttachConsole((uint)id))
            return false;
        var ignored = false;
        try
        {
            ignored = SetConsoleCtrlHandler(IntPtr.Zero, true);
            return ignored && GenerateConsoleCtrlEvent(0, 0);
        }
        finally
        {
            FreeConsole();
            if (ignored)
            {
                Thread.Sleep(50);
                SetConsoleCtrlHandler(IntPtr.Zero, false);
            }
        }
    }
}
