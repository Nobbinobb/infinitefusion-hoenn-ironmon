using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Forms;

/// <summary>
/// Presents a labeled switch using the shared settings appearance.
/// </summary>
public partial class ToggleField
{
    private const string ControlIdPrefix = "setting-switch-";
    private const string IdFormat = "N";
    private readonly string _controlId = ControlIdPrefix + Guid.NewGuid().ToString(IdFormat);

    /// <summary>
    /// Gets or sets an explicit identifier to bind to an external label.
    /// </summary>
    [Parameter]
    public string? ControlId { get; set; }

    /// <summary>
    /// Gets or sets the owner of the switch label.
    /// </summary>
    [Parameter]
    public LabelMode LabelMode { get; set; }

    /// <summary>
    /// Gets the stable ID of the input.
    /// </summary>
    private string InputId => ControlId ?? _controlId;

    /// <summary>
    /// Gets or sets the visible and accessible switch label.
    /// </summary>
    [Parameter]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets whether the switch is enabled.
    /// </summary>
    [Parameter]
    public bool Value { get; set; }

    /// <summary>
    /// Gets or sets the callback receiving the requested switch state.
    /// </summary>
    [Parameter]
    public EventCallback<bool> ValueChanged { get; set; }

    /// <summary>
    /// Gets or sets whether changes are temporarily unavailable.
    /// </summary>
    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>
    /// Gets or sets the surrounding layout classes.
    /// </summary>
    [Parameter]
    public string? Class { get; set; }

    /// <summary>
    /// Gets or sets whether descriptive text precedes the switch.
    /// </summary>
    [Parameter]
    public bool LabelFirst { get; set; }

    /// <summary>
    /// Gets or sets help text available beside the label in the label-first layout.
    /// </summary>
    [Parameter]
    public string? Description { get; set; }

    /// <summary>
    /// Forwards the native checkbox state to the owning view.
    /// </summary>
    /// <param name="args">The checkbox change event.</param>
    /// <returns>A task representing delivery of the updated state.</returns>
    private Task HandleChangeAsync(ChangeEventArgs args)
        => Disabled ? Task.CompletedTask : ValueChanged.InvokeAsync(args.Value is true);
}
