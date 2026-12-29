using Ironmon.Updater.Infrastructure;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;

namespace Ironmon.Tracker.App.Tests.Settings;

/// <summary>
/// Exercises explicit Play requests, installation readiness, process identity, and cancellation without opening a player game.
/// </summary>
[Collection(nameof(SpriteSettingsCollection))]
public sealed class TrackerGameLauncherTests
{
    private const string GameExecutable = "InfiniteFusion2.exe";
    private const string PerformanceExecutable = "InfiniteFusion2-performance.exe";
    private const string SystemCommandExecutable = "cmd.exe";
    private const string TestDirectory = "IronmonGameLauncherTests";
    private const string LocateBoundary = "locate";
    private const string ProbeBoundary = "probe";
    private const string InspectBoundary = "inspect";
    private const string LaunchBoundary = "launch";
    private const string TrackerLaunchVariable = "IRONMON_TRACKER_LAUNCH";
    private const string TrackerLaunchValue = "1";

    /// <summary>
    /// Verifies automatic reset remains enabled by default and changes can be read back.
    /// </summary>
    [Fact]
    public void AutomaticResetRemainsEnabledByDefault()
    {
        FieldInfo implementation = typeof(Preferences).GetFields(BindingFlags.Static | BindingFlags.NonPublic)
            .Single(field => typeof(IPreferences).IsAssignableFrom(field.FieldType));
        object? original = implementation.GetValue(null);
        implementation.SetValue(null, new StartupPreferences());
        try
        {
            Assert.True(TrackerStartupSettings.AutomaticReset);
            TrackerStartupSettings.AutomaticReset = false;
            Assert.False(TrackerStartupSettings.AutomaticReset);
        }
        finally
        {
            implementation.SetValue(null, original);
        }
    }

    /// <summary>
    /// Verifies concurrent Play requests share one launch and mark only the child process for tracker startup.
    /// </summary>
    /// <returns>A task representing concurrent startup and launch-configuration assertions.</returns>
    [Fact]
    public async Task ConcurrentPlayRequestsLaunchOneChildWithTheInstalledGameDirectory()
    {
        string root = Path.Combine(Path.GetTempPath(), TestDirectory, Guid.NewGuid().ToString());
        string? inherited = Environment.GetEnvironmentVariable(TrackerLaunchVariable);
        TaskCompletionSource<GameCompatibilityResult> inspection = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int launches = 0;
        ProcessStartInfo? start = null;
        TrackerGameLauncher launcher = new(() => root, _ => false, (path, _) =>
        {
            Interlocked.Increment(ref launches);
            start = TrackerGameLauncher.CreateStartInfo(path);
        }, () => inspection.Task);

        Assert.Equal(root, launcher.GameRoot);
        Assert.Equal(0, launches);
        Task<string?>[] requests = [.. Enumerable.Range(0, 10).Select(_ => launcher.StartAsync())];
        Assert.All(requests, request => Assert.Same(requests[0], request));
        inspection.SetResult(new(true, string.Empty));
        string?[] results = await Task.WhenAll(requests);
        Assert.All(results, Assert.Null);
        Assert.Equal(1, launches);
        Assert.NotNull(start);
        Assert.Equal(Path.Combine(root, GameExecutable), start.FileName);
        Assert.Equal(root, start.WorkingDirectory);
        Assert.False(start.UseShellExecute);
        Assert.Equal(TrackerLaunchValue, start.Environment[TrackerLaunchVariable]);
        Assert.Equal(inherited, Environment.GetEnvironmentVariable(TrackerLaunchVariable));
        Assert.Empty(start.ArgumentList);
    }

    /// <summary>
    /// Verifies a failed check raises a single alert and a later explicit retry rechecks the installation.
    /// </summary>
    /// <returns>Completion after retrying and reusing a running game.</returns>
    [Fact]
    public async Task ExplicitRetryClearsFailureAndReusesRunningGame()
    {
        int checks = 0;
        int alerts = 0;
        int launches = 0;
        TrackerGameLauncher launcher = new(() => TestDirectory, _ => launches > 0, (_, _) => launches++, () => Task.FromResult(new GameCompatibilityResult(++checks > 1, string.Empty)));
        launcher.LaunchFailed += () => alerts++;
        Assert.Equal(TrackerGameLauncher.InstallationNotReadyKey, await launcher.StartAsync());
        Assert.True(launcher.Failed);
        Assert.Equal(1, alerts);
        Assert.Equal(0, launches);
        Assert.Null(await launcher.StartAsync());
        Assert.False(launcher.Failed);
        Assert.Null(await launcher.StartAsync());
        Assert.Equal(1, alerts);
        Assert.Equal(2, checks);
        Assert.Equal(1, launches);
    }

