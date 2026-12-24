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
    private const string _hp = "HP";
    private const string _specialAttack = "SPA";
    private const string _specialDefense = "SPD";
    private const string _attack = "ATK";
    private const string _defense = "DEF";
    private const string _speed = "SPE";
    private const string _barFormat = "0.##";
    private const string _helpIdPrefix = "iv-range-";
    private readonly string _helpId = _helpIdPrefix + Guid.NewGuid();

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
    /// <returns>Whether to show the effective bar and the legend.</returns>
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
            (_hp, Ivs?.Hp, EffectiveIvs?.Hp),
            (_specialAttack, Ivs?.SpecialAttack, EffectiveIvs?.SpecialAttack),
            (_specialDefense, Ivs?.SpecialDefense, EffectiveIvs?.SpecialDefense),
            (_attack, Ivs?.Attack, EffectiveIvs?.Attack),
            (_defense, Ivs?.Defense, EffectiveIvs?.Defense),
            (_speed, Ivs?.Speed, EffectiveIvs?.Speed)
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
