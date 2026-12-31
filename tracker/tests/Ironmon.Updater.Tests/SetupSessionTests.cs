using System.Collections.Concurrent;
using System.Net;
using Ironmon.Setup.Core;
using Ironmon.SpriteLibrary;
using Ironmon.Updater.Core;
using Ironmon.Updater.Infrastructure;

namespace Ironmon.Updater.Tests;

/// <summary>
/// Verifies real Setup transactions and optional sprite resumption without touching desktop processes or preferences.
/// </summary>
public sealed class SetupSessionTests
{
    private const string GameExe = "InfiniteFusion2.exe";
    private const string GameIni = "Game.ini";
    private const string Ini = "[Game]\nTitle=infinitefusion-hoenn\n";
    private const string GitHead = ".git/HEAD";
    private const string CustomManifest = "Data/sprites/CUSTOM_SPRITES";
    private const string BaseManifest = "Data/sprites/BASE_SPRITES";
    private const string CustomEntries = "1.2.png\n2.3.png\n";
    private const string GitDirectory = "unused-git";
    private const string Staging = "unused-staging";
    private const string Home = "unused-home";
    private const string FirstSheet = "/1.png";
    private const string Tag = "\"fixture-sheet\"";
    private const string ZipExtension = ".zip";
    private const string NewerEngine = "99.0.0";
    private const string NewerHelper = "Ironmon-Updater-v99.0.0.zip";
    private const string NewInstallation = "new";

    /// <summary>
    /// Runs a build-only tracker offer through the standalone session and verifies the new installed receipt.
    /// </summary>
    /// <returns>Completion after the worker applies the signed target and the tracker checks again.</returns>
    [Fact]
    public async Task StandaloneSessionAppliesTrackerSelectedTestBuild()
    {
        using var fixture = new TrackerUpdateTestFixture { IsTestRelease = true };
        PrepareGame(fixture);
        await fixture.InstallBuildAsync(1);
        var launcher = new SessionLauncher();
        fixture.UseStandaloneUpdater(launcher);
        await fixture.Session.SetIncludeTestReleasesAsync(true);
        await fixture.Session.OpenFromSettingsAsync();
        Assert.True(fixture.Session.CanUpdate, fixture.Session.Error);
        await fixture.Session.UpdateAsync();
        Assert.Null(fixture.Session.Error);
        using var sprites = new CustomSpriteSheetInstaller();
        using var worker = Create(fixture, sprites, new Platform());
        worker.BindUpdateTarget(Assert.IsType<StandaloneUpdateTarget>(launcher.Target));
        await worker.ReviewAsync(fixture.Release.Root, null, true);
        Assert.True(worker.CanInstall, worker.Error);
        Assert.True(worker.IsTestRelease);
        Assert.Equal(InstallationPurpose.Repair, worker.Review!.Authorization.Purpose);
        Assert.NotNull(worker.Review.Authorization.Current);
        await worker.InstallAsync(false, false, false);
        Assert.True(worker.CoreInstalled, worker.Error);
        var installed = fixture.Preparation.ReadCurrentRelease(fixture.Release.Root, fixture.ObservedVersion);
        Assert.Equal(fixture.Release.Evidence.Manifest, installed?.Manifest);
        await fixture.Session.OpenFromSettingsAsync();
        Assert.Null(fixture.Session.Error);
        Assert.Null(fixture.Session.AvailableVersion);
        Assert.False(fixture.Session.CanUpdate);
    }

    /// <summary>
    /// Captures the production handoff for a disposable worker without starting another process.
    /// </summary>
    private sealed class SessionLauncher : IStandaloneUpdater
    {
        /// <summary>
        /// Gets the exact tracker selection, or null until launch.
        /// </summary>
        internal StandaloneUpdateTarget? Target { get; private set; }

        /// <summary>
        /// Records the exact tracker-selected manifest for the standalone session.
        /// </summary>
        /// <param name="target">The selected installation, version and manifest hash.</param>
        /// <param name="cancellationToken">The launch cancellation token.</param>
        /// <returns>A completed task after recording the selection.</returns>
        public Task LaunchAsync(StandaloneUpdateTarget target, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Target = target;
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Rejects a runtime-required selection before release downloads and permits retry after installing the prerequisite.
    /// </summary>
    [Fact]
    public async Task MissingTrackerRuntimeBlocksReviewBeforeDownloads()
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        using var sprites = new CustomSpriteSheetInstaller();
        var platform = new Platform { TrackerRuntimeAvailable = false };
        using var session = Create(fixture, sprites, platform);
        await session.ReviewAsync(fixture.Release.Root, ReleaseProtocol.RuntimeRequired, true);
        Assert.Equal(TrackerRuntimeCompatibility.TrackerRuntimeUnavailable, session.Error);
        Assert.Null(session.Review);
        Assert.False(session.CanInstall);
        Assert.Empty(fixture.Release.Requests);
        Assert.Null(UpdateTransaction.ReadActiveId(fixture.Release.Root));
        platform.TrackerRuntimeAvailable = true;
        await session.ReviewAsync(fixture.Release.Root, ReleaseProtocol.RuntimeRequired, true);
        Assert.Null(session.Error);
        Assert.Equal(ReleaseProtocol.RuntimeRequired, session.Review?.Authorization.Request.Flavor);
    }

