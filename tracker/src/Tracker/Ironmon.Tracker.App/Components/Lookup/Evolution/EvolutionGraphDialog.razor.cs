using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Evolution;

/// <summary>
/// Displays a generated evolution graph while progressively loading bounded neighborhoods.
/// </summary>
public partial class EvolutionGraphDialog : IAsyncDisposable
{
    private const string _authoredSourcesPhase = "authored_sources";
    private const string _completePhase = "complete";

    private readonly Dictionary<string, EvolutionGraphEdge> _edges = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _classifiedEvolutionEdgeKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _executableEvolutionEdgeKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _expandedNodes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _neighbors = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, EvolutionTargetSnapshot> _nodes = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _loadCancellation;
    private CancellationTokenSource? _obtainabilityCancellation;
    private string? _error;
    private string? _expansionOriginSpeciesId;
    private string? _focusedSpeciesId;
    private string? _observedSource;
    private string? _obtainabilityError;
    private PokemonObtainabilityResponsePayload? _obtainabilityProgress;
    private PokemonRelationSnapshot? _partnerRoot;
    private int _displayedNodeCount;
    private int _expansionDepth;
    private int _nodesPerRow;
    private int _viewportRevision;
    private bool _disposed;
    private bool _compactRows;
    private bool _firstPageLoaded;
    private bool _loading;
    private bool _maximized;
    private bool _obtainabilityLoading;
    private ReachabilityDisplayMode _reachabilityMode;
    private bool _showAllLoaded;

    /// <summary>
    /// Gets or initializes the active game request client.
    /// </summary>
    [Inject]
    private TrackerRequestClient Connection { get; set; } = null!;

    /// <summary>
    /// Gets or initializes native tracker-window control.
    /// </summary>
    [Inject]
    private TrackerWindowService WindowService { get; set; } = null!;

    /// <summary>
    /// Gets the dialog classes for its current window state.
    /// </summary>
    private string DialogCssClass => _maximized ? "detail-panel evolution-graph-dialog maximized" : "detail-panel evolution-graph-dialog";

    /// <summary>
    /// Gets the accessible label for the window-size control.
    /// </summary>
    private string WindowToggleLabel => _maximized ? Text["Lookup.Graph.Restore"] : Text["Lookup.Graph.Maximize"];

    /// <summary>
    /// Gets the species whose evolution graph is open in the dialog.
    /// </summary>
    private string GraphRootId => _partnerRoot?.SpeciesId ?? SpeciesId;

    /// <summary>
    /// Gets the number of loaded Pokémon obtainable only through a partner.
    /// </summary>
    private int PartnerCount => _nodes.Values.Count(node => node.PartnerOnly);

