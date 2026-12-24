using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using Ironmon.Updater.Core;
using Ironmon.Updater.Infrastructure;

namespace Ironmon.Updater;

/// <summary>
/// Shows progress and recovery independently while the game and tracker are closed.
/// </summary>
internal sealed partial class UpdaterWindow : Window
{
    private const string _cacheDirectory = "Ironmon/Updater/downloads";
    private readonly string[] _arguments;
    private readonly ITransactionAuthority _authority;
    private readonly CancellationTokenSource _cancellation = new();
    private bool _running;
    private bool _restoring;
    private UpdaterHandoffRequest? _request;
    private bool _retryRecovery;
    private PreparedIronmonUpdate? _directProtected;

    /// <summary>
    /// Builds the independent native progress window without modifying any existing tracker view.
    /// </summary>
    /// <param name="arguments">The bounded process entry point.</param>
    /// <param name="authority">The independently supplied release and component verifier.</param>
    internal UpdaterWindow(string[] arguments, ITransactionAuthority authority)
    {
        _arguments = [.. arguments];
        _authority = authority;
        InitializeComponent();
        ShowWaiting(UpdaterText.UpdaterWindowIronmonUpdate, UpdaterText.UpdaterWindowPreparingIndependentRecovery);
    }

    /// <summary>
    /// Ends the operation after cleanup and closes a clean committed update after its tracker has restarted.
    /// </summary>
    /// <param name="result">The durable installation outcome, or null after cancellation or an unexpected failure.</param>
    /// <param name="trackerRestarted">Whether this helper successfully started the tracker for the completed handoff.</param>
    internal void CompleteOperation(TransactionResult? result, bool trackerRestarted)
    {
        _running = false;
        if (result is not null)
        {
            _retryRecovery = result.Phase == TransactionPhase.RecoveryRequired;
            ShowOutcome(result);
        }

        ShowTerminalAction(_retryRecovery && !_cancellation.IsCancellationRequested);
        if (trackerRestarted && result is { Phase: TransactionPhase.Committed, Error: null, RelaunchError: null })
            Close();
    }

    /// <summary>
    /// Runs a bounded handoff or direct recovery and keeps installation failures visible in this independent process.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="args">The load event.</param>
    private async void HandleLoaded(object sender, RoutedEventArgs args)
    {
        _running = true;
        _restoring = false;
        TransactionResult? result = null;
        var trackerRestarted = false;
        bool acceptingProgress = true;
        using var progressScope = new InstallationProgressScope(value => Dispatcher.InvokeAsync(() =>
        {
            if (acceptingProgress)
                ShowProgress(value);
        }));

        try
        {
            if (_arguments.Length == 2 && _arguments[0] == UpdaterHandoff.HandoffArgument)
            {
                var request = _request ?? await UpdaterHandoff.AcceptAsync(_arguments[1], ValidateHandoffAsync, _cancellation.Token);
                if (_retryRecovery && request.ProtectedPreparation is not null)
                    request = request with { ProtectedPreparation = await OpenProtectedRecoveryAsync(request.InstallationRoot, request.TransactionId, _cancellation.Token) };

                _request = request;
                if (request.ProtectedPreparation is { } protectedPreparation)
                {
                    await ProtectedUpdateClient.PreserveAsync(protectedPreparation, request.Navigation, _cancellation.Token);
                }
                else
                {
                    TrackerRelaunch.Preserve(request);
                }

                SetStatus(UpdaterText.UpdaterWindowClosingTheTrackerAndWaitingForTheGameTo);
                if (request.Game is not null)
                    await request.Game.WaitForExitAsync(requestClose: true, SetStatus, _cancellation.Token);

                await request.Tracker.WaitForExitAsync(requestClose: false, SetStatus, _cancellation.Token);
                await UpdateProcessIdentity.WaitForInstallationIdleAsync(request.InstallationRoot, UpdaterHandoff.TrackerRelativePath, _cancellation.Token);
                if (request.Recover || _retryRecovery)
                {
                    ShowBackupCheck();
                    result = request.ProtectedPreparation is { } recovery
                        ? await ProtectedUpdateClient.RecoverAsync(recovery, _cancellation.Token)
                        : await Engine(request.InstallationRoot).RecoverAsync(request.InstallationRoot, request.TransactionId, _cancellation.Token);
                }
                else
                {
                    result = request.ProtectedPreparation is { } preparation
                        ? await ProtectedUpdateClient.ApplyAsync(preparation, _cancellation.Token)
                        : await Engine(request.InstallationRoot).ApplyAsync(request.InstallationRoot, request.TransactionId, cancellationToken: _cancellation.Token);
                }

                if (result.Phase is TransactionPhase.Committed or TransactionPhase.RolledBack)
                {
                    try
                    {
                        await TrackerRelaunch.StartAsync(request.InstallationRoot, request.TransactionId);
                        trackerRestarted = true;
                    }
                    catch (Exception error)
                    {
                        result = result with { RelaunchError = error.Message };
                    }
                }
            }
            else if (_arguments.Length == 3 && _arguments[0] == UpdaterHandoff.RecoverArgument && Guid.TryParse(_arguments[2], out var id))
            {
                ShowBackupCheck();
                result = await RecoverDirectAsync(_arguments[1], id, _cancellation.Token);
            }
            else
            {
                throw new InvalidOperationException(UpdaterText.UpdaterWindowStartThisHelperFromTheTrackerOrUseThe);
            }
        }
        catch (OperationCanceledException)
        {
            result = null;
            await CancelPreparedAsync();
        }
        catch (Exception error)
        {
            result = null;
            _retryRecovery = _request is not null || _directProtected is not null;
            ShowMessage(_attentionIcon, _retryRecovery ? UpdaterText.UpdaterWindowRecoveryAttention : UpdaterText.UpdaterWindowUpdateAttention, error.Message);
        }
        finally
        {
            acceptingProgress = false;
            if (_request?.ProtectedPreparation is { } prepared)
                await ProtectedUpdateClient.EndSessionAsync(prepared);

            if (_directProtected is { } direct)
            {
                await ProtectedUpdateClient.EndSessionAsync(direct);
                _directProtected = null;
            }

            CompleteOperation(result, trackerRestarted);
        }
    }

