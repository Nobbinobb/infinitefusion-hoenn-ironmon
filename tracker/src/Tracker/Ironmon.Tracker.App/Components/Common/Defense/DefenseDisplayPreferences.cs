namespace Ironmon.Tracker.App.Components.Common.Defense;

/// <summary>
/// Remembers the damage unit across opponents and runners for this window.
/// </summary>
public sealed class DefenseDisplayPreferences
{
    /// <summary>
    /// Gets or sets whether to show damage relative to a normal hit as a percentage.
    /// </summary>
    public bool Percentage { get; set; }
}
