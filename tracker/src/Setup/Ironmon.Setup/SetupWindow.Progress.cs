using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Ironmon.Setup.Core;
using Ironmon.Updater.Core;
using Ironmon.Updater.Infrastructure;

namespace Ironmon.Setup;

/// <summary>
/// Displays measurements from the current operation and the verified result.
/// </summary>
internal sealed partial class SetupWindow
{
    private const string _circleIcon = "M22,12 A10,10 0 1 0 2,12 A10,10 0 1 0 22,12";
    private const string _completeIcon = _circleIcon + " M7,12 L11,16 L17,9";
    private const string _clockIcon = _circleIcon + " M12,6 V12 L16,15";
    private SetupStep? _displayedStep;
    private ProgressBar _progress = null!;
    private TextBlock _operation = null!;
    private TextBlock _measurement = null!;
    private TextBlock _percent = null!;
    private TextBlock _elapsed = null!;
    private StackPanel _checklist = null!;

    /// <summary>
    /// Creates one progress surface for review, downloads, file replacement and recovery.
    /// </summary>
    private void RenderProgress()
    {
        bool recovery = _session.RecoveryId is not null;
        bool installing = _session.Installation is not null;
        Heading(recovery ? UpdaterText.SetupWindowRecoverInstallation : installing ? UpdaterText.SetupWindowProgress : UpdaterText.SetupWindowCheckingYourInstallation);
        _displayedStep = null;
        var header = new DockPanel();
        _percent = new TextBlock { Foreground = Brush(_selected), FontWeight = FontWeights.Bold, FontSize = 17, Margin = new Thickness(10, 0, 0, 0) };
        DockPanel.SetDock(_percent, Dock.Right);
        header.Children.Add(_percent);
        header.Children.Add(Outline(_packageIcon));
        _operation = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
        header.Children.Add(_operation);
        _progress = new ProgressBar { Height = 7, Maximum = 1, Margin = new Thickness(0, 12, 0, 8) };
        var details = new DockPanel { Margin = new Thickness(0, 2, 0, 10) };
        var clock = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        DockPanel.SetDock(clock, Dock.Right);
        clock.Children.Add(Outline(_clockIcon, _muted, 15));
        _elapsed = Description(string.Empty);
        ToolTipService.SetShowOnDisabled(_elapsed, true);
        _elapsed.Margin = new Thickness(8, 0, 0, 0);
        clock.Children.Add(_elapsed);
        details.Children.Add(clock);
        _measurement = Description(string.Empty);
        _measurement.FontSize = 13;
        _measurement.Margin = new Thickness(0);
        _measurement.Foreground = Brush(_soft);
        details.Children.Add(_measurement);
        _checklist = new StackPanel();
        Card(header, _progress, details, _checklist).Padding = new Thickness(17, 18, 17, 12);
        if (installing || recovery)
            _hint.Text = UpdaterText.SetupWindowKeepClosed;
    }

    /// <summary>
    /// Keeps local measurements separate from the single overall bar. Review and recovery have no known total.
    /// </summary>
    private void RefreshProgress()
    {
        var installation = _session.Installation;
        var current = installation?.Current;
        _progress.IsIndeterminate = current is null or SetupStep.RestoreFiles;
        _progress.Value = installation?.Fraction ?? 0;
        _percent.Text = _progress.IsIndeterminate ? string.Empty : UpdaterText.SetupWindowOverallProgress(_progress.Value);
        var now = Environment.TickCount64;
        _elapsed.Text = UpdaterText.SetupWindowElapsed(now - _session.StartedAt);
        _elapsed.ToolTip = UpdaterText.ProgressElapsed((now - _session.StartedAt) / 60000d, (now - _session.ProgressAt) / 1000L);
        if (current is null or SetupStep.RestoreFiles)
        {
            _operation.Text = _session.Progress?.Text ?? _session.Status;
            _measurement.Text = string.Empty;
        }
        else
        {
            _operation.Text = StepLabel(current.Value);
            _measurement.Text = MeasurementText(current.Value);
        }

        if (installation is not null && _displayedStep != current)
        {
            _displayedStep = current;
            RenderChecklist(installation);
        }
    }

    /// <summary>
    /// Shows the specific file check or transfer under the steady step title.
    /// </summary>
    /// <param name="step">The active checklist item.</param>
    /// <returns>The current measurement or instruction for the player.</returns>
    private string MeasurementText(SetupStep step)
    {
        return _session.Progress switch
        {
            { Stage: InstallationStage.InstallingFiles, Total: > 0 } files => UpdaterText.SetupWindowFileCount(files.Completed, files.Total),
            { Stage: InstallationStage.DownloadingPackage, Total: > 0 } helper when step == SetupStep.PrepareFiles => UpdaterText.SetupWindowRecoveryDownload + UpdaterText.ProgressPackageBytes(helper.Completed / 1048576d, helper.Total / 1048576d),
            { } progress => progress.Text,
            _ => _session.Status
        };
    }

