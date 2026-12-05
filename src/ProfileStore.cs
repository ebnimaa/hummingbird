using System.Security.Cryptography;
using System.Text.Json;

namespace LinkTunnel;

internal sealed record SavedProfile(Guid Id, string Name, string Link, SplitMode Mode = SplitMode.All,
    AppTarget[]? SelectedApps = null, bool LowLatency = false, bool WarpEnabled = false, WarpProfile? Warp = null,
    bool GeminiIpv6Only = true, Guid? SubscriptionId = null, ProtonProfile? Proton = null, bool ProtonEnabled = false);

internal sealed record SavedProfiles(SavedProfile[] Profiles, Guid? SelectedId, SavedSubscription[]? Subscriptions = null)
{
    public static SavedProfiles Empty { get; } = new([], null);
}

internal sealed class ProfileStore(string filePath)
{
    public ProfileStore() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LinkTunnel", "profiles.dat")) { }

    public SavedProfiles Load()
    {
        byte[] encrypted;
        try
        {
            encrypted = File.ReadAllBytes(filePath);
        }
        catch (FileNotFoundException) { return SavedProfiles.Empty; }
        catch (DirectoryNotFoundException) { return SavedProfiles.Empty; }

        var plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
        try
        {
            var saved = JsonSerializer.Deserialize<SavedProfiles>(plain);
            if (saved?.Profiles is null || saved.Profiles.Any(profile => profile is null || profile.Id == Guid.Empty
                || string.IsNullOrWhiteSpace(profile.Name) || string.IsNullOrWhiteSpace(profile.Link)
                || !Enum.IsDefined(profile.Mode) || profile.SelectedApps?.Any(app => app is null
                    || string.IsNullOrWhiteSpace(app.Name) || string.IsNullOrWhiteSpace(app.Pattern)) == true
                || profile.WarpEnabled && profile.Warp is null
                || profile.Warp is { } warp && !warp.HasRequiredFields()
                || profile.ProtonEnabled && (profile.Proton is null || profile.WarpEnabled)
                || profile.Proton is { } proton && (!proton.HasRequiredFields() || string.IsNullOrWhiteSpace(proton.DnsServer)))
                || saved.Profiles.Select(profile => profile.Id).Distinct().Count() != saved.Profiles.Length
                || saved.Subscriptions is { } sources && (sources.Any(source => source is null || source.Id == Guid.Empty
                    || string.IsNullOrWhiteSpace(source.Name) || !Subscriptions.TryUrl(source.Url, out _))
                    || sources.Select(source => source.Id).Distinct().Count() != sources.Length))
                throw new InvalidDataException("The saved profile list is invalid.");
            return saved;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public void Save(SavedProfiles saved)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(saved);
        byte[] encrypted;
        try { encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser); }
        finally { CryptographicOperations.ZeroMemory(plain); }

        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        var temporary = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(encrypted);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, filePath, overwrite: true);
        }
        finally
        {
            // A failed replacement leaves the previous profile file intact.
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static bool IsStorageError(Exception error) =>
        error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or InvalidDataException;
}
