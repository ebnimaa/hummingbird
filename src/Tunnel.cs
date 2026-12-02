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

internal interface IWarpTunnelSession : ITunnelSession
{
    Task<WarpProfile> RegisterWarpAsync(CancellationToken token);
    Task<string> GetWarpExitIpAsync(CancellationToken token);
    Task<bool> IsGeminiAccessibleAsync(CancellationToken token);
}

internal sealed class Tunnel : IWarpTunnelSession, IRouteDiagnostics
{
    public const string Version = "1.13.14";
    public const string InterfaceName = "LinkTunnel";
    public static string EnginePath => Path.Combine(AppContext.BaseDirectory, "engine", "sing-box.exe");
    private readonly int port;
    private readonly int? warpProbePort;
    private readonly string password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    private readonly EngineLog? log;
    private readonly HttpClient probeClient;
    private readonly HttpClient geminiBaseClient;
    private readonly HttpClient? warpProbeClient;
    private long recentRealityError;
    private Process? process;
    private Process? accelerator;
    private SafeFileHandle? job;
    private CoreTrafficReader? trafficReader;

    private Tunnel(int port, int baseProbePort, EngineLog? log, int? warpProbePort)
    {
        this.port = port;
        this.warpProbePort = warpProbePort;
        this.log = log;
        probeClient = CreateProbeClient(port, 5);
        geminiBaseClient = CreateProbeClient(baseProbePort, 8);
        if (warpProbePort is { } probePort)
            warpProbeClient = CreateProbeClient(probePort, 8);
    }

