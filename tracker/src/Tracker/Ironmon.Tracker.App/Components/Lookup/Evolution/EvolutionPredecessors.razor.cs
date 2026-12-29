using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Evolution;

/// <summary>
/// Shows direct pre-evolutions without expanding a graph or loading other species' routes.
/// </summary>
public partial class EvolutionPredecessors : IDisposable
{
    private readonly CancellationTokenSource _cancellation = new();
    private readonly List<EvolutionTargetSnapshot> _entries = [];
    private int _index;
    private int? _nextOffset = 0;
    private bool _manual;
    private bool _loading;
    private string? _error;

    /// <summary>
    /// Gets or sets the game request client.
    /// </summary>
    [Inject]
    private TrackerRequestClient Connection { get; set; } = null!;

    /// <summary>
    /// Gets or sets the query that keys this instance to its represented Pokémon.
    /// </summary>
    [Parameter]
    public required EvolutionPredecessorQuery Source { get; set; }

    /// <summary>
    /// Gets or sets whether the target requires a fusion assignment index.
    /// </summary>
    [Parameter]
    public bool Fusion { get; set; }

    /// <summary>
    /// Gets or sets the installation directory for sprites, when available.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the action that opens a predecessor's research card.
    /// </summary>
    [Parameter]
    public EventCallback<string> Selected { get; set; }

    /// <summary>
    /// Gets whether inspection may leave the current battler for an arbitrary species.
    /// </summary>
    private bool CanOpen => Selected.HasDelegate && (!Source.DebugMode || Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonAllActive) && Connection.HasDiagnosticCapability(DiagnosticCapabilities.EvolutionResults));

    /// <summary>
    /// Requests the first page automatically unless a fusion needs the game's fallback scan.
    /// </summary>
    /// <returns>Completion of the initial page request, or a completed task when waiting for input.</returns>
    protected override Task OnInitializedAsync()
    {
        _manual = Fusion && !Connection.CanIndexFusionPredecessors(Source.SpeciesId, Source.DebugMode ? null : Source.Recipe);
        return _manual ? Task.CompletedTask : LoadNextPageAsync();
    }

    /// <summary>
    /// Shows another direct predecessor, querying the game only at the end of a page.
    /// </summary>
    /// <returns>Completion after advancing or loading a continuation page.</returns>
    private async Task NextAsync()
    {
        if (_index + 1 < _entries.Count)
        {
            _index++;
        }
        else
        {
            await LoadNextPageAsync();
        }
    }

    /// <summary>
    /// Appends a page and preserves the current selection on failure or an empty final page.
    /// </summary>
    /// <returns>Completion after processing the game response.</returns>
    private async Task LoadNextPageAsync()
    {
        if (_loading || _nextOffset is not int offset)
            return;

        _loading = true;
        _error = null;
        CancellationToken token = _cancellation.Token;
        try
        {
            EvolutionPredecessorSearchResponsePayload page = await Source.ReadAsync(Connection, offset, token);
            if (page.Matches.Count > 0)
            {
                _index = _entries.Count;
                _entries.AddRange(page.Matches);
            }

            _nextOffset = page.Continuation == EvolutionPredecessorContinuation.Complete ? null : page.NextOffset;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException)
        {
            _error = exception.Message;
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>
    /// Opens the currently displayed predecessor when authorized.
    /// </summary>
    /// <returns>Completion of the research navigation, or a completed task when unavailable.</returns>
    private Task OpenAsync()
        => CanOpen && _entries.Count > 0 ? Selected.InvokeAsync(_entries[_index].SpeciesId) : Task.CompletedTask;

    /// <summary>
    /// Cancels pending requests when the card changes or the Evolutions tab closes.
    /// </summary>
    public void Dispose()
    {
        _cancellation.Cancel();
        _cancellation.Dispose();
        GC.SuppressFinalize(this);
    }
}
