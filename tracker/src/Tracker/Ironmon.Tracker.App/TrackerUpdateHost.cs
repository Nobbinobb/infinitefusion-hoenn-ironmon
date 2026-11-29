using System.Diagnostics;
using Ironmon.Updater.Infrastructure;

namespace Ironmon.Tracker.App;

/// <summary>
/// Adapts the shared update flow to the running tracker and its normal Windows application lifecycle.
/// </summary>
/// <remarks>
/// Constructs the lifecycle boundary without performing network work during dependency injection.
/// </remarks>
/// <param name="connection">The latest live run observation.</param>
/// <param name="lifecycle">The existing polling and sprite writer shutdown coordinator.</param>
/// <param name="navigation">The renderer-owned navigation capture.</param>
public sealed class TrackerUpdateHost(TrackerConnectionState connection, TrackerUpdateLifecycle lifecycle, TrackerUpdateNavigation navigation) : ITrackerUpdateHost
{
    private const string CoreRuntime = "coreclr.dll";
    private readonly TrackerConnectionState _connection = connection;
    private readonly TrackerUpdateLifecycle _lifecycle = lifecycle;
    private readonly TrackerUpdateNavigation _navigation = navigation;
    private readonly Lazy<string> _baseline = new(() => HoennGameBaseline.Load().Commit);

    /// <summary>
    /// Observes the actual installed tracker, package flavor and game without requiring player-installed Git.
    /// </summary>
    /// <returns>The installation selection with unknown run state treated conservatively.</returns>
    public IronmonUpdateRequest Observe()
    {
        var (installation, canApplyUpdates, _) = ObserveForCheck();
        if (!canApplyUpdates)
            throw new InvalidOperationException("To install an update, open the tracker from your game folder or usual shortcut.");

        return installation;
    }

    /// <summary>
    /// Identifies the running tracker and its game for release checks, including when launched from Visual Studio.
    /// </summary>
    /// <returns>The observed installation, whether this executable can apply updates, and the local Hoenn version when available.</returns>
    public (IronmonUpdateRequest Installation, bool CanApplyUpdates, string? GameVersion) ObserveForCheck()
    {
        var executable = Environment.ProcessPath ?? throw new IOException("The running tracker executable could not be located.");
        var root = GameInstallationLocator.FindFromTracker(executable);
        var canApplyUpdates = Path.GetFullPath(executable).Equals(Path.GetFullPath(Path.Combine(root, UpdaterHandoff.TrackerRelativePath)), StringComparison.OrdinalIgnoreCase);
        var version = typeof(TrackerUpdateHost).Assembly.GetName().Version?.ToString(3) ?? TrackerApplicationConstants.DefaultVersion;
        var flavor = File.Exists(Path.Combine(Path.GetDirectoryName(executable)!, CoreRuntime)) ? ReleaseProtocol.SelfContained : ReleaseProtocol.RuntimeRequired;
        var snapshot = _connection.Snapshot;
        var active = snapshot.Status != TrackerConnectionStatus.Connected || snapshot.CurrentState is null || (snapshot.CurrentState.IronmonActive && snapshot.CurrentState.CompletedRun is null);
        var installation = new IronmonUpdateRequest(root, version, flavor, flavor, GameCompatibilityCheck.ReadHead(root) ?? _baseline.Value, active, []);
        return (installation, canApplyUpdates, GameInstallationLocator.ReadHoennVersion(root));
    }

    /// <summary>
    /// Captures the origin and starts the independent window before the running tracker is asked to close.
    /// </summary>
    /// <param name="prepared">The verified transaction and helper identity.</param>
    /// <param name="recover">Whether the independent window performs recovery.</param>
    /// <param name="cancellationToken">The pre-shutdown token.</param>
    /// <returns>The acknowledged handoff.</returns>
    public async Task HandoffAsync(PreparedIronmonUpdate prepared, bool recover, CancellationToken cancellationToken)
    {
        var capture = _navigation.Capture ?? throw new InvalidOperationException("The tracker view is not ready to preserve its navigation. Try again after it finishes opening.");
        var context = await capture().ConfigureAwait(false);
        using var tracker = Process.GetCurrentProcess();
        var request = new UpdaterHandoffRequest(prepared.InstallationRoot, prepared.TransactionId, UpdateProcessIdentity.Capture(tracker), UpdateProcessIdentity.FindGame(prepared.InstallationRoot), context, recover, prepared.Elevation is null ? null : prepared);
        await UpdaterHandoff.LaunchAsync(request, prepared.HelperContent, token => _lifecycle.QuiesceAsync(prepared.InstallationRoot, token), () => ResumeAsync(prepared.InstallationRoot), CloseAsync, prepared.HelperVersion, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Restarts tracker listeners and sprite work if independent handoff fails before shutdown.
    /// </summary>
    /// <param name="root">The installation whose writers were paused.</param>
    /// <returns>The normal dispatcher-owned resumption.</returns>
    private Task ResumeAsync(string root)
        => MainThread.InvokeOnMainThreadAsync(() => _lifecycle.Resume(root));

    /// <summary>
    /// Requests normal application exit after the verified independent window acknowledges readiness.
    /// </summary>
    /// <returns>The dispatcher-owned shutdown request.</returns>
    private static Task CloseAsync()
        => MainThread.InvokeOnMainThreadAsync(() => Application.Current?.Quit());
}
