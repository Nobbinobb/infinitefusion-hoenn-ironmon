using Ironmon.Tracker.App.Components.Common.Sprites;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Research;

/// <summary>
/// Presents one page of species search or fusion material choices while optional artwork arrives.
/// </summary>
public partial class SpeciesResults : IDisposable
{
    private readonly Dictionary<string, ElementReference> _buttons = [];
    private readonly Dictionary<string, string?> _sprites = [];
    private CancellationTokenSource? _request;
    private string? _source;

    /// <summary>
    /// Gets or initializes the artwork materialization client.
    /// </summary>
    [Inject]
    private TrackerRequestClient Connection { get; set; } = null!;

    /// <summary>
    /// Gets or sets the current permitted results.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<PokemonSearchMatch> Matches { get; set; } = [];

    /// <summary>
    /// Gets or sets the full result count so the last page keeps the same layout.
    /// </summary>
    [Parameter, EditorRequired]
    public int Total { get; set; }

    /// <summary>
    /// Gets or sets whether rows select a partner for fusion instead of opening details.
    /// </summary>
    [Parameter]
    public bool MaterialPicker { get; set; }

    /// <summary>
    /// Gets or sets the row that opened Pokémon details before the user returned to these results.
    /// </summary>
    [Parameter]
    public string? FocusSpeciesId { get; set; }

    /// <summary>
    /// Gets or sets the installation used for resolving species artwork.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets whether the caller is processing a selection.
    /// </summary>
    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>
    /// Gets or sets the selection request for the hosting search.
    /// </summary>
    [Parameter]
    public EventCallback<PokemonSearchMatch> Selected { get; set; }

    /// <summary>
    /// Cancels materialization when navigating away from this page.
    /// </summary>
    public void Dispose()
    {
        _request?.Cancel();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Resolves cached artwork and requests only missing public species images for the current page.
    /// </summary>
    /// <returns>Completion after the last requested batch or cancellation.</returns>
    protected override async Task OnParametersSetAsync()
    {
        string source = $"{GameRoot}|{string.Join('|', Matches.Select(match => match.SpeciesId))}";
        if (source == _source)
            return;

        _source = source;
        _request?.Cancel();
        _sprites.Clear();
        if (GameRoot is null)
            return;

        foreach (PokemonSearchMatch match in Matches)
            _sprites[match.SpeciesId] = ArchivedPokemonSpriteLoader.Resolve(GameRoot, match.SpeciesId, null);

        using CancellationTokenSource request = new();
        _request = request;
        try
        {
            string[] missing = [.. _sprites.Where(pair => pair.Value is null).Select(pair => pair.Key)];
            foreach (string[] batch in missing.Chunk(2))
            {
                PokemonSpritesResponsePayload response = await Connection.GetPokemonSpritesAsync(batch, request.Token);
                request.Token.ThrowIfCancellationRequested();
                foreach (string id in batch)
                {
                    if (response.Sprites.TryGetValue(id, out string? path))
                        _sprites[id] = ArchivedPokemonSpriteLoader.Resolve(GameRoot, id, path);
                }
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException)
        {
            // Search remains usable when the game cannot supply supplementary artwork.
        }
        finally
        {
            if (_request == request)
                _request = null;
        }
    }

    /// <summary>
    /// Restores focus to the selected result after returning from species details.
    /// </summary>
    /// <param name="firstRender">Whether the result list has just been mounted.</param>
    /// <returns>Completion of the browser focus operation.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && !Disabled && FocusSpeciesId is not null && _buttons.TryGetValue(FocusSpeciesId, out ElementReference button))
            await button.FocusAsync();
    }
}
