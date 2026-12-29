using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Areas;

/// <summary>
/// Displays permitted actions or the reason a disclosed encounter cannot be changed.
/// </summary>
public partial class EncounterActions
{
    private const string _lockedBase = "Encounter.LockedBase";
    private const string _lockedOther = "Encounter.LockedOther";
    private const string _lockedUnseen = "Encounter.LockedUnseen";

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
    /// Gets or sets whether this exact row was seen, or null if its species is undisclosed.
    /// </summary>
    [Parameter]
    public bool? Encountered { get; set; }

    /// <summary>
    /// Gets the reason that the server denied changes without disclosing any hidden identity.
    /// </summary>
    private string LockedReason => Text[Odds.BaseBanned ? _lockedBase : Encountered == true ? _lockedOther : _lockedUnseen];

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
