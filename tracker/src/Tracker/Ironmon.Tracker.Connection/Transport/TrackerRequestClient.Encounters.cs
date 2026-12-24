namespace Ironmon.Tracker.Connection.Transport;

/// <summary>
/// Provides the uncached active-run encounter controls.
/// </summary>
public sealed partial class TrackerRequestClient
{
    /// <summary>
    /// Gets whether the user allows live encounter controls.
    /// </summary>
    public bool EncounterControlsEnabled => _options.Features.EncounterControls;

    /// <summary>
    /// Sends a live encounter read or edit and verifies that the response still belongs to the active run.
    /// </summary>
    /// <param name="runId">The run represented by the displayed entries.</param>
    /// <param name="request">The visible area keys and optional change.</param>
    /// <param name="cancellationToken">The selected page's cancellation token.</param>
    /// <returns>The game-confirmed conditions, choices and odds for the displayed page.</returns>
    public async Task<EncounterControlState> GetEncounterControlsAsync(string runId, EncounterControlRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentNullException.ThrowIfNull(request);
        if (!EncounterControlsEnabled || runId != GetConnectedRunId())
            throw new InvalidOperationException("The selected run is unavailable.");

        EncounterControlState state = await _session.SendAsync<EncounterControlRequest, EncounterControlState>(TrackerCommands.EncounterControls, request, runId, cancellationToken).ConfigureAwait(false);
        if (!EncounterControlsEnabled || runId != GetConnectedRunId())
            throw new InvalidOperationException("The active run changed.");

        return state;
    }
}
