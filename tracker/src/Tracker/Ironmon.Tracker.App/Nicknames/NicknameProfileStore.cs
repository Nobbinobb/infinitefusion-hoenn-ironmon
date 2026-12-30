using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using Ironmon.Tracker.Protocol.Nicknames;
using Windows.Security.Cryptography.DataProtection;

namespace Ironmon.Tracker.App.Nicknames;

/// <summary>
/// Stores one atomic, Windows user-protected file outside the collection and game saves.
/// </summary>
/// <remarks>
/// Creates a profile store in the tracker's own data directory.
/// </remarks>
/// <param name="storage">Tracker-local storage paths.</param>
internal sealed class NicknameProfileStore(TrackerKnowledgeOptions storage)
{
    internal const string FileName = "nickname-provider.dat";
    private const string LocalUser = "LOCAL=user";
    private readonly string _path = Path.Combine(storage.RootDirectory, FileName);

    /// <summary>
    /// Opens an existing profile without silently discarding an inaccessible pairing.
    /// </summary>
    /// <returns>The saved configuration or a fresh, disabled configuration on first use.</returns>
    internal async Task<NicknameProfile> LoadAsync()
    {
        byte[] ciphertext;
        try
        {
            ciphertext = await File.ReadAllBytesAsync(_path);
        }
        catch (FileNotFoundException)
        {
            return new();
        }

        var plaintext = await new DataProtectionProvider().UnprotectAsync(ciphertext.AsBuffer());
        NicknameProfile profile = JsonSerializer.Deserialize<NicknameProfile>(plaintext.ToArray(), TrackerJson.Options) ?? throw new InvalidDataException();
        if (profile.Key is not { Length: NicknameProtocol.KeySize } || profile.Settings is null || profile.Settings.Replacements.IsDefault || (profile.Port != 0 && !NicknameProvider.IsValidPort(profile.Port)) || (profile.Enabled && profile.Port == 0))
            throw new InvalidDataException();

        return profile;
    }

    /// <summary>
    /// Replaces the profile only after successfully protecting and writing all settings.
    /// </summary>
    /// <param name="profile">The entire updated profile.</param>
    /// <returns>Completion of the atomic file replacement.</returns>
    internal async Task SaveAsync(NicknameProfile profile)
    {
        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(profile, TrackerJson.Options);
        var ciphertext = await new DataProtectionProvider(LocalUser).ProtectAsync(plaintext.AsBuffer());
        string temporary = Path.Combine(Path.GetDirectoryName(_path)!, Path.GetRandomFileName());
        try
        {
            await File.WriteAllBytesAsync(temporary, ciphertext.ToArray());
            File.Move(temporary, _path, true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
