using Ironmon.Tracker.App.Files;

namespace Ironmon.Tracker.App.Seeds;

/// <summary>
/// Saves seeded-run tokens through the native Windows file picker.
/// </summary>
public sealed class SeedTokenFileSaver
{
    /// <summary>
    /// Prompts for a destination and writes one seeded-run token as UTF-8 text.
    /// </summary>
    /// <param name="token">The complete compact seed token.</param>
    /// <param name="seed">The run seed used in the suggested file name.</param>
    /// <returns><see langword="true"/> when a file was saved; otherwise <see langword="false"/> when the picker was cancelled.</returns>
    public async Task<bool> SaveAsync(string token, long seed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        string? path = await TrackerFilePicker.SaveSeedAsync(seed);
        if (path is null)
            return false;

        await File.WriteAllTextAsync(path, token);
        return true;
    }
}
