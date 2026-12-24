using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Ironmon.Updater;
using Ironmon.Updater.Core;
using Ironmon.Updater.Infrastructure;

namespace Ironmon.Setup.Tests;

/// <summary>
/// Checks the independent helper's terminal native-window behavior without installing files or launching applications.
/// </summary>
public sealed class UpdaterWindowTests
{
    private const string _action = "_action";
    private const string _close = "_close";
    private const string _heading = "_heading";
    private const string _status = "_status";
    private const string _details = "_details";
    private const string _error = "_error";
    private const string _footer = "_footer";
    private const string _work = "_work";
    private const string _progress = "_progress";
    private const string _readout = "_readout";
    private const string _percent = "_percent";
    private const string _percentageFormat = "P0";
    private const string _recoveryError = "Close the launcher to release the locked files.";
    private const string _restorePreview = "restore.png";

    /// <summary>
    /// Checks that the compact helper displays only the current stage's measurements and locks both controls during restoration.
    /// </summary>
    [Fact]
    public void RestorationShowsMeasuredWorkAndDisablesCancellation()
    {
        RunSta(() =>
        {
            var window = new UpdaterWindow([], new UnusedAuthority());
            var action = Assert.IsType<Button>(window.FindName(_action));
            var close = Assert.IsType<Button>(window.FindName(_close));
            var progress = Assert.IsType<ProgressBar>(window.FindName(_progress));
            var percent = Assert.IsType<TextBlock>(window.FindName(_percent));
            var readout = Assert.IsType<TextBlock>(window.FindName(_readout));
            var content = Assert.IsAssignableFrom<FrameworkElement>(window.Content);
            var size = new Size(window.Width, window.Height);
            content.Measure(size);
            content.Arrange(new Rect(size));
            Assert.Equal(new Size(510, 285), size);
            Assert.Equal(ResizeMode.NoResize, window.ResizeMode);
            Assert.True(progress.IsIndeterminate);
            Assert.True(action.IsEnabled);
            Assert.Equal(UpdaterText.UpdaterWindowCancel, action.Content);
            Assert.Equal(UpdaterText.UpdaterWindowPleaseWait, readout.Text);
            Assert.Empty(percent.Text);

            window.ShowProgress(new InstallationProgress(InstallationStage.InstallingFiles, 18, 30));
            Assert.Equal(30, progress.Maximum);
            Assert.True(action.IsEnabled);
            window.ShowProgress(new InstallationProgress(InstallationStage.RestoringFiles, 52, 216));
            Assert.False(action.IsEnabled);
            Assert.False(close.IsEnabled);
            Assert.False(progress.IsIndeterminate);
            Assert.Equal(216, progress.Maximum);
            Assert.Equal(52, progress.Value);
            Assert.Equal(UpdaterText.UpdaterWindowRestoringFiles, Assert.IsType<TextBlock>(window.FindName(_heading)).Text);
            Assert.Equal(UpdaterText.UpdaterWindowKeepClosed, Assert.IsType<TextBlock>(window.FindName(_status)).Text);
            Assert.Equal(UpdaterText.ProgressRestoringFiles, Assert.IsType<TextBlock>(window.FindName(_footer)).Text);
            Assert.Equal(UpdaterText.UpdaterWindowFiles(52, 216), readout.Text);
            Assert.Equal((52d / 216).ToString(_percentageFormat, CultureInfo.CurrentCulture), percent.Text);
            content.UpdateLayout();
            WindowPreview.Save(content, _restorePreview, fullWindow: true);

            window.ShowProgress(new InstallationProgress(InstallationStage.VerifyingRecovery));
            Assert.True(progress.IsIndeterminate);
            Assert.Empty(percent.Text);
            Assert.False(action.IsEnabled);
            window.CompleteOperation(new TransactionResult(TransactionPhase.RolledBack), trackerRestarted: false);
            Assert.Equal(UpdaterText.UpdaterWindowRestored, Assert.IsType<TextBlock>(window.FindName(_heading)).Text);
            Assert.Equal(Visibility.Collapsed, Assert.IsType<StackPanel>(window.FindName(_work)).Visibility);
            Assert.True(action.IsEnabled);
            Assert.True(close.IsEnabled);
            close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
    }

    /// <summary>
    /// Closes a committed update automatically after the tracker has been started.
    /// </summary>
    [Fact]
    public void SuccessfulHandoffClosesTheHelper()
    {
        RunSta(() =>
        {
            var window = new UpdaterWindow([], new UnusedAuthority());
            var closed = false;
            window.Closed += (_, _) => closed = true;
            window.CompleteOperation(new TransactionResult(TransactionPhase.Committed), trackerRestarted: true);
            Assert.True(closed);
        });
    }

    /// <summary>
    /// Leaves launch failures, rollback, standalone recovery, cancellation, and unexpected errors available for manual dismissal.
    /// </summary>
    /// <param name="phase">The durable outcome, or null when the operation did not produce a result.</param>
    /// <param name="trackerRestarted">Whether the tracker launch completed.</param>
    /// <param name="installationError">An optional update warning or failure.</param>
    /// <param name="relaunchError">An optional tracker launch failure.</param>
    [Theory]
    [InlineData(TransactionPhase.Committed, false, null, null)]
    [InlineData(TransactionPhase.Committed, false, null, "Tracker could not start.")]
    [InlineData(TransactionPhase.Committed, true, "An update warning needs attention.", null)]
    [InlineData(TransactionPhase.Committed, true, null, "Tracker could not start.")]
    [InlineData(TransactionPhase.RolledBack, true, "The previous installation was restored.", null)]
    [InlineData(null, false, null, null)]
    public void OtherOutcomesKeepAManuallyClosableWindow(TransactionPhase? phase, bool trackerRestarted, string? installationError, string? relaunchError)
    {
        RunSta(() =>
        {
            var window = new UpdaterWindow([], new UnusedAuthority());
            var closed = false;
            window.Closed += (_, _) => closed = true;
            var result = phase is { } value ? new TransactionResult(value, installationError, relaunchError) : null;
            window.CompleteOperation(result, trackerRestarted);
            Assert.False(closed);
            var action = Assert.IsType<Button>(window.FindName(_action));
            Assert.Equal(UpdaterText.UpdaterWindowClose, action.Content);
            Assert.True(action.IsEnabled);
            Assert.False(Assert.IsType<ProgressBar>(window.FindName(_progress)).IsIndeterminate);
            if (phase == TransactionPhase.Committed && (relaunchError ?? installationError) is { } warning)
                Assert.Equal(warning, Assert.IsType<TextBlock>(window.FindName(_status)).Text);

            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(closed);
        });
    }

    /// <summary>
    /// Preserves the recovery action instead of closing an installation that still needs restoration.
    /// </summary>
    [Fact]
    public void FailedRecoveryKeepsItsRetryAction()
    {
        RunSta(() =>
        {
            var window = new UpdaterWindow([], new UnusedAuthority());
            var closed = false;
            window.Closed += (_, _) => closed = true;
            window.CompleteOperation(new TransactionResult(TransactionPhase.RecoveryRequired, _recoveryError), trackerRestarted: false);
            Assert.False(closed);
            var action = Assert.IsType<Button>(window.FindName(_action));
            Assert.Equal(UpdaterText.UpdaterWindowRecoveryAttention, Assert.IsType<TextBlock>(window.FindName(_heading)).Text);
            Assert.Equal(UpdaterText.UpdaterWindowBackupsKept, Assert.IsType<TextBlock>(window.FindName(_status)).Text);
            Assert.Equal(UpdaterText.UpdaterWindowBackupRetained, Assert.IsType<TextBlock>(window.FindName(_footer)).Text);
            Assert.Equal(Visibility.Visible, Assert.IsType<Border>(window.FindName(_details)).Visibility);
            Assert.Equal(_recoveryError, Assert.IsType<TextBox>(window.FindName(_error)).Text);
            Assert.Equal(Visibility.Collapsed, Assert.IsType<StackPanel>(window.FindName(_work)).Visibility);
            Assert.Equal(UpdaterText.UpdaterWindowRetryRecovery, action.Content);
            Assert.True(action.IsEnabled);
            window.Close();
            Assert.True(closed);
        });
    }

    /// <summary>
    /// Runs one native-window fixture on an owned STA thread without showing an external desktop window.
    /// </summary>
    /// <param name="action">The native-window assertions.</param>
    private static void RunSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                action();
            }
            catch (Exception error)
            {
                failure = error;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)));
        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }

    /// <summary>
    /// Rejects any accidental transaction execution from the isolated completion-window fixtures.
    /// </summary>
    private sealed class UnusedAuthority : ITransactionAuthority
    {
        /// <summary>
        /// Blocks preparation, installation, and recovery in a window-only fixture.
        /// </summary>
        /// <param name="description">The unused transaction descriptor.</param>
        /// <param name="exactBytes">The unused authority bytes.</param>
        /// <param name="cancellationToken">The unused operation token.</param>
        /// <returns>No transaction authorization is permitted.</returns>
        public Task AuthorizeAsync(TransactionDescription description, ReadOnlyMemory<byte> exactBytes, CancellationToken cancellationToken)
            => throw new InvalidOperationException("Completion-window fixtures cannot authorize updates.");

        /// <summary>
        /// Blocks inspection of an installation from a window-only fixture.
        /// </summary>
        /// <param name="description">The unused transaction descriptor.</param>
        /// <param name="cancellationToken">The unused verification token.</param>
        /// <returns>No installation verification is permitted.</returns>
        public Task VerifyInstalledAsync(TransactionDescription description, CancellationToken cancellationToken)
            => throw new InvalidOperationException("Completion-window fixtures cannot inspect installations.");
    }
}
