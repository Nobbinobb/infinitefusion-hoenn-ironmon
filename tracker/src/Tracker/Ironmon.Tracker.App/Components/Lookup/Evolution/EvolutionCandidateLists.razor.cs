using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Evolution;

/// <summary>
/// Selects the normal and component-specific evolution candidate lists available for one source.
/// </summary>
public partial class EvolutionCandidateLists
{
    private const string _headKey = "Debug.Overview.Head";
    private const string _bodyKey = "Debug.Overview.Body";
    private const string _sideKey = "Prism.Candidates.Side";

    private static readonly EvolutionCandidateSide[] _fusionSides = [EvolutionCandidateSide.Head, EvolutionCandidateSide.Body];

    private EvolutionCandidateSide _selectedFusionSide = EvolutionCandidateSide.Head;
    private string? _observedSource;
    private bool _showRules;

    /// <summary>
    /// Gets or sets the displayed species name for the rules dialog.
    /// </summary>
    [Parameter]
    public string? SpeciesName { get; set; }

    /// <summary>
    /// Gets or sets the evolution information available to this lookup.
    /// </summary>
    [Parameter]
    public PokemonLookupEvolutionsSnapshot? Rules { get; set; }

    /// <summary>
    /// Lists the different triggers without disclosing their destinations.
    /// </summary>
    /// <param name="targets">The authorized targets on one side of the evolution.</param>
    /// <returns>The methods reported by the game or the appropriate empty state.</returns>
    private string DescribeMethods(IReadOnlyList<EvolutionTargetSnapshot> targets)
    {
        if (targets.Count == 0)
            return Text["Prism.Candidates.None"];

        string methods = string.Join(", ", targets.SelectMany(target => target.EffectiveMethods).Distinct());
        return methods.Length == 0 ? Text["Lookup.Trainer.Unavailable"].Value : methods;
    }

    /// <summary>
    /// Gets or sets the source species identifier.
    /// </summary>
    [Parameter]
    public required string SpeciesId { get; set; }

    /// <summary>
    /// Gets or sets the visible fusion components supplied by the overview, if available.
    /// </summary>
    [Parameter]
    public IReadOnlyList<PokemonRelationSnapshot>? FusionBases { get; set; }

    /// <summary>
    /// Names the displayed component when its identity is known to the current lookup.
    /// </summary>
    /// <param name="side">The active part of the fusion.</param>
    /// <returns>The complete label and the localized role to highlight within it.</returns>
    private (string Label, string Role) SideLabel(EvolutionCandidateSide side)
    {
        string role = Text[side == EvolutionCandidateSide.Head ? _headKey : _bodyKey];
        string? source = SideName(side);
        return (source is null ? role : Text[_sideKey, role, source].Value, role);
    }

    /// <summary>
    /// Splits each localized fusion tab label around its role without assuming a particular word order.
    /// </summary>
    /// <returns>The head and body labels in display order, with a null role when the whole label is plain text.</returns>
    private IEnumerable<(EvolutionCandidateSide Side, string Prefix, string? Role, string Suffix)> GetSideTabs()
    {
        foreach (var side in _fusionSides)
        {
            (string label, string role) = SideLabel(side);
            int start = label.IndexOf(role, StringComparison.Ordinal);
            yield return start < 0
                ? (side, label, null, string.Empty)
                : (side, label[..start], role, label[(start + role.Length)..]);
        }
    }

    /// <summary>
    /// Looks up a fusion component only when its display identity is available.
    /// </summary>
    /// <param name="side">The part of the fusion to identify.</param>
    /// <returns>The component name when available.</returns>
    private string? SideName(EvolutionCandidateSide side)
        => FusionBases?.FirstOrDefault(entry => string.Equals(entry.Label, side.ToString(), StringComparison.OrdinalIgnoreCase))?.SpeciesName;

    /// <summary>
    /// Gets or sets whether a normal candidate list is available.
    /// </summary>
    [Parameter]
    public bool HasNormal { get; set; }

    /// <summary>
    /// Gets or sets whether a fusion Head candidate list is available.
    /// </summary>
    [Parameter]
    public bool HasHead { get; set; }

    /// <summary>
    /// Gets or sets whether a fusion Body candidate list is available.
    /// </summary>
    [Parameter]
    public bool HasBody { get; set; }

    /// <summary>
    /// Gets or sets the completed-run recipe when lookup is not using Debug.
    /// </summary>
    [Parameter]
    public CompletedRunRecipePayload? Recipe { get; set; }

    /// <summary>
    /// Gets or sets whether requests use the authorized active Debug run.
    /// </summary>
    [Parameter]
    public bool DebugMode { get; set; }

    /// <summary>
    /// Gets or sets the optional live source that securely supplies the represented species.
    /// </summary>
    [Parameter]
    public DebugPokemonTarget? DebugTarget { get; set; }

    /// <summary>
    /// Gets or sets the enemy battler position when the live source is an enemy.
    /// </summary>
    [Parameter]
    public int? DebugEnemyPosition { get; set; }

    /// <summary>
    /// Gets or sets the connected game installation directory.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets whether the compact graph action is available.
    /// </summary>
    [Parameter]
    public bool ShowGraphAction { get; set; }

    /// <summary>
    /// Gets or sets the callback invoked when the evolution graph is opened.
    /// </summary>
    [Parameter]
    public EventCallback GraphOpened { get; set; }

    /// <summary>
    /// Gets or sets the callback invoked when a candidate is selected.
    /// </summary>
    [Parameter]
    public EventCallback<string> Selected { get; set; }

    /// <summary>
    /// Selects the first available fusion side when the displayed source changes.
    /// </summary>
    protected override void OnParametersSet()
    {
        string source = $"{SpeciesId}|{HasHead}|{HasBody}";
        if (source == _observedSource)
            return;

        _observedSource = source;
        _showRules = false;
        _selectedFusionSide = HasHead ? EvolutionCandidateSide.Head : EvolutionCandidateSide.Body;
    }

    /// <summary>
    /// Selects the visible fusion evolution candidate side.
    /// </summary>
    /// <param name="side">The Head or Body side to display.</param>
    private void SelectFusionSide(EvolutionCandidateSide side)
        => _selectedFusionSide = side;

    /// <summary>
    /// Shows the rules for the current candidate lists.
    /// </summary>
    private void OpenRules()
        => _showRules = true;

    /// <summary>
    /// Returns to the candidate lists without changing the selected side.
    /// </summary>
    private void CloseRules()
        => _showRules = false;

    /// <summary>
    /// Gets the CSS class for one fusion-side tab.
    /// </summary>
    /// <param name="side">The represented fusion side.</param>
    /// <returns>The tab CSS classes.</returns>
    private string GetSideTabClass(EvolutionCandidateSide side)
        => _selectedFusionSide == side ? TrackerUiConstants.SelectedCssClass : string.Empty;
}
