using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Player;

/// <summary>
/// Lets the player choose which member of the Doubles roster to display.
/// </summary>
public partial class PlayerRosterSelector
{
    /// <summary>
    /// Gets the member named in the current selection announcement, if available.
    /// </summary>
    private PlayerPokemonSnapshot? SelectedMember => Roster?.Members.FirstOrDefault(member => member.MemberId == SelectedMemberId);

    /// <summary>
    /// Gets or sets the game directory used to resolve each runner’s portrait.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the Doubles runners in game party order.
    /// </summary>
    [Parameter]
    public PlayerRosterSnapshot? Roster { get; set; }

    /// <summary>
    /// Gets or sets the stable identifier of the currently displayed runner.
    /// </summary>
    [Parameter]
    public string? SelectedMemberId { get; set; }

    /// <summary>
    /// Gets or sets the callback that selects a runner for the current tracker surface.
    /// </summary>
    [Parameter]
    public EventCallback<string?> SelectedMemberIdChanged { get; set; }

    /// <summary>
    /// Lists active runners from left to right, followed by off-field runners in party order.
    /// </summary>
    /// <param name="roster">The owned runners in the game's party order.</param>
    /// <returns>The order shared by the roster selector, its shortcuts and enemy move targets.</returns>
    internal static IEnumerable<PlayerPokemonSnapshot> MembersInScreenOrder(PlayerRosterSnapshot roster)
        => roster.Members.OrderBy(member => member.Position ?? int.MaxValue);

    /// <summary>
    /// Finds the runner's display position in battle order.
    /// </summary>
    /// <param name="roster">The current team in party order.</param>
    /// <param name="member">The runner being displayed.</param>
    /// <returns>The one-based visible slot number.</returns>
    private static int SlotNumber(PlayerRosterSnapshot roster, PlayerPokemonSnapshot member)
        => MembersInScreenOrder(roster).TakeWhile(candidate => candidate.MemberId != member.MemberId).Count() + 1;

    /// <summary>
    /// Formats the name shared by the selector, tooltip and announcement.
    /// </summary>
    /// <param name="roster">The team used to distinguish identical nicknames.</param>
    /// <param name="member">The runner being displayed.</param>
    /// <returns>The visible member name.</returns>
    private string MemberName(PlayerRosterSnapshot roster, PlayerPokemonSnapshot member)
        => RosterMemberLabel.Format(roster, member, Text);
}
