using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Areas;

/// <summary>
/// Displays only the actions permitted by the active run for a sighted row.
/// </summary>
public partial class EncounterActions
{
    /// <summary>
    /// Gets or sets the current permissions.
    /// </summary>
    [Parameter, EditorRequired]
    public required EncounterControlState State { get; set; }

    /// <summary>
    /// Gets or sets the server-confirmed row flags.
    /// </summary>
    [Parameter, EditorRequired]
    public required EncounterRowOdds Odds { get; set; }

    /// <summary>
    /// Gets or sets the disclosed Pokémon name or public slot identifier.
    /// </summary>
    [Parameter, EditorRequired]
    public required string Name { get; set; }

    /// <summary>
    /// Gets or sets whether a request is pending.
    /// </summary>
    [Parameter]
    public bool Busy { get; set; }

    /// <summary>
    /// Gets or sets the requested ban or boost toggle.
    /// </summary>
    [Parameter]
    public EventCallback<EncounterAction> Changed { get; set; }
}
