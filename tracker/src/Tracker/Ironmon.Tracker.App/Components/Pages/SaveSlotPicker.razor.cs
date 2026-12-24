using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Pages;

/// <summary>
/// Lists empty files and pages through existing saves in the game's file order.
/// </summary>
public partial class SaveSlotPicker
{
    private const string _rangeFormat = "{0}–{1}";
    private GameSaveSlotPayload[] _empty = [];
    private GameSaveSlotPayload[] _saved = [];
    private int _page;

    /// <summary>
    /// Gets or sets the manual file entries in native order.
    /// </summary>
    [Parameter]
    public IReadOnlyList<GameSaveSlotPayload> Slots { get; set; } = [];

    /// <summary>
    /// Gets or sets the game directory for each file's saved lead portrait.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the file chosen by the user or the first available empty file.
    /// </summary>
    [Parameter]
    public GameSaveSlotPayload? Selected { get; set; }

    /// <summary>
    /// Gets or sets whether to suspend choices during a game action.
    /// </summary>
    [Parameter]
    public bool Busy { get; set; }

    /// <summary>
    /// Gets or sets the callback that records a new file selection.
    /// </summary>
    [Parameter]
    public EventCallback<GameSaveSlotPayload> SelectedChanged { get; set; }

    /// <summary>
    /// Gets the row count that keeps sets of four and eight saves on two equal pages.
    /// </summary>
    private int PageSize => _saved.Length switch
    {
        4 => 2,
        8 => 4,
        _ => 3
    };

    /// <summary>
    /// Gets the number of pages of occupied files.
    /// </summary>
    private int PageCount => (_saved.Length + PageSize - 1) / PageSize;

    /// <summary>
    /// Gets the nearest available page when the game changes the file list.
    /// </summary>
    private int CurrentPage => Math.Clamp(_page, 0, Math.Max(0, PageCount - 1));

    /// <summary>
    /// Gets the occupied files on the displayed page.
    /// </summary>
    private IEnumerable<GameSaveSlotPayload> VisibleSaves => _saved.Skip(CurrentPage * PageSize).Take(PageSize);

    /// <summary>
    /// Separates free and occupied files without changing their order.
    /// </summary>
    protected override void OnParametersSet()
    {
        _empty = [.. Slots.Where(slot => !slot.Occupied)];
        _saved = [.. Slots.Where(slot => slot.Occupied)];
    }

    /// <summary>
    /// Shows the requested group of occupied files.
    /// </summary>
    /// <param name="index">The zero-based page index.</param>
    private void SelectPage(int index)
        => _page = index;

    /// <summary>
    /// Formats the inclusive range of file letters on a page.
    /// </summary>
    /// <param name="index">The zero-based page index.</param>
    /// <returns>The first and last letters on the page.</returns>
    private string PageLabel(int index)
    {
        int first = index * PageSize;
        int last = Math.Min(first + PageSize, _saved.Length) - 1;
        return string.Format(_rangeFormat, Letter(_saved[first]), Letter(_saved[last]));
    }

    /// <summary>
    /// Gets the letter of a manual file while retaining the complete label for accessibility.
    /// </summary>
    /// <param name="slot">The game-owned manual file.</param>
    /// <returns>The final letter or an empty string for a missing identifier.</returns>
    private static string Letter(GameSaveSlotPayload slot)
        => slot.Slot.Length > 0 ? slot.Slot[^1..] : string.Empty;
}
