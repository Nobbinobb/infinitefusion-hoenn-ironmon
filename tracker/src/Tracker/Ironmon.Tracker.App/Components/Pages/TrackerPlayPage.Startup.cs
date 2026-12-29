using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Pages;

/// <summary>
/// Keeps the run picker available from Play through the first live game menu.
/// </summary>
public partial class TrackerPlayPage
{
    private static readonly TimeSpan _startupTimeout = TimeSpan.FromSeconds(30);
    private IReadOnlyList<GameSaveSlotPayload> _previews = [];
    private GameSaveSlotPayload? _pending;
    private GameHandshakePayload? _menuGame;
    private TrackerGameLauncher? _launcher;
    private string? _previewRoot;
    private DateTimeOffset _waitingSince = DateTimeOffset.UtcNow;
    private bool _timedOut;
    private bool _rulesFirst;

    /// <summary>
    /// Gets or sets the launcher for the selected installation.
    /// </summary>
    [Parameter]
    public TrackerGameLauncher? Launcher { get; set; }

    /// <summary>
    /// Gets or sets the callback for retrying a failed game launch.
    /// </summary>
    [Parameter]
    public EventCallback RetryLaunch { get; set; }

    /// <summary>
    /// Gets the file picker position, deferring it when setup began offline.
    /// </summary>
    private int FileStep => _rulesFirst ? 2 : 1;

    /// <summary>
    /// Gets the position of the editable rule draft.
    /// </summary>
    private int RuleStep => _rulesFirst ? 1 : 2;

    /// <summary>
    /// Gets whether the draft can advance without relying on an unverified file.
    /// </summary>
    private bool CanAdvance => !_busy && ((_rulesFirst && _step == RuleStep) || (CanManageRuns && _selected is not null));

    /// <summary>
    /// Gets whether the player should explicitly retry startup.
    /// </summary>
    private bool CanRetry => ConnectionState.Snapshot.Status is not (TrackerConnectionStatus.Connected or TrackerConnectionStatus.Handshaking)
        && (_launcher?.Failed == true || _timedOut || ConnectionState.Snapshot.Status == TrackerConnectionStatus.Error);

    /// <summary>
    /// Gets whether the currently displayed card can be loaded or queued for verification.
    /// </summary>
    private bool CanContinue => !_busy && !_creating && _pending is null
        && (CanManageRuns || (!_timedOut && !CanRetry && _snapshot?.State != RunManagementProtocol.GameplayState
            && ConnectionState.Snapshot.CurrentState?.IronmonActive != true));

    /// <summary>
    /// Loads the last known saves for this installation independently of live menu discovery.
    /// </summary>
    /// <returns>Completion when the initial preview lookup finishes.</returns>
    protected override async Task OnInitializedAsync()
    {
        _launcher = Launcher;
        _launcher?.LaunchFailed += LaunchFailed;

        ConnectionState.Changed += ConnectionChanged;
        _menuGame = ConnectionState.Snapshot.Game;
        _previewRoot = _menuGame?.GameRoot ?? _launcher?.GameRoot;
        if (_previewRoot is not null)
            _previews = await Task.Run(() => ConnectionState.SavePreviews.Read(_previewRoot));

        if (!_cancellation.IsCancellationRequested)
            _ = PollAsync();
    }

    /// <summary>
    /// Clears a queued action on launch failure without discarding a draft.
    /// </summary>
    private void LaunchFailed()
    {
        _ = InvokeAsync(() =>
        {
            if (_cancellation.IsCancellationRequested || CanManageRuns)
                return;

            _pending = null;
            StateHasChanged();
        });
    }

    /// <summary>
    /// Starts another launch attempt without replaying the previous Continue.
    /// </summary>
    /// <returns>Completion when the launch attempt finishes.</returns>
    private Task RetryAsync()
    {
        _pending = null;
        _status = null;
        _timedOut = false;
        _waitingSince = DateTimeOffset.UtcNow;
        return RetryLaunch.InvokeAsync();
    }

    /// <summary>
    /// Withdraws a Continue that has not been submitted to the game.
    /// </summary>
    private void CancelContinue()
        => _pending = null;

    /// <summary>
    /// Requests the displayed file immediately or remembers that exact revision until the game is ready.
    /// </summary>
    /// <param name="slot">The save shown when Continue was pressed.</param>
    /// <returns>Completion after queuing or submitting the action.</returns>
    private Task ContinueAsync(GameSaveSlotPayload slot)
    {
        if (!CanContinue || _cancellation.IsCancellationRequested)
            return Task.CompletedTask;

        if (CanManageRuns)
            return ExecuteAsync(RunManagementProtocol.ContinueCommand, slot, false, null);

        if (!SavePreviewStore.IsPlayable(slot) || !_previews.Contains(slot))
            return Task.CompletedTask;

        _file = slot.Slot;
        _pending = slot;
        _status = null;
        return Task.CompletedTask;
    }

    /// <summary>
    /// Binds a pending action to the first game session and invalidates it on disconnect or replacement.
    /// </summary>
    /// <param name="sender">The shared connection state.</param>
    /// <param name="args">The connection change notification.</param>
    private void ConnectionChanged(object? sender, EventArgs args)
    {
        TrackerConnectionSnapshot connection = ConnectionState.Snapshot;
        _ = InvokeAsync(() =>
        {
            if (_cancellation.IsCancellationRequested)
                return;

            bool lostSession = _menuGame is not null && !ReferenceEquals(_menuGame, connection.Game);
            if (lostSession || connection.Status is TrackerConnectionStatus.Error or TrackerConnectionStatus.Stopped)
            {
                _timedOut = true;
                InvalidateSelection();
                _snapshot = null;
                _accepted = _busy = false;
            }

            _menuGame = connection.Game;
            if (connection.Status == TrackerConnectionStatus.Connected && connection.Game is { } game
                && SavePreviewStore.InstallationKey(game.GameRoot) != SavePreviewStore.InstallationKey(_previewRoot))
            {
                InvalidateSelection();
                _previews = [];
            }

            StateHasChanged();
        });
    }

