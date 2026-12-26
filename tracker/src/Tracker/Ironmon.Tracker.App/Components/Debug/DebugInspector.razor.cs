using Microsoft.AspNetCore.Components;
using Ironmon.Tracker.App.Components.Lookup;

namespace Ironmon.Tracker.App.Components.Debug;

/// <summary>
/// Coordinates combined current-Pokemon inspection, generated lookup, and run diagnostics.
/// </summary>
public partial class DebugInspector : IDisposable
{
    private DebugInspectorPage _selectedPage = DebugInspectorPage.Lookup;
    private PokemonInformationPage _selectedPokemonPage = PokemonInformationPage.Overview;
    private DebugPokemonInspectorSnapshot? _pokemon;
    private PokemonLookupSnapshot? _lookup;
    private DebugRunDiagnosticsSnapshot? _diagnostics;
    private IReadOnlyList<DebugInspectorPage> _visiblePages = [];
    private string _selectedTarget = DebugTargetIds.Player;
    private readonly NavigationHistory<string> _inspectionHistory = new();
    private string? _lastInspectedTarget;
    private string? _requestedLookupSpeciesId;
    private string? _error;
    private bool _loading;
    private bool _backgroundRefresh;
    private bool _targetInitialized;
    private bool _refreshPending;
    private CancellationTokenSource? _inspectionCancellation;
    private PlayerPokemonSnapshot? _observedPlayer;
    private long _accessRevision;
    private TrackerConnectionSnapshot? _observedConnection;
    private string? _developmentMemberId;

    private IReadOnlyList<EnemyPokemonSnapshot> _observedEnemies = [];

    /// <summary>
    /// Gets or sets whether this inspector supplies its own heading when hosted independently.
    /// </summary>
    [Parameter]
    public bool ShowHeading { get; set; } = true;

    /// <summary>
    /// Returns to diagnostic access when the active grant has no inspector pages.
    /// </summary>
    [Parameter]
    public EventCallback AccessRequested { get; set; }

    /// <summary>
    /// Gets the selected Development runner while its saved roster identity exists.
    /// </summary>
    private string? DevelopmentMemberId
        => Roster?.Members.Any(member => member.MemberId == _developmentMemberId) == true ? _developmentMemberId : Player?.MemberId;

    /// <summary>
    /// Gets or sets the complete player roster for inspecting and replacing individual members.
    /// </summary>
    [Parameter]
    public PlayerRosterSnapshot? Roster { get; set; }

    /// <summary>
    /// Gets the player selected in Tools independently of the active runner in Player.
    /// </summary>
    private PlayerPokemonSnapshot? InspectedPlayer
        => _selectedTarget == DebugTargetIds.Player ? Player : Roster?.Members.FirstOrDefault(member => DebugTargetIds.CreatePlayer(member) == _selectedTarget);

    /// <summary>
    /// Gets whether a general species search is available, independently of live target inspection.
    /// </summary>
    private bool CanSearch => TrackerDiagnosticCapabilityRules.CanUseActivePokemonLookup(Connection);

    /// <summary>
    /// Gets whether a battle currently prevents direct development changes.
    /// </summary>
    private bool InBattle => Enemies.Count > 0 || ConnectionState.Snapshot.CurrentState is { Battle: not null } or { BattleId: not null };

    /// <summary>
    /// Gets or initializes the active game request client.
    /// </summary>
    [Inject]
    private TrackerRequestClient Connection { get; set; } = null!;

    /// <summary>
    /// Gets or initializes tracker-owned diagnostic access.
    /// </summary>
    [Inject]
    private DiagnosticAccessService AccessService { get; set; } = null!;

    /// <summary>
    /// Gets or initializes the shared connection state.
    /// </summary>
    [Inject]
    private TrackerConnectionState ConnectionState { get; set; } = null!;

    /// <summary>
    /// Gets or sets the initialized player Pokemon when available.
    /// </summary>
    [Parameter]
    public PlayerPokemonSnapshot? Player { get; set; }

    /// <summary>
    /// Gets or sets the Doubles runner chooser for pages using the player target.
    /// </summary>
    [Parameter]
    public RenderFragment? MemberSelector { get; set; }

