namespace Ironmon.Tracker.App.Components.Lookup.Evolution;

/// <summary>
/// Identifies the direct incoming evolution edges shared by research and the graph.
/// </summary>
/// <remarks>
/// Captures the run or live battler to use for all pages of one species lookup.
/// </remarks>
/// <param name="SpeciesId">The destination species identifier.</param>
/// <param name="Recipe">The archived run recipe, or null for a live lookup.</param>
/// <param name="DebugMode">Whether to query the active run.</param>
/// <param name="DebugTarget">The authorized battler, or null for a species lookup.</param>
/// <param name="DebugEnemyPosition">The enemy position, or null for other targets.</param>
public sealed record EvolutionPredecessorQuery(string SpeciesId, CompletedRunRecipePayload? Recipe, bool DebugMode, DebugPokemonTarget? DebugTarget, int? DebugEnemyPosition)
{
    /// <summary>
    /// Requests one page and verifies that any continuation advances the lookup.
    /// </summary>
    /// <param name="connection">The client connected to the game.</param>
    /// <param name="offset">The zero-based result offset.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The validated page when the request completes.</returns>
    internal async Task<EvolutionPredecessorSearchResponsePayload> ReadAsync(TrackerRequestClient connection, int offset, CancellationToken cancellationToken)
    {
        EvolutionPredecessorSearchResponsePayload response = DebugMode
            ? await connection.SearchDebugEvolutionPredecessorsAsync(SpeciesId, offset, TrackerProtocol.EvolutionPredecessorPageSize, DebugTarget, DebugEnemyPosition, cancellationToken)
            : await connection.SearchEvolutionPredecessorsAsync(Recipe ?? throw new InvalidOperationException("A completed-run recipe is required to load evolution predecessors."), SpeciesId, offset, TrackerProtocol.EvolutionPredecessorPageSize, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (response.Offset != offset)
            throw new TrackerProtocolException("The evolution predecessor response returned an unexpected offset.");

        if (response.Continuation != EvolutionPredecessorContinuation.Complete && (response.NextOffset is null || response.NextOffset <= offset))
            throw new TrackerProtocolException("The evolution predecessor response cannot advance to another page.");

        return response;
    }
}
