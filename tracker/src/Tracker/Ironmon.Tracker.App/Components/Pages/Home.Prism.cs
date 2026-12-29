using Ironmon.Tracker.App.Components.Common.Defense;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Pages;

/// <summary>
/// Owns session scenery, the opening screen and drawer navigation for the tracker window.
/// </summary>
public partial class Home
{
    private const string _elapsedClock = "{0}:{1:00}";
    private const string _countFormat = "N0";
    private const string _playerKey = "App.Shell.Player";
    private const string _enemyKey = "App.Shell.Enemy";
    private const string _lookupKey = "App.Shell.Lookup";
    private const string _availableKey = "Prism.Available";
    private static readonly (TrackerView View, string Label, UiIconKind Icon)[] _tabs =
    [
        (TrackerView.Player, _playerKey, UiIconKind.Person),
        (TrackerView.Enemy, _enemyKey, UiIconKind.Swords),
        (TrackerView.Lookup, _lookupKey, UiIconKind.Search)
    ];
    private readonly EncounterControlNavigation _encounterNavigation = new();
    private TrackerView _lastLiveView;
    private DiagnosticAccessService? _access;
    private TrackerGameLauncher? _launcher;
    private bool _toolsOpen;
    private bool _drawerOpen;
    private bool _startOpen;
    private bool _openingRun;
    private bool _runDetailsOpen;
    private bool _painted;
    private readonly DefenseDisplayPreferences _defensePreferences = new();

    /// <summary>
    /// Gets the services available in the active tracker host.
    /// </summary>
    [Inject]
    private IServiceProvider Services { get; set; } = null!;

    /// <summary>
    /// Gets whether a secondary screen occupies the tracker.
    /// </summary>
    private bool ToolOpen => _achievementsOpen || _accessOpen || _settingsOpen || _seedsOpen || _playOpen;

    /// <summary>
    /// Gets whether the live navigation strip is visible.
    /// </summary>
    private bool LiveTabs => !_startOpen && !ToolOpen && _selectedView != TrackerView.Archive;

    /// <summary>
    /// Gets whether the lake is visible below the menu button, with no tool or history page covering it.
    /// </summary>
    private bool OnStartScreen => _startOpen && !ToolOpen && _selectedView != TrackerView.Archive;

    /// <summary>
    /// Gets whether either source of diagnostic authorization currently permits tools.
    /// </summary>
    private bool ToolsAvailable => TrackerConnection.DebugAuthorized || _access?.Snapshot.IsActive == true;

    /// <summary>
    /// Gets whether the drawer can present a completed lookup for this active game.
    /// </summary>
    private bool ShowLookupSummary => _connection.Status == TrackerConnectionStatus.Connected
        && _connection.LastError is null
        && _connection.CurrentState?.IronmonActive == true
        && _obtainabilityProgress.Status == TrackerObtainabilityProgressStatus.Complete
        && _obtainabilityProgress.Scope == TrackerObtainabilityProgressScope.ActiveRun;

    /// <summary>
    /// Gets the elapsed time for the prepared lookup in minutes and seconds.
    /// </summary>
    private string LookupTime => string.Format(System.Globalization.CultureInfo.CurrentCulture, _elapsedClock, (long)_obtainabilityProgress.Elapsed.TotalMinutes, _obtainabilityProgress.Elapsed.Seconds);

