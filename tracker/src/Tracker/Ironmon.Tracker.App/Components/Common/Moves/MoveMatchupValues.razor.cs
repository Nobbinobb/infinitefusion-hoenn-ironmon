using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Moves;

/// <summary>
/// Displays one move's effectiveness icons for the visible battlers in field order.
/// </summary>
public partial class MoveMatchupValues
{
    private const string _matchupKey = "Common.Move.MatchupValue";
    private const string _multiplier = "0.##";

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
    /// Gets or sets the highlighted field position without removing other matchups.
    /// </summary>
    [Parameter]
    public int? HighlightedPosition { get; set; }

    /// <summary>
    /// Gets or sets the move's power and accuracy for each opponent or ally.
    /// </summary>
    [Parameter]
    public RenderFragment<MoveMatchupTarget>? Metrics { get; set; }

    /// <summary>
    /// Computes each visible matchup once for the icon and the accessible description.
    /// </summary>
    /// <returns>The target, disclosed type effectiveness and description in field order.</returns>
    private IEnumerable<(MoveMatchupTarget Target, MoveEffectiveness? Effect, string Description)> GetMatchups()
    {
        foreach (MoveMatchupTarget target in Targets)
        {
            MoveEffectiveness? effect = MovePresentation.CalculateEffectiveness(Type, Category, target.Types);
            string description = Text[_matchupKey, target.FormatLabel(Text), Text[MovePresentation.GetEffectivenessLabelKey(effect)]];
            yield return (target, effect, description);
        }
    }

    /// <summary>
    /// Gets the compact description of how the target responds to the attacking type.
    /// </summary>
    /// <param name="effect">The calculated type matchup, if both types are known.</param>
    /// <returns>The localization key for the target's result.</returns>
    private static string GetShortResultKey(MoveEffectiveness? effect)
    {
        return effect switch
        {
            MoveEffectiveness.Double or MoveEffectiveness.Quadruple => "Common.Move.Weak",
            MoveEffectiveness.Half or MoveEffectiveness.Quarter => "Common.Move.Resists",
            MoveEffectiveness.Immune => "Common.Move.NoEffect",
            MoveEffectiveness.Neutral => "Common.Move.Neutral",
            _ => "Common.Move.Unknown"
        };
    }

    /// <summary>
    /// Formats a public type matchup for the target comparison column.
    /// </summary>
    /// <param name="effect">The observed type matchup.</param>
    /// <returns>The localized numeric multiplier.</returns>
    private static string GetMultiplier(MoveEffectiveness effect)
    {
        decimal value = effect switch
        {
            MoveEffectiveness.Immune => 0m,
            MoveEffectiveness.Quarter => .25m,
            MoveEffectiveness.Half => .5m,
            MoveEffectiveness.Double => 2m,
            MoveEffectiveness.Quadruple => 4m,
            _ => 1m
        };

        return $"{value.ToString(_multiplier, System.Globalization.CultureInfo.CurrentCulture)}×";
    }
}
