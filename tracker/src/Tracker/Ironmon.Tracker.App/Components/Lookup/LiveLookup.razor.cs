using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup;

/// <summary>
/// Hosts world lookup and utility tools for the connected active run.
/// </summary>
public partial class LiveLookup : IDisposable
{
    private const string _bothRunners = "both-runners";
    private static readonly LiveLookupSection[] _sections = [LiveLookupSection.Encounters, LiveLookupSection.Trainers, LiveLookupSection.Items, LiveLookupSection.TypeCoverage];
    private TrackerConnectionSnapshot _connection = new(TrackerConnectionStatus.Stopped, null, null, null);
    private TrackerRunStateSnapshot _run = new(null, null);
    private readonly TypeCoverageSelectionState _coverageSelection = new();
    private string? _combinedCoverageRunId;
    private LiveLookupSection _selectedSection = LiveLookupSection.Encounters;

    /// <summary>
    /// Gets or sets the request to choose a save or start a run from the main menu.
    /// </summary>
    [Parameter]
    public EventCallback MainMenuRequested { get; set; }

    /// <summary>
    /// Gets or initializes the shared connection status service.
    /// </summary>
    [Inject]
    private TrackerConnectionState ConnectionState { get; set; } = null!;

    /// <summary>
    /// Gets or initializes the shared request and preparation service.
    /// </summary>
    [Inject]
    private TrackerRequestClient Connection { get; set; } = null!;

    /// <summary>
    /// Gets or sets the active window's optional navigation commands.
    /// </summary>
    [CascadingParameter]
    private EncounterControlNavigation? EncounterNavigation { get; set; }

    /// <summary>
    /// Gets or initializes the shared live run state.
    /// </summary>
    [Inject]
    private TrackerRunState RunState { get; set; } = null!;

    /// <summary>
    /// Gets or sets the connected game installation directory.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets the selected owned member used for move type coverage.
    /// </summary>
    [Parameter]
    public string? SelectedMemberId { get; set; }

    /// <summary>
    /// Gets or sets the runners available as move sources for type coverage.
    /// </summary>
    [Parameter]
    public PlayerRosterSnapshot? Roster { get; set; }

    /// <summary>
    /// Gets or sets the callback that selects a runner by its stable member identifier.
    /// </summary>
    [Parameter]
    public EventCallback<string> SelectedMemberChanged { get; set; }

    /// <summary>
    /// Gets whether both runners in the connected run supply the current move types.
    /// </summary>
    private bool UseBothRunners => _combinedCoverageRunId is not null && _combinedCoverageRunId == GetActiveRunId();

