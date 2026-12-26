using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Forms;

/// <summary>
/// Displays a labelled group of mutually exclusive choices.
/// </summary>
public partial class ChoiceBar
{
    /// <summary>
    /// Gets or sets the available choices in display order.
    /// </summary>
    [Parameter]
    public IReadOnlyList<(string Key, string Label, bool Disabled)> Choices { get; set; } = [];

    /// <summary>
    /// Gets or sets the optional icons keyed by choice identifier.
    /// </summary>
    [Parameter]
    public IReadOnlyDictionary<string, UiIconKind>? Icons { get; set; }

    /// <summary>
    /// Gets or sets the group label.
    /// </summary>
    [Parameter]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the current choice.
    /// </summary>
    [Parameter]
    public string Value { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the requested choice callback.
    /// </summary>
    [Parameter]
    public EventCallback<string> ValueChanged { get; set; }
}
