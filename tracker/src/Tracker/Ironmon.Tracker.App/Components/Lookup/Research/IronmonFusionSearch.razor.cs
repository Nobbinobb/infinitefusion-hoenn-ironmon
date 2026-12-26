using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Research;

/// <summary>
/// Searches normal fusion materials and calculates their seeded Ironmon outcomes.
/// </summary>
public partial class IronmonFusionSearch : IDisposable
{
    private const string _materialRangeKey = "Lookup.Fusion.ResultRange";
    private static readonly TimeSpan _obtainabilityRefreshInterval = TimeSpan.FromMilliseconds(500);
    private readonly PaginationState _searchPagination = new(14);
    private IReadOnlyList<PokemonSearchMatch> _matches = [];
    private IReadOnlyList<FusionOutcomeSnapshot> _outcomes = [];

    /// <summary>
    /// Gets the visible material outcomes when returning to the species overview.
    /// </summary>
    internal IReadOnlyList<FusionOutcomeSnapshot> Outcomes => _outcomes;
    private CancellationTokenSource? _obtainabilityRefreshCancellation;
    private string _query = string.Empty;
    private string? _error;
    private string? _pokemonKey;
    private int _matchTotal;
    private int _materialTotal;
    private bool _browseOnDisplay;
    private bool _loading;
    private bool _searched;

    /// <summary>
    /// Gets the localized result range for the current page of matching fusion materials.
    /// </summary>
    private string MaterialPageRange
    {
        get
        {
            (int first, int last) = _searchPagination.GetRange(_matchTotal, _matches.Count);
            return Text[_materialRangeKey, first, last, _matchTotal];
        }
    }

    /// <summary>
    /// Gets or initializes the active game request client.
    /// </summary>
    [Inject]
    private TrackerRequestClient Connection { get; set; } = null!;

    /// <summary>
    /// Gets or sets the normal Pokemon whose fusion results are being explored.
    /// </summary>
    [Parameter]
    public PokemonLookupSnapshot Pokemon { get; set; } = null!;

    /// <summary>
    /// Gets or sets the completed-run reconstruction recipe.
    /// </summary>
    [Parameter]
    public CompletedRunRecipePayload? Recipe { get; set; }

    /// <summary>
    /// Gets or sets whether requests use the authorized active-run debug channel.
    /// </summary>
    [Parameter]
    public bool DebugMode { get; set; }

    /// <summary>
    /// Gets or sets whether the containing information panel is visible and may prioritize requested proofs.
    /// </summary>
    [CascadingParameter(Name = nameof(ForegroundPreparation))]
    public bool ForegroundPreparation { get; set; } = true;

    /// <summary>
    /// Gets or sets the connected game installation directory.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the callback invoked when a related Pokemon is selected.
    /// </summary>
    [Parameter]
    public EventCallback<string> PokemonSelected { get; set; }

    /// <summary>
    /// Stops refresh work owned by the component.
    /// </summary>
    public void Dispose()
        => CancelObtainabilityRefresh();

    /// <summary>
    /// Resets the material picker when the primary species changes.
    /// </summary>
    protected override void OnParametersSet()
    {
        if (_pokemonKey == Pokemon.Identity.SpeciesId)
            return;

        _pokemonKey = Pokemon.Identity.SpeciesId;
        CancelObtainabilityRefresh();
        _matches = [];
        _outcomes = [];
        _query = string.Empty;
        _error = null;
        _searchPagination.Reset();
        _matchTotal = 0;
        _materialTotal = 0;
        _searched = false;
        _browseOnDisplay = true;
    }

    /// <summary>
    /// Loads the unfiltered first page only after the interactive picker is visible.
    /// </summary>
    /// <param name="firstRender">Whether this is the component's initial interactive render.</param>
    /// <returns>Completion when the initial results or an error are displayed.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_browseOnDisplay || !ForegroundPreparation)
            return;

