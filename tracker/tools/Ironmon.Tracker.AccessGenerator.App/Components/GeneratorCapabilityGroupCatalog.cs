using Ironmon.Tracker.UI.Components;

namespace Ironmon.Tracker.AccessGenerator.App.Components;

/// <summary>
/// Provides the localized presentation groups used by the capability form.
/// </summary>
public static class GeneratorCapabilityGroupCatalog
{
    /// <summary>
    /// Gets every generator capability group in display order.
    /// </summary>
    public static IReadOnlyList<GeneratorCapabilityGroup> All { get; } = Array.AsReadOnly<GeneratorCapabilityGroup>(
    [
        new("Generator.CapabilityGroups.PokemonAvailability",
        (string[])[
            DiagnosticCapabilities.PokemonCurrentPlayer,
            DiagnosticCapabilities.PokemonCurrentEnemies,
            DiagnosticCapabilities.PokemonAllActive
        ], UiIconKind.Crosshair),
        new("Generator.CapabilityGroups.PokemonInformation",
        (string[])[
            DiagnosticCapabilities.PokemonOverview,
            DiagnosticCapabilities.PokemonAbilities,
            DiagnosticCapabilities.PokemonBaseStats,
            DiagnosticCapabilities.PokemonMoveAccess
        ], UiIconKind.Layers),
        new("Generator.CapabilityGroups.EvolutionInformation",
        (string[])[
            DiagnosticCapabilities.EvolutionResults,
            DiagnosticCapabilities.EvolutionCandidates,
            DiagnosticCapabilities.EvolutionGeneratorDetails
        ], UiIconKind.Branch),
        new("Generator.CapabilityGroups.AreaInformation",
        (string[])[
            DiagnosticCapabilities.WorldWildEncounters,
            DiagnosticCapabilities.WorldTrainerParties,
            DiagnosticCapabilities.WorldItems
        ], UiIconKind.Map),
        new("Generator.CapabilityGroups.FusionInformation",
        (string[])[
            DiagnosticCapabilities.FusionPreviewResults,
            DiagnosticCapabilities.FusionMaterialPairs
        ], UiIconKind.Merge),
        new("Generator.CapabilityGroups.RunInformation",
        (string[])[
            DiagnosticCapabilities.RunConfiguration,
            DiagnosticCapabilities.RunSeed,
            DiagnosticCapabilities.RunGeneratorManifests
        ], UiIconKind.Database),
        new("Generator.CapabilityGroups.TrackerDiagnostics",
        (string[])[
            DiagnosticCapabilities.TrackerProtocolHistory,
            DiagnosticCapabilities.TrackerRawState,
            DiagnosticCapabilities.TrackerPersistedKnowledge
        ], UiIconKind.Chart),
        new("Generator.CapabilityGroups.DevelopmentControls",
        (string[])[
            DiagnosticCapabilities.DevelopmentAutoRevive,
            DiagnosticCapabilities.DevelopmentFullHeal,
            DiagnosticCapabilities.DevelopmentLevel,
            DiagnosticCapabilities.DevelopmentChangeAbility,
            DiagnosticCapabilities.DevelopmentChangeMoves,
            DiagnosticCapabilities.DevelopmentGiveItem,
            DiagnosticCapabilities.DevelopmentEvolution,
            DiagnosticCapabilities.DevelopmentSwapPokemon
        ], UiIconKind.Wrench)
    ]);
}
