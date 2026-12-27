using Microsoft.AspNetCore.Components;
using System.Globalization;
using PowerRow = (string Outcome, string Value, string Chance, string Summary, bool Healing);

namespace Ironmon.Tracker.App.Components.Common.Moves;

/// <summary>
/// Displays all legally known information for a selected move.
/// </summary>
public partial class MoveDetailPanel
{
    private const string _chanceKey = "Common.Move.Chance";
    private bool _perUse;
    private const string DashText = "—";
    private const string ZeroPowerText = "0";
    private const string UnknownPowerText = "???";
    private const string ChanceNumberFormat = "0.##";
    private const string _increasedAccuracy = "tracker-base-positive";
    private const string _decreasedAccuracy = "tracker-base-negative";

    /// <summary>
    /// Gets or sets the current player-side cursor position, if observed.
    /// </summary>
    [Parameter]
    public int? HighlightedPosition { get; set; }

    /// <summary>
    /// Gets or sets whether this move receives the same-type attack bonus.
    /// </summary>
    [Parameter]
    public bool Stab { get; set; }

    /// <summary>
    /// Gets or sets the localized move name.
    /// </summary>
    [Parameter]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the stable identifier for move-specific battle rules.
    /// </summary>
    [Parameter]
    public string? MoveId { get; set; }

