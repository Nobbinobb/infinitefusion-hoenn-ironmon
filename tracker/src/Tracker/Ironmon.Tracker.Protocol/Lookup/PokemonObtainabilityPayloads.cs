namespace Ironmon.Tracker.Protocol.Lookup;

/// <summary>
/// Requests a snapshot of a completed run's shared obtainability calculation.
/// </summary>
public sealed class PokemonObtainabilityRequestPayload
{
    /// <summary>
    /// Gets the multipart encoding the tracker accepts for oversized lookup responses.
    /// </summary>
    public int LookupResponseEncoding { get; } = TrackerProtocol.LookupResponseEncodingVersion;

    /// <summary>
    /// Gets or initializes whether the tracker can filter material-pair feasibility from the game-owned proof inputs.
    /// </summary>
    public bool UseNativeMaterialPairPreparation { get; init; }

    /// <summary>
    /// Initializes an empty obtainability request for protocol serialization.
    /// </summary>
    public PokemonObtainabilityRequestPayload()
    {
    }

    /// <summary>
    /// Gets or initializes the optional target whose witness should be returned.
    /// </summary>
    public string? SpeciesId { get; init; }

    /// <summary>
    /// Gets or initializes the bounded set of species identifiers whose proven membership should be returned.
    /// </summary>
    public IReadOnlyList<string> SpeciesIds { get; init; } = [];

    /// <summary>
    /// Gets or initializes the bounded evolution-edge keys whose possible membership should be returned.
    /// </summary>
    public IReadOnlyList<string> EvolutionEdgeKeys { get; init; } = [];

    /// <summary>
    /// Gets or initializes whether opening a calculation-dependent view should temporarily prioritize this run.
    /// </summary>
    public bool Foreground { get; init; }

    /// <summary>
    /// Gets or initializes the tracker-computed obtainability closure.
    /// </summary>
    public PlayerFusionClosureResultPayload? FusionClosureResult { get; init; }

    /// <summary>
    /// Gets or initializes whether this tracker cannot reproduce the game-owned closure job.
    /// </summary>
    public bool FusionClosureWorkerUnavailable { get; init; }

    /// <summary>
    /// Gets or initializes the completed-run reconstruction recipe.
    /// </summary>
    public required CompletedRunRecipePayload Recipe { get; init; }
}

/// <summary>
/// Requests a snapshot of the authorized active run's shared obtainability calculation.
/// </summary>
public sealed class DebugPokemonObtainabilityRequestPayload
{
    /// <summary>
    /// Gets the multipart encoding the tracker accepts for oversized lookup responses.
    /// </summary>
    public int LookupResponseEncoding { get; } = TrackerProtocol.LookupResponseEncodingVersion;

    /// <summary>
    /// Gets or initializes whether the tracker can filter material-pair feasibility from the game-owned proof inputs.
    /// </summary>
    public bool UseNativeMaterialPairPreparation { get; init; }

    /// <summary>
    /// Initializes an empty active-run obtainability request for protocol serialization.
    /// </summary>
    public DebugPokemonObtainabilityRequestPayload()
    {
    }

    /// <summary>
    /// Gets or initializes the optional target whose witness should be returned.
    /// </summary>
    public string? SpeciesId { get; init; }

    /// <summary>
    /// Gets or initializes the bounded set of species identifiers whose proven membership should be returned.
    /// </summary>
    public IReadOnlyList<string> SpeciesIds { get; init; } = [];

    /// <summary>
    /// Gets or initializes the bounded evolution-edge keys whose possible membership should be returned.
    /// </summary>
    public IReadOnlyList<string> EvolutionEdgeKeys { get; init; } = [];

    /// <summary>
    /// Gets or initializes whether opening a calculation-dependent view should temporarily prioritize this run.
    /// </summary>
    public bool Foreground { get; init; }

    /// <summary>
    /// Gets or initializes the tracker-computed obtainability closure.
    /// </summary>
    public PlayerFusionClosureResultPayload? FusionClosureResult { get; init; }

