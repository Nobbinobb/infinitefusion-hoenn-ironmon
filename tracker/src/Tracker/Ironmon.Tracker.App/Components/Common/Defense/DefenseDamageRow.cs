namespace Ironmon.Tracker.App.Components.Common.Defense;

/// <summary>
/// Projects a permitted hit and its unrounded damage bounds for one condition.
/// </summary>
internal sealed class DefenseDamageRow
{
    private const string _named = "named";
    private const string _contact = "contact";
    private const string _grounded = "grounded";
    private const string _physical = "physical";
    private const string _special = "special";
    private const string _groundedKey = "Prism.Grounded";
    private const string _airborneKey = "Prism.Airborne";
    private const string _otherKey = "Prism.OtherMoves";
    private const string _separator = ", ";

    /// <summary>
    /// Gets the public type and its known modifiers.
    /// </summary>
    public required DefenseTypeSnapshot Type { get; init; }

    /// <summary>
    /// Gets the localization key describing the hit, if any.
    /// </summary>
    public string? Condition { get; init; }

    /// <summary>
    /// Gets any localized move names that define this row.
    /// </summary>
    public string? Moves { get; init; }

    /// <summary>
    /// Gets physical damage bounds and factors, or null when inapplicable.
    /// </summary>
    public (decimal Min, decimal Max, string Details)? Physical { get; init; }

    /// <summary>
    /// Gets special damage bounds and factors, or null when inapplicable.
    /// </summary>
    public (decimal Min, decimal Max, string Details)? Special { get; init; }

    /// <summary>
    /// Gets the largest applicable damage factor.
    /// </summary>
    public decimal Maximum => Math.Max(Physical?.Max ?? 0, Special?.Max ?? 0);

    /// <summary>
    /// Gets the smallest applicable damage factor.
    /// </summary>
    public decimal Minimum => Math.Min(Physical?.Min ?? decimal.MaxValue, Special?.Min ?? decimal.MaxValue);

    /// <summary>
    /// Gets whether contact can affect this entry.
    /// </summary>
    /// <param name="entry">The incoming type.</param>
    /// <returns>Whether a game-provided contact factor is available.</returns>
    public static bool HasContact(DefenseTypeSnapshot entry)
        => entry.CalculationRules.Any(rule => rule.HitCondition == _contact);

    /// <summary>
    /// Enumerates the possible hits, keeping legacy ranges when detailed public facts are absent.
    /// </summary>
    /// <param name="entry">The incoming type and validated public rules.</param>
    /// <param name="contact">Whether the inspected move makes contact.</param>
    /// <returns>The rows for this attack type.</returns>
    public static IEnumerable<DefenseDamageRow> Project(DefenseTypeSnapshot entry, bool contact)
    {
        if (entry.CalculationRules.Count == 0)
        {
            yield return new()
            {
                Type = entry,
                Physical = (entry.PhysicalMin ?? entry.Multiplier, entry.PhysicalMax ?? entry.Multiplier, string.Empty),
                Special = (entry.SpecialMin ?? entry.Multiplier, entry.SpecialMax ?? entry.Multiplier, string.Empty)
            };

            yield break;
        }

        var rules = entry.CalculationRules.Where(rule => rule.Active != false &&
            (rule.Types.Count == 0 || rule.Types.Contains(entry.Type))).ToArray();
        var named = rules.FirstOrDefault(rule => rule.HitCondition == _named && rule.HasMoves);
        bool terrain = rules.Any(rule => rule.HitCondition == _grounded);
        if (named is not null && !contact)
        {
            yield return new()
            {
                Type = entry, Moves = string.Join(_separator, named.Snapshot.Moves),
                Physical = named.Category == _special ? null : Calculate(entry, rules, _physical, false, false, true),
                Special = named.Category == _physical ? null : Calculate(entry, rules, _special, false, false, true)
            };
        }
        foreach (bool grounded in terrain ? [true, false] : new[] { false })
        {
            yield return new()
            {
                Type = entry,
                Condition = terrain ? (grounded ? _groundedKey : _airborneKey) : named is not null && !contact ? _otherKey : null,
                Physical = Calculate(entry, rules, _physical, contact, grounded, false),
                Special = Calculate(entry, rules, _special, contact, grounded, false)
            };
        }
    }

    /// <summary>
    /// Applies numeric rules in their original order without deriving mechanics from text.
    /// </summary>
    /// <param name="entry">The type matchup before broad effects.</param>
    /// <param name="rules">The applicable public game rules.</param>
    /// <param name="category">The physical or special attack category.</param>
    /// <param name="contact">Whether this attack makes contact.</param>
    /// <param name="grounded">Whether the attacker is grounded.</param>
    /// <param name="named">Whether this is a move in the named group.</param>
    /// <returns>Damage bounds relative to a normal hit and the applied arithmetic.</returns>
    private static (decimal Min, decimal Max, string Details) Calculate(DefenseTypeSnapshot entry, IEnumerable<DefenseDamageRuleFactSnapshot> rules, string category, bool contact, bool grounded, bool named)
    {
        decimal low = entry.Multiplier, high = low;
        var details = new List<string>();
        foreach (var rule in rules)
        {
            if (high == 0 || rule.Category is not null && rule.Category != category ||
                rule.HitCondition == _contact && !contact || rule.HitCondition == _grounded && !grounded ||
                rule.HitCondition == _named && !named)
            {
                continue;
            }

            double factor = rule.TypeFactors?.GetValueOrDefault(entry.Type, 1d) ?? rule.Factor ?? 1d;
            if (factor == 1d)
                continue;

            bool conditional = rule.Active is null || rule.Conditional && rule.HitCondition is not (_contact or _grounded or _named);
            decimal value = (decimal)factor;
            decimal min = conditional ? Math.Min(value, 1) : value;
            decimal max = conditional ? Math.Max(value, 1) : value;
            low *= min;
            high *= max;
            string label = string.IsNullOrEmpty(rule.Snapshot.Source) ? rule.Snapshot.Id.Replace('_', ' ') : rule.Snapshot.Source;
            details.Add($"{label}  {DefenseMatchupPresentation.Format(min, max)}");
        }

        return (low, high, string.Join(Environment.NewLine, details));
    }
}
