using Microsoft.AspNetCore.Components;
using BaseStatRow = (string Name, int Original, int Generated, string? Dominance);

namespace Ironmon.Tracker.App.Components.Common.Stats;

/// <summary>
/// Renders base-stat table and bar presentations with an optional individual-values view.
/// </summary>
public partial class BaseStatVisualization
{
    private const int _chartMaximum = 180;
    private const string _percentFormat = "0.##";
    private BaseStatDisplayMode _mode = BaseStatDisplayMode.Table;

    /// <summary>
    /// Gets whether the comparison uses numeric columns.
    /// </summary>
    private bool ShowTable => _mode == BaseStatDisplayMode.Table;

    /// <summary>
    /// Gets whether the bars represent signed differences from the original stats.
    /// </summary>
    private bool ShowChanges => _mode == BaseStatDisplayMode.DeltaBars;

    /// <summary>
    /// Gets the rows and shared bar scales for this render, or null in the individual-values view.
    /// </summary>
    private (IReadOnlyList<BaseStatRow> Stats, int Scale, int Maximum)? Comparison
    {
        get
        {
            if (_mode == BaseStatDisplayMode.IndividualValues)
                return null;

            var stats = GetBaseStats();
            int scale = Math.Max(1, stats.Max(stat => Math.Abs(stat.Generated - stat.Original)));
            int maximum = Math.Max(_chartMaximum, stats.Max(stat => stat.Generated));
            return (stats, scale, maximum);
        }
    }

    /// <summary>
    /// Gets or sets the original final base stats.
    /// </summary>
    [Parameter]
    public BaseStatsSnapshot Original { get; set; } = new();

    /// <summary>
    /// Gets or sets the generated final base stats.
    /// </summary>
    [Parameter]
    public BaseStatsSnapshot Generated { get; set; } = new();

    /// <summary>
    /// Gets or sets the original final base-stat total.
    /// </summary>
    [Parameter]
    public int OriginalTotal { get; set; }

    /// <summary>
    /// Gets or sets the generated final base-stat total.
    /// </summary>
    [Parameter]
    public int GeneratedTotal { get; set; }

    /// <summary>
    /// Gets or sets whether the represented run used generated base stats.
    /// </summary>
    [Parameter]
    public bool Randomized { get; set; } = true;

    /// <summary>
    /// Gets or sets whether fusion dominance labels should be shown.
    /// </summary>
    [Parameter]
    public bool Fusion { get; set; }

    /// <summary>
    /// Gets or sets raw IVs for the optional individual-values presentation.
    /// </summary>
    [Parameter]
    public IndividualValuesSnapshot? Ivs { get; set; }

    /// <summary>
    /// Gets or sets effective IVs, including Hyper Training when recorded.
    /// </summary>
    [Parameter]
    public IndividualValuesSnapshot? EffectiveIvs { get; set; }

    /// <summary>
    /// Gets or sets optional IV bars and an owned-individual selector for archived runs.
    /// </summary>
    [Parameter]
    public RenderFragment? IndividualValuesContent { get; set; }

    /// <summary>
    /// Gets whether the selected Pokemon has any usable individual values.
    /// </summary>
    private bool HasIndividualValues => PokemonIndividualValues.HasKnownValues(Ivs) || PokemonIndividualValues.HasKnownValues(EffectiveIvs);

    /// <summary>
    /// Returns to the table when a newly selected Pokemon has no IV data.
    /// </summary>
    protected override void OnParametersSet()
    {
        if (_mode == BaseStatDisplayMode.IndividualValues && !HasIndividualValues)
            _mode = BaseStatDisplayMode.Table;
    }

    /// <summary>
    /// Selects the visible base-stat presentation.
    /// </summary>
    /// <param name="mode">The requested presentation.</param>
    private void SelectMode(BaseStatDisplayMode mode)
    {
        if (mode != BaseStatDisplayMode.IndividualValues || HasIndividualValues)
            _mode = mode;
    }

    /// <summary>
    /// Gets all final base stats in game display order.
    /// </summary>
    /// <returns>The original, generated, and optional dominance values.</returns>
    private IReadOnlyList<BaseStatRow> GetBaseStats()
    {
        string? head = Fusion ? Text["Common.BaseStats.Head"].Value : null;
        string? body = Fusion ? Text["Common.BaseStats.Body"].Value : null;
        return
        [
            (Text["Prism.Stats.HP"].Value, Original.Hp, Generated.Hp, head),
            (Text["Prism.Stats.SPA"].Value, Original.SpecialAttack, Generated.SpecialAttack, head),
            (Text["Prism.Stats.SPD"].Value, Original.SpecialDefense, Generated.SpecialDefense, head),
            (Text["Prism.Stats.ATK"].Value, Original.Attack, Generated.Attack, body),
            (Text["Prism.Stats.DEF"].Value, Original.Defense, Generated.Defense, body),
            (Text["Prism.Stats.SPE"].Value, Original.Speed, Generated.Speed, body)
        ];
    }

    /// <summary>
    /// Formats the signed difference between generated and original values.
    /// </summary>
    /// <param name="original">The original value.</param>
    /// <param name="generated">The generated value.</param>
    /// <returns>The signed delta.</returns>
    private static string FormatDelta(int original, int generated)
    {
        int delta = generated - original;
        return delta.ToString("+0;−0;0");
    }

    /// <summary>
    /// Gets the presentation class for a generated-stat difference.
    /// </summary>
    /// <param name="original">The original value.</param>
    /// <param name="generated">The generated value.</param>
    /// <returns>The positive, negative, or unchanged class.</returns>
    private static string GetDeltaClass(int original, int generated)
    {
        return generated.CompareTo(original) switch
        {
            > 0 => TrackerUiConstants.PositiveCssClass,
            < 0 => TrackerUiConstants.NegativeCssClass,
            _ => TrackerUiConstants.UnchangedCssClass
        };
    }

    /// <summary>
    /// Converts a generated stat to the common chart scale.
    /// </summary>
    /// <param name="value">The generated base stat.</param>
    /// <param name="maximum">Shared upper bound, extended to fit exceptionally high stats.</param>
    /// <returns>The bounded width as a percentage of the chart.</returns>
    private static string GetBarWidth(int value, int maximum)
        => Math.Clamp(value * 100m / maximum, 0m, 100m).ToString(_percentFormat, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Scales both directions against the largest absolute difference in the displayed set.
    /// </summary>
    /// <param name="original">The original base stat.</param>
    /// <param name="generated">The generated base stat.</param>
    /// <param name="scale">The largest difference, with a minimum of one.</param>
    /// <returns>The percentage to draw from the center of the track.</returns>
    private static string GetDeltaBarWidth(int original, int generated, int scale)
        => (50m * Math.Abs(generated - original) / scale).ToString(_percentFormat, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Gets the selected class for one display-mode button.
    /// </summary>
    /// <param name="mode">The represented display mode.</param>
    /// <returns>The button CSS classes.</returns>
    private string GetModeClass(BaseStatDisplayMode mode)
        => mode == _mode ? TrackerUiConstants.SelectedCssClass : string.Empty;
}
