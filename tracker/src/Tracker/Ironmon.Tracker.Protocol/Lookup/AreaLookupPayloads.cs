using Ironmon.Tracker.Protocol.Pokemon;

namespace Ironmon.Tracker.Protocol.Lookup;

/// <summary>
/// Identifies the content category requested from an area group.
/// </summary>
public enum AreaContentCategory
{
    /// <summary>
    /// Trainer battles in the area.
    /// </summary>
    Trainer = 0,

    /// <summary>
    /// Authored wild encounter slots and derived fusion possibilities in the area.
    /// </summary>
    Encounter = 1,

    /// <summary>
    /// Visible and hidden ground pickups in the area.
    /// </summary>
    Item = 2
}

/// <summary>
/// Requests compact area summaries for the active or one completed run.
/// </summary>
public sealed class AreaLookupSummaryRequestPayload
{
    /// <summary>
    /// Initializes an empty area-summary request for protocol serialization.
    /// </summary>
    public AreaLookupSummaryRequestPayload()
    {
    }

    /// <summary>
    /// Gets or initializes the completed-run recipe, or null for the active run.
    /// </summary>
    public CompletedRunRecipePayload? Recipe { get; init; }

    /// <summary>
    /// Gets or initializes the selected content category.
    /// </summary>
    public AreaContentCategory Category { get; init; }
}

/// <summary>
/// Returns compact progress and total counts for every public area.
/// </summary>
public sealed class AreaLookupSummaryResponsePayload
{
    /// <summary>
    /// Initializes an empty area-summary response for protocol serialization.
    /// </summary>
    public AreaLookupSummaryResponsePayload()
    {
    }

    /// <summary>
    /// Gets or initializes the active encounter mode used to count possibilities, or null for archives.
    /// </summary>
    public bool? OverworldEncounters { get; init; }

    /// <summary>
    /// Gets or initializes the catalog schema version.
    /// </summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>
    /// Gets or initializes the run's progress revision.
    /// </summary>
    public long Revision { get; init; }

    /// <summary>
    /// Gets or initializes the public area summaries.
    /// </summary>
    public IReadOnlyList<AreaSummaryPayload> Areas { get; init; } = [];
}

/// <summary>
/// Describes compact totals and completion counts for one area.
/// </summary>
public sealed class AreaSummaryPayload
{
    /// <summary>
    /// Initializes an empty area summary for protocol serialization.
    /// </summary>
    public AreaSummaryPayload()
    {
    }

    /// <summary>
    /// Gets or initializes the stable logical area identifier.
    /// </summary>
    public required string AreaId { get; init; }

    /// <summary>
    /// Gets or initializes the display name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets or initializes the physical map identifiers grouped into the area.
    /// </summary>
    public IReadOnlyList<int> MapIds { get; init; } = [];

    /// <summary>
    /// Gets or initializes the number of trainer entries.
    /// </summary>
    public int TrainerTotal { get; init; }

    /// <summary>
    /// Gets or initializes the number of defeated trainer entries.
    /// </summary>
    public int TrainerDefeated { get; init; }

    /// <summary>
    /// Gets or initializes the number of authored slots and eligible derived fusion possibilities.
    /// </summary>
    public int EncounterTotal { get; init; }

    /// <summary>
    /// Gets or initializes the authored slot total, including independent fusion slots, or null for older peers.
    /// </summary>
    public int? EncounterSlotTotal { get; init; }

    /// <summary>
    /// Gets or initializes the same- and cross-environment chance-fusion total, or null for older peers.
    /// </summary>
    public int? EncounterFusionTotal { get; init; }

    /// <summary>
    /// Gets or initializes the tracker-owned number of encountered authored slots.
    /// </summary>
    public int EncounterSlotsEncountered { get; init; }

    /// <summary>
    /// Gets or initializes the tracker-owned number of encountered chance fusions in the displayed encounter mode.
    /// </summary>
    public int EncounterFusionsEncountered { get; init; }

    /// <summary>
    /// Gets or initializes the number of encountered authored slots and exact derived combinations.
    /// </summary>
    public int Encountered { get; init; }

    /// <summary>
    /// Gets or initializes the number of ground pickups.
    /// </summary>
    public int ItemTotal { get; init; }

    /// <summary>
    /// Gets or initializes the number of collected pickups.
    /// </summary>
    public int ItemsCollected { get; init; }
}

