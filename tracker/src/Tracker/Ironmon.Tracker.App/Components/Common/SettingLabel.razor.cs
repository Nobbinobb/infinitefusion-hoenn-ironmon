using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common;

/// <summary>
/// Presents a setting label with optional mouse and keyboard accessible help.
/// </summary>
public partial class SettingLabel
{
    private const string HelpLabelKey = "Settings.Help.Label";
    private bool _helpOpen;

    /// <summary>
    /// Gets or sets the visible setting label.
    /// </summary>
    [Parameter]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the control identified by the label, when present.
    /// </summary>
    [Parameter]
    public string? ControlId { get; set; }

    /// <summary>
    /// Gets or sets the explanatory text shown by the help button.
    /// </summary>
    [Parameter]
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the optional shortcut to the related control bindings.
    /// </summary>
    [Parameter]
    public EventCallback ShowBindings { get; set; }

    /// <summary>
    /// Gets or sets the optional illustration shown above the explanation.
    /// </summary>
    [Parameter]
    public RenderFragment? HelpContent { get; set; }

    /// <summary>
    /// Opens or dismisses the setting's help dialog.
    /// </summary>
    /// <param name="open">Whether to show help.</param>
    private void SetHelpOpen(bool open)
        => _helpOpen = open;
}
