using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Starter;

/// <summary>
/// Shows a revealed starter's identity and inspectable visual components during confirmation.
/// </summary>
public partial class StarterIdentity
{
    /// <summary>
    /// Gets or sets the game installation directory for the sprite cache.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the game-provided path to the candidate sprite.
    /// </summary>
    [Parameter]
    public string? SpritePath { get; set; }

    /// <summary>
    /// Gets or sets the revealed species name, when supplied.
    /// </summary>
    [Parameter]
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the revealed base stat total, when supplied.
    /// </summary>
    [Parameter]
    public int? BaseStatTotal { get; set; }
}
