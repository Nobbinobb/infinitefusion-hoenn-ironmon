using System.Text.Json;

namespace Ironmon.Tracker.Connection.Nicknames;

/// <summary>
/// Connects a game naming session to the paired app without exposing setup credentials.
/// </summary>
public interface INicknameExchange
{
    /// <summary>
    /// Signals that settings or availability changed.
    /// </summary>
    event Action? Changed;

    /// <summary>
    /// Gets whether the user opted into the provider.
    /// </summary>
    bool Enabled { get; }

    /// <summary>
    /// Gets the authenticated display name, or null while disconnected.
    /// </summary>
    string? ConnectedApp { get; }

    /// <summary>
    /// Gets the local pairing generation, which changes when credentials are replaced.
    /// </summary>
    int Generation { get; }

    /// <summary>
    /// Gets the current preferences for this pairing.
    /// </summary>
    NicknameSettings Settings { get; }

    /// <summary>
    /// Requests one attempt for the specified slots.
    /// </summary>
    /// <param name="request">The attempt, its full party context and target slots.</param>
    /// <param name="cancellationToken">Cancels the outstanding attempt when the game moves on.</param>
    /// <returns>The provider decision and any proposed names.</returns>
    Task<NicknameReply> RequestAsync(NicknameRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Settles one or more slots from an earlier suggestion.
    /// </summary>
    /// <param name="completion">The outcome and any edits approved for future requests.</param>
    /// <param name="cancellationToken">Cancels the operation before settlement.</param>
    /// <returns>Completion of the result notification and any persisted edits.</returns>
    Task CompleteAsync(NicknameCompletion completion, CancellationToken cancellationToken);
}

/// <summary>
/// Represents one game request before applying the user's field selection.
/// </summary>
/// <remarks>
/// Initializes an attempt for one or both members of the current selection.
/// </remarks>
/// <param name="Id">Unique attempt identifier on the game connection.</param>
/// <param name="Generation">The pairing that initiated naming.</param>
/// <param name="Members">The array of one or two Pokémon in slot order.</param>
/// <param name="Targets">One-based slot identifiers to name.</param>
public sealed record NicknameRequest(string Id, int Generation, JsonElement Members, int[] Targets);

/// <summary>
/// Reports the result of one attempt, independently of the game's retry policy.
/// </summary>
public enum NicknameReplyStatus
{
    /// <summary>
    /// No authenticated provider was available.
    /// </summary>
    Unavailable = 0,

    /// <summary>
    /// Each requested slot received a suggestion for game validation.
    /// </summary>
    Suggested = 1,

    /// <summary>
    /// The provider explicitly declined this request.
    /// </summary>
    Passed = 2,

    /// <summary>
    /// The reply could not supply exactly the requested slots.
    /// </summary>
    Invalid = 3,

    /// <summary>
    /// The response deadline expired.
    /// </summary>
    TimedOut = 4
}

/// <summary>
/// Represents an answer after applying saved replacements.
/// </summary>
/// <remarks>
/// Initializes an attempt result with suggestions in target order.
/// </remarks>
/// <param name="Status">The decision for this attempt.</param>
/// <param name="Suggestions">The entire requested selection or an empty array.</param>
public sealed record NicknameReply(NicknameReplyStatus Status, NicknameSuggestion[] Suggestions);

/// <summary>
/// Keeps exact provider input alongside the name shown to the player.
/// </summary>
/// <remarks>
/// Initializes one slot's proposed nickname.
/// </remarks>
/// <param name="Slot">One-based member index.</param>
/// <param name="Original">The unchanged suggestion.</param>
/// <param name="Name">The name to validate after any exact replacement.</param>
/// <param name="Replaced">Whether a saved rule was applied.</param>
/// <param name="Prior">An existing correction to confirm before overwriting when automatic replacement is off, or null.</param>
public sealed record NicknameSuggestion(int Slot, string Original, string Name, bool Replaced, string? Prior = null);

/// <summary>
/// Settles the final disposition of a selection or an individually rerolled slot.
/// </summary>
/// <remarks>
/// Initializes the decision for the specified attempt and slots.
/// </remarks>
/// <param name="Id">The game attempt identifier.</param>
/// <param name="Generation">The pairing for which the suggestions were made.</param>
/// <param name="Outcome">The final disposition of these slots.</param>
/// <param name="Replacements">Only player-approved edits to learn if applied.</param>
/// <param name="Slots">One-based member indices or null for all remaining slots.</param>
public sealed record NicknameCompletion(string Id, int Generation, string Outcome, NicknameReplacement[] Replacements, int[]? Slots = null)
{
    /// <summary>
    /// Only applied names are eligible to create or update a replacement.
    /// </summary>
    public const string Applied = "applied";

    /// <summary>
    /// The player kept the existing names.
    /// </summary>
    public const string Skipped = "skipped";

    /// <summary>
    /// The suggestion did not pass validation.
    /// </summary>
    public const string Rejected = "rejected";

    /// <summary>
    /// A later suggestion superseded this slot.
    /// </summary>
    public const string Rerolled = "rerolled";

    /// <summary>
    /// The game stopped waiting for this attempt.
    /// </summary>
    public const string Cancelled = "cancelled";

    /// <summary>
    /// The response or review deadline elapsed.
    /// </summary>
    public const string Timeout = "timeout";

    /// <summary>
    /// The provider explicitly passed on the request.
    /// </summary>
    public const string Passed = "passed";
}
