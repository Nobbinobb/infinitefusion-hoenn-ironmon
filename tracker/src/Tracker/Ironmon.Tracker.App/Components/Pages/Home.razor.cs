using Ironmon.Tracker.App.Components.Player;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Components.Pages;

/// <summary>
/// Coordinates the tracker shell, connection state, and primary view navigation.
/// </summary>
public partial class Home : IDisposable
{
    private const string _gameConnectedCalculatingResourceKey = "App.Shell.GameConnectedCalculating";
    private const string _obtainabilityCompleteResourceKey = "App.Shell.ObtainabilityComplete";
    private const string _obtainabilityErrorResourceKey = "App.Shell.ObtainabilityError";
    private const string _obtainabilityPairsResourceKey = "App.Shell.ObtainabilityPairs";
    private const string _obtainabilityPhaseCompleteResourceKey = "App.Shell.ObtainabilityPhase.Complete";
    private const string _obtainabilityPhaseEvolutionsResourceKey = "App.Shell.ObtainabilityPhase.Evolutions";
    private const string _obtainabilityPhaseFusionsResourceKey = "App.Shell.ObtainabilityPhase.Fusions";
    private const string _obtainabilityPhasePreparingResourceKey = "App.Shell.ObtainabilityPhase.Preparing";
    private const string _obtainabilityPhaseSourcesResourceKey = "App.Shell.ObtainabilityPhase.Sources";
    private const string _obtainabilityPhaseStartingResourceKey = "App.Shell.ObtainabilityPhase.Starting";
    private const string _obtainabilityProgressResourceKey = "App.Shell.ObtainabilityProgress";
    private const string _obtainabilityScopeActiveResourceKey = "App.Shell.ObtainabilityScope.Active";
    private const string _obtainabilityScopeArchiveResourceKey = "App.Shell.ObtainabilityScope.Archive";
    private const string _authoredSourcesPhase = "authored_sources";
    private const string _caughtFusionTransformationsPhase = "caught_fusion_transformations";
    private const string _completePhase = "complete";
    private const string _encounterSourcesPhase = "encounter_sources";
    private const string _normalEvolutionsPhase = "normal_evolutions";
    private const string _normalGraphPhase = "normal_graph";
    private const string _playerFusionsPhase = "player_fusions";
    private const string _prepareEncountersPhase = "prepare_encounters";
    private const string _prepareGeneratorsPhase = "prepare_generators";
    private const string _resourcesPhase = "resources";
    private const string _starterSourcesPhase = "starter_sources";
    private const string _transformationEvolutionsPhase = "transformation_evolutions";
    private const string _achievementsRoute = "/achievements";
    private const string _playHintKey = "Startup.GameLaunch.PlayHint";
    private TrackerConnectionSnapshot _connection = new(TrackerConnectionStatus.Stopped, null, null, null);
    private TrackerObtainabilityProgressSnapshot _obtainabilityProgress = TrackerObtainabilityProgressSnapshot.Idle;
    private TrackerRunStateSnapshot _run = new(null, null);
    private TrackerView _selectedView = TrackerView.Player;
    private bool _adaptiveMachineSetsOpen;
    private string? _donorSpritePath;
    private string? _rosterRunId;
    private string? _activeRunId;
    private string? _selectedEnemyId;
    private string? _selectedMemberId;
    private string? _lastMoveMenuPokemonId;
    private bool _completedRunNavigationPending;
    private bool _automaticArchiveSelection;
    private bool _achievementsOpen;
    private bool _accessOpen;
    private bool _playOpen;
    private bool _seedsOpen;
    private bool _settingsOpen;
    private bool _autoSelectStarter;
    private int? _maximumStarterBaseStatTotal;
    private string? _settingsStatus;

    private PlayerPokemonSnapshot? _selectedMember => _run.Roster?.Members.FirstOrDefault(member => member.MemberId == _selectedMemberId) ?? _run.Player;

    /// <summary>
    /// Gets whether startup preparation currently owns tracker interaction.
    /// </summary>
    private bool IsStartupPreparationVisible => ConnectionState.StartupPreparation.Snapshot.Status is TrackerStartupPreparationStatus.Running or TrackerStartupPreparationStatus.Failed;

