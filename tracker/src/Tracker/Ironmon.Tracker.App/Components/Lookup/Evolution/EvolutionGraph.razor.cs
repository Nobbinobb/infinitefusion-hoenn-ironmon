using System.Globalization;
using Ironmon.Tracker.App.Components.Common.Sprites;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Ironmon.Tracker.App.Components.Lookup.Evolution;

/// <summary>
/// Renders a staged generated evolution graph on a pannable and zoomable canvas.
/// </summary>
public partial class EvolutionGraph : IAsyncDisposable
{
    /// <summary>
    /// Gets or sets the authorized partner navigation for the focused graph.
    /// </summary>
    [Parameter]
    public RenderFragment? PartnerFinder { get; set; }

    private const string _unavailableConnection = "unavailable";
    private const string _activeConnection = "active";
    private const string _faintConnection = "faint";
    private const double _canvasMinimumHeight = 430;
    private const double _canvasMinimumWidth = 620;
    private const double _canvasPadding = 40;
    private const double _maximumScale = 2;
    private const double _minimumScale = 0.35;
    private const double _levelBandGap = 24;
    private const double _levelBandPadding = 39;
    private const double _nodeGap = 15;
    private const double _nodeHeight = 56;
    private const double _nodeWidth = 142;
    private const double _rangeButtonGap = 8;
    private const double _rangeButtonHeight = 24;
    private const double _rangeButtonWidth = 124;
    private const double _rangeSelectorGap = 16;
    private const double _rowGap = 96;
    private const double _zoomStep = 1.16;
    private static readonly bool[] _connectionLayers = [false, true];
    private readonly string _activeArrowMarkerId = $"evolution-arrow-active-{Guid.NewGuid():N}";
    private readonly string _unavailableArrowMarkerId = $"evolution-arrow-unavailable-{Guid.NewGuid():N}";
    private readonly string _faintArrowMarkerId = $"evolution-arrow-faint-{Guid.NewGuid():N}";
    private readonly Dictionary<int, int> _activePageIndexes = [];
    private readonly Dictionary<int, IReadOnlyList<IReadOnlyList<EvolutionTargetSnapshot>>> _levelPages = [];
    private readonly Dictionary<string, (int Level, int PageIndex)> _nodePageIndexes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, EvolutionTargetSnapshot> _nodeLookup = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(int Level, int PageIndex), int> _portalCounts = [];
    private readonly Dictionary<string, (double X, double Y)> _positions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _incomingOffsets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(int Level, int PageIndex), (double X, double Y)> _rangePositions = [];
    private readonly Dictionary<(int Level, int PageIndex), string> _rangeLabels = [];
    private readonly Dictionary<(int Level, int PageIndex), string> _rangeTitles = [];
    private ElementReference _viewport;
    private IReadOnlyList<(int Level, int PageIndex, double X, double Y)> _expandedRangeLabels = [];
    private IReadOnlyList<(int Level, double Top, double Height)> _levelBands = [];
    private IReadOnlyList<EvolutionTargetSnapshot> _orderedNodes = [];
    private IReadOnlyList<(string Key, string VisibleSpeciesId, int HiddenLevel, int HiddenPageIndex, bool HiddenIsSource, int Count, bool Active, bool Available)> _portalConnections = [];
    private IReadOnlyList<EvolutionGraphEdge> _visibleEdges = [];
    private IReadOnlyList<EvolutionTargetSnapshot> _visibleNodes = [];
    private bool _observedCompactRows;
    private string? _observedFocusSpeciesId;
    private int _observedViewportRevision = -1;
    private int _reportedVisibleNodeCount = -1;
    private double _canvasHeight;
    private double _canvasWidth;
    private double _focusX;
    private double _focusY;
    private (double X, double Y)? _previousFocusPosition;
    private bool _geometryChanged = true;
    private bool _viewNeedsReset = true;