/// <summary>
/// Requests one category's lazily loaded entries for an area.
/// </summary>
public sealed class AreaLookupDetailRequestPayload
{
    /// <summary>
    /// Initializes an empty area-detail request for protocol serialization.
    /// </summary>
    public AreaLookupDetailRequestPayload()
    {
    }

    /// <summary>
    /// Gets or initializes whether the tracker can assemble fusion rows from game-owned descriptors using an already prepared name context.
    /// </summary>
    public bool UseNativeFusionPageAssembly { get; init; }

    /// <summary>
    /// Gets or initializes the retained game-page token to confirm before resolving its disclosed fusion sprites, or null for an initial request.
    /// </summary>
    public string? FusionPageToken { get; init; }

    /// <summary>
    /// Gets or initializes the token identifying the fusion-name context already held by the tracker, or null when assembly is not requested.
    /// </summary>
    public string? FusionNameContextToken { get; init; }

    /// <summary>
    /// Gets or initializes whether the tracker can resolve requested fusion pairs using its shared native worker.
    /// </summary>
    public bool UseNativeFusionMapping { get; init; }

    /// <summary>
    /// Gets or initializes the native results for the previously requested, disclosed material pairs.
    /// </summary>
    public IReadOnlyList<AreaFusionResultPayload> FusionResults { get; init; } = [];

    /// <summary>
    /// Gets or initializes the stable logical area identifier.
    /// </summary>
    public required string AreaId { get; init; }

    /// <summary>
    /// Gets or initializes the requested content category.
    /// </summary>
    public AreaContentCategory Category { get; init; }

    /// <summary>
    /// Gets or initializes the completed-run recipe, or null for the active run.
    /// </summary>
    public CompletedRunRecipePayload? Recipe { get; init; }

    /// <summary>
    /// Gets or initializes the tracker-owned discovery keys for the requested area and category.
    /// </summary>
    public IReadOnlyList<string> DiscoveryKeys { get; init; } = [];

    /// <summary>
    /// Gets or initializes abilities observed for each species and form in the requested active run.
    /// </summary>
    public IReadOnlyDictionary<string, string[]> ObservedAbilityIds { get; init; } = new Dictionary<string, string[]>();

    /// <summary>
    /// Gets or initializes missing sprites to recreate for recorded entries disclosed on this archived page.
    /// </summary>
    public IReadOnlyList<AreaRecordedSpritePayload> MissingRecordedSprites { get; init; } = [];

    /// <summary>
    /// Gets or initializes the encounter environment requested for paging, or null to request the environment index.
    /// </summary>
    public string? EncounterEnvironment { get; init; }

    /// <summary>
    /// Gets or initializes the zero-based encounter-entry offset.
    /// </summary>
    public int Offset { get; init; }

    /// <summary>
    /// Gets or initializes the maximum number of encounter entries to return.
    /// </summary>
    public int Limit { get; init; } = TrackerProtocol.AreaLookupPageSize;
}

/// <summary>
/// Identifies the exact recorded sprite cache file to recreate for an archived species.
/// </summary>
public sealed class AreaRecordedSpritePayload
{
    /// <summary>
    /// Initializes an empty recorded sprite hint for protocol serialization.
    /// </summary>
    public AreaRecordedSpritePayload()
    {
    }

    /// <summary>
    /// Gets or initializes the recorded trainer or encounter entry disclosed on the requested archived page.
    /// </summary>
    public required string EntryId { get; init; }

    /// <summary>
    /// Gets or initializes the recorded species and form identifier.
    /// </summary>
    public required string SpeciesId { get; init; }

    /// <summary>
    /// Gets or initializes the game-relative cache path containing the recorded sprite variant.
    /// </summary>
    public required string SpritePath { get; init; }
}

/// <summary>
/// Returns one lazily loaded category for an area.
/// </summary>
public sealed class AreaLookupDetailResponsePayload
{
    /// <summary>
    /// Initializes an empty area-detail response for protocol serialization.
    /// </summary>
    public AreaLookupDetailResponsePayload()
    {
    }

    /// <summary>
    /// Gets or initializes the retained game-page token for descriptor assembly and engine sprite confirmation, or null when descriptor assembly is not used.
    /// </summary>
    public string? FusionPageToken { get; init; }

    /// <summary>
    /// Gets or initializes the exact fusion-name context token required by the descriptor page and its sprite confirmation.
    /// </summary>
    public string? FusionNameContextToken { get; init; }

