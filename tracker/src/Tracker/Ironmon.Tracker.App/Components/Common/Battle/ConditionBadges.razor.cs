using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Battle;

/// <summary>
/// Displays the visible major condition and confusion independently.
/// </summary>
public partial class ConditionBadges
{
    private const string _healthy = "NONE";
    private const string _poison = "POISON";
    private const string _burn = "BURN";
    private const string _paralysis = "PARALYSIS";
    private const string _sleep = "SLEEP";
    private const string _frozen = "FROZEN";
    private const string _poisonKey = "Player.Card.Poisoned";
    private const string _burnKey = "Player.Card.Burned";
    private const string _paralysisKey = "Player.Card.Paralyzed";
    private const string _sleepKey = "Player.Card.Asleep";
    private const string _frozenKey = "Player.Card.Frozen";
    private const string _unknownKey = "Player.Card.StatusUnknown";

    /// <summary>
    /// Gets or sets the public major condition.
    /// </summary>
    [Parameter]
    public string? Status { get; set; }

    /// <summary>
    /// Gets or sets whether confusion is visible.
    /// </summary>
    [Parameter]
    public bool Confused { get; set; }

    /// <summary>
    /// Gets or sets whether to use the compact battle abbreviation on a recipient card.
    /// </summary>
    [Parameter]
    public bool Compact { get; set; }

    /// <summary>
    /// Gets the status abbreviation with the full description retained in the tooltip.
    /// </summary>
    private string Abbreviation => Status switch
    {
        _poison => "PSN",
        _burn => "BRN",
        _paralysis => "PAR",
        _sleep => "SLP",
        _frozen => "FRZ",
        _ => Text[_unknownKey].Value
    };

    /// <summary>
    /// Gets the localized major condition key.
    /// </summary>
    private string StatusKey => Status switch
    {
        _poison => _poisonKey,
        _burn => _burnKey,
        _paralysis => _paralysisKey,
        _sleep => _sleepKey,
        _frozen => _frozenKey,
        _ => _unknownKey
    };
}
