using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Ironmon.Tracker.App.Components.Lookup.Areas;

/// <summary>
/// Presents lazily loaded area progress for an active or archived run.
/// </summary>
public partial class AreaLookupExplorer : IDisposable
{
    private const int _pageSize = TrackerProtocol.AreaLookupPageSize;
    private const string _summaryRequestKey = "summary";
    private const string _grassEnvironment = "grass";
    private const string _caveEnvironment = "cave";
    private const string _waterEnvironment = "water";
    private const string _fishingEnvironment = "fishing";
    private const string _crossEnvironment = "cross";
    private const string _scrollFunction = "ironmonTrackerUi.scrollLookup";
    private ElementReference _lookupElement;
    private string? _pendingScrollKey;
    private static readonly AreaContentCategory[] _categories = [AreaContentCategory.Encounter, AreaContentCategory.Trainer, AreaContentCategory.Item];
    private readonly Dictionary<string, AreaLookupDetailResponsePayload> _details = [];
    private readonly Dictionary<string, PaginationState> _detailPagination = [];
    private readonly Dictionary<string, string> _detailErrors = [];
    private readonly HashSet<string> _expandedAreas = [];
    private readonly HashSet<string> _expandedEnvironments = [];
    private readonly HashSet<string> _loadingDetails = [];
    private readonly LatestRequestCoordinator<string> _detailRequests = new();
    private readonly LatestRequestCoordinator<string> _summaryRequests = new();
    private readonly Dictionary<AreaContentCategory, int> _directoryPages = [];
    private readonly Dictionary<AreaContentCategory, string> _selectedAreas = [];

    private readonly PaginationState _areaPagination = new(_pageSize);
    private IReadOnlyList<AreaSummaryPayload> _areas = [];
    private AreaContentCategory _selectedCategory = AreaContentCategory.Encounter;
    private string? _observedSourceKey;
    private string? _error;
    private bool _loadingSummaries;
    private string? _selectedPokemonId;
    private string? _selectedTrainerId;
    private string? _returnEntryId;
    private AreaEncounterSpecies? _selectedEncounter;
    private long _observedAbilityRevision;
    private string? _observedCatchPartnerRevision;

    /// <summary>
    /// Gets the disclosed encounter identity for live lookup configurations that permit only independent tools.
    /// </summary>
    private PokemonSearchMatch? _selectedEncounterMatch => _selectedEncounter is { } member
        ? new PokemonSearchMatch { SpeciesId = member.SpeciesId, SpeciesName = member.Name, Fusion = member.Fusion }
        : null;

    /// <summary>
    /// Gets whether species lookup is available under the existing Diagnostic Tools rules or an archive.
    /// </summary>
    private bool CanLookupPokemon => Recipe is not null || TrackerDiagnosticCapabilityRules.CanUseActivePokemonLookup(Connection);

