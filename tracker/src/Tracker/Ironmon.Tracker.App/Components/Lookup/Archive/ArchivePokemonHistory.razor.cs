using Ironmon.Tracker.App.Components.Common.Sprites;
using Ironmon.Tracker.Collection;
using Ironmon.Tracker.Connection.Obtainability;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Archive;

/// <summary>
/// Loads recorded runner stages locally and optionally materializes missing artwork without run reconstruction.
/// </summary>
public partial class ArchivePokemonHistory : IDisposable
{
    private const string _keyFormat = "{0}|{1}|{2}|{3}";
    private const string _transitionKeyPrefix = "Archive.PokemonHistory.Transition.";
    private static readonly SemaphoreSlim _spriteRequests = new(1, 1);
    private IReadOnlyList<RunPokemonHistoryEntry> _entries = [];
    private CancellationTokenSource? _request;
    private string? _key;
    private bool _loading;
    private bool _failed;
    private bool _disposed;
    private readonly Dictionary<int, PaginationState> _stages = [];
    private int? _selectedLane;
    private int? _selectedStage;

    /// <summary>
    /// Gets or sets whether to show one shortcut per recorded species across both lanes.
    /// </summary>
    [Parameter]
    public bool Shortcuts { get; set; }

    /// <summary>
    /// Gets the final recorded Pokémon for each lane in party order.
    /// </summary>
    private IEnumerable<RunPokemonHistoryEntry> LastPokemonByLane => _entries.DistinctBy(entry => entry.RunnerLane).OrderBy(entry => entry.RunnerLane);

    /// <summary>
    /// Pairs each distinct team member with its recorded species details, in lane order.
    /// </summary>
    /// <returns>The first entry and species description for each species on the team.</returns>
    private IEnumerable<(RunPokemonHistoryEntry Entry, (string Label, IReadOnlyList<string> Types) Species)> GetTeamShortcuts()
    {
        foreach (RunPokemonHistoryEntry entry in _entries.OrderBy(item => item.RunnerLane).DistinctBy(item => item.SpeciesId))
            yield return (entry, RecordedSpecies.Describe(entry.SpeciesId));
    }

    /// <summary>
    /// Gets whether the timeline needs a member selector.
    /// </summary>
    private bool HasMultipleLanes => _entries.Any(entry => entry.RunnerLane != _entries[0].RunnerLane);

    /// <summary>
    /// Gets or initializes the serialized collection reader.
    /// </summary>
    [Inject]
    private GameplayCollectionStore Collection { get; set; } = null!;

    /// <summary>
    /// Gets or initializes the bounded artwork request client.
    /// </summary>
    [Inject]
    private TrackerRequestClient Connection { get; set; } = null!;

    /// <summary>
    /// Gets or sets the exact archived run whose recorded history is shown.
    /// </summary>
    [Parameter, EditorRequired]
    public CompletedRunRecipePayload Recipe { get; set; } = null!;

    /// <summary>
    /// Gets or sets the installation containing recorded sprite paths, including while disconnected.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets whether to render only the final runner as a noninteractive run-list identity.
    /// </summary>
    [Parameter]
    public bool Compact { get; set; }

    /// <summary>
    /// Gets or sets the action opening normal archived species information.
    /// </summary>
    [Parameter]
    public EventCallback<string> PokemonSelected { get; set; }