    /// <summary>
    /// Shows the entire plan from the first notification and advances through the application wait and verification in order.
    /// </summary>
    /// <returns>Completion after the original prepared transaction commits without another review or download.</returns>
    [Fact]
    public async Task LauncherClosureContinuesThePreparedInstallation()
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        using var sprites = new CustomSpriteSheetInstaller();
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var platform = new Platform { CloseAction = async token => { waiting.TrySetResult(); await closed.Task.WaitAsync(token); } };
        using var session = Create(fixture, sprites, platform);
        await session.ReviewAsync(fixture.Release.Root, null, true);
        Assert.Null(session.Installation);
        SetupStep[] expected = [SetupStep.Download, SetupStep.VerifyDownload, SetupStep.PrepareFiles, SetupStep.CloseApplications, SetupStep.InstallFiles, SetupStep.VerifyInstallation];
        var changes = ObserveInstallation(session);
        var install = session.InstallAsync(false, false, false);
        try
        {
            await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(session.IsBusy);
            Assert.Null(session.Error);
            Assert.False(session.CoreInstalled);
            var first = changes.First();
            Assert.Equal<SetupStep>(expected, first.Steps);
            Assert.Equal(SetupStep.Download, first.Current);
            Assert.Equal(0d, first.Fraction);
            Assert.Equal(SetupStep.CloseApplications, session.Installation?.Current);
            Assert.NotNull(UpdateTransaction.ReadActiveId(fixture.Release.Root));
            var requests = fixture.Release.Requests.Count;
            closed.SetResult();
            await install.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(session.CoreInstalled, session.Error);
            Assert.Equal(requests, fixture.Release.Requests.Count);
            Assert.Equal(1, platform.Closures);
            Assert.Null(UpdateTransaction.ReadActiveId(fixture.Release.Root));

            var visited = new List<SetupStep>();
            var fraction = 0d;
            foreach (var change in changes)
            {
                Assert.Equal<SetupStep>(expected, change.Steps);
                var current = Assert.NotNull(change.Current);
                var measured = Assert.NotNull(change.Fraction);
                Assert.InRange(measured, fraction, 1d);
                if (!change.Committed)
                    Assert.True(measured < 1d);

                if (visited.Count == 0 || visited[^1] != current)
                    visited.Add(current);

                fraction = measured;
            }

            Assert.Equal<SetupStep>(expected, visited);
            Assert.Contains(changes, change => change.Current == SetupStep.VerifyInstallation && !change.Committed);
            Assert.Equal(1d, fraction);
        }
        finally
        {
            session.Cancel();
            closed.TrySetResult();
            await install;
        }
    }

