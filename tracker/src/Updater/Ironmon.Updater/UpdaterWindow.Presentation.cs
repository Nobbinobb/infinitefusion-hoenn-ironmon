using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Ironmon.Updater.Core;
using Ironmon.Updater.Infrastructure;

namespace Ironmon.Updater;

/// <summary>
/// Presents measured installation work and the durable result in the standalone recovery window.
/// </summary>
internal sealed partial class UpdaterWindow
{
    private const string _restoreIcon = "RestoreIcon";
    private const string _attentionIcon = "AttentionIcon";
    private const string _completeIcon = "CompleteIcon";
    private const string _secondaryStyle = "ActionButton";
    private const string _primaryStyle = "PrimaryAction";
    private const string _retryLabel = "RetryLabel";
    private const string _percentageFormat = "P0";

    /// <summary>
    /// Gets whether the operation is a recovery request or an automatic rollback after application started.
    /// </summary>
    private bool IsRecovering
        => _request?.Recover == true || _retryRecovery || _arguments is [UpdaterHandoff.RecoverArgument, _, _] || _restoring;

    /// <summary>
    /// Displays measurements for the current stage and locks cancellation once restoration has begun.
    /// </summary>
    /// <param name="value">The stage and its measured counts, or a zero total for unmeasured work.</param>
    internal void ShowProgress(InstallationProgress value)
    {
        bool restoring = value.Stage == InstallationStage.RestoringFiles;
        if (restoring)
        {
            _restoring = true;
            SetActionsEnabled(false);
        }
        else if (_cancellation.IsCancellationRequested && !_restoring)
        {
            return;
        }

        string stage = new InstallationProgress(value.Stage).Text;
        bool checkingBackup = value.Stage == InstallationStage.VerifyingRecovery && IsRecovering;
        _heading.Text = restoring ? UpdaterText.UpdaterWindowRestoringFiles : checkingBackup ? UpdaterText.UpdaterWindowCheckingBackup : stage;
        _status.Text = GetStageInstructions(checkingBackup);
        _footer.Text = restoring || checkingBackup ? stage : string.Empty;
        _progress.IsIndeterminate = value.Total <= 0;
        _progress.Maximum = Math.Max(1, value.Total);
        _progress.Value = value.Completed;
        _readout.Text = FormatReadout(value);
        _percent.Text = value.Total > 0 ? ((double)value.Completed / value.Total).ToString(_percentageFormat, CultureInfo.CurrentCulture) : string.Empty;
    }

    /// <summary>
    /// Describes recovery, handoff validation or installation without implying a prepared update is already applying.
    /// </summary>
    /// <param name="checkingBackup">Whether retained recovery copies are being verified.</param>
    /// <returns>Instructions for the current stage.</returns>
    private string GetStageInstructions(bool checkingBackup)
    {
        if (IsRecovering)
            return checkingBackup ? UpdaterText.UpdaterWindowCheckingBackupDetail : UpdaterText.UpdaterWindowKeepClosed;

        return _request is null ? UpdaterText.UpdaterWindowPreparingIndependentRecovery : UpdaterText.UpdaterWindowInstallingTheUpdateAndVerifyingFiles;
    }

    /// <summary>
    /// Keeps file counts distinct from byte measurements and avoids an estimated overall percentage.
    /// </summary>
    /// <param name="value">The current stage measurement.</param>
    /// <returns>The measured count or a localized waiting message when no measurement is available.</returns>
    private static string FormatReadout(InstallationProgress value)
    {
        if (value is { Completed: 0, Total: 0, Bytes: 0 })
            return UpdaterText.UpdaterWindowPleaseWait;

        if (value.Total > 0
            && value.Stage is InstallationStage.RestoringFiles or InstallationStage.InstallingFiles or InstallationStage.VerifyingRecovery
                or InstallationStage.CheckingInstallation or InstallationStage.VerifyingInstallation)
            return UpdaterText.UpdaterWindowFiles(value.Completed, value.Total);

        return value.Text;
    }

    /// <summary>
    /// Keeps the title bar and footer actions in sync during cancellation and non-interruptible restoration.
    /// </summary>
    /// <param name="enabled">Whether the user may request cancellation or dismiss the result.</param>
    private void SetActionsEnabled(bool enabled)
    {
        _action.IsEnabled = enabled;
        _close.IsEnabled = enabled;
    }

