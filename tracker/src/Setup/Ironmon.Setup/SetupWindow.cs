using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Ironmon.Setup.Core;
using Ironmon.Updater.Core;
using Ironmon.Updater.Infrastructure;

namespace Ironmon.Setup;

/// <summary>
/// Hosts the four Setup steps and the pinned update review launched by the tracker.
/// </summary>
internal sealed partial class SetupWindow : Window
{
    private const string _defaultDirectory = "Programs";
    private readonly SetupSession _session;
    private readonly DispatcherTimer _progressTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly TextBox _destination = new();
    private Button? _install;
    private Button? _continue;
    private Button? _back;
    private Button? _retry;
    private bool _sprites;
    private bool _shortcut;
    private bool _webViewConsent;
    private bool _advancedVersions;
    private bool _noActiveRun;
    private string _flavor = ReleaseProtocol.SelfContained;
    private int _page;
    private int _conflictIndex;
    private bool _showConflicts;
    private bool _displayedBusy;
    private SetupReview? _displayedReview;
    private bool _displayedOptionalIncomplete;

    /// <summary>
    /// Builds the native window and binds it to the active installation or update.
    /// </summary>
    /// <param name="session">The shared installer workflow.</param>
    internal SetupWindow(SetupSession session)
    {
        _session = session;
        InitializeComponent();
        _destination.Text = session.UpdateTarget?.InstallationRoot ?? session.Destination?.Root ?? session.InstallationRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), _defaultDirectory);
        AutomationProperties.SetName(_destination, UpdaterText.SetupWindowInstallationFolder);
        _destination.TextChanged += (_, _) => SchedulePreview();
        _previewTimer.Tick += InspectFolder;
        if (session.UpdateTarget is not null)
        {
            Title = UpdaterText.SetupWindowUpdater;
            _page = 2;
            Loaded += async (_, _) => await ReviewAsync();
        }

        _session.Changed += HandleChanged;
        _progressTimer.Tick += (_, _) => Refresh();
        Render();
    }

    /// <summary>
    /// Builds the current page once, keeping the active controls stable during progress notifications.
    /// </summary>
    private void Render()
    {
        _displayedBusy = _session.IsBusy;
        _displayedReview = _session.Review;
        _displayedOptionalIncomplete = _session.OptionalIncomplete;
        _previewTimer.Stop();
        if (_destination.Parent is Panel parent)
            parent.Children.Remove(_destination);

        _body.Children.Clear();
        _actions.Children.Clear();
        _leading.Children.Clear();
        _hint.Text = string.Empty;
        _hint.Foreground = Brush(_soft);
        _hint.ToolTip = null;
        _install = null;
        _continue = null;
        _retry = null;
        _back = null;
        RenderSteps();
        if (_displayedBusy && _page >= 2)
        {
            RenderProgress();
        }
        else if (_page == 0)
        {
            RenderLocation();
        }
        else if (_page == 1)
        {
            RenderOptions();
        }
        else if (_page == 2)
        {
            RenderReview();
        }
        else
        {
            RenderReady();
        }

        if (_back is not null)
        {
            _back.Margin = new Thickness(0, 0, 12, 0);
            _leading.Children.Insert(0, _back);
        }

        _actions.Children.Add(Action(_session.CoreInstalled && !_displayedBusy ? UpdaterText.SetupWindowFinish : UpdaterText.SetupWindowCancel, Finish));
        if ((_continue ?? _install ?? _retry) is { } primary)
            _actions.Children.Add(primary);

        Refresh();
    }

    /// <summary>
    /// Returns from file conflicts without discarding approvals, or returns from installation review to options.
    /// </summary>
    private void BackFromReview()
    {
        if (_showConflicts)
        {
            _showConflicts = false;
            Render();
        }
        else
        {
            Navigate(1);
        }
    }

    /// <summary>
    /// Navigates between installer choices without changing any tracker view.
    /// </summary>
    /// <param name="page">The selected installer step.</param>
    private void Navigate(int page)
    {
        _session.ClearReview();
        _noActiveRun = false;
        _showConflicts = false;
        _page = page;
        Render();
    }

    /// <summary>
    /// Validates the chosen folder before showing only the package choices applicable to that installation.
    /// </summary>
    /// <returns>The local folder inspection and resulting navigation.</returns>
    private async Task ContinueAsync()
    {
        await _session.SelectDestinationAsync(_destination.Text);
        if (!_session.WasCancelled && _session.Error is null && _session.Destination is not null)
        {
            _noActiveRun = false;
            _page = 1;
        }

        Render();
    }

    /// <summary>
    /// Cancels active work safely or closes Setup after the operation has stopped.
    /// </summary>
    private void Finish()
    {
        if (_session.IsBusy)
        {
            _session.Cancel();
        }
        else
        {
            Close();
        }
    }

    /// <summary>
    /// Inspects the selected game and exact release, including a retry after an initial folder error.
    /// </summary>
    /// <returns>Completion of the signed review and the resulting page refresh.</returns>
    private async Task ReviewAsync()
    {
        _session.ClearReview();
        _showConflicts = false;
        _page = 2;
        if (_session.Destination is null && _session.UpdateTarget is { } target)
        {
            await _session.SelectDestinationAsync(target.InstallationRoot);
            if (_session.WasCancelled || _session.Destination is null)
            {
                Render();
                return;
            }
        }

        var destination = _session.Destination ?? throw new InvalidOperationException(UpdaterText.SetupSessionReviewTheInstallationFolderFirst);
        await _session.ReviewAsync(destination.Root, destination.InstalledFlavor ?? _flavor, _noActiveRun);
        Render();
    }

    /// <summary>
    /// Updates validation, actionable errors and live measurements without resetting keyboard focus.
    /// </summary>
    private void Refresh()
    {
        var busy = _session.IsBusy;
        var bodyShowsError = _page == 0 || _page == 2 && _session.RecoveryId is null;
        _error.Text = _session.Error ?? string.Empty;
        _error.ToolTip = _session.Error;
        _error.Visibility = _session.Error is null || bodyShowsError ? Visibility.Collapsed : Visibility.Visible;
        if (busy)
        {
            if (_page >= 2 && _displayedBusy)
            {
                RefreshProgress();
            }
            else
            {
                _hint.Text = _session.Status;
            }

            _progressTimer.Start();
        }
        else
        {
            _progressTimer.Stop();
            if (_page == 0)
            {
                _hint.Text = _session.Error ?? (_session.WasCancelled ? _session.Status : UpdaterText.SetupWindowTheSuggestedLocationInstallsForYourWindowsAccountWindows);
                _hint.ToolTip = _session.Error;
                _hint.Foreground = Brush(_session.Error is null ? _soft : _warning);
            }
        }

        _body.IsEnabled = !busy;
        _back?.IsEnabled = !busy;
        _continue?.IsEnabled = !busy && _session.CanReviewReleaseSelection;
        _retry?.IsEnabled = !busy && (!_session.NeedsRunConfirmation || _noActiveRun);
        _install?.IsEnabled = !busy && (_session.CoreInstalled || _session.RecoveryId is not null || _session.CanInstall && (!_session.NeedsWebView || _webViewConsent));
    }

    /// <summary>
    /// Moves only to the completed page once core and optional work have reached a reviewable stopping point.
    /// </summary>
    private void HandleChanged()
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (!_session.IsBusy && _session.CoreInstalled && (_page != 3 || _displayedOptionalIncomplete != _session.OptionalIncomplete))
            {
                _page = 3;
                Render();
            }
            else if (_page >= 2 && (_displayedBusy != _session.IsBusy || !_session.IsBusy && _displayedReview != _session.Review))
            {
                Render();
            }
            else
            {
                Refresh();
            }
        });
    }

    /// <summary>
    /// Requests the same safe shutdown as the Windows system menu.
    /// </summary>
    /// <param name="sender">The close button.</param>
    /// <param name="args">The button click.</param>
    private void HandleClose(object sender, RoutedEventArgs args)
        => Close();

    /// <summary>
    /// Toggles the window between maximized and restored dimensions.
    /// </summary>
    /// <param name="sender">The maximize or restore button.</param>
    /// <param name="args">The button click.</param>
    private void HandleMaximize(object sender, RoutedEventArgs args)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    /// <summary>
    /// Minimizes the window without cancelling the active operation.
    /// </summary>
    /// <param name="sender">The minimize button.</param>
    /// <param name="args">The button click.</param>
    private void HandleMinimize(object sender, RoutedEventArgs args)
        => WindowState = WindowState.Minimized;

    /// <summary>
    /// Interprets Escape as cancellation during work, otherwise as returning to the previous Setup step.
    /// </summary>
    /// <param name="sender">The Setup window.</param>
    /// <param name="args">The keyboard event.</param>
    private void HandleKey(object sender, KeyEventArgs args)
    {
        if (args.Key != Key.Escape)
            return;

        args.Handled = true;
        if (_session.IsBusy)
        {
            _session.Cancel();
        }
        else if (_page == 2 && (_session.UpdateTarget is null || _showConflicts))
        {
            BackFromReview();
        }
        else if (_page == 1)
        {
            Navigate(0);
        }
        else
        {
            Close();
        }
    }

    /// <summary>
    /// Waits for safe rollback or optional cancellation before the disposable window may close.
    /// </summary>
    /// <param name="sender">The Setup window.</param>
    /// <param name="args">The cancellable window close.</param>
    private void HandleClosing(object? sender, CancelEventArgs args)
    {
        if (!_session.IsBusy)
            return;

        args.Cancel = true;
        _session.Cancel();
    }

    /// <summary>
    /// Removes the progress subscription when this independent window closes.
    /// </summary>
    /// <param name="sender">The Setup window.</param>
    /// <param name="args">The window close notification.</param>
    private void HandleClosed(object? sender, EventArgs args)
    {
        _previewTimer.Stop();
        _progressTimer.Stop();
        _session.Changed -= HandleChanged;
    }
}
