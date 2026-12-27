using System.Globalization;
using Ironmon.Tracker.App.Components.Common.Moves;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup;

/// <summary>
/// Presents aggregate attacking-type coverage for the active trainer policy.
/// </summary>
public partial class TypeCoveragePanel
{
    private const string _coverageTabKey = "Lookup.Coverage.Tab";
    private const string _typeSeparator = ", ";
    private TypeCoverageCompatibilityStatus _compatibility = TypeCoverageCompatibilityStatus.MissingContext;
    private TypeCoverageCalculation? _calculation;
    private TypeCoverageContext? _context;
    private MoveEffectiveness? _selectedBucket;
    private bool _showHelp;

    /// <summary>
    /// Gets or sets the move-source picker when the active run has multiple runners.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>
    /// Gets or initializes the packaged aggregate coverage dataset.
    /// </summary>
    [Inject]
    private TypeCoverageDataset Dataset { get; set; } = null!;

    /// <summary>
    /// Gets or sets the connected game handshake.
    /// </summary>
    [Parameter]
    public GameHandshakePayload? Game { get; set; }

    /// <summary>
    /// Gets or sets the recovered active game state.
    /// </summary>
    [Parameter]
    public GameCurrentStatePayload? State { get; set; }

    /// <summary>
    /// Gets or sets the parent-owned selection retained across Lookup tab changes.
    /// </summary>
    [Parameter]
    public required TypeCoverageSelectionState Selection { get; set; }

    /// <summary>
    /// Re-evaluates compatibility and calculation after connected state changes.
    /// </summary>
    protected override void OnParametersSet()
    {
        _context = TrackerTypeCoverageContextFactory.Create(Game, State);
        _compatibility = TypeCoverageCompatibility.Evaluate(Dataset, _context);
        Recalculate();
    }

    /// <summary>
    /// Shows the trainer pool and weighting explanation.
    /// </summary>
    private void ShowHelp() => _showHelp = true;

    /// <summary>
    /// Gets whether the active policy combines both trainer populations.
    /// </summary>
    private bool IsMixed => _context?.Policy == TypeCoveragePolicy.Mixed;

    /// <summary>
    /// Gets whether the active policy excludes fusions.
    /// </summary>
    private bool IsNormalOnly => _context?.Policy == TypeCoveragePolicy.NormalOnly;

    /// <summary>
    /// Gets whether to show the normal trainer population in the breakdown.
    /// </summary>
    private bool IncludesNormalPool => IsMixed || IsNormalOnly;

    /// <summary>
    /// Gets the denominator for a single-population calculation.
    /// </summary>
    private int SinglePoolSize => IsNormalOnly ? Dataset.NormalPoolSize : Dataset.FusionPoolSize;

    /// <summary>
    /// Gets the shared heading for the help and bucket dialogs.
    /// </summary>
    private string CoverageHeading => $"{Text[_coverageTabKey]} · {PolicyName}";

    /// <summary>
    /// Gets the selected multiplier's result for each participating trainer population.
    /// </summary>
    /// <param name="calculation">The aggregate results currently shown.</param>
    /// <returns>The aggregate and population results, or null when no bucket is selected.</returns>
    private (TypeCoverageBucketResult Selected, TypeCoverageBucketResult Normal, TypeCoverageBucketResult Fusion)? GetBreakdown(TypeCoverageCalculation calculation)
    {
        if (_selectedBucket is not { } effectiveness)
            return null;

        TypeCoverageBucketResult selected = calculation.Buckets.Single(bucket => bucket.Effectiveness == effectiveness);
        if (!IsMixed)
            return (selected, selected, selected);

        TypeCoverageBucketResult normal = PoolBucket(TypeCoveragePolicy.NormalOnly, effectiveness);
        TypeCoverageBucketResult fusion = PoolBucket(TypeCoveragePolicy.CustomFusionsOnly, effectiveness);
        return (selected, normal, fusion);
    }

    /// <summary>
    /// Formats the attacking types in their selection order.
    /// </summary>
    /// <param name="calculation">The aggregate results for the current selection.</param>
    /// <returns>The comma-separated display names.</returns>
    private static string FormatAttackingTypes(TypeCoverageCalculation calculation)
        => string.Join(_typeSeparator, calculation.SelectedTypes.Select(type => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(type.ToLowerInvariant())));

    /// <summary>
    /// Opens a coverage breakdown or closes the selected one.
    /// </summary>
    /// <param name="effectiveness">The multiplier to inspect, or null to dismiss the dialog.</param>
    private void SelectBucket(MoveEffectiveness? effectiveness)
    {
        _showHelp = false;
        _selectedBucket = effectiveness;
    }

    /// <summary>
    /// Gets the display label of the active trainer pool.
    /// </summary>
    private string PolicyName => _context?.Policy switch
    {
        TypeCoveragePolicy.Mixed => Text["Prism.Coverage.MixedLabel"],
        TypeCoveragePolicy.CustomFusionsOnly => Text["Prism.Coverage.FusionsOnly"],
        TypeCoveragePolicy.NormalOnly => Text["Prism.Coverage.NormalOnly"],
        _ => string.Empty
    };

