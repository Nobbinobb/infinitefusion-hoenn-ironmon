using System.Globalization;

namespace Ironmon.Tracker.App.Components.Player;

/// <summary>
/// Locates original game artwork shared by battle items and evolution requirements.
/// </summary>
internal static class ItemArtwork
{
    private const string _spriteFormat = "Graphics/Items/{0}.png";

    /// <summary>
    /// Locates artwork for a stable game item identifier.
    /// </summary>
    /// <param name="id">The carried or required item identifier.</param>
    /// <returns>A relative path, or null when the identifier is missing or malformed.</returns>
    internal static string? SpritePath(string? id)
        => !string.IsNullOrEmpty(id) && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')
            ? string.Format(CultureInfo.InvariantCulture, _spriteFormat, id) : null;
}
