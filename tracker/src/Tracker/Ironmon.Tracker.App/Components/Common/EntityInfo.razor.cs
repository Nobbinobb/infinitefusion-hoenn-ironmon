using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common;

/// <summary>
/// Displays the public description of an item or ability in a dismissible dialog.
/// </summary>
public partial class EntityInfo
{
    private const string _defaultFallback = "Redesign.DescriptionUnavailable";

    /// <summary>
    /// Gets or sets the visible item or ability name.
    /// </summary>
    [Parameter]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the localized entity kind.
    /// </summary>
    [Parameter]
    public string Kind { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the public game wording, when available.
    /// </summary>
    [Parameter]
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the localized description fallback key for this kind.
    /// </summary>
    [Parameter]
    public string FallbackKey { get; set; } = _defaultFallback;

    /// <summary>
    /// Gets or sets the accessible close label.
    /// </summary>
    [Parameter]
    public string? CloseLabel { get; set; }

    /// <summary>
    /// Gets or sets the return callback for the originating row.
    /// </summary>
    [Parameter]
    public EventCallback Closed { get; set; }
}
