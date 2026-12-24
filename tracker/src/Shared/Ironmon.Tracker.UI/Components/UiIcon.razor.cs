using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.UI.Components;

/// <summary>
/// Renders reusable outline icons independently of the installed platform icon font.
/// </summary>
public partial class UiIcon
{
    /// <summary>
    /// Gets or sets the semantic icon to display.
    /// </summary>
    [Parameter]
    public UiIconKind Kind { get; set; }
}
