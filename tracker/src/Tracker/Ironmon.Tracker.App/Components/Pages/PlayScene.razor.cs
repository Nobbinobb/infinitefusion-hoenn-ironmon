using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Pages;

/// <summary>
/// Renders the lake with the Play action or a gameplay prompt.
/// </summary>
public partial class PlayScene
{
    /// <summary>
    /// Gets or sets the action that opens the main menu.
    /// </summary>
    [Parameter]
    public EventCallback PlayRequested { get; set; }

    /// <summary>
    /// Gets or sets the optional prompt presented over the lake.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }
}
