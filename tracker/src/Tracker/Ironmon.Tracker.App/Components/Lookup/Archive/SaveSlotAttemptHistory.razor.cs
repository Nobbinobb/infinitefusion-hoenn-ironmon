using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Components.Lookup.Archive;

/// <summary>
/// Presents the newest archived cumulative attempt totals for each identified save slot.
/// </summary>
public partial class SaveSlotAttemptHistory
{
    private const string _arrowLeft = "ArrowLeft";
    private const string _arrowRight = "ArrowRight";
    private const string _filePrefix = "File ";
    private readonly Dictionary<string, ElementReference> _buttons = new(StringComparer.OrdinalIgnoreCase);
    private readonly SaveSlotSelectionState _selection = new();
    private readonly Dictionary<string, PaginationState> _pages = new(StringComparer.OrdinalIgnoreCase);
    private readonly PaginationState _unassigned = new(6);
    private IReadOnlyList<KeyValuePair<string, RunStatisticsPayload>> _slots = [];
    private bool _showUnassigned;
    private string? _focusFile;

    /// <summary>
    /// Gets or sets whether to mount the visible run list while retaining the user's file and page choices.
    /// </summary>
    [Parameter]
    public bool Visible { get; set; } = true;

    /// <summary>
    /// Gets a separate page for the current file, or the combined list when files were not recorded.
    /// </summary>
    private PaginationState CurrentPage
    {
        get
        {
            string key = _selection.SelectedSaveSlot ?? string.Empty;
            if (!_pages.TryGetValue(key, out PaginationState? page))
                _pages.Add(key, page = new(6));

            page.Clamp(SelectedRecipes.Count);
            return page;
        }
    }

    /// <summary>
    /// Gets or sets the authoritative totals for each represented save slot.
    /// </summary>
    [Parameter]
    public IReadOnlyList<KeyValuePair<string, RunStatisticsPayload>> Slots { get; set; } = [];

    /// <summary>
    /// Gets or sets the save slot currently loaded by the game.
    /// </summary>
    [Parameter]
    public string? CurrentSaveSlot { get; set; }

    /// <summary>
    /// Gets or sets the installation containing recorded and cached Pokemon artwork.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the archived runs available for direct navigation.
    /// </summary>
    [Parameter]
    public IReadOnlyList<CompletedRunRecipePayload> Recipes { get; set; } = [];

    /// <summary>
    /// Gets or sets the callback opening a recorded run.
    /// </summary>
    [Parameter]
    public EventCallback<string> RunSelected { get; set; }

    /// <summary>
    /// Gets archived runs belonging to the selected save file.
    /// </summary>
    private IReadOnlyList<CompletedRunRecipePayload> SelectedRecipes
        => _slots.Count == 0 ? Recipes : [.. Recipes.Where(recipe => string.Equals(recipe.Statistics?.SaveSlot, _selection.SelectedSaveSlot, StringComparison.OrdinalIgnoreCase))];

    /// <summary>
    /// Gets legacy archived runs with no recorded save-file identity.
    /// </summary>
    private IReadOnlyList<CompletedRunRecipePayload> UnidentifiedRecipes
        => [.. Recipes.Where(recipe => string.IsNullOrWhiteSpace(recipe.Statistics?.SaveSlot))];

    /// <summary>
    /// Rebuilds identified save-slot summaries when the archive changes.
    /// </summary>
    protected override void OnParametersSet()
    {
        _slots = Slots;
        if (_slots.Count == 0 || UnidentifiedRecipes.Count == 0)
            _showUnassigned = false;

        _unassigned.Clamp(UnidentifiedRecipes.Count);

        _selection.Refresh([.. _slots.Select(slot => slot.Key)], CurrentSaveSlot);
    }

    /// <summary>
    /// Transfers focus once the newly selected file tab is part of the keyboard order.
    /// </summary>
    /// <param name="firstRender">Whether this is the initial render.</param>
    /// <returns>Completion of the browser focus operation.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_focusFile is not string key)
            return;

        _focusFile = null;
        if (Visible && _buttons.TryGetValue(key, out ElementReference button))
            await button.FocusAsync();
    }

    /// <summary>
    /// Gets whether the named file owns the selected tab.
    /// </summary>
    /// <param name="slot">The save-slot identifier.</param>
    /// <returns>Whether this named file is displayed.</returns>
    private bool IsSelected(string slot)
        => !_showUnassigned && slot == _selection.SelectedSaveSlot;

    /// <summary>
    /// Opens archived attempts without a recorded save-file name.
    /// </summary>
    private void SelectUnassigned()
        => _showUnassigned = true;

    /// <summary>
    /// Selects one save-slot history tab.
    /// </summary>
    /// <param name="slot">The save-slot identifier.</param>
    private void SelectSlot(string slot)
    {
        _showUnassigned = false;
        _selection.Select(slot);
    }

    /// <summary>
    /// Selects and focuses the adjacent file, including the legacy file when present.
    /// </summary>
    /// <param name="args">The active file tab's keyboard event.</param>
    private void HandleKeyDown(KeyboardEventArgs args)
    {
        if (args.AltKey || args.CtrlKey || args.MetaKey || args.Key is not (_arrowLeft or _arrowRight))
            return;

        List<string> files = [.. _slots.Select(slot => slot.Key)];
        if (UnidentifiedRecipes.Count != 0)
            files.Add(string.Empty);

        if (files.Count < 2)
            return;

        string? selected = _showUnassigned ? string.Empty : _selection.SelectedSaveSlot;
        int current = files.FindIndex(key => string.Equals(key, selected, StringComparison.OrdinalIgnoreCase));
        string next = files[(current + (args.Key == _arrowLeft ? -1 : 1) + files.Count) % files.Count];
        if (next.Length == 0)
        {
            SelectUnassigned();
        }
        else
        {
            SelectSlot(next);
        }

        _focusFile = next;
    }

    /// <summary>
    /// Shortens standard file labels on a crowded strip and preserves imported names.
    /// </summary>
    /// <param name="slot">The complete save-file label.</param>
    /// <param name="count">The number of files in the tab strip.</param>
    /// <returns>The visual label for this file tab.</returns>
    internal static string FileLabel(string slot, int count)
    {
        return count > 4 && slot.Length == _filePrefix.Length + 1 && slot.StartsWith(_filePrefix, StringComparison.OrdinalIgnoreCase)
            ? slot[^1..]
            : slot;
    }

    /// <summary>
    /// Gets the cumulative totals for the selected save slot.
    /// </summary>
    /// <returns>The newest archived statistics for the selected slot.</returns>
    private RunStatisticsPayload? GetSelectedStatistics()
        => _slots.FirstOrDefault(slot => string.Equals(slot.Key, _selection.SelectedSaveSlot, StringComparison.OrdinalIgnoreCase)).Value;
}
