namespace Ironmon.Tracker.Connection.RunState;

/// <summary>
/// Publishes thread-safe live run snapshots to tracker interface consumers.
/// </summary>
public sealed class TrackerRunState
{
    private readonly Lock _sync = new();
    private TrackerRunStateSnapshot _snapshot = new(null, null);

    /// <summary>
    /// Initializes the shared tracker run state.
    /// </summary>
    public TrackerRunState()
    {
    }

    /// <summary>
    /// Occurs after live run data changes.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Gets the latest immutable run snapshot.
    /// </summary>
    public TrackerRunStateSnapshot Snapshot
    {
        get
        {
            lock (_sync)
                return _snapshot;
        }
    }

    /// <summary>
    /// Replaces live data with a recovered complete game state.
    /// </summary>
    /// <param name="state">The recovered complete state.</param>
    internal void Recover(GameCurrentStatePayload state)
    {
        ArgumentNullException.ThrowIfNull(state);
        Publish(state.Battle, state.Roster?.Members.FirstOrDefault() ?? state.Player, EnemiesInScreenOrder(state.Enemies), null, state.StarterSelection, state.Roster, true, state.AdaptiveMachineSets, true);
    }

    /// <summary>
    /// Applies a set or cursor snapshot while preserving the other live run data.
    /// </summary>
    /// <param name="sets">The game-authoritative update.</param>
    internal void UpdateAdaptiveMachineSets(AdaptiveMachineSetsSnapshot sets)
    {
        lock (_sync)
        {
            TrackerRunStateSnapshot current = _snapshot;
            _snapshot = new(current.Battle, current.Player, current.Enemies, current.MoveMenuPokemonId, current.StarterSelection)
            {
                Roster = current.Roster,
                AdaptiveMachineSets = sets
            };
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Starts tracking a battle while preserving the last initialized player Pokemon.
    /// </summary>
    /// <param name="battle">The newly active battle.</param>
    internal void StartBattle(BattleSnapshot battle)
    {
        ArgumentNullException.ThrowIfNull(battle);
        Publish(battle, Snapshot.Player, [], null, Snapshot.StarterSelection);
    }

    /// <summary>
    /// Refreshes the party indicators without resetting the active battlers or move menu.
    /// </summary>
    /// <param name="battle">The current battle with its updated trainer parties.</param>
    internal void UpdateTrainerParties(BattleSnapshot battle)
    {
        ArgumentNullException.ThrowIfNull(battle);
        TrackerRunStateSnapshot current = Snapshot;
        if (battle.BattleId == current.Battle?.BattleId)
            Publish(battle, current.Player, current.Enemies, current.MoveMenuPokemonId, current.StarterSelection);
    }

    /// <summary>
    /// Ends the active battle while preserving the last initialized player Pokemon.
    /// </summary>
    internal void EndBattle()
        => Publish(null, Snapshot.Player, [], null, Snapshot.StarterSelection);

    /// <summary>
    /// Replaces the complete initialized player Pokemon snapshot.
    /// </summary>
    /// <param name="player">The latest player Pokemon snapshot.</param>
    internal void UpdatePlayer(PlayerPokemonSnapshot player)
    {
        ArgumentNullException.ThrowIfNull(player);
        string? moveMenuPokemonId = Snapshot.Player?.PokemonId == player.PokemonId ? Snapshot.MoveMenuPokemonId : null;
        Publish(Snapshot.Battle, player, Snapshot.Enemies, moveMenuPokemonId, Snapshot.StarterSelection);
    }

    /// <summary>
    /// Replaces both members as a single roster update, including removals.
    /// </summary>
    /// <param name="roster">The game-authoritative owned roster.</param>
    internal void UpdateRoster(PlayerRosterSnapshot roster)
        => Publish(Snapshot.Battle, roster.Members.FirstOrDefault(), Snapshot.Enemies, Snapshot.MoveMenuPokemonId, Snapshot.StarterSelection, roster, true);

    /// <summary>
    /// Replaces one active opposing position with its latest legal snapshot.
    /// </summary>
    /// <param name="enemy">The latest opposing Pokemon snapshot.</param>
    /// <param name="sentOut">Whether this update represents a newly sent-out opponent.</param>
    internal void UpdateEnemy(EnemyPokemonSnapshot enemy, bool sentOut)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        IEnumerable<EnemyPokemonSnapshot> enemies = Snapshot.Enemies.Where(candidate => candidate.Position != enemy.Position).Append(enemy);
        string? moveMenuPokemonId = sentOut ? null : Snapshot.MoveMenuPokemonId;
        Publish(Snapshot.Battle, Snapshot.Player, EnemiesInScreenOrder(enemies), moveMenuPokemonId, Snapshot.StarterSelection);
    }

    /// <summary>
    /// Orders opponents from left to right as seen by the player. The game draws higher opposing battler indices farther left in doubles and triples.
    /// </summary>
    /// <param name="enemies">The occupied positions on the opposing side.</param>
    /// <returns>The opponents in battlefield screen order, retaining their native position identifiers.</returns>
    private static EnemyPokemonSnapshot[] EnemiesInScreenOrder(IEnumerable<EnemyPokemonSnapshot> enemies)
        => [.. enemies.OrderByDescending(enemy => enemy.Position)];

    /// <summary>
    /// Removes a departed opponent while preserving any replacement in its position.
    /// </summary>
    /// <param name="departure">The departing individual and its former battle position.</param>
    internal void RemoveEnemy(EnemyLeftFieldPayload departure)
    {
        if (Snapshot.Enemies.Any(enemy => enemy.Position == departure.Position && enemy.EnemyId == departure.EnemyId))
            Publish(Snapshot.Battle, Snapshot.Player, [.. Snapshot.Enemies.Where(enemy => enemy.Position != departure.Position)], Snapshot.MoveMenuPokemonId, Snapshot.StarterSelection);
    }

    /// <summary>
    /// Records the first player move-menu opening after the latest send-out.
    /// </summary>
    /// <param name="payload">The move-menu event payload.</param>
    internal void OpenPlayerMoveMenu(PlayerMoveMenuOpenedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        Publish(Snapshot.Battle, Snapshot.Player, Snapshot.Enemies, payload.PokemonId, Snapshot.StarterSelection);
    }

    /// <summary>
    /// Replaces or clears the opposing battler currently highlighted by the player.
    /// </summary>
    /// <param name="payload">The latest battle-target navigation state.</param>
    internal void UpdatePlayerTarget(PlayerTargetChangedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        BattleSnapshot? current = Snapshot.Battle;
        if (current is null)
            return;

        BattleSnapshot battle = new() { BattleId = current.BattleId, SelectedTargetPosition = payload.Position, TrainerParties = current.TrainerParties };
        Publish(battle, Snapshot.Player, Snapshot.Enemies, Snapshot.MoveMenuPokemonId, Snapshot.StarterSelection);
    }

    /// <summary>
    /// Replaces or clears the current starter-selection view.
    /// </summary>
    /// <param name="selection">The latest starter-selection snapshot.</param>
    internal void UpdateStarterSelection(StarterSelectionSnapshot selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        StarterSelectionSnapshot? activeSelection = selection.Active ? selection : null;
        Publish(Snapshot.Battle, Snapshot.Player, Snapshot.Enemies, Snapshot.MoveMenuPokemonId, activeSelection);
    }

    /// <summary>
    /// Publishes a run-state snapshot.
    /// </summary>
    /// <param name="battle">The active battle.</param>
    /// <param name="player">The initialized player Pokemon.</param>
    /// <param name="enemies">The active opposing Pokemon.</param>
    /// <param name="moveMenuPokemonId">The player Pokémon whose move menu most recently opened.</param>
    /// <param name="starterSelection">The active starter-selection view when one exists.</param>
    /// <param name="roster">A complete replacement roster when supplied by the game.</param>
    /// <param name="replaceRoster">Whether to replace the previous roster, including a return to Singles.</param>
    /// <param name="adaptiveMachineSets">The set snapshot from complete recovery, when supplied.</param>
    /// <param name="replaceAdaptiveMachineSets">Whether to replace the previous set snapshot, including a return to Singles.</param>
    private void Publish(BattleSnapshot? battle, PlayerPokemonSnapshot? player, IReadOnlyList<EnemyPokemonSnapshot> enemies, string? moveMenuPokemonId = null, StarterSelectionSnapshot? starterSelection = null, PlayerRosterSnapshot? roster = null, bool replaceRoster = false, AdaptiveMachineSetsSnapshot? adaptiveMachineSets = null, bool replaceAdaptiveMachineSets = false)
    {
        lock (_sync)
            _snapshot = new TrackerRunStateSnapshot(battle, player, enemies, moveMenuPokemonId, starterSelection)
            {
                Roster = replaceRoster ? roster : _snapshot.Roster,
                AdaptiveMachineSets = replaceAdaptiveMachineSets ? adaptiveMachineSets : _snapshot.AdaptiveMachineSets
            };

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