    /// <summary>
    /// Gets or initializes the ordered game-authorized facts used to assemble derived fusion rows.
    /// </summary>
    public IReadOnlyList<AreaEncounterFusionDescriptorPayload> FusionDescriptors { get; init; } = [];

    /// <summary>
    /// Gets or initializes engine-confirmed sprite paths for each distinct disclosed fusion assignment on the retained page.
    /// </summary>
    public IReadOnlyList<AreaFusionPresentationPayload> FusionPresentations { get; init; } = [];

    /// <summary>
    /// Gets or initializes the actual active encounter mode used for this response, or null for historical recipes.
    /// </summary>
    public bool? OverworldEncounters { get; init; }

    /// <summary>
    /// Gets or initializes the disclosed material pairs needed to finish this page using native mapping.
    /// </summary>
    public IReadOnlyList<FusionMaterialAssignmentPayload> RequiredFusionMaterials { get; init; } = [];

    /// <summary>
    /// Gets or initializes whether encounter fusion preparation is still running and this page must be requested again.
    /// </summary>
    public bool Pending { get; init; }

    /// <summary>
    /// Gets or initializes the stable logical area identifier.
    /// </summary>
    public required string AreaId { get; init; }

    /// <summary>
    /// Gets or initializes the display name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets or initializes the returned category.
    /// </summary>
    public AreaContentCategory Category { get; init; }

    /// <summary>
    /// Gets or initializes the progress revision represented by the response.
    /// </summary>
    public long Revision { get; init; }

    /// <summary>
    /// Gets or initializes the zero-based entry offset represented by the response.
    /// </summary>
    public int Offset { get; init; }

    /// <summary>
    /// Gets or initializes the maximum requested page size.
    /// </summary>
    public int Limit { get; init; } = TrackerProtocol.AreaLookupPageSize;

    /// <summary>
    /// Gets or initializes the total number of entries in the selected category.
    /// </summary>
    public int TotalCount { get; init; }

    /// <summary>
    /// Gets or initializes the encounter environment represented by this page, or null for the environment index.
    /// </summary>
    public string? EncounterEnvironment { get; init; }

    /// <summary>
    /// Gets or initializes the encounter environments available in the selected area.
    /// </summary>
    public IReadOnlyList<AreaEncounterEnvironmentPayload> EncounterEnvironments { get; init; } = [];

    /// <summary>
    /// Gets or initializes trainer entries when the trainer category was requested.
    /// </summary>
    public IReadOnlyList<AreaTrainerEntryPayload> Trainers { get; init; } = [];

    /// <summary>
    /// Gets or initializes encounter entries when the encounter category was requested.
    /// </summary>
    public IReadOnlyList<AreaEncounterEntryPayload> Encounters { get; init; } = [];

    /// <summary>
    /// Gets or initializes possible fusions derived from two normal encounter slots.
    /// </summary>
    public IReadOnlyList<AreaEncounterFusionEntryPayload> EncounterFusions { get; init; } = [];

    /// <summary>
    /// Gets or initializes the disclosed combat partner for each catchable species on this page.
    /// </summary>
    public IReadOnlyDictionary<string, PokemonRelationSnapshot> CatchPartners { get; init; } = new Dictionary<string, PokemonRelationSnapshot>();

    /// <summary>
    /// Gets or initializes the generated battle possibilities for disclosed wild rows, keyed by encounter entry identifier.
    /// </summary>
    public IReadOnlyDictionary<string, AreaEncounterBattleSetsPayload> EncounterBattleSets { get; init; } = new Dictionary<string, AreaEncounterBattleSetsPayload>();

    /// <summary>
    /// Gets or initializes item entries when the item category was requested.
    /// </summary>
    public IReadOnlyList<AreaItemEntryPayload> Items { get; init; } = [];
}

/// <summary>
/// Describes the possible battle sets for a disclosed encounter and its disclosed catch partner.
/// </summary>
public sealed class AreaEncounterBattleSetsPayload
{
    /// <summary>
    /// Gets or initializes the possibilities for the wild species at this encounter's levels.
    /// </summary>
    public required AreaEncounterBattleSetPayload Wild { get; init; }

    /// <summary>
    /// Gets or initializes the possibilities for the catch partner, or null when the partner is undisclosed or absent.
    /// </summary>
    public AreaEncounterBattleSetPayload? Partner { get; init; }
}

