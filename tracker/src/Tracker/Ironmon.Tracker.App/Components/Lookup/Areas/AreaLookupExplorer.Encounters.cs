using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Areas;

/// <summary>
/// Maintains independent encounter lists and coordinates game-owned edits for live lookup.
/// </summary>
public partial class AreaLookupExplorer
{
    private const int _encounterPageSize = 7;
    private const int _archiveFusionPageSize = 6;
    private const string _fusionListSuffix = ":fusions";
    private const string _controlRequest = "encounter-controls";
    private readonly HashSet<string> _fusionLists = [];
    private readonly LatestRequestCoordinator<string> _controlRequests = new();
    private EncounterControlState? _controls;
    private bool _changingControls;
    private bool _observedControls;
    private string? _controlsError;

    /// <summary>
    /// Gets or sets the window-specific shortcut between Features and live lookup.
    /// </summary>
    [CascadingParameter]
    private EncounterControlNavigation? EncounterNavigation { get; set; }

    /// <summary>
    /// Gets whether the active run permits requesting the live controls.
    /// </summary>
    private bool ControlsEnabled
        => Recipe is null && _selectedCategory == AreaContentCategory.Encounter && Connection.EncounterControlsEnabled;

    /// <summary>
    /// Opens the most recently inspected live area or the current map from the settings shortcut.
    /// </summary>
    /// <returns>Completion after the area and its selected list have loaded.</returns>
    private async Task ResumeEncounterArea()
    {
        if (Recipe is not null || _selectedCategory != AreaContentCategory.Encounter || EncounterNavigation?.PendingLookup != true || _loadingSummaries)
            return;

        EncounterNavigation.PendingLookup = false;
        string? selected = EncounterNavigation.Selection is { } saved && saved.Run == RunId ? saved.Area : null;
        IReadOnlyList<AreaSummaryPayload> areas = GetVisibleAreas();
        AreaSummaryPayload? target = areas.FirstOrDefault(area => area.AreaId == selected) ?? areas.FirstOrDefault(IsCurrentArea);
        if (target is null)
            return;

        ClosePokemon();
        if (!IsExpanded(target.AreaId))
        {
            await ToggleAreaAsync(target.AreaId);
        }
        else
        {
            await RefreshSelectedControls();
        }
    }

    /// <summary>
    /// Reads the slot boundary that separates independent lists in the combined game response.
    /// </summary>
    /// <param name="area">The selected area.</param>
    /// <param name="environment">The selected environment, or null for an area index.</param>
    /// <returns>The number of slots before fusions, or null for legacy combined lists.</returns>
    private int? SlotBoundary(string area, string? environment)
        => environment is null ? null : _details.GetValueOrDefault(GetDetailKey(area))?.EncounterEnvironments.FirstOrDefault(item => item.Key == environment)?.SlotCount;

    /// <summary>
    /// Leaves room for the second source line on archive fusion pages, including mixed-only environments.
    /// </summary>
    /// <param name="archive">Whether Run History is showing its extra navigation tabs.</param>
    /// <param name="fusionList">Whether the separate chance fusion list was selected.</param>
    /// <param name="slots">The number of authored slots, zero for mixed pairs, or null for a legacy list.</param>
    /// <returns>The number of collapsed encounter rows per page.</returns>
    internal static int EncounterPageSize(bool archive, bool fusionList, int? slots)
        => archive && (fusionList || slots == 0) ? _archiveFusionPageSize : _encounterPageSize;

    /// <summary>
    /// Calculates an offset and limit without crossing a list boundary.
    /// </summary>
    /// <param name="area">The logical area.</param>
    /// <param name="environment">The encounter environment, or null outside encounter paging.</param>
    /// <param name="requestedPage">The zero-based page, or null to retain the current position.</param>
    /// <returns>The combined offset and maximum row count.</returns>
    private (int Offset, int Limit) EncounterBounds(string area, string? environment, int? requestedPage)
    {
        if (environment is null)
            return (0, _pageSize);

        PaginationState pagination = GetDetailPagination(area, environment);
        int offset = (requestedPage ?? pagination.PageIndex) * pagination.PageSize;
        if (SlotBoundary(area, environment) is not int slots || slots == 0)
            return (offset, pagination.PageSize);

        if (_fusionLists.Contains(GetEnvironmentKey(area, environment)))
            return (offset + slots, pagination.PageSize);

        return (offset, Math.Clamp(slots - offset, 1, pagination.PageSize));
    }

