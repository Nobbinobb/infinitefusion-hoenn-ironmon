using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common;

/// <summary>
/// Shows the shared lettered set selector for live and archived Adaptive Machine views.
/// </summary>
public partial class AdaptiveMachineSetPicker
{
    /// <summary>
    /// Gets or sets the number of available set slots.
    /// </summary>
    [Parameter]
    public int Count { get; set; }

    /// <summary>
    /// Gets or sets the currently displayed zero-based set index.
    /// </summary>
    [Parameter]
    public int SelectedIndex { get; set; }

    /// <summary>
    /// Gets or sets the callback for highlighting one of the sets.
    /// </summary>
    [Parameter]
    public EventCallback<int> SelectedIndexChanged { get; set; }
}
