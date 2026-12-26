using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Components.Pages;

/// <summary>
/// Provides Ironmon run creation and continuation at the connected game's title screen or main menu.
/// </summary>
public partial class TrackerPlayPage : IDisposable
{
    private const string SelectedStepClass = "selected";
    private const string StepAriaCurrent = "step";
    private readonly CancellationTokenSource _cancellation = new();
    private GameManagementPayload? _snapshot;
    private GameSaveSlotPayload? _selected;
    private List<IronmonRuleProfile> _profiles = RunProfileStore.Load();
    private string _format = string.Empty;
    private string _wild = RunManagementProtocol.MixedPolicy;
    private string _trainer = RunManagementProtocol.MixedPolicy;
    private string _starter = RunManagementProtocol.MixedPolicy;
    private string _unfusion = RunManagementProtocol.RandomUnfusion;
    private string _profileName = string.Empty;
    private string? _status;
    private int _profileIndex;
    private int _step = 1;
    private bool _creating;
    private bool _busy;
    private bool _confirm;
    private bool _profileOpen;
    private bool _showRules;
    private bool _accepted;
    private DateTimeOffset _acceptedAt;
    private const string _keepExistingKey = "Prism.KeepExisting";
    private const string _keepOneKey = "Prism.KeepOne";
    private const string _keepCountKey = "Prism.KeepCount";
    private const string _timeoutKey = "Prism.WaitForRun";
    private const string _notAcceptedKey = "Prism.NotAccepted";
    private const string _profileLengthKey = "Prism.ProfileLength";
    private const string _profileLimitKey = "Prism.ProfileLimit";
    private const string _profileSavedKey = "Prism.ProfileSaved";
    private const string _needsDoublesKey = "Prism.NeedsDoubles";
    private string? _file;
    private const string _changed = "Prism.SelectionChanged";
    private const string _mixed = "Prism.Mixed";
    private const string _fusions = "Prism.Fusions";
    private const string _normal = "Prism.Normal";
    private const string _singles = "Prism.Singles";
    private const string _doubles = "Prism.Doubles";
    private const string _random = "Prism.Random";
    private const string _choice = "Prism.Choice";
    private const string _shortRandom = "Prism.ShortRandom";
    private const string _shortChoice = "Prism.ShortChoice";
    private const string _fusionSummary = "Prism.FusionSummary";
    private const string _normalSummary = "Prism.NormalSummary";
    private static readonly IReadOnlyDictionary<string, UiIconKind> _formatIcons = new Dictionary<string, UiIconKind>
    {
        [string.Empty] = UiIconKind.Person,
        [RunManagementProtocol.ExperimentalDoubles] = UiIconKind.Team
    };

    private const string _completedStep = "complete";

    /// <summary>
    /// Gets the manual files offered by the current menu.
    /// </summary>
    private IEnumerable<GameSaveSlotPayload> Manual => (_snapshot?.Slots ?? []).Where(slot => slot.Manual);

    /// <summary>
    /// Gets the manual slot snapshot used by the save picker.
    /// </summary>
    private IReadOnlyList<GameSaveSlotPayload> ManualSlots => [.. Manual];

    /// <summary>
    /// Gets the occupied files that cannot currently be loaded.
    /// </summary>
    private IEnumerable<GameSaveSlotPayload> UnavailableSaves => Manual.Where(slot => slot.Occupied && !slot.Loadable);

    /// <summary>
    /// Gets the message about existing saves retained when an empty slot is selected.
    /// </summary>
    private string RetainedSavesDescription => Manual.Count(slot => slot.Occupied) switch
    {
        0 => Text[_keepExistingKey],
        1 => Text[_keepOneKey],
        var count => Text[_keepCountKey, count]
    };

    /// <summary>
    /// Gets the valid run carousel in game order.
    /// </summary>
    private List<GameSaveSlotPayload> Saves => [.. Manual.Where(slot => slot.Ironmon && slot.Loadable)];

    /// <summary>
    /// Gets the latest saved run when a modification time is available.
    /// </summary>
    private GameSaveSlotPayload? Latest => Saves.MaxBy(slot => slot.ModifiedSeconds ?? 0);

    /// <summary>
    /// Gets the active carousel file, falling back only for display.
    /// </summary>
    private GameSaveSlotPayload? CurrentSave => Saves.Find(slot => slot.Slot == _file) ?? Latest;

