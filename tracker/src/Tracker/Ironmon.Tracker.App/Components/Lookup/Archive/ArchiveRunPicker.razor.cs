using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Components.Lookup.Archive;

/// <summary>
/// Selects archived runs and save-file history from the application header.
/// </summary>
public partial class ArchiveRunPicker
{
    private const string _escapeKey = "Escape";
    private readonly PaginationState _pages = new(6);
    private ElementReference _trigger;

    private bool _open;
    private bool _restoreFocus;

    /// <summary>
    /// Gets archived runs grouped by save file in order of first appearance.
    /// </summary>
    private IReadOnlyList<CompletedRunRecipePayload> GroupedRecipes
        => [.. Recipes.GroupBy(recipe => recipe.Statistics?.SaveSlot, StringComparer.OrdinalIgnoreCase).SelectMany(group => group)];

    /// <summary>
    /// Gets or sets the installation containing the recorded team's artwork.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets archived recipes in display order.
    /// </summary>
    [Parameter]
    public IReadOnlyList<CompletedRunRecipePayload> Recipes { get; set; } = [];

    /// <summary>
    /// Gets or sets the run retained while navigating the archive.
    /// </summary>
    [Parameter]
    public CompletedRunRecipePayload? SelectedRecipe { get; set; }

    /// <summary>
    /// Gets or sets whether history across save files is displayed.
    /// </summary>
    [Parameter]
    public bool HistorySelected { get; set; }

    /// <summary>
    /// Gets or sets the callback selecting a run.
    /// </summary>
    [Parameter]
    public EventCallback<string> RunSelected { get; set; }

    /// <summary>
    /// Gets or sets the callback opening save-file history.
    /// </summary>
    [Parameter]
    public EventCallback HistoryRequested { get; set; }

    /// <summary>
    /// Returns keyboard focus to the header control after its popup is dismissed.
    /// </summary>
    /// <param name="firstRender">Whether this is the initial render.</param>
    /// <returns>The focus restoration task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_restoreFocus || _open)
            return;

        _restoreFocus = false;
        await _trigger.FocusAsync();
    }

    /// <summary>
    /// Toggles the archive navigation popup.
    /// </summary>
    private void Toggle()
    {
        _open = !_open;
        if (!_open)
            return;

        int index = GroupedRecipes.TakeWhile(recipe => recipe.RunId != SelectedRecipe?.RunId).Count();
        _pages.Select(index < Recipes.Count ? index / _pages.PageSize : 0);
    }

    /// <summary>
    /// Closes the archive navigation popup.
    /// </summary>
    private void Close()
    {
        _open = false;
        _restoreFocus = true;
    }

    /// <summary>
    /// Dismisses the popup with the Escape key.
    /// </summary>
    /// <param name="args">The pressed key.</param>
    private void HandleKeyDown(KeyboardEventArgs args)
    {
        if (args.Key == _escapeKey)
            Close();
    }

    /// <summary>
    /// Opens a run after dismissing navigation.
    /// </summary>
    /// <param name="runId">The selected archived run.</param>
    /// <returns>The selection callback task.</returns>
    private async Task SelectRunAsync(string runId)
    {
        Close();
        await RunSelected.InvokeAsync(runId);
    }

    /// <summary>
    /// Opens history after dismissing navigation.
    /// </summary>
    /// <returns>The history callback task.</returns>
    private async Task OpenHistoryAsync()
    {
        Close();
        await HistoryRequested.InvokeAsync();
    }
}
