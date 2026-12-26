using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Moves;

/// <summary>
/// Displays one set using the common move table and move information dialog.
/// </summary>
public partial class AdaptiveMachineMoveList
{
    private MoveAccessEntrySnapshot? _selectedMove;

    /// <summary>
    /// Gets or sets whether to show the set disc alongside the heading.
    /// </summary>
    [Parameter]
    public bool ShowDisc { get; set; }

    /// <summary>
    /// Gets or sets the localized move table heading.
    /// </summary>
    [Parameter, EditorRequired]
    public required string Title { get; set; }

    /// <summary>
    /// Gets or sets the ordered identifiers of the moves in the set.
    /// </summary>
    [Parameter, EditorRequired]
    public required IReadOnlyList<string> MoveIds { get; set; }

    /// <summary>
    /// Gets or sets the game-provided facts for the moves being displayed.
    /// </summary>
    [Parameter, EditorRequired]
    public required IReadOnlyDictionary<string, MoveAccessEntrySnapshot> Catalog { get; set; }

    /// <summary>
    /// Opens the details for an individual move.
    /// </summary>
    /// <param name="move">The move to inspect.</param>
    private void SelectMove(MoveAccessEntrySnapshot move)
        => _selectedMove = move;

    /// <summary>
    /// Closes the move information dialog.
    /// </summary>
    private void CloseMove()
        => _selectedMove = null;
}
