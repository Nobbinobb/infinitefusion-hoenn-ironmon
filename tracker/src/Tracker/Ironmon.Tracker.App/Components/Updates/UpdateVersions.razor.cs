using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Updates;

/// <summary>
/// Shows the observed tracker version alongside the offered release.
/// </summary>
public partial class UpdateVersions
{
    /// <summary>
    /// Gets or sets the currently observed version if known.
    /// </summary>
    [Parameter]
    public string? Installed { get; set; }

    /// <summary>
    /// Gets or sets the authenticated release version if known.
    /// </summary>
    [Parameter]
    public string? Target { get; set; }

    /// <summary>
    /// Gets or sets the signed build numbers for a replacement of the installed version.
    /// </summary>
    [Parameter]
    public (long Installed, long Available)? Builds { get; set; }

    /// <summary>
    /// Gets or sets whether the offered release uses the test channel.
    /// </summary>
    [Parameter]
    public bool TestRelease { get; set; }

    /// <summary>
    /// Gets or sets whether the running tracker is outside the installation.
    /// </summary>
    [Parameter]
    public bool Standalone { get; set; }
}
