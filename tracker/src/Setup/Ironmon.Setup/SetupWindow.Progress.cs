using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Ironmon.Updater.Core;
using Ironmon.Updater.Infrastructure;

namespace Ironmon.Setup;

/// <summary>
/// Displays measurements from the current operation and the verified result.
/// </summary>
internal sealed partial class SetupWindow
{
    private const string _percentage = "P0";
    private InstallationProgress? _lastMeasurement;
    private ProgressBar _progress = null!;
    private TextBlock _measurement = null!;
    private TextBlock _percent = null!;
    private TextBlock _elapsed = null!;
    private StackPanel _history = null!;

    /// <summary>
    /// Creates one progress surface for review, downloads, file replacement and recovery.
    /// </summary>
    private void RenderProgress()
    {
        bool recovery = _session.RecoveryId is not null;
        bool installing = _session.Review is not null || _session.CoreInstalled;
        Heading(recovery ? UpdaterText.SetupWindowRecoverInstallation : installing ? UpdaterText.SetupWindowProgress : UpdaterText.SetupWindowCheckingYourInstallation);
        _lastMeasurement = null;
        var header = new DockPanel();
        _percent = new TextBlock { Foreground = Brush(_selected), FontWeight = FontWeights.Bold, FontSize = 17, Margin = new Thickness(10, 0, 0, 0) };
        DockPanel.SetDock(_percent, Dock.Right);
        header.Children.Add(_percent);
        header.Children.Add(Outline(_packageIcon));
        _measurement = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
        header.Children.Add(_measurement);
        _progress = new ProgressBar { Height = 7, Margin = new Thickness(0, 14, 0, 8) };
        _elapsed = Description(string.Empty);
        _elapsed.HorizontalAlignment = HorizontalAlignment.Right;
        _elapsed.Margin = new Thickness(0, 0, 0, 4);
        _history = new StackPanel();
        Card(header, _progress, _elapsed, _history).Padding = new Thickness(17, 16, 17, 12);
        if (installing || recovery)
            _hint.Text = UpdaterText.SetupWindowKeepClosed;

        if (_session.Review is { } review)
        {
            var folder = new ReviewDetail(_folderIcon, UpdaterText.SetupWindowDestination, review.Authorization.Request.InstallationRoot, string.Empty);
            Card(DetailRow(folder, 24));
        }
    }

    /// <summary>
    /// Reports only the current stage percentage, leaving the bar indeterminate for unknown totals.
    /// </summary>
    private void RefreshProgress()
    {
        var measurement = _session.Progress;
        long completed = 0;
        long total = 0;
        var text = _session.Status;
        if (_session.CoreInstalled && _session.SpriteProgress is { TotalSheetCount: > 0 } sprite)
        {
            total = sprite.TotalSheetCount;
            completed = sprite.CompletedSheetCount;
            text += UpdaterText.SetupWindowSheets(sprite.CompletedSheetCount, sprite.TotalSheetCount);
        }
        else if (measurement is not null)
        {
            text = measurement.Text;
            total = measurement.Total;
            completed = measurement.Completed;
        }
        else if (_session.Download is { Total: > 0 } download)
        {
            total = download.Total;
            completed = download.Received;
        }

        _progress.IsIndeterminate = total <= 0;
        _progress.Maximum = Math.Max(1, total);
        _progress.Value = completed;
        _measurement.Text = text;
        _percent.Text = total > 0 ? (_progress.Value / total).ToString(_percentage, CultureInfo.CurrentCulture) : string.Empty;
        var now = Environment.TickCount64;
        _elapsed.Text = UpdaterText.ProgressElapsed((now - _session.StartedAt) / 60000d, (now - _session.ProgressAt) / 1000L);
        if (_lastMeasurement is { Total: > 0 } previous && previous.Completed >= previous.Total && previous.Stage != measurement?.Stage)
            RecordStage(previous.Stage);

        _lastMeasurement = measurement;
    }

    /// <summary>
    /// Keeps a bounded list of stages that actually reached their reported total.
    /// </summary>
    /// <param name="stage">The stage reported by the running installer.</param>
    private void RecordStage(InstallationStage stage)
    {
        var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        row.Children.Add(Outline(_checkIcon, _selected, 15));
        row.Children.Add(new TextBlock
        {
            Text = new InstallationProgress(stage).Text,
            Margin = new Thickness(12, 0, 0, 0),
            Foreground = Brush(_muted),
            TextWrapping = TextWrapping.Wrap
        });
        if (_history.Children.Count == 5)
            _history.Children.RemoveAt(0);

        _history.Children.Add(row);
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