    private HttpClient CreateProbeClient(int localPort, int timeout) =>
        new(new SocketsHttpHandler
        {
            Proxy = new WebProxy($"socks5://127.0.0.1:{localPort}")
            {
                Credentials = new NetworkCredential("probe", password)
            },
            AllowAutoRedirect = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2)
        })
        {
            Timeout = TimeSpan.FromSeconds(timeout)
        };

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
        bool useLowLatency, CancellationToken token = default, EngineLog? log = null, string? spiderX = null,
        WarpProfile? warp = null, bool geminiIpv6Only = true)
    {
        token.ThrowIfCancellationRequested();
        if (!File.Exists(EnginePath))
            throw new FileNotFoundException(L.F("Extract the entire Hummingbird ZIP, including the {0} engine folder.",
                L.Ltr("sing-box " + Version)));
        var requiresXray = Profile.RequiresXray(profile);
        var useXray = requiresXray || useLowLatency;
        var baseProbeIndex = useXray ? 4 : 2;
        var ports = ReservePorts(baseProbeIndex + 1 + (warp is null ? 0 : 1));
        var tunnel = new Tunnel(ports[0], ports[baseProbeIndex], log, warp is null ? null : ports[^1]);
        try
        {
            // Capture Windows' answer before the TUN takes over DNS. Keep the hostname
            // in the outbound so TLS, REALITY and transports still see the original name.
            var addresses = await ResolveServerAsync((string)profile["server"], token);
            token.ThrowIfCancellationRequested();
            tunnel.job = ProcessJob.Create();
            var stats = new TrafficEndpoint(ports[1], Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
            XrayBridge? xray = null;
            if (useXray)
            {
                if (!requiresXray && !XrayBridge.SupportsAcceleration(profile))
                    throw new InvalidOperationException(L.T("Low latency mode requires a VLESS TCP REALITY profile without a Vision flow."));
                if (!File.Exists(XrayBridge.EnginePath))
                    throw new FileNotFoundException(L.T("Extract the entire ZIP to use the bundled Xray engine."));
                xray = new XrayBridge(ports[2], ports[3], FullTunnel: requiresXray);
                tunnel.accelerator = MakeProcess(XrayBridge.EnginePath, ["run", "-c", "stdin:"]);
                await tunnel.StartAsync(tunnel.accelerator, xray.MakeConfig(profile, tunnel.password, spiderX ?? "/"),
                    "Xray", " started", token);
            }
            var patterns = apps.Select(app => app.Pattern).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            async Task StartTunAsync(string interfaceName)
            {
                var config = MakeConfig(profile, mode, patterns, tunnel.port, tunnel.password, addresses,
                    xray, stats, interfaceName, warp, tunnel.warpProbePort, ports[baseProbeIndex], geminiIpv6Only);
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
            tunnel.trafficReader = new CoreTrafficReader(stats, subtractRelay: xray is not null);
            return tunnel;
        }
        catch
        {
            await tunnel.DisposeAsync();
            throw;
        }
    }

    internal static string MakeConfig(Dictionary<string, object> profile, SplitMode mode, string[] patterns,
        int port, string password, IPAddress[]? serverAddresses = null, XrayBridge? xray = null,
        TrafficEndpoint? traffic = null, string interfaceName = InterfaceName, WarpProfile? warp = null,
        int? warpProbePort = null, int? baseProbePort = null, bool geminiIpv6Only = true)
    {
        var fullXray = xray is { FullTunnel: true };
        if (Profile.RequiresXray(profile) != fullXray)
            throw new InvalidOperationException(L.T("This profile requires the bundled Xray engine."));
        var accelerated = xray is { FullTunnel: false };
        var rules = new List<object>
        {
            new { inbound = "latency", action = "route", outbound = accelerated ? "accelerated" : "tunnel" },
            new { inbound = "system", port = 53, action = "hijack-dns" },
            new { inbound = "system", ip_is_private = true, action = "route", outbound = "direct" },
            new { inbound = "system", network = "icmp", action = "reject" }
        };
        if (baseProbePort is > 0)
            rules.Add(new { inbound = "base-probe", action = "route", outbound = "tunnel" });
        if (warp is not null && warpProbePort is > 0)
        {
            rules.Add(geminiIpv6Only
                ? (object)new { inbound = "warp-probe", domain_suffix = WarpProfile.GeminiDomains,
                    action = "resolve", server = "warp-remote", strategy = "ipv6_only" }
                : new { inbound = "warp-probe", domain_suffix = WarpProfile.GeminiDomains, action = "resolve", server = "warp-remote" });
            rules.Add(new { inbound = "warp-probe", action = "route", outbound = "warp" });
        }
        rules.Add(new { inbound = "system", process_name = new[] { "wgcf.exe" }, network = "tcp", action = "route",
            outbound = accelerated ? "accelerated" : "tunnel" });
        var warpDomains = warp?.GetRoutedDomains();
        if (warp is not null && warpDomains is not null)
        {
            rules.Add(new { inbound = "system", process_name = WarpProfile.SpotifyProcesses, action = "route", outbound = "warp" });
            rules.Add(new { inbound = "system", action = "sniff" });
            if (geminiIpv6Only)
                rules.Add(new { inbound = "system", domain_suffix = WarpProfile.GeminiDomains, ip_version = 4, action = "reject" });
            rules.Add(new { inbound = "system", domain_suffix = warpDomains, action = "route", outbound = "warp" });
        }
        else
        {
            rules.Add(new { inbound = "system", port = 443, action = "sniff", sniffer = new[] { "tls", "quic" }, timeout = "100ms" });
        }
        if (mode != SplitMode.All && patterns.Length > 0)
        {
            if (mode == SplitMode.Include && accelerated)
                rules.Add(new { inbound = "system", process_path_regex = patterns, network = "tcp", action = "route",
                    outbound = "accelerated" });
            rules.Add(new { inbound = "system", process_path_regex = patterns, action = "route",
                outbound = mode == SplitMode.Include ? "tunnel" : "direct" });
        }
        var serverResolver = "bootstrap";
        // Use the local/system resolver for bootstrap so server domain resolution still works
        // on networks where 1.1.1.1 is blocked or throttled.
        var dnsServers = new List<object> { new { type = "local", tag = "bootstrap" } };
        if (serverAddresses is { Length: > 0 })
        {
            serverResolver = "server-addresses";
            dnsServers.Add(new { type = "hosts", tag = "server-addresses",
                predefined = new Dictionary<string, string[]> {
                    [(string)profile["server"]] = serverAddresses.Select(address => address.ToString()).ToArray()
                } });
        }
        // Windows DNS Client can issue queries on behalf of several apps. Use the
        // tunnel for that shared DNS traffic, independently of the per-app data routes.
        dnsServers.Add(new { type = "https", tag = "remote", server = "1.1.1.1", detour = "tunnel",
            tls = new { enabled = true, server_name = "cloudflare-dns.com" } });
        var dnsRules = new List<object>();
        if (warp is not null && warpDomains is not null)
        {
            dnsServers.Add(new { type = "https", tag = "warp-remote", server = "1.1.1.1", detour = "warp",
                tls = new { enabled = true, server_name = "cloudflare-dns.com" } });
            dnsRules.Add(new { process_name = WarpProfile.SpotifyProcesses, action = "route", server = "warp-remote" });
            if (geminiIpv6Only)
                dnsRules.Add(new { domain_suffix = WarpProfile.GeminiDomains, action = "route", server = "warp-remote", strategy = "ipv6_only" });
            dnsRules.Add(new { domain_suffix = warpDomains, action = "route", server = "warp-remote" });
        }
        var inbounds = new List<object>
        {
            new { type = "tun", tag = "system", interface_name = interfaceName,
                address = new[] { "172.29.251.1/30", "fd33:8cf4:7c9c::1/126" },
                auto_route = true, strict_route = true, stack = "mixed" },
            new { type = "socks", tag = "latency", listen = "127.0.0.1", listen_port = port,
                users = new[] { new { username = "probe", password } } }
        };
        if (baseProbePort is > 0)
            inbounds.Add(new { type = "socks", tag = "base-probe", listen = "127.0.0.1", listen_port = baseProbePort,
                users = new[] { new { username = "probe", password } } });
        if (warp is not null && warpProbePort is > 0)
        {
            inbounds.Add(new { type = "socks", tag = "warp-probe", listen = "127.0.0.1", listen_port = warpProbePort,
                users = new[] { new { username = "probe", password } } });
        }
        var outbounds = new List<object>();
        if (!fullXray)
            outbounds.Add(new Dictionary<string, object>(profile) { ["domain_resolver"] = serverResolver });
        if (xray is not null)
            outbounds.Add(new { type = "socks", tag = fullXray ? "tunnel" : "accelerated", server = "127.0.0.1",
                server_port = xray.XrayPort, username = "mux", password });
        outbounds.Add(new { type = "direct", tag = "direct" });
        if (xray is not null)
        {
            if (accelerated && mode != SplitMode.Include)
                rules.Add(new { inbound = "system", network = "tcp", action = "route", outbound = "accelerated" });
            rules.Add(new { inbound = "mux-egress", action = "route", outbound = "server-direct" });
            inbounds.Add(new { type = "socks", tag = "mux-egress", listen = "127.0.0.1", listen_port = xray.EgressPort,
                users = new[] { new { username = "egress", password } } });
            // A dedicated direct outbound is bound to the real interface by sing-box.
            outbounds.Add(new { type = "direct", tag = "server-direct", domain_resolver = serverResolver });
        }
        var endpoints = new List<object>();
        if (warp is not null)
        {
            var endpoint = warp.Endpoint;
            var separator = endpoint.LastIndexOf(':');
            var host = endpoint[..separator].Trim('[', ']');
            var endpointPort = int.Parse(endpoint[(separator + 1)..], System.Globalization.CultureInfo.InvariantCulture);
            var peer = new Dictionary<string, object>
            {
                ["address"] = host,
                ["port"] = endpointPort,
                ["public_key"] = warp.PeerPublicKey,
                ["allowed_ips"] = warp.AllowedIPs,
                ["persistent_keepalive_interval"] = warp.Keepalive
            };
            if (warp.Reserved is { Length: 3 })
                peer["reserved"] = warp.Reserved;
            endpoints.Add(new
            {
                type = "wireguard", tag = "warp", system = false, mtu = warp.Mtu,
                address = warp.Addresses, private_key = warp.PrivateKey, peers = new[] { peer }, detour = "tunnel"
            });
        }
        return JsonSerializer.Serialize(new
        {
            log = new { level = "info" },
            experimental = traffic is null ? null : new
            {
                clash_api = new { external_controller = $"127.0.0.1:{traffic.Port}", secret = traffic.Secret }
            },
            dns = new { servers = dnsServers, rules = dnsRules, final = "remote" },
            inbounds,
            outbounds,
            endpoints,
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

    public Task<WarpProfile> RegisterWarpAsync(CancellationToken token)
    {
        if (!Running)
            throw new InvalidOperationException(L.T("Connect to your VPN before registering WARP."));
        return WarpRegistration.RegisterAsync(token);
    }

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

    public async Task<string> GetWarpExitIpAsync(CancellationToken token)
    {
        if (warpProbeClient is null)
            throw new InvalidOperationException(L.T("WARP is not active."));
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://www.cloudflare.com/cdn-cgi/trace");
        HttpResponseMessage response;
        try
        {
            response = await warpProbeClient.SendAsync(request, HttpCompletionOption.ResponseContentRead, token);
        }
        catch (TaskCanceledException e) when (!token.IsCancellationRequested)
        {
            throw new HttpRequestException(L.T("WARP timed out. Make sure your proxy server relays UDP."), e);
        }
        using (response)
        {
            response.EnsureSuccessStatusCode();
            var trace = await response.Content.ReadAsStringAsync(token);
            string? ip = null;
            string? warp = null;
            foreach (var rawLine in trace.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var separator = rawLine.IndexOf('=');
                if (separator <= 0)
                    continue;
                var key = rawLine[..separator];
                var value = rawLine[(separator + 1)..].Trim();
                if (key.Equals("ip", StringComparison.Ordinal))
                    ip = value;
                else if (key.Equals("warp", StringComparison.Ordinal))
                    warp = value;
            }
            if (!string.Equals(warp, "on", StringComparison.Ordinal))
                throw new HttpRequestException(L.T("WARP IP check did not go through WARP."));
            if (ip is null || !IPAddress.TryParse(ip, out _))
                throw new HttpRequestException(L.T("WARP IP check returned an invalid response."));
            return ip;
        }
    }

    public async Task<bool> IsGeminiAccessibleAsync(CancellationToken token)
    {
        if (warpProbeClient is null)
            throw new InvalidOperationException(L.T("WARP is not active."));
        return (await GeminiDiagnostics.ProbeAsync(warpProbeClient, token)).Outcome
            is GeminiOutcome.Response or GeminiOutcome.SignIn;
    }

    public async Task<RouteComparison> CompareGeminiRoutesAsync(CancellationToken token)
    {
        var directThroughProxy = GeminiDiagnostics.ProbeAsync(geminiBaseClient, token);
        var viaWarp = GeminiDiagnostics.ProbeAsync(warpProbeClient, token);
        await Task.WhenAll(directThroughProxy, viaWarp).ConfigureAwait(false);
        return new(await directThroughProxy, await viaWarp);
    }

    public GeminiConnection? ObservedGeminiConnection => trafficReader?.ObservedGeminiConnection;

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
        geminiBaseClient.Dispose();
        warpProbeClient?.Dispose();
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