    /// <summary>
    /// Shows every selected step from the outset and changes the highlighted row only at step boundaries.
    /// </summary>
    /// <param name="installation">The ordered work selected for this run.</param>
    private void RenderChecklist(SetupProgress installation)
    {
        _checklist.Children.Clear();
        if (_displayedStep == SetupStep.RestoreFiles)
        {
            Heading(UpdaterText.SetupWindowRecoverInstallation);
            return;
        }

        var height = Math.Min(34, 210 / installation.Steps.Count);
        bool completed = true;
        foreach (var step in installation.Steps)
        {
            bool active = step == _displayedStep;
            bool failed = step == SetupStep.CreateShortcut && installation.ShortcutFailed;
            if (active)
                completed = false;

            var row = new DockPanel { Height = height - 1 };
            var (status, icon) = (failed, active, completed) switch
            {
                (true, _, _) => (UpdaterText.SetupWindowNeedsAttention, Outline(_warningIcon, _warning)),
                (_, true, _) => (UpdaterText.SetupWindowInProgress, Outline(_refreshIcon)),
                (_, _, true) => (UpdaterText.SetupWindowCompleted, Outline(_completeIcon, _selected)),
                _ => (UpdaterText.SetupWindowPending, Outline(_circleIcon, _muted))
            };

            if (active || failed)
            {
                var badge = new TextBlock { Text = status, Foreground = Brush(failed ? _warning : _accent), FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(badge, Dock.Right);
                row.Children.Add(badge);
            }

            row.Children.Add(icon);
            var label = new TextBlock
            {
                Text = StepLabel(step),
                Margin = new Thickness(11, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = active ? Foreground : Brush(completed ? _soft : _muted),
                FontWeight = active ? FontWeights.Bold : FontWeights.Normal
            };
            AutomationProperties.SetItemStatus(label, status);
            row.Children.Add(label);
            _checklist.Children.Add(Divider());
            _checklist.Children.Add(row);
        }
    }

    /// <summary>
    /// Names each step for the selected package and installation type.
    /// </summary>
    /// <param name="step">The step in the current plan.</param>
    /// <returns>The localized action shown in the checklist.</returns>
    private string StepLabel(SetupStep step)
    {
        return step switch
        {
            SetupStep.Download when _session.UpdateTarget is not null => UpdaterText.SetupWindowDownloadUpdate,
            SetupStep.Download when _session.Review?.IncludesGame == true => UpdaterText.SetupWindowDownloadGame,
            SetupStep.Download => UpdaterText.SetupWindowDownloadIronmon,
            SetupStep.VerifyDownload => UpdaterText.SetupWindowVerifyDownload,
            SetupStep.PrepareFiles when _session.Review?.Authorization.Purpose == InstallationPurpose.InstallGame => UpdaterText.SetupWindowPrepareFiles,
            SetupStep.PrepareFiles => UpdaterText.SetupWindowBackUpFiles,
            SetupStep.InstallWebView => UpdaterText.SetupWindowInstallWebView,
            SetupStep.CloseApplications when _session.Review?.Authorization.Purpose == InstallationPurpose.InstallGame => UpdaterText.SetupWindowCheckApplications,
            SetupStep.CloseApplications => UpdaterText.SetupWindowCloseApplications,
            SetupStep.InstallFiles when _session.Review?.IncludesGame == true => UpdaterText.SetupWindowInstallGame,
            SetupStep.InstallFiles => UpdaterText.SetupWindowInstallFiles,
            SetupStep.VerifyInstallation => UpdaterText.SetupWindowVerifyInstallation,
            SetupStep.CreateShortcut => UpdaterText.SetupWindowCreateADesktopShortcut,
            SetupStep.DownloadSprites => UpdaterText.SetupWindowDownloadSpriteSheets,
            _ => throw new ArgumentOutOfRangeException(nameof(step))
        };
    }

    /// <summary>
    /// Shows the installed target, optional work that can be retried and the tracker launch action.
    /// </summary>
    private void RenderReady()
    {
        Heading(UpdaterText.SetupWindowYouReReadyToPlay);
        var check = new Border
        {
            Width = 60,
            Height = 60,
            Background = Brush(_selectedCard),
            HorizontalAlignment = HorizontalAlignment.Center,
            CornerRadius = new CornerRadius(30),
            Child = Outline(_checkIcon, _selected, 27)
        };
        var title = new TextBlock { Text = UpdaterText.SetupWindowVerified, FontSize = 17, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 10, 0, 8) };
        string message = _session.UpdateTarget is null ? UpdaterText.SetupWindowYourGameAndIronmonAreInstalledFutureUpdatesAnd : UpdaterText.SetupWindowUpdateReady;
        var description = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = Brush(_soft), TextAlignment = TextAlignment.Center, MaxWidth = 490 };
        Card(check, title, description).Padding = new Thickness(17, 20, 17, 20);
        if (_session.OptionalIncomplete)
        {
            Card(Description(UpdaterText.SetupWindowOptionalWorkIsIncompleteRetryNowOrFinishAnd));
            _retry = AsyncAction(UpdaterText.SetupWindowRetryOptionalWork, _session.RetryOptionalAsync, icon: _refreshIcon);
            _actions.Children.Add(_retry);
        }
        else if (_session.Review is { } review)
        {
            var game = new ReviewDetail(_gameIcon, UpdaterText.SetupReviewGame, review.Manifest.Game.VersionLabel, string.Empty);
            var folder = new ReviewDetail(_folderIcon, UpdaterText.SetupWindowDestination, review.Authorization.Request.InstallationRoot, string.Empty);
            Card(DetailRow(game, 32), Divider(), DetailRow(folder, 32));
        }

        _install = AsyncAction(UpdaterText.SetupWindowOpenTracker, _session.OpenTrackerAsync, true, _nextIcon);
    }
}