    /// <summary>
    /// Gets or initializes whether this tracker cannot reproduce the game-owned closure job.
    /// </summary>
    public bool FusionClosureWorkerUnavailable { get; init; }
}

/// <summary>
/// Describes one run-specific obtainability proof or current proof state.
/// </summary>
public sealed class PokemonObtainabilitySnapshot
{
    /// <summary>
    /// Initializes an empty obtainability snapshot for protocol serialization.
    /// </summary>
    public PokemonObtainabilitySnapshot()
    {
    }

    /// <summary>
    /// Gets or initializes the current proof status.
    /// </summary>
    public PokemonObtainabilityStatus Status { get; init; } = PokemonObtainabilityStatus.Calculating;

    /// <summary>
    /// Gets whether the species must first be acquired as the companion of its reciprocal partner.
    /// </summary>
    public bool PartnerOnly { get; init; }

    /// <summary>
    /// Gets or initializes the concise explanation for the status.
    /// </summary>
    public string Reason { get; init; } = string.Empty;

    /// <summary>
    /// Gets or initializes one valid acquisition witness path when proven.
    /// </summary>
    public IReadOnlyList<string> Path { get; init; } = [];

    /// <summary>
    /// Gets or initializes the evolution-item quantities consumed by the witness path.
    /// </summary>
    public IReadOnlyDictionary<string, int> RequiredItems { get; init; } = new Dictionary<string, int>();
}

/// <summary>
/// Reports progress and the currently proven set from one shared obtainability calculation.
/// </summary>
public sealed class PokemonObtainabilityResponsePayload
{
    /// <summary>
    /// Gets or initializes whether the active gameplay mapper has its complete reverse pairing, or null while an import is pending, for older peers, and for archive queries.
    /// </summary>
    /// <remarks>
    /// Accepted pairing data can still have cooperatively warming target statistics; gameplay completes those before using the mapper.
    /// </remarks>
    public bool? PlayerFusionPairingReady { get; init; }

    /// <summary>
    /// Initializes an empty obtainability response for protocol serialization.
    /// </summary>
    public PokemonObtainabilityResponsePayload()
    {
    }

    /// <summary>
    /// Gets or initializes the current calculation phase.
    /// </summary>
    public string Phase { get; init; } = string.Empty;

    /// <summary>
    /// Gets or initializes whether every material pair and evolution closure has been processed.
    /// </summary>
    public bool Complete { get; init; }

    /// <summary>
    /// Gets or initializes whether cooperative background work has reached its foreground-only boundary.
    /// </summary>
    public bool BackgroundComplete { get; init; }

    /// <summary>
    /// Gets or initializes the number of processed unordered material pairs.
    /// </summary>
    public int ProcessedPairs { get; init; }

    /// <summary>
    /// Gets or initializes the total number of unordered material pairs.
    /// </summary>
    public int TotalPairs { get; init; }

    /// <summary>
    /// Gets or initializes the current number of species with a proven path.
    /// </summary>
    public int ObtainableCount { get; init; }

    /// <summary>
    /// Gets or initializes the number of authored acquisition calls that need a future semantic adapter.
    /// </summary>
    public int UnresolvedSourceCount { get; init; }

    /// <summary>
    /// Gets or initializes the number of resource-source categories that still need path semantics.
    /// </summary>
    public int UnresolvedResourceCount { get; init; }

    /// <summary>
    /// Gets or initializes the currently proven identifiers from the bounded set requested by the caller.
    /// </summary>
    public IReadOnlyList<string> ObtainableSpeciesIds { get; init; } = [];

    /// <summary>
    /// Gets the requested species whose only acquisition is a partner grant.
    /// </summary>
    public IReadOnlyList<string> PartnerOnlySpeciesIds { get; init; } = [];

    /// <summary>
    /// Gets the proven subset requiring unfusion.
    /// </summary>
    public IReadOnlyList<string> UnfusionOnlySpeciesIds { get; init; } = [];

