namespace Ironmon.Tracker.App.Components.Common.Forms;

/// <summary>
/// Identifies which component supplies a switch's visible label.
/// </summary>
public enum LabelMode
{
    /// <summary>
    /// The switch renders a visible label.
    /// </summary>
    Inline = 0,

    /// <summary>
    /// A containing setting row provides a label bound to the input ID.
    /// </summary>
    External = 1
}