/// <summary>
/// Describes the generated moves and abilities one species can receive in an encounter's level range.
/// </summary>
public sealed class AreaEncounterBattleSetPayload
{
    /// <summary>
    /// Gets or initializes the distinct moves that occur in at least one starting moveset in the level range.
    /// </summary>
    public IReadOnlyList<ObservedMoveSnapshot> Moves { get; init; } = [];

    /// <summary>
    /// Gets or initializes the starting movesets grouped by the exact encounter levels that can produce them.
    /// </summary>
    public IReadOnlyList<AreaEncounterMoveSetPayload> MoveSets { get; init; } = [];

    /// <summary>
    /// Gets or initializes the possible abilities whose identities the player can see.
    /// </summary>
    public IReadOnlyList<AbilitySnapshot> Abilities { get; init; } = [];

    /// <summary>
    /// Gets or initializes the number of additional possible abilities whose names are still undiscovered.
    /// </summary>
    public int UnrevealedAbilityCount { get; init; }

    /// <summary>
    /// Gets or initializes the identifiers of abilities available exclusively in hidden slots.
    /// </summary>
    public IReadOnlyList<string> HiddenAbilityIds { get; init; } = [];
}

/// <summary>
/// Describes one possible starting moveset at its displayed battle levels.
/// </summary>
public sealed class AreaEncounterMoveSetPayload
{
    /// <summary>
    /// Gets or initializes the attainable battle levels that share this starting moveset.
    /// </summary>
    public IReadOnlyList<int> Levels { get; init; } = [];

    /// <summary>
    /// Gets or initializes up to four identifiers from the encounter's move list in battle slot order.
    /// </summary>
    public IReadOnlyList<string> MoveIds { get; init; } = [];
}

/// <summary>
/// Supplies one derived encounter's ordered source facts and disclosure state, with material identities only when authorized.
/// </summary>
public sealed class AreaEncounterFusionDescriptorPayload
{
    /// <summary>
    /// Initializes an empty descriptor for protocol serialization.
    /// </summary>
    public AreaEncounterFusionDescriptorPayload()
    {
    }

    /// <summary>
    /// Gets or initializes the map containing both authored sources.
    /// </summary>
    public int MapId { get; init; }

    /// <summary>
    /// Gets or initializes the fusion origin mechanic.
    /// </summary>
    public required string Origin { get; init; }

    /// <summary>
    /// Gets or initializes the primary encounter environment.
    /// </summary>
    public required string Environment { get; init; }

    /// <summary>
    /// Gets or initializes the first authored table's version.
    /// </summary>
    public int FirstVersion { get; init; }

    /// <summary>
    /// Gets or initializes the first encounter method.
    /// </summary>
    public required string FirstEncounterType { get; init; }

    /// <summary>
    /// Gets or initializes the first one-based authored slot.
    /// </summary>
    public int FirstSlot { get; init; }

    /// <summary>
    /// Gets or initializes the second authored table's version.
    /// </summary>
    public int SecondVersion { get; init; }

    /// <summary>
    /// Gets or initializes the second encounter method.
    /// </summary>
    public required string SecondEncounterType { get; init; }

    /// <summary>
    /// Gets or initializes the second one-based authored slot.
    /// </summary>
    public int SecondSlot { get; init; }

    /// <summary>
    /// Gets or initializes whether the generated identity may be displayed.
    /// </summary>
    public bool DetailsRevealed { get; init; }

    /// <summary>
    /// Gets or initializes whether this exact possibility was encountered.
    /// </summary>
    public bool Encountered { get; init; }

    /// <summary>
    /// Gets or initializes the engine's scaled minimum resulting level derived from the source slots.
    /// </summary>
    public int MinimumLevel { get; init; }

    /// <summary>
    /// Gets or initializes the engine's scaled maximum resulting level derived from the source slots.
    /// </summary>
    public int MaximumLevel { get; init; }

    /// <summary>
    /// Gets or initializes the engine's fusion roll percentage for these source slots.
    /// </summary>
    public double FusionChancePercent { get; init; }

    /// <summary>
    /// Gets or initializes the ordered material pair when the result is disclosed, or null for a hidden result.
    /// </summary>
    public FusionMaterialAssignmentPayload? Materials { get; init; }
}

