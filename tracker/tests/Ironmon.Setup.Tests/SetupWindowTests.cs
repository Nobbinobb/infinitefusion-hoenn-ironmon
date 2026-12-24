using Ironmon.Setup.Core;
using Ironmon.SpriteLibrary;
using Ironmon.Updater.Core;
using Ironmon.Updater.Infrastructure;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Automation;

namespace Ironmon.Setup.Tests;

/// <summary>
/// Renders real native Setup controls in an isolated STA fixture without showing or operating desktop applications.
/// </summary>
public sealed class SetupWindowTests
{
    private const string PreviewGameVersion = "6.8.2";
    private const string PreviewIronmonVersion = "0.8.8";
    private const string LocationImage = "location.png";
    private const string OptionsImage = "options.png";
    private const string _availableVersionsImage = "versions-available.png";
    private const string _unavailableVersionsImage = "versions-unavailable.png";
    private const string _testVersionsImage = "versions-test.png";
    private const string _versionLabelPart = "SelectionLabel";
    private const string ExistingOptionsImage = "options-existing.png";
    private const string NewDestination = "new-installation";
    private const string UnavailableImage = "release-unavailable.png";
    private const string ConfirmationImage = "run-confirmation.png";
    private const string ReviewImage = "review.png";
    private const string ConflictImage = "conflict.png";
    private const string ReadyImage = "ready.png";
    private const string PageField = "_page";
    private const string RenderMethod = "Render";
    private const string Git = "git";
    private const string Home = "home";
    private const string Staging = "staging";
    private const string GameExe = "InfiniteFusion2.exe";
    private const string GameIni = "Game.ini";
    private const string GitHead = ".git/HEAD";
    private const string Ini = "[Game]\nTitle=infinitefusion-hoenn\n";
    private const string Shortcut = "Ironmon Tracker.lnk";
    private const string Desktop = "desktop";
    private const string Other = "other";
    private const string UnsignedFile = "unsigned.exe";
    private const string ProgressImage = "installation-progress.png";
    private const string WaitingImage = "waiting-for-applications.png";
    private const string BusyField = "_busy";
    private const string ParentReviewImage = "parent-folder-review.png";
    private const string ParentContent = "personal files stay here";
    private const string ReviewWorkspacePrefix = "setup-";
    private const string SelectedReviewImage = "review-selected.png";
    private const string UnselectedReviewImage = "review-unselected.png";
    private const string SpritesField = "_sprites";
    private const string ShortcutField = "_shortcut";
    private const string WebViewConsentField = "_webViewConsent";
    private const string RuntimeAvailableImage = "options-runtime-available.png";
    private const string RuntimeUnavailableImage = "options-runtime-unavailable.png";
    private const string SizeNumberFormat = "N1";
    private const string _updateReviewImage = "update-review.png";
    private const string _updateConsentImage = "update-consent.png";
    private const string _previewImage = "destination.png";
    private const string _updateChangesImage = "update-changes.png";
    private const string _updateApprovedImage = "update-approved.png";
    private const string _testBadgeName = "_testBadge";
    private const string _updateStartImage = "update-start.png";
    private const string _updateProgressImage = "update-progress.png";
    private const string _refreshMethod = "Refresh";