    /// <summary>
    /// Removes the connection-state subscription.
    /// </summary>
    public void Dispose()
    {
        UpdateNavigation?.Unregister(UpdateNavigationKey);
        UpdateNavigation?.Unregister(UpdateCoverageKey);
        ConnectionState.Changed -= HandleConnectionChanged;
        RunState.Changed -= HandleRunChanged;
        Connection.ObtainabilityProgress.Changed -= HandlePreparationChanged;
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Loads active-run availability and subscribes to connection changes.
    /// </summary>
    protected override void OnInitialized()
    {
        _connection = ConnectionState.Snapshot;
        _run = RunState.Snapshot;
        InitializeUpdateNavigation();
        UpdateCoverageSelection();
        ConnectionState.Changed += HandleConnectionChanged;
        RunState.Changed += HandleRunChanged;
        Connection.ObtainabilityProgress.Changed += HandlePreparationChanged;
    }

    /// <summary>
    /// Refreshes type coverage for the selected party member when the lookup parameters change.
    /// </summary>
    protected override void OnParametersSet()
    {
        if (EncounterNavigation?.PendingLookup == true)
            _selectedSection = LiveLookupSection.Encounters;
        UpdateCoverageSelection();
    }

    /// <summary>
    /// Selects one runner or both runners as the source of current damaging moves.
    /// </summary>
    /// <param name="change">The source chosen in the coverage picker.</param>
    /// <returns>Completion after applying the move source and any individual runner selection.</returns>
    private Task SelectCoverageMember(ChangeEventArgs change)
        => SelectCoverageSourceAsync(change.Value as string);

    /// <summary>
    /// Applies a coverage source chosen by either the menu or a runner button.
    /// </summary>
    /// <param name="source">A member identifier, the combined option or null for a missing selection.</param>
    /// <returns>Completion after the new source is selected.</returns>
    private async Task SelectCoverageSourceAsync(string? source)
    {
        if (source is null || _run.Roster is not { Members.Count: > 1 } team)
            return;

        if (source == _bothRunners)
        {
            _combinedCoverageRunId = GetActiveRunId();
        }
        else if (team.Members.Any(member => member.MemberId == source))
        {
            _combinedCoverageRunId = null;
            await SelectedMemberChanged.InvokeAsync(source);
        }
        UpdateCoverageSelection();
    }

    /// <summary>
    /// Gets whether the connected game exposes an active Ironmon run.
    /// </summary>
    /// <returns>Whether active-run lookup is available.</returns>
    private bool HasActiveRun()
    {
        return _connection.Status == TrackerConnectionStatus.Connected
            && _connection.CurrentState?.IronmonActive == true
            && _connection.CurrentState.CompletedRun is null
            && GetActiveRunId() is not null;
    }

    /// <summary>
    /// Gets the connected run identifier.
    /// </summary>
    /// <returns>The active run identifier, or null.</returns>
    private string? GetActiveRunId()
        => _connection.CurrentState?.RunId ?? _connection.Game?.RunId;

    /// <summary>
    /// Gets preparation for this active run, independent of archive selection.
    /// </summary>
    /// <returns>The run-specific preparation snapshot.</returns>
    private TrackerObtainabilityProgressSnapshot GetPreparationProgress()
        => Connection.ObtainabilityProgress.GetActiveRunSnapshot(GetActiveRunId());

    /// <summary>
    /// Reveals lookup tabs when automatic or explicit preparation finishes.
    /// </summary>
    /// <param name="sender">The shared preparation state.</param>
    /// <param name="args">The change event arguments.</param>
    private void HandlePreparationChanged(object? sender, EventArgs args)
    {
        _ = InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// Selects one active-run Lookup section.
    /// </summary>
    /// <param name="section">The selected section.</param>
    private void SelectSection(LiveLookupSection section)
    {
        _selectedSection = section;
    }

    /// <summary>
    /// Gets the localized name of one active-run Lookup section.
    /// </summary>
    /// <param name="section">The section to name.</param>
    /// <returns>The localized section name.</returns>
    private string GetSectionName(LiveLookupSection section)
    {
        return section switch
        {
            LiveLookupSection.Trainers => Text["Lookup.Areas.Trainers"],
            LiveLookupSection.Encounters => Text["Lookup.Areas.Encounters"],
            LiveLookupSection.Items => Text["Lookup.Areas.Items"],
            LiveLookupSection.TypeCoverage => Text["Lookup.Coverage.Tab"],
            _ => string.Empty
        };
    }

    /// <summary>
    /// Gets the selected section's area category.
    /// </summary>
    /// <returns>The applicable shared area category.</returns>
    /// <exception cref="InvalidOperationException">Thrown when Type Coverage is selected.</exception>
    private AreaContentCategory GetAreaCategory()
    {
        return _selectedSection switch
        {
            LiveLookupSection.Trainers => AreaContentCategory.Trainer,
            LiveLookupSection.Encounters => AreaContentCategory.Encounter,
            LiveLookupSection.Items => AreaContentCategory.Item,
            _ => throw new InvalidOperationException("Type Coverage does not use an area category.")
        };
    }

    /// <summary>
    /// Refreshes active-run availability after a connection change.
    /// </summary>
    /// <param name="sender">The connection state raising the event.</param>
    /// <param name="args">The connection change event arguments.</param>
    private void HandleConnectionChanged(object? sender, EventArgs args)
    {
        _ = InvokeAsync(() =>
        {
            string? oldRun = GetActiveRunId();
            _connection = ConnectionState.Snapshot;
            if (oldRun is not null && oldRun != GetActiveRunId())
            {
                _combinedCoverageRunId = null;
                _selectedSection = LiveLookupSection.Encounters;
            }

            UpdateCoverageSelection();
            StateHasChanged();
        });
    }

    /// <summary>
    /// Updates current damaging-move defaults after live player state changes.
    /// </summary>
    /// <param name="sender">The run-state service.</param>
    /// <param name="args">The empty change arguments.</param>
    private void HandleRunChanged(object? sender, EventArgs args)
    {
        _ = InvokeAsync(() =>
        {
            _run = RunState.Snapshot;
            UpdateCoverageSelection();
            StateHasChanged();
        });
    }

    /// <summary>
    /// Applies the selected runners' unique damaging move types and resets manual choices when the source changes.
    /// </summary>
    private void UpdateCoverageSelection()
    {
        if (UseBothRunners && _run.Roster is { Members.Count: > 1 } team)
        {
            string pair = string.Join('|', team.Members.Select(member => member.MemberId ?? member.PokemonId).Order(StringComparer.Ordinal));
            var moveTypes = TrackerTypeCoverageMoveSelector.SelectCurrentMoveTypes(team.Members.SelectMany(member => member.Moves));
            _coverageSelection.UpdateCurrentPokemon($"{_bothRunners}|{_combinedCoverageRunId}|{pair}", moveTypes);
        }
        else
        {
            PlayerPokemonSnapshot? player = _run.Roster?.Members.FirstOrDefault(member => member.MemberId == SelectedMemberId) ?? _run.Player;
            _coverageSelection.UpdateCurrentPokemon(player?.MemberId ?? player?.PokemonId, TrackerTypeCoverageMoveSelector.SelectCurrentMoveTypes(player?.Moves ?? []));
        }
        RestoreUpdateCoverage();
    }
}
