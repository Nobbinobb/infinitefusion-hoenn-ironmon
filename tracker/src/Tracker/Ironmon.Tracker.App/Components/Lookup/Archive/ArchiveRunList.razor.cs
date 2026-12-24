using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Archive;

/// <summary>
/// Shows a single page of archived runs with both final team positions when recorded.
/// </summary>
public partial class ArchiveRunList
{
    /// <summary>
    /// Gets or sets the runs belonging to this file.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<CompletedRunRecipePayload> Recipes { get; set; } = [];

    /// <summary>
    /// Gets or sets the file's independent paging state.
    /// </summary>
    [Parameter, EditorRequired]
    public PaginationState Page { get; set; } = null!;

    /// <summary>
    /// Gets or sets the installation containing cached sprites.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the callback opening a recorded run.
    /// </summary>
    [Parameter]
    public EventCallback<string> RunSelected { get; set; }
}