    /// <summary>
    /// Disables the smaller package on a clean machine while keeping its help keyboard-accessible and the default usable.
    /// </summary>
    /// <param name="available">Whether the matching x64 core runtime was detected.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RuntimeRequiredChoiceReflectsTheInstalledCoreRuntime(bool available)
    {
        using var fixture = new TrackerUpdateTestFixture();
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = CreateSession(fixture, sprites, platform: new Platform { TrackerRuntimeAvailable = available });
        await session.SelectDestinationAsync(Path.Combine(fixture.Release.Cache, NewDestination));
        RunSta(() =>
        {
            var window = new SetupWindow(session);
            typeof(SetupWindow).GetField(PageField, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, 1);
            typeof(SetupWindow).GetMethod(RenderMethod, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!.Invoke(window, null);
            var content = (DependencyObject)window.Content;
            var choices = Descendants<RadioButton>(content).ToArray();
            var included = choices.Single(choice => AutomationProperties.GetName(choice) == UpdaterText.SetupWindowRuntimeIncluded);
            var required = choices.Single(choice => AutomationProperties.GetName(choice) == UpdaterText.SetupWindowRuntimeRequired);
            Assert.True(included.IsEnabled);
            Assert.True(included.IsChecked);
            Assert.Equal(available, required.IsEnabled);
            Assert.False(required.IsChecked);
            if (available)
            {
                required.IsChecked = true;
                Assert.False(included.IsChecked);
            }
            else
            {
                Assert.True(ToolTipService.GetShowOnDisabled(required));
                Assert.Equal(TrackerRuntimeCompatibility.TrackerRuntimeUnavailable, required.ToolTip);
                Assert.Equal(TrackerRuntimeCompatibility.TrackerRuntimeUnavailable, AutomationProperties.GetHelpText(required));
                var help = Buttons(window).Single(button => AutomationProperties.GetName(button) == UpdaterText.SetupTrackerRuntimeHelp);
                Assert.True(help.IsEnabled);
                Assert.True(help.Focusable);
                Assert.Equal(TrackerRuntimeCompatibility.TrackerRuntimeUnavailable, help.ToolTip);
            }

            Assert.True(Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowReviewInstallation)).IsEnabled);
            Capture(window, available ? RuntimeAvailableImage : RuntimeUnavailableImage);
            window.Close();
        });
    }

    /// <summary>
    /// Carries an occupied parent through actual navigation and repeated review using only the resolved child path.
    /// </summary>
    [Fact]
    public void ParentSelectionShowsResolvedInstallationPathAndSurvivesBackNavigation()
    {
        using var fixture = new TrackerUpdateTestFixture();
        using var workspace = new TestWorkspace(ReviewWorkspacePrefix);
        File.WriteAllText(workspace.PathFor(Other), ParentContent);
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = CreateSession(fixture, sprites);
        var expected = workspace.PathFor(SetupPreparation.InstallationDirectoryName);
        RunSta(() =>
        {
            var window = new SetupWindow(session);
            Descendants<TextBox>((DependencyObject)window.Content).Single().Text = workspace.Root;
            PumpUntil(() => Descendants<TextBlock>((DependencyObject)window.Content).Any(text => text.Text == expected));
            Assert.Null(session.Destination);
            Assert.False(Directory.Exists(expected));
            Capture(window, _previewImage);
            Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowContinue)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpUntil(() => Buttons(window).Any(button => Equals(button.Content, UpdaterText.SetupWindowReviewInstallation)));
            Assert.Equal(expected, session.Destination?.Root);
            Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowReviewInstallation)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpUntil(() => !session.IsBusy && Buttons(window).Any(button => Equals(button.Content, UpdaterText.SetupWindowCheckAgain)));
            Assert.True(session.Review is not null, session.Error);
            Assert.Equal(expected, session.Review!.Authorization.Request.InstallationRoot);
            Assert.Contains(Descendants<TextBlock>((DependencyObject)window.Content), text => text.Text == expected);
            Capture(window, ParentReviewImage);
            Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowCheckAgain)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpUntil(() => !session.IsBusy && session.Review is not null);
            Assert.Equal(expected, session.Review!.Authorization.Request.InstallationRoot);
            Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowBack)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowBack)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(workspace.Root, Descendants<TextBox>((DependencyObject)window.Content).Single().Text);
            Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowContinue)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpUntil(() => Buttons(window).Any(button => Equals(button.Content, UpdaterText.SetupWindowReviewInstallation)));
            Assert.Equal(expected, session.Destination?.Root);
            Assert.False(Directory.Exists(expected));
            Assert.Equal(ParentContent, File.ReadAllText(workspace.PathFor(Other)));
            window.Close();
        });
    }

    /// <summary>
    /// Keeps download progress or the application-wait instruction visible at the minimum size without scrolling.
    /// </summary>
    /// <param name="waiting">Whether applications still need to close.</param>
    /// <returns>Completion after rendering the complete plan with the real Setup controls.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BusyInstallationShowsProgressWithoutScrolling(bool waiting)
    {
        using var fixture = new TrackerUpdateTestFixture();
        fixture.Release.Write(GameExe, [77, 90, 0]);
        fixture.Release.Write(GameIni, System.Text.Encoding.UTF8.GetBytes(Ini));
        fixture.Release.Write(GitHead, System.Text.Encoding.UTF8.GetBytes(SignedReleaseFixture.Commit));
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = CreateSession(fixture, sprites);
        var destination = waiting ? fixture.Release.Root : Path.Combine(fixture.Release.Cache, NewDestination);
        await session.ReviewAsync(destination, null, noActiveRun: true);
        Assert.NotNull(session.Review);
        typeof(SetupSession).GetField(BusyField, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(session, 1);
        var value = waiting ? new InstallationProgress(InstallationStage.WaitingForApplications) : new InstallationProgress(InstallationStage.DownloadingGame, 15234, 24243, 1384090310);
        var plan = new SetupProgress(session.Review, session.NeedsWebView, waiting, waiting);
        plan.Report(value);
        typeof(SetupSession).GetProperty(nameof(SetupSession.Installation))!.SetValue(session, plan);
        typeof(SetupSession).GetProperty(nameof(SetupSession.Progress))!.SetValue(session, value);
        typeof(SetupSession).GetProperty(nameof(SetupSession.StartedAt))!.SetValue(session, Environment.TickCount64 - 120000);
        typeof(SetupSession).GetProperty(nameof(SetupSession.ProgressAt))!.SetValue(session, Environment.TickCount64);
        RunSta(() =>
        {
            var window = new SetupWindow(session);
            typeof(SetupWindow).GetField(PageField, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, 2);
            typeof(SetupWindow).GetMethod(RenderMethod, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!.Invoke(window, null);
            Capture(window, waiting ? WaitingImage : ProgressImage);
            var bar = Descendants<ProgressBar>((DependencyObject)window.Content).Single();
            Assert.False(bar.IsIndeterminate);
            Assert.Equal(plan.Fraction, bar.Value);
            Assert.Equal(1d, bar.Maximum);
            var labels = Descendants<TextBlock>((DependencyObject)window.Content).Where(label => AutomationProperties.GetItemStatus(label).Length > 0).ToArray();
            Assert.Equal(plan.Steps.Count, labels.Length);
            Assert.Equal(waiting, labels.Any(label => label.Text == UpdaterText.SetupWindowDownloadSpriteSheets));
            Assert.Equal(waiting, labels.Any(label => label.Text == UpdaterText.SetupWindowCreateADesktopShortcut));
            var active = Assert.Single(labels, label => AutomationProperties.GetItemStatus(label) == UpdaterText.SetupWindowInProgress);
            Assert.Equal(waiting ? UpdaterText.SetupWindowCloseApplications : UpdaterText.SetupWindowDownloadGame, active.Text);
            Assert.True(Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowCancel)).IsEnabled);
            Assert.Contains(Descendants<TextBlock>((DependencyObject)window.Content), text => text.Text.Contains(value.Text, StringComparison.Ordinal));
            typeof(SetupSession).GetField(BusyField, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(session, 0);
            window.Close();
        });
    }

    /// <summary>
    /// Keeps the updater checklist in place and the same overall bar moving forward across repeated file checks.
    /// </summary>
    /// <returns>Completion after rendering the initial download, file installation and final verification.</returns>
    [Fact]
    public async Task StandaloneProgressShowsFutureStepsAndNeverRestartsTheBar()
    {
        using var fixture = new TrackerUpdateTestFixture();
        fixture.Release.Write(GameExe, [77, 90, 0]);
        fixture.Release.Write(GameIni, System.Text.Encoding.UTF8.GetBytes(Ini));
        fixture.Release.Write(GitHead, System.Text.Encoding.UTF8.GetBytes(SignedReleaseFixture.Commit));
        var target = new StandaloneUpdateTarget(fixture.Release.Root, SignedReleaseFixture.VersionB, TransactionStorage.Hash(fixture.Release.Evidence.Manifest));
        using var versions = await SetupReleaseCatalogFixture.CreateAsync(fixture.Release);
        versions.HistoricalReleaseIsTest = true;
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = CreateSession(fixture, sprites, versions, new Platform { WebViewAvailable = true });
        session.BindUpdateTarget(target);
        await session.ReviewAsync(fixture.Release.Root, null, true);
        Assert.Null(session.Error);
        Assert.NotNull(session.Review);
        var plan = new SetupProgress(session.Review, false, false, false);
        typeof(SetupSession).GetProperty(nameof(SetupSession.Installation))!.SetValue(session, plan);
        typeof(SetupSession).GetField(BusyField, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(session, 1);
        typeof(SetupSession).GetProperty(nameof(SetupSession.StartedAt))!.SetValue(session, Environment.TickCount64 - 47000);
        typeof(SetupSession).GetProperty(nameof(SetupSession.ProgressAt))!.SetValue(session, Environment.TickCount64);
        typeof(SetupSession).GetProperty(nameof(SetupSession.Progress))!.SetValue(session, new InstallationProgress(InstallationStage.DownloadingPackage));
        RunSta(() =>
        {
            var window = new SetupWindow(session);
            var content = (DependencyObject)window.Content;
            Capture(window, _updateStartImage);
            var bar = Descendants<ProgressBar>(content).Single();
            Assert.Equal(0d, bar.Value);
            string[] expected = [UpdaterText.SetupWindowDownloadUpdate, UpdaterText.SetupWindowVerifyDownload, UpdaterText.SetupWindowBackUpFiles, UpdaterText.SetupWindowCloseApplications, UpdaterText.SetupWindowInstallFiles, UpdaterText.SetupWindowVerifyInstallation];
            var initial = Descendants<TextBlock>(content).Where(label => AutomationProperties.GetItemStatus(label).Length > 0).ToArray();
            Assert.Equal(expected, initial.Select(label => label.Text));
            Assert.Equal(UpdaterText.SetupWindowInProgress, AutomationProperties.GetItemStatus(initial[0]));
            Assert.All(initial.Skip(1), label => Assert.Equal(UpdaterText.SetupWindowPending, AutomationProperties.GetItemStatus(label)));
            InstallationProgress[] measurements =
            [
                new(InstallationStage.DownloadingPackage, 512, 1024),
                new(InstallationStage.ExtractingFiles, 4, 4),
                new(InstallationStage.DownloadingPackage, 0, 512),
                new(InstallationStage.PreparingRecovery),
                new(InstallationStage.WaitingForApplications),
                new(InstallationStage.CheckingInstallation, 15, 15),
                new(InstallationStage.VerifyingRecovery, 22, 22),
                new(InstallationStage.VerifyingRecovery, 0, 5),
                new(InstallationStage.InstallingFiles, 148, 216),
                new(InstallationStage.VerifyingInstallation, 16, 16),
                new(InstallationStage.VerifyingGame, 1, 200),
                new(InstallationStage.VerifyingComponents, 8, 8)
            ];
            foreach (var measurement in measurements)
            {
                var previous = bar.Value;
                plan.Report(measurement);
                typeof(SetupSession).GetProperty(nameof(SetupSession.Progress))!.SetValue(session, measurement);
                typeof(SetupWindow).GetMethod(_refreshMethod, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
                Assert.Same(bar, Descendants<ProgressBar>(content).Single());
                Assert.False(bar.IsIndeterminate);
                Assert.InRange(bar.Value, previous, 0.99);
                var labels = Descendants<TextBlock>(content).Where(label => AutomationProperties.GetItemStatus(label).Length > 0).ToArray();
                Assert.Equal(expected, labels.Select(label => label.Text));
                Assert.Single(labels, label => AutomationProperties.GetItemStatus(label) == UpdaterText.SetupWindowInProgress);
                if (measurement.Stage == InstallationStage.InstallingFiles)
                {
                    Assert.All(labels.Take(4), label => Assert.Equal(UpdaterText.SetupWindowCompleted, AutomationProperties.GetItemStatus(label)));
                    Assert.Equal(UpdaterText.SetupWindowInProgress, AutomationProperties.GetItemStatus(labels[4]));
                    Assert.Equal(UpdaterText.SetupWindowPending, AutomationProperties.GetItemStatus(labels[5]));
                    Capture(window, _updateProgressImage);
                }
            }

            Assert.Equal(SetupStep.VerifyInstallation, plan.Current);
            Assert.Equal(0.99, bar.Value);
            var restore = new InstallationProgress(InstallationStage.RestoringFiles, 4, 10);
            plan.Report(restore);
            typeof(SetupSession).GetProperty(nameof(SetupSession.Progress))!.SetValue(session, restore);
            typeof(SetupWindow).GetMethod(_refreshMethod, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
            Assert.True(bar.IsIndeterminate);
            Assert.DoesNotContain(Descendants<TextBlock>(content), label => AutomationProperties.GetItemStatus(label).Length > 0);
            Assert.Contains(Descendants<TextBlock>(content), label => label.Text == restore.Text);
            typeof(SetupSession).GetField(BusyField, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(session, 0);
            window.Close();
        });
    }

    /// <summary>
    /// Verifies native defaults, minimum-size layout, actual button navigation and signed review rendering.
    /// </summary>
    /// <param name="existing">Whether the selected folder already contains an installed tracker.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeLocationOptionsAndReviewKeepOptionalWorkUnchecked(bool existing)
    {
        using var fixture = new TrackerUpdateTestFixture();
        fixture.Release.Write(GameExe, [77, 90, 0]);
        fixture.Release.Write(GameIni, System.Text.Encoding.UTF8.GetBytes(Ini));
        fixture.Release.Write(GitHead, System.Text.Encoding.UTF8.GetBytes(SignedReleaseFixture.Commit));
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = CreateSession(fixture, sprites);
        RunSta(() =>
        {
            var window = new SetupWindow(session);
            Assert.Equal(680, window.MinWidth);
            Assert.Equal(600, window.MinHeight);
            Descendants<TextBox>((DependencyObject)window.Content).Single().Text = existing ? fixture.Release.Root : Path.Combine(fixture.Release.Cache, NewDestination);
            Capture(window, LocationImage);
            Buttons(window).Single(button => Equals(button.Content, "Continue")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpUntil(() => Buttons(window).Any(button => Equals(button.Content, "Review installation")));
            Assert.Null(session.Error);
            CheckBox[] choices = [.. Descendants<CheckBox>((DependencyObject)window.Content)];
            Assert.Equal(3, choices.Length);
            Assert.All(choices, choice => Assert.False(choice.IsChecked));
            Assert.Empty(Descendants<ComboBox>((DependencyObject)window.Content));
            RadioButton[] packages = [.. Descendants<RadioButton>((DependencyObject)window.Content)];
            Assert.Equal(existing ? 0 : 2, packages.Length);
            if (!existing)
                Assert.Single(packages, choice => choice.IsChecked == true);

            choices[0].IsChecked = true;
            Capture(window, existing ? ExistingOptionsImage : OptionsImage);
            window.Close();
        });
        await session.ReviewAsync(fixture.Release.Root, null, true);
        Assert.Null(session.Error);
        RunSta(() =>
        {
            var window = new SetupWindow(session);
            typeof(SetupWindow).GetField(PageField, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, 2);
            typeof(SetupWindow).GetMethod(RenderMethod, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!.Invoke(window, null);
            Assert.False(Buttons(window).Single(button => Equals(button.Content, "Install")).IsEnabled);
            Capture(window, ReviewImage);
            window.Close();
        });
    }

    /// <summary>
    /// Keeps release failures actionable and presents a run checkbox only for a signed policy that needs one.
    /// </summary>
    /// <param name="confirmation">Whether the release requires a finished run instead of returning a missing-release error.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedReviewAndRunConfirmationHaveDistinctActions(bool confirmation)
    {
        using var fixture = new TrackerUpdateTestFixture { Offline = !confirmation };
        fixture.Release.Write(GameExe, [77, 90, 0]);
        fixture.Release.Write(GameIni, System.Text.Encoding.UTF8.GetBytes(Ini));
        fixture.Release.Write(GitHead, System.Text.Encoding.UTF8.GetBytes(SignedReleaseFixture.Commit));
        if (confirmation)
            fixture.Release.RequireCompletedRun();

        using var sprites = new CustomSpriteSheetInstaller();
        using var session = CreateSession(fixture, sprites);
        await session.SelectDestinationAsync(fixture.Release.Root);
        await session.ReviewAsync(fixture.Release.Root, null, false);
        Assert.NotNull(session.Error);
        RunSta(() =>
        {
            var window = new SetupWindow(session);
            typeof(SetupWindow).GetField(PageField, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, 2);
            typeof(SetupWindow).GetMethod(RenderMethod, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!.Invoke(window, null);
            Assert.DoesNotContain(Buttons(window), button => Equals(button.Content, "Install"));
            var retry = Buttons(window).Single(button => Equals(button.Content, "Check again"));
            Assert.Equal(!confirmation, retry.IsEnabled);
            CheckBox[] choices = [.. Descendants<CheckBox>((DependencyObject)window.Content)];
            Assert.Equal(confirmation ? 1 : 0, choices.Length);
            Capture(window, confirmation ? ConfirmationImage : UnavailableImage);
            if (confirmation)
            {
                choices[0].IsChecked = true;
                choices[0].RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Assert.True(retry.IsEnabled);
            }

            Buttons(window).Single(button => Equals(button.Content, "Back")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Null(session.Error);
            Assert.False(session.NeedsRunConfirmation);
            Assert.DoesNotContain("Checking", session.Status);
            Assert.Empty(Descendants<RadioButton>((DependencyObject)window.Content));
            Buttons(window).Single(button => Equals(button.Content, "Review installation")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpUntil(() => !session.IsBusy && Buttons(window).Any(button => Equals(button.Content, "Check again"))
                && (confirmation ? Descendants<CheckBox>((DependencyObject)window.Content).Any() : Buttons(window).Any(button => Equals(button.Content, "Check again") && button.IsEnabled)));
            Assert.Equal(confirmation, session.NeedsRunConfirmation);
            Assert.NotNull(session.Error);
            if (confirmation)
            {
                var consent = Descendants<CheckBox>((DependencyObject)window.Content).Single();
                consent.IsChecked = true;
                consent.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Buttons(window).Single(button => Equals(button.Content, "Check again")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                PumpUntil(() => !session.IsBusy && Buttons(window).Any(button => Equals(button.Content, "Install")));
                Assert.Null(session.Error);
                Assert.True(session.CanInstall);
            }

            window.Close();
        });
    }

    /// <summary>
    /// Keeps every changed file reachable without scrolling and retains independent approvals across file navigation.
    /// </summary>
    /// <param name="selected">Whether the dense review displays selected or unselected optional work.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChangedFilesArePagedAndRequireEachApproval(bool selected)
    {
        using var fixture = new TrackerUpdateTestFixture();
        fixture.Release.Write(GameExe, [77, 90, 0]);
        fixture.Release.Write(GameIni, System.Text.Encoding.UTF8.GetBytes(Ini));
        fixture.Release.Write(GitHead, System.Text.Encoding.UTF8.GetBytes(SignedReleaseFixture.Commit));
        fixture.Release.Write(SignedReleaseFixture.Script, [88]);
        fixture.Release.Write(SignedReleaseFixture.Data, [89]);
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = CreateSession(fixture, sprites);
        await session.ReviewAsync(fixture.Release.Root, null, true);
        Assert.Null(session.Error);
        Assert.False(session.CanInstall);
        var previewManifest = session.Review!.Manifest with { IronmonVersion = PreviewIronmonVersion, Game = session.Review.Manifest.Game with { VersionLabel = PreviewGameVersion } };
        typeof(SetupSession).GetProperty(nameof(SetupSession.Review))!.SetValue(session, session.Review with { Manifest = previewManifest, IncludesGame = true, GameDownloadBytes = 1262930260, PackageBytes = 149736652 });
        typeof(SetupSession).GetProperty(nameof(SetupSession.WebViewDownloadBytes))!.SetValue(session, 212745424L);
        typeof(SetupSession).GetProperty(nameof(SetupSession.SpriteDownloadEstimate))!.SetValue(session, new SpriteDownloadEstimate(673572208, new DateTimeOffset(2026, 9, 14, 19, 52, 31, TimeSpan.Zero), 3946, 24));
        RunSta(() =>
        {
            var window = new SetupWindow(session);
            foreach (var field in new[] { SpritesField, ShortcutField, WebViewConsentField })
                typeof(SetupWindow).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, selected);

            typeof(SetupWindow).GetField(PageField, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, 2);
            typeof(SetupWindow).GetMethod(RenderMethod, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!.Invoke(window, null);
            TextBlock[] details = [.. Descendants<TextBlock>((DependencyObject)window.Content)];
            TextBlock[] states = [.. details.Where(text => text.Text == (selected ? UpdaterText.SetupReviewSelected : UpdaterText.SetupReviewNotSelected))];
            Assert.Equal(3, states.Length);
            Assert.All(states, text => Assert.Equal(selected ? Color.FromRgb(139, 244, 217) : Color.FromRgb(255, 157, 175), Assert.IsType<SolidColorBrush>(text.Foreground).Color));
            Assert.Contains(details, text => text.Inlines.OfType<System.Windows.Documents.Run>().Any(run => run.Text == UpdaterText.SetupReviewRequiredBadge));
            Assert.Contains(details, text => text.Text == UpdaterText.SetupReviewSaveReminder);
            Assert.Contains(details, text => text.Text == UpdaterText.SetupReviewEstimatedDownload);
            var ironmonSize = details.Single(text => Equals(text.ToolTip, UpdaterText.SetupReviewIronmonSizeHint));
            Assert.Contains(UpdaterText.SetupReviewMiB((149736652 / 1048576d).ToString(SizeNumberFormat, System.Globalization.CultureInfo.CurrentCulture)), ironmonSize.Text, StringComparison.Ordinal);
            Assert.Single(details, text => text.Text == ironmonSize.Text);
            Assert.Contains(details, text => text.Text == UpdaterText.SetupReviewRunHistorySpace);
            Assert.DoesNotContain(details, text => text.Text == UpdaterText.SetupReviewDownload);
            Assert.DoesNotContain(details, text => text.Text == UpdaterText.SetupReviewIncompleteHint);
            Assert.DoesNotContain(details, text => text.Text == UpdaterText.SetupWindowSaveYourGameBeforeInstallingSetupWillCloseThe);
            Capture(window, selected ? SelectedReviewImage : UnselectedReviewImage);
            Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowChangedFilesCount(2))).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Capture(window, ConflictImage);
            var first = Descendants<CheckBox>((DependencyObject)window.Content).Single();
            first.IsChecked = true;
            first.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Assert.False(session.CanInstall);
            Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowNextFile)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var second = Descendants<CheckBox>((DependencyObject)window.Content).Single();
            Assert.False(second.IsChecked);
            second.IsChecked = true;
            second.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Assert.True(session.CanInstall);
            Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowPreviousFile)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(Descendants<CheckBox>((DependencyObject)window.Content).Single().IsChecked);
            Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowBack)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(session.CanInstall);
            Capture(window, ReviewImage);
            window.Close();
        });
    }

    /// <summary>
    /// Shows update details and required prerequisites without offering fresh-install extras.
    /// </summary>
    /// <returns>Completion after rendering a verified standalone update review.</returns>
    [Fact]
    public async Task StandaloneReviewOmitsSpriteLibraryAndDesktopShortcut()
    {
        using var fixture = new TrackerUpdateTestFixture();
        fixture.Release.Write(GameExe, [77, 90, 0]);
        fixture.Release.Write(GameIni, System.Text.Encoding.UTF8.GetBytes(Ini));
        fixture.Release.Write(GitHead, System.Text.Encoding.UTF8.GetBytes(SignedReleaseFixture.Commit));
        using var versions = await SetupReleaseCatalogFixture.CreateAsync(fixture.Release);
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = CreateSession(fixture, sprites, versions);
        var root = fixture.Release.Root;
        var target = new StandaloneUpdateTarget(root, fixture.Release.Manifest.IronmonVersion, TransactionStorage.Hash(fixture.Release.Evidence.Manifest));
        session.BindUpdateTarget(target);
        await session.ReviewAsync(root, null, true);
        Assert.Null(session.Error);
        Assert.NotNull(session.Review);

        RunSta(() =>
        {
            var window = new SetupWindow(session);
            TextBlock[] details = [.. Descendants<TextBlock>((DependencyObject)window.Content)];
            string[] labels = [.. details.SelectMany(text => text.Inlines.OfType<System.Windows.Documents.Run>()).Select(run => run.Text)];
            Assert.DoesNotContain(UpdaterText.SetupReviewSpriteLibrary, labels);
            Assert.DoesNotContain(UpdaterText.SetupReviewDesktopShortcut, labels);
            Assert.Contains(UpdaterText.SetupReviewTrackerPackage, labels);
            Assert.Contains(details, text => text.Text == UpdaterText.SetupReviewEstimatedDownload);
            Assert.Contains(UpdaterText.SetupReviewRequiredBadge, labels);
            Assert.Single(details, text => text.Text == UpdaterText.SetupReviewNotSelected);
            Assert.Empty(Descendants<ComboBox>((DependencyObject)window.Content));
            Assert.DoesNotContain(Buttons(window), button => Equals(button.Content, UpdaterText.SetupWindowBack));
            Assert.False(Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowInstall)).IsEnabled);
            Capture(window, _updateReviewImage);
            var consent = Descendants<CheckBox>((DependencyObject)window.Content).Single();
            consent.IsChecked = true;
            consent.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Assert.True(Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowInstall)).IsEnabled);
            Assert.Equal(target.Version, session.SelectedReleaseVersion);
            Capture(window, _updateConsentImage);
            window.Close();
        });
    }

    /// <summary>
    /// Preserves the pinned test release and its file approval when returning to the update review.
    /// </summary>
    /// <returns>Completion after reviewing a signed update with one locally edited file.</returns>
    [Fact]
    public async Task PinnedTestReleaseKeepsApprovalAcrossConflictNavigation()
    {
        using var fixture = new TrackerUpdateTestFixture();
        fixture.Release.Write(GameExe, [77, 90, 0]);
        fixture.Release.Write(GameIni, System.Text.Encoding.UTF8.GetBytes(Ini));
        fixture.Release.Write(GitHead, System.Text.Encoding.UTF8.GetBytes(SignedReleaseFixture.Commit));
        fixture.Release.Write(SignedReleaseFixture.Script, [88]);
        var target = new StandaloneUpdateTarget(fixture.Release.Root, SignedReleaseFixture.VersionB, TransactionStorage.Hash(fixture.Release.Evidence.Manifest));
        using var versions = await SetupReleaseCatalogFixture.CreateAsync(fixture.Release);
        versions.HistoricalReleaseIsTest = true;
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = CreateSession(fixture, sprites, versions, new Platform { WebViewAvailable = true });
        session.BindUpdateTarget(target);
        await session.ReviewAsync(target.InstallationRoot, null, true);
        Assert.Null(session.Error);
        Assert.True(session.IsTestRelease);
        RunSta(() =>
        {
            var window = new SetupWindow(session);
            Assert.Equal(UpdaterText.SetupWindowUpdater, window.Title);
            Assert.Equal(Visibility.Visible, Assert.IsType<Border>(window.FindName(_testBadgeName)).Visibility);
            Assert.False(Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowInstall)).IsEnabled);
            Capture(window, _updateChangesImage);
            Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowChangedFilesCount(1))).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var consent = Descendants<CheckBox>((DependencyObject)window.Content).Single();
            consent.IsChecked = true;
            consent.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowBack)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowInstall)).IsEnabled);
            Assert.Equal(target.Version, session.SelectedReleaseVersion);
            Assert.Empty(Descendants<ComboBox>((DependencyObject)window.Content));
            Capture(window, _updateApprovedImage);
            window.Close();
        });
    }

    /// <summary>
    /// Fits optional-work failures and completion actions on the ready page without scrolling or displacing buttons.
    /// </summary>
    [Fact]
    public void ReadyPageFitsWithOptionalWorkAndLongErrors()
    {
        using var fixture = new TrackerUpdateTestFixture();
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = CreateSession(fixture, sprites);
        typeof(SetupSession).GetProperty(nameof(SetupSession.CoreInstalled))!.SetValue(session, true);
        typeof(SetupSession).GetProperty(nameof(SetupSession.OptionalIncomplete))!.SetValue(session, true);
        typeof(SetupSession).GetProperty(nameof(SetupSession.Error))!.SetValue(session, string.Concat(Enumerable.Repeat(UpdaterText.SetupWindowOptionalWorkIsIncompleteRetryNowOrFinishAnd, 10)));
        RunSta(() =>
        {
            var window = new SetupWindow(session);
            typeof(SetupWindow).GetField(PageField, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, 3);
            typeof(SetupWindow).GetMethod(RenderMethod, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!.Invoke(window, null);
            Capture(window, ReadyImage);
            window.Close();
        });
    }

    /// <summary>
    /// Fits expanded historical selection at minimum size and makes missing game revisions visibly unselectable.
    /// </summary>
    /// <param name="missingGame">Whether the upstream game disappeared.</param>
    /// <param name="testRelease">Whether explicit historical selection is a mutable prerelease.</param>
    /// <returns>Completion after the real native selector and labels were rendered and exercised.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task AdvancedVersionsShowAvailabilityAndPreserveLatestDefault(bool missingGame, bool testRelease)
    {
        using var fixture = new TrackerUpdateTestFixture();
        using var versions = await SetupReleaseCatalogFixture.CreateAsync(fixture.Release);
        versions.GameAvailable = !missingGame;
        versions.HistoricalReleaseIsTest = testRelease;
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = CreateSession(fixture, sprites, versions);
        await session.LoadReleaseChoicesAsync();
        Assert.Null(session.Error);
        RunSta(() =>
        {
            var window = new SetupWindow(session);
            var content = (DependencyObject)window.Content;
            Descendants<Expander>(content).Single().IsExpanded = true;
            var selector = Descendants<ComboBox>(content).Single();
            var items = selector.Items.OfType<ComboBoxItem>().ToArray();
            Assert.Null(((ComboBoxItem)selector.SelectedItem).Tag);
            Assert.Null(session.SelectedReleaseVersion);
            var legacy = items.Single(item => Equals(item.Tag, SetupReleaseCatalogFixture.LegacyVersion));
            Assert.False(legacy.IsEnabled);
            Assert.Equal(UpdaterText.SetupVersionsMissingMetadata, legacy.ToolTip);
            Assert.True(ToolTipService.GetShowOnDisabled(legacy));
            var historical = items.Single(item => Equals(item.Tag, SignedReleaseFixture.VersionB));
            Assert.Equal(!missingGame, historical.IsEnabled);
            if (!missingGame)
            {
                selector.SelectedItem = historical;
                Assert.Equal(SignedReleaseFixture.VersionB, session.SelectedReleaseVersion);
            }

            Capture(window, testRelease ? _testVersionsImage : missingGame ? _unavailableVersionsImage : _availableVersionsImage);
            var expected = UpdaterText.SetupVersionsChoice(SignedReleaseFixture.VersionB, SignedReleaseFixture.VersionA);
            if (testRelease)
                expected = UpdaterText.SetupVersionsTestRelease(expected);

            Assert.Equal(missingGame ? UpdaterText.SetupVersionsLatest : expected, Assert.IsType<TextBlock>(selector.Template.FindName(_versionLabelPart, selector)).Text);
            if (!missingGame)
            {
                versions.HistoricalReleasePublished = false;
                Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupVersionsRefresh)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                PumpUntil(() => !session.IsBusy && !session.CanReviewReleaseSelection);
                Assert.False(Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowContinue)).IsEnabled);
                Descendants<ComboBox>((DependencyObject)window.Content).Single().SelectedIndex = 0;
                PumpUntil(() => Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowContinue)).IsEnabled);
                Assert.True(session.CanReviewReleaseSelection);
                Assert.True(Buttons(window).Single(button => Equals(button.Content, UpdaterText.SetupWindowContinue)).IsEnabled);
            }

            window.Close();
        });
    }

    /// <summary>
    /// Connects the real installer to signed disposable data and an inert Windows integration boundary.
    /// </summary>
    /// <param name="fixture">The isolated release and filesystem.</param>
    /// <param name="sprites">The shared sprite service, which these render tests do not invoke.</param>
    /// <param name="versions">The optional signed historical-release and game-availability fixture.</param>
    /// <param name="platform">The optional isolated prerequisite observations.</param>
    /// <returns>The installer session used by native interaction tests.</returns>
    private static SetupSession CreateSession(TrackerUpdateTestFixture fixture, CustomSpriteSheetInstaller sprites, SetupReleaseCatalogFixture? versions = null, Platform? platform = null)
    {
        var downloads = new ReleaseDownloadStore(fixture.Release.Cache, versions is null ? fixture : versions);
        var cache = new MinGitCache(Path.Combine(fixture.Release.Cache, Git), fixture);
        var policy = new RepositoryPolicy(new Uri(ReleaseProtocol.GameRepository), ReleaseProtocol.GameBranch);
        var game = new CombinedGamePreparation(cache, policy, Path.Combine(fixture.Release.Cache, Staging));
        var verification = new CombinedGitVerification(cache, policy, Path.Combine(fixture.Release.Cache, Home));
        var preparation = new SetupPreparation(fixture.Release.Verifier, downloads, SignedReleaseFixture.Runtime(), game, verification, _ => SignedReleaseFixture.VersionA);
        return new SetupSession(versions?.Discovery ?? fixture.Discovery, preparation, (_, progress) => new UpdateTransaction(new SignedIronmonAuthority(fixture.Release.Verifier, SignedReleaseFixture.Runtime(), verification), _ => Task.CompletedTask, progress), sprites, platform ?? new Platform(), downloads, releaseCatalog: versions?.Catalog);
    }

    /// <summary>
    /// Pumps the owned STA dispatcher until asynchronous button navigation finishes without blocking its continuation.
    /// </summary>
    /// <param name="completed">The observable UI completion condition.</param>
    private static void PumpUntil(Func<bool> completed)
    {
        var frame = new DispatcherFrame();
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) => frame.Continue = !completed() && elapsed.Elapsed < TimeSpan.FromSeconds(10);
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
        Assert.True(completed(), "Native installer navigation did not finish.");
    }

    /// <summary>
    /// Rejects an unsigned downloaded prerequisite using the real Windows publisher verifier without executing the file.
    /// </summary>
    [Fact]
    public async Task UnsignedPrerequisiteIsRejectedBeforeExecution()
    {
        using var workspace = new TestWorkspace();
        var file = workspace.PathFor(UnsignedFile);
        await File.WriteAllBytesAsync(file, [77, 90, 0, 0]);
        await Assert.ThrowsAsync<IOException>(() => WindowsSetupPlatform.VerifyMicrosoftPublisherAsync(file, CancellationToken.None));
    }

    /// <summary>
    /// Creates a real Windows shortcut once and preserves it when another installation requests the same name.
    /// </summary>
    [Fact]
    public void ShortcutCreationIsIdempotentAndPreservesUnrelatedTargets()
    {
        using var fixture = new SignedReleaseFixture();
        using var workspace = new TestWorkspace();
        var desktop = workspace.PathFor(Desktop);
        Directory.CreateDirectory(desktop);
        var other = workspace.PathFor(Other);
        var otherTracker = Path.Combine(other, UpdaterHandoff.TrackerRelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(otherTracker)!);
        File.WriteAllBytes(otherTracker, [77, 90, 0, 0]);
        RunSta(() =>
        {
            WindowsSetupPlatform.CreateShortcut(fixture.Root, desktop);
            var original = File.ReadAllBytes(Path.Combine(desktop, Shortcut));
            WindowsSetupPlatform.CreateShortcut(fixture.Root, desktop);
            Assert.Equal(original, File.ReadAllBytes(Path.Combine(desktop, Shortcut)));
            Assert.Throws<IOException>(() => WindowsSetupPlatform.CreateShortcut(other, desktop));
            Assert.Equal(original, File.ReadAllBytes(Path.Combine(desktop, Shortcut)));
            Assert.Single(Directory.GetFiles(desktop));
        });
    }

    /// <summary>
    /// Finds native action controls through the real logical control tree.
    /// </summary>
    /// <param name="window">The isolated native window.</param>
    /// <returns>The native action controls.</returns>
    private static IEnumerable<Button> Buttons(SetupWindow window)
        => Descendants<Button>((DependencyObject)window.Content);

    /// <summary>
    /// Walks the owned logical WPF tree without interacting with external windows.
    /// </summary>
    /// <typeparam name="T">The requested control type.</typeparam>
    /// <param name="root">The owned root.</param>
    /// <returns>The matching controls.</returns>
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match)
            yield return match;

        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            foreach (var descendant in Descendants<T>(child))
                yield return descendant;
        }
    }

    /// <summary>
    /// Verifies the minimum client area and captures the entire painted frame at its default size.
    /// </summary>
    /// <param name="window">The isolated Setup window.</param>
    /// <param name="name">The fixed artifact basename.</param>
    private static void Capture(SetupWindow window, string name)
    {
        window.ApplyTemplate();
        var frame = Assert.IsAssignableFrom<FrameworkElement>(VisualTreeHelper.GetChild(window, 0));
        var content = (FrameworkElement)window.Content;
        var minimum = new Size(window.MinWidth, window.MinHeight);
        frame.Measure(minimum);
        frame.Arrange(new Rect(minimum));
        frame.UpdateLayout();
        Assert.Equal(664, content.ActualWidth);
        Assert.Equal(561, content.ActualHeight);
        Assert.Empty(Descendants<ScrollViewer>(content));
        var layout = Assert.IsType<DockPanel>(content);
        var body = Assert.IsType<StackPanel>(layout.Children[2]);
        var footer = Assert.IsType<StackPanel>(layout.Children[1]);
        var footerTop = footer.TransformToAncestor(content).Transform(new Point()).Y;
        foreach (var child in body.Children.OfType<FrameworkElement>())
        {
            var bounds = child.TransformToAncestor(content).TransformBounds(new Rect(child.RenderSize));
            Assert.True(bounds.Bottom <= footerTop, $"Installer content overlaps its footer: {name}, {child.GetType().Name}, {bounds.Bottom} > {footerTop}.");
        }

        foreach (var button in Buttons(window).Where(button => button.IsDescendantOf(content)))
        {
            var bounds = button.TransformToAncestor(content).TransformBounds(new Rect(button.RenderSize));
            Assert.True(bounds.Bottom <= 561 && bounds.Right <= 664, "Installer actions must fit inside the window.");
        }

        WindowPreview.Save(content, name);
        var size = new Size(window.Width, window.Height);
        frame.Measure(size);
        frame.Arrange(new Rect(size));
        frame.UpdateLayout();
        Assert.Equal(664, content.ActualWidth);
        Assert.Equal(611, content.ActualHeight);
        WindowPreview.Save(frame, name, fullWindow: true);
    }

    /// <summary>
    /// Executes native layout work on an owned STA thread and rethrows fixture failures on the test thread.
    /// </summary>
    /// <param name="action">The isolated native fixture.</param>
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
    /// Displays the missing-runtime choice without installing or launching anything on the desktop.
    /// </summary>
    private sealed class Platform : ISetupPlatform
    {
        /// <summary>
        /// Gets or sets whether the rendering fixture has the matching core runtime.
        /// </summary>
        public bool TrackerRuntimeAvailable { get; set; } = true;

        /// <summary>
        /// Gets whether the fixture already has the required WebView runtime.
        /// </summary>
        public bool WebViewAvailable { get; init; }

        /// <summary>
        /// Accepts the isolated native fixture platform.
        /// </summary>
        public void EnsureSupported() { }

        /// <summary>
        /// Rejects accidental prerequisite execution from a rendering fixture.
        /// </summary>
        /// <param name="cancellationToken">The unused fixture token.</param>
        /// <returns>No installation is permitted.</returns>
        public Task InstallWebViewAsync(CancellationToken cancellationToken)
            => throw new InvalidOperationException("Rendering cannot install prerequisites.");

        /// <summary>
        /// Rejects accidental desktop process operations from a rendering fixture.
        /// </summary>
        /// <param name="root">The unused destination.</param>
        /// <param name="cancellationToken">The unused token.</param>
        /// <returns>No process operation is permitted.</returns>
        public Task CloseInstallationAsync(string root, CancellationToken cancellationToken)
            => throw new InvalidOperationException("Rendering cannot close applications.");

        /// <summary>
        /// Rejects accidental shortcut creation from a rendering fixture.
        /// </summary>
        /// <param name="root">The unused destination.</param>
        public void CreateShortcut(string root)
            => throw new InvalidOperationException("Rendering cannot create shortcuts.");

        /// <summary>
        /// Rejects accidental desktop launches from a rendering fixture.
        /// </summary>
        /// <param name="root">The unused destination.</param>
        public void OpenTracker(string root)
            => throw new InvalidOperationException("Rendering cannot launch applications.");
    }
}