    /// <summary>
    /// Displays a process-waiting message on the window's UI thread.
    /// </summary>
    /// <param name="message">The user-facing shutdown or waiting instructions.</param>
    private void SetStatus(string message)
        => Dispatcher.Invoke(() => ShowWaiting(UpdaterText.UpdaterWindowIronmonUpdate, message));

    /// <summary>
    /// Displays verification before a retry, a retained handoff or a direct recovery.
    /// </summary>
    private void ShowBackupCheck()
        => ShowWaiting(UpdaterText.UpdaterWindowCheckingBackup, UpdaterText.UpdaterWindowCheckingBackupDetail);

    /// <summary>
    /// Starts an indeterminate stage without re-enabling cancellation during restoration.
    /// </summary>
    /// <param name="heading">The short stage title.</param>
    /// <param name="status">The instructions for the current stage.</param>
    private void ShowWaiting(string heading, string status)
    {
        ShowMessage(_restoreIcon, heading, status);
        _work.Visibility = Visibility.Visible;
        _progress.IsIndeterminate = true;
        _progress.Value = 0;
        _percent.Text = string.Empty;
        _readout.Text = UpdaterText.UpdaterWindowPleaseWait;
        _action.Style = (Style)Resources[_secondaryStyle];
        _action.ContentTemplate = null;
        _action.Content = UpdaterText.UpdaterWindowCancel;
    }

    /// <summary>
    /// Separates the installation result from any related update or tracker launch error.
    /// </summary>
    /// <param name="result">The durable result from the installation engine.</param>
    private void ShowOutcome(TransactionResult result)
    {
        string? error = result.RelaunchError ?? result.Error;
        if (result.Phase == TransactionPhase.RolledBack)
        {
            string detail = result.RelaunchError is null ? UpdaterText.UpdaterWindowRestoredDetail : UpdaterText.UpdaterWindowThePreviousInstallationHasBeenRestored;
            ShowMessage(_completeIcon, UpdaterText.UpdaterWindowRestored, detail, error);
        }
        else if (result.Phase == TransactionPhase.Committed)
        {
            ShowMessage(error is null ? _completeIcon : _attentionIcon, UpdaterText.UpdaterWindowUpdateComplete, error ?? UpdaterText.UpdaterWindowTheUpdateFinishedSuccessfully);
        }
        else
        {
            ShowMessage(_attentionIcon, UpdaterText.UpdaterWindowRecoveryAttention, UpdaterText.UpdaterWindowBackupsKept, error);
            _footer.Text = UpdaterText.UpdaterWindowBackupRetained;
        }
    }

    /// <summary>
    /// Presents the original status and an optional selectable, scrollable diagnostic for blocked recovery.
    /// </summary>
    /// <param name="icon">The key of the window's status symbol.</param>
    /// <param name="heading">The short title of the current status.</param>
    /// <param name="status">The user-facing explanation.</param>
    /// <param name="error">Additional diagnostic text, or null when no diagnostic was supplied.</param>
    private void ShowMessage(string icon, string heading, string status, string? error = null)
    {
        _symbol.Data = (Geometry)Resources[icon];
        _heading.Text = heading;
        _status.Text = status;
        _footer.Text = string.Empty;
        _work.Visibility = Visibility.Collapsed;
        _details.Visibility = string.IsNullOrWhiteSpace(error) ? Visibility.Collapsed : Visibility.Visible;
        _error.Text = error ?? string.Empty;
    }

    /// <summary>
    /// Stops progress and enables the single available action after the worker has finished cleanup.
    /// </summary>
    /// <param name="retry">Whether this operation can retry recovery with a fresh authorization.</param>
    private void ShowTerminalAction(bool retry)
    {
        _work.Visibility = Visibility.Collapsed;
        _progress.IsIndeterminate = false;
        _action.Style = (Style)Resources[_primaryStyle];
        _action.ContentTemplate = retry ? (DataTemplate)Resources[_retryLabel] : null;
        _action.Content = retry ? UpdaterText.UpdaterWindowRetryRecovery : UpdaterText.UpdaterWindowClose;
        SetActionsEnabled(true);
    }
}
