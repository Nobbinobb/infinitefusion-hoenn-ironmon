namespace Ironmon.Tracker.Tests.Protocol;

/// <summary>
/// Verifies canonical serialization for run-specific Pokemon obtainability payloads.
/// </summary>
public sealed class PokemonObtainabilityPayloadTests
{
    private const string FusionClosureResultProperty = "fusion_closure_result";
    private const string IncomingHeadCheckedProperty = "incoming_head_checked";
    private const string FusionBodyCheckedProperty = "fusion_body_checked";
    private const string PackedUnfusionProperty = "packed_direct_unfusion_materials";
    private const string PackedBaseProofsProperty = "packed_simple_base_proofs";
    private const string PackedCaughtProofsProperty = "packed_simple_caught_proofs";

    /// <summary>
    /// Verifies that active Debug requests carry bounded work without a completed-run recipe.
    /// </summary>
    [Fact]
    public void DebugRequestRoundTripsWithoutCompletedRecipe()
    {
        DebugPokemonObtainabilityRequestPayload expected = new()
        {
            SpeciesId = "B1H4:0",
            SpeciesIds = ["BULBASAUR:0", "B1H4:0"],
            EvolutionEdgeKeys = ["BULBASAUR:0>IVYSAUR:0"],
            Foreground = true,
            FusionClosureResult = new PlayerFusionClosureResultPayload
            {
                JobId = "run:job",
                IncomingHeadChecked = true,
                FusionBodyChecked = true,
                ObtainableFusionWords = [0U, 4U, uint.MaxValue],
                DirectEncounterFusionIds = [505, 1_009],
                PackedExecutableEvolutionEdges = [1, 129, 1, 170, 1],
                ObtainableCount = 104_378
            }
        };

        JsonElement payload = TrackerJson.SerializePayload(expected);
        DebugPokemonObtainabilityRequestPayload actual = TrackerJson.DeserializePayload<DebugPokemonObtainabilityRequestPayload>(payload);

        Assert.Equal("B1H4:0", actual.SpeciesId);
        Assert.Equal(["BULBASAUR:0", "B1H4:0"], actual.SpeciesIds);
        Assert.Equal(["BULBASAUR:0>IVYSAUR:0"], actual.EvolutionEdgeKeys);
        Assert.True(actual.Foreground);
        Assert.True(payload.GetProperty(FusionClosureResultProperty).GetProperty(IncomingHeadCheckedProperty).GetBoolean());
        Assert.True(actual.FusionClosureResult!.IncomingHeadChecked);
        Assert.True(payload.GetProperty(FusionClosureResultProperty).GetProperty(FusionBodyCheckedProperty).GetBoolean());
        Assert.True(actual.FusionClosureResult.FusionBodyChecked);
        Assert.Equal([0U, 4U, uint.MaxValue], actual.FusionClosureResult.ObtainableFusionWords);
        Assert.Equal([505, 1_009], actual.FusionClosureResult.DirectEncounterFusionIds);
        Assert.False(payload.GetProperty(FusionClosureResultProperty).TryGetProperty(PackedUnfusionProperty, out _));
        Assert.Equal([1, 129, 1, 170, 1], actual.FusionClosureResult.PackedExecutableEvolutionEdges);
        Assert.Equal(104_378, actual.FusionClosureResult.ObtainableCount);
        Assert.DoesNotContain("first_material_id", payload.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("recipe", payload.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Verifies the canonical unfusion words travel as a single base64 field in the first-stage result.
    /// </summary>
    [Fact]
    public void DirectUnfusionMaterialsRoundTripAsPackedWords()
    {
        byte[] words = [1, 4, 0, 0, 2, 12, 0, 0];
        PlayerFusionClosureResultPayload result = new() { JobId = "direct-job", DirectEncounterFusionIds = [580, 610], PackedDirectUnfusionMaterials = words };
        JsonElement payload = TrackerJson.SerializePayload(result);
        Assert.Equal(Convert.ToBase64String(words), payload.GetProperty(PackedUnfusionProperty).GetString());
        Assert.Equal(words, TrackerJson.DeserializePayload<PlayerFusionClosureResultPayload>(payload).PackedDirectUnfusionMaterials);
    }

    /// <summary>
    /// Verifies that a full native closure remains safely below the transport message limit.
    /// </summary>
    [Fact]
    public void ForegroundMappingResultUsesCompactBoundedJson()
    {
        DebugPokemonObtainabilityRequestPayload request = new()
        {
            EvolutionEdgeKeys = [.. Enumerable.Range(0, 160).Select(index => $"B{index + 1}H{index + 2}:0>B{index + 3}H{index + 4}:0")],
            Foreground = true,
            FusionClosureResult = new PlayerFusionClosureResultPayload
            {
                JobId = "run:maximum-foreground-result",
                ObtainableFusionWords = new uint[10_938],
                DirectEncounterFusionIds = [.. Enumerable.Range(0, 3_000).Select(index => 502 + index)],
                PackedExecutableEvolutionEdges = new byte[300_000],
                ObtainableCount = 104_378
            }
        };

        string json = TrackerJson.SerializePayload(request).GetRawText();

        Assert.True(json.Length < TrackerProtocol.MaximumMessageCharacters, $"The compact foreground mapping result required {json.Length} characters.");
    }

    /// <summary>
    /// Verifies that progress, proof paths, and item quantities round-trip through the tracker protocol.
    /// </summary>
    /// <param name="direct">Whether the game requests only mapped encounters before its normal evolution step.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ResponseRoundTripsProgressAndWitness(bool direct)
    {
        byte[] baseProof = [68, 2, 0, 0, 5, 0, 0, 0];
        byte[] catchProof = [69, 2, 0, 0, 2, 0, 0, 0];
        PokemonObtainabilityResponsePayload expected = new()
        {
            Phase = "player_fusions",
            Complete = false,
            ProcessedPairs = 800,
            TotalPairs = 2_080,
            ObtainableCount = 412,
            UnresolvedSourceCount = 3,
            UnresolvedResourceCount = 1,
            ObtainableSpeciesIds = ["BULBASAUR:0", "B1H4:0"],
            ObtainableEvolutionEdgeKeys = ["BULBASAUR:0>IVYSAUR:0"],
            FusionClosureWork = new PlayerFusionClosureWorkPayload
            {
                JobId = "run:job",
                SourceCatalogFingerprint = "source-catalog",
                Seed = 123,
                GeneratorVersion = 1,
                BaseStatSourceFingerprint = "stats",
                CustomFusionPoolVersion = 1,
                CustomFusionPoolSize = 174_348,
                CustomFusionPoolFingerprint = "pool",
                PackedCustomFusionPool = "AQIDBA==",
                MaterialIds = [1, 4, 7],
                TotalPairs = 6,
                ExcludedPairOffsets = [4],
                DirectEncounterOnly = direct,
                PackedSimpleBaseProofs = direct ? null : baseProof,
                PackedSimpleCaughtProofs = direct ? null : catchProof,
                FusionEvolutionGeneratorVersion = 1,
                FusionEvolutionRulesVersion = 1,
                EvolutionSourceFingerprint = "sources",
                EvolutionTaxonomyFingerprint = "taxonomy",
                EvolutionMethodFingerprint = "methods"
            },
            Target = new PokemonObtainabilitySnapshot
            {
                Status = PokemonObtainabilityStatus.Obtainable,
                Reason = "Evolution",
                Path = ["Catch Bulbasaur", "Evolve into Ivysaur: Level 16"],
                RequiredItems = new Dictionary<string, int> { ["MOONSTONE"] = 1 }
            }
        };

        JsonElement payload = TrackerJson.SerializePayload(expected);
        PokemonObtainabilityResponsePayload actual = TrackerJson.DeserializePayload<PokemonObtainabilityResponsePayload>(payload);
        string json = payload.GetRawText();

        Assert.Equal(PokemonObtainabilityStatus.Obtainable, actual.Target!.Status);
        Assert.Equal(800, actual.ProcessedPairs);
        Assert.Equal(1, actual.UnresolvedResourceCount);
        Assert.Equal(["BULBASAUR:0", "B1H4:0"], actual.ObtainableSpeciesIds);
        Assert.Equal(["BULBASAUR:0>IVYSAUR:0"], actual.ObtainableEvolutionEdgeKeys);
        Assert.Equal([1, 4, 7], actual.FusionClosureWork!.MaterialIds);
        Assert.Equal([4], actual.FusionClosureWork.ExcludedPairOffsets);
        Assert.Equal(direct, actual.FusionClosureWork.DirectEncounterOnly);
        Assert.Equal(direct ? null : baseProof, actual.FusionClosureWork.PackedSimpleBaseProofs);
        Assert.Equal(direct ? null : catchProof, actual.FusionClosureWork.PackedSimpleCaughtProofs);
        Assert.Equal(!direct, json.Contains(PackedBaseProofsProperty, StringComparison.Ordinal));
        Assert.Equal(!direct, json.Contains(PackedCaughtProofsProperty, StringComparison.Ordinal));
        Assert.Equal("AQIDBA==", actual.FusionClosureWork.PackedCustomFusionPool);
        Assert.Equal(1, actual.FusionClosureWork.FusionEvolutionGeneratorVersion);
        Assert.Equal(1, actual.FusionClosureWork.FusionEvolutionRulesVersion);
        Assert.Equal("sources", actual.FusionClosureWork.EvolutionSourceFingerprint);
        Assert.Equal("taxonomy", actual.FusionClosureWork.EvolutionTaxonomyFingerprint);
        Assert.Equal("methods", actual.FusionClosureWork.EvolutionMethodFingerprint);
        Assert.Equal(1, actual.Target.RequiredItems["MOONSTONE"]);
        Assert.Contains("\"status\":\"obtainable\"", json, StringComparison.Ordinal);
        Assert.Contains("\"packed_custom_fusion_pool\":\"AQIDBA==\"", json, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that the foreground-only boundary survives protocol serialization independently of full completion.
    /// </summary>
    [Fact]
    public void ResponseRoundTripsBackgroundCompletionBoundary()
    {
        PokemonObtainabilityResponsePayload expected = new()
        {
            Phase = "authored_sources",
            Complete = false,
            BackgroundComplete = true,
            ProcessedPairs = 60_726,
            TotalPairs = 60_726
        };

        JsonElement payload = TrackerJson.SerializePayload(expected);
        PokemonObtainabilityResponsePayload actual = TrackerJson.DeserializePayload<PokemonObtainabilityResponsePayload>(payload);

        Assert.False(actual.Complete);
        Assert.True(actual.BackgroundComplete);
        Assert.Contains("\"background_complete\":true", payload.GetRawText(), StringComparison.Ordinal);
    }
}
