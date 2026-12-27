using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Battle;

/// <summary>
/// Shows a health reading and its independently supplied bar fill.
/// </summary>
public partial class HealthBar
{
    private const string _unknown = "unknown";
    private const string _healthy = "healthy";
    private const string _low = "low";
    private const string _critical = "critical";
    private const string _widthFormat = "width: {0:0.##}%";

    private string Band => Percent switch
    {
        null => _unknown,
        > 50 => _healthy,
        > 25 => _low,
        _ => _critical
    };

    private string? FillStyle => Percent is double percent
        ? string.Format(System.Globalization.CultureInfo.InvariantCulture, _widthFormat, Math.Clamp(Fill ?? percent, 0, 100))
        : null;

    /// <summary>
    /// Gets or sets the permitted health text.
    /// </summary>
    [Parameter]
    public string Reading { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the maximum HP when the exact total is public.
    /// </summary>
    [Parameter]
    public int? MaximumHp { get; set; }

    /// <summary>
    /// Gets or sets the accessible health description.
    /// </summary>
    [Parameter]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the health band input as a percentage, if known.
    /// </summary>
    [Parameter]
    public double? Percent { get; set; }

    /// <summary>
    /// Gets or sets the independent bar width as a percentage.
    /// </summary>
    [Parameter]
    public double? Fill { get; set; }

    /// <summary>
    /// Gets or sets optional condition labels.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }
}
