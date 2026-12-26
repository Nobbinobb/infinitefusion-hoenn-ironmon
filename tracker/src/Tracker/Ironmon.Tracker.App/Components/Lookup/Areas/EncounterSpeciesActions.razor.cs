using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Areas;

/// <summary>
/// Renders the battle-set and species navigation actions for a disclosed encounter or catch partner.
/// </summary>
public partial class EncounterSpeciesActions
{
    /// <summary>
    /// Gets or sets the disclosed wild Pokémon or partner.
    /// </summary>
    [Parameter, EditorRequired]
    public required AreaEncounterSpecies Member { get; set; }

    /// <summary>
    /// Gets or sets the catch relationship shown beside an expanded partner's name.
    /// </summary>
    [Parameter]
    public string? Caption { get; set; }

    /// <summary>
    /// Gets or sets whether to offer full research instead of observed details.
    /// </summary>
    [Parameter]
    public bool Research { get; set; }

    /// <summary>
    /// Gets or sets whether this member's battle set is visible.
    /// </summary>
    [Parameter]
    public bool Expanded { get; set; }

    /// <summary>
    /// Gets or sets the callback for expanding or closing the battle set.
    /// </summary>
    [Parameter]
    public EventCallback<string> Toggled { get; set; }

    /// <summary>
    /// Gets or sets the callback opening details for this member.
    /// </summary>
    [Parameter]
    public EventCallback<AreaEncounterSpecies> PokemonSelected { get; set; }
}