    /// <summary>
    /// Gets the proven subset requiring a caught fusion's reversal.
    /// </summary>
    public IReadOnlyList<string> ReversalOnlySpeciesIds { get; init; } = [];

    /// <summary>
    /// Gets the proven subset requiring a player fusion.
    /// </summary>
    public IReadOnlyList<string> FusionOnlySpeciesIds { get; init; } = [];

    /// <summary>
    /// Gets the proven subset requiring one of several possible transformations.
    /// </summary>
    public IReadOnlyList<string> TransformationRequiredSpeciesIds { get; init; } = [];

    /// <summary>
    /// Gets or initializes the requested evolution-edge keys backed by a proven executable route.
    /// </summary>
    public IReadOnlyList<string> ObtainableEvolutionEdgeKeys { get; init; } = [];

    /// <summary>
    /// Gets or initializes the tracker-side fusion closure job when compatible work is available.
    /// </summary>
    public PlayerFusionClosureWorkPayload? FusionClosureWork { get; init; }

    /// <summary>
    /// Gets or initializes the requested target proof, when a target was supplied.
    /// </summary>
    public PokemonObtainabilitySnapshot? Target { get; init; }
}

/// <summary>
/// Describes the seed-specific fusion obtainability closure that the tracker calculates in parallel.
/// </summary>
public sealed class PlayerFusionClosureWorkPayload
{
    /// <summary>
    /// Gets the reciprocal partner table for fused Pokémon in a Doubles proof job, or <see langword="null"/> for Singles.
    /// </summary>
    public CombatPartnerWorkPayload? CombatPartners { get; init; }

    /// <summary>
    /// Gets the original catch witnesses eligible for the one-time fusion reversal in Doubles, or <see langword="null"/> for Singles.
    /// </summary>
    public IReadOnlyList<PlayerFusionProofSpeciesPayload>? CombatCaughtProofs { get; init; }

    /// <summary>
    /// Gets optional source-free fusion ownership proofs omitted from <see cref="BaseProofs"/>.
    /// Each record contains the species number followed by the path length shifted left one bit, both as little-endian 32-bit words.
    /// The low bit of the second word marks partner-only ownership in Doubles.
    /// </summary>
    public byte[]? PackedSimpleBaseProofs { get; init; }

    /// <summary>
    /// Gets optional source-free catch proofs omitted from <see cref="CombatCaughtProofs"/> in Doubles.
    /// Records use the same encoding as <see cref="PackedSimpleBaseProofs"/> with a clear partner-only bit.
    /// </summary>
    public byte[]? PackedSimpleCaughtProofs { get; init; }

    /// <summary>
    /// Gets the acquisition proofs for unfused Pokémon that can arrive while the player holds a fusion body.
    /// A final closure requires this list, which can be empty. Direct-encounter requests can omit it.
    /// </summary>
    public IReadOnlyList<PlayerFusionProofSpeciesPayload>? CombatIncomingProofs { get; init; }

    /// <summary>
    /// Gets the acquisition proofs for retained unfused Pokémon whose fusion action is still available.
    /// A final closure requires this list, which can be empty. Direct-encounter requests can omit it.
    /// </summary>
    public IReadOnlyList<PlayerFusionProofSpeciesPayload>? FusionBodyProofs { get; init; }

    /// <summary>
    /// Gets or initializes whether the tracker must determine material-pair feasibility instead of receiving precomputed exclusions.
    /// </summary>
    public bool NativeMaterialPairPreparation { get; init; }

    /// <summary>
    /// Gets or initializes the stable calculation identifier.
    /// </summary>
    public required string JobId { get; init; }

    /// <summary>
    /// Gets the release-generated semantic acquisition/resource catalog fingerprint.
    /// </summary>
    public required string SourceCatalogFingerprint { get; init; }

    /// <summary>
    /// Gets or initializes the run seed.
    /// </summary>
    public long Seed { get; init; }

    /// <summary>
    /// Gets or initializes the player-fusion generator version.
    /// </summary>
    public int GeneratorVersion { get; init; }

