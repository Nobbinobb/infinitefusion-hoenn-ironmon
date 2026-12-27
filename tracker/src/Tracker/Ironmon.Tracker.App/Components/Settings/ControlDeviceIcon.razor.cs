using Ironmon.Tracker.App.Controls;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Settings;

/// <summary>
/// Shows the input device associated with a control profile.
/// </summary>
public partial class ControlDeviceIcon
{
    /// <summary>
    /// Gets or sets the mapped gamepad or raw joystick to show in place of the keyboard.
    /// </summary>
    [Parameter]
    public ControllerProfile? Profile { get; set; }
}
