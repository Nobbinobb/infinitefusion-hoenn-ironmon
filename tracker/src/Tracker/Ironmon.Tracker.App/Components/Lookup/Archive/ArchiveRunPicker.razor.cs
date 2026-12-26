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

    private IReadOnlyList<string> _files = [];
    private IReadOnlyList<CompletedRunRecipePayload> _fileRecipes = [];
    private string _currentFile = string.Empty;
    private bool _open;
    private bool _restoreFocus;

    /// <summary>
    /// Gets the selected file and run or the identifier available for legacy saves.
    /// </summary>
    private string TriggerLabel
    {
        get
        {
            if (HistorySelected || SelectedRecipe is null)
                return Text["Prism.History.Select"];

            if (SelectedRecipe.Statistics is not { } statistics)
                return Text["Prism.History.Seed", SelectedRecipe.Seed];

            return string.IsNullOrWhiteSpace(statistics.SaveSlot)
                ? Text["Archive.Navigation.Run", statistics.AttemptNumber]
                : Text["Prism.Seed.Source", statistics.SaveSlot, statistics.AttemptNumber];
        }
    }

    /// <summary>
    /// Reconciles the open picker with newly completed or removed runs.
    /// </summary>
    protected override void OnParametersSet()
    {
        _files = [.. Recipes.Select(FileKey).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(file => file.Length == 0).ThenBy(file => file, StringComparer.OrdinalIgnoreCase)];
        if (_open)
            RefreshFile();
    }

    /// <summary>
    /// Returns the recorded slot or the shared key for older runs.
    /// </summary>
    /// <param name="recipe">The completed run.</param>
    /// <returns>The file label, or an empty string for unassigned runs.</returns>
    private static string FileKey(CompletedRunRecipePayload recipe)
        => string.IsNullOrWhiteSpace(recipe.Statistics?.SaveSlot) ? string.Empty : recipe.Statistics.SaveSlot;

    /// <summary>
    /// Checks whether a run is selected while the history overview is closed.
    /// </summary>
    /// <param name="recipe">The completed run displayed in the picker.</param>
    /// <returns>Whether the row is the active selection.</returns>
    private bool IsSelectedRun(CompletedRunRecipePayload recipe)
        => !HistorySelected && recipe.RunId == SelectedRecipe?.RunId;

    /// <summary>
    /// Checks the active file independently of the game's live save.
    /// </summary>
    /// <param name="file">The archived file label.</param>
    /// <returns>Whether the picker shows this file.</returns>
    private bool IsCurrentFile(string file)
        => string.Equals(file, _currentFile, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Changes the visible file without changing the selected run.
    /// </summary>
    /// <param name="file">The file label or the unassigned key.</param>
    private void SelectFile(string file)
    {
        _currentFile = file;
        _pages.Reset();
        RefreshFile();
    }

    /// <summary>
    /// Retains archive order and bounds the current page to the selected file.
    /// </summary>
    private void RefreshFile()
    {
        if (!_files.Any(IsCurrentFile))
            _currentFile = _files.FirstOrDefault() ?? string.Empty;

        _fileRecipes = [.. Recipes.Where(recipe => IsCurrentFile(FileKey(recipe)))];
        _pages.Clamp(_fileRecipes.Count);
    }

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

        SelectFile(SelectedRecipe is null ? _files.FirstOrDefault() ?? string.Empty : FileKey(SelectedRecipe));
        int index = _fileRecipes.TakeWhile(recipe => recipe.RunId != SelectedRecipe?.RunId).Count();
        _pages.Select(index < _fileRecipes.Count ? index / _pages.PageSize : 0);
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