    /// <summary>
    /// Independently authenticates the selected operation before acknowledging that the tracker may close.
    /// </summary>
    /// <param name="request">The bounded tracker handoff.</param>
    /// <param name="cancellationToken">The acknowledgement token.</param>
    /// <returns>The preparation or recovery authorization check.</returns>
    private Task ValidateHandoffAsync(UpdaterHandoffRequest request, CancellationToken cancellationToken)
        => request.ProtectedPreparation is { } prepared ? ProtectedUpdateClient.ValidateAsync(prepared, cancellationToken) : request.Recover ? Engine(request.InstallationRoot).ValidateRecoveryAsync(request.InstallationRoot, request.TransactionId, cancellationToken) : Engine(request.InstallationRoot).ValidatePreparedAsync(request.InstallationRoot, request.TransactionId, cancellationToken);

    /// <summary>
    /// Requests administrator recovery from the independent retained helper when the tracker cannot start.
    /// </summary>
    /// <param name="root">The affected installation.</param>
    /// <param name="id">The retained transaction.</param>
    /// <param name="cancellationToken">The recovery token.</param>
    /// <returns>The independently authenticated restoration result.</returns>
    private async Task<TransactionResult> RecoverDirectAsync(string root, Guid id, CancellationToken cancellationToken)
    {
        await UpdateProcessIdentity.WaitForInstallationIdleAsync(root, UpdaterHandoff.TrackerRelativePath, cancellationToken);

        if (!ProtectedUpdateClient.RequiresElevation(root))
            return await Engine(root).RecoverAsync(root, id, cancellationToken);

        _directProtected = await OpenProtectedRecoveryAsync(root, id, cancellationToken);
        return await ProtectedUpdateClient.RecoverAsync(_directProtected, cancellationToken);
    }

