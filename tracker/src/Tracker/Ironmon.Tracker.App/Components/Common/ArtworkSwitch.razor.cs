using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common;

/// <summary>
/// Switches the current tracker's scenery between painted and pixel artwork.
/// </summary>
public partial class ArtworkSwitch
{
    internal const string SceneryParameter = "PaintedScenery";
    internal const string ChangeParameter = "PaintedSceneryChanged";

    /// <summary>
    /// Gets or sets the current session style.
    /// </summary>
    [CascadingParameter(Name = SceneryParameter)]
    public bool Painted { get; set; }

    /// <summary>
    /// Gets or sets the session style callback.
    /// </summary>
    [CascadingParameter(Name = ChangeParameter)]
    public EventCallback<bool> Changed { get; set; }
}
