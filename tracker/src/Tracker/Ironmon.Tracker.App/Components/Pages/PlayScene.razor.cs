using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Pages;

/// <summary>
/// Keeps the lake canvases mounted while a connection or gameplay prompt covers Play.
/// </summary>
public partial class PlayScene
{
    /// <summary>
    /// Gets or sets the action that opens the main menu.
    /// </summary>
    [Parameter]
    public EventCallback PlayRequested { get; set; }

    /// <summary>
    /// Gets or sets whether to hide Play while the game connects.
    /// </summary>
    [Parameter]
    public bool Waiting { get; set; }

    /// <summary>
    /// Gets or sets the optional prompt presented over the lake.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }
}
