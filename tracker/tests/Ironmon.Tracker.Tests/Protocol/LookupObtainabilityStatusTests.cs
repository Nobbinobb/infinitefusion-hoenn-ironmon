namespace Ironmon.Tracker.Tests.Protocol;

/// <summary>
/// Verifies optional passive obtainability on compact Pokemon lookup surfaces.
/// </summary>
public sealed class LookupObtainabilityStatusTests
{
    /// <summary>
    /// Checks the native wire names used in passive cards and detailed acquisition proofs.
    /// </summary>
    /// <param name="wire">The native status string.</param>
    /// <param name="status">The corresponding positive proof state.</param>
    [Theory]
    [InlineData("unfusion_only", PokemonObtainabilityStatus.UnfusionOnly)]
    [InlineData("reversal_only", PokemonObtainabilityStatus.ReversalOnly)]
    [InlineData("fusion_only", PokemonObtainabilityStatus.FusionOnly)]
    [InlineData("transformation_required", PokemonObtainabilityStatus.TransformationRequired)]
    public void TransformationStatesUseNativeNames(string wire, PokemonObtainabilityStatus status)
    {
        using JsonDocument passive = JsonDocument.Parse($$"""{"species_id":"CHESPIN:0","species_name":"Chespin","obtainability_status":"{{wire}}"}""");
        Assert.Equal(status, TrackerJson.DeserializePayload<PokemonSearchMatch>(passive.RootElement).ObtainabilityStatus);
        JsonElement detail = TrackerJson.SerializePayload(new PokemonObtainabilitySnapshot { Status = status });
        Assert.Equal(wire, detail.GetProperty("status").GetString());
    }

    /// <summary>
    /// Verifies optional acquisition restrictions preserve existing positive membership and legacy replies.
    /// </summary>
    [Fact]
    public void BatchResponseSeparatesOptionalAcquisitionSubsets()
    {
        using JsonDocument document = JsonDocument.Parse("""
            {
                "obtainable_species_ids":["A","B","C","D","E"],
                "unfusion_only_species_ids":["A"],
                "reversal_only_species_ids":["B"],
                "fusion_only_species_ids":["C"],
                "transformation_required_species_ids":["D"]
            }
            """);
        PokemonObtainabilityResponsePayload batch = TrackerJson.DeserializePayload<PokemonObtainabilityResponsePayload>(document.RootElement);
        Assert.Equal(5, batch.ObtainableSpeciesIds.Count);
        Assert.Equal("A", Assert.Single(batch.UnfusionOnlySpeciesIds));
        Assert.Equal("B", Assert.Single(batch.ReversalOnlySpeciesIds));
        Assert.Equal("C", Assert.Single(batch.FusionOnlySpeciesIds));
        Assert.Equal("D", Assert.Single(batch.TransformationRequiredSpeciesIds));

        using JsonDocument original = JsonDocument.Parse("""{"obtainable_species_ids":["A"]}""");
        PokemonObtainabilityResponsePayload legacy = TrackerJson.DeserializePayload<PokemonObtainabilityResponsePayload>(original.RootElement);
        Assert.Empty(legacy.UnfusionOnlySpeciesIds);
        Assert.Empty(legacy.ReversalOnlySpeciesIds);
        Assert.Empty(legacy.FusionOnlySpeciesIds);
        Assert.Empty(legacy.TransformationRequiredSpeciesIds);
    }

    /// <summary>
    /// Verifies search matches preserve an available passive status.
    /// </summary>
    [Fact]
    public void PokemonSearchMatchPreservesObtainabilityStatus()
    {
        PokemonSearchResponsePayload expected = new()
        {
            Matches =
            [
                new PokemonSearchMatch
                {
                    SpeciesId = "B1H4:0",
                    SpeciesName = "Fusion",
                    Fusion = true,
                    ObtainabilityStatus = PokemonObtainabilityStatus.Obtainable,
                    PartnerOnly = true
                }
            ],
            Total = 1
        };

        JsonElement payload = TrackerJson.SerializePayload(expected);
        PokemonSearchResponsePayload actual = TrackerJson.DeserializePayload<PokemonSearchResponsePayload>(payload);

        Assert.Equal(PokemonObtainabilityStatus.Obtainable, Assert.Single(actual.Matches).ObtainabilityStatus);
        Assert.Contains("\"obtainability_status\":\"obtainable\"", payload.GetRawText(), StringComparison.Ordinal);
        Assert.True(actual.Matches[0].PartnerOnly);
        using JsonDocument legacy = JsonDocument.Parse("""{"species_id":"B1H4:0","species_name":"Fusion","obtainability_status":"obtainable"}""");
        Assert.False(TrackerJson.DeserializePayload<PokemonSearchMatch>(legacy.RootElement).PartnerOnly);
    }

    /// <summary>
    /// Verifies relation, candidate, and target cards retain their independently supplied states.
    /// </summary>
    [Fact]
    public void PokemonCardsPreserveObtainabilityStatus()
    {
        PokemonRelationSnapshot relation = new()
        {
            SpeciesId = "BULBASAUR:0",
            SpeciesName = "Bulbasaur",
            Label = "Body material",
            ObtainabilityStatus = PokemonObtainabilityStatus.Unobtainable
        };

        EvolutionCandidateSnapshot candidate = new()
        {
            SpeciesId = "IVYSAUR:0",
            SpeciesName = "Ivysaur",
            ObtainabilityStatus = PokemonObtainabilityStatus.Calculating
        };

        EvolutionTargetSnapshot target = new()
        {
            SpeciesId = "VENUSAUR:0",
            SpeciesName = "Venusaur",
            ObtainabilityStatus = PokemonObtainabilityStatus.Obtainable
        };

        PokemonRelationSnapshot restoredRelation = TrackerJson.DeserializePayload<PokemonRelationSnapshot>(TrackerJson.SerializePayload(relation));
        EvolutionCandidateSnapshot restoredCandidate = TrackerJson.DeserializePayload<EvolutionCandidateSnapshot>(TrackerJson.SerializePayload(candidate));
        EvolutionTargetSnapshot restoredTarget = TrackerJson.DeserializePayload<EvolutionTargetSnapshot>(TrackerJson.SerializePayload(target));

        Assert.Equal(PokemonObtainabilityStatus.Unobtainable, restoredRelation.ObtainabilityStatus);
        Assert.Equal(PokemonObtainabilityStatus.Calculating, restoredCandidate.ObtainabilityStatus);
        Assert.Equal(PokemonObtainabilityStatus.Obtainable, restoredTarget.ObtainabilityStatus);
    }

    /// <summary>
    /// Verifies unauthorized or unavailable compact surfaces omit the optional field.
    /// </summary>
    [Fact]
    public void PokemonSearchMatchOmitsUnavailableObtainabilityStatus()
    {
        PokemonSearchMatch match = new()
        {
            SpeciesId = "BULBASAUR:0",
            SpeciesName = "Bulbasaur"
        };

        string json = TrackerJson.SerializePayload(match).GetRawText();

        Assert.DoesNotContain("obtainability_status", json, StringComparison.Ordinal);
    }
}
