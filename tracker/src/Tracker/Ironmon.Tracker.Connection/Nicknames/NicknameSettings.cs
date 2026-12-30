using System.Collections.Immutable;

namespace Ironmon.Tracker.Connection.Nicknames;

/// <summary>
/// Holds naming preferences and private corrections for the active pairing.
/// </summary>
public sealed record NicknameSettings
{
    /// <summary>
    /// Whether to request suggestions without prompting.
    /// </summary>
    public bool AutomaticRequest { get; init; }

    /// <summary>
    /// Whether to accept valid suggestions without confirmation.
    /// </summary>
    public bool AutomaticApply { get; init; }

    /// <summary>
    /// Whether to retry invalid suggestions instead of showing the editor.
    /// </summary>
    public bool RejectInvalid { get; init; }

    /// <summary>
    /// Whether a single member of a pair may be rerolled.
    /// </summary>
    public bool IndividualRerolls { get; init; } = true;

    /// <summary>
    /// Whether to request names after starter selection.
    /// </summary>
    public bool AfterStarter { get; init; } = true;

    /// <summary>
    /// Whether to request names after a pivot.
    /// </summary>
    public bool AfterPivot { get; init; } = true;

    /// <summary>
    /// Whether to skip naming when the provider is unavailable.
    /// </summary>
    public bool SkipIfUnavailable { get; init; }

    /// <summary>
    /// How many seconds to wait for each response.
    /// </summary>
    public int ResponseSeconds { get; init; } = 5;

    /// <summary>
    /// Maximum attempts per request.
    /// </summary>
    public int Attempts { get; init; } = 3;

    /// <summary>
    /// Review timeout in seconds, or zero for unlimited review.
    /// </summary>
    public int ReviewSeconds { get; init; }

    /// <summary>
    /// When to save new corrections.
    /// </summary>
    public NicknameMemory Memory { get; init; } = NicknameMemory.Ask;

    /// <summary>
    /// Whether to use saved corrections independently of learning new ones.
    /// </summary>
    public bool UseReplacements { get; init; } = true;

    /// <summary>
    /// Exact corrections for this pairing.
    /// </summary>
    public ImmutableArray<NicknameReplacement> Replacements { get; init; } = [];

    /// <summary>
    /// Fields selected for sharing.
    /// </summary>
    public NicknameFields Sharing { get; init; } = NicknameFields.Full;
}
