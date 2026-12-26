using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Stats;

/// <summary>
/// Shows the current statistics label with an accessible explanation.
/// </summary>
public partial class StatHeading
{
    private bool _open;

    /// <summary>
    /// Gets or sets the visible heading for this display mode.
    /// </summary>
    [Parameter, EditorRequired]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the label for the information button and dialog.
    /// </summary>
    [Parameter, EditorRequired]
    public string HelpTitle { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the explanation of the values shown.
    /// </summary>
    [Parameter, EditorRequired]
    public string Explanation { get; set; } = string.Empty;

    /// <summary>
    /// Opens the explanation for the current heading.
    /// </summary>
    private void OpenHelp()
        => _open = true;

    /// <summary>
    /// Returns to the current statistics view.
    /// </summary>
    private void CloseHelp()
        => _open = false;
}