    /// <summary>
    /// Gets whether the player can browse the live AM sets before claiming the Woods reward.
    /// </summary>
    private bool CanOpenAdaptiveMachineSets => _run is { StarterSelection: null, Player: not null, AdaptiveMachineSets.RewardClaimed: false };

    /// <summary>
    /// Gets or initializes the route used to support direct achievement-page navigation.
    /// </summary>
    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    /// <summary>
    /// Gets or initializes the shared connection status service.
    /// </summary>
    [Inject]
    private TrackerConnectionState ConnectionState { get; set; } = null!;

    /// <summary>
    /// Gets or initializes the shared live run state.
    /// </summary>
    [Inject]
    private TrackerRunState RunState { get; set; } = null!;

    /// <summary>
    /// Gets or initializes the active tracker connection service.
    /// </summary>
    [Inject]
    private TrackerConnectionService TrackerConnection { get; set; } = null!;

    /// <summary>
    /// Gets or initializes the completed-run archive and selection source.
    /// </summary>
    [Inject]
    private CompletedRunArchive CompletedRuns { get; set; } = null!;

    /// <summary>
    /// Gets or initializes the foreground-safe global shortcut service.
    /// </summary>
    [Inject]
    private TrackerGlobalShortcutService ShortcutService { get; set; } = null!;

    /// <summary>
    /// Gets or initializes mutable listener and handshake options.
    /// </summary>
    [Inject]
    private TrackerConnectionOptions ConnectionOptions { get; set; } = null!;

    /// <summary>
    /// Gets the native cursor position when it belongs to the runner displayed on the card.
    /// </summary>
    private int? MoveTargetPosition =>
        _run.Roster is not null && _run.MoveMenuPokemonId is string actor && actor != _selectedMember?.MemberId
            ? null
            : _run.Battle?.SelectedTargetPosition;

    /// <summary>
    /// Removes tracker-state subscriptions when the page is disposed.
    /// </summary>
    public void Dispose()
    {
        DisposePrism();
        UpdateNavigation?.Unregister(UpdateNavigationKey);
        ConnectionState.Changed -= HandleConnectionChanged;
        ConnectionState.StartupPreparation.Changed -= HandleStartupPreparationChanged;
        TrackerConnection.Requests.ObtainabilityProgress.Changed -= HandleObtainabilityProgressChanged;
        RunState.Changed -= HandleRunChanged;
        CompletedRuns.SelectionRequested -= HandleCompletedRunSelectionRequested;
        ShortcutService.ViewRequested -= HandleGlobalViewRequested;
        ShortcutService.ControlsChanged -= HandleShortcutControlsChanged;
    }

    /// <summary>
    /// Subscribes the tracker shell to connection and run-state changes.
    /// </summary>
    protected override void OnInitialized()
    {
        _achievementsOpen = new Uri(Navigation.Uri).AbsolutePath.Equals(_achievementsRoute, StringComparison.OrdinalIgnoreCase);
        _connection = ConnectionState.Snapshot;
        _run = RunState.Snapshot;
        _activeRunId = _connection.CurrentState?.RunId;
        _rosterRunId = _activeRunId;
        _selectedEnemyId = _run.Enemies.Count > 0 ? _run.Enemies[0].EnemyId : null;
        _lastMoveMenuPokemonId = _run.MoveMenuPokemonId;
        _autoSelectStarter = ConnectionOptions.AutoSelectStarter;
        _maximumStarterBaseStatTotal = ConnectionOptions.MaximumStarterBaseStatTotal;
        _obtainabilityProgress = TrackerConnection.Requests.ObtainabilityProgress.Snapshot;
        if (_selectedEnemyId is not null)
            _selectedView = TrackerView.Enemy;

        if (CanOpenAdaptiveMachineSets && _run.AdaptiveMachineSets?.Choice is not null)
        {
            _selectedView = TrackerView.Player;
            _adaptiveMachineSetsOpen = true;
        }

        ConnectionState.Changed += HandleConnectionChanged;
        ConnectionState.StartupPreparation.Changed += HandleStartupPreparationChanged;
        TrackerConnection.Requests.ObtainabilityProgress.Changed += HandleObtainabilityProgressChanged;
        RunState.Changed += HandleRunChanged;
        CompletedRuns.SelectionRequested += HandleCompletedRunSelectionRequested;
        ShortcutService.ViewRequested += HandleGlobalViewRequested;
        ShortcutService.ControlsChanged += HandleShortcutControlsChanged;
        InitializeUpdateNavigation();
        InitializePrism();
    }

