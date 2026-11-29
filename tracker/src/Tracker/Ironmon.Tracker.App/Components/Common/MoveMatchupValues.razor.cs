using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common;

/// <summary>
/// Displays one move's effectiveness icons for the visible battlers in field order.
/// </summary>
public partial class MoveMatchupValues
{
    /// <summary>
    /// Gets or sets the visible active targets in field order.
    /// </summary>
    [Parameter]
    public IReadOnlyList<MoveMatchupTarget> Targets { get; set; } = [];

    /// <summary>
    /// Gets or sets the move's currently displayed attacking type.
    /// </summary>
    [Parameter]
    public required string Type { get; set; }

    /// <summary>
    /// Gets or sets the damage category used to omit status moves.
    /// </summary>
    [Parameter]
    public MoveCategory Category { get; set; }

    /// <summary>
    /// Gets or sets the game root used to resolve target portraits.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets whether to include target portraits, individual names, and result captions.
    /// </summary>
    [Parameter]
    public bool ShowNames { get; set; }

    /// <summary>
    /// Gets the compact description of how the target responds to the attacking type.
    /// </summary>
    /// <param name="effect">The calculated type matchup, if both types are known.</param>
    /// <returns>The localization key for the target's result.</returns>
    private static string GetShortResultKey(MoveEffectiveness? effect) => effect switch
    {
        MoveEffectiveness.Double or MoveEffectiveness.Quadruple => "Common.Move.Weak",
        MoveEffectiveness.Half or MoveEffectiveness.Quarter => "Common.Move.Resists",
        MoveEffectiveness.Immune => "Common.Move.NoEffect",
        MoveEffectiveness.Neutral => "Common.Move.Neutral",
        _ => "Common.Move.Unknown"
    };
}
