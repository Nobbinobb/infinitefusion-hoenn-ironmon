using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Components.Common.Moves;

/// <summary>
/// Shows the shared lettered set selector for live and archived Adaptive Machine views.
/// </summary>
public partial class AdaptiveMachineSetPicker
{
    private const string _setTitleKey = "AdaptiveMachines.Set";
    private const string _arrowUp = "ArrowUp";
    private const string _arrowDown = "ArrowDown";
    private const string _arrowLeft = "ArrowLeft";
    private const string _arrowRight = "ArrowRight";

    private IEnumerable<(int Index, bool Selected, string Title, IReadOnlyList<string> Moves)> Options
        => Sets.Select((moves, index) => (index, index == SelectedIndex, Text[_setTitleKey, (char)('A' + index)].Value, moves));

    /// <summary>
    /// Gets or sets the ordered moves in each available set.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<IReadOnlyList<string>> Sets { get; set; } = [];

    /// <summary>
    /// Gets or sets the supplied move names, types and details for each disc.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyDictionary<string, MoveAccessEntrySnapshot> Catalog { get; set; } = new Dictionary<string, MoveAccessEntrySnapshot>();

    /// <summary>
    /// Gets or sets whether to leave both comparison tables to the hosting replacement page.
    /// </summary>
    [Parameter]
    public bool Replacement { get; set; }

    /// <summary>
    /// Gets or sets whether the selected disc is highlighted as the current Woods reward.
    /// </summary>
    [Parameter]
    public bool Reward { get; set; }

    /// <summary>
    /// Gets or sets whether the selected final set has a recorded replacement.
    /// </summary>
    [Parameter]
    public bool Replaced { get; set; }

    /// <summary>
    /// Gets or sets the currently displayed zero-based set index.
    /// </summary>
    [Parameter]
    public int SelectedIndex { get; set; }

    /// <summary>
    /// Gets or sets the callback for highlighting one of the sets.
    /// </summary>
    [Parameter]
    public EventCallback<int> SelectedIndexChanged { get; set; }

    /// <summary>
    /// Moves between sets while leaving confirmation to the game.
    /// </summary>
    /// <param name="args">The pressed navigation key.</param>
    /// <returns>Completion of the local selection or cursor request.</returns>
    private Task HandleKeyDown(KeyboardEventArgs args)
    {
        int step = args.Key switch
        {
            _arrowUp or _arrowLeft => -1,
            _arrowDown or _arrowRight => 1,
            _ => 0
        };

        if (step == 0 || Sets.Count == 0 || args.AltKey || args.CtrlKey || args.MetaKey)
            return Task.CompletedTask;

        return SelectedIndexChanged.InvokeAsync((SelectedIndex + step + Sets.Count) % Sets.Count);
    }
}