    /// <summary>
    /// Gets or sets the active enemy Pokemon choices.
    /// </summary>
    [Parameter]
    public IReadOnlyList<EnemyPokemonSnapshot> Enemies { get; set; } = [];

    /// <summary>
    /// Gets or sets the connected game installation directory.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets whether current-Pokemon inspection has both availability and information access.
    /// </summary>
    private bool CanShowCurrentPokemon
        => TrackerDiagnosticCapabilityRules.HasAnyPokemonInformation(Connection)
            && (Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonCurrentPlayer)
                || Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonCurrentEnemies));

    /// <summary>
    /// Gets whether player inspection is currently authorized.
    /// </summary>
    private bool CanInspectPlayer => Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonCurrentPlayer);

    /// <summary>
    /// Gets whether enemy inspection is currently authorized.
    /// </summary>
    private bool CanInspectEnemies => Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonCurrentEnemies);

    /// <summary>
    /// Gets whether at least one primary diagnostic page is authorized.
    /// </summary>
    private bool HasAnyPage => _visiblePages.Count > 0;

    /// <summary>
    /// Gets the live source represented by the selected target.
    /// </summary>
    private DebugPokemonTarget SelectedDebugTarget
        => _selectedTarget.StartsWith(DebugTargetIds.Enemy, StringComparison.Ordinal) ? DebugPokemonTarget.Enemy : DebugPokemonTarget.Player;

    /// <summary>
    /// Gets the selected enemy battler position when the live source is an enemy.
    /// </summary>
    private int? SelectedDebugEnemyPosition
    {
        get
        {
            string[] parts = _selectedTarget.Split(DebugTargetIds.Separator, DebugTargetIds.EnemySegmentCount);
            return parts[0] == DebugTargetIds.Enemy && parts.Length == DebugTargetIds.EnemySegmentCount && int.TryParse(parts[1], out int position) ? position : null;
        }
    }

    /// <summary>
    /// Cancels an inspection request when the debug view is removed.
    /// </summary>
    public void Dispose()
    {
        UpdateNavigation?.Unregister(UpdateNavigationKey);
        AccessService.Changed -= HandleAuthorizationChanged;
        ConnectionState.Changed -= HandleAuthorizationChanged;
        _inspectionCancellation?.Cancel();
        _inspectionCancellation?.Dispose();
    }

    /// <summary>
    /// Subscribes to capability and connection changes affecting visible diagnostic pages.
    /// </summary>
    protected override void OnInitialized()
    {
        _selectedPokemonPage = GetFirstAuthorizedPokemonPage();
        RefreshVisiblePages();
        _observedConnection = ConnectionState.Snapshot;
        AccessService.Changed += HandleAuthorizationChanged;
        ConnectionState.Changed += HandleAuthorizationChanged;
    }

    /// <summary>
    /// Selects the initial available inspection target without overriding user selection.
    /// </summary>
    /// <returns>A task representing any inspection refresh required by new parameters.</returns>
    protected override async Task OnParametersSetAsync()
    {
        if (await RestoreUpdateNavigationAsync())
            return;

        if (!_targetInitialized)
        {
            _selectedTarget = GetFirstAvailableTarget();
            _targetInitialized = true;
            _observedPlayer = InspectedPlayer;
            _observedEnemies = Enemies;
            return;
        }

        bool targetChanged = EnsureSelectedTargetAvailable();
        if (targetChanged || (_inspectionHistory.TryPeekBack(out string? back) && !IsTargetAvailable(back))
            || (_inspectionHistory.TryPeekForward(out string? forward) && !IsTargetAvailable(forward)))
        {
            ClearInspectionHistory();
        }

        bool selectedChanged = targetChanged || SelectedSnapshotChanged();
        _observedPlayer = InspectedPlayer;
        _observedEnemies = Enemies;
        if (!selectedChanged)
            return;

        if (_selectedPage != DebugInspectorPage.Pokemon)
            return;

        if (targetChanged || !IsSelectedTargetAvailable())
        {
            _selectedPage = DebugInspectorPage.Lookup;
            _inspectionCancellation?.Cancel();
            _refreshPending = false;
            _pokemon = null;
            _lookup = null;
            _error = null;
            return;
        }

        if (_loading)
        {
            _refreshPending = true;
        }
        else
        {
            await InspectSelectedAsync(preserveContent: true);
        }
    }

    /// <summary>
    /// Loads the initial combined inspector snapshot after the component first renders.
    /// </summary>
    /// <param name="firstRender">Whether this is the first completed render.</param>
    /// <returns>A task representing the initial request.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
            return;

        if (_selectedPage == DebugInspectorPage.Diagnostics && !_loading && _diagnostics is null)
            await LoadDiagnosticsAsync();

        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// Selects the team member used by the development controls.
    /// </summary>
    /// <param name="id">The roster member identifier, or null for the active runner.</param>
    private void SelectDevelopmentMember(string? id)
        => _developmentMemberId = id;

    /// <summary>
    /// Moves inspection to an available live target when the selected target disappears.
    /// </summary>
    /// <returns><see langword="true"/> when a replacement target was selected.</returns>
    private bool EnsureSelectedTargetAvailable()
    {
        string[] parts = _selectedTarget.Split(DebugTargetIds.Separator, DebugTargetIds.EnemySegmentCount);
        if (parts[0] == DebugTargetIds.Player)
        {
            if (InspectedPlayer is not null && CanInspectPlayer)
                return false;

            _selectedTarget = GetFirstAvailableTarget();

            return true;
        }

        bool enemyAvailable = Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonCurrentEnemies)
            && parts[0] == DebugTargetIds.Enemy && parts.Length == DebugTargetIds.EnemySegmentCount && int.TryParse(parts[1], out int position)
            && Enemies.Any(enemy => enemy.Position == position);

        if (enemyAvailable)
            return false;

        _selectedTarget = GetFirstAvailableTarget();
        return true;
    }

    /// <summary>
    /// Gets the first live Pokemon target allowed by availability capabilities.
    /// </summary>
    /// <returns>The stable target selector value.</returns>
    private string GetFirstAvailableTarget()
    {
        if (Player is not null && Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonCurrentPlayer))
            return DebugTargetIds.Player;

        if (Enemies.Count > 0 && Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonCurrentEnemies))
            return DebugTargetIds.CreateEnemy(Enemies[0].Position);

        return DebugTargetIds.Player;
    }

    /// <summary>
    /// Determines whether the currently inspected live snapshot was replaced.
    /// </summary>
    /// <returns><see langword="true"/> when the selected live source changed.</returns>
    private bool SelectedSnapshotChanged()
    {
        string[] parts = _selectedTarget.Split(DebugTargetIds.Separator, DebugTargetIds.EnemySegmentCount);
        if (parts[0] == DebugTargetIds.Player)
            return !ReferenceEquals(InspectedPlayer, _observedPlayer);

        if (parts[0] != DebugTargetIds.Enemy || parts.Length != DebugTargetIds.EnemySegmentCount || !int.TryParse(parts[1], out int position))
            return false;

        EnemyPokemonSnapshot? current = Enemies.FirstOrDefault(enemy => enemy.Position == position);
        EnemyPokemonSnapshot? observed = _observedEnemies.FirstOrDefault(enemy => enemy.Position == position);
        return !ReferenceEquals(current, observed);
    }

    /// <summary>
    /// Stores and immediately inspects the newly selected debug target.
    /// </summary>
    /// <param name="selectedTarget">The stable selected target value.</param>
    /// <returns>A task representing the inspection and lookup requests.</returns>
    private async Task SelectTarget(string selectedTarget)
    {
        string? previous = _lastInspectedTarget;
        if (!await LoadTargetAsync(selectedTarget))
            return;

        if (previous is not null && previous != selectedTarget && IsTargetAvailable(previous))
            _inspectionHistory.RecordNavigation(previous);

        _lastInspectedTarget = selectedTarget;
    }

    /// <summary>
    /// Revisits an inspected party member or battle position using current, authorized data.
    /// </summary>
    /// <param name="forward">Whether to visit the next target instead of the previous one.</param>
    /// <returns>A task representing the fresh inspection request.</returns>
    private async Task RevisitTargetAsync(bool forward)
    {
        bool found = forward ? _inspectionHistory.TryPeekForward(out string? target) : _inspectionHistory.TryPeekBack(out target);
        string previous = _selectedTarget;
        if (!found || target is null || !await LoadTargetAsync(target))
            return;

        if (forward && _inspectionHistory.CanGoForward)
        {
            _inspectionHistory.CommitForward(previous);
        }
        else if (!forward && _inspectionHistory.CanGoBack)
        {
            _inspectionHistory.CommitBack(previous);
        }

        _lastInspectedTarget = target;
    }

    /// <summary>
    /// Forgets the visited positions when the battle, roster or access changes.
    /// </summary>
    private void ClearInspectionHistory()
    {
        _inspectionHistory.Clear();
        _lastInspectedTarget = null;
    }

    /// <summary>
    /// Opens a live inspection and checks that its result still belongs to the selected position.
    /// </summary>
    /// <param name="selectedTarget">The current party member or enemy position to inspect.</param>
    /// <returns>Whether both parts of the inspection are available.</returns>
    private async Task<bool> LoadTargetAsync(string selectedTarget)
    {
        if (_loading || !CanShowCurrentPokemon || !IsTargetAvailable(selectedTarget))
            return false;

        long revision = _accessRevision;
        _selectedTarget = selectedTarget;
        _selectedPage = DebugInspectorPage.Pokemon;
        _observedPlayer = InspectedPlayer;
        _selectedPokemonPage = GetFirstAuthorizedPokemonPage();
        await InspectSelectedAsync();
        return revision == _accessRevision && _selectedPage == DebugInspectorPage.Pokemon && _selectedTarget == selectedTarget
            && _error is null && _pokemon is not null && _lookup is not null;
    }

    /// <summary>
    /// Selects a debug page and loads diagnostics when required.
    /// </summary>
    /// <param name="page">The requested debug page.</param>
    /// <returns>A task representing any required request.</returns>
    private async Task SelectPageAsync(DebugInspectorPage page)
    {
        if (!CanShowPage(page))
            return;

        if (page != DebugInspectorPage.Pokemon)
        {
            _inspectionCancellation?.Cancel();
            _refreshPending = false;
            _lookup = null;
            _pokemon = null;
        }

        _selectedPage = page;
        _error = null;
        if (_loading)
            return;

        if (page == DebugInspectorPage.Pokemon)
        {
            EnsureSelectedTargetAvailable();
            await InspectSelectedAsync();
        }
        else if (page == DebugInspectorPage.Diagnostics)
        {
            await LoadDiagnosticsAsync();
        }
    }

    /// <summary>
    /// Opens a related Pokemon in the authorized active-run lookup.
    /// </summary>
    /// <param name="speciesId">The selected stable Pokemon identifier.</param>
    /// <returns>A task representing the page selection.</returns>
    private Task OpenLookupAsync(string speciesId)
    {
        if (!CanSearch)
            return Task.CompletedTask;

        _requestedLookupSpeciesId = speciesId;
        return SelectPageAsync(DebugInspectorPage.Lookup);
    }

    /// <summary>
    /// Requests both instance-specific and complete generated data for the selected current Pokemon.
    /// </summary>
    /// <param name="preserveContent">Whether an automatic refresh keeps the current content visible.</param>
    /// <param name="refreshLookup">Whether the shared overview lookup must also be refreshed.</param>
    /// <returns>A task representing both requests.</returns>
    private async Task InspectSelectedAsync(bool preserveContent = false, bool refreshLookup = true)
    {
        if (_loading)
            return;

        if (!IsSelectedTargetAvailable())
        {
            _pokemon = null;
            _lookup = null;
            _error = null;
            return;
        }

        using CancellationTokenSource cancellation = new();
        _inspectionCancellation = cancellation;
        _loading = true;
        _backgroundRefresh = preserveContent && _pokemon is not null && _lookup is not null;
        _error = null;
        try
        {
            DebugPokemonInspectorSnapshot pokemon = await Connection.InspectPokemonAsync(CreateInspectionRequest(), cancellation.Token);
            if (cancellation.IsCancellationRequested || !IsSelectedTargetAvailable() || !CanShowCurrentPokemon)
                return;

            _pokemon = pokemon;
            if (refreshLookup)
                _lookup = pokemon.Lookup ?? throw new TrackerProtocolException("The live Pokemon inspector response is missing its authorized lookup section.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException)
        {
            if (!preserveContent)
            {
                _pokemon = null;
                _lookup = null;
            }

            _error = exception.Message;
        }
        finally
        {
            if (ReferenceEquals(_inspectionCancellation, cancellation))
                _inspectionCancellation = null;

            _loading = false;
            _backgroundRefresh = false;
        }

        if (_refreshPending)
        {
            _refreshPending = false;
            await InspectSelectedAsync(preserveContent: true);
        }
    }

    /// <summary>
    /// Refreshes live instance diagnostics for the newly selected shared information page.
    /// </summary>
    /// <param name="page">The selected shared information page.</param>
    /// <returns>A task representing the refresh.</returns>
    private async Task SelectPokemonInformationPageAsync(PokemonInformationPage page)
    {
        if (!CanShowPokemonInformationPage(page))
            return;

        _selectedPokemonPage = page;
        if (_loading)
        {
            _refreshPending = true;
            return;
        }

        await InspectSelectedAsync(preserveContent: true);
    }

    /// <summary>
    /// Requests the current game-owned run diagnostics.
    /// </summary>
    /// <returns>A task representing the request.</returns>
    private async Task LoadDiagnosticsAsync()
    {
        long revision = _accessRevision;
        _loading = true;
        _error = null;
        try
        {
            DebugRunDiagnosticsSnapshot result = await Connection.GetDebugRunDiagnosticsAsync();
            if (_accessRevision == revision && CanShowPage(DebugInspectorPage.Diagnostics))
                _diagnostics = result;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException)
        {
            _diagnostics = null;
            _error = exception.Message;
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>
    /// Builds the protocol request represented by the current target selection.
    /// </summary>
    /// <returns>The current inspection request.</returns>
    private DebugPokemonInspectionRequestPayload CreateInspectionRequest()
    {
        string[] parts = _selectedTarget.Split(DebugTargetIds.Separator, DebugTargetIds.EnemySegmentCount);
        return parts[0] switch
        {
            DebugTargetIds.Player => new DebugPokemonInspectionRequestPayload { Target = DebugPokemonTarget.Player, MemberId = InspectedPlayer?.MemberId, Section = (PokemonLookupSection)(int)_selectedPokemonPage },
            DebugTargetIds.Enemy => new DebugPokemonInspectionRequestPayload { Target = DebugPokemonTarget.Enemy, EnemyPosition = int.Parse(parts[1]), Section = (PokemonLookupSection)(int)_selectedPokemonPage },
            _ => throw new InvalidOperationException(Text["Debug.Inspector.InspectionTargetUnavailable"])
        };
    }

    /// <summary>
    /// Determines whether the selected live inspection target is present in the latest tracker state.
    /// </summary>
    /// <returns><see langword="true"/> when the selected target can be inspected.</returns>
    private bool IsSelectedTargetAvailable()
        => IsTargetAvailable(_selectedTarget);

    /// <summary>
    /// Checks the live roster and current access grant before following an inspection link.
    /// </summary>
    /// <param name="target">The position requested by the selector or the history controls.</param>
    /// <returns>Whether that position can still be inspected.</returns>
    private bool IsTargetAvailable(string target)
    {
        string[] parts = target.Split(DebugTargetIds.Separator, DebugTargetIds.EnemySegmentCount);
        if (parts[0] == DebugTargetIds.Player)
            return CanInspectPlayer && (target == DebugTargetIds.Player ? Player is not null
                : Roster?.Members.Any(member => DebugTargetIds.CreatePlayer(member) == target) == true);

        return parts[0] == DebugTargetIds.Enemy
            && Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonCurrentEnemies)
            && parts.Length == DebugTargetIds.EnemySegmentCount
            && int.TryParse(parts[1], out int position)
            && Enemies.Any(enemy => enemy.Position == position);
    }

    /// <summary>
    /// Gets whether one primary diagnostic page is currently authorized.
    /// </summary>
    /// <param name="page">The represented diagnostic page.</param>
    /// <returns>Whether the page may be shown.</returns>
    private bool CanShowPage(DebugInspectorPage page)
    {
        return page switch
        {
            DebugInspectorPage.Pokemon => CanShowCurrentPokemon,
            DebugInspectorPage.Lookup => CanSearch || CanShowCurrentPokemon,
            DebugInspectorPage.Diagnostics => TrackerDiagnosticCapabilityRules.HasAnyRunDiagnostics(Connection),
            DebugInspectorPage.Protocol => TrackerDiagnosticCapabilityRules.HasAnyTrackerDiagnostics(AccessService.Snapshot),
            DebugInspectorPage.Development => HasAnyDevelopmentControl(),
            _ => false
        };
    }

    /// <summary>
    /// Gets whether at least one gameplay-changing development control is authorized.
    /// </summary>
    private bool HasAnyDevelopmentControl()
    {
        return Connection.HasDiagnosticCapability(DiagnosticCapabilities.DevelopmentAutoRevive)
            || Connection.HasDiagnosticCapability(DiagnosticCapabilities.DevelopmentChangeAbility)
            || Connection.HasDiagnosticCapability(DiagnosticCapabilities.DevelopmentChangeMoves)
            || Connection.HasDiagnosticCapability(DiagnosticCapabilities.DevelopmentEvolution)
            || Connection.HasDiagnosticCapability(DiagnosticCapabilities.DevelopmentFullHeal)
            || Connection.HasDiagnosticCapability(DiagnosticCapabilities.DevelopmentGiveItem)
            || Connection.HasDiagnosticCapability(DiagnosticCapabilities.DevelopmentLevel)
            || Connection.HasDiagnosticCapability(DiagnosticCapabilities.DevelopmentSwapPokemon);
    }

    /// <summary>
    /// Gets whether one shared Pokemon information page is authorized.
    /// </summary>
    /// <param name="page">The represented Pokemon page.</param>
    /// <returns>Whether the information capability is effective.</returns>
    private bool CanShowPokemonInformationPage(PokemonInformationPage page)
    {
        return page switch
        {
            PokemonInformationPage.Overview => TrackerDiagnosticCapabilityRules.HasAnyOverviewSurface(Connection),
            PokemonInformationPage.Evolutions => TrackerDiagnosticCapabilityRules.HasAnyEvolutionSurface(Connection),
            _ => Connection.HasDiagnosticCapability(TrackerDiagnosticCapabilityRules.GetPokemonInformationCapability(page))
        };
    }

    /// <summary>
    /// Gets the first authorized Pokemon information page in stable UI order.
    /// </summary>
    /// <returns>The first authorized page, or Overview when no page is available.</returns>
    private PokemonInformationPage GetFirstAuthorizedPokemonPage()
        => Enum.GetValues<PokemonInformationPage>().FirstOrDefault(CanShowPokemonInformationPage);

    /// <summary>
    /// Rebuilds authorized primary pages and reconciles the current selection.
    /// </summary>
    private void RefreshVisiblePages()
    {
        _visiblePages = [.. Enum.GetValues<DebugInspectorPage>().Where(page => page != DebugInspectorPage.Pokemon && CanShowPage(page))];
        if (_visiblePages.Contains(_selectedPage))
            return;

        _selectedPage = _visiblePages.Count > 0 ? _visiblePages[0] : default;
    }

    /// <summary>
    /// Clears protected values and recomputes page selection after access changes.
    /// </summary>
    /// <param name="sender">The changed access or connection service.</param>
    /// <param name="args">The empty change arguments.</param>
    private void HandleAuthorizationChanged(object? sender, EventArgs args)
    {
        TrackerConnectionSnapshot current = ConnectionState.Snapshot;
        TrackerConnectionSnapshot? previous = _observedConnection;
        _observedConnection = current;
        if (ReferenceEquals(sender, ConnectionState) && previous is not null && previous.Status == current.Status &&
            ReferenceEquals(previous.Game, current.Game) && previous.CurrentState?.RunId == current.CurrentState?.RunId &&
            previous.CurrentState?.IronmonActive == current.CurrentState?.IronmonActive &&
            previous.CurrentState?.BattleId == current.CurrentState?.BattleId)
        {
            return;
        }

        _accessRevision++;
        ClearInspectionHistory();
        _inspectionCancellation?.Cancel();
        _pokemon = null;
        _lookup = null;
        _diagnostics = null;
        _requestedLookupSpeciesId = null;
        _error = null;
        _selectedPokemonPage = GetFirstAuthorizedPokemonPage();
        EnsureSelectedTargetAvailable();
        RefreshVisiblePages();
        _ = InvokeAsync(StateHasChanged);
    }

}