/// <summary>
/// Returns the engine-selected sprite path for one authorized ordered material pair and its confirmed fusion result.
/// </summary>
public sealed class AreaFusionPresentationPayload
{
    /// <summary>
    /// Initializes an empty presentation for protocol serialization.
    /// </summary>
    public AreaFusionPresentationPayload()
    {
    }

    /// <summary>
    /// Gets or initializes the authorized normal body material.
    /// </summary>
    public int BodyId { get; init; }

    /// <summary>
    /// Gets or initializes the authorized normal head material.
    /// </summary>
    public int HeadId { get; init; }

    /// <summary>
    /// Gets or initializes the deterministic fusion result confirmed by the engine.
    /// </summary>
    public int SpeciesNumber { get; init; }

    /// <summary>
    /// Gets or initializes the selected game-relative sprite path, or null when the engine has no available sprite.
    /// </summary>
    public string? SpritePath { get; init; }
}

/// <summary>
/// Carries one ordered material pair's deterministic native fusion result.
/// </summary>
public sealed class AreaFusionResultPayload
{
    /// <summary>
    /// Initializes an empty result for protocol serialization.
    /// </summary>
    public AreaFusionResultPayload()
    {
    }

    /// <summary>
    /// Gets or initializes the normal Body material identifier.
    /// </summary>
    public int BodyId { get; init; }

    /// <summary>
    /// Gets or initializes the normal Head material identifier.
    /// </summary>
    public int HeadId { get; init; }

    /// <summary>
    /// Gets or initializes the generated custom fusion's numeric identifier.
    /// </summary>
    public int SpeciesNumber { get; init; }
}

/// <summary>
/// Describes one trainer battle and its disclosure state.
/// </summary>
public sealed class AreaTrainerEntryPayload
{
    /// <summary>
    /// Initializes an empty trainer entry for protocol serialization.
    /// </summary>
    public AreaTrainerEntryPayload()
    {
    }

    /// <summary>
    /// Gets or initializes the stable entry identifier.
    /// </summary>
    public required string EntryId { get; init; }

    /// <summary>
    /// Gets or initializes the physical map identifier.
    /// </summary>
    public int MapId { get; init; }

    /// <summary>
    /// Gets or initializes the trainer class display name.
    /// </summary>
    public required string TrainerType { get; init; }

    /// <summary>
    /// Gets or initializes the trainer name.
    /// </summary>
    public required string TrainerName { get; init; }

    /// <summary>
    /// Gets or initializes the number of Pokemon in the party.
    /// </summary>
    public int PartySize { get; init; }

    /// <summary>
    /// Gets or initializes whether the trainer was defeated.
    /// </summary>
    public bool Defeated { get; init; }

    /// <summary>
    /// Gets or initializes whether generated party identities are disclosed.
    /// </summary>
    public bool DetailsRevealed { get; init; }

    /// <summary>
    /// Gets or initializes the disclosed generated party.
    /// </summary>
    public IReadOnlyList<AreaTrainerPokemonPayload> Party { get; init; } = [];
}

/// <summary>
/// Describes one disclosed generated trainer Pokemon.
/// </summary>
public sealed class AreaTrainerPokemonPayload
{
    /// <summary>
    /// Initializes an empty trainer Pokemon for protocol serialization.
    /// </summary>
    public AreaTrainerPokemonPayload()
    {
    }

    /// <summary>
    /// Gets or initializes the one-based party slot.
    /// </summary>
    public int Slot { get; init; }

    /// <summary>
    /// Gets or initializes the generated species identifier.
    /// </summary>
    public required string SpeciesId { get; init; }

    /// <summary>
    /// Gets or initializes the generated species name.
    /// </summary>
    public required string SpeciesName { get; init; }

    /// <summary>
    /// Gets or initializes the Pokemon level.
    /// </summary>
    public int Level { get; init; }

    /// <summary>
    /// Gets or initializes the game-relative local sprite path.
    /// </summary>
    public string? SpritePath { get; init; }

    /// <summary>
    /// Gets or initializes whether the response authorizes this member's ability candidates.
    /// </summary>
    public bool AbilitiesRevealed { get; init; }

    /// <summary>
    /// Gets or initializes whether the response authorizes this member's battle moves.
    /// </summary>
    public bool MovesRevealed { get; init; }

    /// <summary>
    /// Gets or initializes the possible battle abilities, with one entry for a fixed selection.
    /// </summary>
    public IReadOnlyList<AbilitySnapshot> Abilities { get; init; } = [];

