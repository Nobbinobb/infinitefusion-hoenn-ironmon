using Ironmon.Tracker.App.Components.Lookup;
using Ironmon.Tracker.App.Components.Lookup.Research;
using Ironmon.Tracker.Protocol.Lookup;

namespace Ironmon.Tracker.App.Tests.Lookup;

/// <summary>
/// Checks action-specific proof marks in search, evolution and fusion views.
/// </summary>
public sealed partial class PokemonResearchTests
{
    private const string _chespinId = "CHESPIN:0";
    private const string _chespinName = "Chespin";
    private const string _ferroseedId = "FERROSEED:0";
    private const string _ferroseedName = "Ferroseed";
    private const string _oddlixId = "B208H43:0";
    private const string _actionClass = "pokemon-obtainability-mark action-only";
    private const string _unfusionOnlyLabel = "Unfusion only";
    private const string _transformationLabel = "Transformation required";
    private const string _materialCapture = "filtered-fusion-materials.html";
    private const string _legendCapture = "acquisition-legend.html";

    /// <summary>
    /// Ensures a bounded proof distinguishes the acquisition action without revealing a hidden result.
    /// </summary>
    [Fact]
    public void BatchRefreshPreservesRestrictionsAcrossDefaultFormsAndHiddenRelations()
    {
        const string alternateForm = "chespin:1";
        const string firstReverse = "B2H4";
        const string playerFusion = "B5H6";
        const string mixed = "B7H8";
        PokemonObtainabilityResponsePayload response = new()
        {
            Complete = true,
            ObtainableSpeciesIds = [_chespinId, _ferroseedId, _partnerId, firstReverse, playerFusion, mixed],
            PartnerOnlySpeciesIds = [_partnerId],
            UnfusionOnlySpeciesIds = [_chespinId, _partnerId, _oddlixId],
            ReversalOnlySpeciesIds = [firstReverse],
            FusionOnlySpeciesIds = [playerFusion],
            TransformationRequiredSpeciesIds = [mixed]
        };
        ObtainabilityBatch batch = new([alternateForm, _ferroseedId, _partnerId, firstReverse, playerFusion, mixed, _oddlixId], response, response.Complete);
        Assert.Equal(PokemonObtainabilityStatus.UnfusionOnly, batch[alternateForm].Status);
        Assert.Equal(PokemonObtainabilityStatus.Obtainable, batch[_ferroseedId].Status);
        Assert.Equal((PokemonObtainabilityStatus.Obtainable, true), batch[_partnerId]);
        Assert.Equal(PokemonObtainabilityStatus.Unobtainable, batch[_oddlixId].Status);
        Assert.Equal(PokemonObtainabilityStatus.ReversalOnly, batch[firstReverse].Status);
        Assert.Equal(PokemonObtainabilityStatus.FusionOnly, batch[playerFusion].Status);
        Assert.Equal(PokemonObtainabilityStatus.TransformationRequired, batch[mixed].Status);

        PokemonRelationSnapshot hidden = new() { SpeciesId = _chespinId, SpeciesName = _chespinName, Label = _partnerLabel };
        Assert.Same(hidden, batch.Refresh(hidden));
        PokemonRelationSnapshot pending = new() { SpeciesId = _chespinId, SpeciesName = _chespinName, Label = _partnerLabel, ObtainabilityStatus = PokemonObtainabilityStatus.Calculating };
        Assert.Equal(PokemonObtainabilityStatus.UnfusionOnly, batch.Refresh(pending).ObtainabilityStatus);
        PokemonSearchMatch unrequested = new() { SpeciesId = _speciesId, SpeciesName = _speciesName, ObtainabilityStatus = PokemonObtainabilityStatus.Obtainable };
        Assert.Same(unrequested, batch.Refresh(unrequested));
    }

