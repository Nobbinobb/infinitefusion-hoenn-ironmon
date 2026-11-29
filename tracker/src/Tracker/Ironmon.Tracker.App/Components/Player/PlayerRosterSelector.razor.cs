using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Player;

/// <summary>
/// Lets the player choose which member of the Doubles roster to display.
/// </summary>
public partial class PlayerRosterSelector
{
    /// <summary>
    /// Lists active runners from left to right, followed by off-field runners in party order.
    /// </summary>
    /// <param name="roster">The owned runners in the game's party order.</param>
    /// <returns>The order shared by the roster selector, its shortcuts and enemy move targets.</returns>
    internal static IEnumerable<PlayerPokemonSnapshot> MembersInScreenOrder(PlayerRosterSnapshot roster)
        => roster.Members.OrderBy(member => member.Position ?? int.MaxValue);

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
}
