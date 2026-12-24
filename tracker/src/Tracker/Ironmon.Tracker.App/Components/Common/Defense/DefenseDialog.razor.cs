using Microsoft.AspNetCore.Components;
using DamageCell = (string Value, string Explanation, string? CssClass);
using DamageHit = (decimal Min, decimal Max, string Details);

namespace Ironmon.Tracker.App.Components.Common.Defense;

/// <summary>
/// Shows type-specific factors, broad effects and complete protection/recovery information in a modal.
/// </summary>
public partial class DefenseDialog
{
    private const string _percentFormat = "0.##";
    private const string _matchupKey = "Prism.TypeMatchup";
    private const string _resisted = "resisted";
    private const string _weak = "weak";
    private const string _adjustedKey = "Prism.Adjusted";
    private DefenseDamageRow[] _rows = [];
    private bool _split;
    private readonly DefenseDisplayPreferences _standalone = new();
    private bool _contact;
    private bool _info;
    private string? _calculation;

    /// <summary>
    /// Gets or sets this window's shared damage units.
    /// </summary>
    [CascadingParameter]
    public DefenseDisplayPreferences? Preferences { get; set; }

    /// <summary>
    /// Gets the current display units.
    /// </summary>
    private DefenseDisplayPreferences Units => Preferences ?? _standalone;

    /// <summary>
    /// Gets or sets the local game directory for the visible portrait.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the permitted portrait path.
    /// </summary>
    [Parameter]
    public string? SpritePath { get; set; }

    /// <summary>
    /// Gets or sets the displayed HP reading, filtered by the card owner.
    /// </summary>
    [Parameter]
    public string? Health { get; set; }

    /// <summary>
    /// Gets or sets the visible Pokemon name.
    /// </summary>
    [Parameter]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the game-produced defensive information.
    /// </summary>
    [Parameter]
    public DefenseOverviewSnapshot? Defense { get; set; }

    /// <summary>
    /// Gets or sets the dismissal callback.
    /// </summary>
    [Parameter]
    public EventCallback Closed { get; set; }

    /// <summary>
    /// Gets whether the current snapshot has additional effects to explain.
    /// </summary>
    private bool HasDetails => Defense is not null && (Defense.Modifiers.Count > 0 || Defense.AllTypeEffects.Count > 0 || Defense.AbilitySuppressed);

    /// <summary>
    /// Updates the projection when the game supplies a new defensive snapshot.
    /// </summary>
    protected override void OnParametersSet()
        => UpdateRows();

    /// <summary>
    /// Sorts the visible hits and determines whether the physical and special columns differ.
    /// </summary>
    private void UpdateRows()
    {
        _rows = [.. (Defense?.TypeMatchups ?? []).SelectMany(entry => DefenseDamageRow.Project(entry, _contact)).OrderBy(row => row.Maximum).ThenBy(row => row.Minimum)];
        _split = _rows.Any(row => row.Physical != row.Special);
    }

    /// <summary>
    /// Gets the visible damage cells in table order.
    /// </summary>
    /// <param name="row">The incoming attack and condition.</param>
    /// <returns>One shared or two separate cells, with null for an inapplicable category.</returns>
    private IEnumerable<DamageCell?> GetCells(DefenseDamageRow row)
    {
        yield return CreateCell(row, row.Physical);
        if (_split)
            yield return CreateCell(row, row.Special);
    }

    /// <summary>
    /// Formats a public damage reading and its explanation in the selected units.
    /// </summary>
    /// <param name="row">The incoming attack and condition.</param>
    /// <param name="hit">The damage bounds and calculation for this category, if applicable.</param>
    /// <returns>The displayed cell or null when the category does not apply.</returns>
    private DamageCell? CreateCell(DefenseDamageRow row, DamageHit? hit)
    {
        if (hit is not { } value)
            return null;

        string? cssClass = value.Max < 1 ? _resisted : value.Max > 1 ? _weak : null;
        return (Format(value), Explain(row, value), cssClass);
    }

    /// <summary>
    /// Selects the damage units shared across the tracker window.
    /// </summary>
    /// <param name="percentage">Whether to display percentages.</param>
    private void SetPercentage(bool percentage)
        => Units.Percentage = percentage;

    /// <summary>
    /// Controls the applied effects dialog.
    /// </summary>
    /// <param name="open">Whether to show the effects.</param>
    private void SetDetailsOpen(bool open)
        => _info = open;

    /// <summary>
    /// Opens a calculation or returns to the table.
    /// </summary>
    /// <param name="explanation">The selected calculation, or null to close it.</param>
    private void SetCalculation(string? explanation)
        => _calculation = explanation;

    /// <summary>
    /// Formats the displayed damage in the current units.
    /// </summary>
    /// <param name="hit">The applicable damage bounds and calculation.</param>
    /// <returns>The factor or percentage relative to an ordinary hit.</returns>
    private string Format(DamageHit hit)
    {
        if (!Units.Percentage)
            return DefenseMatchupPresentation.Format(hit.Min, hit.Max);

        string low = (hit.Min * 100).ToString(_percentFormat);
        string high = (hit.Max * 100).ToString(_percentFormat);
        return low == high ? $"{low}%" : $"{low}–{high}%";
    }

    /// <summary>
    /// Describes a public matchup and the effects included in its final value.
    /// </summary>
    /// <param name="row">The active move and type combination.</param>
    /// <param name="hit">The applicable damage bounds and calculation.</param>
    /// <returns>A multiline accessible description for hover and tap.</returns>
    private string Explain(DefenseDamageRow row, DamageHit hit)
    {
        var entry = row.Type;
        List<string> lines = [entry.Name, $"{Text[_matchupKey]}  {DefenseMatchupPresentation.Format(entry.BaseMultiplier, entry.BaseMultiplier)}"];
        if (entry.Multiplier != entry.BaseMultiplier)
            lines.Add($"{Text[_adjustedKey]}  {DefenseMatchupPresentation.Format(entry.Multiplier, entry.Multiplier)}");

        if (hit.Details.Length > 0)
            lines.Add(hit.Details);

        lines.Add($"= {Format(hit)}");
        return string.Join(Environment.NewLine, lines);
    }
}
