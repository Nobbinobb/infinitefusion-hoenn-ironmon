using System.Globalization;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Debug;

/// <summary>
/// Renders grouped ability-slot diagnostics from a live inspection or deterministic lookup.
/// </summary>
public partial class DebugAbilitySlots
{
    private const string _abilitySlots = "Prism.Research.AbilitySlots";
    private const string _none = "Debug.Abilities.None";
    private DebugAbilitySlotGroup? _selectedGroup;
    private bool _details;
    private bool _showSources;

    /// <summary>
    /// Gets or sets whether to show the detailed slot breakdown next to the sources button.
    /// </summary>
    [Parameter]
    public bool ShowDetails { get; set; }

    /// <summary>
    /// Gets or sets descriptions available for the represented generated abilities.
    /// </summary>
    [Parameter]
    public IReadOnlyList<AbilitySnapshot> Abilities { get; set; } = [];

    /// <summary>
    /// Gets or sets the callback opening the selected ability's information.
    /// </summary>
    [Parameter]
    public EventCallback<AbilitySnapshot> Selected { get; set; }

    /// <summary>
    /// Gets or sets the nonempty groups in inspector order.
    /// </summary>
    private IReadOnlyList<DebugAbilitySlotGroup> VisibleGroups { get; set; } = [];

    /// <summary>
    /// Gets or sets the active group after accounting for the groups available on this species.
    /// </summary>
    private DebugAbilitySlotGroup SelectedGroup { get; set; }

    /// <summary>
    /// Gets or sets the selected slots shared by the inspector and its source dialog.
    /// </summary>
    private IReadOnlyList<DebugAbilitySlotSnapshot> SelectedSlots { get; set; } = [];

    /// <summary>
    /// Gets or sets the ability-slot diagnostics to display.
    /// </summary>
    [Parameter]
    public IReadOnlyList<DebugAbilitySlotSnapshot> Slots { get; set; } = [];

    /// <summary>
    /// Gets or sets the species whose ability list is displayed in research.
    /// </summary>
    [Parameter]
    public string? SpeciesName { get; set; }

    /// <summary>
    /// Gets the species label for the selected fusion component or the complete species.
    /// </summary>
    private string? DisplaySpecies => SelectedGroup is DebugAbilitySlotGroup.BodyGenerated or DebugAbilitySlotGroup.HeadGenerated
        ? SelectedSlots.FirstOrDefault()?.Source ?? SpeciesName
        : SpeciesName;

    /// <summary>
    /// Gets the localized heading with the selected species when available.
    /// </summary>
    private string SlotTitle => DisplaySpecies is string name ? $"{name} · {Text[_abilitySlots]}" : Text[_abilitySlots].Value;

    /// <summary>
    /// Gets the number of normal slots in the selected group.
    /// </summary>
    private int NormalSlotCount => SelectedSlots.Count(slot => slot.Kind == DebugAbilitySlotKind.Normal);

    /// <summary>
    /// Gets the number of hidden slots in the selected group.
    /// </summary>
    private int HiddenSlotCount => SelectedSlots.Count(slot => slot.Kind == DebugAbilitySlotKind.Hidden);

    /// <summary>
    /// Gets the localized count of restricted ability sources replaced in the selected group.
    /// </summary>
    private string ReplacementLabel
    {
        get
        {
            int replacements = SelectedSlots.Count(slot => slot.RestrictedSourceReplaced);
            return replacements == 0 ? Text[_none].Value : replacements.ToString(CultureInfo.CurrentCulture);
        }
    }

    /// <summary>
    /// Updates the available groups without losing the group chosen for a previously inspected species.
    /// </summary>
    protected override void OnParametersSet()
    {
        VisibleGroups = GetVisibleGroups();
        RefreshSlots();
    }

    /// <summary>
    /// Selects the available group and collects its slots once for both displays.
    /// </summary>
    private void RefreshSlots()
    {
        SelectedGroup = _selectedGroup is DebugAbilitySlotGroup group && VisibleGroups.Contains(group) ? group : VisibleGroups.FirstOrDefault();
        SelectedSlots = [.. Slots.Where(slot => slot.Group == SelectedGroup)];
    }