    /// <summary>
    /// Refreshes navigation tooltips after shortcut bindings change.
    /// </summary>
    private void HandleShortcutControlsChanged()
        => _ = InvokeAsync(StateHasChanged);

    /// <summary>
    /// Selects the requested primary tracker view.
    /// </summary>
    /// <param name="view">The view selected by the user.</param>
    private void SelectView(TrackerView view)
    {
        if (IsStartupPreparationVisible || UpdateNavigation?.IsUpdateOpen == true)
            return;

        CloseDrawer();
        _runDetailsOpen = false;
        _startOpen &= view == TrackerView.Archive;
        _openingRun = false;
        if (view == TrackerView.Archive && _selectedView != TrackerView.Archive)
            _lastLiveView = _selectedView;

        if (view != TrackerView.Archive)
            _lastLiveView = view;

        _updateNavigationResuming = false;
        _completedRunNavigationPending = false;
        _automaticArchiveSelection = false;
        _achievementsOpen = false;
        _playOpen = false;
        _accessOpen = false;
        _seedsOpen = false;
        _settingsOpen = false;
        _adaptiveMachineSetsOpen = false;
        _selectedView = view;
    }

    /// <summary>
    /// Opens the Doubles set view within Player.
    /// </summary>
    private void OpenAdaptiveMachineSets()
        => _adaptiveMachineSetsOpen = CanOpenAdaptiveMachineSets;

    /// <summary>
    /// Returns to the current Player view.
    /// </summary>
    private void CloseAdaptiveMachineSets()
        => _adaptiveMachineSetsOpen = false;

    /// <summary>
    /// Requests a game cursor update while leaving confirmation in the game.
    /// </summary>
    /// <param name="request">The current menu identity and requested slot.</param>
    /// <returns>Completion after the game acknowledges the request or the connection closes.</returns>
    private async Task RequestAdaptiveMachineSetAsync(AdaptiveMachineSelectionRequestPayload request)
    {
        try
        {
            await TrackerConnection.Requests.SelectAdaptiveMachineSetAsync(request);
        }
        catch (Exception exception) when (exception is TrackerProtocolException or InvalidOperationException or TimeoutException or IOException or OperationCanceledException)
        {
            // The game retains the native cursor when a request cannot be delivered.
        }
    }

    /// <summary>
    /// Opens or closes the earned collection without replacing the live tracker shell.
    /// </summary>
    private void ToggleAchievements()
    {
        if (IsStartupPreparationVisible)
            return;

        _achievementsOpen = _drawerOpen || !_achievementsOpen;
        CloseDrawer();
        _playOpen = false;
        _accessOpen = false;
        _seedsOpen = false;
        _settingsOpen = false;
    }

    /// <summary>
    /// Opens or closes the header's Ironmon run manager.
    /// </summary>
    private void TogglePlay()
    {
        if (IsStartupPreparationVisible)
            return;

        _achievementsOpen = false;
        _startOpen = false;
        _playOpen = _drawerOpen || !_playOpen;
        CloseDrawer();
        _accessOpen = false;
        _settingsOpen = false;
        _seedsOpen = false;
    }

    /// <summary>
    /// Opens or closes tracker settings.
    /// </summary>
    private void ToggleSettings()
    {
        if (IsStartupPreparationVisible)
            return;

        _settingsOpen = _drawerOpen || !_settingsOpen;
        CloseDrawer();
        _achievementsOpen = false;
        _playOpen = false;
        _accessOpen = false;
        _seedsOpen = false;
        _settingsStatus = null;
    }

    /// <summary>
    /// Opens or closes the always-available diagnostic-access screen.
    /// </summary>
    private void ToggleAccess()
    {
        if (IsStartupPreparationVisible)
            return;

        _achievementsOpen = false;
        _playOpen = false;
        _accessOpen = _drawerOpen || !_accessOpen;
        CloseDrawer();
        _seedsOpen = false;
        _settingsOpen = false;
    }

