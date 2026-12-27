using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Areas;

/// <summary>
/// Presents one live or archived page, retaining the selected battle set during an odds update.
/// </summary>
public partial class EncounterGrid
{
    private const string _escape = "Escape";
    private string? _expanded;
    private bool _showInfo;

    /// <summary>
    /// Gets or sets the current disclosed rows.
    /// </summary>
    [Parameter, EditorRequired]
    public required AreaLookupDetailResponsePayload Page { get; set; }

    /// <summary>
    /// Gets or sets the game-provided slot and fusion split.
    /// </summary>
    [Parameter, EditorRequired]
    public required AreaEncounterEnvironmentPayload Environment { get; set; }

    /// <summary>
    /// Gets or sets the sprite root.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets whether disclosed species can open research.
    /// </summary>
    [Parameter]
    public bool Research { get; set; }

    /// <summary>
    /// Gets or sets whether a change is pending.
    /// </summary>
    [Parameter]
    public bool Busy { get; set; }

    /// <summary>
    /// Gets or sets the active choices, or null for a read-only list.
    /// </summary>
    [Parameter]
    public EncounterControlState? State { get; set; }

    /// <summary>
    /// Gets or sets the optional command callback.
    /// </summary>
    [Parameter]
    public EventCallback<EncounterControlRequest> Changed { get; set; }

    /// <summary>
    /// Gets or sets the request to switch between independent lists.
    /// </summary>
    [Parameter]
    public EventCallback<bool> ListChanged { get; set; }

    /// <summary>
    /// Gets or sets the selected disclosed species.
    /// </summary>
    [Parameter]
    public EventCallback<(string Key, AreaEncounterSpecies Member)> Selected { get; set; }

    /// <summary>
    /// Gets or sets the list owner's page controls.
    /// </summary>
    [Parameter]
    public RenderFragment? Pager { get; set; }

    /// <summary>
    /// Gets whether the environment contains only cross-environment pairs.
    /// </summary>
    private bool IsMixed => Environment.SlotCount == 0;

    /// <summary>
    /// Gets the disclosed table name for the visible encounter list.
    /// </summary>
    private string SlotLabel => (Page.Encounters.FirstOrDefault()?.EncounterType ?? Page.EncounterFusions.FirstOrDefault()?.FirstEncounterType) switch
    {
        _ when State?.Weather == "rain" && Environment.Key == "grass" => "Prism.Lookup.RainSlots",
        "LandMorning" => "Prism.Lookup.MorningSlots",
        "LandDay" => "Prism.Lookup.DaySlots",
        "LandNight" => "Prism.Lookup.NightSlots",
        _ when Environment.Key == "grass" => "Prism.Lookup.GrassSlots",
        _ when Environment.Key == "water" => "Prism.Lookup.WaterSlots",
        _ => "Lookup.Areas.Slots"
    };

    /// <summary>
    /// Gets whether this environment has both slots and fusions.
    /// </summary>
    private bool HasSeparateLists => Environment.SlotCount is > 0 && Environment.SlotCount < Page.TotalCount;

    /// <summary>
    /// Gets whether the visible page contains fusions.
    /// </summary>
    private bool IsFusionList => Page.EncounterFusions.Count > 0;

    /// <summary>
    /// Gets whether the game supplies partner weights for this fusion list.
    /// </summary>
    private bool IsWeighted => IsFusionList && State?.Rows.Values.Any(row => row.Partner is not null) == true;

    /// <summary>
    /// Gets whether the current list permits boosting a row.
    /// </summary>
    private bool CanBoost => State?.Permissions.Contains(EncounterAction.Boost) == true && (!IsFusionList || IsWeighted);

    /// <summary>
    /// Gets whether the current list permits excluding a row.
    /// </summary>
    private bool CanBan => State?.Permissions.Contains(EncounterAction.Ban) == true && (!IsFusionList || IsWeighted);

    /// <summary>
    /// Gets the effective percentage for a visible fusion list.
    /// </summary>
    private double FusionChance => IsWeighted ? (IsMixed ? State!.Mixed : State!.Same) : Page.EncounterFusions[0].FusionChancePercent;

    /// <summary>
    /// Shows or dismisses the encounter probability explanation.
    /// </summary>
    /// <param name="visible">Whether to display the explanation.</param>
    private void SetInfoVisible(bool visible)
        => _showInfo = visible;

    /// <summary>
    /// Tracks which battle set has replaced the list navigation.
    /// </summary>
    /// <param name="speciesId">The disclosed species identifier, or null to show all entries.</param>
    private void SetExpandedSpecies(string? speciesId)
        => _expanded = speciesId;

    /// <summary>
    /// Closes a battle set without consuming the dialog's dismissal key.
    /// </summary>
    /// <param name="args">The active key event.</param>
    private void HandleKey(Microsoft.AspNetCore.Components.Web.KeyboardEventArgs args)
    {
        if (!_showInfo && args.Key == _escape)
            _expanded = null;
    }

    /// <summary>
    /// Finds the catch partner available under the current disclosure rules.
    /// </summary>
    /// <param name="speciesId">The disclosed species identifier.</param>
    /// <returns>The disclosed partner, or null when unavailable.</returns>
    private PokemonRelationSnapshot? GetPartner(string? speciesId)
        => speciesId is null ? null : Page.CatchPartners.GetValueOrDefault(speciesId);

    /// <summary>
    /// Identifies a first slot across maps and versions without inferring any species.
    /// </summary>
    /// <param name="row">An ordered fusion.</param>
    /// <returns>The map, version, method and slot identity.</returns>
    private static string FirstSlotKey(AreaEncounterFusionEntryPayload row)
        => string.Join(':', row.EntryId.Split(':').Take(6));
}