    /// <summary>
    /// Gets or initializes the reconstructed equipped moves in battle-slot order.
    /// </summary>
    public IReadOnlyList<AreaTrainerMovePayload> Moves { get; init; } = [];
}

/// <summary>
/// Describes one reconstructed trainer move without current-battle state.
/// </summary>
public sealed class AreaTrainerMovePayload
{
    /// <summary>
    /// Initializes an empty trainer move for protocol serialization.
    /// </summary>
    public AreaTrainerMovePayload()
    {
    }

    /// <summary>
    /// Gets or initializes the stable move identifier.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets or initializes the localized move name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets or initializes the stable type identifier used by the tracker palette.
    /// </summary>
    public required string Type { get; init; }

    /// <summary>
    /// Gets or initializes the physical, special, or status category.
    /// </summary>
    public MoveCategory Category { get; init; }

    /// <summary>
    /// Gets or initializes the localized move effect text.
    /// </summary>
    public string Description { get; init; } = string.Empty;
}

/// <summary>
/// Describes one authored encounter slot and its disclosure state.
/// </summary>
public sealed class AreaEncounterEntryPayload
{
    /// <summary>
    /// Initializes an empty encounter entry for protocol serialization.
    /// </summary>
    public AreaEncounterEntryPayload()
    {
    }

    /// <summary>
    /// Gets or initializes the stable entry identifier.
    /// </summary>
    public required string EntryId { get; init; }

    /// <summary>
    /// Gets or initializes the physical map identifier.
    /// </summary>
    public int MapId { get; init; }

    /// <summary>
    /// Gets or initializes the encounter data version.
    /// </summary>
    public int Version { get; init; }

    /// <summary>
    /// Gets or initializes the encounter method or condition.
    /// </summary>
    public required string EncounterType { get; init; }

    /// <summary>
    /// Gets or initializes the broad encounter environment.
    /// </summary>
    public string Environment { get; init; } = "special";

    /// <summary>
    /// Gets or initializes the one-based authored slot.
    /// </summary>
    public int Slot { get; init; }

    /// <summary>
    /// Gets or initializes the slot's probability within its encounter table.
    /// </summary>
    public double ProbabilityPercent { get; init; }

    /// <summary>
    /// Gets or initializes the minimum encounter level.
    /// </summary>
    public int MinimumLevel { get; init; }

    /// <summary>
    /// Gets or initializes the maximum encounter level.
    /// </summary>
    public int MaximumLevel { get; init; }

    /// <summary>
    /// Gets or initializes whether this authored slot entered battle.
    /// </summary>
    public bool Encountered { get; init; }

    /// <summary>
    /// Gets or initializes whether generated species identity is disclosed.
    /// </summary>
    public bool DetailsRevealed { get; init; }

    /// <summary>
    /// Gets or initializes the generated species identifier when disclosed.
    /// </summary>
    public string? SpeciesId { get; init; }

    /// <summary>
    /// Gets or initializes the generated species name when disclosed.
    /// </summary>
    public string? SpeciesName { get; init; }

    /// <summary>
    /// Gets or initializes the game-relative sprite path when disclosed.
    /// </summary>
    public string? SpritePath { get; init; }

    /// <summary>
    /// Gets or initializes whether a fused result belongs independently to this authored slot.
    /// </summary>
    public bool IndependentFusion { get; init; }
}

/// <summary>
/// Describes one independently paged encounter environment in an area.
/// </summary>
public sealed class AreaEncounterEnvironmentPayload
{
    /// <summary>
    /// Initializes an empty encounter environment for protocol serialization.
    /// </summary>
    public AreaEncounterEnvironmentPayload()
    {
    }

    /// <summary>
    /// Gets the number of authored slots before the first fusion, or null for a combined legacy list.
    /// </summary>
    public int? SlotCount { get; init; }

    /// <summary>
    /// Gets or initializes the stable environment key.
    /// </summary>
    public required string Key { get; init; }
}

/// <summary>
/// Describes one possible fusion derived from two normal encounter slots.
/// </summary>
public sealed class AreaEncounterFusionEntryPayload
{
    /// <summary>
    /// Initializes an empty derived fusion entry for protocol serialization.
    /// </summary>
    public AreaEncounterFusionEntryPayload()
    {
    }

    /// <summary>
    /// Gets or initializes the stable possibility and discovery identifier.
    /// </summary>
    public required string EntryId { get; init; }