    /// <summary>
    /// Gets or initializes browser interaction services.
    /// </summary>
    [Inject]
    private IJSRuntime JavaScript { get; set; } = null!;

    /// <summary>
    /// Gets or sets the selected graph node.
    /// </summary>
    [Parameter]
    public EvolutionTargetSnapshot Current { get; set; } = null!;

    /// <summary>
    /// Gets or sets all progressively loaded graph nodes.
    /// </summary>
    [Parameter]
    public IReadOnlyList<EvolutionTargetSnapshot> Nodes { get; set; } = [];

    /// <summary>
    /// Gets or sets all progressively loaded graph relationships.
    /// </summary>
    [Parameter]
    public IReadOnlyList<EvolutionGraphEdge> Edges { get; set; } = [];

    /// <summary>
    /// Gets or sets whether graph nodes can select an emphasized branch.
    /// </summary>
    [Parameter]
    public bool BranchSelectionEnabled { get; set; }

    /// <summary>
    /// Gets or sets the branch currently emphasized in the graph.
    /// </summary>
    [Parameter]
    public string? FocusedSpeciesId { get; set; }

    /// <summary>
    /// Gets or sets the connected game installation directory.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the callback invoked when a graph node is opened.
    /// </summary>
    [Parameter]
    public EventCallback<string> Selected { get; set; }

    /// <summary>
    /// Gets or sets the callback that opens the combat partner's evolution graph in the current dialog.
    /// </summary>
    [Parameter]
    public EventCallback<PokemonRelationSnapshot> PartnerSelected { get; set; }

    /// <summary>
    /// Gets or sets the callback invoked when a graph branch is focused.
    /// </summary>
    [Parameter]
    public EventCallback<string> Focused { get; set; }

