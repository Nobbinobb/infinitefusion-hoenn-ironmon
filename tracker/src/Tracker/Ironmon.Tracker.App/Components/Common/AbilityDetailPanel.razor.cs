using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common;

/// <summary>
/// Displays all legally known information for a selected ability.
/// </summary>
public partial class AbilityDetailPanel
{
    /// <summary>
    /// Gets or sets the selected ability.
    /// </summary>
    [Parameter]
    public AbilitySnapshot Ability { get; set; } = null!;

    /// <summary>
    /// Gets or sets the callback raised when the panel should close.
    /// </summary>
    [Parameter]
    public EventCallback Closed { get; set; }

}
