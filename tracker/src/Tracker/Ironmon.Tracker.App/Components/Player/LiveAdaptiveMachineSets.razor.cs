using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Components.Player;

/// <summary>
/// Presents the live sets and mirrors the game cursor during a replacement or reward.
/// </summary>
public partial class LiveAdaptiveMachineSets
{
    private const string _rewardKind = "reward";
    private int _setIndex;

    /// <summary>
    /// Gets whether the active menu is granting a Woods reward.
    /// </summary>
    private bool IsReward => Snapshot.Choice?.Kind == _rewardKind;

    /// <summary>
    /// Gets whether the game supplied replacement moves for comparison.
    /// </summary>
    private bool HasReplacement => Snapshot.Choice is { OfferedMoves.Count: > 0 };

    /// <summary>
    /// Gets the letter identifying the selected set.
    /// </summary>
    private char SetLetter => (char)('A' + _setIndex);

    /// <summary>
    /// Gets or sets the live Doubles set state.
    /// </summary>
    [Parameter, EditorRequired]
    public required AdaptiveMachineSetsSnapshot Snapshot { get; set; }

    /// <summary>
    /// Gets or sets the installation providing the public donor artwork.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the departing member's previously displayed portrait for this offer.
    /// </summary>
    [Parameter]
    public string? DonorSpritePath { get; set; }

    /// <summary>
    /// Finds the donor only when the change of pair and offer are observed together.
    /// </summary>
    /// <param name="before">The preceding public roster for the current run.</param>
    /// <param name="after">The roster at the instant the replacement menu opened.</param>
    /// <param name="offer">The game's visible offer, including its ordered move identifiers.</param>
    /// <returns>The previously displayed sprite path, or null for a missing or ambiguous match.</returns>
    internal static string? FindDonorSprite(PlayerRosterSnapshot? before, PlayerRosterSnapshot? after, AdaptiveMachineChoiceSnapshot offer)
    {
        if (before is not { Members.Count: 2, DebugOverride: false } || after is not { Members.Count: 2, DebugOverride: false } ||
            offer.Donor is null || offer.OfferedMoves.Count == 0 || offer.DonorMoveCount != offer.OfferedMoves.Count)
        {
            return null;
        }

        var matches = before.Members.Where(member => !member.Transformed && member.Nickname == offer.Donor &&
            member.MemberId is not null && after.Members.All(current => current.MemberId != member.MemberId) &&
            member.Moves.Select(move => move.Id).SequenceEqual(offer.OfferedMoves)).ToArray();
        return matches.Length == 1 ? matches[0].SpritePath : null;
    }

    /// <summary>
    /// Gets or sets the callback that returns to the player card.
    /// </summary>
    [Parameter]
    public EventCallback Back { get; set; }

    /// <summary>
    /// Gets or sets the callback that requests a move of the game cursor.
    /// </summary>
    [Parameter]
    public EventCallback<AdaptiveMachineSelectionRequestPayload> SetRequested { get; set; }

    /// <summary>
    /// Keeps the browsed set across live updates and follows the game cursor when it highlights a set.
    /// </summary>
    protected override void OnParametersSet()
    {
        if (Snapshot.Choice is { SetIndex: >= 0 } choice && choice.SetIndex < Snapshot.Sets.Count)
        {
            _setIndex = choice.SetIndex;
        }
        else if (_setIndex >= Snapshot.Sets.Count)
        {
            _setIndex = 0;
        }
    }

    /// <summary>
    /// Changes the inspected set locally or requests a cursor change in the active game menu.
    /// </summary>
    /// <param name="index">The zero-based index of the selected set.</param>
    /// <returns>Completion after the cursor request, if one was required.</returns>
    private Task SelectSetAsync(int index)
    {
        if (Snapshot.Choice is { } choice)
            return SetRequested.InvokeAsync(new AdaptiveMachineSelectionRequestPayload { ChoiceId = choice.Id, SetIndex = index });

        _setIndex = index;
        return Task.CompletedTask;
    }

    /// <summary>
    /// Returns to Player while preserving the game-owned menu.
    /// </summary>
    /// <param name="args">The pressed key.</param>
    /// <returns>Completion of any back navigation.</returns>
    private Task HandleKeyDown(KeyboardEventArgs args)
        => args.Key == "Escape" ? Back.InvokeAsync() : Task.CompletedTask;
}