    /// <summary>
    /// Opens or closes explicit seeded-run sharing.
    /// </summary>
    private void ToggleSeeds()
    {
        if (IsStartupPreparationVisible)
            return;

        _seedsOpen = _drawerOpen || !_seedsOpen;
        CloseDrawer();
        _achievementsOpen = false;
        _playOpen = false;
        _accessOpen = false;
        _settingsOpen = false;
    }

    /// <summary>
    /// Persists and synchronizes the automatic starter-selection setting.
    /// </summary>
    /// <param name="enabled">Whether automatic selection is enabled.</param>
    /// <returns>A task representing game synchronization.</returns>
    private async Task HandleAutoSelectStarterChanged(bool enabled)
    {
        _autoSelectStarter = enabled;
        ConnectionOptions.AutoSelectStarter = enabled;
        Preferences.Default.Set(TrackerApplicationConstants.AutoSelectStarterPreferenceKey, enabled);
        if (_connection.Status != TrackerConnectionStatus.Connected)
        {
            _settingsStatus = Text["Settings.Page.AppliesOnConnection"];
            return;
        }

        try
        {
            TrackerSettingsPayload settings = CreateSettingsPayload();
            await TrackerConnection.Requests.UpdateSettingsAsync(settings);
            _settingsStatus = Text["Settings.Page.Saved"];
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or TrackerProtocolException or TimeoutException)
        {
            _settingsStatus = Text["Settings.Page.AppliesOnConnection"];
        }
    }

    /// <summary>
    /// Persists and synchronizes the inclusive maximum starter BST.
    /// </summary>
    /// <param name="maximum">The ceiling, or null to disable it.</param>
    /// <returns>A task representing game synchronization.</returns>
    private async Task HandleMaximumStarterBaseStatTotalChanged(int? maximum)
    {
        if (maximum is not null && (maximum < StarterSelectionConstants.MinimumBaseStatTotal || maximum > StarterSelectionConstants.MaximumBaseStatTotal))
            return;

        _maximumStarterBaseStatTotal = maximum;
        ConnectionOptions.MaximumStarterBaseStatTotal = maximum;
        Preferences.Default.Set(TrackerApplicationConstants.MaximumStarterBaseStatTotalPreferenceKey, maximum ?? 0);
        if (_connection.Status != TrackerConnectionStatus.Connected)
        {
            _settingsStatus = Text["Settings.Page.AppliesOnConnection"];
            return;
        }

        try
        {
            await TrackerConnection.Requests.UpdateSettingsAsync(CreateSettingsPayload());
            _settingsStatus = Text["Settings.Page.Saved"];
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or TrackerProtocolException or TimeoutException)
        {
            _settingsStatus = Text["Settings.Page.AppliesOnConnection"];
        }
    }

    /// <summary>
    /// Synchronizes a changed Favorite Clause list with the connected game.
    /// </summary>
    /// <param name="speciesIds">The complete stable normal-species identifier list.</param>
    /// <returns>A task representing game synchronization.</returns>
    private async Task HandleFavoriteSpeciesIdsChanged(IReadOnlyList<string> speciesIds)
    {
        ConnectionOptions.FavoriteSpeciesIds = speciesIds;
        if (_connection.Status != TrackerConnectionStatus.Connected)
        {
            _settingsStatus = Text["Settings.Page.AppliesOnConnection"];
            return;
        }

        try
        {
            await TrackerConnection.Requests.UpdateSettingsAsync(CreateSettingsPayload());
            _settingsStatus = Text["Settings.Page.Saved"];
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or TrackerProtocolException or TimeoutException)
        {
            _settingsStatus = Text["Settings.Page.AppliesOnConnection"];
        }
    }

    /// <summary>
    /// Creates the complete current tracker settings payload.
    /// </summary>
    /// <returns>The settings synchronized to the game.</returns>
    private TrackerSettingsPayload CreateSettingsPayload()
    {
        return new()
        {
            Features = ConnectionOptions.Features,
            AutoSelectStarter = _autoSelectStarter,
            MaximumStarterBaseStatTotal = _maximumStarterBaseStatTotal,
            FavoriteSpeciesIds = ConnectionOptions.FavoriteSpeciesIds,
            AutomaticReset = ConnectionOptions.AutomaticReset
        };
    }

