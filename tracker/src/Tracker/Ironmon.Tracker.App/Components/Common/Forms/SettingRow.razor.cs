using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Forms;

/// <summary>
/// Connects one visible label to an editor and its contextual help, saved summary and validation feedback.
/// </summary>
public partial class SettingRow
{
    /// <summary>
    /// Gets or sets the visible name.
    /// </summary>
    [Parameter]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the ID of the associated control, or null for a group.
    /// </summary>
    [Parameter]
    public string? ControlId { get; set; }

    /// <summary>
    /// Gets or sets the explanation available through the help dialog.
    /// </summary>
    [Parameter]
    public string? Help { get; set; }

    /// <summary>
    /// Gets or sets the value or range displayed with the label.
    /// </summary>
    [Parameter]
    public string? Summary { get; set; }

    /// <summary>
    /// Gets or sets the visible error for the current edit.
    /// </summary>
    [Parameter]
    public string? Error { get; set; }

    /// <summary>
    /// Gets or sets additional layout classes.
    /// </summary>
    [Parameter]
    public string? Class { get; set; }

    /// <summary>
    /// Gets or sets the editor and optional related actions.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>
    /// Gets or sets the optional shortcut to the related control bindings.
    /// </summary>
    [Parameter]
    public EventCallback ShowBindings { get; set; }
}