    /// <summary>
    /// Gets or sets the revision that resets the viewport for a newly opened graph.
    /// </summary>
    [Parameter]
    public int ViewportRevision { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of nodes displayed in one physical row.
    /// </summary>
    [Parameter]
    public int NodesPerRow { get; set; } = EvolutionGraphSettings.DefaultNodesPerRow;

    /// <summary>
    /// Gets or sets whether each logical level displays one selectable BST range.
    /// </summary>
    [Parameter]
    public bool CompactRows { get; set; }

    /// <summary>
    /// Gets or sets whether nodes should be grouped and styled by executable evolution reachability.
    /// </summary>
    [Parameter]
    public bool ReachabilityViewActive { get; set; }

    /// <summary>
    /// Gets or sets the stable identifiers participating in executable evolution relationships in the current graph view.
    /// </summary>
    [Parameter]
    public IReadOnlySet<string> ReachableSpeciesIds { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the routes that have been checked and found unusable for the represented run.
    /// </summary>
    [Parameter]
    public IReadOnlySet<string>? UnavailableEdgeKeys { get; set; }

    /// <summary>
    /// Gets or sets the callback invoked when the number of rendered graph nodes changes.
    /// </summary>
    [Parameter]
    public EventCallback<int> VisibleNodeCountChanged { get; set; }

    /// <summary>
    /// Gets the current canvas dimensions.
    /// </summary>
    private string CanvasStyle => string.Create(CultureInfo.InvariantCulture, $"width: {_canvasWidth:0.##}px; height: {_canvasHeight:0.##}px;");

    /// <summary>
    /// Gets the SVG coordinate system.
    /// </summary>
    private string SvgViewBox => string.Create(CultureInfo.InvariantCulture, $"0 0 {_canvasWidth:0.##} {_canvasHeight:0.##}");

    /// <summary>
    /// Gets one route badge per related visible Pokémon, collecting reciprocal connections under the same card.
    /// </summary>
    private IEnumerable<IGrouping<string, EvolutionGraphEdge>> VisibleRouteLabels => _visibleEdges.Where(ShouldShowLabel).GroupBy(edge => IsFocused(edge.TargetSpeciesId) ? edge.SourceSpeciesId : edge.TargetSpeciesId, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Releases browser event handlers when the graph leaves the render tree.
    /// </summary>
    /// <returns>A value task representing browser cleanup.</returns>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await JavaScript.InvokeVoidAsync("ironmonEvolutionGraph.dispose", _viewport);
        }
        catch (JSDisconnectedException)
        {
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Recalculates staged rows while retaining the current pan and zoom during progressive loading.
    /// </summary>
    protected override async Task OnParametersSetAsync()
    {
        string focusSpeciesId = FocusedSpeciesId ?? Current.SpeciesId;
        bool focusChanged = _observedFocusSpeciesId != focusSpeciesId;
        bool compactRowsChanged = _observedCompactRows != CompactRows;
        if (focusChanged)
            _previousFocusPosition = _positions.TryGetValue(focusSpeciesId, out var previous) ? (previous.X + _nodeWidth / 2, previous.Y + _nodeHeight / 2) : null;

        UpdateRelatedSpecies();
        _orderedNodes = [.. Nodes.OrderBy(node => node.StageLevel).ThenBy(node => node.BaseStatTotal).ThenBy(node => node.SpeciesName, StringComparer.CurrentCultureIgnoreCase).ThenBy(node => node.SpeciesId, StringComparer.OrdinalIgnoreCase)];
        BuildLayout(focusChanged || compactRowsChanged);
        _geometryChanged = true;
        if (_observedViewportRevision != ViewportRevision)
            _viewNeedsReset = true;

        _observedFocusSpeciesId = focusSpeciesId;
        _observedViewportRevision = ViewportRevision;
        _observedCompactRows = CompactRows;
        if (_reportedVisibleNodeCount != _visibleNodes.Count)
        {
            _reportedVisibleNodeCount = _visibleNodes.Count;
            await VisibleNodeCountChanged.InvokeAsync(_visibleNodes.Count);
        }
    }

    /// <summary>
    /// Updates the viewport anchor after nodes move or the user selects a different branch.
    /// </summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task representing viewport measurement.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_geometryChanged)
            return;

        bool resetView = _viewNeedsReset;
        _geometryChanged = false;
        _viewNeedsReset = false;
        try
        {
            bool focusVisible = _positions.ContainsKey(FocusedSpeciesId ?? Current.SpeciesId);
            await JavaScript.InvokeVoidAsync("ironmonEvolutionGraph.update", _viewport, _canvasWidth, _observedFocusSpeciesId, _focusX, _focusY, focusVisible, _previousFocusPosition?.X, _previousFocusPosition?.Y, _minimumScale, _maximumScale, resetView);
        }
        catch (JSException)
        {
        }
    }

    /// <summary>
    /// Gets whether one node is the branch currently emphasized by the user.
    /// </summary>
    /// <param name="speciesId">The node species identifier.</param>
    /// <returns>Whether the node is focused.</returns>
    private bool IsFocused(string speciesId)
        => speciesId.Equals(FocusedSpeciesId ?? Current.SpeciesId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets whether one node should use the normal evolution-reachable treatment.
    /// </summary>
    /// <param name="speciesId">The stable species identifier.</param>
    /// <returns>Whether the reachability view is disabled or the species participates in an executable evolution relationship.</returns>
    private bool IsReachable(string speciesId)
        => !ReachabilityViewActive || ReachableSpeciesIds.Contains(speciesId);

    /// <summary>
    /// Looks up the source component responsible for a displayed fusion route.
    /// </summary>
    /// <param name="edge">The head or body evolution route.</param>
    /// <returns>The component name, or null when the source sprite has no available component data.</returns>
    private string? GetRouteComponentName(EvolutionGraphEdge edge)
    {
        var components = LocalSpriteComponentsLoader.Load(GameRoot, _nodeLookup.GetValueOrDefault(edge.SourceSpeciesId)?.SpritePath);
        return edge.ComponentSide == EvolutionCandidateSide.Head ? components?.Head.Name : components?.Body.Name;
    }

    /// <summary>
    /// Gets whether one relationship belongs to the focused branch.
    /// </summary>
    /// <param name="edge">The graph relationship.</param>
    /// <returns>Whether the relationship should use the accent treatment.</returns>
    private bool IsActive(EvolutionGraphEdge edge)
        => !BranchSelectionEnabled || IsFocused(edge.SourceSpeciesId) || IsFocused(edge.TargetSpeciesId);

    /// <summary>
    /// Gets whether one relationship requirement should be shown.
    /// </summary>
    /// <param name="edge">The graph relationship.</param>
    /// <returns>Whether the label belongs to the selected branch.</returns>
    private bool ShouldShowLabel(EvolutionGraphEdge edge)
        => IsActive(edge) && IsReachable(edge.SourceSpeciesId) && IsReachable(edge.TargetSpeciesId);

    /// <summary>
    /// Gets the positioned style for one node.
    /// </summary>
    /// <param name="speciesId">The node species identifier.</param>
    /// <returns>The invariant CSS position.</returns>
    private string GetNodeStyle(string speciesId)
    {
        (double x, double y) = _positions[speciesId];
        return string.Create(CultureInfo.InvariantCulture, $"left: {x:0.##}px; top: {y:0.##}px; width: {_nodeWidth:0.##}px; height: {_nodeHeight:0.##}px;");
    }

    /// <summary>
    /// Gets the positioned style for one logical level band.
    /// </summary>
    /// <param name="top">The band's vertical canvas coordinate.</param>
    /// <param name="height">The band's canvas height.</param>
    /// <returns>The invariant CSS position.</returns>
    private string GetLevelBandStyle(double top, double height)
        => string.Create(CultureInfo.InvariantCulture, $"top: {top:0.##}px; width: {_canvasWidth:0.##}px; height: {height:0.##}px;");

    /// <summary>
    /// Gets the positioned style for one BST range label or selector.
    /// </summary>
    /// <param name="x">The horizontal canvas coordinate.</param>
    /// <param name="y">The vertical canvas coordinate.</param>
    /// <returns>The invariant CSS position.</returns>
    private static string GetRangeStyle(double x, double y)
        => string.Create(CultureInfo.InvariantCulture, $"left: {x:0.##}px; top: {y:0.##}px; width: {_rangeButtonWidth:0.##}px; height: {_rangeButtonHeight:0.##}px;");

    /// <summary>
    /// Gets the display label for one stable BST-ordered range.
    /// </summary>
    /// <param name="level">The logical graph level.</param>
    /// <param name="pageIndex">The zero-based range index.</param>
    /// <returns>The localized BST range label.</returns>
    private string GetRangeLabel(int level, int pageIndex)
        => _rangeLabels[(level, pageIndex)];

    /// <summary>
    /// Gets the descriptive tooltip for one stable BST-ordered range.
    /// </summary>
    /// <param name="level">The logical graph level.</param>
    /// <param name="pageIndex">The zero-based range index.</param>
    /// <returns>The localized range description.</returns>
    private string GetRangeTitle(int level, int pageIndex)
        => _rangeTitles[(level, pageIndex)];

    /// <summary>
    /// Gets whether one compact BST range is displayed.
    /// </summary>
    /// <param name="level">The logical graph level.</param>
    /// <param name="pageIndex">The zero-based range index.</param>
    /// <returns>Whether the range is active.</returns>
    private bool IsRangeActive(int level, int pageIndex)
        => _activePageIndexes.TryGetValue(level, out int activePageIndex) && activePageIndex == pageIndex;

    /// <summary>
    /// Gets whether one BST range contains evolution-reachable nodes or reachability grouping is disabled.
    /// </summary>
    /// <param name="level">The logical graph level.</param>
    /// <param name="pageIndex">The zero-based range index.</param>
    /// <returns>Whether the range uses the normal reachable treatment.</returns>
    private bool IsRangeReachable(int level, int pageIndex)
        => !ReachabilityViewActive || _levelPages[level][pageIndex].Any(node => IsReachable(node.SpeciesId));

    /// <summary>
    /// Gets whether one BST range contains the graph's focused Pokemon.
    /// </summary>
    /// <param name="level">The logical graph level.</param>
    /// <param name="pageIndex">The zero-based range index.</param>
    /// <returns>Whether the range contains the focused Pokemon.</returns>
    private bool IsFocusRange(int level, int pageIndex)
    {
        string focusSpeciesId = FocusedSpeciesId ?? Current.SpeciesId;
        return _nodePageIndexes.TryGetValue(focusSpeciesId, out (int Level, int PageIndex) location) && location.Level == level && location.PageIndex == pageIndex;
    }

    /// <summary>
    /// Gets the number of currently represented hidden connections for one range portal.
    /// </summary>
    /// <param name="level">The logical graph level.</param>
    /// <param name="pageIndex">The zero-based range index.</param>
    /// <returns>The hidden connection count.</returns>
    private int GetPortalCount(int level, int pageIndex)
        => _portalCounts.GetValueOrDefault((level, pageIndex));

    /// <summary>
    /// Selects one BST range without changing the focused Pokemon.
    /// </summary>
    /// <param name="level">The logical graph level.</param>
    /// <param name="pageIndex">The zero-based range index.</param>
    /// <returns>A task representing visible-count notification.</returns>
    private async Task SelectRangeAsync(int level, int pageIndex)
    {
        if (!_levelPages.TryGetValue(level, out IReadOnlyList<IReadOnlyList<EvolutionTargetSnapshot>>? pages) || pageIndex < 0 || pageIndex >= pages.Count || IsRangeActive(level, pageIndex))
            return;

        _activePageIndexes[level] = pageIndex;
        BuildLayout(selectFocusRanges: false);
        _geometryChanged = true;
        if (_reportedVisibleNodeCount != _visibleNodes.Count)
        {
            _reportedVisibleNodeCount = _visibleNodes.Count;
            await VisibleNodeCountChanged.InvokeAsync(_visibleNodes.Count);
        }
    }

    /// <summary>
    /// Gets the curved connector between one visible Pokemon and a hidden BST range portal.
    /// </summary>
    /// <param name="connection">The aggregated compact connection.</param>
    /// <returns>The SVG path.</returns>
    private string GetPortalPath((string Key, string VisibleSpeciesId, int HiddenLevel, int HiddenPageIndex, bool HiddenIsSource, int Count, bool Active, bool Available) connection)
    {
        (double nodeX, double nodeY) = _positions[connection.VisibleSpeciesId];
        (double portalX, double portalY) = _rangePositions[(connection.HiddenLevel, connection.HiddenPageIndex)];
        double nodeCenterX = nodeX + (_nodeWidth / 2);
        double nodeCenterY = nodeY + (_nodeHeight / 2);
        double portalCenterX = portalX + (_rangeButtonWidth / 2);
        double portalCenterY = portalY + (_rangeButtonHeight / 2);
        double nodeAnchorY = portalCenterY >= nodeCenterY ? nodeY + _nodeHeight : nodeY;
        double startX = connection.HiddenIsSource ? portalCenterX : nodeCenterX;
        double startY = connection.HiddenIsSource ? portalCenterY : nodeAnchorY;
        double endX = connection.HiddenIsSource ? nodeCenterX : portalCenterX;
        double endY = connection.HiddenIsSource ? nodeAnchorY : portalCenterY;
        double middleY = (startY + endY) / 2;
        return FormatPath(startX, startY, startX, middleY, endX, middleY, endX, endY);
    }

    /// <summary>
    /// Gets the curved connector for one directed relationship.
    /// </summary>
    /// <param name="edge">The graph relationship.</param>
    /// <returns>The SVG path.</returns>
    private string GetPath(EvolutionGraphEdge edge)
    {
        (double sourceX, double sourceY) = _positions[edge.SourceSpeciesId];
        (double targetX, double targetY) = _positions[edge.TargetSpeciesId];
        double startX = sourceX + (_nodeWidth / 2);
        double endX = targetX + (_nodeWidth / 2) + _incomingOffsets.GetValueOrDefault(edge.Key);
        bool downward = targetY >= sourceY;
        double startY = sourceY + (downward ? _nodeHeight : 0);
        double endY = targetY + (downward ? -5 : _nodeHeight + 5);
        double middleY = (startY + endY) / 2;
        if (sourceX == targetX && Math.Abs(targetY - sourceY) > _nodeHeight + _rowGap
            && _positions.Values.Any(point => point.X == sourceX && point.Y > Math.Min(sourceY, targetY) && point.Y < Math.Max(sourceY, targetY)))
        {
            // Leave room for the intermediate node and its method label.
            double bypassX = sourceX - 24;
            double approachY = (startY + middleY) / 2;
            double departureY = (middleY + endY) / 2;
            string approach = FormatPath(startX, startY, startX, approachY, bypassX, approachY, bypassX, middleY);
            return string.Create(CultureInfo.InvariantCulture, $"{approach} S {endX:0.##} {departureY:0.##}, {endX:0.##} {endY:0.##}");
        }
        return FormatPath(startX, startY, startX, middleY, endX, middleY, endX, endY);
    }

    /// <summary>
    /// Positions the route requirements directly under the associated Pokémon in its column.
    /// </summary>
    /// <param name="speciesId">The related Pokémon displayed on the canvas.</param>
    /// <returns>The centered label position in canvas coordinates.</returns>
    private string GetLabelStyle(string speciesId)
    {
        var (x, y) = _positions[speciesId];
        return string.Create(CultureInfo.InvariantCulture, $"left: {x + _nodeWidth / 2:0.##}px; top: {y + _nodeHeight + 4:0.##}px;");
    }

    /// <summary>
    /// Orders compact range controls and supplies each range's hidden connection count.
    /// </summary>
    /// <returns>Positioned controls in level and page order.</returns>
    private IEnumerable<((int Level, int PageIndex) Key, (double X, double Y) Value, int PortalCount)> GetCompactRanges()
    {
        foreach (var range in _rangePositions.OrderBy(range => range.Key.Level).ThenBy(range => range.Key.PageIndex))
            yield return (range.Key, range.Value, GetPortalCount(range.Key.Level, range.Key.PageIndex));
    }

    /// <summary>
    /// Gets the visible connections for one layer so the focused branches always draw last.
    /// </summary>
    /// <param name="active">True for focused paths or false for the muted background.</param>
    /// <returns>Visible edges in the layer with their availability flags.</returns>
    private IEnumerable<(EvolutionGraphEdge Edge, bool Available)> GetVisibleConnections(bool active)
    {
        foreach (EvolutionGraphEdge edge in _visibleEdges)
        {
            if (IsActive(edge) == active)
                yield return (edge, UnavailableEdgeKeys?.Contains(edge.Key) != true);
        }
    }

    /// <summary>
    /// Gets the shared class for a full connection or a range portal.
    /// </summary>
    /// <param name="active">Whether the connection belongs to the selected node.</param>
    /// <param name="available">Whether the connection is usable or still being checked.</param>
    /// <returns>The line's CSS class.</returns>
    private static string GetConnectionClass(bool active, bool available)
    {
        return (active, available) switch
        {
            (true, false) => _unavailableConnection,
            (false, false) => _unavailableConnection + " " + _faintConnection,
            (true, true) => _activeConnection,
            _ => _faintConnection
        };
    }

    /// <summary>
    /// Gets the marker reference for one relationship treatment.
    /// </summary>
    /// <param name="active">Whether the relationship is active.</param>
    /// <param name="available">Whether the relationship is usable or still being checked.</param>
    /// <returns>The SVG marker reference.</returns>
    private string GetArrowMarkerReference(bool active, bool available)
        => $"url(#{(!available ? _unavailableArrowMarkerId : active ? _activeArrowMarkerId : _faintArrowMarkerId)})";

    /// <summary>
    /// Formats a cubic SVG connector path.
    /// </summary>
    /// <param name="startX">The starting horizontal coordinate.</param>
    /// <param name="startY">The starting vertical coordinate.</param>
    /// <param name="controlOneX">The first control-point horizontal coordinate.</param>
    /// <param name="controlOneY">The first control-point vertical coordinate.</param>
    /// <param name="controlTwoX">The second control-point horizontal coordinate.</param>
    /// <param name="controlTwoY">The second control-point vertical coordinate.</param>
    /// <param name="endX">The ending horizontal coordinate.</param>
    /// <param name="endY">The ending vertical coordinate.</param>
    /// <returns>The invariant SVG path.</returns>
    private static string FormatPath(double startX, double startY, double controlOneX, double controlOneY, double controlTwoX, double controlTwoY, double endX, double endY)
        => string.Create(CultureInfo.InvariantCulture, $"M {startX:0.##} {startY:0.##} C {controlOneX:0.##} {controlOneY:0.##}, {controlTwoX:0.##} {controlTwoY:0.##}, {endX:0.##} {endY:0.##}");

    /// <summary>
    /// Increases graph magnification around the viewport center.
    /// </summary>
    /// <returns>A task representing the browser transform.</returns>
    private Task ZoomInAsync()
        => ZoomAsync(_zoomStep);

    /// <summary>
    /// Decreases graph magnification around the viewport center.
    /// </summary>
    /// <returns>A task representing the browser transform.</returns>
    private Task ZoomOutAsync()
        => ZoomAsync(1 / _zoomStep);

    /// <summary>
    /// Returns to the graph's natural scale around the viewport center.
    /// </summary>
    /// <returns>A task representing the browser transform.</returns>
    private Task ResetZoomAsync() => ZoomAsync(null);

    /// <summary>
    /// Applies a relative zoom to the rendered graph.
    /// </summary>
    /// <param name="factor">The multiplier for the current magnification, or null for 100 percent.</param>
    /// <returns>A task representing the browser transform.</returns>
    private async Task ZoomAsync(double? factor)
    {
        const string zoomFunction = "ironmonEvolutionGraph.zoom";
        try
        {
            await JavaScript.InvokeVoidAsync(zoomFunction, _viewport, factor);
        }
        catch (JSDisconnectedException)
        {
        }
    }

    /// <summary>
    /// Fits every displayed card and BST range inside the graph viewport.
    /// </summary>
    /// <returns>A task representing viewport measurement.</returns>
    private async Task FitGraphAsync()
    {
        const string fitFunction = "ironmonEvolutionGraph.fit";
        try
        {
            await JavaScript.InvokeVoidAsync(fitFunction, _viewport);
        }
        catch (JSDisconnectedException)
        {
        }
    }

    /// <summary>
    /// Centers the selected node at the current zoom, revealing its range when hidden.
    /// </summary>
    /// <returns>A task representing viewport measurement.</returns>
    private async Task ResetViewAsync()
    {
        const string resetFunction = "ironmonEvolutionGraph.reset";
        try
        {
            if (CompactRows && _nodePageIndexes.TryGetValue(FocusedNode.SpeciesId, out var location))
                await SelectRangeAsync(location.Level, location.PageIndex);

            await JavaScript.InvokeVoidAsync(resetFunction, _viewport, _focusX, _focusY);
        }
        catch (JSDisconnectedException)
        {
        }
    }
}
