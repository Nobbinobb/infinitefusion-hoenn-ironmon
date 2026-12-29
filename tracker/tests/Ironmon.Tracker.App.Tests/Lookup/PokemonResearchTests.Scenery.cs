using Ironmon.Tracker.App.Components.Common.Sprites;
using Ironmon.Tracker.App.Components.Lookup;
using Ironmon.Tracker.Protocol.Lookup;

namespace Ironmon.Tracker.App.Tests.Lookup;

/// <summary>
/// Verifies scenery selection for enlarged sprites opened from related Pokémon.
/// </summary>
public sealed partial class PokemonResearchTests
{
    private const string _steelixId = "STEELIX:0";
    private const string _steelGroundAnchor = "data-scene=\"ground-steel\"";
    private const string _grassGroundAnchor = "data-scene=\"grass-ground\"";

    /// <summary>
    /// Checks that a disclosed relation with no type payload opens the scene for its actual identity.
    /// </summary>
    /// <param name="id">The disclosed species or fusion identifier with its form suffix.</param>
    /// <param name="source">The two-type landscape expected in the enlarged viewer.</param>
    /// <param name="guide">The corresponding sprite placement key on the scene frame.</param>
    /// <returns>Completion after the shared viewer has displayed the selected relation.</returns>
    [Theory]
    [Trait(TrackerTestCategories.Category, TrackerTestCategories.GameCatalog)]
    [InlineData(_steelixId, _steelGroundScene, _steelGroundAnchor)]
    [InlineData(_oddlixId, _grassGroundScene, _grassGroundAnchor)]
    public async Task EnlargedRelationUsesItsOwnSceneAndAnchor(string id, string source, string guide)
    {
        DirectoryInfo root = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(root.FullName, _lookupSpritePath), [1, 2, 3]);
            PokemonSprite? portrait = null;
            await RenderAsync<PokemonRelationButton>(new()
            {
                [nameof(PokemonRelationButton.GameRoot)] = root.FullName,
                [nameof(PokemonRelationButton.Relation)] = new PokemonRelationSnapshot
                {
                    SpeciesId = id, SpeciesName = id, Label = _partnerLabel, SpritePath = _lookupSpritePath
                }
            }, false, async (_, html) =>
            {
                Assert.NotNull(portrait);
                await InvokeAsync(portrait, _openSpriteDialog);
                Assert.Contains(source, html());
                Assert.Contains(guide, html());
            }, created: component => portrait ??= component as PokemonSprite);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
