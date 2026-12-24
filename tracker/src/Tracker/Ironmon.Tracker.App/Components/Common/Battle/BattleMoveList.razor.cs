using Ironmon.Tracker.App.Components.Common.Moves;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Battle;

/// <summary>
/// Renders four move slots with the information available to the current observer.
/// </summary>
/// <typeparam name="TMove">The move snapshot supplied by the owning card.</typeparam>
public partial class BattleMoveList<TMove> where TMove : class
{
    /// <summary>
    /// Gets or sets the visible moves, excluding any hidden slots.
    /// </summary>
    [Parameter]
    public IReadOnlyList<TMove> Rows { get; set; } = [];

    /// <summary>
    /// Gets or sets the accessible list name.
    /// </summary>
    [Parameter]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the root directory for portraits.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the discovery or learnset summary.
    /// </summary>
    [Parameter]
    public string? Progress { get; set; }

    /// <summary>
    /// Gets or sets the visible field targets in presentation order.
    /// </summary>
    [Parameter]
    public IReadOnlyList<MoveMatchupTarget> Targets { get; set; } = [];

    /// <summary>
    /// Gets or sets the observed cursor position.
    /// </summary>
    [Parameter]
    public int? HighlightedPosition { get; set; }

    /// <summary>
    /// Gets or sets whether empty slots represent undiscovered moves.
    /// </summary>
    [Parameter]
    public bool Unknown { get; set; }

    /// <summary>
    /// Gets or sets the typed renderer for one permitted move.
    /// </summary>
    [Parameter]
    public RenderFragment<TMove> Row { get; set; } = default!;
}