    /// <summary>
    /// Handles keyboard shortcuts for switching between primary tracker views.
    /// </summary>
    /// <param name="args">The browser keyboard event.</param>
    private void HandleKeyDown(KeyboardEventArgs args)
    {
        if (IsStartupPreparationVisible)
            return;

        TrackerView? requestedView = ShortcutService.TrackerKeyDown(args);

        if (requestedView is not null)
            SelectShortcutView(requestedView.Value);
    }

    /// <summary>
    /// Applies a view requested while Infinite Fusion owns keyboard or controller focus.
    /// </summary>
    /// <param name="view">The requested tracker view.</param>
    private void HandleGlobalViewRequested(TrackerView view)
    {
        _ = InvokeAsync(() =>
        {
            SelectShortcutView(view);
            StateHasChanged();
        });
    }

    /// <summary>
    /// Opens the requested view or advances to the next Pokémon when its card is already visible.
    /// </summary>
    /// <param name="view">The view associated with the matched control binding.</param>
    private void SelectShortcutView(TrackerView view)
    {
        if (IsStartupPreparationVisible || UpdateNavigation?.IsUpdateOpen == true)
            return;

        bool cycle = _selectedView == view && !_accessOpen && !_settingsOpen && !_seedsOpen && !_playOpen && !_achievementsOpen;
        SelectView(view);
        if (view == TrackerView.Player && _run.StarterSelection is null && _run.Roster is { Members.Count: > 1 } roster)
        {
            _selectedMemberId = NextCardId(PlayerRosterSelector.MembersInScreenOrder(roster).Select(member => member.MemberId), _selectedMember?.MemberId, cycle);
        }
        else if (view == TrackerView.Enemy)
        {
            _selectedEnemyId = NextCardId(_run.Enemies.Select(enemy => enemy.EnemyId), GetSelectedEnemy()?.EnemyId, cycle);
        }
    }

    /// <summary>
    /// Selects the first visible card on entry and wraps around on successive shortcut presses.
    /// </summary>
    /// <param name="identifiers">The visible cards in selector order.</param>
    /// <param name="selected">The identifier displayed before navigation.</param>
    /// <param name="cycle">Whether the requested card view was already open.</param>
    /// <returns>The next identifier, or null when no cards are available.</returns>
    private static string? NextCardId(IEnumerable<string?> identifiers, string? selected, bool cycle)
    {
        var cards = identifiers.ToList();
        return cards.Count == 0 ? null : cards[cycle ? (cards.IndexOf(selected) + 1) % cards.Count : 0];
    }

    /// <summary>
    /// Gets the CSS class for a primary tracker tab.
    /// </summary>
    /// <param name="view">The tab's tracker view.</param>
    /// <returns>The tab CSS classes.</returns>
    private string GetTabClass(TrackerView view)
        => view == _selectedView && !_accessOpen && !_settingsOpen && !_seedsOpen && !_playOpen && !_achievementsOpen ? TrackerUiConstants.SelectedViewTabCssClass : TrackerUiConstants.ViewTabCssClass;

    /// <summary>
    /// Gets the concise connection state shown in the tracker header.
    /// </summary>
    /// <returns>The connection state label.</returns>
    private string GetConnectionText()
    {
        return _connection.Status switch
        {
            TrackerConnectionStatus.Waiting when _startOpen => Text[_playHintKey],
            TrackerConnectionStatus.Waiting => Text["App.Shell.WaitingForGame"],
            TrackerConnectionStatus.Handshaking => Text["App.Shell.Connecting"],
            TrackerConnectionStatus.Connected => Text["App.Shell.GameConnected"],
            TrackerConnectionStatus.Error => Text["App.Shell.ConnectionError"],
            TrackerConnectionStatus.Stopped => Text["App.Shell.TrackerStopped"],
            _ => Text["App.Shell.UnknownState"]
        };
    }

    /// <summary>
    /// Gets the detailed connection information shown as a tooltip.
    /// </summary>
    /// <returns>The connection detail.</returns>
    private string GetConnectionDetail()
    {
        if (_connection.LastError is not null)
            return _connection.LastError;

        if (_connection.Game is not null)
        {
            string connection = Text["App.Shell.ConnectedGameVersions", _connection.Game.GameVersion, _connection.Game.IronmonVersion];
            string? obtainability = ShowLookupSummary ? null : GetObtainabilityProgressDetail();
            return obtainability is null ? connection : connection + Environment.NewLine + obtainability;
        }

        return Text["App.Shell.ListeningOn", TrackerProtocol.LoopbackHost, TrackerProtocol.Port];
    }

