using System.IO.Pipelines;
using Ironmon.Tracker.Access;
using Ironmon.Tracker.App.Components.Lookup;
using Ironmon.Tracker.App.Components.Lookup.Evolution;
using Ironmon.Tracker.Connection.Access;
using Ironmon.Tracker.Connection.Transport;
using Ironmon.Tracker.Protocol.Connection;
using Ironmon.Tracker.Protocol.Debug;
using Ironmon.Tracker.Protocol.Lookup;
using Ironmon.Tracker.Protocol.Transport;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Tests.Lookup;

/// <summary>
/// Checks navigation between reciprocal partners in live and archived evolution graphs.
/// </summary>
public sealed partial class ArchiveNavigationTests
{
    private const string _graphSource = "RAICHU:0";
    private const string _graphPartner = "PIDGEOT:0";
    private const string _graphPredecessor = "PIDGEOTTO:0";
    private const string _graphPartnerLabel = "Combat partner";
    private const string _graphSelectRelation = "SelectAsync";
    private const string _graphToggleScope = "ToggleGraphScope";
    private const string _accessSnapshot = "_snapshot";

    /// <summary>
    /// Opens the partner's own routes in place when authorized and disables navigation for scoped live inspection.
    /// </summary>
    /// <param name="target">The original live battler source, or null for an archived graph.</param>
    /// <param name="allSpecies">Whether the represented graph permits arbitrary species lookups.</param>
    /// <returns>Completion after checking the available partner actions in the mounted graph.</returns>
    [Theory]
    [InlineData(null, true)]
    [InlineData(DebugPokemonTarget.Enemy, true)]
    [InlineData(DebugPokemonTarget.Player, true)]
    [InlineData(DebugPokemonTarget.Enemy, false)]
    [InlineData(DebugPokemonTarget.Player, false)]
    public async Task ObtainableThroughPartnerUsesTheAuthorizedGraphInTheSameDialog(DebugPokemonTarget? target, bool allSpecies)
    {
        bool closed = false;
        string? selected = null;
        EvolutionTargetSnapshot source = new()
        {
            SpeciesId = _graphSource, SpeciesName = _graphSource, PartnerOnly = true,
            CombatPartner = new() { SpeciesId = _graphPartner, SpeciesName = _graphPartner, Label = _graphPartnerLabel }
        };
        Dictionary<string, object?> parameters = new()
        {
            [nameof(EvolutionGraphDialog.Current)] = source,
            [nameof(EvolutionGraphDialog.SpeciesId)] = source.SpeciesId,
            [nameof(EvolutionGraphDialog.Recipe)] = target.HasValue ? null : CreateRecipe(_firstRun, _firstSlot, 1),
            [nameof(EvolutionGraphDialog.DebugMode)] = target.HasValue,
            [nameof(EvolutionGraphDialog.DebugTarget)] = target,
            [nameof(EvolutionGraphDialog.DebugEnemyPosition)] = target == DebugPokemonTarget.Enemy ? 1 : null,
            [nameof(EvolutionGraphDialog.Closed)] = EventCallback.Factory.Create(this, () => { closed = true; }),
            [nameof(EvolutionGraphDialog.Selected)] = EventCallback.Factory.Create<string>(this, id => selected = id)
        };
        Pipe pipe = new();
        using TrackerMessageReader reader = new(pipe.Reader.AsStream());
        TrackerMessageWriter writer = new(pipe.Writer.AsStream());
        Task responses = Task.CompletedTask;
        try
        {
            await RenderAsync<EvolutionGraphDialog>(parameters, async (components, html) =>
            {
                var dialog = components.Get<EvolutionGraphDialog>();
                await InvokeAsync(dialog, _graphToggleScope, true);
                Assert.Equal(_graphSource, Assert.Single(components.Get<EvolutionGraph>().Nodes).SpeciesId);
                var link = components.Get<PokemonRelationButton>();
                Assert.Equal(_graphPartner, link.Relation.SpeciesId);
                Assert.Equal(!allSpecies, link.Disabled);
                if (!allSpecies)
                {
                    Assert.False(components.Get<EvolutionGraph>().PartnerSelected.HasDelegate);
                    Assert.Contains("class=\"lookup-relation-action\" type=\"button\" disabled", html());
                    return;
                }

                await InvokeAsync(link, _graphSelectRelation);

                var graph = components.Get<EvolutionGraph>();
                Assert.False(closed);
                Assert.Null(selected);
                Assert.Contains($"id=\"evolution-graph-dialog-title\">{_graphPartner}", html());
                Assert.Equal(_graphPartner, graph.FocusedSpeciesId);
                Assert.DoesNotContain(graph.Nodes, node => node.SpeciesId == _graphSource);
                var route = Assert.Single(graph.Edges);
                Assert.Equal(_graphPredecessor, route.SourceSpeciesId);
                Assert.Equal(_graphPartner, route.TargetSpeciesId);
                Assert.Contains("Fit graph", html());
                if (target.HasValue)
                {
                    Assert.Null(graph.UnavailableEdgeKeys);
                }
                else
                {
                    Assert.Contains(route.Key, graph.UnavailableEdgeKeys!);
                    Assert.Contains("evolution-graph-edge-label unavailable", html());
                }

                link = components.Get<PokemonRelationButton>();
                Assert.Equal(_graphSource, link.Relation.SpeciesId);
                await InvokeAsync(link, _graphSelectRelation);
                Assert.Same(dialog, components.Get<EvolutionGraphDialog>());
                Assert.Contains($"id=\"evolution-graph-dialog-title\">{_graphSource}", html());
                Assert.Equal(_graphSource, Assert.Single(components.Get<EvolutionGraph>().Nodes).SpeciesId);
                Assert.False(closed);
                Assert.Null(selected);
            }, connect: (session, state, access) =>
            {
                if (target.HasValue)
                {
                    List<string> capabilities = [DiagnosticCapabilities.EvolutionResults, target == DebugPokemonTarget.Enemy ? DiagnosticCapabilities.PokemonCurrentEnemies : DiagnosticCapabilities.PokemonCurrentPlayer];
                    if (allSpecies)
                        capabilities.Add(DiagnosticCapabilities.PokemonAllActive);

                    DiagnosticAccessGrant grant = new(_fixture, _fixture, DateTimeOffset.UtcNow, null, null, capabilities, capabilities);
                    typeof(DiagnosticAccessService).GetField(_accessSnapshot, _members)!.SetValue(access, DiagnosticAccessSnapshot.Active(grant, []));
                    state.Publish(TrackerConnectionStatus.Connected, new GameHandshakePayload(_fixture, _fixture, true, false, _fixture, _firstRun, null, capabilities));
                }

                session.Connect(writer);
                responses = AnswerGraphRequestsAsync(session, reader, target);
            });
        }
        finally
        {
            await writer.DisposeAsync();
            await responses;
        }
    }