    /// <summary>
    /// Gets the partner navigation action when this run permits arbitrary species evolution lookups.
    /// </summary>
    private EventCallback<PokemonRelationSnapshot> PartnerGraphSelected
    {
        get
        {
            if (DebugMode && (!Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonAllActive) || !Connection.HasDiagnosticCapability(DiagnosticCapabilities.EvolutionResults)))
                return default;

            return EventCallback.Factory.Create<PokemonRelationSnapshot>(this, OpenPartnerGraphAsync);
        }
    }

    /// <summary>
    /// Gets whether unavailable evolutions should remain visible in separate rows.
    /// </summary>
    private bool GroupedReachabilityMode => _reachabilityMode == ReachabilityDisplayMode.Grouped;

    /// <summary>
    /// Gets whether unavailable evolutions should be removed from the graph.
    /// </summary>
    private bool ReachableOnlyMode => _reachabilityMode == ReachabilityDisplayMode.ReachableOnly;

    /// <summary>
    /// Gets whether the graph should restrict edges to executable relationships.
    /// </summary>
    private bool ReachabilityModeActive => _reachabilityMode != ReachabilityDisplayMode.All;

    /// <summary>
    /// Gets whether this archive or live inspection permits checking complete evolution routes.
    /// </summary>
    private bool CanCheckConnections => DebugMode ? TrackerDiagnosticCapabilityRules.HasRunObtainability(Connection) : Recipe is not null;

    /// <summary>
    /// Gets the connections ruled out by the last completed calculation, leaving unclassified branches neutral.
    /// </summary>
    private IReadOnlySet<string>? UnavailableEdgeKeys => _obtainabilityProgress?.Complete == true
        ? _classifiedEvolutionEdgeKeys.Where(key => !_executableEvolutionEdgeKeys.Contains(key)).ToHashSet(StringComparer.OrdinalIgnoreCase)
        : null;

    /// <summary>
    /// Gets whether the completed result classified every relationship currently loaded by the graph.
    /// </summary>
    private bool ObtainabilityCoversCurrentGraph => _obtainabilityProgress?.Complete == true && _edges.Keys.All(_classifiedEvolutionEdgeKeys.Contains);

    /// <summary>
    /// Gets the user-facing current calculation phase.
    /// </summary>
    private string ObtainabilityPhaseLabel => _obtainabilityProgress?.Phase switch
    {
        _authoredSourcesPhase => Text["Lookup.Obtainability.Phase.AuthoredSources"],
        _completePhase => Text["Lookup.Obtainability.Phase.Complete"],
        _ => Text["Lookup.Obtainability.Phase.Preparing"]
    };

    /// <summary>
    /// Gets the graph nodes visible in the selected canvas scope.
    /// </summary>
    private IReadOnlyList<EvolutionTargetSnapshot> GraphNodes => GetGraphView().Nodes;

    /// <summary>
    /// Projects the visible neighborhood once for the canvas, controls and status labels.
    /// </summary>
    /// <returns>The visible nodes, routes and reachable species for this render.</returns>
    private GraphView GetGraphView()
    {
        HashSet<string> visible = GetVisibleSpeciesIds();
        HashSet<string> reachable = GetEvolutionReachableSpeciesIds(visible);
        HashSet<string> displayed = ReachableOnlyMode ? reachable : visible;
        IReadOnlyList<EvolutionTargetSnapshot> nodes = [.. _nodes.Values.Where(node => displayed.Contains(node.SpeciesId))];
        IReadOnlyList<EvolutionGraphEdge> edges = [.. _edges.Values.Where(edge =>
            visible.Contains(edge.SourceSpeciesId)
            && visible.Contains(edge.TargetSpeciesId)
            && (!ReachabilityModeActive || _executableEvolutionEdgeKeys.Contains(edge.Key)))];
        return new GraphView(nodes, edges, reachable);
    }

    /// <summary>
    /// Gets or sets the target species identifier.
    /// </summary>
    [Parameter]
    public required string SpeciesId { get; set; }

    /// <summary>
    /// Gets or sets the selected graph node.
    /// </summary>
    [Parameter]
    public required EvolutionTargetSnapshot Current { get; set; }

    /// <summary>
    /// Gets or sets immediate generated normal targets.
    /// </summary>
    [Parameter]
    public IReadOnlyList<EvolutionTargetSnapshot> Targets { get; set; } = [];

    /// <summary>
    /// Gets or sets immediate targets activated by the fusion Head.
    /// </summary>
    [Parameter]
    public IReadOnlyList<EvolutionTargetSnapshot> HeadTargets { get; set; } = [];

    /// <summary>
    /// Gets or sets immediate targets activated by the fusion Body.
    /// </summary>
    [Parameter]
    public IReadOnlyList<EvolutionTargetSnapshot> BodyTargets { get; set; } = [];

    /// <summary>
    /// Gets or sets the completed-run reconstruction recipe when lookup is not using Debug.
    /// </summary>
    [Parameter]
    public CompletedRunRecipePayload? Recipe { get; set; }

    /// <summary>
    /// Gets or sets whether requests use the authorized active Debug run.
    /// </summary>
    [Parameter]
    public bool DebugMode { get; set; }

    /// <summary>
    /// Gets or sets the optional live source that securely supplies the represented species.
    /// </summary>
    [Parameter]
    public DebugPokemonTarget? DebugTarget { get; set; }

    /// <summary>
    /// Gets or sets the enemy battler position when the live source is an enemy.
    /// </summary>
    [Parameter]
    public int? DebugEnemyPosition { get; set; }

    /// <summary>
    /// Gets or sets the connected game installation directory.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the callback invoked when a graph node is selected.
    /// </summary>
    [Parameter]
    public EventCallback<string> Selected { get; set; }

    /// <summary>
    /// Gets or sets the callback invoked when the dialog should close.
    /// </summary>
    [Parameter]
    public EventCallback Closed { get; set; }

    /// <summary>
    /// Cancels background loading when the dialog leaves the render tree.
    /// </summary>
    /// <returns>A value task representing native window restoration.</returns>
    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        CancelLoading();
        await RestoreWindowAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Starts a fresh progressive lookup when the represented source changes.
    /// </summary>
    /// <returns>A task representing the progressive lookup.</returns>
    protected override async Task OnParametersSetAsync()
    {
        string source = $"{SpeciesId}|{DebugMode}|{DebugTarget}|{DebugEnemyPosition}|{Recipe?.RunId}|{EvolutionGraphSettings.ExpansionDepth}|{EvolutionGraphSettings.NodesPerRow}";
        if (source == _observedSource)
            return;

        _observedSource = source;
        _partnerRoot = null;
        _reachabilityMode = ReachabilityDisplayMode.All;
        _showAllLoaded = false;
        await LoadGraphAsync();
    }

    /// <summary>
    /// Loads a fresh bounded graph neighborhood around the current graph root.
    /// </summary>
    /// <returns>A task representing the progressive lookup.</returns>
    private async Task LoadGraphAsync()
    {
        CancelLoading();
        _obtainabilityCancellation = null;
        _viewportRevision++;
        _nodes.Clear();
        _edges.Clear();
        _expandedNodes.Clear();
        _neighbors.Clear();
        _error = null;
        _obtainabilityError = null;
        _obtainabilityProgress = null;
        _classifiedEvolutionEdgeKeys.Clear();
        _executableEvolutionEdgeKeys.Clear();
        _obtainabilityLoading = false;
        _displayedNodeCount = 0;
        _firstPageLoaded = false;
        _expansionDepth = DebugMode && !Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonAllActive)
            ? EvolutionGraphSettings.MinimumExpansionDepth
            : EvolutionGraphSettings.ExpansionDepth;

        _nodesPerRow = EvolutionGraphSettings.NodesPerRow;
        _focusedSpeciesId = GraphRootId;
        await StartNeighborhoodExpansionAsync(GraphRootId);
    }

    /// <summary>
    /// Opens the selected partner's evolution neighborhood in this dialog.
    /// </summary>
    /// <param name="partner">The combat partner of the focused Pokémon.</param>
    /// <returns>A task representing the partner graph lookup.</returns>
    private Task OpenPartnerGraphAsync(PokemonRelationSnapshot partner)
    {
        _partnerRoot = partner;
        return LoadGraphAsync();
    }

    /// <summary>
    /// Starts one cancelable bounded expansion around a selected graph node.
    /// </summary>
    /// <param name="originSpeciesId">The center of the requested neighborhood.</param>
    /// <returns>A task representing the progressive expansion.</returns>
    private async Task StartNeighborhoodExpansionAsync(string originSpeciesId)
    {
        if (!NeedsExpansion(originSpeciesId))
            return;

        _loadCancellation?.Cancel();
        _error = null;
        _expansionOriginSpeciesId = originSpeciesId;
        _loading = true;
        CancellationTokenSource cancellation = new();
        _loadCancellation = cancellation;
        try
        {
            await ExpandNeighborhoodAsync(originSpeciesId, cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException)
        {
            if (ReferenceEquals(_loadCancellation, cancellation))
                _error = exception.Message;

            return;
        }
        finally
        {
            if (ReferenceEquals(_loadCancellation, cancellation))
            {
                _loadCancellation = null;
                _loading = false;
                cancellation.Dispose();
                if (!_disposed)
                    await InvokeAsync(StateHasChanged);
            }
            else
            {
                cancellation.Dispose();
            }
        }

        if (!_disposed && !cancellation.IsCancellationRequested && _edges.Count > 0 && CanCheckConnections && !ObtainabilityCoversCurrentGraph)
            await LoadObtainabilityAsync(null);
    }

    /// <summary>
    /// Expands only unprocessed nodes inside the configured distance from one selection.
    /// </summary>
    /// <param name="originSpeciesId">The selected neighborhood center.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the bounded breadth-first expansion.</returns>
    private async Task ExpandNeighborhoodAsync(string originSpeciesId, CancellationToken cancellationToken)
    {
        Queue<(string SpeciesId, int Distance)> pending = new();
        HashSet<string> queued = new(StringComparer.OrdinalIgnoreCase) { originSpeciesId };
        pending.Enqueue((originSpeciesId, 0));
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (string speciesId, int distance) = pending.Dequeue();
            if (distance >= _expansionDepth)
                continue;

            if (!_expandedNodes.Contains(speciesId))
                await ExpandNodeAsync(speciesId, cancellationToken);

            if (distance + 1 >= _expansionDepth)
                continue;

            foreach (string relatedSpeciesId in GetRelatedSpeciesIds(speciesId))
            {
                if (queued.Add(relatedSpeciesId))
                    pending.Enqueue((relatedSpeciesId, distance + 1));
            }

            await Task.Yield();
        }
    }

    /// <summary>
    /// Loads all outgoing relationships and predecessor pages required to complete one node.
    /// </summary>
    /// <param name="speciesId">The node to complete.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the node expansion.</returns>
    private async Task ExpandNodeAsync(string speciesId, CancellationToken cancellationToken)
    {
        bool originalSpecies = speciesId.Equals(SpeciesId, StringComparison.OrdinalIgnoreCase);
        if (originalSpecies)
        {
            AddNode(Current);
            AddOutgoingRelationships(speciesId, Targets, HeadTargets, BodyTargets);
        }
        else
        {
            PokemonLookupSnapshot lookup = await LookupEvolutionsAsync(speciesId, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            PokemonLookupEvolutionsSnapshot evolutions = lookup.Evolutions ?? throw new TrackerProtocolException("The evolution lookup response is missing graph data.");
            AddNode(new EvolutionTargetSnapshot
            {
                SpeciesId = lookup.Identity.SpeciesId,
                SpeciesName = lookup.Identity.SpeciesName,
                SpritePath = lookup.Identity.SpritePath,
                Types = lookup.Identity.Types,
                CombatPartner = evolutions.CombatPartner,
                BaseStatTotal = evolutions.CurrentBaseStatTotal,
                StageLevel = evolutions.CurrentStageLevel,
                PartnerOnly = lookup.Identity.Obtainability.PartnerOnly && (!DebugMode || TrackerDiagnosticCapabilityRules.HasRunObtainability(Connection)),
                ObtainabilityStatus = !DebugMode || TrackerDiagnosticCapabilityRules.HasRunObtainability(Connection)
                    ? lookup.Identity.Obtainability.Status
                    : null
            });

            AddOutgoingRelationships(speciesId, evolutions.GeneratedTargets, evolutions.HeadTargets, evolutions.BodyTargets);
            await InvokeAsync(StateHasChanged);
        }

        await LoadPredecessorPagesAsync(speciesId, originalSpecies, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        _expandedNodes.Add(speciesId);
    }

    /// <summary>
    /// Loads every predecessor page for one node while exposing each page immediately.
    /// </summary>
    /// <param name="speciesId">The destination species identifier.</param>
    /// <param name="root">Whether this is the graph's original selected node.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the paged lookup.</returns>
    private async Task LoadPredecessorPagesAsync(string speciesId, bool root, CancellationToken cancellationToken)
    {
        int offset = 0;
        while (true)
        {
            EvolutionPredecessorSearchResponsePayload response = await SearchPredecessorsAsync(speciesId, offset, root, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ValidatePage(response, offset);
            foreach (EvolutionTargetSnapshot predecessor in response.Matches)
            {
                AddNode(predecessor);
                AddEdge(predecessor.SpeciesId, speciesId, predecessor);
            }

            _firstPageLoaded = true;
            await InvokeAsync(StateHasChanged);
            if (response.Continuation == EvolutionPredecessorContinuation.Complete)
                break;

            offset = response.NextOffset!.Value;
            await Task.Yield();
        }
    }

    /// <summary>
    /// Requests one evolution lookup for recursive expansion.
    /// </summary>
    /// <param name="speciesId">The represented species identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The requested evolution section.</returns>
    private Task<PokemonLookupSnapshot> LookupEvolutionsAsync(string speciesId, CancellationToken cancellationToken)
    {
        return DebugMode
            ? Connection.LookupDebugPokemonAsync(speciesId, PokemonLookupSection.Evolutions, cancellationToken)
            : Connection.LookupPokemonAsync(Recipe ?? throw new InvalidOperationException("A completed-run recipe is required to load the evolution tree."), speciesId, PokemonLookupSection.Evolutions, cancellationToken);
    }

    /// <summary>
    /// Requests one predecessor page, retaining the secure live target only for the original node.
    /// </summary>
    /// <param name="speciesId">The destination species identifier.</param>
    /// <param name="offset">The requested page offset.</param>
    /// <param name="root">Whether this is the original node.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The requested predecessor page.</returns>
    private Task<EvolutionPredecessorSearchResponsePayload> SearchPredecessorsAsync(string speciesId, int offset, bool root, CancellationToken cancellationToken)
    {
        return DebugMode
            ? Connection.SearchDebugEvolutionPredecessorsAsync(speciesId, offset, TrackerProtocol.EvolutionPredecessorPageSize, root ? DebugTarget : null, root ? DebugEnemyPosition : null, cancellationToken)
            : Connection.SearchEvolutionPredecessorsAsync(Recipe ?? throw new InvalidOperationException("A completed-run recipe is required to load evolution predecessors."), speciesId, offset, TrackerProtocol.EvolutionPredecessorPageSize, cancellationToken);
    }

    /// <summary>
    /// Adds one node to the graph.
    /// </summary>
    /// <param name="node">The node snapshot.</param>
    private void AddNode(EvolutionTargetSnapshot node)
        => _nodes[node.SpeciesId] = node;

    /// <summary>
    /// Adds all outgoing relationships returned by one evolution lookup.
    /// </summary>
    /// <param name="sourceSpeciesId">The source species identifier.</param>
    /// <param name="normal">Normal relationships.</param>
    /// <param name="head">Fusion-head relationships.</param>
    /// <param name="body">Fusion-body relationships.</param>
    private void AddOutgoingRelationships(string sourceSpeciesId, IReadOnlyList<EvolutionTargetSnapshot> normal, IReadOnlyList<EvolutionTargetSnapshot> head, IReadOnlyList<EvolutionTargetSnapshot> body)
    {
        AddOutgoingGroup(sourceSpeciesId, normal, EvolutionCandidateSide.Normal);
        AddOutgoingGroup(sourceSpeciesId, head, EvolutionCandidateSide.Head);
        AddOutgoingGroup(sourceSpeciesId, body, EvolutionCandidateSide.Body);
    }

    /// <summary>
    /// Adds one outgoing relationship group.
    /// </summary>
    /// <param name="sourceSpeciesId">The source species identifier.</param>
    /// <param name="targets">The destination snapshots.</param>
    /// <param name="fallbackSide">The component side used for older payloads.</param>
    private void AddOutgoingGroup(string sourceSpeciesId, IReadOnlyList<EvolutionTargetSnapshot> targets, EvolutionCandidateSide fallbackSide)
    {
        foreach (EvolutionTargetSnapshot target in targets)
        {
            AddNode(target);
            EvolutionCandidateSide side = target.ComponentSide == EvolutionCandidateSide.Normal ? fallbackSide : target.ComponentSide;
            EvolutionGraphEdge edge = new(sourceSpeciesId, target.SpeciesId, target.EffectiveMethods, side);
            AddGraphEdge(edge);
        }
    }

    /// <summary>
    /// Adds one predecessor relationship.
    /// </summary>
    /// <param name="sourceSpeciesId">The predecessor species identifier.</param>
    /// <param name="targetSpeciesId">The destination species identifier.</param>
    /// <param name="source">The predecessor snapshot carrying relationship metadata.</param>
    private void AddEdge(string sourceSpeciesId, string targetSpeciesId, EvolutionTargetSnapshot source)
    {
        EvolutionGraphEdge edge = new(sourceSpeciesId, targetSpeciesId, source.EffectiveMethods, source.ComponentSide);
        AddGraphEdge(edge);
    }

    /// <summary>
    /// Adds one deduplicated edge and updates the undirected neighborhood index.
    /// </summary>
    /// <param name="edge">The directed graph relationship.</param>
    private void AddGraphEdge(EvolutionGraphEdge edge)
    {
        if (!_edges.TryAdd(edge.Key, edge))
            return;

        AddNeighbor(edge.SourceSpeciesId, edge.TargetSpeciesId);
        AddNeighbor(edge.TargetSpeciesId, edge.SourceSpeciesId);
    }

    /// <summary>
    /// Adds one neighbor to the graph traversal index.
    /// </summary>
    /// <param name="speciesId">The indexed species identifier.</param>
    /// <param name="neighborSpeciesId">The directly connected species identifier.</param>
    private void AddNeighbor(string speciesId, string neighborSpeciesId)
    {
        if (!_neighbors.TryGetValue(speciesId, out HashSet<string>? neighbors))
        {
            neighbors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _neighbors[speciesId] = neighbors;
        }

        neighbors.Add(neighborSpeciesId);
    }

    /// <summary>
    /// Gets all currently known nodes directly connected to one graph node.
    /// </summary>
    /// <param name="speciesId">The graph node identifier.</param>
    /// <returns>The distinct neighboring node identifiers.</returns>
    private IReadOnlyList<string> GetRelatedSpeciesIds(string speciesId)
        => _neighbors.TryGetValue(speciesId, out HashSet<string>? related) ? [.. related] : [];

    /// <summary>
    /// Gets the loaded node identities shown by the focused or all-loaded scope.
    /// </summary>
    /// <returns>The visible species identifiers.</returns>
    private HashSet<string> GetVisibleSpeciesIds()
    {
        if (_showAllLoaded)
            return new HashSet<string>(_nodes.Keys, StringComparer.OrdinalIgnoreCase);

        string originSpeciesId = _focusedSpeciesId ?? GraphRootId;
        HashSet<string> visible = new(StringComparer.OrdinalIgnoreCase) { originSpeciesId };
        Queue<(string SpeciesId, int Distance)> pending = new();
        pending.Enqueue((originSpeciesId, 0));
        while (pending.Count > 0)
        {
            (string speciesId, int distance) = pending.Dequeue();
            if (distance >= _expansionDepth)
                continue;

            foreach (string relatedSpeciesId in GetRelatedSpeciesIds(speciesId))
            {
                if (visible.Add(relatedSpeciesId))
                    pending.Enqueue((relatedSpeciesId, distance + 1));
            }
        }

        visible.IntersectWith(_nodes.Keys);
        return visible;
    }

    /// <summary>
    /// Switches between the selected bounded neighborhood and every loaded node.
    /// </summary>
    /// <param name="showAll">Whether every loaded node should be included.</param>
    private void ToggleGraphScope(bool showAll)
        => _showAllLoaded = showAll;

    /// <summary>
    /// Single row can collapse an overflowing level or a level split by reachability.
    /// </summary>
    /// <param name="nodes">The nodes in the current graph scope.</param>
    /// <param name="reachableIds">The visible species with executable routes.</param>
    /// <returns>Whether the expanded layout shows multiple ranges in any level.</returns>
    private bool HasMultipleRanges(IReadOnlyList<EvolutionTargetSnapshot> nodes, IReadOnlySet<string> reachableIds)
    {
        int rowSize = Math.Clamp(_nodesPerRow, EvolutionGraphSettings.MinimumNodesPerRow, EvolutionGraphSettings.MaximumNodesPerRow);
        return nodes.GroupBy(node => node.StageLevel).Any(level => level.Count() > rowSize
            || (GroupedReachabilityMode && level.Any(node => reachableIds.Contains(node.SpeciesId))
                && level.Any(node => !reachableIds.Contains(node.SpeciesId))));
    }

    /// <summary>
    /// Switches between all physical BST rows and one selected range per logical level.
    /// </summary>
    /// <param name="singleRow">Whether each logical level should display one range.</param>
    private void ToggleRowMode(bool singleRow)
        => _compactRows = singleRow;

    /// <summary>
    /// Selects a reachability presentation, completing the shared classification when required.
    /// </summary>
    /// <param name="mode">The requested graph presentation.</param>
    /// <returns>A task representing any required bounded classification requests.</returns>
    private async Task SetReachabilityModeAsync(ReachabilityDisplayMode mode)
    {
        if (mode == _reachabilityMode)
            return;

        if (mode == ReachabilityDisplayMode.All || ObtainabilityCoversCurrentGraph)
        {
            _reachabilityMode = mode;
            return;
        }

        if (_obtainabilityLoading || !CanCheckConnections)
            return;

        await LoadObtainabilityAsync(mode);
    }

    /// <summary>
    /// Renews foreground priority while loading the shared calculation and optionally activates one availability view when complete.
    /// </summary>
    /// <param name="completedMode">The availability view to activate after a current complete result, or null to retain the current view.</param>
    /// <returns>A task representing the progressive snapshots.</returns>
    private async Task LoadObtainabilityAsync(ReachabilityDisplayMode? completedMode)
    {
        if (_obtainabilityLoading || !CanCheckConnections)
            return;

        _obtainabilityLoading = true;
        _obtainabilityError = null;
        CancellationTokenSource cancellation = new();
        _obtainabilityCancellation = cancellation;
        try
        {
            while (true)
            {
                IReadOnlyList<string> graphEvolutionEdgeKeys = GetObtainabilityEvolutionEdgeKeys();
                IReadOnlyList<string> graphSpeciesIds = [.. _nodes.Keys];
                PokemonObtainabilityResponsePayload response = DebugMode
                    ? await Connection.AdvanceDebugPokemonObtainabilityAsync(speciesIds: graphSpeciesIds, evolutionEdgeKeys: graphEvolutionEdgeKeys, foreground: true, cancellationToken: cancellation.Token)
                    : await Connection.AdvancePokemonObtainabilityAsync(Recipe!, speciesIds: graphSpeciesIds, evolutionEdgeKeys: graphEvolutionEdgeKeys, foreground: true, cancellationToken: cancellation.Token);

                cancellation.Token.ThrowIfCancellationRequested();

                if (response.ObtainableEvolutionEdgeKeys.Any(key => !graphEvolutionEdgeKeys.Contains(key, StringComparer.OrdinalIgnoreCase)))
                    throw new TrackerProtocolException("The obtainability response returned an evolution connection that the graph did not request.");

                _obtainabilityProgress = response;
                _classifiedEvolutionEdgeKeys.Clear();
                _classifiedEvolutionEdgeKeys.UnionWith(graphEvolutionEdgeKeys);
                _executableEvolutionEdgeKeys.Clear();
                _executableEvolutionEdgeKeys.UnionWith(response.ObtainableEvolutionEdgeKeys);
                UpdateNodeObtainability(graphSpeciesIds, response.ObtainableSpeciesIds, response.PartnerOnlySpeciesIds, response.Complete);
                await InvokeAsync(StateHasChanged);
                cancellation.Token.ThrowIfCancellationRequested();
                if (response.Complete && ObtainabilityCoversCurrentGraph)
                    break;

                if (!response.Complete)
                    await Task.Delay(50, cancellation.Token);
            }

            if (completedMode is not null)
                _reachabilityMode = completedMode.Value;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException)
        {
            if (ReferenceEquals(_obtainabilityCancellation, cancellation))
                _obtainabilityError = exception.Message;
        }
        finally
        {
            bool ownsLoadingState = ReferenceEquals(_obtainabilityCancellation, cancellation);
            if (ownsLoadingState)
            {
                _obtainabilityCancellation = null;
                _obtainabilityLoading = false;
            }

            cancellation.Dispose();
            if (ownsLoadingState && !_disposed)
                await InvokeAsync(StateHasChanged);
        }
    }

    /// <summary>
    /// Orders graph relationships so the game queues lower-strength sources before targets that they can prove obtainable.
    /// </summary>
    /// <returns>The current stable relationship keys in reverse source-strength order expected by the game's priority queue.</returns>
    private IReadOnlyList<string> GetObtainabilityEvolutionEdgeKeys()
    {
        return [.. _edges.Values
            .OrderByDescending(edge => _nodes.TryGetValue(edge.SourceSpeciesId, out EvolutionTargetSnapshot? source) ? source.BaseStatTotal : int.MaxValue)
            .ThenByDescending(edge => edge.SourceSpeciesId, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(edge => edge.TargetSpeciesId, StringComparer.OrdinalIgnoreCase)
            .Select(edge => edge.Key)];
    }

    /// <summary>
    /// Replaces stale graph-node status snapshots with the latest shared obtainability result.
    /// </summary>
    /// <param name="requestedSpeciesIds">The node identifiers included in the request.</param>
    /// <param name="obtainableSpeciesIds">The requested identifiers currently backed by a valid path.</param>
    /// <param name="partnerOnlySpeciesIds">The requested identifiers obtainable only as partners.</param>
    /// <param name="complete">Whether every requested node has received its final classification.</param>
    private void UpdateNodeObtainability(IReadOnlyList<string> requestedSpeciesIds, IReadOnlyList<string> obtainableSpeciesIds, IReadOnlyList<string> partnerOnlySpeciesIds, bool complete)
    {
        HashSet<string> obtainable = new(obtainableSpeciesIds.Select(value => value.Split(':', 2)[0]), StringComparer.OrdinalIgnoreCase);
        HashSet<string> partnerOnly = new(partnerOnlySpeciesIds.Select(value => value.Split(':', 2)[0]), StringComparer.OrdinalIgnoreCase);
        foreach (string requestedSpeciesId in requestedSpeciesIds)
        {
            if (!_nodes.TryGetValue(requestedSpeciesId, out EvolutionTargetSnapshot? node))
                continue;

            PokemonObtainabilityStatus status = obtainable.Contains(requestedSpeciesId.Split(':', 2)[0])
                ? PokemonObtainabilityStatus.Obtainable
                : complete ? PokemonObtainabilityStatus.Unobtainable : PokemonObtainabilityStatus.Calculating;

            bool viaPartner = status == PokemonObtainabilityStatus.Obtainable && partnerOnly.Contains(requestedSpeciesId.Split(':', 2)[0]);
            if (node.ObtainabilityStatus == status && node.PartnerOnly == viaPartner)
                continue;

            _nodes[requestedSpeciesId] = new EvolutionTargetSnapshot
            {
                SpeciesId = node.SpeciesId,
                SpeciesName = node.SpeciesName,
                SpritePath = node.SpritePath,
                Types = node.Types,
                CombatPartner = node.CombatPartner,
                BaseStatTotal = node.BaseStatTotal,
                StageLevel = node.StageLevel,
                ComponentSide = node.ComponentSide,
                EffectiveMethods = node.EffectiveMethods,
                ObtainabilityStatus = status,
                PartnerOnly = viaPartner
            };
        }
    }

    /// <summary>
    /// Builds the graph-specific node set from executable evolution relationships inside one visible scope.
    /// </summary>
    /// <param name="visibleSpeciesIds">The species currently included by the graph scope.</param>
    /// <returns>The visible species participating in at least one executable relationship.</returns>
    private HashSet<string> GetEvolutionReachableSpeciesIds(IReadOnlySet<string> visibleSpeciesIds)
    {
        HashSet<string> reachableSpeciesIds = new(StringComparer.OrdinalIgnoreCase);
        foreach (EvolutionGraphEdge edge in _edges.Values)
        {
            if (!_executableEvolutionEdgeKeys.Contains(edge.Key) || !visibleSpeciesIds.Contains(edge.SourceSpeciesId) || !visibleSpeciesIds.Contains(edge.TargetSpeciesId))
                continue;

            reachableSpeciesIds.Add(edge.SourceSpeciesId);
            reachableSpeciesIds.Add(edge.TargetSpeciesId);
        }

        return reachableSpeciesIds;
    }

    /// <summary>
    /// Updates the status count after compact range selection changes rendered nodes.
    /// </summary>
    /// <param name="count">The number of graph nodes currently rendered.</param>
    private void HandleVisibleNodeCountChanged(int count)
        => _displayedNodeCount = count;

    /// <summary>
    /// Gets whether the configured neighborhood around one node contains incomplete data.
    /// </summary>
    /// <param name="originSpeciesId">The selected neighborhood center.</param>
    /// <returns>Whether selecting the node should start another request.</returns>
    private bool NeedsExpansion(string originSpeciesId)
    {
        Queue<(string SpeciesId, int Distance)> pending = new();
        HashSet<string> queued = [with(StringComparer.OrdinalIgnoreCase), originSpeciesId];
        pending.Enqueue((originSpeciesId, 0));
        while (pending.Count > 0)
        {
            (string speciesId, int distance) = pending.Dequeue();
            if (distance >= _expansionDepth)
                continue;

            if (!_expandedNodes.Contains(speciesId))
                return true;

            if (distance + 1 >= _expansionDepth)
                continue;

            foreach (string relatedSpeciesId in GetRelatedSpeciesIds(speciesId))
            {
                if (queued.Add(relatedSpeciesId))
                    pending.Enqueue((relatedSpeciesId, distance + 1));
            }
        }

        return false;
    }

    /// <summary>
    /// Validates that one page can safely advance the progressive lookup.
    /// </summary>
    /// <param name="response">The page returned by the game.</param>
    /// <param name="expectedOffset">The offset requested by the tracker.</param>
    private static void ValidatePage(EvolutionPredecessorSearchResponsePayload response, int expectedOffset)
    {
        if (response.Offset != expectedOffset)
            throw new TrackerProtocolException("The evolution predecessor response returned an unexpected offset.");

        if (response.Continuation != EvolutionPredecessorContinuation.Complete && (response.NextOffset is null || response.NextOffset <= expectedOffset))
            throw new TrackerProtocolException("The evolution predecessor response cannot advance to another page.");
    }

    /// <summary>
    /// Retries the progressive graph lookup from its first page.
    /// </summary>
    /// <returns>A task representing the retry.</returns>
    private Task RetryAsync()
        => StartNeighborhoodExpansionAsync(_expansionOriginSpeciesId ?? GraphRootId);

    /// <summary>
    /// Selects the emphasized branch and fills its configured missing neighborhood.
    /// </summary>
    /// <param name="speciesId">The focused species identifier.</param>
    /// <returns>A task representing any required bounded expansion.</returns>
    private async Task FocusPokemonAsync(string speciesId)
    {
        _focusedSpeciesId = speciesId;
        await InvokeAsync(StateHasChanged);
        if (DebugMode && !speciesId.Equals(SpeciesId, StringComparison.OrdinalIgnoreCase) && !Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonAllActive))
            return;

        await StartNeighborhoodExpansionAsync(speciesId);
    }

    /// <summary>
    /// Focuses the next loaded species that must be acquired as its partner.
    /// </summary>
    /// <returns>A task representing selection and loading the new focus neighborhood.</returns>
    private async Task FocusNextPartnerOnlyAsync()
    {
        string[] ids = [.. _nodes.Values.Where(node => node.PartnerOnly).OrderBy(node => node.SpeciesName, StringComparer.CurrentCultureIgnoreCase).ThenBy(node => node.SpeciesId, StringComparer.OrdinalIgnoreCase).Select(node => node.SpeciesId)];
        if (ids.Length > 0)
            await FocusPokemonAsync(ids[(Array.IndexOf(ids, _focusedSpeciesId) + 1) % ids.Length]);
    }

    /// <summary>
    /// Switches the native tracker between its compact window and the current monitor.
    /// </summary>
    /// <returns>A task representing the native window operation.</returns>
    private async Task ToggleMaximizedAsync()
        => _maximized = await WindowService.ToggleMaximizedAsync();

    /// <summary>
    /// Cancels pending predecessor work and closes the dialog.
    /// </summary>
    /// <returns>A task representing callback delivery.</returns>
    private async Task CloseAsync()
    {
        CancelLoading();
        await RestoreWindowAsync();
        await Closed.InvokeAsync();
    }

    /// <summary>
    /// Cancels loading, closes the dialog, and navigates to one graph node.
    /// </summary>
    /// <param name="speciesId">The selected species identifier.</param>
    /// <returns>A task representing callback delivery.</returns>
    private async Task SelectPokemonAsync(string speciesId)
    {
        CancelLoading();
        await RestoreWindowAsync();
        await Closed.InvokeAsync();
        await Selected.InvokeAsync(speciesId);
    }

    /// <summary>
    /// Cancels the active progressive request, if any.
    /// </summary>
    private void CancelLoading()
    {
        _loadCancellation?.Cancel();
        _obtainabilityCancellation?.Cancel();
    }

    /// <summary>
    /// Restores the compact tracker window when this dialog expanded it.
    /// </summary>
    /// <returns>A task representing the native window operation.</returns>
    private async Task RestoreWindowAsync()
    {
        if (!_maximized)
            return;

        await WindowService.RestoreAsync();
        _maximized = false;
    }

    /// <summary>
    /// Holds the graph data shared by the controls and canvas during a single render.
    /// </summary>
    /// <remarks>
    /// Constructs a view of one filtered neighborhood.
    /// </remarks>
    /// <param name="Nodes">The species displayed on the canvas.</param>
    /// <param name="Edges">The relationships allowed by the selected display mode.</param>
    /// <param name="ReachableIds">The visible species participating in executable relationships.</param>
    private sealed record GraphView(IReadOnlyList<EvolutionTargetSnapshot> Nodes, IReadOnlyList<EvolutionGraphEdge> Edges, IReadOnlySet<string> ReachableIds);

    /// <summary>
    /// Controls how the evolution graph displays species and routes based on reachability.
    /// </summary>
    private enum ReachabilityDisplayMode
    {
        /// <summary>
        /// Shows all species and routes in the current graph scope.
        /// </summary>
        All = 0,

        /// <summary>
        /// Keeps unreachable species in separate rows and shows only executable routes.
        /// </summary>
        Grouped = 1,

        /// <summary>
        /// Shows only reachable species and the executable routes between them.
        /// </summary>
        ReachableOnly = 2
    }
}
