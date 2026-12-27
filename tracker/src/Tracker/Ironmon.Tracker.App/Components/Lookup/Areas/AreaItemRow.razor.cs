using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Areas;

/// <summary>
/// Presents pickup progress and category icons only for disclosed item identities.
/// </summary>
public partial class AreaItemRow
{
    /// <summary>
    /// Gets or sets the pickup entry with its revealed identities.
    /// </summary>
    [Parameter, EditorRequired]
    public AreaItemEntryPayload Item { get; set; } = null!;

    /// <summary>
    /// Gets or sets the game directory for the pickup's disclosed inventory icon.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }
}