    /// <summary>
    /// Requires a fresh selection while preserving the player's draft rules.
    /// </summary>
    private void InvalidateSelection()
    {
        if (_pending is not null || _selected is not null)
            _status = Text[_changed];

        _pending = _selected = null;
        _confirm = _showRules = false;
        if (_creating && (!_rulesFirst || _step != RuleStep))
            _step = FileStep;
    }

    /// <summary>
    /// Polls frequently during startup and at the normal cadence while a menu is open.
    /// </summary>
    /// <returns>Completion on navigation away from the picker.</returns>
    private async Task PollAsync()
    {
        try
        {
            while (!_cancellation.IsCancellationRequested)
            {
                if (!_timedOut && !CanManageRuns && _snapshot?.State != RunManagementProtocol.GameplayState
                    && DateTimeOffset.UtcNow - _waitingSince >= _startupTimeout)
                {
                    _timedOut = true;
                    if (_pending is not null)
                    {
                        _pending = null;
                        _status = Text[_timeoutKey];
                    }

                    StateHasChanged();
                }

                TrackerConnectionSnapshot connection = ConnectionState.Snapshot;
                if (connection.Status == TrackerConnectionStatus.Connected && (!_busy || _accepted))
                    await RefreshMenuAsync(connection.Game);

                bool starting = !CanManageRuns && !_timedOut && !CanRetry && _snapshot?.State != RunManagementProtocol.GameplayState;
                await Task.Delay(starting ? 150 : 2000, _cancellation.Token);
            }
        }
        catch (OperationCanceledException) when (_cancellation.IsCancellationRequested) { }
    }

    /// <summary>
    /// Rejects late responses from a previous game or a picker which has already closed.
    /// </summary>
    /// <param name="game">The handshake at the start of the request.</param>
    /// <returns>Completion after the response has been processed on the renderer.</returns>
    private async Task RefreshMenuAsync(GameHandshakePayload? game)
    {
        try
        {
            GameManagementPayload next = await Requests.GetGameManagementAsync(_cancellation.Token);
            if (!_cancellation.IsCancellationRequested && ReferenceEquals(game, ConnectionState.Snapshot.Game) && (!_busy || _accepted))
                await ApplyMenuAsync(next, game);
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or TimeoutException or TrackerProtocolException)
        {
            if (_cancellation.IsCancellationRequested || !ReferenceEquals(game, ConnectionState.Snapshot.Game))
                return;

            InvalidateSelection();
            _snapshot = null;
            _status = error.Message;
            StateHasChanged();
        }
    }

    /// <summary>
    /// Reconciles the displayed card with a live menu before sending any deferred action.
    /// </summary>
    /// <param name="next">The live management state.</param>
    /// <param name="game">The handshake for the game which returned the menu.</param>
    /// <returns>Completion after any matching Continue has been submitted once.</returns>
    private async Task ApplyMenuAsync(GameManagementPayload next, GameHandshakePayload? game)
    {
        TrackerStartupPreparationStatus preparation = ConnectionState.StartupPreparation.Snapshot.Status;
        if (_accepted && preparation == TrackerStartupPreparationStatus.Running)
            return;

        if (_accepted && next.State == _snapshot?.State && next.MenuId == _snapshot?.MenuId && preparation != TrackerStartupPreparationStatus.Failed)
        {
            if (DateTimeOffset.UtcNow - _acceptedAt < _startupTimeout)
                return;

            _status = Text[_timeoutKey];
        }

        _busy = _accepted = false;
        if (next.State == RunManagementProtocol.StartingState && _snapshot?.State == next.State)
            return;

        if (_snapshot?.MenuId is not null && _snapshot.MenuId != next.MenuId)
            InvalidateSelection();

        _snapshot = next;
        if (!CanManageRuns)
        {
            if (next.State != RunManagementProtocol.StartingState)
                InvalidateSelection();

            StateHasChanged();
            return;
        }

        _timedOut = false;
        if (_selected is { } reviewed && !Manual.Any(slot => slot.Slot == reviewed.Slot && slot.Revision == reviewed.Revision))
            InvalidateSelection();

        if (_creating && _rulesFirst && _selected is null)
            _selected = Manual.FirstOrDefault(slot => !slot.Occupied);

        if (_file is not null && !Saves.Exists(slot => slot.Slot == _file))
        {
            _status = Text[_changed];
            _showRules = false;
        }

        string? previewRoot = _previewRoot;
        _previews = Saves;
        _previewRoot = game?.GameRoot;
        _file = CurrentSave?.Slot;
        if (_pending is { } pending)
        {
            _pending = null;
            if (DateTimeOffset.UtcNow - _waitingSince >= _startupTimeout)
            {
                _status = Text[_timeoutKey];
            }
            else if (game is not null && ConnectionState.Snapshot.CurrentState?.IronmonActive != true
                && SavePreviewStore.InstallationKey(previewRoot) is { } key && key == SavePreviewStore.InstallationKey(game.GameRoot)
                && CurrentSave is { } current && current.Slot == pending.Slot && current.Revision == pending.Revision)
            {
                await ExecuteAsync(RunManagementProtocol.ContinueCommand, current, false, null);
            }
            else
            {
                _status = Text[_changed];
            }
        }

        StateHasChanged();
    }
}
