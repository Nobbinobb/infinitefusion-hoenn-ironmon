using Ironmon.Tracker.App.Components.Lookup.Evolution;
using Ironmon.Tracker.Protocol.Lookup;

namespace Ironmon.Tracker.App.Tests.Lookup;

/// <summary>
/// Checks how the graph separates focused paths from dense overlapping background routes.
/// </summary>
public sealed partial class ArchiveNavigationTests
{
    private const string _layerSpecies = "target-";
    private const string _backgroundGroup = "class=\"evolution-graph-paths faint\"";
    private const string _focusedGroup = "class=\"evolution-graph-paths active\"";

    /// <summary>
    /// Renders the active links first in the input and verifies they paint last, even for unavailable portals.
    /// </summary>
    /// <param name="compact">Whether a hidden range is represented by a dashed portal.</param>
    /// <returns>Completion after checking both paint layers and their endpoint markers.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FocusedRoutesPaintAboveUnavailableBackground(bool compact)
    {
        EvolutionTargetSnapshot focus = new() { SpeciesId = _graphSource, SpeciesName = _graphSource };
        List<EvolutionTargetSnapshot> nodes = [focus, new() { SpeciesId = _graphPartner, SpeciesName = _graphPartner }];
        List<EvolutionGraphEdge> edges = [];
        HashSet<string> unavailable = [];
        for (int i = 0; i <= EvolutionGraphSettings.MinimumNodesPerRow; i++)
        {
            string target = _layerSpecies + i;
            nodes.Add(new() { SpeciesId = target, SpeciesName = target, StageLevel = 1, BaseStatTotal = 300 + i });
            foreach (string source in new[] { _graphSource, _graphPartner })
            {
                EvolutionGraphEdge edge = new(source, target, [], EvolutionCandidateSide.Normal);
                edges.Add(edge);
                if (i > 0)
                    unavailable.Add(edge.Key);
            }
        }

        await RenderAsync<EvolutionGraph>(new()
        {
            [nameof(EvolutionGraph.Current)] = focus,
            [nameof(EvolutionGraph.Nodes)] = nodes,
            [nameof(EvolutionGraph.Edges)] = edges,
            [nameof(EvolutionGraph.FocusedSpeciesId)] = focus.SpeciesId,
            [nameof(EvolutionGraph.BranchSelectionEnabled)] = true,
            [nameof(EvolutionGraph.CompactRows)] = compact,
            [nameof(EvolutionGraph.NodesPerRow)] = EvolutionGraphSettings.MinimumNodesPerRow,
            [nameof(EvolutionGraph.UnavailableEdgeKeys)] = unavailable
        }, (_, html) =>
        {
            string markup = html();
            int muted = markup.IndexOf(_backgroundGroup, StringComparison.Ordinal);
            int highlighted = markup.IndexOf(_focusedGroup, StringComparison.Ordinal);
            Assert.True(muted >= 0 && highlighted > muted);
            string background = markup[muted..highlighted];
            string foreground = markup[highlighted..];
            Assert.Contains("class=\"unavailable faint\"", background);
            Assert.Contains("marker-end=\"url(#evolution-arrow-faint-", background);
            Assert.Contains("marker-end=\"url(#evolution-arrow-unavailable-", background);
            Assert.Contains("class=\"unavailable\"", foreground);
            Assert.DoesNotContain("class=\"unavailable faint\"", foreground);
            Assert.Contains("marker-end=\"url(#evolution-arrow-active-", foreground);
            Assert.Contains("marker-end=\"url(#evolution-arrow-unavailable-", foreground);
            if (compact)
            {
                Assert.Contains("class=\"portal unavailable faint\"", background);
                Assert.Contains("class=\"portal unavailable\"", foreground);
            }

            return Task.CompletedTask;
        });
    }
}