    /// <summary>
    /// Verifies icon-only areas use an accessible amber check and text rows use the specific action.
    /// </summary>
    /// <param name="status">The transformation restriction.</param>
    /// <param name="label">The localized status text.</param>
    /// <returns>Completion after both indicator styles have rendered.</returns>
    [Theory]
    [InlineData(PokemonObtainabilityStatus.UnfusionOnly, _unfusionOnlyLabel)]
    [InlineData(PokemonObtainabilityStatus.ReversalOnly, "Reversal only")]
    [InlineData(PokemonObtainabilityStatus.FusionOnly, "Fusion only")]
    [InlineData(PokemonObtainabilityStatus.TransformationRequired, _transformationLabel)]
    public async Task ActionRestrictionPreservesTheExistingMarkAndTextSurfaces(PokemonObtainabilityStatus status, string label)
    {
        Dictionary<string, object?> parameters = new() { [nameof(PokemonObtainabilityMark.Status)] = status };
        await RenderAsync<PokemonObtainabilityMark>(parameters, false, (_, html) =>
        {
            Assert.Contains(_actionClass, html());
            Assert.Contains($"aria-label=\"{label}\"", html());
            Assert.Contains($"title=\"{label}\"", html());
            Assert.Contains("✓", System.Net.WebUtility.HtmlDecode(html()));
            Assert.DoesNotContain($">{label}<", html());
            return Task.CompletedTask;
        });

        parameters[nameof(PokemonObtainabilityMark.ShowLabel)] = true;
        await RenderAsync<PokemonObtainabilityMark>(parameters, false, (_, html) =>
        {
            Assert.Contains("obtainability-state action-only", html());
            Assert.Contains($">{label}<", html());
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Checks the filtered material selector with a single-type amber match and a dual-type direct match.
    /// </summary>
    /// <returns>Completion after checking both rows and optional layout capture.</returns>
    [Fact]
    public async Task FilteredMaterialsKeepTypesAndMarksInSeparateCells()
    {
        PokemonSearchMatch[] matches =
        [
            new() { SpeciesId = _chespinId, SpeciesName = _chespinName, Types = [_grassType], ObtainabilityStatus = PokemonObtainabilityStatus.Calculating },
            new() { SpeciesId = _ferroseedId, SpeciesName = _ferroseedName, Types = [_grassType, _steelType], ObtainabilityStatus = PokemonObtainabilityStatus.Calculating }
        ];
        ObtainabilityBatch batch = new([_chespinId, _ferroseedId], new() { ObtainableSpeciesIds = [_chespinId, _ferroseedId], UnfusionOnlySpeciesIds = [_chespinId] }, true);
        await RenderAsync<SpeciesResults>(new()
        {
            [nameof(SpeciesResults.Matches)] = (PokemonSearchMatch[])[.. matches.Select(batch.Refresh)],
            [nameof(SpeciesResults.Total)] = matches.Length,
            [nameof(SpeciesResults.MaterialPicker)] = true
        }, false, async (_, html) =>
        {
            string[] rows = html().Split("</button>");
            Assert.Contains("prism-wide-results", rows[0]);
            Assert.Contains(_grassType, rows[0]);
            Assert.Contains(_actionClass, rows[0]);
            Assert.DoesNotContain($">{_unfusionOnlyLabel}<", rows[0]);
            Assert.Contains(_steelType, rows[1]);
            Assert.Contains("pokemon-obtainability-mark obtainable", rows[1]);
            if (Environment.GetEnvironmentVariable(_captureDirectory) is { Length: > 0 } directory)
                await File.WriteAllTextAsync(Path.Combine(directory, _materialCapture), html());
        });
    }

    /// <summary>
    /// Keeps the legend compact when multiple transformations are required across the visible page.
    /// </summary>
    /// <returns>Completion after checking a single transformation and a mixed page.</returns>
    [Fact]
    public async Task SearchLegendSummarizesOnlyVisibleAmberMarks()
    {
        await RenderAsync<PokemonLookupExplorer>([], false, async (component, html) =>
        {
            const string legend = "research-search-legend";
            PokemonSearchMatch first = new() { SpeciesId = _chespinId, SpeciesName = _chespinName, ObtainabilityStatus = PokemonObtainabilityStatus.UnfusionOnly };
            PokemonSearchMatch hidden = new() { SpeciesId = _speciesId, SpeciesName = _speciesName };
            var matches = typeof(PokemonLookupExplorer).GetField(_matchesField, _instanceMembers)!;
            matches.SetValue(component, new[] { first, hidden });
            await InvokeAsync(component, _render);
            Assert.Contains(_unfusionOnlyLabel, html().Split(legend)[1]);

            const string reversed = "B4H1:0";
            const string reverseName = "Bulbamander";
            const string excludedName = "Oddlix";
            PokemonSearchMatch other = new() { SpeciesId = reversed, SpeciesName = reverseName, Fusion = true, ObtainabilityStatus = PokemonObtainabilityStatus.ReversalOnly };
            PokemonSearchMatch direct = new() { SpeciesId = _ferroseedId, SpeciesName = _ferroseedName, ObtainabilityStatus = PokemonObtainabilityStatus.Obtainable };
            PokemonSearchMatch excluded = new() { SpeciesId = _oddlixId, SpeciesName = excludedName, Fusion = true, ObtainabilityStatus = PokemonObtainabilityStatus.Unobtainable };
            matches.SetValue(component, new[] { first, other, direct, excluded });
            await InvokeAsync(component, _render);
            string footer = html().Split(legend)[1];
            Assert.Contains(_transformationLabel, footer);
            Assert.DoesNotContain(_unfusionOnlyLabel, footer);
            Assert.Equal(2, footer.Split(_actionClass).Length);

            if (Environment.GetEnvironmentVariable(_captureDirectory) is { Length: > 0 } directory)
                await File.WriteAllTextAsync(Path.Combine(directory, _legendCapture), html());
        });
    }
}
