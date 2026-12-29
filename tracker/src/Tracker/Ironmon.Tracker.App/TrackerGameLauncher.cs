using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Ironmon.Updater.Infrastructure;

namespace Ironmon.Tracker.App;

/// <summary>
/// Starts the selected installation's game on Play when it is not already running.
/// </summary>
public sealed class TrackerGameLauncher
{
    internal const string ErrorTitleKey = "Startup.GameLaunch.ErrorTitle";
    internal const string CloseKey = "Startup.GameLaunch.Close";
    internal const string FailedKey = "Startup.GameLaunch.Failed";
    internal const string InstallationNotReadyKey = "Startup.GameLaunch.InstallationNotReady";
    internal const string TrackerLaunchVariable = "IRONMON_TRACKER_LAUNCH";
    internal const string TrackerLaunchValue = "1";
    private const string GameExecutable = "InfiniteFusion2.exe";
    private const string MutexPrefix = "Local\\Ironmon.Tracker.GameLaunch.";
    private static readonly TimeSpan _launchLockTimeout = TimeSpan.FromSeconds(5);
    private readonly Lock _gate = new();
    private readonly Func<string> _findRoot;
    private readonly Func<string, bool> _isRunning;
    private readonly Action<string, CancellationToken> _launch;
    private readonly Func<Task<GameCompatibilityResult>> _inspect;
    private Task<string?>? _startup;
    private CancellationTokenSource? _pending;
    private volatile string? _failureKey;

    /// <summary>
    /// Connects game startup to the existing read-only installation check.
    /// </summary>
    /// <param name="compatibility">The startup installation check already shared with the updater.</param>
    public TrackerGameLauncher(TrackerInstallationCompatibility compatibility) : this(FindGameRoot, IsGameRunning, LaunchGame, () => compatibility.InspectForLaunchAsync())
    {
        ArgumentNullException.ThrowIfNull(compatibility);
    }

    /// <summary>
    /// Initializes game startup with independently supplied installation and process operations.
    /// </summary>
    /// <param name="findRoot">Locates the installation belonging to this tracker.</param>
    /// <param name="isRunning">Checks for an existing game in that installation.</param>
    /// <param name="launch">Starts the game after a final process check.</param>
    /// <param name="inspect">Reuses the startup compatibility inspection.</param>
    internal TrackerGameLauncher(Func<string> findRoot, Func<string, bool> isRunning, Action<string, CancellationToken> launch, Func<Task<GameCompatibilityResult>> inspect)
    {
        _findRoot = findRoot;
        _isRunning = isRunning;
        _launch = launch;
        _inspect = inspect;
        GameRoot = TryFindGameRoot();
    }

    /// <summary>
    /// Gets the local installation identity for save previews, or null if the installation cannot be located.
    /// </summary>
    internal string? GameRoot { get; }

    /// <summary>
    /// Notifies the tracker and native window once for each failed Play attempt.
    /// </summary>
    internal event Action? LaunchFailed;

    /// <summary>
    /// Gets whether the most recent attempt to launch the game failed.
    /// </summary>
    internal bool Failed => FailureKey is not null;

    /// <summary>
    /// Gets the localized error key for the most recent attempt, if unsuccessful.
    /// </summary>
    internal string? FailureKey => _failureKey;