    /// <summary>
    /// Gets or initializes the mechanic that produced the fusion.
    /// </summary>
    public required string Origin { get; init; }

    /// <summary>
    /// Gets or initializes the primary source environment.
    /// </summary>
    public required string Environment { get; init; }

    /// <summary>
    /// Gets or initializes whether the source encounter tables differ.
    /// </summary>
    public bool CrossEnvironment { get; init; }

    /// <summary>
    /// Gets or initializes whether the generated fusion identity may be displayed.
    /// </summary>
    public bool DetailsRevealed { get; init; }

    /// <summary>
    /// Gets or initializes whether this exact derived fusion has entered battle.
    /// </summary>
    public bool Encountered { get; init; }

    /// <summary>
    /// Gets or initializes the first source encounter method or condition.
    /// </summary>
    public required string FirstEncounterType { get; init; }

    /// <summary>
    /// Gets or initializes the first one-based authored slot.
    /// </summary>
    public int FirstSlot { get; init; }

    /// <summary>
    /// Gets or initializes the second source encounter method or condition.
    /// </summary>
    public required string SecondEncounterType { get; init; }

    /// <summary>
    /// Gets or initializes the second one-based authored slot.
    /// </summary>
    public int SecondSlot { get; init; }

    /// <summary>
    /// Gets or initializes the fusion roll percentage after two eligible normal sources are available.
    /// </summary>
    public double FusionChancePercent { get; init; }

    /// <summary>
    /// Gets or initializes the minimum resulting level.
    /// </summary>
    public int MinimumLevel { get; init; }

    /// <summary>
    /// Gets or initializes the maximum resulting level.
    /// </summary>
    public int MaximumLevel { get; init; }

    /// <summary>
    /// Gets or initializes the generated fusion identifier when its details are revealed.
    /// </summary>
    public string? SpeciesId { get; init; }

    /// <summary>
    /// Gets or initializes the generated fusion name when its details are revealed.
    /// </summary>
    public string? SpeciesName { get; init; }

    /// <summary>
    /// Gets or initializes the game-relative local sprite path.
    /// </summary>
    public string? SpritePath { get; init; }
}

/// <summary>
/// Describes one visible or hidden ground pickup and its disclosure state.
/// </summary>
public sealed class AreaItemEntryPayload
{
    /// <summary>
    /// Initializes an empty item entry for protocol serialization.
    /// </summary>
    public AreaItemEntryPayload()
    {
    }

    /// <summary>
    /// Gets or initializes the stable entry identifier.
    /// </summary>
    public required string EntryId { get; init; }

    /// <summary>
    /// Gets or initializes the physical map identifier.
    /// </summary>
    public int MapId { get; init; }

    /// <summary>
    /// Gets or initializes the event's map X coordinate.
    /// </summary>
    public int X { get; init; }

    /// <summary>
    /// Gets or initializes the event's map Y coordinate.
    /// </summary>
    public int Y { get; init; }

    /// <summary>
    /// Gets or initializes the pickup classification.
    /// </summary>
    public required string Kind { get; init; }

    /// <summary>
    /// Gets or initializes whether the base game hid this pickup.
    /// </summary>
    public bool Hidden { get; init; }

    /// <summary>
    /// Gets or initializes whether the pickup was collected.
    /// </summary>
    public bool Collected { get; init; }

    /// <summary>
    /// Gets or initializes whether item identity is disclosed.
    /// </summary>
    public bool DetailsRevealed { get; init; }

    /// <summary>
    /// Gets or initializes possible or received item identities when disclosed.
    /// </summary>
    public IReadOnlyList<AreaItemIdentityPayload> Items { get; init; } = [];
}

/// <summary>
/// Describes one disclosed item identity.
/// </summary>
public sealed class AreaItemIdentityPayload
{
    /// <summary>
    /// Initializes an empty item identity for protocol serialization.
    /// </summary>
    public AreaItemIdentityPayload()
    {
    }

    /// <summary>
    /// Gets or initializes the stable item identifier.
    /// </summary>
    public required string ItemId { get; init; }

    /// <summary>
    /// Gets or initializes the localized item name.
    /// </summary>
    public required string ItemName { get; init; }

    /// <summary>
    /// Gets or initializes the item-weighting category of this disclosed identity, or null when unavailable.
    /// </summary>
    public string? Category { get; init; }
}
