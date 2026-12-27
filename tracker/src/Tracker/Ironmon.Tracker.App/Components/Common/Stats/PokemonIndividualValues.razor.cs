using System.Globalization;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Stats;

/// <summary>
/// Presents instance IVs independently from species base stats and their display modes.
/// </summary>
public partial class PokemonIndividualValues
{
    private const int _maximumIv = 31;
    private const string _unknownKey = "Stats.IVs.Unknown";
    private const string _barFormat = "0.##";

    /// <summary>
    /// Gets or sets the name of the recorded individual, when available.
    /// </summary>
    [Parameter]
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets optional recorded-individual selection content.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>
    /// Gets or sets the known raw IVs, or null when no individual is represented.
    /// </summary>
    [Parameter]
    public IndividualValuesSnapshot? Ivs { get; set; }

    /// <summary>
    /// Gets or sets optional effective IVs used by stat calculation.
    /// </summary>
    [Parameter]
    public IndividualValuesSnapshot? EffectiveIvs { get; set; }

    /// <summary>
    /// Checks whether a vector contains at least one recorded IV in the valid range.
    /// </summary>
    /// <param name="values">The optional vector to inspect.</param>
    /// <returns>Whether any known IV can be displayed.</returns>
    public static bool HasKnownValues(IndividualValuesSnapshot? values)
        => values is not null && new int?[] { values.Hp, values.Attack, values.Defense, values.SpecialAttack, values.SpecialDefense, values.Speed }.Any(value => value is >= 0 and <= _maximumIv);

    /// <summary>
    /// Converts a known IV to a percentage of 31 without inventing a bar for unknown values.
    /// </summary>
    /// <param name="value">The IV, or null when unknown.</param>
    /// <returns>The percentage width, or zero for missing and invalid values.</returns>
    private static string GetBarWidth(int? value)
        => (value is >= 0 and <= _maximumIv ? value.Value * 100m / _maximumIv : decimal.Zero).ToString(_barFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Determines whether the effective IV is known and differs from the recorded value.
    /// </summary>
    /// <param name="stat">The two readings for one stat.</param>
    /// <returns>Whether to highlight the effective value.</returns>
    private static bool HasAdjustment((string Name, int? Raw, int? Effective) stat)
        => stat.Effective is >= 0 and <= _maximumIv && stat.Effective != stat.Raw;

    /// <summary>
    /// Gets all six IVs in the existing game display order.
    /// </summary>
    /// <returns>The recorded and effective values, or an empty list when all are unknown.</returns>
    private IReadOnlyList<(string Name, int? Raw, int? Effective)> GetValues()
    {
        if (!HasKnownValues(Ivs) && !HasKnownValues(EffectiveIvs))
            return [];

        return
        [
            (Text["Prism.Stats.HP"].Value, Ivs?.Hp, EffectiveIvs?.Hp),
            (Text["Prism.Stats.SPA"].Value, Ivs?.SpecialAttack, EffectiveIvs?.SpecialAttack),
            (Text["Prism.Stats.SPD"].Value, Ivs?.SpecialDefense, EffectiveIvs?.SpecialDefense),
            (Text["Prism.Stats.ATK"].Value, Ivs?.Attack, EffectiveIvs?.Attack),
            (Text["Prism.Stats.DEF"].Value, Ivs?.Defense, EffectiveIvs?.Defense),
            (Text["Prism.Stats.SPE"].Value, Ivs?.Speed, EffectiveIvs?.Speed)
        ];
    }

    /// <summary>
    /// Formats a valid IV without substituting zero for missing or invalid data.
    /// </summary>
    /// <param name="value">The raw value, or null when unknown.</param>
    /// <returns>The IV or the localized unknown-value marker.</returns>
    private string FormatValue(int? value)
        => value is >= 0 and <= _maximumIv ? value.Value.ToString(CultureInfo.InvariantCulture) : Text[_unknownKey].Value;
}