    /// <summary>
    /// Completes preparation cleanup with a live token when the player cancels while waiting for applications to close.
    /// </summary>
    /// <returns>Completion after a fresh review clears the cancelled installation plan.</returns>
    [Fact]
    public async Task CancellingApplicationWaitReleasesThePreparedTransaction()
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        using var sprites = new CustomSpriteSheetInstaller();
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var platform = new Platform { CloseAction = async token => { waiting.TrySetResult(); await closed.Task.WaitAsync(token); } };
        using var session = Create(fixture, sprites, platform);
        await session.ReviewAsync(fixture.Release.Root, null, true);
        var install = session.InstallAsync(false, false, false);
        try
        {
            await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.NotNull(UpdateTransaction.ReadActiveId(fixture.Release.Root));
            session.Cancel();
            await install.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.False(session.CoreInstalled);
            Assert.True(session.WasCancelled);
            var cancelled = Assert.IsType<SetupProgress>(session.Installation);
            Assert.Equal(SetupStep.CloseApplications, cancelled.Current);
            Assert.True(cancelled.Fraction < 1d);
            Assert.Null(session.Error);
            Assert.Null(UpdateTransaction.ReadActiveId(fixture.Release.Root));
            await session.ReviewAsync(fixture.Release.Root, null, true);
            Assert.Null(session.Installation);
            Assert.False(session.WasCancelled);
            Assert.True(session.CanInstall, session.Error);
        }
        finally
        {
            session.Cancel();
            closed.TrySetResult();
            await install;
        }
    }

    /// <summary>
    /// Keeps optional downloads opt-in and retries a failed shortcut without reinstalling verified core files.
    /// </summary>
    /// <returns>Completion after the shortcut-only retry and tracker launch.</returns>
    [Fact]
    public async Task CoreCommitIsIndependentOfOptionalShortcutFailure()
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        using var handler = new Sheets();
        using var http = new HttpClient(handler);
        using var sprites = new CustomSpriteSheetInstaller(http, _ => false, 1);
        var platform = new Platform { FailShortcut = true };
        using var session = Create(fixture, sprites, platform);
        await session.ReviewAsync(fixture.Release.Root, null, true);
        Assert.Null(session.Error);
        Assert.True(session.CanInstall);
        Assert.Equal(0, handler.Requests);
        var changes = ObserveInstallation(session);
        await session.InstallAsync(false, true, false);
        Assert.True(session.CoreInstalled, session.Error);
        Assert.True(session.OptionalIncomplete);
        Assert.Equal(SetupStep.CreateShortcut, changes.First().Steps[^1]);
        var failed = Assert.IsType<SetupProgress>(session.Installation);
        Assert.Equal(SetupStep.CreateShortcut, failed.Current);
        Assert.True(failed.ShortcutFailed);
        Assert.DoesNotContain(SetupStep.DownloadSprites, failed.Steps);
        Assert.True(failed.Fraction < 1d);
        Assert.Equal(0, handler.Requests);
        Assert.Equal(1, platform.Closures);
        platform.FailShortcut = false;
        changes.Clear();
        await session.RetryOptionalAsync();
        Assert.False(session.OptionalIncomplete);
        Assert.Null(session.Error);
        Assert.Equal(1, platform.Closures);
        Assert.Equal(0d, changes.First().Fraction);
        Assert.All(changes, progress =>
        {
            Assert.Equal(SetupStep.CreateShortcut, Assert.Single(progress.Steps));
            Assert.Equal(SetupStep.CreateShortcut, progress.Current);
        });
        var retried = Assert.IsType<SetupProgress>(session.Installation);
        Assert.Equal(1d, retried.Fraction);
        Assert.False(retried.ShortcutFailed);
        await session.OpenTrackerAsync();
        Assert.Null(session.Installation);
        Assert.Equal(1, platform.Launches);
    }

    /// <summary>
    /// Requires explicit prerequisite consent before downloading packages or closing any application.
    /// </summary>
    /// <returns>Completion after WebView2 is installed in its planned position with consent.</returns>
    [Fact]
    public async Task MissingPrerequisiteDoesNotInstallWithoutConsent()
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        using var handler = new Sheets();
        using var http = new HttpClient(handler);
        using var sprites = new CustomSpriteSheetInstaller(http, _ => false, 1);
        var platform = new Platform { WebViewAvailable = false };
        using var session = Create(fixture, sprites, platform);
        await session.ReviewAsync(fixture.Release.Root, null, true);
        await session.InstallAsync(false, false, false);
        Assert.False(session.CoreInstalled);
        Assert.Equal(0, platform.PrerequisiteInstalls);
        Assert.Equal(0, platform.Closures);
        Assert.DoesNotContain(fixture.Release.Requests, uri => uri.AbsolutePath.EndsWith(ZipExtension, StringComparison.Ordinal));
        await session.ReviewAsync(fixture.Release.Root, null, true);
        await session.InstallAsync(false, false, true);
        Assert.True(session.CoreInstalled, session.Error);
        Assert.Equal(1, platform.PrerequisiteInstalls);
        var completed = Assert.IsType<SetupProgress>(session.Installation);
        Assert.Equal<SetupStep>([SetupStep.Download, SetupStep.VerifyDownload, SetupStep.PrepareFiles, SetupStep.InstallWebView, SetupStep.CloseApplications, SetupStep.InstallFiles, SetupStep.VerifyInstallation], completed.Steps);
    }

    /// <summary>
    /// Preserves the detected package even if a caller submits a different choice for an existing installation.
    /// </summary>
    /// <param name="included">Whether the existing tracker includes its runtime.</param>
    /// <param name="runtimeAvailable">Whether the matching shared core runtime is installed.</param>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task ExistingInstallationAlwaysRetainsItsPackage(bool included, bool runtimeAvailable)
    {
        using var fixture = new TrackerUpdateTestFixture(included ? ReleaseProtocol.SelfContained : ReleaseProtocol.RuntimeRequired);
        PrepareGame(fixture);
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = Create(fixture, sprites, new Platform { TrackerRuntimeAvailable = runtimeAvailable });
        await session.SelectDestinationAsync(fixture.Release.Root);
        var expected = included ? ReleaseProtocol.SelfContained : ReleaseProtocol.RuntimeRequired;
        Assert.Equal(expected, session.Destination?.InstalledFlavor);
        Assert.Empty(fixture.Release.Requests);
        await session.ReviewAsync(fixture.Release.Root, included ? ReleaseProtocol.RuntimeRequired : ReleaseProtocol.SelfContained, true);
        Assert.Null(session.Error);
        Assert.Equal(expected, session.Review?.Authorization.Request.Flavor);
    }

    /// <summary>
    /// Shows run confirmation only when signed compatibility requires it and never permits installation before consent.
    /// </summary>
    /// <param name="requiresFinishedRun">Whether the release forbids active runs.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunConfirmationIsConditionalAndRequiredBeforePreparation(bool requiresFinishedRun)
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        if (requiresFinishedRun)
            fixture.Release.RequireCompletedRun();

        using var sprites = new CustomSpriteSheetInstaller();
        using var session = Create(fixture, sprites, new Platform());
        await session.ReviewAsync(fixture.Release.Root, null, false);
        Assert.Equal(requiresFinishedRun, session.NeedsRunConfirmation);
        Assert.Equal(!requiresFinishedRun, session.CanInstall);
        Assert.DoesNotContain(fixture.Release.Requests, uri => uri.AbsolutePath.EndsWith(ZipExtension, StringComparison.Ordinal));
        if (requiresFinishedRun)
        {
            Assert.Null(session.Review);
            await session.ReviewAsync(fixture.Release.Root, null, true);
            Assert.Null(session.Error);
            Assert.False(session.NeedsRunConfirmation);
            Assert.True(session.CanInstall);
            Assert.False(session.Review!.Authorization.Request.HasActiveRun);
        }
    }

    /// <summary>
    /// Keeps local folder selection usable while offline, and clears failed network status when returning to choices.
    /// </summary>
    [Fact]
    public async Task FailedReleaseReviewDoesNotLeaveCheckingStatusOnOptions()
    {
        using var fixture = new TrackerUpdateTestFixture { Offline = true };
        using var workspace = new TestWorkspace();
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = Create(fixture, sprites, new Platform());
        var destination = workspace.PathFor(NewInstallation);
        await session.SelectDestinationAsync(destination);
        Assert.Null(session.Error);
        Assert.Null(session.Destination?.InstalledFlavor);
        Assert.False(Directory.Exists(destination));
        await session.ReviewAsync(destination, ReleaseProtocol.SelfContained, false);
        Assert.Equal(UpdaterText.ReleaseDiscoveryNoPubliclyAccessibleIronmonReleaseWasFoundCheckThat, session.Error);
        Assert.DoesNotContain("Checking", session.Status);
        Assert.False(session.NeedsRunConfirmation);
        Assert.False(session.CanInstall);
        Assert.False(Directory.Exists(destination));
        session.ClearReview();
        Assert.Null(session.Error);
        Assert.Null(session.Review);
        Assert.DoesNotContain("Checking", session.Status);
    }

    /// <summary>
    /// Resolves an unrelated nonempty parent locally and reviews only its named child without touching parent files.
    /// </summary>
    [Fact]
    public async Task UnrelatedFolderResolvesToNamedChildBeforeReview()
    {
        using var fixture = new TrackerUpdateTestFixture();
        using var workspace = new TestWorkspace();
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = Create(fixture, sprites, new Platform());
        var destination = workspace.PathFor(NewInstallation);
        Directory.CreateDirectory(destination);
        await File.WriteAllTextAsync(Path.Combine(destination, GameIni), Ini);
        await session.SelectDestinationAsync(destination);
        Assert.Null(session.Error);
        Assert.Equal(Path.Combine(destination, SetupPreparation.InstallationDirectoryName), session.Destination?.Root);
        Assert.Empty(fixture.Release.Requests);
        await session.ReviewAsync(session.Destination!.Root, ReleaseProtocol.SelfContained, false);
        Assert.Null(session.Error);
        Assert.Equal(session.Destination.Root, session.InstallationRoot);
        Assert.Equal(session.Destination.Root, session.Review?.Authorization.Request.InstallationRoot);
        Assert.Equal(InstallationPurpose.InstallGame, session.Review?.Authorization.Purpose);
        Assert.False(Directory.Exists(session.Destination.Root));
        Assert.Equal(Ini, await File.ReadAllTextAsync(Path.Combine(destination, GameIni)));
        Assert.Single(Directory.GetFiles(destination));
    }

    /// <summary>
    /// Refuses a newer engine requirement before creating an installation or downloading any release asset.
    /// </summary>
    [Fact]
    public async Task OldSetupRequestsCurrentInstallerBeforeWritingFiles()
    {
        using var release = new SignedReleaseFixture();
        using var workspace = new TestWorkspace();
        var cache = new MinGitCache(release.Cache, release);
        var policy = new RepositoryPolicy(new Uri(ReleaseProtocol.GameRepository), ReleaseProtocol.GameBranch);
        var game = new CombinedGamePreparation(cache, policy, Path.Combine(release.Cache, Staging));
        var verification = new CombinedGitVerification(cache, policy, Path.Combine(release.Cache, Home));
        var preparation = new SetupPreparation(release.Verifier, new ReleaseDownloadStore(release.Cache, release), SignedReleaseFixture.Runtime(), game, verification);
        var assets = release.Manifest.Assets.Select(asset => asset.Role == ReleaseProtocol.UpdaterRole ? asset with { Name = NewerHelper, Url = ReleaseProtocol.AssetUrl(release.Manifest.IronmonVersion, NewerHelper) } : asset);
        var evidence = release.Sign(release.Manifest with { MinimumEngineVersion = NewerEngine, Assets = [.. assets] }, release.Evidence.Inventories);
        var root = workspace.PathFor(NewInstallation);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => preparation.ReviewAsync(root, evidence));
        Assert.Contains("newer Ironmon Setup", error.Message);
        Assert.False(Directory.Exists(root));
        Assert.Empty(release.Requests);
    }

    /// <summary>
    /// Rejects paths that cannot hold durable private Git evidence without creating their directories.
    /// </summary>
    [Fact]
    public void LongGamePathsAreRejectedBeforeCreatingRecoveryState()
    {
        using var workspace = new TestWorkspace();
        var root = workspace.PathFor(new string('a', 200));
        Assert.Throws<IOException>(() => CombinedGitVerification.EnsureSupportedRoot(root));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>
    /// Checks writer contention before downloading program archives or closing applications.
    /// </summary>
    [Fact]
    public async Task BusyInstallationFailsBeforeProgramDownload()
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        using var handler = new Sheets();
        using var http = new HttpClient(handler);
        using var sprites = new CustomSpriteSheetInstaller(http, _ => false, 1);
        var platform = new Platform();
        using var session = Create(fixture, sprites, platform);
        await session.ReviewAsync(fixture.Release.Root, null, true);
        Assert.Null(session.Error);
        using var lease = InstallationLease.Acquire(fixture.Release.Root);
        await session.InstallAsync(false, false, false);
        Assert.NotNull(session.Error);
        Assert.False(session.CoreInstalled);
        Assert.Equal(0, platform.Closures);
        Assert.DoesNotContain(fixture.Release.Requests, uri => uri.AbsolutePath.EndsWith(ZipExtension, StringComparison.Ordinal));
    }

    /// <summary>
    /// Preserves core success and completed sheets when Setup is cancelled and discarded, then resumes through the tracker's shared service.
    /// </summary>
    /// <returns>Completion after the tracker downloads only the remaining sheet.</returns>
    [Fact]
    public async Task DiscardedSetupLeavesSpriteProgressForTheTracker()
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        using var handler = new Sheets { PauseSecond = true };
        using var http = new HttpClient(handler);
        using var sprites = new CustomSpriteSheetInstaller(http, _ => false, 1);
        using (var session = Create(fixture, sprites, new Platform()))
        {
            await session.ReviewAsync(fixture.Release.Root, null, true);
            Assert.Null(session.Error);
            var install = session.InstallAsync(true, false, false);
            await handler.SecondStarted.Task.WaitAsync(TimeSpan.FromSeconds(30));
            var downloading = session.Installation?.Current;
            session.Cancel();
            await install.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(session.CoreInstalled, session.Error);
            Assert.True(session.OptionalIncomplete);
            Assert.Equal(SetupStep.DownloadSprites, downloading);
            var cancelled = Assert.IsType<SetupProgress>(session.Installation);
            Assert.Equal(SetupStep.DownloadSprites, cancelled.Steps[^1]);
            Assert.DoesNotContain(SetupStep.CreateShortcut, cancelled.Steps);
            Assert.True(cancelled.Fraction < 1d);
            Assert.Null(UpdateTransaction.ReadActiveId(fixture.Release.Root));
        }

        handler.PauseSecond = false;
        using var trackerSprites = new CustomSpriteSheetInstaller(http, _ => false, 1);
        var plan = trackerSprites.CreatePlan(fixture.Release.Root);
        Assert.Equal(1, plan.ExistingSheetCount);
        var result = await trackerSprites.InstallAsync(plan);
        Assert.Equal(1, result.DownloadedSheetCount);
        Assert.Equal(1, result.UnchangedSheetCount);
        Assert.Equal(0, result.FailedSheetCount);
    }

    /// <summary>
    /// Reviews the explicitly selected older release without substituting the newer automatic target.
    /// </summary>
    [Fact]
    public async Task ExplicitVersionControlsReviewAndChangingItDiscardsConsent()
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        using var versions = await SetupReleaseCatalogFixture.CreateAsync(fixture.Release);
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = Create(fixture, sprites, new Platform { TrackerRuntimeAvailable = false }, versions);
        Assert.Null(session.SelectedReleaseVersion);
        Assert.False(session.CanSelectRuntimeRequired);
        await session.LoadReleaseChoicesAsync();
        Assert.Null(session.Error);
        session.SelectReleaseVersion(SignedReleaseFixture.VersionB);
        Assert.True(session.CanSelectRuntimeRequired);
        await session.ReviewAsync(fixture.Release.Root, null, true);
        Assert.Null(session.Error);
        Assert.Equal(SignedReleaseFixture.VersionB, session.Review!.Manifest.IronmonVersion);
        Assert.Equal(ReleaseProtocol.RuntimeRequired, session.Review.Authorization.Request.Flavor);
        Assert.DoesNotContain(versions.Requests, uri => uri.AbsoluteUri == ReleaseProtocol.LatestReleaseUrl);
        session.SelectReleaseVersion(null);
        Assert.Null(session.Review);
        Assert.False(session.CanInstall);
        Assert.Null(session.SelectedReleaseVersion);
        Assert.False(session.CanSelectRuntimeRequired);
        Assert.Throws<InvalidOperationException>(() => session.SelectReleaseVersion(SetupReleaseCatalogFixture.LegacyVersion));
    }

    /// <summary>
    /// Shows the channel of the chosen version without fetching metadata when the selection changes.
    /// </summary>
    /// <returns>Completion after the local catalog and selection checks.</returns>
    [Fact]
    public async Task ExplicitSelectionShowsOnlyTheChosenTestRelease()
    {
        using var fixture = new TrackerUpdateTestFixture();
        using var versions = await SetupReleaseCatalogFixture.CreateAsync(fixture.Release);
        versions.HistoricalReleaseIsTest = true;
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = Create(fixture, sprites, new Platform(), versions);
        await session.LoadReleaseChoicesAsync();
        Assert.Null(session.Error);
        Assert.False(session.IsTestRelease);
        versions.Requests.Clear();
        session.SelectReleaseVersion(SignedReleaseFixture.VersionB);
        Assert.True(session.IsTestRelease);
        session.SelectReleaseVersion(SignedReleaseFixture.VersionC);
        Assert.False(session.IsTestRelease);
        session.SelectReleaseVersion(SignedReleaseFixture.VersionB);
        session.SelectReleaseVersion(null);
        Assert.False(session.IsTestRelease);
        Assert.Empty(versions.Requests);
    }

    /// <summary>
    /// Checks the selected release's exact runtime before changing the installation or installing WebView2.
    /// </summary>
    [Fact]
    public async Task ExplicitRuntimeMismatchBlocksSetupBeforePrerequisiteInstallation()
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        using var versions = await SetupReleaseCatalogFixture.CreateAsync(fixture.Release);
        using var sprites = new CustomSpriteSheetInstaller();
        var platform = new Platform { WebViewAvailable = false };
        var runtime = new TrackerRuntimeCompatibility(_ => [new Version(11, 0, 0)]);
        using var session = Create(fixture, sprites, platform, versions, runtime);
        await session.LoadReleaseChoicesAsync();
        session.SelectReleaseVersion(SignedReleaseFixture.VersionB);
        await session.ReviewAsync(fixture.Release.Root, null, true);
        Assert.True(session.CanInstall, session.Error);
        var before = await InstallationFileSnapshot.ReadAsync(fixture.Release.Root);
        await session.InstallAsync(false, false, true);
        Assert.Contains("https://dotnet.microsoft.com/download/dotnet/10.0", session.Error, StringComparison.Ordinal);
        Assert.False(session.CoreInstalled);
        Assert.Equal(0, platform.PrerequisiteInstalls);
        Assert.Equal(0, platform.Closures);
        Assert.Equal(before, await InstallationFileSnapshot.ReadAsync(fixture.Release.Root));
        Assert.Null(UpdateTransaction.ReadActiveId(fixture.Release.Root));
    }

    /// <summary>
    /// Marks a previously listed version disabled when its game disappears before review.
    /// </summary>
    [Fact]
    public async Task GameLossBeforeReviewDisablesTheSelectedVersion()
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        using var versions = await SetupReleaseCatalogFixture.CreateAsync(fixture.Release);
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = Create(fixture, sprites, new Platform(), versions);
        await session.LoadReleaseChoicesAsync();
        session.SelectReleaseVersion(SignedReleaseFixture.VersionB);
        versions.GameAvailable = false;
        await session.ReviewAsync(fixture.Release.Root, null, true);
        Assert.Null(session.Review);
        Assert.Equal(UpdaterText.SetupVersionsGameUnavailable, session.Error);
        Assert.False(session.ReleaseChoices.Single(choice => choice.Version == SignedReleaseFixture.VersionB).CanInstall);
        Assert.False(session.CanReviewReleaseSelection);
        Assert.Empty(versions.Downloads);
    }

    /// <summary>
    /// Reads the current channel from each verified tracker target without a catalog or latest-release request.
    /// </summary>
    /// <returns>Completion after reviewing the same signed target before and after its promotion.</returns>
    [Fact]
    public async Task StandaloneReviewReadsTheCurrentChannelFromTheExactTag()
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        var root = fixture.Release.Root;
        var target = new StandaloneUpdateTarget(root, SignedReleaseFixture.VersionB, TransactionStorage.Hash(fixture.Release.Evidence.Manifest));
        using var versions = await SetupReleaseCatalogFixture.CreateAsync(fixture.Release);
        versions.HistoricalReleaseIsTest = true;
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = Create(fixture, sprites, new Platform(), versions);
        session.BindUpdateTarget(target);
        Assert.False(session.IsTestRelease);
        await session.ReviewAsync(root, null, true);
        Assert.Null(session.Error);
        Assert.True(session.IsTestRelease);
        Assert.Single(versions.Requests, uri => uri.AbsoluteUri == ReleaseProtocol.ReleaseTagUrl + target.Version);
        versions.HistoricalReleaseIsTest = false;
        await session.ReviewAsync(root, null, true);
        Assert.Null(session.Error);
        Assert.False(session.IsTestRelease);
        Assert.DoesNotContain(versions.Requests, uri => uri.AbsoluteUri == ReleaseProtocol.ReleaseListUrl || uri.AbsoluteUri == ReleaseProtocol.LatestReleaseUrl);
    }

    /// <summary>
    /// Rejects a mutable release replacement before reviewing the standalone tracker's pinned selection.
    /// </summary>
    [Fact]
    public async Task StandaloneLaunchRejectsChangedReleaseAndCannotSelectAnotherVersion()
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        using var versions = await SetupReleaseCatalogFixture.CreateAsync(fixture.Release);
        versions.HistoricalReleaseIsTest = true;
        using var sprites = new CustomSpriteSheetInstaller();
        using var session = Create(fixture, sprites, new Platform(), versions);
        var root = fixture.Release.Root;
        var before = await InstallationFileSnapshot.ReadAsync(root);
        var target = new StandaloneUpdateTarget(root, SignedReleaseFixture.VersionB, new string('0', 64));
        session.BindUpdateTarget(target);
        session.SelectReleaseVersion(null);
        Assert.Equal(SignedReleaseFixture.VersionB, session.SelectedReleaseVersion);

        await session.ReviewAsync(root, null, true);
        Assert.Equal(UpdaterText.SetupVersionsReleaseChanged, session.Error);
        Assert.False(session.IsTestRelease);
        Assert.Null(session.Review);
        Assert.Equal(before, await InstallationFileSnapshot.ReadAsync(root));
    }

    /// <summary>
    /// Rechecks selected availability before prerequisites, payload staging or application shutdown can begin.
    /// </summary>
    [Fact]
    public async Task GameLossAfterReviewStopsBeforeAnyInstallationSideEffect()
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        using var versions = await SetupReleaseCatalogFixture.CreateAsync(fixture.Release);
        using var sprites = new CustomSpriteSheetInstaller();
        var platform = new Platform { WebViewAvailable = false };
        using var session = Create(fixture, sprites, platform, versions);
        await session.LoadReleaseChoicesAsync();
        session.SelectReleaseVersion(SignedReleaseFixture.VersionB);
        await session.ReviewAsync(fixture.Release.Root, null, true);
        Assert.Null(session.Error);
        var downloads = versions.Downloads.Count;
        versions.GameAvailable = false;
        await session.InstallAsync(false, false, true);
        Assert.Equal(UpdaterText.SetupVersionsGameUnavailable, session.Error);
        Assert.False(session.CoreInstalled);
        Assert.Equal(0, platform.PrerequisiteInstalls);
        Assert.Equal(0, platform.Closures);
        Assert.Equal(downloads, versions.Downloads.Count);
        Assert.Null(UpdateTransaction.ReadActiveId(fixture.Release.Root));
    }

    /// <summary>
    /// Rejects newly signed but different release bytes after review before installing any prerequisite.
    /// </summary>
    [Fact]
    public async Task ChangedReleaseAfterReviewRequiresFreshConsent()
    {
        using var fixture = new TrackerUpdateTestFixture();
        PrepareGame(fixture);
        using var versions = await SetupReleaseCatalogFixture.CreateAsync(fixture.Release);
        using var sprites = new CustomSpriteSheetInstaller();
        var platform = new Platform { WebViewAvailable = false };
        using var session = Create(fixture, sprites, platform, versions);
        await session.LoadReleaseChoicesAsync();
        session.SelectReleaseVersion(SignedReleaseFixture.VersionB);
        await session.ReviewAsync(fixture.Release.Root, null, true);
        Assert.Null(session.Error);
        versions.ReplaceManifest(session.Review!.Manifest with { ReleaseSequence = session.Review.Manifest.ReleaseSequence + 1 });
        await session.InstallAsync(false, false, true);
        Assert.Equal(UpdaterText.SetupVersionsReleaseChanged, session.Error);
        Assert.Equal(0, platform.PrerequisiteInstalls);
        Assert.Equal(0, platform.Closures);
    }

    /// <summary>
    /// Captures the plan and progress at each notification before the next measurement changes them.
    /// </summary>
    /// <param name="session">The session about to start installation.</param>
    /// <returns>Ordered snapshots with no steps or measurements when the plan is missing.</returns>
    private static ConcurrentQueue<(SetupStep[] Steps, SetupStep? Current, double? Fraction, bool Committed)> ObserveInstallation(SetupSession session)
    {
        var changes = new ConcurrentQueue<(SetupStep[], SetupStep?, double?, bool)>();
        session.Changed += () =>
        {
            var progress = session.Installation;
            changes.Enqueue((progress is null ? [] : [.. progress.Steps], progress?.Current, progress?.Fraction, session.CoreInstalled));
        };
        return changes;
    }

    /// <summary>
    /// Composes the real session with fixture-only runtime and process boundaries.
    /// </summary>
    /// <param name="fixture">The signed release and discovery fixture.</param>
    /// <param name="sprites">The shared real sprite service.</param>
    /// <param name="platform">The recorded platform effects.</param>
    /// <param name="versions">The optional genuine historical-release and availability fixture.</param>
    /// <param name="runtime">The optional framework availability for this machine.</param>
    /// <returns>The production Setup session.</returns>
    private static SetupSession Create(TrackerUpdateTestFixture fixture, CustomSpriteSheetInstaller sprites, Platform platform, SetupReleaseCatalogFixture? versions = null, TrackerRuntimeCompatibility? runtime = null)
    {
        var release = fixture.Release;
        var downloads = new ReleaseDownloadStore(release.Cache, versions is null ? fixture : versions);
        var cache = new MinGitCache(Path.Combine(release.Cache, GitDirectory), fixture);
        var policy = new RepositoryPolicy(new Uri(ReleaseProtocol.GameRepository), ReleaseProtocol.GameBranch);
        var game = new CombinedGamePreparation(cache, policy, Path.Combine(release.Cache, Staging));
        var verification = new CombinedGitVerification(cache, policy, Path.Combine(release.Cache, Home));
        runtime ??= SignedReleaseFixture.Runtime();
        var preparation = new SetupPreparation(release.Verifier, downloads, runtime, game, verification, _ => fixture.ObservedVersion);
        return new SetupSession(versions?.Discovery ?? fixture.Discovery, preparation, (_, progress) => new UpdateTransaction(new SignedIronmonAuthority(release.Verifier, runtime, verification), _ => Task.CompletedTask, progress), sprites, platform, downloads, releaseCatalog: versions?.Catalog);
    }

    /// <summary>
    /// Supplies ordinary detection metadata and two optional sprite entries in the disposable game only.
    /// </summary>
    /// <param name="fixture">The owned release fixture.</param>
    private static void PrepareGame(TrackerUpdateTestFixture fixture)
    {
        fixture.Release.Write(GameExe, [77, 90, 0, 0]);
        fixture.Release.Write(GameIni, System.Text.Encoding.UTF8.GetBytes(Ini));
        fixture.Release.Write(GitHead, System.Text.Encoding.UTF8.GetBytes(SignedReleaseFixture.Commit));
        fixture.Release.Write(CustomManifest, System.Text.Encoding.UTF8.GetBytes(CustomEntries));
        fixture.Release.Write(BaseManifest, []);
    }

    /// <summary>
    /// Records explicit platform actions without closing or launching any user application.
    /// </summary>
    private sealed class Platform : ISetupPlatform
    {
        /// <summary>
        /// Gets or sets the matching x64 core runtime observation independently of WebView2.
        /// </summary>
        public bool TrackerRuntimeAvailable { get; set; } = true;

        /// <summary>
        /// Gets or sets the isolated runtime observation.
        /// </summary>
        public bool WebViewAvailable { get; set; } = true;

        /// <summary>
        /// Gets or sets an isolated cancellable process wait.
        /// </summary>
        internal Func<CancellationToken, Task>? CloseAction { get; set; }

        /// <summary>
        /// Gets or sets whether the shortcut action fails.
        /// </summary>
        internal bool FailShortcut { get; set; }

        /// <summary>
        /// Gets the recorded game and tracker closure count.
        /// </summary>
        internal int Closures { get; private set; }

        /// <summary>
        /// Gets the recorded prerequisite installation count.
        /// </summary>
        internal int PrerequisiteInstalls { get; private set; }

        /// <summary>
        /// Gets the recorded tracker launch count.
        /// </summary>
        internal int Launches { get; private set; }

        /// <summary>
        /// Accepts the fixture's supported Windows platform.
        /// </summary>
        public void EnsureSupported() { }

        /// <summary>
        /// Records the consented prerequisite installation and changes the independent detection result.
        /// </summary>
        /// <param name="cancellationToken">The operation token.</param>
        /// <returns>The completed fixture action.</returns>
        public Task InstallWebViewAsync(CancellationToken cancellationToken)
        {
            PrerequisiteInstalls++;
            WebViewAvailable = true;
            return Task.CompletedTask;
        }

        /// <summary>
        /// Records closure without operating any native process.
        /// </summary>
        /// <param name="root">The disposable installation.</param>
        /// <param name="cancellationToken">The operation token.</param>
        /// <returns>The completed fixture action.</returns>
        public Task CloseInstallationAsync(string root, CancellationToken cancellationToken)
        {
            Closures++;
            return CloseAction?.Invoke(cancellationToken) ?? Task.CompletedTask;
        }

        /// <summary>
        /// Simulates a separate optional shortcut failure.
        /// </summary>
        /// <param name="root">The disposable installation.</param>
        public void CreateShortcut(string root)
        {
            if (FailShortcut)
                throw new IOException("A different shortcut already exists.");
        }

        /// <summary>
        /// Records a launch after core success.
        /// </summary>
        /// <param name="root">The installed fixture root.</param>
        public void OpenTracker(string root)
            => Launches++;
    }

    /// <summary>
    /// Supplies deterministic conditional PNG responses and a cancellable second-sheet boundary.
    /// </summary>
    private sealed class Sheets : HttpMessageHandler
    {
        /// <summary>
        /// Gets or sets whether the second sheet remains pending until cancellation.
        /// </summary>
        internal bool PauseSecond { get; set; }

        /// <summary>
        /// Gets the second download boundary signal.
        /// </summary>
        internal TaskCompletionSource SecondStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// Gets the total request count.
        /// </summary>
        internal int Requests { get; private set; }

        /// <summary>
        /// Responds using the same conditional HTTP semantics consumed by the production sprite service.
        /// </summary>
        /// <param name="request">The outgoing request.</param>
        /// <param name="cancellationToken">The request token.</param>
        /// <returns>The controlled sprite response.</returns>
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            if (PauseSecond && !request.RequestUri!.AbsolutePath.EndsWith(FirstSheet, StringComparison.Ordinal))
            {
                SecondStarted.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            var response = request.Headers.IfNoneMatch.Count > 0 ? new HttpResponseMessage(HttpStatusCode.NotModified) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([137, 80, 78, 71, 13, 10, 26, 10, 0]) };
            response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(Tag);
            return response;
        }
    }
}
