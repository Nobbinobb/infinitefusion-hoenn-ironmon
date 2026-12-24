using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Forms;

/// <summary>
/// Edits an integer using bounded steps and the same validation callback as direct input.
/// </summary>
public partial class NumberField
{
    /// <summary>
    /// Gets or sets the stable input identifier.
    /// </summary>
    [Parameter]
    public string? ControlId { get; set; }

    /// <summary>
    /// Gets or sets the accessible field name used by step buttons.
    /// </summary>
    [Parameter]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the label for an unset value.
    /// </summary>
    [Parameter]
    public string? Placeholder { get; set; }

    /// <summary>
    /// Gets or sets the last accepted value.
    /// </summary>
    [Parameter]
    public int? Value { get; set; }

    /// <summary>
    /// Gets or sets the smallest nonempty value.
    /// </summary>
    [Parameter]
    public int Min { get; set; }

    /// <summary>
    /// Gets or sets the greatest value.
    /// </summary>
    [Parameter]
    public int Max { get; set; }

    /// <summary>
    /// Gets or sets whether the last edit was rejected.
    /// </summary>
    [Parameter]
    public bool Invalid { get; set; }

    /// <summary>
    /// Gets or sets whether stepping below the minimum clears the value.
    /// </summary>
    [Parameter]
    public bool AllowEmpty { get; set; }

    /// <summary>
    /// Gets or sets the validation and persistence callback.
    /// </summary>
    [Parameter]
    public EventCallback<ChangeEventArgs> Changed { get; set; }

    /// <summary>
    /// Advances one step, skipping the gap between unset and the first allowed value.
    /// </summary>
    /// <param name="direction">One to increase or negative one to decrease.</param>
    /// <returns>The completion of the owner's validation and persistence.</returns>
    private Task StepAsync(int direction)
    {
        int next = Value is int value ? value + direction : Min;
        int? result = next < Min && AllowEmpty ? null : Math.Clamp(next, Min, Max);
        return Changed.InvokeAsync(new() { Value = result });
    }
}