    /// <summary>
    /// Gets the stable accessible connection description without rapidly changing timing values.
    /// </summary>
    /// <returns>The accessible connection description.</returns>
    private string GetConnectionAccessibleText()
    {
        if (_connection.Status == TrackerConnectionStatus.Connected && _obtainabilityProgress.Status == TrackerObtainabilityProgressStatus.Running)
            return Text[_gameConnectedCalculatingResourceKey];

        return GetConnectionText();
    }

    /// <summary>
    /// Gets the obtainability timing and progress appended to the connection tooltip.
    /// </summary>
    /// <returns>The localized detail, or null before calculation begins.</returns>
    private string? GetObtainabilityProgressDetail()
    {
        if (_obtainabilityProgress.Status == TrackerObtainabilityProgressStatus.Idle ||
            _obtainabilityProgress.Status == TrackerObtainabilityProgressStatus.Complete &&
            (_connection.CurrentState?.IronmonActive != true || _obtainabilityProgress.Scope == TrackerObtainabilityProgressScope.ArchivedRun))
            return null;

        if (_obtainabilityProgress.Status == TrackerObtainabilityProgressStatus.Error)
            return Text[_obtainabilityErrorResourceKey, _obtainabilityProgress.Error ?? Text["App.Shell.UnknownState"]];

        if (_obtainabilityProgress.Status == TrackerObtainabilityProgressStatus.Complete)
            return Text[_obtainabilityCompleteResourceKey, GetObtainabilityScopeText(), _obtainabilityProgress.Elapsed.TotalSeconds, _obtainabilityProgress.ObtainableCount];

        string detail = Text[_obtainabilityProgressResourceKey, GetObtainabilityScopeText(), GetObtainabilityPhaseText(), _obtainabilityProgress.Elapsed.TotalSeconds, _obtainabilityProgress.PhaseElapsed.TotalSeconds, _obtainabilityProgress.ObtainableCount];

        if (_obtainabilityProgress.TotalPairs <= 0)
            return detail;

        return detail + Environment.NewLine + Text[_obtainabilityPairsResourceKey, _obtainabilityProgress.ProcessedPairs, _obtainabilityProgress.TotalPairs];
    }

    /// <summary>
    /// Gets the localized run surface owning the displayed calculation.
    /// </summary>
    /// <returns>The localized run scope.</returns>
    private string GetObtainabilityScopeText()
    {
        return _obtainabilityProgress.Scope == TrackerObtainabilityProgressScope.ArchivedRun
            ? Text[_obtainabilityScopeArchiveResourceKey]
            : Text[_obtainabilityScopeActiveResourceKey];
    }

    /// <summary>
    /// Gets a localized broad phase for the game-owned calculation phase.
    /// </summary>
    /// <returns>The localized phase.</returns>
    private string GetObtainabilityPhaseText()
    {
        return _obtainabilityProgress.Phase switch
        {
            _prepareGeneratorsPhase or _prepareEncountersPhase => Text[_obtainabilityPhasePreparingResourceKey],
            _encounterSourcesPhase or _starterSourcesPhase or _authoredSourcesPhase or _resourcesPhase => Text[_obtainabilityPhaseSourcesResourceKey],
            _normalGraphPhase or _normalEvolutionsPhase or _caughtFusionTransformationsPhase or _transformationEvolutionsPhase => Text[_obtainabilityPhaseEvolutionsResourceKey],
            _playerFusionsPhase => Text[_obtainabilityPhaseFusionsResourceKey],
            _completePhase => Text[_obtainabilityPhaseCompleteResourceKey],
            _ => Text[_obtainabilityPhaseStartingResourceKey]
        };
    }

    /// <summary>
    /// Gets the CSS classes for the connection state indicator.
    /// </summary>
    /// <returns>The connection indicator CSS classes.</returns>
    private string GetConnectionDotClass()
    {
        return _connection.Status switch
        {
            TrackerConnectionStatus.Connected => TrackerUiConstants.ConnectedDotCssClass,
            TrackerConnectionStatus.Error => TrackerUiConstants.ErrorDotCssClass,
            TrackerConnectionStatus.Handshaking => TrackerUiConstants.HandshakingDotCssClass,
            _ => TrackerUiConstants.ConnectionDotCssClass
        };
    }

