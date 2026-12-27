using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Defense;

/// <summary>
/// Renders compact effect labels with affected moves or recovery outcomes hidden until the label is clicked.
/// </summary>
public partial class DefenseEffectList
{
    private string? _expandedLabel;

    /// <summary>
    /// Gets or sets whether triggers use vertically balanced recovery rows.
    /// </summary>
    [Parameter]
    public bool Recovery { get; set; }

    /// <summary>
    /// Gets or sets the section heading.
    /// </summary>
    [Parameter]
    public string Heading { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the already privacy-filtered compact effects.
    /// </summary>
    [Parameter]
    public IReadOnlyList<DefenseEffectSnapshot> Effects { get; set; } = [];

    /// <summary>
    /// Toggles one effect's supporting information below the label group.
    /// </summary>
    /// <param name="label">The visible effect label identifying the disclosure.</param>
    private void Toggle(string label)
        => _expandedLabel = _expandedLabel == label ? null : label;

    /// <summary>
    /// Gets one entry per available label, preserving independent recovery contributions.
    /// </summary>
    /// <returns>The merged effects in display order.</returns>
    private IReadOnlyList<DefenseEffectSnapshot> VisibleEffects()
        => DefenseEffectPresentation.Merge(Effects);

    /// <summary>
    /// Finds the protection to display below this render's effect labels.
    /// </summary>
    /// <param name="effects">The merged effects shown in the section.</param>
    /// <returns>The expanded protection, or null for a closed section or inline recovery details.</returns>
    private DefenseEffectSnapshot? GetExpandedProtection(IReadOnlyList<DefenseEffectSnapshot> effects)
        => Recovery ? null : effects.FirstOrDefault(effect => effect.Label == _expandedLabel);

    /// <summary>
    /// Combines identical healing descriptions without changing their first appearance order.
    /// </summary>
    /// <param name="effect">The expanded protection or recovery effect.</param>
    /// <returns>Each distinct healing amount and its number of occurrences.</returns>
    private static IEnumerable<(string Amount, int Count)> GetHealingAmounts(DefenseEffectSnapshot effect)
    {
        return effect.HealingAmounts
            .GroupBy(amount => amount)
            .Select(group => (group.Key, group.Count()));
    }
}
