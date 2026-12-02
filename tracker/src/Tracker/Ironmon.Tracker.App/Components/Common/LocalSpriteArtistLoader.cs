using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Ironmon.Tracker.App.Components.Common;

/// <summary>
/// Looks up the artist of a confirmed custom fusion sprite in the game's local credit list.
/// </summary>
internal static partial class LocalSpriteArtistLoader
{
    private const string _creditsPath = "Data/sprites/Sprite_Credits.csv";
    private const string _creditProofSuffix = ".credit-sha256";
    private const string _pngDataPrefix = "data:" + LocalSpriteConstants.PngMediaType + ";" + LocalSpriteConstants.Base64Marker + ",";
    private const string _head = "head";
    private const string _body = "body";
    private const string _variant = "variant";
    private const string _main = "main";
    private const string _generatedArtist = "japeal";
    private const RegexOptions _pathOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>
    /// Matches a directly installed custom fusion sprite.
    /// </summary>
    [GeneratedRegex(@"\AGraphics/CustomBattlers/local_sprites/indexed/(?<head>[1-9][0-9]*)/\k<head>\.(?<body>[1-9][0-9]*)(?<variant>[a-z]*)\.png\z", _pathOptions)]
    private static partial Regex IndexedPath { get; }

    /// <summary>
    /// Matches a custom fusion path in the tracker's rendered sprite cache.
    /// </summary>
    [GeneratedRegex(@"\AGraphics/CustomBattlers/local_sprites/IronmonTracker/custom-(?<head>[1-9][0-9]*)-(?<body>[1-9][0-9]*)-(?<variant>[a-z]+)\.png\z", _pathOptions)]
    private static partial Regex CachedPath { get; }

    /// <summary>
    /// Gets the credit for the exact displayed fusion sprite, including its alternate letter.
    /// </summary>
    /// <param name="gameRoot">The installation containing the displayed image and credit list.</param>
    /// <param name="spritePath">The displayed image's installation path.</param>
    /// <param name="source">The image data displayed in the viewer.</param>
    /// <returns>The credited artist name, or <see langword="null"/> when the image or credit is unverified.</returns>
    internal static string? Load(string? gameRoot, string? spritePath, string source)
    {
        if (gameRoot is null || spritePath is null)
            return null;

        try
        {
            string? path = LocalSpriteLoader.ResolvePath(gameRoot, spritePath);
            if (path is null)
                return null;

            string relative = Path.GetRelativePath(Path.GetFullPath(gameRoot), path).Replace('\\', '/');
            Match sprite = IndexedPath.Match(relative);
            string variant = sprite.Groups[_variant].Value;
            if (!sprite.Success)
            {
                sprite = CachedPath.Match(relative);
                if (!sprite.Success || !IsConfirmedCustomSprite(path, source))
                    return null;

                variant = sprite.Groups[_variant].Value;
                if (variant.Equals(_main, StringComparison.OrdinalIgnoreCase))
                    variant = string.Empty;
            }

            string spriteKey = $"{sprite.Groups[_head].Value}.{sprite.Groups[_body].Value}{variant}";
            return FindArtist(Path.Combine(gameRoot, _creditsPath), spriteKey);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or FormatException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Confirms that the displayed cached image matches the game-written proof for custom art.
    /// </summary>
    /// <param name="path">The cached PNG path.</param>
    /// <param name="source">The displayed PNG data URL.</param>
    /// <returns>Whether the displayed PNG matches the custom render's digest.</returns>
    private static bool IsConfirmedCustomSprite(string path, string source)
    {
        FileInfo proof = new(path + _creditProofSuffix);
        if (!source.StartsWith(_pngDataPrefix, StringComparison.Ordinal) || !proof.Exists || proof.Length != 64)
            return false;

        byte[] image = Convert.FromBase64String(source[_pngDataPrefix.Length..]);
        return File.ReadAllText(proof.FullName).Equals(Convert.ToHexStringLower(SHA256.HashData(image)), StringComparison.Ordinal);
    }

    /// <summary>
    /// Reads the first matching credit row using the same sprite key as the game.
    /// </summary>
    /// <param name="path">The game's installed sprite credit file.</param>
    /// <param name="spriteKey">The exact head, body, and alternate suffix identifying the art.</param>
    /// <returns>The custom artist's credited name when one is present.</returns>
    private static string? FindArtist(string path, string spriteKey)
    {
        foreach (string row in File.ReadLines(path))
        {
            int keyEnd = row.IndexOf(',');
            if (keyEnd < 0 || !row.AsSpan(0, keyEnd).Equals(spriteKey, StringComparison.OrdinalIgnoreCase))
                continue;

            ReadOnlySpan<char> artist = row.AsSpan(keyEnd + 1);
            int artistEnd = artist.IndexOf(',');
            artist = (artistEnd < 0 ? artist : artist[..artistEnd]).Trim();
            return artist.IsEmpty || artist.Equals(_generatedArtist, StringComparison.OrdinalIgnoreCase) ? null : artist.ToString();
        }

        return null;
    }
}