    /// <summary>
    /// Verifies a broken installation cannot bind cached saves or crash tracker startup.
    /// </summary>
    /// <returns>Completion after reporting a recoverable launch failure.</returns>
    [Fact]
    public async Task InvalidInstallationDoesNotExposeACacheRoot()
    {
        TrackerGameLauncher launcher = new(() => throw new InvalidDataException(), _ => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException(), () => throw new InvalidOperationException());
        Assert.Null(launcher.GameRoot);
        Assert.False(launcher.Failed);
        Assert.Equal(TrackerGameLauncher.FailedKey, await launcher.StartAsync());
        Assert.True(launcher.Failed);
    }

    /// <summary>
    /// Verifies an already running game remains untouched without waiting for installation inspection.
    /// </summary>
    /// <returns>A task representing the already-running game startup assertions.</returns>
    [Fact]
    public async Task ExistingGameSkipsInspectionAndLaunch()
    {
        TrackerGameLauncher launcher = new(() => TestDirectory, _ => true, (_, _) => throw new InvalidOperationException(), () => throw new InvalidOperationException());
        Assert.Null(await launcher.StartAsync());
    }

    /// <summary>
    /// Verifies a manually opened game during compatibility checking prevents a second launch.
    /// </summary>
    /// <returns>A task representing the concurrent game-start and inspection assertions.</returns>
    [Fact]
    public async Task GameOpenedWhileInspectionRunsIsNotStartedAgain()
    {
        TaskCompletionSource<GameCompatibilityResult> inspection = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool running = false;
        TrackerGameLauncher launcher = new(() => TestDirectory, _ => running, (_, _) => throw new InvalidOperationException(), () =>
        {
            entered.SetResult();
            return inspection.Task;
        });

        Task<string?> startup = launcher.StartAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(startup.IsCompleted);
        running = true;
        inspection.SetResult(new(true, string.Empty));
        Assert.Null(await startup);
    }

    /// <summary>
    /// Verifies pending recovery or unsupported installed files prevent game startup on Play.
    /// </summary>
    /// <returns>A task representing incompatible-installation startup assertions.</returns>
    [Fact]
    public async Task InstallationRequiringRecoveryOrUpdateDoesNotLaunch()
    {
        TrackerGameLauncher launcher = new(() => TestDirectory, _ => false, (_, _) => throw new InvalidOperationException(), () => Task.FromResult(new GameCompatibilityResult(false, string.Empty)));
        Assert.Equal(TrackerGameLauncher.InstallationNotReadyKey, await launcher.StartAsync());
    }

    /// <summary>
    /// Verifies expected installation, access, verification, and process failures become a recoverable startup message.
    /// </summary>
    /// <param name="boundary">The failing startup boundary.</param>
    /// <returns>A task representing startup-error handling assertions.</returns>
    [Theory]
    [InlineData(LocateBoundary)]
    [InlineData(ProbeBoundary)]
    [InlineData(InspectBoundary)]
    [InlineData(LaunchBoundary)]
    public async Task StartupFailuresLeaveTheTrackerUsable(string boundary)
    {
        string locate() => boundary == LocateBoundary ? throw new DirectoryNotFoundException() : TestDirectory;
        bool probe(string _) => boundary == ProbeBoundary ? throw new Win32Exception() : false;
        void launch(string _1, CancellationToken _2)
        {
            if (boundary == LaunchBoundary)
                throw new Win32Exception();
        }

        Task<GameCompatibilityResult> inspect() => boundary == InspectBoundary ? Task.FromException<GameCompatibilityResult>(new IOException()) : Task.FromResult(new GameCompatibilityResult(true, string.Empty));
        TrackerGameLauncher launcher = new(locate, probe, launch, inspect);
        Assert.Equal(TrackerGameLauncher.FailedKey, await launcher.StartAsync());
    }

