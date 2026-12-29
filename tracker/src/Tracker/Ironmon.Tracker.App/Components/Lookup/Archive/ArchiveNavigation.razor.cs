using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Archive;

/// <summary>
/// Keeps the run picker mounted while the archive refreshes its header.
/// </summary>
public partial class ArchiveNavigation
{
    /// <summary>
    /// Gets or sets the current archive navigation controls.
    /// </summary>
    [Parameter, EditorRequired]
    public RenderFragment ChildContent { get; set; } = null!;

    /// <summary>
    /// Gets a stable fragment for the section outlet so a refresh between focus and click
    /// updates the controls without recreating the open picker.
    /// </summary>
    private RenderFragment Navigation => field ??= builder => ChildContent(builder);
}
