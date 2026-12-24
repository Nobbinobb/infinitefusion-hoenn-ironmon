using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Settings;

/// <summary>
/// Renders a group of switches keyed by their stable settings names.
/// </summary>
public partial class FeatureGroup
{
    /// <summary>
    /// Gets or sets the group title.
    /// </summary>
    [Parameter]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the heading icon.
    /// </summary>
    [Parameter]
    public UiIconKind Icon { get; set; }

    /// <summary>
    /// Gets or sets the visible settings in display order.
    /// </summary>
    [Parameter]
    public IReadOnlyList<FeatureOption> Features { get; set; } = [];

    /// <summary>
    /// Gets or sets the host callback dispatching the change.
    /// </summary>
    [Parameter]
    public EventCallback<(FeatureOption Option, bool Value)> Changed { get; set; }

    /// <summary>
    /// Gets or sets additional settings requiring custom controls.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>
    /// Gets or sets the optional shortcut to the related control bindings.
    /// </summary>
    [Parameter]
    public EventCallback ShowBindings { get; set; }
}
