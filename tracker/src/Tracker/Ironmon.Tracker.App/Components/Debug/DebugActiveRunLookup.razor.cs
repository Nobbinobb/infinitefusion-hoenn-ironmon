using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Debug;

/// <summary>
/// Presents generated Pokémon lookup for the active debug run.
/// </summary>
public partial class DebugActiveRunLookup
{
    /// <summary>
    /// Gets or sets whether to offer search alongside the authorized battle rows.
    /// </summary>
    [Parameter]
    public bool CanSearch { get; set; } = true;

    /// <summary>
    /// Gets or sets permitted battle participants shown while the search is empty.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>
    /// Gets or sets the connected game installation directory.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the species opened when navigation originates in the Pokemon inspector.
    /// </summary>
    [Parameter]
    public string? InitialSpeciesId { get; set; }
}