    /// <summary>
    /// Unsubscribes collection updates and cancels stale reads when the selected run is removed.
    /// </summary>
    public void Dispose()
    {
        _disposed = true;
        Collection.OwnedHistoryChanged -= HandleHistoryChanged;
        _request?.Cancel();
        _request?.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Subscribes to late ownership batches for the selected completed attempt.
    /// </summary>
    protected override void OnInitialized()
        => Collection.OwnedHistoryChanged += HandleHistoryChanged;

    /// <summary>
    /// Loads a newly selected run or newly associated exact collection attempts.
    /// </summary>
    /// <returns>The collection read and render lifecycle task.</returns>
    protected override async Task OnParametersSetAsync()
    {
        string key = string.Format(System.Globalization.CultureInfo.InvariantCulture, _keyFormat, Recipe.RunId, string.Join(',', Recipe.CollectionAttemptIds), GameRoot, Compact);
        if (_key == key)
            return;

        _key = key;
        _selectedLane = _selectedStage = null;
        _stages.Clear();
        _entries = [];
        await ReloadAsync();
    }

    /// <summary>
    /// Checks the selected member, falling back to the first recorded lane when the selection is absent.
    /// </summary>
    /// <param name="lane">The lane identifier, or null for a legacy timeline.</param>
    /// <returns>Whether to display this lane.</returns>
    private bool IsSelectedLane(int? lane)
        => lane == (_entries.Any(entry => entry.RunnerLane == _selectedLane) ? _selectedLane : LastPokemonByLane.FirstOrDefault()?.RunnerLane);

    /// <summary>
    /// Switches the displayed member without resetting either history page.
    /// </summary>
    /// <param name="lane">The lane identifier, or null for a legacy timeline.</param>
    private void SelectLane(int? lane)
        => _selectedLane = lane;

    /// <summary>
    /// Pairs each member's independently paged stages with its newest recorded stage number.
    /// </summary>
    /// <returns>The visible entries, full counts and paging controls in member order.</returns>
    private IEnumerable<(int? Key, int LastOrder, int Count, PaginationState Page, IReadOnlyList<RunPokemonHistoryEntry> VisibleEntries)> GetHistoryPages()
    {
        foreach (var lane in _entries.GroupBy(entry => entry.RunnerLane).OrderBy(group => group.Key))
        {
            PaginationState page = GetStagePage(lane.Key);
            List<RunPokemonHistoryEntry> entries = [.. lane];
            page.Clamp(entries.Count);
            yield return (lane.Key, entries[0].Order, entries.Count, page, page.GetPage(entries));
        }
    }

    /// <summary>
    /// Records the selected stage before opening the corresponding species.
    /// </summary>
    /// <param name="entry">The recorded stage selected from the timeline.</param>
    /// <returns>Completion of the archived lookup navigation.</returns>
    private Task OpenStageAsync(RunPokemonHistoryEntry entry)
    {
        _selectedStage = entry.Order;
        return OpenPokemonAsync(entry.SpeciesId);
    }

    /// <summary>
    /// Gets a stable page for one team lane.
    /// </summary>
    /// <param name="lane">An optional zero-based team lane.</param>
    /// <returns>The lane's independent page.</returns>
    private PaginationState GetStagePage(int? lane)
    {
        if (!_stages.TryGetValue(lane ?? -1, out PaginationState? state))
            _stages.Add(lane ?? -1, state = new(4));

        return state;
    }

    /// <summary>
    /// Reads the current archived runner history and discards stale or disposed completions.
    /// </summary>
    /// <returns>The bounded collection-reader operation.</returns>
    private async Task ReloadAsync()
    {
        if (_disposed)
            return;

        _request?.Cancel();
        _request?.Dispose();
        _request = new();
        CancellationToken token = _request.Token;
        _loading = true;
        _failed = false;
        try
        {
            IReadOnlyList<RunPokemonHistoryEntry> entries = await Collection.GetRunPokemonHistoryAsync(Recipe.CollectionAttemptIds, token);
            if (!token.IsCancellationRequested && !_disposed)
            {
                IEnumerable<RunPokemonHistoryEntry> visible = Compact ? entries.DistinctBy(entry => entry.RunnerLane) : entries;
                _entries = [.. visible.Select(entry => entry with { SpritePath = ArchivedPokemonSpriteLoader.Resolve(GameRoot, entry.SpeciesId, entry.SpritePath) })];
                _loading = false;
                StateHasChanged();
                await ResolveSpritesAsync(token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception) when (!token.IsCancellationRequested && !_disposed)
        {
            _failed = true;
        }
        finally
        {
            if (!token.IsCancellationRequested && !_disposed)
                _loading = false;
        }
    }

    /// <summary>
    /// Serializes legacy artwork batches across visible runs while leaving recorded identities immediately visible.
    /// </summary>
    /// <param name="token">Cancels work for an older run selection or disposed component.</param>
    /// <returns>The bounded artwork refresh task; connection failures leave the history usable.</returns>
    private async Task ResolveSpritesAsync(CancellationToken token)
    {
        if (GameRoot is null)
            return;

        bool acquired = false;
        try
        {
            await _spriteRequests.WaitAsync(token);
            acquired = true;
            token.ThrowIfCancellationRequested();
            _entries = [.. _entries.Select(entry => entry with { SpritePath = ArchivedPokemonSpriteLoader.Resolve(GameRoot, entry.SpeciesId, entry.SpritePath) })];
            StateHasChanged();
            string[] missing = [.. _entries.Where(entry => entry.SpritePath is null).Select(entry => entry.SpeciesId).Distinct(StringComparer.Ordinal)];
            foreach (string[] batch in missing.Chunk(2))
            {
                PokemonSpritesResponsePayload response = await Connection.GetPokemonSpritesAsync(batch, token);
                if (token.IsCancellationRequested || _disposed)
                    return;

                _entries = [.. _entries.Select(entry => entry.SpritePath is null && response.Sprites.TryGetValue(entry.SpeciesId, out string? sprite)
                    ? entry with { SpritePath = ArchivedPokemonSpriteLoader.Resolve(GameRoot, entry.SpeciesId, sprite) } : entry)];
                StateHasChanged();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception) when (!token.IsCancellationRequested && !_disposed)
        {
        }
        finally
        {
            if (acquired)
                _spriteRequests.Release();
        }
    }

    /// <summary>
    /// Refreshes only when a late durable batch belongs to the selected run.
    /// </summary>
    /// <param name="attempts">Exact attempts whose ownership evidence was received.</param>
    private void HandleHistoryChanged(IReadOnlyList<string> attempts)
    {
        if (_disposed || !attempts.Intersect(Recipe.CollectionAttemptIds, StringComparer.OrdinalIgnoreCase).Any())
            return;

        _ = InvokeAsync(async () =>
        {
            await ReloadAsync();
            if (!_disposed)
                StateHasChanged();
        });
    }

    /// <summary>
    /// Labels a recorded transition with the shared tracker localizer.
    /// </summary>
    /// <param name="transition">The retained transition classification.</param>
    /// <returns>The localized transition label.</returns>
    private string TransitionLabel(RunPokemonTransition transition)
        => Text[string.Concat(_transitionKeyPrefix, transition)].Value;

    /// <summary>
    /// Opens a retained stage using the parent's normal archived species navigation.
    /// </summary>
    /// <param name="speciesId">The retained species and form identity.</param>
    /// <returns>The parent navigation event task.</returns>
    private Task OpenPokemonAsync(string speciesId)
        => PokemonSelected.InvokeAsync(speciesId);
}