    /// <summary>
    /// Gets the active enemy selected for move-effectiveness calculations.
    /// </summary>
    /// <returns>The selected enemy, or the first active enemy as a fallback.</returns>
    private EnemyPokemonSnapshot? GetSelectedEnemy()
    {
        EnemyPokemonSnapshot? selected = _run.Enemies.FirstOrDefault(enemy => enemy.EnemyId == _selectedEnemyId);
        return selected ?? (_run.Enemies.Count > 0 ? _run.Enemies[0] : null);
    }

    /// <summary>
    /// Gets the target used for move effectiveness while the native target menu is open.
    /// </summary>
    /// <returns>The highlighted battle target, or the tracker-selected enemy as a fallback.</returns>
    private EnemyPokemonSnapshot? GetMoveTargetEnemy()
    {
        int? targetPosition = MoveTargetPosition;
        EnemyPokemonSnapshot? target = targetPosition is null
            ? null
            : _run.Enemies.FirstOrDefault(enemy => enemy.Position == targetPosition);

        return targetPosition.HasValue ? target : GetSelectedEnemy();
    }

    /// <summary>
    /// Gets the highlighted member for ally-targeting moves when the native cursor is active.
    /// </summary>
    /// <returns>The highlighted owned runner, or null when the cursor is elsewhere.</returns>
    private PlayerPokemonSnapshot? GetMoveTargetMember()
        => MoveTargetPosition is int position ? _run.Roster?.Members.FirstOrDefault(member => member.Position == position) : null;

    /// <summary>
    /// Refreshes the shell after a background connection change.
    /// </summary>
    /// <param name="sender">The connection state raising the event.</param>
    /// <param name="args">The connection change event arguments.</param>
    private void HandleConnectionChanged(object? sender, EventArgs args)
    {
        TrackerConnectionSnapshot next = ConnectionState.Snapshot;
        string? nextRunId = next.CurrentState?.RunId;
        if (next.Status != TrackerConnectionStatus.Connected || nextRunId is null || nextRunId != _rosterRunId)
        {
            _donorSpritePath = null;
            _rosterRunId = null;
        }
        if (nextRunId is not null && !string.Equals(_activeRunId, nextRunId, StringComparison.Ordinal))
        {
            _activeRunId = nextRunId;
            _obtainabilityProgress = TrackerObtainabilityProgressSnapshot.Idle;
            _completedRunNavigationPending = false;
        }

        bool resumedRun = _connection.CurrentState?.IronmonActive != true && next.CurrentState?.IronmonActive == true;
        _connection = next;
        _ = InvokeAsync(() =>
        {
            if (resumedRun)
                _startOpen = false;

            if (_playOpen && next.CurrentState?.IronmonActive == true && !IsStartupPreparationVisible && _openingRun)
                ReturnToLive();

            StateHasChanged();
        });
    }

    /// <summary>
    /// Isolates the existing tracker view while preparation owns the full window.
    /// </summary>
    /// <param name="sender">The shared startup state.</param>
    /// <param name="args">The startup lifecycle notification.</param>
    private void HandleStartupPreparationChanged(object? sender, EventArgs args)
    {
        _ = InvokeAsync(() =>
        {
            if (IsStartupPreparationVisible)
            {
                ShortcutService.ClearTrackerKeys();
            }
            else if (_openingRun && _connection.CurrentState?.IronmonActive == true)
            {
                ReturnToLive();
            }

            if (ConnectionState.StartupPreparation.Snapshot.Status == TrackerStartupPreparationStatus.Failed)
                _openingRun = false;

            StateHasChanged();
        });
    }

