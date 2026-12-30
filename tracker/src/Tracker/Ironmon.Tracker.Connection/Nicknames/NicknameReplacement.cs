using System.Globalization;
using System.Text;

namespace Ironmon.Tracker.Connection.Nicknames;

/// <summary>
/// Associates an exact provider suggestion with a preferred nickname.
/// </summary>
/// <remarks>
/// Creates a pair for the current provider.
/// </remarks>
/// <param name="Suggestion">Original spelling, including case and punctuation.</param>
/// <param name="Replacement">Preferred spelling.</param>
public sealed record NicknameReplacement(string Suggestion, string Replacement)
{
    /// <summary>
    /// Maximum number of Unicode scalars in an original suggestion.
    /// </summary>
    public const int SourceLimit = 128;

    /// <summary>
    /// Maximum length of a nickname in the game's alphabet.
    /// </summary>
    public const int NameLimit = 16;

    /// <summary>
    /// Characters available in the game's nickname editor.
    /// </summary>
    public const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789ÀÁÂÄÃàáâäãÆæÈÉÊËèéêëÇçÌÍÎÏìíîïÑñÒÓÔÖÕòóôöõÝýÙÚÛÜùúûü .,'-!?♂♀";

    /// <summary>
    /// Checks the structure of the original without rejecting correctable game input.
    /// </summary>
    /// <param name="value">Exact provider suggestion.</param>
    /// <returns>Whether the value is safe to show and retain as a rule key.</returns>
    public static bool IsSafeSuggestion(string? value)
        => !string.IsNullOrWhiteSpace(value) && value.EnumerateRunes().Count() <= SourceLimit && !HasHiddenCharacters(value);

    /// <summary>
    /// Checks for characters that can affect the layout or reading direction of the editor.
    /// </summary>
    /// <param name="value">The text to check.</param>
    /// <returns>Whether the text contains an invisible formatting character or separator.</returns>
    public static bool HasHiddenCharacters(string value)
        => value.EnumerateRunes().Any(r => Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);

    /// <summary>
    /// Checks that a game-approved correction can be stored in this provider's profile.
    /// </summary>
    /// <returns>Whether the suggestion and replacement are distinct, safe and within the supported lengths.</returns>
    public bool CanSave()
    {
        return IsSafeSuggestion(Suggestion)
            && Replacement is { Length: > 0 and <= NameLimit }
            && Replacement != Suggestion
            && Replacement == Replacement.Trim()
            && Replacement.All(Alphabet.Contains);
    }
}