    /// <summary>
    /// Gets the current count using the user's digit grouping.
    /// </summary>
    private string AvailableCount => _obtainabilityProgress.ObtainableCount.ToString(_countFormat, System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>
    /// Gets whether the connected game is calculating lookup data.
    /// </summary>
    private bool IsCalculating => _connection.Status == TrackerConnectionStatus.Connected && _obtainabilityProgress.Status == TrackerObtainabilityProgressStatus.Running;

    /// <summary>
    /// Changes the scenery for the current session.
    /// </summary>
    /// <param name="painted">Whether to use painted artwork.</param>
    private void SetPainted(bool painted)
        => _painted = painted;

    /// <summary>
    /// Synchronizes the selected team member across the player card and lookup.
    /// </summary>
    /// <param name="id">The selected member identifier, or null for the default runner.</param>
    private void SelectMember(string? id)
        => _selectedMemberId = id;

    /// <summary>
    /// Attaches page navigation and chooses the opening state once per session.
    /// </summary>
    private void InitializePrism()
    {
        _painted = TrackerStartupSettings.PaintedScenery;
        _access = Services.GetService(typeof(DiagnosticAccessService)) as DiagnosticAccessService;
        _access?.Changed += AccessChanged;

        _encounterNavigation.SettingsRequested += ShowEncounterSettings;
        _encounterNavigation.LookupRequested += ShowEncounterLookup;
        _startOpen = !_updateNavigationResuming && !_achievementsOpen && _run.Player is null && _run.Roster is null
            && _run.Enemies.Count == 0 && _run.StarterSelection is null && _connection.CurrentState?.IronmonActive != true;
        _launcher = Services.GetService(typeof(TrackerGameLauncher)) as TrackerGameLauncher;
    }

    /// <summary>
    /// Removes navigation and authorization listeners before the component is released.
    /// </summary>
    private void DisposePrism()
    {
        _access?.Changed -= AccessChanged;

        _encounterNavigation.SettingsRequested -= ShowEncounterSettings;
        _encounterNavigation.LookupRequested -= ShowEncounterLookup;
    }

    /// <summary>
    /// Retires a revoked diagnostic page and refreshes the menu.
    /// </summary>
    /// <param name="sender">The diagnostic service.</param>
    /// <param name="args">The authorization change.</param>
    private void AccessChanged(object? sender, EventArgs args)
    {
        _ = InvokeAsync(() =>
        {
            if (!ToolsAvailable)
                _toolsOpen = false;

            StateHasChanged();
        });
    }

    /// <summary>
    /// Opens encounter preferences in the current window.
    /// </summary>
    private void ShowEncounterSettings()
    {
        ToggleSettings();
        StateHasChanged();
    }

    /// <summary>
    /// Returns to the active encounter selection.
    /// </summary>
    private void ShowEncounterLookup()
    {
        SelectView(TrackerView.Lookup);
        StateHasChanged();
    }

    /// <summary>
    /// Gets the connection summary including a completed active-run count when available.
    /// </summary>
    /// <returns>The menu's tooltip and status announcement.</returns>
    private string GetMenuHint()
    {
        if (_connection.Status == TrackerConnectionStatus.Connected && _connection.CurrentState?.IronmonActive == true
            && _obtainabilityProgress.Status == TrackerObtainabilityProgressStatus.Complete
            && _obtainabilityProgress.Scope != TrackerObtainabilityProgressScope.ArchivedRun)
        {
            return $"{GetConnectionText()} · {Text[_availableKey, _obtainabilityProgress.ObtainableCount]}";
        }

        return GetConnectionAccessibleText();
    }

    /// <summary>
    /// Shows the navigation drawer and remembers the last live destination.
    /// </summary>
    private void OpenDrawer()
    {
        if (LiveTabs)
            _lastLiveView = _selectedView;

        _drawerOpen = true;
    }

    /// <summary>
    /// Returns focus to the menu trigger without changing the current screen.
    /// </summary>
    private void CloseDrawer()
        => _drawerOpen = false;

    /// <summary>
    /// Shows run details over the current route.
    /// </summary>
    private void ShowRunDetails()
    {
        CloseDrawer();
        _runDetailsOpen = true;
    }

    /// <summary>
    /// Dismisses the read-only run summary.
    /// </summary>
    private void CloseRunDetails()
        => _runDetailsOpen = false;

    /// <summary>
    /// Opens the diagnostic credential screen.
    /// </summary>
    private void OpenAccess()
    {
        _toolsOpen = false;
        ToggleAccess();
    }

    /// <summary>
    /// Rechecks the current authorization before exposing tools.
    /// </summary>
    private void OpenTools()
    {
        _toolsOpen = ToolsAvailable;
        ToggleAccess();
    }

    /// <summary>
    /// Opens the lake without affecting the game or active save.
    /// </summary>
    private void ShowStart()
    {
        SelectView(_lastLiveView);
        _startOpen = true;
    }

    /// <summary>
    /// Opens the save picker immediately while the requested game starts in the background.
    /// </summary>
    /// <returns>Completion after the launch attempt finishes or the existing game is reused.</returns>
    private Task BeginPlay()
    {
        if (IsStartupPreparationVisible || UpdateNavigation?.IsUpdateOpen == true)
            return Task.CompletedTask;

        if (_playOpen)
        {
            CloseDrawer();
            return Task.CompletedTask;
        }

        TogglePlay();
        return RetryLaunch();
    }

    /// <summary>
    /// Handles an explicit launch or retry without restarting a connected game.
    /// </summary>
    /// <returns>Completion when the launcher has processed the request.</returns>
    private Task RetryLaunch()
    {
        if (!_playOpen || _launcher is null || IsStartupPreparationVisible || UpdateNavigation?.IsUpdateOpen == true
            || _connection.Status is TrackerConnectionStatus.Connected or TrackerConnectionStatus.Handshaking)
        {
            return Task.CompletedTask;
        }

        return _launcher.StartAsync();
    }

    /// <summary>
    /// Tracks an accepted game command until the corresponding active state arrives.
    /// </summary>
    private void RunAccepted()
    {
        _openingRun = true;
        _lastLiveView = TrackerView.Player;
        if (_connection.CurrentState?.IronmonActive == true && !IsStartupPreparationVisible)
            ReturnToLive();
    }

    /// <summary>
    /// Restores the lake after offline navigation, or returns to the previous live view.
    /// </summary>
    private void ReturnToLive()
    {
        if (_startOpen)
        {
            ShowStart();
        }
        else
        {
            SelectView(_lastLiveView);
        }
    }
}
