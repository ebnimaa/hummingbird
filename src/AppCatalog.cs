using Microsoft.Win32;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LinkTunnel;

internal sealed class AppCatalog
{
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private static readonly string[] DiscordChannels = ["Discord", "DiscordCanary", "DiscordPTB"];
    private static readonly string LocalData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string CommonData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    private static readonly Regex VdfPairs = new("""(?m)^[ \t]*"([^"\r\n]+)"[ \t]+"((?:\\.|[^"\\\r\n])*)"[ \t]*(?://[^\r\n]*)?\r?$""");
    private readonly Dictionary<string, AppTarget> targets = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> coveredFolders = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> groupedExecutables = new(StringComparer.OrdinalIgnoreCase);

    public static async Task<AppTarget[]> DiscoverAsync()
    {
        var packages = ReadStoreAppsAsync();
        var catalog = await Task.Run(() =>
        {
            var found = new AppCatalog();
            TryRead(found.ReadGames);
            TryRead(found.ReadDiscord);
            TryRead(found.ReadRegistry);
            return found;
        });
        foreach (var app in await packages)
        {
            if (NormalizePath(app.Location) is not { } location || !IsPrivateInstallFolder(location))
                continue;
            catalog.targets.TryAdd(location, AppTarget.Package(app.Name, location, app.Package, app.Publisher));
            catalog.coveredFolders.Add(location);
        }
        await Task.Run(() =>
        {
            TryRead(catalog.ReadShortcuts);
            TryRead(catalog.ReadRunningApps);
        });
        return catalog.targets.Values.OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(app => app.Kind, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private void ReadDiscord()
    {
        foreach (var name in DiscordChannels)
        {
            var location = Path.Combine(LocalData, name);
            if (!Files(location, "Update.exe").Any() && !Folders(location, "app-*").Any())
                continue;
            AddFolder(name switch { "DiscordCanary" => "Discord Canary", "DiscordPTB" => "Discord PTB", _ => name },
                "App", location);
        }
    }

    private void ReadRegistry()
    {
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var uninstall = root.OpenSubKey(UninstallKey);
            if (uninstall is null)
                continue;
            foreach (var id in uninstall.GetSubKeyNames())
            {
                try
                {
                    using var app = uninstall.OpenSubKey(id);
                    if (app?.GetValue("DisplayName") is not string name || string.IsNullOrWhiteSpace(name)
                        || app.GetValue("SystemComponent") is 1 || app.GetValue("ParentKeyName") is not null)
                        continue;
                    var install = app.GetValue("InstallLocation") as string;
                    var icon = app.GetValue("DisplayIcon") as string;
                    var executable = NormalizePath(IconExecutable(icon));
                    if (NormalizePath(install) is { } folder && AddFolder(name, "App", folder))
                        continue;
                    if (executable is not null && !IsWindowsExecutable(executable))
                        AddExecutable(name, executable);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException) { }
            }
        }
    }

    private void ReadShortcuts()
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null)
            return;
        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            foreach (var folder in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true,
                    MaxRecursionDepth = 5, AttributesToSkip = FileAttributes.ReparsePoint };
                foreach (var link in Files(folder, "*.lnk", options))
                {
                    var name = Path.GetFileNameWithoutExtension(link);
                    if (name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase))
                        continue;
                    object? shortcut = null;
                    try
                    {
                        shortcut = shell.CreateShortcut(link);
                        var path = NormalizePath((string)((dynamic)shortcut!).TargetPath);
                        if (path is not null && !IsWindowsExecutable(path))
                            AddExecutable(name, path);
                    }
                    catch (COMException) { }
                    finally { if (shortcut is not null) Marshal.FinalReleaseComObject(shortcut); }
                }
            }
        }
        finally { Marshal.FinalReleaseComObject((object)shell); }
    }

    private void ReadRunningApps()
    {
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.MainModule?.FileName is not { } file || IsWindowsExecutable(file))
                        continue;
                    var path = NormalizePath(file);
                    if (path is not null)
                        AddExecutable(FileVersionInfo.GetVersionInfo(path).FileDescription ?? process.ProcessName, path);
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException
                    or NotSupportedException or IOException or UnauthorizedAccessException) { }
            }
        }
    }

    private void ReadGames()
    {
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        foreach (var location in new[] { steam?.GetValue("SteamPath") as string,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam") })
        {
            if (NormalizePath(location) is not { } root || !System.IO.Directory.Exists(root))
                continue;
            libraries.Add(root);
            var config = ReadText(Path.Combine(root, "steamapps", "libraryfolders.vdf"));
            foreach (Match item in VdfPairs.Matches(config))
            {
                var key = item.Groups[1].Value;
                if (!key.Equals("path", StringComparison.OrdinalIgnoreCase) && !int.TryParse(key, out _))
                    continue;
                var path = NormalizePath(UnescapeVdf(item.Groups[2].Value));
                if (path is not null)
                    libraries.Add(path);
            }
        }
        foreach (var library in libraries)
            ReadSteamLibrary(library);

        foreach (var file in Files(Path.Combine(CommonData, "Epic", "EpicGamesLauncher", "Data", "Manifests"), "*.item"))
        {
            try
            {
                using var json = JsonDocument.Parse(ReadText(file));
                var item = json.RootElement;
                if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("DisplayName", out var name)
                    && item.TryGetProperty("InstallLocation", out var location)
                    && name.ValueKind == JsonValueKind.String && location.ValueKind == JsonValueKind.String
                    && NormalizePath(location.GetString()) is { } folder
                    && (!item.TryGetProperty("bIsIncompleteInstall", out var incomplete) || incomplete.ValueKind != JsonValueKind.True)
                    && System.IO.Directory.Exists(folder))
                    AddFolder(name.GetString()!, "Epic game", folder);
            }
            catch (JsonException) { }
        }
        foreach (var drive in DriveInfo.GetDrives().Where(drive => drive.DriveType == DriveType.Fixed))
        {
            foreach (var folder in Folders(Path.Combine(drive.RootDirectory.FullName, "XboxGames"), "*"))
            {
                if (System.IO.Directory.Exists(Path.Combine(folder, "Content")))
                    AddFolder(Path.GetFileName(folder), "Xbox game", folder);
            }
        }
    }

    private void ReadSteamLibrary(string library)
    {
        var steamApps = Path.Combine(library, "steamapps");
        var common = Path.Combine(steamApps, "common");
        foreach (var file in Files(steamApps, "appmanifest_*.acf"))
        {
            var manifest = ReadText(file);
            var name = VdfValue(manifest, "name");
            var directory = VdfValue(manifest, "installdir");
            if (string.IsNullOrWhiteSpace(directory) || Path.IsPathRooted(directory))
                continue;
            var location = NormalizePath(Path.Combine(common, directory));
            if (location is not null && IsChildOf(location, common))
                AddFolder(name.Length == 0 ? directory : name, "Steam game", location);
        }
    }

    private bool AddFolder(string name, string kind, string path)
    {
        if (string.IsNullOrWhiteSpace(name) || !IsPrivateInstallFolder(path) || !System.IO.Directory.Exists(path))
            return false;
        var target = AppTarget.Directory(name.Trim(), kind, path);
        if (DiscordChannels.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            && (File.Exists(Path.Combine(path, "Update.exe")) || Folders(path, "app-*").Any()))
        {
            var helperPaths = new[] { Environment.SpecialFolder.CommonProgramFiles, Environment.SpecialFolder.CommonProgramFilesX86 }
                .Select(Environment.GetFolderPath).Where(folder => folder.Length > 0)
                .Select(folder => Path.Combine(folder, "Discord", "Discord", "DiscordSystemHelper.exe"))
                .Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists);
            foreach (var helperPath in helperPaths)
            {
                target = target.WithExecutable(helperPath);
                groupedExecutables.Add(helperPath);
                targets.Remove(helperPath);
            }
        }
        if (!targets.TryAdd(path, target))
            return true;
        coveredFolders.Add(path);
        foreach (var duplicate in targets.Keys.Where(key => !coveredFolders.Contains(key) && IsChildOf(key, path)).ToArray())
            targets.Remove(duplicate);
        return true;
    }

    private void AddExecutable(string name, string path)
    {
        if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(path) || groupedExecutables.Contains(path)
            || coveredFolders.Any(folder => IsChildOf(path, folder)))
            return;
        var folder = Path.GetDirectoryName(path)!;
        var versionRoot = Path.GetFileName(folder).StartsWith("app-", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(folder) : folder;
        if (versionRoot is not null && File.Exists(Path.Combine(versionRoot, "Update.exe"))
            && Folders(versionRoot, "app-*").Any() && AddFolder(name, "App", versionRoot))
            return;
        targets.TryAdd(path, AppTarget.Executable(string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(path) : name.Trim(), path));
    }

    private static bool IsPrivateInstallFolder(string path)
    {
        var parent = Path.GetDirectoryName(path);
        if (parent is null || IsWindowsExecutable(path))
            return false;
        // Reject base folders shared by unrelated programs and user files.
        return !new[] { LocalData, CommonData, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Path.Combine(LocalData, "Programs"), Path.Combine(LocalData, "Packages"), Path.Combine(LocalData, "Microsoft"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        }.Contains(path, StringComparer.OrdinalIgnoreCase)
            && !new[] { "WindowsApps", "XboxGames", "steamapps", "Steam", "Epic Games", "GOG Games", "EA Games", "Games", "Users" }
                .Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsWindowsExecutable(string path) =>
        IsChildOf(path, Environment.GetFolderPath(Environment.SpecialFolder.Windows))
        || path.Equals(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase);

    private static bool IsChildOf(string path, string parent) =>
        parent.Length > 0 && path.StartsWith(Path.TrimEndingDirectorySeparator(parent) + "\\", StringComparison.OrdinalIgnoreCase);

    private static string? NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        var expanded = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')).Replace('/', '\\');
        if (!Path.IsPathFullyQualified(expanded) || expanded.StartsWith(@"\\", StringComparison.Ordinal))
            return null;
        try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(expanded)); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException) { return null; }
    }

    private static string? IconExecutable(string? icon)
    {
        if (string.IsNullOrWhiteSpace(icon))
            return null;
        var value = icon.Trim();
        if (value.StartsWith('"') && value.IndexOf('"', 1) is var end && end > 0)
            return value[1..end];
        var index = value.LastIndexOf(',');
        return index > 0 && int.TryParse(value[(index + 1)..], out _) ? value[..index] : value;
    }

    private static string VdfValue(string text, string field)
    {
        foreach (Match match in VdfPairs.Matches(text))
            if (match.Groups[1].Value.Equals(field, StringComparison.OrdinalIgnoreCase))
                return UnescapeVdf(match.Groups[2].Value);
        return "";
    }

    private static string UnescapeVdf(string value) => Regex.Replace(value, """\\(["\\])""", match => match.Groups[1].Value);

    private static string ReadText(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path) : ""; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    private static string[] Files(string path, string pattern, EnumerationOptions? options = null)
    {
        try { return System.IO.Directory.GetFiles(path, pattern, options ?? new EnumerationOptions { IgnoreInaccessible = true }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return []; }
    }

    private static string[] Folders(string path, string pattern)
    {
        try { return System.IO.Directory.GetDirectories(path, pattern); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    private static void TryRead(Action read)
    {
        try { read(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException
            or System.ComponentModel.Win32Exception or COMException or InvalidOperationException) { }
    }

    private sealed record StoreApp(string Name, string Location, string Package, string Publisher);

    private static async Task<StoreApp[]> ReadStoreAppsAsync()
    {
        const string script = """
            [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
            $names = @{}
            Get-StartApps -ErrorAction SilentlyContinue | ForEach-Object {
                if ($_.AppID -like '*!*') { $names[($_.AppID -split '!', 2)[0]] = $_.Name }
            }
            $apps = @(Get-AppxPackage -PackageTypeFilter Main -ErrorAction SilentlyContinue | ForEach-Object {
                if ($_.InstallLocation -and $names.ContainsKey($_.PackageFamilyName)) {
                    @{ Name = $names[$_.PackageFamilyName]; Location = $_.InstallLocation; Package = $_.Name; Publisher = $_.PublisherId }
                }
            })
            ConvertTo-Json -InputObject $apps -Compress
            """;
        try
        {
            var path = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            using var process = Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8,
                ArgumentList = { "-NoProfile", "-NonInteractive", "-EncodedCommand",
                    Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) }
            });
            if (process is null)
                return [];
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
                var errors = process.StandardError.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                await errors.ConfigureAwait(false);
                return JsonSerializer.Deserialize<StoreApp[]>(await output.ConfigureAwait(false)) ?? [];
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited)
                    process.Kill();
                return [];
            }
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or JsonException or InvalidOperationException)
        {
            return [];
        }
    }
}
