using Ironmon.Tracker.App.Components.Common.Sprites;
using System.Security.Cryptography;

namespace Ironmon.Tracker.App.Tests.Sprites;

/// <summary>
/// Checks that ordinary and component portraits are credited only for the precise game-confirmed image.
/// </summary>
public sealed class OrdinarySpriteArtistTests
{
    private const string _root = "ironmon-ordinary-credit-tests";
    private const string _creditsPath = "Data/sprites/Sprite_Credits.csv";
    private const string _cache = "Graphics/CustomBattlers/local_sprites/IronmonTracker";
    private const string _local = "Graphics/CustomBattlers/local_sprites/BaseSprites";
    private const string _main = "base-133-0-main.png";
    private const string _alternate = "base-133-0-aa.png";
    private const string _override = "133aa.png";
    private const string _proof = ".credit-sha256";
    private const string _localProof = "local-133aa.png.credit-sha256";
    private const string _credits = "133,Main,main,\n133a,Single,alt,\n133aa,Alternate,alt,\n133.1,Fusion,main,\n";
    private const string _mainArtist = "Main";
    private const string _alternateArtist = "Alternate";
    private const string _generated = "generated";

    /// <summary>
    /// Verifies ordinary artwork, alternate suffixes and installed base overrides using independent proofs.
    /// </summary>
    /// <param name="directory">The tracker cache or local base directory.</param>
    /// <param name="image">The requested sprite filename.</param>
    /// <param name="proof">The corresponding proof in the tracker cache.</param>
    /// <param name="artist">The expected artist for this variant.</param>
    [Theory]
    [InlineData(_cache, _main, _main + _proof, _mainArtist)]
    [InlineData(_cache, _alternate, _alternate + _proof, _alternateArtist)]
    [InlineData(_local, _override, _localProof, _alternateArtist)]
    public void OrdinaryArtRequiresMatchingTileProof(string directory, string image, string proof, string artist)
    {
        string root = Path.Combine(Path.GetTempPath(), _root, Guid.NewGuid().ToString());
        string relative = Path.Combine(directory, image);
        string credit = Path.Combine(root, _cache, proof);
        string path = Path.Combine(root, relative);
        try
        {
            Directory.CreateDirectory(Path.Combine(root, directory));
            Directory.CreateDirectory(Path.Combine(root, _cache));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root, _creditsPath))!);
            File.WriteAllText(Path.Combine(root, _creditsPath), _credits);
            File.WriteAllBytes(path, [1, 2, 3]);
            string source = LocalSpriteLoader.Load(root, relative)!;
            Assert.Null(LocalSpriteArtistLoader.Load(root, relative, source));
            File.WriteAllText(credit, _generated);
            Assert.Null(LocalSpriteArtistLoader.Load(root, relative, source));
            File.WriteAllText(credit, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))));
            Assert.Equal(artist, LocalSpriteArtistLoader.Load(root, relative, source));
            File.WriteAllBytes(path, [3, 2, 1]);
            Assert.Null(LocalSpriteArtistLoader.Load(root, relative, LocalSpriteLoader.Load(root, relative)!));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }
}
