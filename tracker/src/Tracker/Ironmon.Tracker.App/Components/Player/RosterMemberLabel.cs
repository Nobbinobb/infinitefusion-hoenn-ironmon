namespace Ironmon.Tracker.App.Components.Player;

/// <summary>
/// Distinguishes runners with the same nickname in team selectors and item confirmations.
/// </summary>
internal static class RosterMemberLabel
{
    /// <summary>
    /// Adds the visible species and party position when a teammate uses the same nickname.
    /// </summary>
    /// <param name="roster">The complete current team.</param>
    /// <param name="member">The member being described.</param>
    /// <param name="text">The tracker localization resources.</param>
    /// <returns>The visible and accessible member name.</returns>
    internal static string Format(PlayerRosterSnapshot roster, PlayerPokemonSnapshot member, IStringLocalizer<TrackerResources> text)
    {
        if (!roster.Members.Any(other => other != member && string.Equals(other.Nickname, member.Nickname, StringComparison.OrdinalIgnoreCase)))
            return member.Nickname;

        int position = roster.Members.Index().First(entry => entry.Item == member).Index + 1;
        return text["Player.Roster.DuplicateName", member.Nickname, member.SpeciesName, position].Value;
    }
}
