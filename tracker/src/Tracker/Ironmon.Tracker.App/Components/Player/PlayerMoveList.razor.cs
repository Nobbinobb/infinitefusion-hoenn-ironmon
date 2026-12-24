using Ironmon.Tracker.App.Components.Common.Moves;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Player;

/// <summary>
/// Renders the player's four current move slots and generated learnset progress.
/// </summary>
public partial class PlayerMoveList
{
    private const string _nextMoveKey = "Prism.MoveProgressNext";
    private const string _completeKey = "Prism.MoveProgressComplete";
    private const string _progressKey = "Prism.MoveProgress";

    private PlayerMoveSnapshot? _selectedMove;

    /// <summary>
    /// Gets or sets the active player Pokemon.
    /// </summary>
    [Parameter]
    public PlayerPokemonSnapshot? Player { get; set; }

    /// <summary>
    /// Gets or sets legally visible opposing types used for effectiveness.
    /// </summary>
    [Parameter]
    public IReadOnlyList<string>? TargetTypes { get; set; }

    /// <summary>
    /// Gets or sets the selected target's current evasion stage.
    /// </summary>
    [Parameter]
    public int TargetEvasionStage { get; set; }

    /// <summary>
    /// Gets or sets the visible active targets in battlefield order.
    /// </summary>
    [Parameter]
    public IReadOnlyList<MoveMatchupTarget> Targets { get; set; } = [];

    /// <summary>
    /// Gets or sets the complete target comparison for a move independent of the cursor.
    /// </summary>
    [Parameter]
    public IReadOnlyList<MoveMatchupTarget>? DetailTargets { get; set; }

    /// <summary>
    /// Gets or sets the game root used to resolve target portraits.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the opponent position highlighted in the game's target selector.
    /// </summary>
    [Parameter]
    public int? HighlightedPosition { get; set; }

    /// <summary>
    /// Formats progress through the generated level-up learnset.
    /// </summary>
    /// <returns>The learned, maximum, and next-level display.</returns>
    private string FormatLearnsetProgress()
    {
        if (Player?.LearnsetProgress is not { MaximumMoves: > 0 } progress)
            return string.Empty;

        if (progress.NextMoveLevel is int level)
            return Text[_nextMoveKey, progress.LearnedMoves, progress.MaximumMoves, level];

        return Text[progress.LearnedMoves >= progress.MaximumMoves ? _completeKey : _progressKey, progress.LearnedMoves, progress.MaximumMoves];
    }

    /// <summary>
    /// Opens full information for one current move.
    /// </summary>
    /// <param name="move">The selected move.</param>
    private void SelectMove(PlayerMoveSnapshot move)
        => _selectedMove = move;

    /// <summary>
    /// Closes the selected move information.
    /// </summary>
    private void CloseMove()
        => _selectedMove = null;
}
