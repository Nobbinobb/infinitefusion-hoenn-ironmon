using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Pages;

/// <summary>
/// Summarizes the recorded rules of a run for save selection and review.
/// </summary>
public partial class RunRules
{
    /// <summary>
    /// Gets or sets the immutable rule snapshot for this view.
    /// </summary>
    [Parameter]
    public IronmonRunRules Rules { get; set; } = new();
}