    /// <summary>
    /// Gets or initializes the base-stat source fingerprint.
    /// </summary>
    public required string BaseStatSourceFingerprint { get; init; }

    /// <summary>
    /// Gets or initializes the custom-fusion pool schema version.
    /// </summary>
    public int CustomFusionPoolVersion { get; init; }

    /// <summary>
    /// Gets or initializes the custom-fusion pool size.
    /// </summary>
    public int CustomFusionPoolSize { get; init; }

    /// <summary>
    /// Gets or initializes the custom-fusion pool fingerprint.
    /// </summary>
    public required string CustomFusionPoolFingerprint { get; init; }

    /// <summary>
    /// Gets the base64-encoded row-major membership bits from the pinned
    /// generation-profile fusion index.
    /// </summary>
    public string PackedCustomFusionPool { get; init; } = string.Empty;

    /// <summary>
    /// Gets or initializes the ordered normal material identifiers.
    /// </summary>
    public IReadOnlyList<int> MaterialIds { get; init; } = [];

    /// <summary>
    /// Gets or initializes the total unordered pair count.
    /// </summary>
    public int TotalPairs { get; init; }

    /// <summary>
    /// Gets or initializes the unordered pair offsets whose normal-material proof states are incompatible.
    /// </summary>
    public IReadOnlyList<int> ExcludedPairOffsets { get; init; } = [];

    /// <summary>
    /// Gets or initializes the unordered pair offsets that can be encountered directly as wild fusions.
    /// </summary>
    public IReadOnlyList<int> DirectPairOffsets { get; init; } = [];

    /// <summary>
    /// Gets whether this stage maps only derived wild-encounter pairs before
    /// the game expands their caught-fusion transformations.
    /// </summary>
    public bool DirectEncounterOnly { get; init; }

    /// <summary>
    /// Gets or initializes the directly caught fusion identifiers whose global reverse partners are obtainable.
    /// </summary>
    public IReadOnlyList<int> ReversibleFusionIds { get; init; } = [];

    /// <summary>
    /// Gets the compact normal and caught-fusion proof states that seed tracker-owned closure.
    /// </summary>
    public IReadOnlyList<PlayerFusionProofSpeciesPayload> BaseProofs { get; init; } = [];

    /// <summary>
    /// Gets the run-wide quantities available to item-consuming evolution methods.
    /// </summary>
    public IReadOnlyDictionary<string, int> ResourceSupply { get; init; } = new Dictionary<string, int>();

    /// <summary>
    /// Gets the fusion-evolution generator version required by this run.
    /// </summary>
    public int FusionEvolutionGeneratorVersion { get; init; }

    /// <summary>
    /// Gets the fusion-evolution rules version required by this run.
    /// </summary>
    public int FusionEvolutionRulesVersion { get; init; }

    /// <summary>
    /// Gets the evolution source fingerprint required by this run.
    /// </summary>
    public string EvolutionSourceFingerprint { get; init; } = string.Empty;

    /// <summary>
    /// Gets the evolution taxonomy fingerprint required by this run.
    /// </summary>
    public string EvolutionTaxonomyFingerprint { get; init; } = string.Empty;

    /// <summary>
    /// Gets the evolution method fingerprint required by this run.
    /// </summary>
    public string EvolutionMethodFingerprint { get; init; } = string.Empty;

}

/// <summary>
/// Encodes the game-validated combat partner assignments for the pinned custom fusion pool.
/// </summary>
public sealed class CombatPartnerWorkPayload
{
    /// <summary>
    /// Gets the format version of the packed combat partner table.
    /// </summary>
    public required int Version { get; init; }

    /// <summary>
    /// Gets the SHA-256 digest of the packed bytes.
    /// </summary>
    public required string Sha256 { get; init; }

    /// <summary>
    /// Gets the base64-encoded little-endian 24-bit partner identifiers.
    /// </summary>
    public required string Pairs { get; init; }
}