    /// <summary>
    /// Gets the count of only the currently selected list.
    /// </summary>
    /// <param name="page">The response for the active page.</param>
    /// <returns>The number of rows belonging to that list.</returns>
    private int EncounterListCount(AreaLookupDetailResponsePayload page)
    {
        if (page.EncounterEnvironment is not { } environment || SlotBoundary(page.AreaId, environment) is not int slots || slots == 0)
            return GetDetailEntryCount(page);

        return _fusionLists.Contains(GetEnvironmentKey(page.AreaId, environment)) ? Math.Max(0, page.TotalCount - slots) : slots;
    }

    /// <summary>
    /// Selects one list and restores its own page position.
    /// </summary>
    /// <param name="area">The inspected area.</param>
    /// <param name="environment">The active environment.</param>
    /// <param name="fusion">Whether ordered fusions were selected.</param>
    /// <returns>Completion after the requested page is loaded.</returns>
    private async Task SelectEncounterList(string area, string environment, bool fusion)
    {
        string key = GetEnvironmentKey(area, environment);
        if (fusion == _fusionLists.Contains(key))
            return;

        if (fusion)
        {
            _fusionLists.Add(key);
        }
        else
        {
            _fusionLists.Remove(key);
        }

        _details.Remove(GetDetailKey(area, environment));
        ClearControls();
        await LoadAreaDetailsAsync(area, false, environment);
    }

    /// <summary>
    /// Drops stale action callbacks on a source, selection or permission change.
    /// </summary>
    private void ClearControls()
    {
        _controlRequests.CancelAll();
        _controls = null;
        _changingControls = false;
        _controlsError = null;
    }

    /// <summary>
    /// Fetches permissions and odds after returning from settings or to a previously loaded page.
    /// </summary>
    /// <returns>Completion once fresh choices are available.</returns>
    private async Task RefreshSelectedControls()
    {
        ClearControls();
        if (!ControlsEnabled || _expandedAreas.FirstOrDefault() is not string area)
            return;

        string? environment = _updateEnvironments.FirstOrDefault(key => IsEnvironmentExpanded(area, key));
        if (environment is not null && _details.TryGetValue(GetDetailKey(area, environment), out var page))
            await LoadControls(page);
    }

    /// <summary>
    /// Sends the authorized page's public row keys and an optional edit. No species or client-supplied sightings are sent.
    /// </summary>
    /// <param name="page">The currently displayed environment page.</param>
    /// <param name="change">The requested edit or null for a read.</param>
    /// <returns>Completion once the current response or error is rendered.</returns>
    private async Task LoadControls(AreaLookupDetailResponsePayload page, EncounterControlRequest? change = null)
    {
        if (!ControlsEnabled || page.EncounterEnvironment is not { } environment || !IsExpanded(page.AreaId) || !IsEnvironmentExpanded(page.AreaId, environment))
            return;

        if (change is not null && (_changingControls || _controls is null))
            return;

        string key = GetDetailKey(page.AreaId, environment);
        if (_details.GetValueOrDefault(key) != page)
            return;

        var request = (change ?? new EncounterControlRequest()) with
        {
            AreaId = page.AreaId,
            Entries = [.. page.Encounters.Select(entry => entry.EntryId), .. page.EncounterFusions.Select(entry => entry.EntryId)],
            Revision = _controls?.Revision ?? 0
        };

        LatestRequestLease<string> lease = _controlRequests.Begin(_controlRequest);
        _changingControls = true;
        _controlsError = null;
        try
        {
            EncounterControlState state = await Connection.GetEncounterControlsAsync(RunId, request, lease.CancellationToken);
            if (lease.IsCurrent && _details.GetValueOrDefault(key) == page && ControlsEnabled)
            {
                _controls = state;
                if (change?.Action is EncounterAction.Time or EncounterAction.Weather
                    && state.ConditionOffset is >= 0 and int offset && offset < EncounterListCount(page)
                    && page.Encounters.Count > 0)
                {
                    PaginationState pagination = GetDetailPagination(page.AreaId, environment);
                    int targetPage = offset / pagination.PageSize;
                    if (pagination.PageIndex != targetPage)
                        await LoadAreaDetailsAsync(page.AreaId, false, environment, targetPage);
                }
            }
        }
        catch (OperationCanceledException) when (lease.CancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (IsExpectedRequestException(exception))
        {
            if (lease.IsCurrent)
            {
                _controlsError = exception.Message;
                _controls = null;
            }
        }
        finally
        {
            if (lease.Complete())
                _changingControls = false;
        }
    }
}
