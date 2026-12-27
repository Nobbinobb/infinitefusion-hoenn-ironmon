using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Research;

/// <summary>
/// Renders authored occurrences and Pokemon relationships shared by all complete information entry points.
/// </summary>
public partial class PokemonLookupSupplementalData : IDisposable
{
    private const string _overworldOriginPrefix = "overworld";
    private readonly PaginationState _fusionMaterialPagination = new(TrackerProtocol.FusionMaterialPageSize);
    private readonly PaginationState _trainerOccurrencePagination = new(_locationRows);
    private readonly PaginationState _wildOccurrencePagination = new(_locationRows);
    private const int _locationRows = 6;
    private int _wildWindowStart;
    private int _trainerWindowStart;
    private string? _observedPokemonKey;
    private bool? _observedOverworldMode;
    private bool _disposed;
    private bool _showTrainers;
    private bool _showWild;
    private bool _showPairs;
    private bool _showFusionSearch;
    private IronmonFusionSearch? _fusionSearch;
    private IReadOnlyList<FusionOutcomeSnapshot> _preview = [];
    private FusionMaterialSearchResponsePayload _fusionMaterials = new();
    private TrainerOccurrenceSearchResponsePayload _trainerOccurrences = new();
    private WildOccurrenceSearchResponsePayload _wildOccurrences = new();
    private bool _loadingFusionMaterials;
    private bool _loadingTrainerOccurrences;
    private bool _loadingWildOccurrences;
    private bool _loadFusionMaterialsAfterRender;
    private CancellationTokenSource? _fusionMaterialCancellation;
    private CancellationTokenSource? _occurrenceCancellation;
    private string? _fusionMaterialError;
    private string? _trainerOccurrenceError;
    private string? _wildOccurrenceError;

    /// <summary>
    /// Gets or sets the request client used to load another material page.
    /// </summary>
    [Inject]
    private TrackerRequestClient Connection { get; set; } = null!;

    /// <summary>
    /// Gets or sets the live encounter-option notifications used by diagnostic locations.
    /// </summary>
    [Inject]
    private TrackerConnectionState ConnectionState { get; set; } = null!;

    /// <summary>
    /// Gets the required overview section.
    /// </summary>
    private PokemonLookupOverviewSnapshot Overview
        => Pokemon.Overview ?? new PokemonLookupOverviewSnapshot();

    /// <summary>
    /// Gets or sets the reconstructed Pokemon information.
    /// </summary>
    [Parameter]
    public PokemonLookupSnapshot Pokemon { get; set; } = null!;

    /// <summary>
    /// Gets or sets the completed-run reconstruction recipe.
    /// </summary>
    [Parameter]
    public CompletedRunRecipePayload? Recipe { get; set; }

    /// <summary>
    /// Gets or sets whether related requests use the active debug run.
    /// </summary>
    [Parameter]
    public bool DebugMode { get; set; }

    /// <summary>
    /// Gets or sets the optional live source that securely supplies the represented species.
    /// </summary>
    [Parameter]
    public DebugPokemonTarget? DebugTarget { get; set; }

    /// <summary>
    /// Gets or sets the enemy battler position when the live source is an enemy.
    /// </summary>
    [Parameter]
    public int? DebugEnemyPosition { get; set; }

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
    /// Cancels material reconstruction when the represented Pokemon leaves the page.
    /// </summary>
    public void Dispose()
    {
        _disposed = true;
        ConnectionState.Changed -= HandleConnectionChanged;
        _fusionMaterialCancellation?.Cancel();
        _fusionMaterialCancellation?.Dispose();
        _occurrenceCancellation?.Cancel();
        _occurrenceCancellation?.Dispose();
    }

    /// <summary>
    /// Subscribes to encounter-option changes while this overview remains open.
    /// </summary>
    protected override void OnInitialized()
    {
        ConnectionState.Changed += HandleConnectionChanged;
    }

