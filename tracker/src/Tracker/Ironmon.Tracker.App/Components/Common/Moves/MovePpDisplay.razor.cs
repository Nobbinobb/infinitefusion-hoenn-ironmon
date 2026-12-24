using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Moves;

/// <summary>
/// Shows a move's remaining and maximum PP when known, or the supplied observation.
/// </summary>
public partial class MovePpDisplay
{
    /// <summary>
    /// Gets or sets the known remaining PP, or null when undisclosed.
    /// </summary>
    [Parameter]
    public int? Current { get; set; }

    /// <summary>
    /// Gets or sets the maximum PP, or zero when unavailable.
    /// </summary>
    [Parameter]
    public int Total { get; set; }

    /// <summary>
    /// Gets or sets the public reading to show when the full count is unavailable.
    /// </summary>
    [Parameter]
    public string Fallback { get; set; } = string.Empty;
}
