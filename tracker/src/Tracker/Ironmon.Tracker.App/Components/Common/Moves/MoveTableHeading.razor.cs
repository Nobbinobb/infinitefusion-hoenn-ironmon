using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Moves;

/// <summary>
/// Keeps the player and enemy move columns aligned through one shared heading.
/// </summary>
public partial class MoveTableHeading
{
    /// <summary>
    /// Gets each heading's portrait and accessible slot label in field order.
    /// </summary>
    private IEnumerable<(MoveMatchupTarget Target, string Label)> Headings
        => Targets.Select(target => (target, target.FormatLabel(Text)));

    /// <summary>
    /// Gets or sets the visible active targets in battlefield order.
    /// </summary>
    [Parameter]
    public IReadOnlyList<MoveMatchupTarget> Targets { get; set; } = [];

    /// <summary>
    /// Gets or sets the opponent position highlighted in the game's target selector.
    /// </summary>
    [Parameter]
    public int? HighlightedPosition { get; set; }

    /// <summary>
    /// Gets or sets the game root used to resolve target portraits.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the localized move-list heading.
    /// </summary>
    [Parameter]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets optional learnset progress beside the heading.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }
}