    /// <summary>
    /// Gets whether the current source authorizes trainer ability information.
    /// </summary>
    private bool CanViewTrainerAbilities => Recipe is not null || Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonAllActive) && Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonAbilities);

    /// <summary>
    /// Gets whether the current source authorizes trainer move information.
    /// </summary>
    private bool CanViewTrainerMoves => Recipe is not null || Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonAllActive) && Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonMoveAccess);

    /// <summary>
    /// Gets or initializes the active game request client.
    /// </summary>
    [Inject]
    private TrackerRequestClient Connection { get; set; } = null!;

    /// <summary>
    /// Gets the browser runtime used to keep the new page's section visible.
    /// </summary>
    [Inject]
    private IJSRuntime JavaScript { get; set; } = null!;

    /// <summary>
    /// Gets or initializes tracker-owned area discovery persistence.
    /// </summary>
    [Inject]
    private AreaDiscoveryStore Discoveries { get; set; } = null!;

    /// <summary>
    /// Gets observed encounter abilities and catch-confirmed partnership revisions for the active run.
    /// </summary>
    [Inject]
    private TrackerKnowledgeStore Knowledge { get; set; } = null!;

    /// <summary>
    /// Gets or initializes tracker-owned diagnostic access.
    /// </summary>
    [Inject]
    private DiagnosticAccessService AccessService { get; set; } = null!;

    /// <summary>
    /// Gets or sets the archived recipe, or null for the active run.
    /// </summary>
    [Parameter]
    public CompletedRunRecipePayload? Recipe { get; set; }

    /// <summary>
    /// Gets or sets the stable key identifying the selected lookup source.
    /// </summary>
    [Parameter]
    public required string SourceKey { get; set; }

    /// <summary>
    /// Gets or sets the connected map for the live directory, or null when unavailable.
    /// </summary>
    [Parameter]
    public int? CurrentMapId { get; set; }

    /// <summary>
    /// Gets or sets the selected run identifier.
    /// </summary>
    [Parameter]
    public required string RunId { get; set; }

    /// <summary>
    /// Gets or sets the connected game installation directory.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets a parent-controlled category, or null to expose the component's own category tabs.
    /// </summary>
    [Parameter]
    public AreaContentCategory? FixedCategory { get; set; }

    /// <summary>
    /// Gets or sets whether the component's own category tabs are shown.
    /// </summary>
    [Parameter]
    public bool ShowCategoryTabs { get; set; } = true;

    /// <summary>
    /// Gets the number of areas represented by the current category.
    /// </summary>
    private int VisibleAreaCount => _areas.Count(area => GetTotal(area) > 0);

    /// <summary>
    /// Gets whether the directory has separate slot and fusion counts.
    /// </summary>
    private bool ShowEncounterColumns
        => _selectedCategory == AreaContentCategory.Encounter && _areas.Any(area => GetTotal(area) > 0 && area.EncounterSlotTotal is not null);

    /// <summary>
    /// Removes tracker discovery subscriptions when the component is disposed.
    /// </summary>
    public void Dispose()
    {
        UpdateNavigation?.Unregister(UpdateNavigationKey);
        Discoveries.Changed -= HandleDiscoveryChanged;
        Knowledge.Changed -= HandleEncounterKnowledgeChanged;
        AccessService.Changed -= HandleDiagnosticAccessChanged;
        _summaryRequests.Dispose();
        _detailRequests.Dispose();
        _controlRequests.Dispose();
    }

    /// <summary>
    /// Subscribes to tracker-owned discoveries received regardless of the visible page.
    /// </summary>
    protected override void OnInitialized()
    {
        _observedAbilityRevision = Knowledge.AbilityRevision;
        _observedCatchPartnerRevision = Knowledge.CatchPartnerRevision;
        Knowledge.Changed += HandleEncounterKnowledgeChanged;
        Discoveries.Changed += HandleDiscoveryChanged;
        AccessService.Changed += HandleDiagnosticAccessChanged;
    }

    /// <summary>
    /// Returns the changed page to the beginning of its area or encounter environment.
    /// </summary>
    /// <param name="firstRender">Whether the component has just been rendered for the first time.</param>
    /// <returns>A task representing optional scroll adjustment.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_pendingScrollKey is null)
            return;

        string key = _pendingScrollKey;
        _pendingScrollKey = null;
        try
        {
            await JavaScript.InvokeVoidAsync(_scrollFunction, _lookupElement, key);
        }
        catch (JSDisconnectedException)
        {
        }
    }

    /// <summary>
    /// Reloads compact summaries when the selected run changes.
    /// </summary>
    /// <returns>A task representing summary loading.</returns>
    protected override async Task OnParametersSetAsync()
    {
        UpdateNavigation?.Register(UpdateNavigationKey, CaptureUpdateNavigation);
        AreaContentCategory desiredCategory = FixedCategory ?? _selectedCategory;
        bool sourceChanged = _observedSourceKey != SourceKey;
        bool categoryChanged = desiredCategory != _selectedCategory;
        if (!sourceChanged && !categoryChanged)
        {
            if (_observedControls != ControlsEnabled)
            {
                _observedControls = ControlsEnabled;
                await RefreshSelectedControls();
            }

            await ResumeEncounterArea();
            return;
        }

        if (sourceChanged)
        {
            _observedSourceKey = SourceKey;
            _areas = [];
            _details.Clear();
            _detailPagination.Clear();
            _detailErrors.Clear();
            _expandedEnvironments.Clear();
            _fusionLists.Clear();
            _directoryPages.Clear();
            _selectedAreas.Clear();
            _expandedAreas.Clear();
            _areaPagination.Reset();
        }

        await SelectCategory(desiredCategory);
        await RestoreUpdateNavigationAsync();
        await ResumeEncounterArea();
    }

    /// <summary>
    /// Opens the existing species explorer while retaining the area list and its selections.
    /// </summary>
    /// <param name="trainerId">The trainer entry to return to.</param>
    /// <param name="speciesId">The disclosed trainer species to look up.</param>
    private void OpenPokemon(string trainerId, string speciesId)
    {
        if (CanLookupPokemon)
        {
            _selectedPokemonId = speciesId;
            _returnEntryId = trainerId;
            _pendingScrollKey = string.Empty;
        }
    }

    /// <summary>
    /// Opens a disclosed encounter or partner while preserving the area and its scroll position.
    /// </summary>
    /// <param name="entryId">The encounter row to return to.</param>
    /// <param name="member">The species identity disclosed by that row.</param>
    private void OpenEncounterPokemon(string entryId, AreaEncounterSpecies member)
    {
        _selectedEncounter = member;
        _selectedPokemonId = member.SpeciesId;
        _returnEntryId = entryId;
        _pendingScrollKey = string.Empty;
    }

    /// <summary>
    /// Returns to the retained trainer or encounter entry.
    /// </summary>
    private void ClosePokemon()
    {
        _selectedPokemonId = null;
        _selectedEncounter = null;
        _pendingScrollKey = _returnEntryId;
        _returnEntryId = null;
    }

    /// <summary>
    /// Selects an area content category and closes groups from the previous category.
    /// </summary>
    /// <param name="category">The selected category.</param>
    private async Task SelectCategory(AreaContentCategory category)
    {
        _directoryPages[_selectedCategory] = _areaPagination.PageIndex;
        if (_expandedAreas.FirstOrDefault() is string previous)
        {
            _selectedAreas[_selectedCategory] = previous;
        }
        else
        {
            _selectedAreas.Remove(_selectedCategory);
        }


        ResetAreaNavigation();
        _selectedCategory = category;
        _observedControls = ControlsEnabled;
        _areaPagination.Select(_directoryPages.GetValueOrDefault(category));
        _expandedAreas.Clear();
        await LoadSummariesAsync(true);
        if (_selectedCategory == category && _selectedAreas.TryGetValue(category, out string? selected) && _expandedAreas.Count == 0 && GetVisibleAreas().Any(area => area.AreaId == selected))
            await ToggleAreaAsync(selected);
    }

    /// <summary>
    /// Expands or collapses an area, loading its selected category on first expansion.
    /// </summary>
    /// <param name="areaId">The stable logical area identifier.</param>
    /// <returns>A task representing optional detail loading.</returns>
    private async Task ToggleAreaAsync(string areaId)
    {
        if (_selectedTrainerId is not null && _expandedAreas.Contains(areaId))
        {
            _pendingScrollKey = _selectedTrainerId;
            _selectedTrainerId = null;
            return;
        }

        ClearControls();
        if (!_expandedAreas.Contains(areaId))
            _expandedAreas.Clear();

        if (!_expandedAreas.Add(areaId))
        {
            _expandedAreas.Remove(areaId);
            return;
        }

        string key = GetDetailKey(areaId);
        if (!_details.ContainsKey(key) && !_loadingDetails.Contains(key))
            await LoadAreaDetailsAsync(areaId, Recipe is null);

        if (_selectedCategory != AreaContentCategory.Encounter || !IsExpanded(areaId) || !_details.TryGetValue(key, out var index))
            return;

        if (EncounterNavigation is not null && Recipe is null)
            EncounterNavigation.Selection = (RunId, areaId);

        if (index.EncounterEnvironments.FirstOrDefault() is { } first && !index.EncounterEnvironments.Any(item => IsEnvironmentExpanded(areaId, item.Key)))
        {
            await ToggleEnvironmentAsync(areaId, first.Key);
        }
        else
        {
            await RefreshSelectedControls();
        }
    }

    /// <summary>
    /// Loads one selected area category into the component cache.
    /// </summary>
    /// <param name="areaId">The stable logical area identifier.</param>
    /// <param name="forceRefresh">Whether to bypass the connection cache.</param>
    /// <param name="encounterEnvironment">The encounter environment to page, or null to load its index.</param>
    /// <param name="requestedPage">The page to select only after its response succeeds, or null to refresh the current page.</param>
    /// <returns>A task representing detail loading.</returns>
    private async Task LoadAreaDetailsAsync(string areaId, bool forceRefresh, string? encounterEnvironment = null, int? requestedPage = null)
    {
        string key = GetDetailKey(areaId, encounterEnvironment);
        AreaContentCategory category = _selectedCategory;
        CompletedRunRecipePayload? recipe = Recipe;
        LatestRequestLease<string> request = _detailRequests.Begin(key);
        _loadingDetails.Add(key);
        _detailErrors.Remove(key);
        try
        {
            (int offset, int limit) = EncounterBounds(areaId, encounterEnvironment, requestedPage);
            AreaLookupDetailResponsePayload response = await Connection.GetAreaDetailsAsync(areaId, category, recipe, forceRefresh, request.CancellationToken, encounterEnvironment, offset, limit);
            if (!request.IsCurrent)
                return;

            _details[key] = response;
            if (_selectedEncounter is { } selected && _returnEntryId is { } entryId
                && response.EncounterBattleSets.ContainsKey(entryId))
            {
                _selectedEncounter = FindEncounterMember(response, entryId, selected.SpeciesId);
                if (_selectedEncounter is null)
                    ClosePokemon();
            }
            if (requestedPage is int page)
            {
                GetDetailPagination(areaId, encounterEnvironment).Select(page);
                _pendingScrollKey = key;
            }

            if (category != AreaContentCategory.Encounter || encounterEnvironment is not null)
                GetDetailPagination(areaId, encounterEnvironment).Clamp(EncounterListCount(response));

            if (encounterEnvironment is not null && ControlsEnabled && IsEnvironmentExpanded(areaId, encounterEnvironment))
                await LoadControls(response);
        }
        catch (OperationCanceledException) when (request.CancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (IsExpectedRequestException(exception))
        {
            if (request.IsCurrent)
                _detailErrors[key] = exception.Message;
        }
        finally
        {
            if (request.Complete())
                _loadingDetails.Remove(key);
        }
    }

    /// <summary>
    /// Loads the selected category's area list and tracker-owned completion counts.
    /// </summary>
    /// <param name="forceRefresh">Whether to request the game area list again.</param>
    /// <returns>A task representing the area-list request.</returns>
    private async Task LoadSummariesAsync(bool forceRefresh)
    {
        LatestRequestLease<string> request = _summaryRequests.Begin(_summaryRequestKey);
        AreaContentCategory category = _selectedCategory;
        CompletedRunRecipePayload? recipe = Recipe;

        _loadingSummaries = true;
        _error = null;
        try
        {
            AreaLookupSummaryResponsePayload response = await Connection.GetAreaSummariesAsync(category, recipe, forceRefresh, request.CancellationToken);
            if (!request.IsCurrent)
                return;

            _areas = response.Areas;
            _areaPagination.Clamp(GetVisibleAreas().Count);
        }
        catch (OperationCanceledException) when (request.CancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (IsExpectedRequestException(exception))
        {
            if (request.IsCurrent)
                _error = exception.Message;
        }
        finally
        {
            if (request.Complete())
                _loadingSummaries = false;
        }
    }

    /// <summary>
    /// Releases the previous area's requests, nested trainer Pokémon detail and scroll target on navigation.
    /// </summary>
    private void ResetAreaNavigation()
    {
        ClearControls();
        _selectedTrainerId = null;
        _selectedPokemonId = null;
        _returnEntryId = null;
        _selectedEncounter = null;
        _pendingScrollKey = null;
        _summaryRequests.CancelAll();
        _loadingSummaries = false;
        CancelDetailRequests();
    }

    /// <summary>
    /// Cancels every in-flight area-detail request and clears its loading state.
    /// </summary>
    private void CancelDetailRequests()
    {
        _detailRequests.CancelAll();
        _loadingDetails.Clear();
    }

    /// <summary>
    /// Refreshes visible encounter pages when a catch or an observed ability changes what they can reveal.
    /// </summary>
    /// <param name="sender">The run knowledge store.</param>
    /// <param name="args">The empty change arguments.</param>
    private void HandleEncounterKnowledgeChanged(object? sender, EventArgs args)
    {
        if (Recipe is not null || (_observedAbilityRevision == Knowledge.AbilityRevision
            && _observedCatchPartnerRevision == Knowledge.CatchPartnerRevision))
            return;

        _ = InvokeAsync(async () =>
        {
            long abilityRevision = Knowledge.AbilityRevision;
            string? pairRevision = Knowledge.CatchPartnerRevision;
            if (_observedAbilityRevision == abilityRevision && _observedCatchPartnerRevision == pairRevision)
                return;

            bool abilitiesChanged = _observedAbilityRevision != abilityRevision && !CanViewTrainerAbilities;
            bool pairChanged = _observedCatchPartnerRevision != pairRevision
                && !(Connection.HasDiagnosticCapability(DiagnosticCapabilities.WorldWildEncounters)
                    && Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonAllActive)
                    && Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonOverview));
            _observedAbilityRevision = abilityRevision;
            _observedCatchPartnerRevision = pairRevision;
            if (!abilitiesChanged && !pairChanged)
                return;

            foreach ((string key, AreaLookupDetailResponsePayload page) in _details.ToArray())
            {
                if (page.EncounterEnvironment is { } environment
                    && (pairChanged || !_expandedAreas.Contains(page.AreaId) || !IsEnvironmentExpanded(page.AreaId, environment)))
                    _details.Remove(key);
            }

            if (_selectedCategory != AreaContentCategory.Encounter || Knowledge.RunId != RunId)
                return;

            // Restoring a save can also withdraw a previously confirmed partner.
            if (pairChanged && _selectedEncounter?.Partner == true)
                ClosePokemon();

            Task[] requests = [.. from area in _expandedAreas from environment in _updateEnvironments
                where IsEnvironmentExpanded(area, environment)
                select LoadAreaDetailsAsync(area, true, environment)];
            StateHasChanged();
            await Task.WhenAll(requests);
            StateHasChanged();
        });
    }

    /// <summary>
    /// Refreshes counts and an expanded matching area after background discovery persistence.
    /// </summary>
    /// <param name="sender">The discovery store.</param>
    /// <param name="args">The persisted discovery change.</param>
    private void HandleDiscoveryChanged(object? sender, AreaDiscoveryChangedEventArgs args)
    {
        if (args.RunId != RunId)
            return;

        _ = InvokeAsync(async () =>
        {
            await LoadSummariesAsync(false);
            if (args.Category == _selectedCategory && _expandedAreas.Contains(args.AreaId) && !_loadingDetails.Contains(GetDetailKey(args.AreaId)))
            {
                RemoveEncounterEnvironmentDetails(args.AreaId);
                await LoadAreaDetailsAsync(args.AreaId, true);
                if (_selectedCategory == AreaContentCategory.Encounter && _details.TryGetValue(GetDetailKey(args.AreaId), out AreaLookupDetailResponsePayload? index))
                {
                    foreach (AreaEncounterEnvironmentPayload environment in index.EncounterEnvironments)
                    {
                        if (IsEnvironmentExpanded(args.AreaId, environment.Key))
                            await LoadAreaDetailsAsync(args.AreaId, true, environment.Key);
                    }
                }
            }

            StateHasChanged();
        });
    }

    /// <summary>
    /// Removes cached active-run details immediately after diagnostic access changes.
    /// </summary>
    /// <param name="sender">The diagnostic-access service.</param>
    /// <param name="args">The empty change arguments.</param>
    private void HandleDiagnosticAccessChanged(object? sender, EventArgs args)
    {
        if (Recipe is not null)
            return;

        ClearControls();
        _selectedPokemonId = null;
        _selectedEncounter = null;
        _returnEntryId = null;
        CancelDetailRequests();
        _details.Clear();
        _detailPagination.Clear();
        _detailErrors.Clear();
        _selectedAreas.Clear();
        _expandedAreas.Clear();
        _expandedEnvironments.Clear();
        _ = InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// Resolves the location and reciprocal partner for the current observation.
    /// </summary>
    /// <returns>The selected species with its available labels, or null when no observation is open.</returns>
    private (AreaEncounterSpecies Member, string? Location, string? PartnerName)? GetSelectedObservation()
    {
        if (_selectedEncounter is not { } member)
            return null;

        var source = GetDirectoryRows().FirstOrDefault(row => row.Expanded && row.SelectedEnvironment is not null);
        string? location = source.SelectedEnvironment is { } environment
            ? $"{source.Summary.Name} · {GetEnvironmentName(environment.Key)}"
            : null;
        string? partnerName = source.Page?.CatchPartners.GetValueOrDefault(member.SpeciesId)?.SpeciesName;
        if (member.Partner && source.Page is { } page && _returnEntryId is { } entryId)
        {
            var encounter = page.Encounters.FirstOrDefault(entry => entry.EntryId == entryId);
            var fusion = page.EncounterFusions.FirstOrDefault(entry => entry.EntryId == entryId);
            partnerName = AreaEncounterSpecies.From(encounter, fusion, null)?.Name;
        }

        return (member, location, partnerName);
    }

    /// <summary>
    /// Resolves the selected environment and its cached page for each displayed area.
    /// </summary>
    /// <returns>Directory rows with the expansion and loading context for the current page.</returns>
    private IEnumerable<(AreaSummaryPayload Summary, bool Expanded, AreaEncounterEnvironmentPayload? SelectedEnvironment, string EnvironmentKey, AreaLookupDetailResponsePayload? Page)> GetDirectoryRows()
    {
        foreach (AreaSummaryPayload area in GetPagedAreas(GetVisibleAreas()))
        {
            bool expanded = IsExpanded(area.AreaId);
            AreaEncounterEnvironmentPayload? active = null;
            if (expanded && _selectedCategory == AreaContentCategory.Encounter && _details.TryGetValue(GetDetailKey(area.AreaId), out var detail))
                active = detail.EncounterEnvironments.FirstOrDefault(item => IsEnvironmentExpanded(area.AreaId, item.Key));

            string key = GetDetailKey(area.AreaId, active?.Key);
            yield return (area, expanded, active, key, active is null ? null : _details.GetValueOrDefault(key));
        }
    }

    /// <summary>
    /// Gets areas containing at least one entry in the selected category.
    /// </summary>
    /// <returns>The visible area summaries.</returns>
    private IReadOnlyList<AreaSummaryPayload> GetVisibleAreas()
        => [.. _areas.Where(area => GetTotal(area) > 0).OrderByDescending(IsCurrentArea)];

    /// <summary>
    /// Identifies the active map without pinning a live location in the archive.
    /// </summary>
    /// <param name="area">The directory entry.</param>
    /// <returns>Whether the live map belongs to this area.</returns>
    private bool IsCurrentArea(AreaSummaryPayload area)
        => Recipe is null && CurrentMapId is int map && area.MapIds.Contains(map);

    /// <summary>
    /// Gets the current ten-area page.
    /// </summary>
    /// <param name="areas">All visible areas.</param>
    /// <returns>The areas on the selected page.</returns>
    private IReadOnlyList<AreaSummaryPayload> GetPagedAreas(IReadOnlyList<AreaSummaryPayload> areas)
        => _expandedAreas.Count > 0 ? [.. areas.Where(area => IsExpanded(area.AreaId))] : _areaPagination.GetPage(areas);

    /// <summary>
    /// Selects the visible trainer cards and keeps the area pager within the available pages.
    /// </summary>
    /// <param name="areaId">The directory entry owning the pager.</param>
    /// <param name="detail">The loaded details for this area.</param>
    /// <returns>The trainer page and its navigation state, or null for a different category.</returns>
    private (IReadOnlyList<AreaTrainerEntryPayload> Entries, PaginationState Pagination, int PageCount)? GetTrainerPage(string areaId, AreaLookupDetailResponsePayload detail)
    {
        if (_selectedCategory != AreaContentCategory.Trainer)
            return null;

        var pages = GetTrainerPages(detail.Trainers);
        PaginationState pagination = GetDetailPagination(areaId);
        pagination.Clamp(pages.Count);
        return (pages[pagination.PageIndex], pagination, pages.Count);
    }

    /// <summary>
    /// Groups complete trainer cards by the number of two-column party rows that fit in the viewport.
    /// </summary>
    /// <param name="trainers">The trainers in the selected area, in display order.</param>
    /// <returns>Pages of intact parties, including one empty page when the area has no trainers.</returns>
    private List<List<AreaTrainerEntryPayload>> GetTrainerPages(IReadOnlyList<AreaTrainerEntryPayload> trainers)
    {
        const int cardGap = 10;
        const int pagerHeight = 53;
        int available = Recipe is null ? 572 : 518;
        int totalHeight = -cardGap;
        int pageHeight = -cardGap;
        List<List<AreaTrainerEntryPayload>> pages = [[]];
        foreach (AreaTrainerEntryPayload trainer in trainers)
        {
            int height = GetTrainerCardHeight(trainer) + cardGap;
            totalHeight += height;
            if (pageHeight + height > available && pages[^1].Count > 0)
            {
                pages.Add([]);
                pageHeight = -cardGap;
            }
            pages[^1].Add(trainer);
            pageHeight += height;
        }

        if (pages.Count > 1 && totalHeight <= available + pagerHeight)
            return [[.. trainers]];

        if (pages.Count > 1 && pages[^1].Count == 1 && pages[^2].Count > 2)
        {
            AreaTrainerEntryPayload previous = pages[^2][^1];
            if (pageHeight + GetTrainerCardHeight(previous) + cardGap <= available)
            {
                pages[^2].RemoveAt(pages[^2].Count - 1);
                pages[^1].Insert(0, previous);
            }
        }
        return pages;
    }

    /// <summary>
    /// Estimates the height of a trainer card at the standard two-column width.
    /// </summary>
    /// <param name="trainer">The trainer whose party will be displayed.</param>
    /// <returns>The height of the heading and party rows in logical pixels.</returns>
    private static int GetTrainerCardHeight(AreaTrainerEntryPayload trainer)
    {
        const int rowHeight = 76;
        const int headingHeight = 55;
        int size = trainer.DetailsRevealed && trainer.Party.Count > 0 ? trainer.Party.Count : trainer.PartySize;
        return headingHeight + rowHeight * Math.Max(1, (size + 1) / 2);
    }

    /// <summary>
    /// Gets the current detail page for one expanded area.
    /// </summary>
    /// <typeparam name="T">The area-entry type.</typeparam>
    /// <param name="areaId">The stable logical area identifier.</param>
    /// <param name="entries">All entries in the selected category.</param>
    /// <returns>The entries on the selected page.</returns>
    private IReadOnlyList<T> GetPagedEntries<T>(string areaId, IReadOnlyList<T> entries)
    {
        return GetDetailPagination(areaId).GetPage(entries);
    }

    /// <summary>
    /// Selects an area summary page and returns to the top of the list.
    /// </summary>
    /// <param name="index">The zero-based page index.</param>
    private void SelectAreaPage(int index)
    {
        _areaPagination.Select(index);
        _pendingScrollKey = string.Empty;
    }

    /// <summary>
    /// Selects a local entry page or requests a page of encounters for an expanded area.
    /// </summary>
    /// <param name="areaId">The stable logical area identifier.</param>
    /// <param name="index">The zero-based page index.</param>
    /// <param name="encounterEnvironment">The encounter environment being paged, or null for a local category page.</param>
    /// <returns>A task representing the page change.</returns>
    private async Task SelectDetailPage(string areaId, int index, string? encounterEnvironment = null)
    {
        string key = GetDetailKey(areaId, encounterEnvironment);
        PaginationState pagination = GetDetailPagination(areaId, encounterEnvironment);
        if (_loadingDetails.Contains(key) || index == pagination.PageIndex)
            return;

        if (_selectedCategory == AreaContentCategory.Encounter)
        {
            await LoadAreaDetailsAsync(areaId, false, encounterEnvironment, index);
        }
        else
        {
            _selectedTrainerId = null;
            pagination.Select(index);
            _pendingScrollKey = key;
        }
    }

    /// <summary>
    /// Gets or creates pagination for one area and selected category.
    /// </summary>
    /// <param name="areaId">The stable logical area identifier.</param>
    /// <param name="encounterEnvironment">The encounter environment being paged, or null for the category page.</param>
    /// <returns>The area's detail pagination.</returns>
    private PaginationState GetDetailPagination(string areaId, string? encounterEnvironment = null)
    {
        string key = GetDetailKey(areaId, encounterEnvironment);
        bool fusionList = encounterEnvironment is not null && _fusionLists.Contains(GetEnvironmentKey(areaId, encounterEnvironment));
        if (fusionList)
            key += _fusionListSuffix;
        if (_detailPagination.TryGetValue(key, out PaginationState? pagination))
            return pagination;

        pagination = new PaginationState(_selectedCategory switch
        {
            AreaContentCategory.Item => 7,
            AreaContentCategory.Trainer => 1,
            AreaContentCategory.Encounter => EncounterPageSize(Recipe is not null, fusionList, SlotBoundary(areaId, encounterEnvironment)),
            _ => _pageSize
        });

        _detailPagination.Add(key, pagination);
        return pagination;
    }

    /// <summary>
    /// Gets the total number of entries represented by one detail response.
    /// </summary>
    /// <param name="detail">The selected area detail.</param>
    /// <returns>The selected category's entry count.</returns>
    private static int GetDetailEntryCount(AreaLookupDetailResponsePayload detail)
    {
        return detail.Category switch
        {
            AreaContentCategory.Trainer => detail.TotalCount > 0 ? detail.TotalCount : detail.Trainers.Count,
            AreaContentCategory.Encounter => detail.TotalCount > 0 ? detail.TotalCount : detail.Encounters.Count,
            AreaContentCategory.Item => detail.TotalCount > 0 ? detail.TotalCount : detail.Items.Count,
            _ => 0
        };
    }

    /// <summary>
    /// Gets the entry total for the selected category.
    /// </summary>
    /// <param name="area">The area summary.</param>
    /// <returns>The entry total.</returns>
    private int GetTotal(AreaSummaryPayload area)
    {
        return _selectedCategory switch
        {
            AreaContentCategory.Trainer => area.TrainerTotal,
            AreaContentCategory.Encounter => area.EncounterTotal,
            AreaContentCategory.Item => area.ItemTotal,
            _ => 0
        };
    }

    /// <summary>
    /// Gets the localized category name.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <returns>The category name.</returns>
    private string GetCategoryName(AreaContentCategory category)
    {
        return category switch
        {
            AreaContentCategory.Trainer => Text["Lookup.Areas.Trainers"],
            AreaContentCategory.Encounter => Text["Lookup.Areas.Encounters"],
            AreaContentCategory.Item => Text["Lookup.Areas.Items"],
            _ => string.Empty
        };
    }

    /// <summary>
    /// Gets whether an area is expanded in the selected category.
    /// </summary>
    /// <param name="areaId">The stable logical area identifier.</param>
    /// <returns>Whether the area is expanded.</returns>
    private bool IsExpanded(string areaId)
        => _expandedAreas.Contains(areaId);

    /// <summary>
    /// Expands or collapses one environment within an area.
    /// </summary>
    /// <param name="areaId">The stable area identifier.</param>
    /// <param name="environment">The stable environment key.</param>
    /// <returns>A task representing optional environment loading.</returns>
    private async Task ToggleEnvironmentAsync(string areaId, string environment)
    {
        string key = GetEnvironmentKey(areaId, environment);
        if (_expandedEnvironments.Contains(key))
            return;

        ClearControls();
        foreach (string previous in _updateEnvironments)
            _expandedEnvironments.Remove(GetEnvironmentKey(areaId, previous));
        _expandedEnvironments.Add(key);

        string detailKey = GetDetailKey(areaId, environment);
        if (!_details.ContainsKey(detailKey) && !_loadingDetails.Contains(detailKey))
        {
            await LoadAreaDetailsAsync(areaId, Recipe is null, environment);
        }
        else
        {
            await RefreshSelectedControls();
        }
    }

    /// <summary>
    /// Removes environment pages whose possible-fusion set may have changed after a discovery.
    /// </summary>
    /// <param name="areaId">The stable area identifier.</param>
    private void RemoveEncounterEnvironmentDetails(string areaId)
    {
        string indexKey = GetDetailKey(areaId);
        string[] keys = [.. _details.Keys.Where(key => key.StartsWith(indexKey, StringComparison.Ordinal) && key != indexKey)];
        foreach (string key in keys)
        {
            _details.Remove(key);
            _detailErrors.Remove(key);
        }
    }

    /// <summary>
    /// Gets whether one environment is expanded.
    /// </summary>
    /// <param name="areaId">The stable area identifier.</param>
    /// <param name="environment">The stable environment key.</param>
    /// <returns>Whether the environment is expanded.</returns>
    private bool IsEnvironmentExpanded(string areaId, string environment)
        => _expandedEnvironments.Contains(GetEnvironmentKey(areaId, environment));

    /// <summary>
    /// Builds the expansion key for one area environment.
    /// </summary>
    /// <param name="areaId">The stable area identifier.</param>
    /// <param name="environment">The stable environment key.</param>
    /// <returns>The expansion key.</returns>
    private string GetEnvironmentKey(string areaId, string environment)
        => $"{SourceKey}:{areaId}:{environment}";

    /// <summary>
    /// Gets a localized broad environment name.
    /// </summary>
    /// <param name="environment">The stable environment key.</param>
    /// <returns>The localized name.</returns>
    private string GetEnvironmentName(string environment)
    {
        return environment switch
        {
            _grassEnvironment => Text["Lookup.Areas.Environment.Grass"],
            _caveEnvironment => Text["Lookup.Areas.Environment.Cave"],
            _waterEnvironment => Text["Lookup.Areas.Environment.Water"],
            _fishingEnvironment => Text["Lookup.Areas.Environment.Fishing"],
            _crossEnvironment => Text["Lookup.Areas.Environment.Cross"],
            _ => Text["Lookup.Areas.Environment.Special"]
        };
    }

    /// <summary>
    /// Gets the outline icon for a broad encounter environment.
    /// </summary>
    /// <param name="environment">The stable environment key.</param>
    /// <returns>The environment's shared icon.</returns>
    private static UiIconKind GetEnvironmentIcon(string environment)
    {
        return environment switch
        {
            _grassEnvironment => UiIconKind.Sprout,
            _caveEnvironment => UiIconKind.Mountain,
            _waterEnvironment => UiIconKind.Waves,
            _fishingEnvironment => UiIconKind.Fish,
            _crossEnvironment => UiIconKind.Merge,
            _ => UiIconKind.Sparkles
        };
    }

    /// <summary>
    /// Builds the in-memory detail key for the selected category and area.
    /// </summary>
    /// <param name="areaId">The stable logical area identifier.</param>
    /// <param name="encounterEnvironment">The encounter environment, or null for the category index.</param>
    /// <returns>The detail key.</returns>
    private string GetDetailKey(string areaId, string? encounterEnvironment = null)
        => $"{_selectedCategory}:{areaId}:{encounterEnvironment}";

    /// <summary>
    /// Gets whether an exception represents an expected lookup request failure.
    /// </summary>
    /// <param name="exception">The request exception.</param>
    /// <returns>Whether the exception can be displayed in the lookup interface.</returns>
    private static bool IsExpectedRequestException(Exception exception)
        => exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException;
}