    /// <summary>
    /// Resets fusion-material paging when a new Overview response is displayed.
    /// </summary>
    protected override async Task OnParametersSetAsync()
    {
        _observedOverworldMode = DebugMode ? ConnectionState.Snapshot.CurrentState?.OverworldEncounters : null;
        string key = $"{Pokemon.Identity.SpeciesId}|{Pokemon.Overview?.GetHashCode()}|{DebugMode}|{DebugTarget}|{DebugEnemyPosition}|{_observedOverworldMode}";
        if (_observedPokemonKey == key)
            return;

        _fusionMaterialCancellation?.Cancel();
        _fusionMaterialCancellation?.Dispose();
        _fusionMaterialCancellation = null;
        _occurrenceCancellation?.Cancel();
        _occurrenceCancellation?.Dispose();
        _occurrenceCancellation = new CancellationTokenSource();
        _observedPokemonKey = key;
        _preview = [];
        _showTrainers = _showWild = false;
        _showPairs = _showFusionSearch = false;
        _fusionMaterials = new FusionMaterialSearchResponsePayload();
        _trainerOccurrences = Overview.TrainerOccurrences;
        _wildOccurrences = DebugMode ? new WildOccurrenceSearchResponsePayload() : Overview.WildOccurrences;
        _fusionMaterialPagination.Reset();
        _trainerWindowStart = _wildWindowStart = 0;
        _trainerOccurrencePagination.Reset();
        _wildOccurrencePagination.Reset();
        _fusionMaterialError = null;
        _trainerOccurrenceError = null;
        _wildOccurrenceError = null;
        _loadingFusionMaterials = false;
        _loadingWildOccurrences = false;
        _loadingTrainerOccurrences = false;
        _loadFusionMaterialsAfterRender = Pokemon.Identity.Fusion
            && (!DebugMode || Connection.HasDiagnosticCapability(DiagnosticCapabilities.FusionMaterialPairs));

        if (_loadFusionMaterialsAfterRender)
            _fusionMaterialCancellation = new CancellationTokenSource();

        List<Task> loads = [];
        if (DebugMode ? Connection.HasDiagnosticCapability(DiagnosticCapabilities.WorldWildEncounters) : Overview.WildOccurrences.Pending)
            loads.Add(LoadWildOccurrencePageAsync(0));

        if ((Overview.TrainerOccurrences.Pending || Pokemon.Overview is null) && (!DebugMode || Connection.HasDiagnosticCapability(DiagnosticCapabilities.WorldTrainerParties)))
            loads.Add(LoadTrainerOccurrencePageAsync(0));

        await Task.WhenAll(loads);
    }

    /// <summary>
    /// Starts fusion-material reconstruction only after the Overview has rendered.
    /// </summary>
    /// <param name="firstRender">Whether this is the component's first render.</param>
    /// <returns>A task representing the progressive material request.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_loadFusionMaterialsAfterRender)
            return;

