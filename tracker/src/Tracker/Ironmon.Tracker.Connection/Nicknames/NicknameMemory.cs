namespace Ironmon.Tracker.Connection.Nicknames;

/// <summary>
/// Specifies when to save corrections to provider suggestions.
/// </summary>
public enum NicknameMemory
{
    /// <summary>
    /// Never learn new corrections.
    /// </summary>
    Never = 0,

    /// <summary>
    /// Ask before saving each edit.
    /// </summary>
    Ask = 1,

    /// <summary>
    /// Save corrections to invalid suggestions automatically.
    /// </summary>
    InvalidOnly = 2
}
