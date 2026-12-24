namespace Ironmon.Tracker.App.Components.Player;

/// <summary>
/// Identifies the two presentations of the same ordered evolution requirements.
/// </summary>
public enum RequirementDisplay
{
    /// <summary>
    /// Shows the first requirement and a count of the others.
    /// </summary>
    Summary = 0,

    /// <summary>
    /// Shows every requirement in the read-only dialog.
    /// </summary>
    All = 1
}