    /// <summary>
    /// Gets or sets the stable move type identifier.
    /// </summary>
    [Parameter]
    public string Type { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the move damage category.
    /// </summary>
    [Parameter]
    public MoveCategory Category { get; set; }

    /// <summary>
    /// Gets or sets the localized move description.
    /// </summary>
    [Parameter]
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the base move power.
    /// </summary>
    [Parameter]
    public int Power { get; set; }

    /// <summary>
    /// Gets or sets the calculated display for conditional or nonstandard power.
    /// </summary>
    [Parameter]
    public MovePowerPresentationSnapshot? PowerPresentation { get; set; }

    /// <summary>
    /// Gets or sets move accuracy.
    /// </summary>
    [Parameter]
    public int Accuracy { get; set; }

    /// <summary>
    /// Gets or sets the move user's current accuracy stage.
    /// </summary>
    [Parameter]
    public int AccuracyStage { get; set; }

    /// <summary>
    /// Gets or sets the target's current evasion stage.
    /// </summary>
    [Parameter]
    public int TargetEvasionStage { get; set; }

    /// <summary>
    /// Gets or sets the formatted PP information.
    /// </summary>
    [Parameter]
    public string PpText { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets remaining PP if known for the currently visible move.
    /// </summary>
    [Parameter]
    public int? CurrentPp { get; set; }

    /// <summary>
    /// Gets or sets the maximum PP for this move.
    /// </summary>
    [Parameter]
    public int TotalPp { get; set; }

    /// <summary>
    /// Gets whether the move provides a separate outcome distribution or damage range.
    /// </summary>
    private bool HasOutcomes => PowerPresentation is { DetailsKind: not MovePowerDetailsKind.None, Outcomes.Count: > 0 };

    /// <summary>
    /// Gets or sets the known learn level when applicable.
    /// </summary>
    [Parameter]
    public int? LearnedLevel { get; set; }

    /// <summary>
    /// Gets or sets visible type-only effectiveness when a target exists.
    /// </summary>
    [Parameter]
    public MoveEffectiveness? Effectiveness { get; set; }

    /// <summary>
    /// Gets or sets the callback raised when the panel should close.
    /// </summary>
    [Parameter]
    public EventCallback Closed { get; set; }

    /// <summary>
    /// Gets or sets the visible active targets in battlefield order.
    /// </summary>
    [Parameter]
    public IReadOnlyList<MoveMatchupTarget> Targets { get; set; } = [];

    /// <summary>
    /// Gets or sets the game root used to resolve target portraits.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Closes the move-information panel.
    /// </summary>
    /// <returns>A task representing callback delivery.</returns>
    private Task Close()
        => Closed.InvokeAsync();

    /// <summary>
    /// Marks an accuracy change on the corresponding target.
    /// </summary>
    /// <param name="evasion">The target's public evasion stage.</param>
    /// <returns>The change class or null for unchanged accuracy.</returns>
    private string? AccuracyClass(int evasion)
    {
        int adjusted = AdjustedAccuracy(evasion);
        if (Accuracy == MoveDataConstants.AlwaysHitsAccuracy || adjusted == Accuracy)
            return null;

        return adjusted < Accuracy ? _decreasedAccuracy : _increasedAccuracy;
    }

    /// <summary>
    /// Gets move power for display.
    /// </summary>
    /// <returns>The move power or a dash for status moves.</returns>
    private string GetPowerText()
    {
        return HasOutcomes && PowerPresentation?.Display == UnknownPowerText
            ? Text["Prism.Battle.Varies"]
            : PowerPresentation?.Display ?? (Power == 0 ? DashText : Power.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Selects whether probabilities include the initial accuracy check.
    /// </summary>
    /// <param name="perUse">Whether the table includes misses.</param>
    private void SetPerUse(bool perUse)
        => _perUse = perUse;

    /// <summary>
    /// Builds the outcome columns for the visible opponents or a single untargeted move.
    /// </summary>
    /// <returns>One column per target, or no columns for a move without outcomes.</returns>
    private (string Name, int? Position, IReadOnlyList<PowerRow> Rows)[] GetPowerColumns()
    {
        if (!HasOutcomes)
            return [];

        if (Targets.Count == 0)
            return [(Text[_chanceKey].Value, null, GetPowerDetailRows(TargetEvasionStage))];

        return [.. Targets.Select(target => (target.Name, (int?)target.Position, GetPowerDetailRows(target.Evasion)))];
    }

    /// <summary>
    /// Determines whether the visible targets can use a single outcome distribution.
    /// </summary>
    /// <param name="columns">The outcome columns already calculated for this render.</param>
    /// <returns>True when the outcome rows are identical for all visible targets.</returns>
    private static bool ShareOutcomes((string Name, int? Position, IReadOnlyList<PowerRow> Rows)[] columns)
        => columns.All(column => column.Rows.SequenceEqual(columns[0].Rows));

    /// <summary>
    /// Builds the outcome distribution conditional on hitting or including the initial miss.
    /// </summary>
    /// <param name="evasion">The target's public evasion stage.</param>
    /// <returns>Outcome labels, power values and probabilities in the selected basis.</returns>
    private IReadOnlyList<PowerRow> GetPowerDetailRows(int evasion)
    {
        if (PowerPresentation is not { } presentation)
            return [];

        decimal hit = AdjustedAccuracy(evasion) / 100m;
        decimal initial = _perUse ? hit : 1m;
        List<PowerRow> rows = [];
        if (_perUse)
            rows.Add((Text["Common.Move.MissOutcome"], ZeroPowerText, FormatChance((1m - hit) * 100m), Text["Common.Move.MissOutcome"], false));

        if (presentation.DetailsKind == MovePowerDetailsKind.TripleKick && presentation.Outcomes.Count >= 3)
        {
            decimal repeat = presentation.AccuracyCheckedPerHit ? hit : 1m;
            if (presentation.AccuracyCheckedPerHit)
            {
                rows.Add(HitRow(1, presentation.Outcomes[0].Power, FormatChance(initial * (1m - repeat) * 100m)));
                rows.Add(HitRow(2, presentation.Outcomes[1].Power, FormatChance(initial * repeat * (1m - repeat) * 100m)));
            }

            rows.Add(HitRow(3, presentation.Outcomes[2].Power, FormatChance(initial * repeat * repeat * 100m)));
            return rows;
        }

        foreach (var outcome in presentation.Outcomes)
        {
            var row = FormatPowerOutcome(outcome);
            if (_perUse)
                row.Chance = FormatChance((outcome.ChancePercent ?? 100m) * initial);

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>
    /// Gets the effective hit percentage for one visible target.
    /// </summary>
    /// <param name="evasion">The target's public evasion stage.</param>
    /// <returns>The hit chance in whole percent.</returns>
    private int AdjustedAccuracy(int evasion)
        => Accuracy == MoveDataConstants.AlwaysHitsAccuracy ? 100 : MovePresentation.CalculateAdjustedAccuracy(Accuracy, AccuracyStage, MovePresentation.EffectiveEvasion(MoveId, evasion));

    /// <summary>
    /// Formats one tracker-provided move-power outcome.
    /// </summary>
    /// <param name="outcome">The outcome to format.</param>
    /// <returns>The formatted table row.</returns>
    private PowerRow FormatPowerOutcome(MovePowerOutcomeSnapshot outcome)
    {
        string chance = outcome.ChancePercent is null ? DashText : FormatChance(outcome.ChancePercent.Value);
        string power = FormatPowerValue(outcome.Power);
        string range = Text["Common.Move.HpRange", outcome.Minimum ?? 0, outcome.Maximum ?? 0];
        return outcome.Kind switch
        {
            MovePowerOutcomeKind.Healing => (Text["Common.Move.HealTarget"], Text["Common.Move.TargetHpPercent", outcome.HealingPercent ?? 0], chance, Text["Prism.Battle.Heal", outcome.HealingPercent ?? 0], true),
            MovePowerOutcomeKind.Range => (Text["Common.Move.DamageRange"], range, chance, range, false),
            MovePowerOutcomeKind.Hits => HitRow(outcome.Hits ?? 0, outcome.Power, chance),
            _ => (Text["Common.Move.PowerOutcome"], power, chance, Text["Prism.Battle.Power", power], false)
        };
    }

    /// <summary>
    /// Formats a strike count alongside its cumulative power in either probability layout.
    /// </summary>
    /// <param name="hits">The number of successful strikes.</param>
    /// <param name="power">The cumulative power of those strikes.</param>
    /// <param name="chance">The probability for the current accuracy basis.</param>
    /// <returns>The tabular and compact values for this outcome.</returns>
    private PowerRow HitRow(int hits, int? power, string chance)
    {
        string label = Text["Common.Move.HitsOutcome", hits];
        string value = FormatPowerValue(power);
        return (label, value, chance, $"{label} · {value}", false);
    }

    /// <summary>
    /// Formats a nullable cumulative power value.
    /// </summary>
    /// <param name="power">The cumulative power.</param>
    /// <returns>The power text.</returns>
    private static string FormatPowerValue(int? power)
        => power?.ToString(CultureInfo.InvariantCulture) ?? DashText;

    /// <summary>
    /// Formats an outcome percentage without unnecessary trailing zeroes.
    /// </summary>
    /// <param name="chance">The percentage value.</param>
    /// <returns>The formatted percentage.</returns>
    private static string FormatChance(decimal chance)
        => $"{chance.ToString(ChanceNumberFormat, CultureInfo.InvariantCulture)}%";

    /// <summary>
    /// Gets move accuracy for display.
    /// </summary>
    /// <returns>The accuracy percentage or Always.</returns>
    private string GetAccuracyText()
        => Accuracy == 0 ? Text["Common.Move.Always"] : Accuracy.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Gets detail-panel CSS classes for visible move effectiveness.
    /// </summary>
    /// <param name="effectiveness">The calculated effectiveness.</param>
    /// <returns>The detail-effectiveness CSS classes.</returns>
    private static string GetDetailEffectivenessClass(MoveEffectiveness effectiveness)
    {
        return effectiveness switch
        {
            MoveEffectiveness.Double or MoveEffectiveness.Quadruple => "detail-effectiveness increased",
            MoveEffectiveness.Half or MoveEffectiveness.Quarter => "detail-effectiveness decreased",
            MoveEffectiveness.Immune => "detail-effectiveness immune",
            _ => "detail-effectiveness"
        };
    }

    /// <summary>
    /// Gets a non-empty move description.
    /// </summary>
    /// <returns>The localized description or fallback.</returns>
    private string GetDescription()
        => string.IsNullOrWhiteSpace(Description) ? Text["Common.Move.NoDescriptionAvailable"] : Description;
}