        _browseOnDisplay = false;
        Task search = SearchAsync();
        StateHasChanged();
        await search;
        StateHasChanged();
    }

    /// <summary>
    /// Clears the previous material choices and returns an empty search to the unfiltered first page.
    /// </summary>
    /// <returns>Completion when unfiltered materials are available or a query is ready for submission.</returns>
    private Task QueryChangedAsync()
    {
        _browseOnDisplay = false;
        CancelObtainabilityRefresh();
        _matches = [];
        _outcomes = [];
        _error = null;
        _searchPagination.Reset();
        _matchTotal = 0;
        _searched = false;
        return string.IsNullOrWhiteSpace(_query) ? SearchAsync() : Task.CompletedTask;
    }

    /// <summary>
    /// Returns to the current page of material choices without changing the query.
    /// </summary>
    private void ChangeMaterial()
        => _outcomes = [];

    /// <summary>
    /// Starts a normal-species material search at the first page.
    /// </summary>
    /// <returns>A task representing the search.</returns>
    private Task SearchAsync()
        => SearchPageAsync(0);

    /// <summary>
    /// Searches one page of normal-species fusion materials.
    /// </summary>
    /// <param name="pageIndex">The zero-based result page.</param>
    /// <returns>A task representing the search.</returns>
    private async Task SearchPageAsync(int pageIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        if (_loading)
            return;

        _loading = true;
        _searched = false;
        _error = null;
        _outcomes = [];
        try
        {
            int offset = checked(pageIndex * _searchPagination.PageSize);
            PokemonSearchResponsePayload response = await SearchPokemonAsync(offset);
            _matches = response.Matches;
            _searchPagination.Select(pageIndex);
            _matchTotal = Math.Max(response.Total, offset + response.Matches.Count);
            if (string.IsNullOrWhiteSpace(_query))
                _materialTotal = _matchTotal;

            _searched = true;
            StartObtainabilityRefresh();
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException)
        {
            _matches = [];
            _error = exception.Message;
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>
    /// Calculates both Ironmon fusion orientations for the selected material.
    /// </summary>
    /// <param name="match">The selected normal Pokemon.</param>
    /// <returns>A task representing the calculation.</returns>
    private async Task SelectMaterialAsync(PokemonSearchMatch match)
    {
        if (_loading)
            return;

        _loading = true;
        _error = null;
        try
        {
            FusionPreviewResponsePayload response = await PreviewFusionAsync(match.SpeciesId);
            _outcomes = response.Outcomes;
            StartObtainabilityRefresh();
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException)
        {
            _outcomes = [];
            _error = exception.Message;
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>
    /// Searches normal fusion materials through the selected lookup channel.
    /// </summary>
    /// <param name="offset">The zero-based result offset.</param>
    /// <returns>The matching normal Pokemon.</returns>
    private Task<PokemonSearchResponsePayload> SearchPokemonAsync(int offset)
    {
        if (DebugMode)
            return Connection.SearchDebugPokemonAsync(_query.Trim(), offset, _searchPagination.PageSize, true);

        CompletedRunRecipePayload recipe = Recipe ?? throw new InvalidOperationException(Text["Lookup.Fusion.CompletedRunRecipeRequired"]);
        return Connection.SearchPokemonAsync(recipe, _query.Trim(), offset, _searchPagination.PageSize, true);
    }

    /// <summary>
    /// Calculates fusion outcomes through the selected lookup channel.
    /// </summary>
    /// <param name="secondSpeciesId">The selected second material.</param>
    /// <returns>The generated fusion outcomes.</returns>
    private Task<FusionPreviewResponsePayload> PreviewFusionAsync(string secondSpeciesId)
    {
        if (DebugMode)
            return Connection.PreviewDebugFusionAsync(Pokemon.Identity.SpeciesId, secondSpeciesId);

        CompletedRunRecipePayload recipe = Recipe ?? throw new InvalidOperationException(Text["Lookup.Fusion.CompletedRunRecipeRequired"]);
        return Connection.PreviewFusionAsync(recipe, Pokemon.Identity.SpeciesId, secondSpeciesId);
    }

    /// <summary>
    /// Starts a refresh for calculating statuses on the currently displayed cards.
    /// </summary>
    private void StartObtainabilityRefresh()
    {
        CancelObtainabilityRefresh();
        IReadOnlyList<string> speciesIds = [.. _matches
            .Where(match => match.ObtainabilityStatus == PokemonObtainabilityStatus.Calculating)
            .Select(match => match.SpeciesId)
            .Concat(_outcomes.SelectMany(outcome => new[] { outcome.Body, outcome.Head, outcome.Result })
                .Where(relation => relation.ObtainabilityStatus == PokemonObtainabilityStatus.Calculating)
                .Select(relation => relation.SpeciesId))
            .Distinct(StringComparer.OrdinalIgnoreCase)];

        if (speciesIds.Count == 0)
            return;

        CancellationTokenSource cancellation = new();
        _obtainabilityRefreshCancellation = cancellation;
        _ = RefreshObtainabilityAsync(speciesIds, cancellation);
    }

    /// <summary>
    /// Refreshes material and outcome states at the containing panel's current visibility priority.
    /// </summary>
    /// <param name="speciesIds">The visible identifiers awaiting final states.</param>
    /// <param name="cancellation">The owner of the refresh lifetime.</param>
    /// <returns>A task representing the requested material and outcome refreshes.</returns>
    private async Task RefreshObtainabilityAsync(IReadOnlyList<string> speciesIds, CancellationTokenSource cancellation)
    {
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                PokemonObtainabilityResponsePayload response = DebugMode
                    ? await Connection.AdvanceDebugPokemonObtainabilityAsync(speciesIds: speciesIds, foreground: ForegroundPreparation, cancellationToken: cancellation.Token)
                    : await Connection.AdvancePokemonObtainabilityAsync(Recipe!, speciesIds: speciesIds, foreground: ForegroundPreparation, cancellationToken: cancellation.Token);

                if (!ReferenceEquals(_obtainabilityRefreshCancellation, cancellation))
                    return;

                HashSet<string> obtainable = new(response.ObtainableSpeciesIds, StringComparer.OrdinalIgnoreCase);
                HashSet<string> partnerOnly = new(response.PartnerOnlySpeciesIds, StringComparer.OrdinalIgnoreCase);
                bool complete = response.Complete || response.BackgroundComplete;
                _matches = [.. _matches.Select(match => new PokemonSearchMatch
                {
                    SpeciesId = match.SpeciesId,
                    SpeciesName = match.SpeciesName,
                    Types = match.Types,
                    Fusion = match.Fusion,
                    PartnerOnly = match.PartnerOnly || partnerOnly.Contains(match.SpeciesId),
                    ObtainabilityStatus = ResolveObtainabilityStatus(match.SpeciesId, match.ObtainabilityStatus, speciesIds, obtainable, complete)
                })];

                _outcomes = [.. _outcomes.Select(outcome => new FusionOutcomeSnapshot
                {
                    Body = RefreshRelation(outcome.Body, speciesIds, obtainable, partnerOnly, complete),
                    Head = RefreshRelation(outcome.Head, speciesIds, obtainable, partnerOnly, complete),
                    Result = RefreshRelation(outcome.Result, speciesIds, obtainable, partnerOnly, complete)
                })];

                await InvokeAsync(StateHasChanged);
                if (complete)
                    return;

                await Task.Delay(_obtainabilityRefreshInterval, cancellation.Token);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException)
        {
            if (ReferenceEquals(_obtainabilityRefreshCancellation, cancellation))
                _error = exception.Message;
        }
        finally
        {
            if (ReferenceEquals(_obtainabilityRefreshCancellation, cancellation))
                _obtainabilityRefreshCancellation = null;

            cancellation.Dispose();
        }
    }

    /// <summary>
    /// Copies one relation with its newest request-scoped status.
    /// </summary>
    /// <param name="relation">The relation to copy.</param>
    /// <param name="speciesIds">The identifiers included in the refresh.</param>
    /// <param name="obtainable">The identifiers with proven paths.</param>
    /// <param name="complete">Whether every requested target is resolved.</param>
    /// <param name="partnerOnly">The requested identifiers obtainable only through combat partners.</param>
    /// <returns>The refreshed relation.</returns>
    private static PokemonRelationSnapshot RefreshRelation(PokemonRelationSnapshot relation, IReadOnlyList<string> speciesIds, IReadOnlySet<string> obtainable, IReadOnlySet<string> partnerOnly, bool complete)
    {
        return new PokemonRelationSnapshot
        {
            SpeciesId = relation.SpeciesId,
            SpeciesName = relation.SpeciesName,
            SpritePath = relation.SpritePath,
            Label = relation.Label,
            PartnerOnly = relation.PartnerOnly || partnerOnly.Contains(relation.SpeciesId),
            ObtainabilityStatus = ResolveObtainabilityStatus(relation.SpeciesId, relation.ObtainabilityStatus, speciesIds, obtainable, complete)
        };
    }

    /// <summary>
    /// Resolves one requested identifier from the bounded response membership.
    /// </summary>
    /// <param name="speciesId">The identifier to resolve.</param>
    /// <param name="current">The currently displayed state.</param>
    /// <param name="requested">The identifiers included in the refresh.</param>
    /// <param name="obtainable">The identifiers with proven paths.</param>
    /// <param name="complete">Whether every requested target is resolved.</param>
    /// <returns>The newest display state.</returns>
    private static PokemonObtainabilityStatus? ResolveObtainabilityStatus(string speciesId, PokemonObtainabilityStatus? current, IReadOnlyList<string> requested, IReadOnlySet<string> obtainable, bool complete)
    {
        if (obtainable.Contains(speciesId))
            return PokemonObtainabilityStatus.Obtainable;

        return complete && requested.Contains(speciesId, StringComparer.OrdinalIgnoreCase)
            ? PokemonObtainabilityStatus.Unobtainable
            : current;
    }

    /// <summary>
    /// Stops the current visible-card status refresh.
    /// </summary>
    private void CancelObtainabilityRefresh()
    {
        _obtainabilityRefreshCancellation?.Cancel();
        _obtainabilityRefreshCancellation = null;
    }
}