    /// <summary>
    /// Gets whether the draft name identifies a previously saved profile.
    /// </summary>
    private bool Updating => _profiles.Exists(profile => string.Equals(profile.Name, _profileName.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Gets the available randomization policies.
    /// </summary>
    private IReadOnlyList<(string, string, bool)> Policies => [(RunManagementProtocol.MixedPolicy, Text[_mixed], false), (RunManagementProtocol.FusionPolicy, Text[_fusions], false), (RunManagementProtocol.NormalPolicy, Text[_normal], false)];

    /// <summary>
    /// Gets the formats supported by the connected game.
    /// </summary>
    private IReadOnlyList<(string, string, bool)> Formats => [(string.Empty, Text[_singles], false), (RunManagementProtocol.ExperimentalDoubles, Text[_doubles], ConnectionState.Snapshot.Game?.DoublesRosterVersion != 1)];

    /// <summary>
    /// Gets the unfusion policies.
    /// </summary>
    private IReadOnlyList<(string, string, bool)> Unfusion => [(RunManagementProtocol.RandomUnfusion, Text[_shortRandom], false), (RunManagementProtocol.ChooseUnfusion, Text[_shortChoice], false)];

    /// <summary>
    /// Gets or sets the callback for returning to the live tracker.
    /// </summary>
    [Parameter]
    public EventCallback BackRequested { get; set; }

    /// <summary>
    /// Gets or sets the label identifying the live tab to return to.
    /// </summary>
    [Parameter]
    public string? ReturnLabel { get; set; }

    /// <summary>
    /// Gets or sets the notification after the game accepts a request.
    /// </summary>
    [Parameter]
    public EventCallback Accepted { get; set; }

    /// <summary>
    /// Gets whether the connected game is ready for run management at the title screen or main menu.
    /// </summary>
    private bool CanManageRuns => ConnectionState.Snapshot.Status == TrackerConnectionStatus.Connected && _snapshot?.State is RunManagementProtocol.MainMenuState or RunManagementProtocol.TitleScreenState;

    /// <summary>
    /// Unsubscribes from connection changes and cancels polling when the page is disposed.
    /// </summary>
    public void Dispose()
    {
        ConnectionState.Changed -= ConnectionChanged;
        _cancellation.Cancel();
    }

    /// <summary>
    /// Gets the display label for a species-policy identifier.
    /// </summary>
    /// <param name="policy">The wire identifier.</param>
    /// <returns>The custom-fusion or normal-species label, or the mixed-policy label for other identifiers.</returns>
    internal static string PolicyLabel(string policy)
    {
        return policy switch
        {
            RunManagementProtocol.FusionPolicy => _fusionSummary,
            RunManagementProtocol.NormalPolicy => _normalSummary,
            _ => _mixed
        };
    }

    /// <summary>
    /// Gets the display label for an unfusion-rule identifier.
    /// </summary>
    /// <param name="setting">The saved or draft unfusion rule.</param>
    /// <returns>The random-component or player-choice label.</returns>
    internal static string UnfusionLabel(string setting)
        => setting == RunManagementProtocol.RandomUnfusion ? _random : _choice;

    /// <summary>
    /// Starts title-state polling for the mounted page.
    /// </summary>
    protected override void OnInitialized()
    {
        ConnectionState.Changed += ConnectionChanged;
        _ = PollAsync();
    }

    /// <summary>
    /// Rotates the carousel while preserving an available rules overlay.
    /// </summary>
    /// <param name="delta">The signed file offset.</param>
    private void StepSave(int delta)
    {
        var saves = Saves;
        if (_busy || saves.Count == 0)
            return;

        var next = saves[(saves.IndexOf(CurrentSave!) + delta + saves.Count) % saves.Count];
        _file = next.Slot;
        _showRules &= next.Rules is not null;
        _status = null;
    }

    /// <summary>
    /// Hides the rule overlay without changing the selected save.
    /// </summary>
    /// <param name="args">The key event from the run manager.</param>
    private void HandlePlayKey(KeyboardEventArgs args)
    {
        if (args.Key == TrackerKeyboardKeys.Escape)
            _showRules = false;
    }

    /// <summary>
    /// Starts naming a profile without changing the run draft.
    /// </summary>
    private void OpenProfile()
    {
        _profileName = string.Empty;
        _status = null;
        _profileOpen = true;
    }

    /// <summary>
    /// Discards an unsubmitted profile name.
    /// </summary>
    private void CancelProfile()
    {
        _profileOpen = false;
        _status = null;
    }

    /// <summary>
    /// Rerenders run availability when the shared connection state changes.
    /// </summary>
    /// <param name="sender">The shared connection state.</param>
    /// <param name="args">The connection change notification.</param>
    private void ConnectionChanged(object? sender, EventArgs args)
    {
        _ = InvokeAsync(() =>
        {
            if (ConnectionState.Snapshot.Status != TrackerConnectionStatus.Connected)
            {
                _snapshot = null;
                _accepted = _confirm = _profileOpen = false;
                _busy = false;
            }

            StateHasChanged();
        });
    }

    /// <summary>
    /// Refreshes game-owned slot and menu state without simulating game input.
    /// </summary>
    /// <returns>A task representing polling until the page is disposed.</returns>
    private async Task PollAsync()
    {
        using PeriodicTimer timer = new(TimeSpan.FromSeconds(2));
        try
        {
            do
            {
                if (ConnectionState.Snapshot.Status == TrackerConnectionStatus.Connected && (!_busy || _accepted))
                {
                    try
                    {
                        GameManagementPayload next = await Requests.GetGameManagementAsync(_cancellation.Token);
                        await InvokeAsync(() =>
                        {
                            if (_cancellation.IsCancellationRequested || (_busy && !_accepted))
                                return;

                            if (_accepted && ConnectionState.StartupPreparation.Snapshot.Status == TrackerStartupPreparationStatus.Running)
                                return;

                            if (_accepted && next.State == _snapshot?.State && next.MenuId == _snapshot?.MenuId && ConnectionState.StartupPreparation.Snapshot.Status != TrackerStartupPreparationStatus.Failed)
                            {
                                if (DateTimeOffset.UtcNow - _acceptedAt < TimeSpan.FromSeconds(30))
                                    return;

                                _status = Text[_timeoutKey];
                            }
                            _busy = _accepted = false;
                            if (_snapshot?.MenuId != next.MenuId)
                            {
                                _creating = _confirm = _profileOpen = _showRules = false;
                                _selected = null;
                            }
                            else if (_selected is { } reviewed && !next.Slots.Any(slot => slot.Slot == reviewed.Slot && slot.Revision == reviewed.Revision))
                            {
                                _confirm = _profileOpen = false;
                                _selected = null;
                                _step = 1;
                                _status = Text[_changed];
                            }

                            if (_snapshot is null && !_accepted && !_creating && !_profileOpen)
                                _status = null;
                            _snapshot = next;
                            if (_file is not null && !Saves.Exists(slot => slot.Slot == _file))
                            {
                                _status = Text[_changed];
                                _showRules = false;
                            }

                            _file = CurrentSave?.Slot;
                            StateHasChanged();
                        });
                    }
                    catch (Exception error) when (error is IOException or InvalidOperationException or TimeoutException or TrackerProtocolException)
                    {
                        await InvokeAsync(() =>
                        {
                            if (_cancellation.IsCancellationRequested)
                                return;

                            _confirm = _profileOpen = false;
                            _snapshot = null;
                            _status = error.Message;
                            StateHasChanged();
                        });
                    }
                }
            } while (await timer.WaitForNextTickAsync(_cancellation.Token));
        }
        catch (OperationCanceledException) when (_cancellation.IsCancellationRequested) { }
    }

    /// <summary>
    /// Opens the save-selection step.
    /// </summary>
    private void BeginNew()
    {
        _creating = true;
        _selected = Manual.FirstOrDefault(slot => !slot.Occupied);
        _step = 1;
        _status = null;
        ApplyProfile();
    }

    /// <summary>
    /// Selects a real manual game slot.
    /// </summary>
    /// <param name="slot">The current slot snapshot.</param>
    private void SelectSlot(GameSaveSlotPayload slot)
        => _selected = slot;

    /// <summary>
    /// Returns to a completed step from the navigation bar or review screen.
    /// </summary>
    /// <param name="step">The one-based step to edit.</param>
    private void SelectStep(int step)
        => _step = step;

    /// <summary>
    /// Advances the new-run wizard.
    /// </summary>
    private void Next()
        => _step++;

    /// <summary>
    /// Returns to the previous step or closes the wizard.
    /// </summary>
    private void Back()
    {
        if (_step > 1)
        {
            _step--;
        }
        else
        {
            _creating = false;
        }
    }

    /// <summary>
    /// Gets the selected-state CSS class for one wizard step.
    /// </summary>
    /// <param name="step">The displayed step.</param>
    /// <returns>The selected-state class for the active step, or null for another step.</returns>
    private string? StepClass(int step)
        => _step == step ? SelectedStepClass : step < _step ? _completedStep : null;

    /// <summary>
    /// Selects a stored profile and copies its rules.
    /// </summary>
    /// <param name="args">The change event containing the selected profile index.</param>
    private void SelectProfile(ChangeEventArgs args)
    {
        if (!int.TryParse(args.Value?.ToString(), out int index) || index < 0 || index >= _profiles.Count)
            return;

        _profileIndex = index;
        ApplyProfile();
    }

    /// <summary>
    /// Copies a template into this wizard's independent draft.
    /// </summary>
    private void ApplyProfile()
    {
        IronmonRuleProfile profile = _profiles[_profileIndex];
        _format = profile.Rules.RunFormat ?? string.Empty;
        _wild = profile.Rules.WildPolicy;
        _trainer = profile.Rules.TrainerPolicy;
        _starter = profile.Rules.StarterPolicy;
        _unfusion = profile.Rules.UnfusionSetting;
        _profileName = profile.Name;
    }

    /// <summary>
    /// Creates an immutable copy of the draft rules.
    /// </summary>
    /// <returns>A new rule record containing the current draft selections.</returns>
    private IronmonRunRules Rules()
        => new() { RunFormat = _format.Length == 0 ? null : _format, WildPolicy = _wild, TrainerPolicy = _trainer, StarterPolicy = _starter, UnfusionSetting = _unfusion };

    /// <summary>
    /// Saves or updates a named template without editing any game save.
    /// </summary>
    private void SaveProfile()
    {
        string name = _profileName.Trim();
        if (name.Length is < 1 or > 40)
        {
            _status = Text[_profileLengthKey];
            return;
        }

        int index = _profiles.FindIndex(profile => string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase));
        if (index < 0 && _profiles.Count >= 32)
        {
            _status = Text[_profileLimitKey];
            return;
        }

        IronmonRuleProfile profile = new() { Name = name, Rules = Rules() };
        if (index >= 0)
        {
            _profiles[index] = profile;
        }
        else
        {
            _profiles.Add(profile);
            index = _profiles.Count - 1;
        }

        _profileIndex = index;
        RunProfileStore.Save(_profiles);
        _profileOpen = false;
        _status = Text[_profileSavedKey];
    }

    /// <summary>
    /// Opens overwrite confirmation for an occupied slot or requests a new run in an empty slot.
    /// </summary>
    /// <returns>A completed task when confirmation is required, or the task that requests the new run.</returns>
    private Task RequestStart()
    {
        if (_format == RunManagementProtocol.ExperimentalDoubles && ConnectionState.Snapshot.Game?.DoublesRosterVersion != 1)
        {
            _status = Text[_needsDoublesKey];
            return Task.CompletedTask;
        }

        if (_selected?.Occupied == true)
        {
            _confirm = true;
            return Task.CompletedTask;
        }

        return StartAsync(false);
    }

    /// <summary>
    /// Closes overwrite confirmation without changing a save.
    /// </summary>
    private void CancelConfirm()
        => _confirm = false;

    /// <summary>
    /// Requests a new Ironmon run with the current draft rules and overwrite choice.
    /// </summary>
    /// <param name="overwrite">Whether the player confirmed replacement.</param>
    /// <returns>A task representing the run-management request and status update.</returns>
    private Task StartAsync(bool overwrite)
        => ExecuteAsync(RunManagementProtocol.StartCommand, _selected!, overwrite, Rules());

    /// <summary>
    /// Requests continuation of the selected Ironmon save.
    /// </summary>
    /// <param name="slot">The selected saved run.</param>
    /// <returns>A task representing the run-management request and status update.</returns>
    private Task ContinueAsync(GameSaveSlotPayload slot)
        => ExecuteAsync(RunManagementProtocol.ContinueCommand, slot, false, null);

    /// <summary>
    /// Sends a request for the reviewed menu and save revision, then displays acceptance or failure.
    /// </summary>
    /// <param name="command">The title action.</param>
    /// <param name="slot">The reviewed save snapshot.</param>
    /// <param name="overwrite">Explicit replacement consent.</param>
    /// <param name="rules">New-run rules, when creating.</param>
    /// <returns>A task representing the request and its displayed outcome.</returns>
    private async Task ExecuteAsync(string command, GameSaveSlotPayload slot, bool overwrite, IronmonRunRules? rules)
    {
        if (_busy || !CanManageRuns || !_snapshot!.Slots.Any(current => current.Slot == slot.Slot && current.Revision == slot.Revision))
            return;

        _busy = true;
        _status = null;
        try
        {
            GameManagementResponsePayload response = await Requests.ManageGameAsync(command, new() { MenuId = _snapshot?.MenuId, Slot = slot.Slot, Revision = slot.Revision, Overwrite = overwrite, Rules = rules }, _cancellation.Token);
            if (_cancellation.IsCancellationRequested)
                return;

            if (response.Accepted)
            {
                _acceptedAt = DateTimeOffset.UtcNow;
                _accepted = true;
                _confirm = false;
                await Accepted.InvokeAsync();
            }
            else
            {
                _status = Text[_notAcceptedKey];
            }
        }
        catch (OperationCanceledException) when (_cancellation.IsCancellationRequested)
        {
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or TimeoutException or TrackerProtocolException)
        {
            _status = error.Message;
        }
        finally
        {
            _busy = _accepted;
        }
    }
}
