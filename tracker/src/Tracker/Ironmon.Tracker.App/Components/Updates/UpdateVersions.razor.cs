using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Updates;

/// <summary>
/// Shows the observed tracker version alongside a release or recovery target.
/// </summary>
public partial class UpdateVersions
{
    /// <summary>
    /// Gets or sets the currently observed version if known.
    /// </summary>
    [Parameter]
    public string? Installed { get; set; }

    /// <summary>
    /// Gets or sets the authenticated release or recovery version if known.
    /// </summary>
    [Parameter]
    public string? Target { get; set; }

    /// <summary>
    /// Gets or sets whether the running tracker is outside the installation.
    /// </summary>
    [Parameter]
    public bool Standalone { get; set; }

    /// <summary>
    /// Gets or sets whether the target is a recovery copy.
    /// </summary>
    [Parameter]
    public bool Recovery { get; set; }
}