    /// <summary>
    /// Verifies closing the tracker during inspection never opens the game later.
    /// </summary>
    /// <param name="closeWindow">Whether cancellation comes from the window or the request token.</param>
    /// <returns>A task representing cancellation and late-inspection assertions.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClosingTrackerCancelsPendingGameStartup(bool closeWindow)
    {
        TaskCompletionSource<GameCompatibilityResult> inspection = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource cancellation = new();
        TrackerGameLauncher launcher = new(() => TestDirectory, _ => false, (_, _) => throw new InvalidOperationException(), () =>
        {
            entered.SetResult();
            return inspection.Task;
        });

        Task<string?> startup = launcher.StartAsync(cancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (closeWindow)
        {
            launcher.CancelPending();
        }
        else
        {
            cancellation.Cancel();
        }

        Assert.Null(await startup.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(launcher.Failed);
        inspection.SetResult(new(true, string.Empty));
    }

    /// <summary>
    /// Verifies real Windows process matching distinguishes both executable variants and unrelated installations.
    /// </summary>
    /// <param name="executable">The game executable variant to simulate with an owned inert process.</param>
    /// <returns>A task representing executable-identity assertions and owned-process cleanup.</returns>
    [Theory]
    [InlineData(GameExecutable)]
    [InlineData(PerformanceExecutable)]
    public async Task RunningGameDetectionUsesTheExactInstallation(string executable)
    {
        string root = Path.Combine(Path.GetTempPath(), TestDirectory, Guid.NewGuid().ToString());
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, executable);
        File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), SystemCommandExecutable), path);
        ProcessStartInfo start = new(path) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = root };
        using Process process = Process.Start(start)!;
        try
        {
            Assert.True(TrackerGameLauncher.IsGameRunning(root));
            Assert.False(TrackerGameLauncher.IsGameRunning(Path.Combine(root, TestDirectory)));
        }
        finally
        {
            process.StandardInput.Close();
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                await process.WaitForExitAsync();
            }

            process.Dispose();
            await DeleteOwnedFixtureAsync(root);
        }
    }

    /// <summary>
    /// Removes only this test's temporary installation after Windows releases its exited executable mapping.
    /// </summary>
    /// <param name="root">The fixture directory created by this test.</param>
    /// <returns>A task representing removal of the owned fixture after Windows releases its executable.</returns>
    private static async Task DeleteOwnedFixtureAsync(string root)
    {
        string parent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), TestDirectory));
        string target = Path.GetFullPath(root);
        if (!string.Equals(Path.GetDirectoryName(target), parent, StringComparison.OrdinalIgnoreCase) || !Guid.TryParse(Path.GetFileName(target), out _))
            throw new InvalidOperationException("The cleanup target is not an owned game-launch fixture.");

        for (int attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Delete(target, true);
                return;
            }
            catch (Exception error) when (attempt < 19 && error is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50));
            }
        }
    }

    /// <summary>
    /// Keeps startup preference tests independent of the player's desktop preferences.
    /// </summary>
    internal sealed class StartupPreferences : IPreferences
    {
        private readonly Dictionary<string, object?> _values = [];

        /// <summary>
        /// Checks whether the isolated preference exists.
        /// </summary>
        /// <param name="key">The preference key.</param>
        /// <param name="sharedName">The unused shared group.</param>
        /// <returns>Whether the value has been stored.</returns>
        public bool ContainsKey(string key, string? sharedName = null)
            => _values.ContainsKey(key);

        /// <summary>
        /// Removes one isolated preference.
        /// </summary>
        /// <param name="key">The preference key.</param>
        /// <param name="sharedName">The unused shared group.</param>
        public void Remove(string key, string? sharedName = null)
            => _values.Remove(key);

        /// <summary>
        /// Clears the isolated preference store.
        /// </summary>
        /// <param name="sharedName">The unused shared group.</param>
        public void Clear(string? sharedName = null)
            => _values.Clear();

        /// <summary>
        /// Stores the requested preference without accessing desktop settings.
        /// </summary>
        /// <typeparam name="T">The preference value type.</typeparam>
        /// <param name="key">The preference key.</param>
        /// <param name="value">The requested value.</param>
        /// <param name="sharedName">The unused shared group.</param>
        public void Set<T>(string key, T value, string? sharedName = null)
            => _values[key] = value;

        /// <summary>
        /// Reads the saved preference or its normal application default.
        /// </summary>
        /// <typeparam name="T">The preference value type.</typeparam>
        /// <param name="key">The preference key.</param>
        /// <param name="defaultValue">The normal application default.</param>
        /// <param name="sharedName">The unused shared group.</param>
        /// <returns>The stored value, or <paramref name="defaultValue"/> when the key is absent.</returns>
        public T Get<T>(string key, T defaultValue, string? sharedName = null)
            => _values.TryGetValue(key, out object? value) ? (T)value! : defaultValue;
    }
}
