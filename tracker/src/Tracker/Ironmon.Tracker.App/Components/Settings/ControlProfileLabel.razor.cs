using Ironmon.Tracker.App.Controls;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Settings;

/// <summary>
/// Shows the control profile's name, device icon and connection status.
/// </summary>
public partial class ControlProfileLabel
{
    /// <summary>
    /// Gets or sets a remembered controller, or null for the keyboard.
    /// </summary>
    [Parameter]
    public ControllerProfile? Profile { get; set; }

    /// <summary>
    /// Gets or sets whether the controller is available for editing.
    /// </summary>
    [Parameter]
    public bool Connected { get; set; }
}