    /// <summary>
    /// Gets the count and share for one population using the same best-match calculator as the main table.
    /// </summary>
    /// <param name="policy">The population represented by the row.</param>
    /// <param name="effectiveness">The multiplier selected in the results.</param>
    /// <returns>The matching bucket for that population.</returns>
    private TypeCoverageBucketResult PoolBucket(TypeCoveragePolicy policy, MoveEffectiveness effectiveness)
    {
        TypeCoverageCalculation calculation = TypeCoverageCalculator.Calculate(Dataset, policy, Selection.SelectedTypes);
        return calculation.Buckets.Single(result => result.Effectiveness == effectiveness);
    }

    /// <summary>
    /// Selects or unselects one hypothetical attacking type.
    /// </summary>
    /// <param name="type">The stable type identifier.</param>
    private void ToggleType(string type)
    {
        Selection.Toggle(type);
        Recalculate();
    }

    /// <summary>
    /// Restores the current player's damaging-move types.
    /// </summary>
    private void ResetToCurrentMoves()
    {
        Selection.ResetToCurrentMoves();
        Recalculate();
    }

    /// <summary>
    /// Recalculates aggregate results when compatible.
    /// </summary>
    private void Recalculate()
    {
        _calculation = _compatibility == TypeCoverageCompatibilityStatus.Compatible && _context is not null
            ? TypeCoverageCalculator.Calculate(Dataset, _context.Policy, Selection.SelectedTypes)
            : null;
    }

    /// <summary>
    /// Gets the visual classes for one type-selection button.
    /// </summary>
    /// <param name="type">The stable type identifier.</param>
    /// <returns>The button classes.</returns>
    private string GetTypeButtonClass(string type)
    {
        bool selected = Selection.SelectedTypes.Contains(type, StringComparer.Ordinal);
        string currentClass = IsCurrentMoveType(type)
            ? " current"
            : string.Empty;
        string color = $" {MovePresentation.GetTypeColorClass(type)}";
        string selectedClass = selected ? " selected" : string.Empty;
        return $"coverage-type{currentClass}{color}{selectedClass}";
    }

    /// <summary>
    /// Gets whether one type is available from a current damaging move.
    /// </summary>
    /// <param name="type">The stable type identifier.</param>
    /// <returns><see langword="true"/> when a current damaging move has the type.</returns>
    private bool IsCurrentMoveType(string type)
        => Selection.CurrentMoveTypes.Contains(type, StringComparer.Ordinal);

    /// <summary>
    /// Gets the explanatory tooltip for one type-selection button.
    /// </summary>
    /// <param name="type">The stable type identifier.</param>
    /// <returns>The localized tooltip.</returns>
    private string GetTypeTitle(string type)
    {
        return IsCurrentMoveType(type)
            ? Text["Lookup.Coverage.CurrentType", type]
            : Text["Lookup.Coverage.HypotheticalType", type];
    }

    /// <summary>
    /// Gets a localized compatibility explanation.
    /// </summary>
    /// <returns>The compatibility message.</returns>
    private string GetCompatibilityMessage()
    {
        return _compatibility switch
        {
            TypeCoverageCompatibilityStatus.MissingContext => Text["Lookup.Coverage.MissingContext"],
            TypeCoverageCompatibilityStatus.UnsupportedPolicy => Text["Lookup.Coverage.UnsupportedPolicy"],
            TypeCoverageCompatibilityStatus.GameVersionMismatch => Text["Lookup.Coverage.GameVersionMismatch"],
            TypeCoverageCompatibilityStatus.NormalPoolMismatch => Text["Lookup.Coverage.NormalPoolMismatch"],
            TypeCoverageCompatibilityStatus.FusionPoolMismatch => Text["Lookup.Coverage.FusionPoolMismatch"],
            _ => string.Empty
        };
    }

    /// <summary>
    /// Gets one effectiveness bucket's compact multiplier label.
    /// </summary>
    /// <param name="effectiveness">The represented multiplier.</param>
    /// <returns>The multiplier label.</returns>
    private static string GetEffectivenessLabel(MoveEffectiveness effectiveness)
    {
        return effectiveness switch
        {
            MoveEffectiveness.Immune => "0×",
            MoveEffectiveness.Quarter => $"{0.25m}×",
            MoveEffectiveness.Half => $"{0.5m}×",
            MoveEffectiveness.Neutral => "1×",
            MoveEffectiveness.Double => "2×",
            MoveEffectiveness.Quadruple => "4×",
            _ => "—"
        };
    }

    /// <summary>
    /// Gets one effectiveness bucket's visual class.
    /// </summary>
    /// <param name="effectiveness">The represented multiplier.</param>
    /// <returns>The bucket class.</returns>
    private static string GetBucketClass(MoveEffectiveness effectiveness)
    {
        return effectiveness switch
        {
            MoveEffectiveness.Immune => "immune",
            MoveEffectiveness.Quarter or MoveEffectiveness.Half => "resisted",
            MoveEffectiveness.Neutral => "neutral",
            MoveEffectiveness.Double => "effective",
            MoveEffectiveness.Quadruple => "effective quadruple",
            _ => string.Empty
        };
    }
}