        _loadFusionMaterialsAfterRender = false;
        await LoadFusionMaterialPageAsync(0);
    }

    /// <summary>
    /// Shows all material pairs for the selected fusion.
    /// </summary>
    private void OpenMaterialPairs()
        => _showPairs = true;

    /// <summary>
    /// Shows the material search for the selected species.
    /// </summary>
    private void OpenFusionSearch()
        => _showFusionSearch = true;

    /// <summary>
    /// Shows the wild locations recorded for the selected species.
    /// </summary>
    private void OpenWildLocations()
        => _showWild = true;

    /// <summary>
    /// Shows the trainers recorded for the selected species.
    /// </summary>
    private void OpenTrainers()
        => _showTrainers = true;

    /// <summary>
    /// Identifies the other material used to produce the previewed fusion.
    /// </summary>
    /// <param name="preview">The first fusion outcome shown in the overview.</param>
    /// <returns>The name of the species paired with the current species.</returns>
    private string GetOtherMaterialName(FusionOutcomeSnapshot preview)
        => preview.Body.SpeciesId == Pokemon.Identity.SpeciesId ? preview.Head.SpeciesName : preview.Body.SpeciesName;

    /// <summary>
    /// Returns to the preview of the first material pair and restores the Overview links.
    /// </summary>
    /// <returns>Completion when the initial material page is available again.</returns>
    private async Task ReturnToOverviewAsync()
    {
        if (_showFusionSearch && _fusionSearch is not null)
            _preview = _fusionSearch.Outcomes;
        _showWild = _showTrainers = _showPairs = _showFusionSearch = false;
        if (_fusionMaterialPagination.HasPrevious)
            await LoadFusionMaterialPageAsync(0);
    }

    /// <summary>
    /// Gets whether the selected lookup permits wild locations.
    /// </summary>
    private bool CanShowWild => !DebugMode || Connection.HasDiagnosticCapability(DiagnosticCapabilities.WorldWildEncounters);

    /// <summary>
    /// Gets whether the selected lookup permits trainer locations.
    /// </summary>
    private bool CanShowTrainers => !DebugMode || Connection.HasDiagnosticCapability(DiagnosticCapabilities.WorldTrainerParties);

    /// <summary>
    /// Reuses a loaded game response when it contains every row on the requested display page.
    /// </summary>
    /// <param name="offset">First row of the requested display page.</param>
    /// <param name="start">First row of the response.</param>
    /// <param name="count">Number of rows in the response.</param>
    /// <param name="total">Total number of available locations.</param>
    /// <returns>Whether the display page can be shown without another request.</returns>
    private static bool ContainsLocationPage(int offset, int start, int count, int total)
        => offset >= start && offset < total && Math.Min(total - offset, _locationRows) <= count - (offset - start);

    /// <summary>
    /// Reloads diagnostic locations when the active encounter option changes.
    /// </summary>
    /// <param name="sender">The connection state publishing the change.</param>
    /// <param name="args">The change notification.</param>
    private void HandleConnectionChanged(object? sender, EventArgs args)
    {
        if (_disposed || !DebugMode || ConnectionState.Snapshot.CurrentState?.OverworldEncounters == _observedOverworldMode)
            return;

        _ = InvokeAsync(async () =>
        {
            if (_disposed)
                return;

            await OnParametersSetAsync();
            if (!_disposed)
                StateHasChanged();
        });
    }

    /// <summary>
    /// Loads one bounded wild-occurrence page through the selected lookup channel.
    /// </summary>
    /// <param name="pageIndex">The zero-based result page.</param>
    /// <returns>A task representing the request.</returns>
    private async Task LoadWildOccurrencePageAsync(int pageIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        if (_loadingWildOccurrences)
            return;

        int offset = checked(pageIndex * _locationRows);
        if (!_wildOccurrences.Pending && ContainsLocationPage(offset, _wildWindowStart, _wildOccurrences.Matches.Count, _wildOccurrences.Total))
        {
            _wildOccurrenceError = null;
            _wildOccurrencePagination.Select(pageIndex);
            return;
        }

        CancellationToken cancellationToken = _occurrenceCancellation?.Token ?? CancellationToken.None;
        _loadingWildOccurrences = true;
        _wildOccurrenceError = null;
        try
        {
            WildOccurrenceSearchResponsePayload response = DebugMode
                ? await Connection.SearchDebugWildOccurrencesAsync(Pokemon.Identity.SpeciesId, offset, DebugTarget, DebugEnemyPosition, cancellationToken)
                : await Connection.SearchWildOccurrencesAsync(Recipe ?? throw new InvalidOperationException(Text["Lookup.Fusion.CompletedRunRecipeRequired"]), Pokemon.Identity.SpeciesId, offset, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _wildWindowStart = offset;
            _wildOccurrences = response;
            _wildOccurrencePagination.Select(pageIndex);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException)
        {
            if (!cancellationToken.IsCancellationRequested)
                _wildOccurrenceError = exception.Message;
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
                _loadingWildOccurrences = false;
        }
    }

    /// <summary>
    /// Loads one bounded trainer-occurrence page through the selected lookup channel.
    /// </summary>
    /// <param name="pageIndex">The zero-based result page.</param>
    /// <returns>A task representing the request.</returns>
    private async Task LoadTrainerOccurrencePageAsync(int pageIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        if (_loadingTrainerOccurrences)
            return;

        int offset = checked(pageIndex * _locationRows);
        if (!_trainerOccurrences.Pending && ContainsLocationPage(offset, _trainerWindowStart, _trainerOccurrences.Matches.Count, _trainerOccurrences.Total))
        {
            _trainerOccurrenceError = null;
            _trainerOccurrencePagination.Select(pageIndex);
            return;
        }

        CancellationToken cancellationToken = _occurrenceCancellation?.Token ?? CancellationToken.None;
        _loadingTrainerOccurrences = true;
        _trainerOccurrenceError = null;
        try
        {
            TrainerOccurrenceSearchResponsePayload response = DebugMode
                ? await Connection.SearchDebugTrainerOccurrencesAsync(Pokemon.Identity.SpeciesId, offset, DebugTarget, DebugEnemyPosition, cancellationToken)
                : await Connection.SearchTrainerOccurrencesAsync(Recipe ?? throw new InvalidOperationException(Text["Lookup.Fusion.CompletedRunRecipeRequired"]), Pokemon.Identity.SpeciesId, offset, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _trainerWindowStart = offset;
            _trainerOccurrences = response;
            _trainerOccurrencePagination.Select(pageIndex);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException)
        {
            if (!cancellationToken.IsCancellationRequested)
                _trainerOccurrenceError = exception.Message;
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
                _loadingTrainerOccurrences = false;
        }
    }

    /// <summary>
    /// Loads one bounded fusion-material page through the selected lookup channel.
    /// </summary>
    /// <param name="pageIndex">The zero-based result page.</param>
    /// <returns>A task representing the request.</returns>
    private async Task LoadFusionMaterialPageAsync(int pageIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        if (_loadingFusionMaterials)
            return;

        CancellationToken cancellationToken = _fusionMaterialCancellation?.Token ?? CancellationToken.None;
        _loadingFusionMaterials = true;
        _fusionMaterialError = null;
        await InvokeAsync(StateHasChanged);
        try
        {
            int offset = checked(pageIndex * _fusionMaterialPagination.PageSize);
            FusionMaterialSearchResponsePayload response = DebugMode
                ? await Connection.SearchDebugFusionMaterialsAsync(Pokemon.Identity.SpeciesId, offset, DebugTarget, DebugEnemyPosition, cancellationToken)
                : await Connection.SearchFusionMaterialsAsync(Recipe ?? throw new InvalidOperationException(Text["Lookup.Fusion.CompletedRunRecipeRequired"]), Pokemon.Identity.SpeciesId, offset, cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            _fusionMaterials = response;
            _fusionMaterialPagination.Select(pageIndex);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException)
        {
            _fusionMaterialError = exception.Message;
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                _loadingFusionMaterials = false;
                await InvokeAsync(StateHasChanged);
            }
        }
    }

    /// <summary>
    /// Retries the currently selected fusion-material page.
    /// </summary>
    /// <returns>A task representing the request.</returns>
    private Task RetryFusionMaterialPageAsync()
        => LoadFusionMaterialPageAsync(_fusionMaterialPagination.PageIndex);

    /// <summary>
    /// Loads the preceding fusion-material page.
    /// </summary>
    /// <returns>A task representing the request.</returns>
    private Task PreviousFusionMaterialPageAsync()
        => LoadFusionMaterialPageAsync(_fusionMaterialPagination.PageIndex - 1);

    /// <summary>
    /// Loads the following fusion-material page.
    /// </summary>
    /// <returns>A task representing the request.</returns>
    private Task NextFusionMaterialPageAsync()
        => LoadFusionMaterialPageAsync(_fusionMaterialPagination.PageIndex + 1);

    /// <summary>
    /// Formats the visible fusion-material result range.
    /// </summary>
    /// <returns>The inclusive result range and total.</returns>
    private string GetFusionMaterialRangeText()
    {
        (int first, int last) = _fusionMaterialPagination.GetRange(_fusionMaterials.Total, _fusionMaterials.Matches.Count);
        return Text["Lookup.Fusion.ResultRange", first, last, _fusionMaterials.Total];
    }

    /// <summary>
    /// Formats an authored encounter-table chance.
    /// </summary>
    /// <param name="chance">The percentage chance.</param>
    /// <param name="conditional">Whether the chance assumes a fusion event already triggered.</param>
    /// <returns>The compact percentage label.</returns>
    private string FormatChance(decimal chance, bool conditional)
        => conditional ? Text["Lookup.Card.ChanceWhenFused", chance] : $"{chance:0.##}%";

    /// <summary>
    /// Formats the authored slot or ordered slot pair for a wild occurrence.
    /// </summary>
    /// <param name="occurrence">The represented wild occurrence.</param>
    /// <returns>The compact slot label.</returns>
    private string FormatWildSlots(WildPokemonOccurrenceSnapshot occurrence)
    {
        string first = Text["Prism.Research.TableSlot", occurrence.EncounterType, occurrence.Slot];
        if (occurrence.SecondarySlot is not int second)
            return first;

        string other = Text["Prism.Research.TableSlot", occurrence.SecondaryEncounterType ?? occurrence.EncounterType, second];
        return $"{first} + {other}";
    }

    /// <summary>
    /// Checks for a known source and no evidence that the slot is a derived encounter.
    /// </summary>
    /// <param name="occurrence">The encounter returned by the game.</param>
    /// <returns>Whether only one authored source is present.</returns>
    private static bool IsSingleWildSlot(WildPokemonOccurrenceSnapshot occurrence)
    {
        return !string.IsNullOrWhiteSpace(occurrence.SourceSpeciesId)
            && !string.IsNullOrWhiteSpace(occurrence.SourceSpeciesName)
            && occurrence.SecondarySourceSpeciesId is null && occurrence.SecondarySlot is null
            && occurrence.SecondarySourceSpeciesName is null && string.IsNullOrEmpty(occurrence.SecondaryEncounterType)
            && occurrence.FusionChancePercent is null && occurrence.Origin is null;
    }

    /// <summary>
    /// Checks that the current Pokémon is the slot's own source.
    /// </summary>
    /// <param name="occurrence">The encounter returned by the game.</param>
    /// <returns>Whether the source matches the viewed species.</returns>
    private bool IsDirectWildSlot(WildPokemonOccurrenceSnapshot occurrence)
        => IsSingleWildSlot(occurrence) && occurrence.SourceSpeciesId == Pokemon.Identity.SpeciesId;

    /// <summary>
    /// Labels confirmed partner relationships and derived encounters.
    /// </summary>
    /// <param name="occurrence">The reported wild encounter.</param>
    /// <returns>The compact description shown next to the route.</returns>
    private string WildSourceLabel(WildPokemonOccurrenceSnapshot occurrence)
    {
        if (IsDirectWildSlot(occurrence))
            return Text["Prism.Research.WildSlot"];

        bool hasPair = occurrence.SecondarySlot is not null && !string.IsNullOrEmpty(occurrence.SecondarySourceSpeciesId);
        if ((hasPair || IsSingleWildSlot(occurrence)) && !string.IsNullOrWhiteSpace(occurrence.SourceSpeciesId)
            && !string.IsNullOrWhiteSpace(occurrence.SourceSpeciesName) && Overview.CombatPartner?.SpeciesId == occurrence.SourceSpeciesId)
            return Text["Lookup.Card.TrainerPartnerOf", occurrence.SourceSpeciesName];

        return hasPair ? Text["Prism.Research.ChanceFusion"] : occurrence.SourceSpeciesName;
    }

    /// <summary>
    /// Formats the encounter mechanic and its fusion roll without implying a material-pair probability.
    /// </summary>
    /// <param name="occurrence">The derived wild occurrence.</param>
    /// <returns>The localized mechanic and fusion-roll percentage.</returns>
    private string FormatWildFusionOrigin(WildPokemonOccurrenceSnapshot occurrence)
    {
        string mechanic = occurrence.Origin?.StartsWith(_overworldOriginPrefix, StringComparison.Ordinal) == true
            ? Text["Lookup.Areas.FusionOrigin.Overworld"]
            : Text["Lookup.Areas.FusionOrigin.Standard"];

        return Text["Lookup.Areas.FusionChance", mechanic, occurrence.FusionChancePercent.GetValueOrDefault()];
    }

    /// <summary>
    /// Formats one authored wild-encounter level or level range.
    /// </summary>
    /// <param name="minimumLevel">The minimum encounter level.</param>
    /// <param name="maximumLevel">The maximum encounter level.</param>
    /// <returns>The compact level label.</returns>
    private string FormatLevelRange(int minimumLevel, int maximumLevel)
        => minimumLevel == maximumLevel ? Text["Lookup.Card.LevelValue", minimumLevel] : Text["Lookup.Card.LevelRange", minimumLevel, maximumLevel];
}
