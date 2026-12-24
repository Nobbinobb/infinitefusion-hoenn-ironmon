using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Areas;

/// <summary>
/// Renders the selected weather or time symbol in the picker and its summary.
/// </summary>
public partial class EncounterConditionIcon
{
    /// <summary>
    /// Gets or sets the line artwork for the condition.
    /// </summary>
    [Parameter, EditorRequired]
    public required string Path { get; set; }
}
