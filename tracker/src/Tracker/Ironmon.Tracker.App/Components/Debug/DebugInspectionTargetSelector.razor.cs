using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Debug;

/// <summary>
/// Renders the authorized live Pokemon targets for Debug Inspector selection.
/// </summary>
public partial class DebugInspectionTargetSelector
{
    /// <summary>
    /// Gets or sets the initialized player Pokemon when available.
    /// </summary>
    [Parameter]
    public PlayerPokemonSnapshot? Player { get; set; }

    /// <summary>
    /// Gets or sets the active enemy Pokemon choices.
    /// </summary>
    [Parameter]
    public IReadOnlyList<EnemyPokemonSnapshot> Enemies { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the player target is authorized.
    /// </summary>
    [Parameter]
    public bool PlayerAvailable { get; set; }

    /// <summary>
    /// Gets or sets whether enemy targets are authorized.
    /// </summary>
    [Parameter]
    public bool EnemiesAvailable { get; set; }

    /// <summary>
    /// Gets or sets the stable selected target value.
    /// </summary>
    [Parameter]
    public string SelectedTarget { get; set; } = DebugTargetIds.Player;

    /// <summary>
    /// Gets or sets whether target selection is disabled by an active request.
    /// </summary>
    [Parameter]
    public bool Loading { get; set; }

    /// <summary>
    /// Gets or sets the callback invoked with a newly selected target value.
    /// </summary>
    [Parameter]
    public EventCallback<string> SelectedTargetChanged { get; set; }

    /// <summary>
    /// Gets whether at least one authorized target is currently available.
    /// </summary>
    private bool HasAvailableTarget => PlayerAvailable && Members.Count > 0 || EnemiesAvailable && Enemies.Count > 0;

    /// <summary>
    /// Gets or sets the authorized player roster.
    /// </summary>
    [Parameter]
    public PlayerRosterSnapshot? Roster { get; set; }

    /// <summary>
    /// Gets or sets the game root used for local participant portraits.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets the current team, with a fallback to the single player.
    /// </summary>
    private IReadOnlyList<PlayerPokemonSnapshot> Members
        => Roster is { Members.Count: > 0 } ? Roster.Members : Player is null ? [] : [Player];

    /// <summary>
    /// Gets the player rows paired with their stable inspection identifiers.
    /// </summary>
    private IEnumerable<(string Key, PlayerPokemonSnapshot Member)> PlayerTargets
        => Members.Select(member => (DebugTargetIds.CreatePlayer(member), member));

    /// <summary>
    /// Returns the active player's one-based position in the displayed roster.
    /// </summary>
    /// <param name="member">The current inspection target.</param>
    /// <returns>The displayed roster position.</returns>
    private int PlayerNumber(PlayerPokemonSnapshot member)
        => Members.TakeWhile(other => other != member).Count() + 1;

    /// <summary>
    /// Gets the opposing battlers paired with their position identifiers.
    /// </summary>
    private IEnumerable<(string Key, EnemyPokemonSnapshot Enemy)> EnemyTargets
        => Enemies.Select(enemy => (DebugTargetIds.CreateEnemy(enemy.Position), enemy));
}
