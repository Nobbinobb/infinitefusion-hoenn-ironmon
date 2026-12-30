namespace Ironmon.Tracker.App.Controls;

/// <summary>
/// Matches alternatives and gives longer chords priority over their component controls.
/// </summary>
public static class ControlMatcher
{
    /// <summary>
    /// Resolves pressed actions while consuming shorter chords and suppressing ambiguous exact matches.
    /// </summary>
    /// <typeparam name="T">The physical control type.</typeparam>
    /// <param name="bindings">Alternative physical chords by action.</param>
    /// <param name="pressed">The currently held physical controls.</param>
    /// <param name="naming">Whether the nickname prompt owns the current input.</param>
    /// <returns>The matched action identifiers.</returns>
    public static HashSet<string> Match<T>(IReadOnlyDictionary<string, T[][]> bindings, IReadOnlySet<T> pressed, bool naming = false) where T : notnull
    {
        bool controller = typeof(T) == typeof(string);
        (string Action, HashSet<T> Chord)[] matches = [.. bindings.Where(entry => ControlCatalog.IsNicknameAction(entry.Key) == naming || (controller && ControlCatalog.IsDirection(entry.Key))).SelectMany(entry => entry.Value
            .Where(chord => chord.Length > 0 && chord.All(pressed.Contains))
            .Select(chord => (Action: entry.Key, Chord: chord.ToHashSet())))];

        (string Action, HashSet<T> Chord)[] preferred = [.. matches.Where(match => !matches.Any(other => match.Action != other.Action && ControlCatalog.ShareInputContext(match.Action, other.Action, controller) && match.Chord.IsProperSubsetOf(other.Chord)))];

        return preferred.Where(match => !preferred.Any(other => match.Action != other.Action && ControlCatalog.ShareInputContext(match.Action, other.Action, controller) && match.Chord.SetEquals(other.Chord)))
            .Select(match => match.Action).ToHashSet(StringComparer.Ordinal);
    }
}