/// <summary>
/// Carries every nondominated base proof for one normal or directly caught fusion species.
/// </summary>
public sealed class PlayerFusionProofSpeciesPayload
{
    /// <summary>
    /// Gets alternative evolution-item costs for a direct fusion acquisition. An empty list represents an item-free entry.
    /// </summary>
    public IReadOnlyList<IReadOnlyDictionary<string, int>> EntryItemCosts { get; init; } = [];


    /// <summary>
    /// Gets the numeric species identifier.
    /// </summary>
    public int SpeciesId { get; init; }

    /// <summary>
    /// Gets the bounded nondominated proof states for the species.
    /// </summary>
    public IReadOnlyList<PlayerFusionProofPlanPayload> Plans { get; init; } = [];

    /// <summary>
    /// Gets whether all native acquisition proofs for this species end with a partner grant.
    /// </summary>
    public bool PartnerOnly { get; init; }
}

/// <summary>
/// Carries the feasibility state of one acquisition proof without its display path.
/// </summary>
public sealed class PlayerFusionProofPlanPayload
{
    /// <summary>
    /// Gets the evolution-item quantities consumed by the proof.
    /// </summary>
    public IReadOnlyDictionary<string, int> Items { get; init; } = new Dictionary<string, int>();

    /// <summary>
    /// Gets mutually exclusive run choices made by the proof.
    /// </summary>
    public IReadOnlyDictionary<string, string> Constraints { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets unique acquisition-source quantities consumed by the proof.
    /// </summary>
    public IReadOnlyDictionary<string, int> SourceUses { get; init; } = new Dictionary<string, int>();

    /// <summary>
    /// Gets the number of acquisition operations in the proof.
    /// </summary>
    public int PathLength { get; init; }
}

/// <summary>
/// Returns a tracker-computed player-fusion result to the game.
/// </summary>
public sealed class PlayerFusionClosureResultPayload
{
    /// <summary>
    /// Gets or initializes the calculation identifier supplied by the game.
    /// </summary>
    public required string JobId { get; init; }

    /// <summary>
    /// Gets whether a final Singles calculation required a compatible incoming acquisition for every player-fusion head.
    /// </summary>
    public bool IncomingHeadChecked { get; init; }

    /// <summary>
    /// Gets whether the final calculation required an unused fusion action for each retained material.
    /// </summary>
    public bool FusionBodyChecked { get; init; }

    /// <summary>
    /// Gets the packed final obtainability bitset in numeric custom-fusion order.
    /// </summary>
    public IReadOnlyList<uint> ObtainableFusionWords { get; init; } = [];

    /// <summary>
    /// Gets the optional final membership bits for species whose only acquisition is a partner grant.
    /// </summary>
    public IReadOnlyList<uint>? PartnerOnlyWords { get; init; }

    /// <summary>
    /// Gets the optional two-bit fields in numeric species order for fusions requiring an action.
    /// The low bit denotes reversal and the high bit denotes player fusion. Zero preserves the ordinary status.
    /// </summary>
    public byte[]? PackedFusionOrigins { get; init; }

    /// <summary>
    /// Gets the mapped fusion identifiers that can be caught through derived wild encounters.
    /// </summary>
    public IReadOnlyList<int> DirectEncounterFusionIds { get; init; } = [];

    /// <summary>
    /// Gets the first-stage canonical unfusion materials in the order of <see cref="DirectEncounterFusionIds"/>.
    /// Each four-byte little-endian word contains the body number shifted left ten bits and the head number in the low ten bits.
    /// </summary>
    public byte[]? PackedDirectUnfusionMaterials { get; init; }

    /// <summary>
    /// Gets sorted executable evolution edges packed as unsigned delta varints. Each edge is its source number times
    /// one more than the largest species number, plus its target number.
    /// </summary>
    public byte[] PackedExecutableEvolutionEdges { get; init; } = [];

    /// <summary>
    /// Gets the final number of normal and fusion species with an acquisition proof.
    /// </summary>
    public int ObtainableCount { get; init; }

}