    /// <summary>
    /// Gets the inspector groups that contain at least one slot.
    /// </summary>
    /// <returns>The visible groups in inspector order.</returns>
    private IReadOnlyList<DebugAbilitySlotGroup> GetVisibleGroups()
    {
        DebugAbilitySlotGroup[] order =
        [
            DebugAbilitySlotGroup.Current,
            DebugAbilitySlotGroup.Generated,
            DebugAbilitySlotGroup.FinalFusion,
            DebugAbilitySlotGroup.HeadGenerated,
            DebugAbilitySlotGroup.BodyGenerated
        ];

        return [.. order.Where(group => Slots.Any(slot => slot.Group == group))];
    }

    /// <summary>
    /// Opens a slot's description, preferring the complete ability catalog when available.
    /// </summary>
    /// <param name="slot">The generated slot selected by the user.</param>
    /// <returns>A task representing the containing dialog callback.</returns>
    private Task SelectSlotAsync(DebugAbilitySlotSnapshot slot)
    {
        AbilitySnapshot ability = Abilities.FirstOrDefault(value => value.Id == slot.AbilityId)
            ?? new AbilitySnapshot { Id = slot.AbilityId, Name = slot.AbilityName, Description = slot.AbilityDescription ?? Text["Redesign.Research.DescriptionUnavailable"] };

        return Selected.InvokeAsync(ability);
    }

    /// <summary>
    /// Displays the selected group of generated abilities.
    /// </summary>
    /// <param name="group">The ability group selected in the inspector.</param>
    private void SelectGroup(DebugAbilitySlotGroup group)
    {
        _selectedGroup = group;
        RefreshSlots();
    }

    /// <summary>
    /// Shows or hides the slot details for the selected group.
    /// </summary>
    private void ToggleDetails()
        => _details = !_details;

    /// <summary>
    /// Shows the current group's ability sources.
    /// </summary>
    private void OpenSources()
        => _showSources = true;

    /// <summary>
    /// Closes the ability source dialog.
    /// </summary>
    private void CloseSources()
        => _showSources = false;

    /// <summary>
    /// Gets the visible heading for one ability group.
    /// </summary>
    /// <param name="group">The ability group.</param>
    /// <returns>The group heading.</returns>
    private string GetGroupLabel(DebugAbilitySlotGroup group)
    {
        return group switch
        {
            DebugAbilitySlotGroup.FinalFusion => Text["PokemonSprite.Fusion"],
            DebugAbilitySlotGroup.BodyGenerated => Text["Common.BaseStats.Body"],
            DebugAbilitySlotGroup.HeadGenerated => Text["Common.BaseStats.Head"],
            _ => GetGroupName(group)
        };
    }

    /// <summary>
    /// Gets the complete label describing the ability group.
    /// </summary>
    /// <param name="group">The selected ability group.</param>
    /// <returns>The full label for the tab tooltip.</returns>
    private string GetGroupName(DebugAbilitySlotGroup group)
    {
        return group switch
        {
            DebugAbilitySlotGroup.Current => Text["Redesign.Research.Current"],
            DebugAbilitySlotGroup.Generated => Text["Redesign.Research.Generated"],
            DebugAbilitySlotGroup.FinalFusion => Text["Redesign.Research.FinalFusionSlots"],
            DebugAbilitySlotGroup.BodyGenerated => Text["Redesign.Research.BodyGenerated"],
            DebugAbilitySlotGroup.HeadGenerated => Text["Redesign.Research.HeadGenerated"],
            _ => Text["Debug.Abilities.AbilitiesHeading"]
        };
    }

    /// <summary>
    /// Gets the visible normal or hidden slot label.
    /// </summary>
    /// <param name="slot">The ability slot.</param>
    /// <returns>The slot label.</returns>
    private string GetSlotName(DebugAbilitySlotSnapshot slot)
        => Text["Debug.Abilities.AbilitySlotName", slot.Kind == DebugAbilitySlotKind.Hidden ? Text["Debug.Abilities.Hidden"] : Text["Debug.Abilities.Normal"], slot.Index];

    /// <summary>
    /// Gets the visible eligibility label.
    /// </summary>
    /// <param name="eligibility">The ability eligibility.</param>
    /// <returns>The eligibility label.</returns>
    private string GetEligibilityName(DebugAbilityEligibility eligibility)
    {
        return eligibility switch
        {
            DebugAbilityEligibility.ExactSpecies => Text["Debug.Abilities.ExactSpecies"],
            DebugAbilityEligibility.ComponentCompatible => Text["Debug.Abilities.ComponentCompatible"],
            DebugAbilityEligibility.Universal => Text["Debug.Abilities.Universal"],
            _ => Text[_none]
        };
    }
}