    /// <summary>
    /// Opens a fresh administrator capability for each explicit recovery attempt.
    /// </summary>
    /// <param name="root">The selected installation.</param>
    /// <param name="id">The interrupted transaction.</param>
    /// <param name="cancellationToken">The recovery token.</param>
    /// <returns>The authenticated recovery session.</returns>
    private static async Task<PreparedIronmonUpdate> OpenProtectedRecoveryAsync(string root, Guid id, CancellationToken cancellationToken)
    {
        using var http = new ReleaseHttpClient();
        var downloads = new ReleaseDownloadStore(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), _cacheDirectory), http);
        var client = new ProtectedUpdateClient(UpdaterTrust.CreateVerifier(), downloads);
        return await client.OpenRecoveryAsync(root, id, cancellationToken);
    }

    /// <summary>
    /// Releases untouched preparation and reopens the tracker when cancellation happens while waiting for game closure.
    /// </summary>
    /// <returns>The safe cancellation outcome, retaining independent recovery if application had already begun.</returns>
    private async Task CancelPreparedAsync()
    {
        if (_request is not { Recover: false } request || _retryRecovery)
        {
            ShowMessage(_restoreIcon, UpdaterText.UpdaterWindowUpdateCancelled, UpdaterText.UpdaterWindowRecoveryWasCancelledBeforeRestorationYourBackupsHaveBeen);
            return;
        }

        try
        {
            if (request.ProtectedPreparation is { } prepared)
            {
                await ProtectedUpdateClient.DiscardAsync(prepared);
            }
            else
            {
                await Engine(request.InstallationRoot).DiscardPreparedAsync(request.InstallationRoot, request.TransactionId);
            }

            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await request.Tracker.WaitForExitAsync(requestClose: false, cancellationToken: wait.Token);
            await TrackerRelaunch.StartAsync(request.InstallationRoot, request.TransactionId);
            ShowMessage(_restoreIcon, UpdaterText.UpdaterWindowUpdateCancelled, UpdaterText.UpdaterWindowTheUpdateWasCancelledYourInstalledGameAndTracker);
        }
        catch (Exception error)
        {
            ShowMessage(_attentionIcon, UpdaterText.UpdaterWindowUpdateAttention, UpdaterText.UpdaterWindowCancellationNeedsAttentionYourRecoveryCopiesHaveBeenKept, error.Message);
        }
    }

    /// <summary>
    /// Creates the same transaction engine for normal application and standalone recovery.
    /// </summary>
    /// <param name="root">The authorized installation.</param>
    /// <returns>The process-independent transaction engine.</returns>
    private UpdateTransaction Engine(string root)
        => new(_authority, token => UpdateProcessIdentity.EnsureInstallationIdleAsync(root, UpdaterHandoff.TrackerRelativePath, token));

    /// <summary>
    /// Cancels preparation or requests rollback, then waits for the engine to reach a safe terminal state.
    /// </summary>
    /// <param name="sender">The action button.</param>
    /// <param name="args">The click event.</param>
    private void HandleAction(object sender, RoutedEventArgs args)
    {
        if (_running)
        {
            _cancellation.Cancel();
            SetActionsEnabled(false);
            ShowWaiting(UpdaterText.UpdaterWindowCancelling, UpdaterText.UpdaterWindowCancellingDetail);
        }
        else if (_retryRecovery && !_cancellation.IsCancellationRequested)
        {
            ShowBackupCheck();
            HandleLoaded(this, new RoutedEventArgs());
        }
        else
        {
            Close();
        }
    }

    /// <summary>
    /// Routes a title bar close through the same cancellation checks as a system close request.
    /// </summary>
    /// <param name="sender">The title bar close button.</param>
    /// <param name="args">The button click.</param>
    private void HandleClose(object sender, RoutedEventArgs args)
        => Close();

    /// <summary>
    /// Moves the fixed-size window when the title area is dragged.
    /// </summary>
    /// <param name="sender">The draggable title area.</param>
    /// <param name="args">The left mouse button press.</param>
    private void HandleTitleMouseDown(object sender, MouseButtonEventArgs args)
    {
        if (args.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    /// <summary>
    /// Treats closing the window as a cancellation request rather than abandoning a live transaction.
    /// </summary>
    /// <param name="sender">The helper window.</param>
    /// <param name="args">The cancellable close event.</param>
    private void HandleClosing(object? sender, CancelEventArgs args)
    {
        if (!_running)
            return;

        args.Cancel = true;
        if (!_restoring && !_cancellation.IsCancellationRequested)
            HandleAction(this, new RoutedEventArgs());
    }

    /// <summary>
    /// Releases cancellation resources after the engine has stopped and the helper window is closed.
    /// </summary>
    /// <param name="sender">The helper window.</param>
    /// <param name="args">The close event.</param>
    private void HandleClosed(object? sender, EventArgs args)
        => _cancellation.Dispose();
}
