using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Archive;

/// <summary>
/// Navigates the run list for one archived save file.
/// </summary>
public partial class ArchivePager
{
    /// <summary>
    /// Gets or sets the page retained by the list owner.
    /// </summary>
    [Parameter, EditorRequired]
    public PaginationState State { get; set; } = null!;

    /// <summary>
    /// Gets or sets whether to use the compact previous and next controls inside a summary.
    /// </summary>
    [Parameter]
    public bool Compact { get; set; }

    /// <summary>
    /// Gets or sets the accessible description of the paged content.
    /// </summary>
    [Parameter]
    public string? Label { get; set; }

    /// <summary>
    /// Gets or sets the number of runs for this file.
    /// </summary>
    [Parameter]
    public int Total { get; set; }

    /// <summary>
    /// Gets or sets the notification that the list should display a different page.
    /// </summary>
    [Parameter]
    public EventCallback Changed { get; set; }

    /// <summary>
    /// Selects a page within the current file.
    /// </summary>
    /// <param name="index">The zero-based page number.</param>
    /// <returns>Completion of the owner notification.</returns>
    private Task GoTo(int index)
    {
        State.Select(Math.Clamp(index, 0, State.GetMaximumPage(Total)));
        return Changed.InvokeAsync();
    }
}
