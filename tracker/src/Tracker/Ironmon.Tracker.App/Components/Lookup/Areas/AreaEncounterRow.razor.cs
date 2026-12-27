using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Areas;

/// <summary>
/// Presents an authored encounter slot or a chance-based fusion while respecting disclosure.
/// </summary>
public partial class AreaEncounterRow
{
    private const string _overworldPrefix = "overworld";
    private const string _overworldKey = "Lookup.Areas.FusionOrigin.Overworld";
    private const string _standardKey = "Lookup.Areas.FusionOrigin.Standard";
    private const string _levelKey = "Lookup.Areas.Level";
    private const string _rangeKey = "Lookup.Areas.LevelRange";
    private string? _expandedSpeciesId;

    /// <summary>
    /// Gets or sets whether to use the grid's shared probability heading.
    /// </summary>
    [Parameter]
    public bool Compact { get; set; }

    /// <summary>
    /// Gets or sets whether the detail link opens full research.
    /// </summary>
    [Parameter]
    public bool Research { get; set; } = true;

    /// <summary>
    /// Gets or sets the game-confirmed row states when edits are allowed.
    /// </summary>
    [Parameter]
    public EncounterControlState? State { get; set; }

    /// <summary>
    /// Gets or sets whether a request is pending.
    /// </summary>
    [Parameter]
    public bool Busy { get; set; }

    /// <summary>
    /// Gets or sets the callback for one permitted change.
    /// </summary>
    [Parameter]
    public EventCallback<EncounterControlRequest> Changed { get; set; }

    /// <summary>
    /// Gets or sets the selected battle set callback.
    /// </summary>
    [Parameter]
    public EventCallback<string?> ExpandedChanged { get; set; }

    /// <summary>
    /// Gets or sets whether the owner closed the battle set.
    /// </summary>
    [Parameter]
    public bool Collapse { get; set; }

    /// <summary>
    /// Gets the stable key shared by the rendered row and game-confirmed odds.
    /// </summary>
    private string EntryId => Encounter?.EntryId ?? Fusion?.EntryId ?? string.Empty;

    /// <summary>
    /// Gets the game-confirmed odds when available.
    /// </summary>
    private EncounterRowOdds? Odds => State?.Rows.GetValueOrDefault(EntryId);

    /// <summary>
    /// Gets the selected member if its details remain disclosed.
    /// </summary>
    private AreaEncounterSpecies? SelectedMember
        => _expandedSpeciesId == Species?.SpeciesId ? Species : _expandedSpeciesId == Companion?.SpeciesId ? Companion : null;

    /// <summary>
    /// Gets the disclosed encounter and its battle set.
    /// </summary>
    private AreaEncounterSpecies? Species { get; set; }

    /// <summary>
    /// Gets the associated catch partner when both identities are disclosed.
    /// </summary>
    private AreaEncounterSpecies? Companion { get; set; }

    /// <summary>
    /// Gets or sets the generated wild and partner battle sets for this row.
    /// </summary>
    [Parameter]
    public AreaEncounterBattleSetsPayload? BattleSets { get; set; }

    /// <summary>
    /// Gets or sets the action opening details for the disclosed encounter or partner.
    /// </summary>
    [Parameter]
    public EventCallback<AreaEncounterSpecies> PokemonSelected { get; set; }

    /// <summary>
    /// Gets or sets an authored encounter slot, or null when displaying a fusion possibility.
    /// </summary>
    [Parameter]
    public AreaEncounterEntryPayload? Encounter { get; set; }

    /// <summary>
    /// Gets or sets a chance-based fusion, or null when displaying an authored slot.
    /// </summary>
    [Parameter]
    public AreaEncounterFusionEntryPayload? Fusion { get; set; }

    /// <summary>
    /// Gets or sets the catch partner disclosed by the current run's observations or lookup permissions.
    /// </summary>
    [Parameter]
    public PokemonRelationSnapshot? CatchPartner { get; set; }

    /// <summary>
    /// Gets or sets the connected game installation directory.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets the disclosed slot identity with its stable identifier as fallback.
    /// </summary>
    private string Identity => Encounter?.SpeciesName ?? Encounter?.SpeciesId ?? string.Empty;

    /// <summary>
    /// Gets the localized encounter mechanic for the displayed chance fusion.
    /// </summary>
    private string Origin => Text[Fusion?.Origin.StartsWith(_overworldPrefix, StringComparison.Ordinal) == true ? _overworldKey : _standardKey];

    /// <summary>
    /// Updates disclosed members and releases the local selection on return to the full list.
    /// </summary>
    protected override void OnParametersSet()
    {
        Species = AreaEncounterSpecies.From(Encounter, Fusion, BattleSets?.Wild);
        Companion = CatchPartner is { } partner ? Species?.ForPartner(partner, BattleSets?.Partner) : null;
        if (Collapse)
            _expandedSpeciesId = null;
    }

    /// <summary>
    /// Applies a permitted change to the displayed row.
    /// </summary>
    /// <param name="action">The requested row adjustment.</param>
    /// <returns>Completion of the game request.</returns>
    private Task ChangeRowAsync(EncounterAction action)
        => Changed.InvokeAsync(new() { Action = action, EntryId = this.EntryId });

    /// <summary>
    /// Expands one member's battle set or closes it on a second selection.
    /// </summary>
    /// <param name="speciesId">The disclosed species and form identifier.</param>
    /// <returns>Completion of the grid's selection update.</returns>
    private Task ToggleSpecies(string speciesId)
    {
        _expandedSpeciesId = _expandedSpeciesId == speciesId ? null : speciesId;
        return ExpandedChanged.InvokeAsync(_expandedSpeciesId);
    }

    /// <summary>
    /// Formats a single level or inclusive level range.
    /// </summary>
    /// <param name="minimum">The lowest possible level.</param>
    /// <param name="maximum">The highest possible level.</param>
    /// <returns>The localized level description.</returns>
    private string LevelRange(int minimum, int maximum)
    {
        return Compact && Odds?.Partner is null ? minimum == maximum ? $"{minimum}" : $"{minimum}–{maximum}"
            : minimum == maximum ? Text[_levelKey, minimum] : Text[_rangeKey, minimum, maximum];
    }
}
