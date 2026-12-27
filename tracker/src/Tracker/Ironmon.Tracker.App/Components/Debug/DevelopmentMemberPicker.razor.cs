using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Components.Debug;

/// <summary>
/// Keeps the active development target visible above the action catalog.
/// </summary>
public partial class DevelopmentMemberPicker
{
    private bool _open;

    /// <summary>
    /// Gets or sets the members currently available for development actions.
    /// </summary>
    [Parameter]
    public PlayerRosterSnapshot? Roster { get; set; }

    /// <summary>
    /// Gets or sets the local directory for member portraits.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the member currently targeted by development actions.
    /// </summary>
    [Parameter]
    public string? SelectedMemberId { get; set; }

    /// <summary>
    /// Gets or sets the callback that reloads the catalog for a new target.
    /// </summary>
    [Parameter]
    public EventCallback<string?> SelectedMemberIdChanged { get; set; }

    /// <summary>
    /// Gets the current team in roster order.
    /// </summary>
    private IReadOnlyList<PlayerPokemonSnapshot> Members => Roster?.Members ?? [];

    /// <summary>
    /// Gets the displayed target while the roster is available.
    /// </summary>
    private PlayerPokemonSnapshot Selected => Members.FirstOrDefault(member => member.MemberId == SelectedMemberId) ?? Members[0];

    /// <summary>
    /// Shows or hides the development target list.
    /// </summary>
    private void TogglePicker()
        => _open = !_open;

    /// <summary>
    /// Formats the nickname, species and current level for one team entry.
    /// </summary>
    /// <param name="member">The displayed team entry.</param>
    /// <returns>The compact player label.</returns>
    private string Label(PlayerPokemonSnapshot member)
    {
        string name = string.IsNullOrEmpty(member.Nickname) || member.Nickname == member.SpeciesName
            ? member.SpeciesName : $"{member.Nickname} · {member.SpeciesName}";
        return $"{name} · {Text["Debug.Overview.LevelValue", member.Level]}";
    }

    /// <summary>
    /// Closes the list without changing targets when Escape is pressed.
    /// </summary>
    /// <param name="args">The key event from the member picker.</param>
    private void HandleKey(KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
            _open = false;
    }

    /// <summary>
    /// Closes the list and selects a roster member.
    /// </summary>
    /// <param name="member">The chosen roster member.</param>
    /// <returns>Completion of the target change.</returns>
    private Task SelectAsync(PlayerPokemonSnapshot member)
    {
        _open = false;
        return SelectedMemberIdChanged.InvokeAsync(member.MemberId);
    }
}