    /// <summary>
    /// Shares a pending Play request and permits an explicit retry after the previous attempt finishes.
    /// </summary>
    /// <param name="cancellationToken">Cancels startup when the tracker closes.</param>
    /// <returns>A task containing a localized error key, or null when the game is already running, launch succeeds, or startup is canceled.</returns>
    public Task<string?> StartAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_startup is { IsCompleted: false })
                return _startup;

            _failureKey = null;
            CancellationTokenSource pending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _pending = pending;
            _startup = Task.Run(() => RunAttemptAsync(pending));
            return _startup;
        }
    }

    /// <summary>
    /// Cancels pending verification on window close without closing any game process.
    /// </summary>
    internal void CancelPending()
    {
        lock (_gate)
            _pending?.Cancel();
    }

    /// <summary>
    /// Reports one attempt's result and releases its cancellation registration.
    /// </summary>
    /// <param name="pending">The cancellation source owned by this attempt.</param>
    /// <returns>The launch error resource key, or null after success or cancellation.</returns>
    private async Task<string?> RunAttemptAsync(CancellationTokenSource pending)
    {
        try
        {
            string? errorKey = await LaunchAsync(pending.Token).ConfigureAwait(false);
            if (pending.IsCancellationRequested)
                return null;

            if (errorKey is not null)
            {
                _failureKey = errorKey;
                LaunchFailed?.Invoke();
            }

            return errorKey;
        }
        finally
        {
            lock (_gate)
                _pending = null;

            pending.Dispose();
        }
    }

    /// <summary>
    /// Detects both normal and performance game executables belonging to this exact installation.
    /// </summary>
    /// <param name="root">The selected game installation.</param>
    /// <returns>True when its game is already running.</returns>
    internal static bool IsGameRunning(string root)
    {
        foreach (string executable in GameInstallationLocator.SupportedExecutables)
        {
            string expected = Path.GetFullPath(Path.Combine(root, executable));
            Process[] processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable));
            try
            {
                foreach (Process process in processes)
                {
                    try
                    {
                        if (!process.HasExited && UpdateProcessIdentity.Capture(process).ExecutablePath.Equals(expected, StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                    catch (InvalidOperationException) when (process.HasExited)
                    {
                    }
                }
            }
            finally
            {
                foreach (Process process in processes)
                    process.Dispose();
            }
        }

        return false;
    }

    /// <summary>
    /// Selects the Ironmon startup scene only for this direct child of the tracker.
    /// </summary>
    /// <param name="root">The verified game installation.</param>
    /// <returns>The fixed game launch configuration without shell commands or arguments.</returns>
    internal static ProcessStartInfo CreateStartInfo(string root)
    {
        return new(Path.Combine(root, GameExecutable))
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            Environment = { [TrackerLaunchVariable] = TrackerLaunchValue }
        };
    }

    /// <summary>
    /// Starts the installed game and rechecks for a game opened during installation verification.
    /// </summary>
    /// <param name="cancellationToken">Cancels the pending startup attempt.</param>
    /// <returns>A task containing a localized error key, or null when launch succeeds, the game is already running, or startup is canceled.</returns>
    private async Task<string?> LaunchAsync(CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            string root = _findRoot();
            if (_isRunning(root))
                return null;

            GameCompatibilityResult compatibility = await _inspect().WaitAsync(cancellationToken).ConfigureAwait(false);
            if (!compatibility.Compatible)
                return InstallationNotReadyKey;

            cancellationToken.ThrowIfCancellationRequested();
            if (!_isRunning(root))
                _launch(root, cancellationToken);

            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception error) when (IsLaunchError(error))
        {
            return FailedKey;
        }
    }

    /// <summary>
    /// Resolves the installation for previews without requiring a valid installation to open the tracker.
    /// </summary>
    /// <returns>The local installation directory, or null if unavailable.</returns>
    private string? TryFindGameRoot()
    {
        try
        {
            return _findRoot();
        }
        catch (Exception error) when (IsLaunchError(error))
        {
            return null;
        }
    }

    /// <summary>
    /// Identifies recoverable installation and process failures.
    /// </summary>
    /// <param name="error">The exception encountered during discovery or launch.</param>
    /// <returns>Whether the player can retry or repair the installation.</returns>
    private static bool IsLaunchError(Exception error)
        => error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or Win32Exception;

    /// <summary>
    /// Resolves the game from the tracker executable rather than the shortcut's working directory.
    /// </summary>
    /// <returns>The nearest validated installation directory.</returns>
    private static string FindGameRoot()
        => GameInstallationLocator.FindFromTracker(Environment.ProcessPath ?? throw new IOException("The tracker executable path is unavailable."));

    /// <summary>
    /// Serializes concurrent tracker launches for one installation before checking and starting its game.
    /// </summary>
    /// <param name="root">The verified installation directory.</param>
    /// <param name="cancellationToken">Cancels launch if the tracker closes while another instance starts the game.</param>
    private static void LaunchGame(string root, CancellationToken cancellationToken)
    {
        string identity = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant();
        string name = MutexPrefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        using Mutex mutex = new(false, name);
        bool acquired = false;
        try
        {
            try
            {
                acquired = mutex.WaitOne(_launchLockTimeout);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }

            if (!acquired)
                throw new IOException("Another tracker is still starting the game.");

            cancellationToken.ThrowIfCancellationRequested();
            if (IsGameRunning(root))
                return;

            using Process process = Process.Start(CreateStartInfo(root)) ?? throw new IOException("The game process could not be started.");
        }
        finally
        {
            if (acquired)
                mutex.ReleaseMutex();
        }
    }
}