    /// <summary>
    /// Serves two reciprocal partners and checks that only the original species requests its live battler scope.
    /// </summary>
    /// <param name="session">The production request session awaiting correlated responses.</param>
    /// <param name="reader">The stream of requests from the graph.</param>
    /// <param name="target">The starting battler source for a live graph, or null for archive requests.</param>
    /// <returns>Completion when the fixture transport closes.</returns>
    private static async Task AnswerGraphRequestsAsync(TrackerRequestSession session, TrackerMessageReader reader, DebugPokemonTarget? target)
    {
        while (await reader.ReadAsync() is { } request)
        {
            TrackerMessage response;
            if (request.Command == (target.HasValue ? TrackerCommands.DebugPokemonLookup : TrackerCommands.PokemonLookup))
            {
                var lookup = TrackerJson.DeserializePayload<DebugPokemonLookupRequestPayload>(request.Payload);
                Assert.Equal(PokemonLookupSection.Evolutions, lookup.Section);
                string partnerId = lookup.SpeciesId == _graphPartner ? _graphSource : _graphPartner;
                PokemonLookupSnapshot result = new()
                {
                    Identity = new() { SpeciesId = lookup.SpeciesId, SpeciesName = lookup.SpeciesId },
                    Evolutions = new() { CombatPartner = new() { SpeciesId = partnerId, SpeciesName = partnerId, Label = _graphPartnerLabel } }
                };
                response = TrackerMessageFactory.CreateResponse(request.RequestId!, result, _firstRun);
            }
            else if (!target.HasValue && request.Command == TrackerCommands.PokemonObtainability)
            {
                var query = TrackerJson.DeserializePayload<PokemonObtainabilityRequestPayload>(request.Payload);
                Assert.Single(query.EvolutionEdgeKeys);
                PokemonObtainabilityResponsePayload result = new() { Complete = true, ObtainableSpeciesIds = [_graphPartner, _graphPredecessor] };
                response = TrackerMessageFactory.CreateResponse(request.RequestId!, result, _firstRun);
            }
            else
            {
                Assert.Equal(target.HasValue ? TrackerCommands.DebugEvolutionPredecessorSearch : TrackerCommands.EvolutionPredecessorSearch, request.Command);
                var search = TrackerJson.DeserializePayload<DebugEvolutionPredecessorSearchRequestPayload>(request.Payload);
                DebugPokemonTarget? expectedTarget = search.SpeciesId == _graphSource ? target : null;
                Assert.Equal(expectedTarget, search.Target);
                Assert.Equal(expectedTarget == DebugPokemonTarget.Enemy ? 1 : (int?)null, search.EnemyPosition);
                EvolutionPredecessorSearchResponsePayload result = new()
                {
                    Matches = search.SpeciesId == _graphPartner ? [new() { SpeciesId = _graphPredecessor, SpeciesName = _graphPredecessor }] : []
                };
                response = TrackerMessageFactory.CreateResponse(request.RequestId!, result, _firstRun);
            }

            Assert.True(session.TryComplete(response));
        }
    }
}
