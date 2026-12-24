namespace Ironmon.Tracker.App.Components.Lookup.Areas;

/// <summary>
/// Identifies a disclosed Pokémon in an encounter row, including a partner awarded on capture.
/// </summary>
/// <remarks>
/// Creates the encounter context used by the inline preview and its Pokémon details link.
/// </remarks>
/// <param name="SpeciesId">The exact species and form identifier.</param>
/// <param name="Name">The displayed species name.</param>
/// <param name="SpritePath">The game-relative sprite path, when available.</param>
/// <param name="MinimumLevel">The lowest possible encounter level.</param>
/// <param name="MaximumLevel">The highest possible encounter level.</param>
/// <param name="Fusion">Whether the species is fused.</param>
/// <param name="Partner">Whether this is the reciprocal partner awarded on capture.</param>
public sealed record AreaEncounterSpecies(string SpeciesId, string Name, string? SpritePath, int MinimumLevel, int MaximumLevel, bool Fusion, bool Partner = false)
{
    /// <summary>
    /// Gets the possible moves and abilities supplied for this particular row and member.
    /// </summary>
    public AreaEncounterBattleSetPayload? BattleSet { get; init; }

    /// <summary>
    /// Extracts the identity of an authored or derived encounter only after the game has disclosed it.
    /// </summary>
    /// <param name="slot">The authored encounter, when present.</param>
    /// <param name="fusion">The derived fusion encounter, when present.</param>
    /// <param name="battleSet">The wild battle set for this row, when supplied by the game.</param>
    /// <returns>The disclosed species, or null for an unknown encounter.</returns>
    internal static AreaEncounterSpecies? From(AreaEncounterEntryPayload? slot, AreaEncounterFusionEntryPayload? fusion, AreaEncounterBattleSetPayload? battleSet)
    {
        if (slot is { DetailsRevealed: true, SpeciesId: { Length: > 0 } slotId })
            return new(slotId, slot.SpeciesName ?? slotId, slot.SpritePath, slot.MinimumLevel, slot.MaximumLevel, slot.IndependentFusion) { BattleSet = battleSet };

        if (fusion is { DetailsRevealed: true, SpeciesId: { Length: > 0 } fusionId })
            return new(fusionId, fusion.SpeciesName ?? fusionId, fusion.SpritePath, fusion.MinimumLevel, fusion.MaximumLevel, true) { BattleSet = battleSet };

        return null;
    }

    /// <summary>
    /// Describes the partner received at this encounter's level when the player keeps the catch.
    /// </summary>
    /// <param name="partner">The authorized reciprocal partner preview.</param>
    /// <param name="battleSet">The granted partner's own moves and abilities for this encounter.</param>
    /// <returns>The partner's identity with the same encounter levels and fusion status.</returns>
    internal AreaEncounterSpecies ForPartner(PokemonRelationSnapshot partner, AreaEncounterBattleSetPayload? battleSet)
        => this with { SpeciesId = partner.SpeciesId, Name = partner.SpeciesName, SpritePath = partner.SpritePath, Partner = true, BattleSet = battleSet };
}