    /// <summary>
    /// Refreshes the shell after shared obtainability progress changes.
    /// </summary>
    /// <param name="sender">The progress state raising the event.</param>
    /// <param name="args">The progress change event arguments.</param>
    private void HandleObtainabilityProgressChanged(object? sender, EventArgs args)
    {
        _obtainabilityProgress = TrackerConnection.Requests.ObtainabilityProgress.Snapshot;
        _ = InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// Refreshes the shell and applies automatic navigation after live run data changes.
    /// </summary>
    /// <param name="sender">The run state raising the event.</param>
    /// <param name="args">The run-state change event arguments.</param>
    private void HandleRunChanged(object? sender, EventArgs args)
    {
        TrackerRunStateSnapshot next = RunState.Snapshot;
        bool battleEnded = _run.Battle is not null && next.Battle is null;
        bool enemyAppeared = next.Enemies.Any(enemy => _run.Enemies.All(previous => previous.EnemyId != enemy.EnemyId));
        bool starterSelectionAppeared = _run.StarterSelection is null && next.StarterSelection is not null;
        bool adaptiveMachineChoiceAppeared = next.AdaptiveMachineSets?.Choice is { } choice &&
            (choice.Id != _run.AdaptiveMachineSets?.Choice?.Id || !CanOpenAdaptiveMachineSets);
        bool adaptiveMachineChoiceClosed = _run.AdaptiveMachineSets?.Choice is not null && next.AdaptiveMachineSets?.Choice is null;
        string? runId = _connection.Status == TrackerConnectionStatus.Connected ? _connection.CurrentState?.RunId : null;
        _donorSpritePath = runId is null || runId != _rosterRunId || next.AdaptiveMachineSets?.Choice is null
            ? null
            : LiveAdaptiveMachineSets.FindDonorSprite(_run.Roster, next.Roster, next.AdaptiveMachineSets.Choice);

        _rosterRunId = runId;
        _run = next;
        if (starterSelectionAppeared || (_openingRun && next.Player is not null && !IsStartupPreparationVisible))
            _startOpen = _playOpen = _openingRun = false;

        if (adaptiveMachineChoiceClosed || !CanOpenAdaptiveMachineSets)
            CloseAdaptiveMachineSets();

        if (_selectedEnemyId is null || _run.Enemies.All(enemy => enemy.EnemyId != _selectedEnemyId))
            _selectedEnemyId = _run.Enemies.Count > 0 ? _run.Enemies[0].EnemyId : null;

        if (UpdateNavigation?.IsUpdateOpen == true || _updateNavigationResuming)
        {
            _lastMoveMenuPokemonId = _run.MoveMenuPokemonId;
            if (_run.Player is not null || _run.Enemies.Count > 0 || _run.StarterSelection is not null)
                _updateNavigationResuming = false;

            _ = InvokeAsync(StateHasChanged);
            return;
        }

        bool moveMenuOpened = _run.MoveMenuPokemonId is not null && _run.MoveMenuPokemonId != _lastMoveMenuPokemonId;
        if (moveMenuOpened && _run.Roster is not null)
            _selectedMemberId = _run.MoveMenuPokemonId;

        if (enemyAppeared)
            _completedRunNavigationPending = false;

        if (starterSelectionAppeared && !_completedRunNavigationPending && !_seedsOpen && !_achievementsOpen)
        {
            _completedRunNavigationPending = false;
            _playOpen = false;
            _accessOpen = false;
            _settingsOpen = false;
            _selectedView = TrackerView.Player;
        }
        else if (!_completedRunNavigationPending)
        {
            _selectedView = (enemyAppeared, moveMenuOpened, battleEnded) switch
            {
                (true, _, _) => TrackerView.Enemy,
                (_, true, _) or (_, _, true) => TrackerView.Player,
                _ => _selectedView
            };
        }

        if (adaptiveMachineChoiceAppeared && CanOpenAdaptiveMachineSets && !_completedRunNavigationPending && !IsStartupPreparationVisible)
        {
            SelectView(TrackerView.Player);
            OpenAdaptiveMachineSets();
        }

        _lastMoveMenuPokemonId = _run.MoveMenuPokemonId;
        _ = InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// Navigates to Archive when a completed run is stored or recovered.
    /// </summary>
    /// <param name="sender">The completed-run archive raising the event.</param>
    /// <param name="args">The change event arguments.</param>
    private void HandleCompletedRunSelectionRequested(object? sender, EventArgs args)
    {
        if (_seedsOpen || _achievementsOpen || UpdateNavigation?.IsUpdateOpen == true)
            return;

        _startOpen = _openingRun = false;
        _completedRunNavigationPending = true;
        _automaticArchiveSelection = true;
        _playOpen = false;
        _accessOpen = false;
        _settingsOpen = false;
        _selectedView = TrackerView.Archive;
        _ = InvokeAsync(StateHasChanged);
    }
}
