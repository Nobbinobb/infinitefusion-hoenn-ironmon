namespace Ironmon.Tracker.Protocol.Transport;

/// <summary>
/// Defines stable event identifiers exchanged by the game and tracker.
/// </summary>
public static class TrackerEvents
{
    /// <summary>
    /// Gets the game handshake event.
    /// </summary>
    public const string GameConnected = "game_connected";

    /// <summary>
    /// Gets the tracker handshake event.
    /// </summary>
    public const string TrackerConnected = "tracker_connected";

    /// <summary>
    /// Reports an updated provider status or naming preference to the current game.
    /// </summary>
    public const string NicknameSettings = "nickname_settings";

    /// <summary>
    /// Requests one suggestion attempt for one or both slots.
    /// </summary>
    public const string NicknameRequested = "nickname_requested";

    /// <summary>
    /// Returns the correlated result of one nickname attempt to the game.
    /// </summary>
    public const string NicknameResult = "nickname_result";

    /// <summary>
    /// Settles some or all of a nickname attempt's slots.
    /// </summary>
    public const string NicknameCompleted = "nickname_completed";

    /// <summary>
    /// Gets the live tracker-to-game diagnostic-access replacement event.
    /// </summary>
    public const string DiagnosticAccessChanged = "diagnostic_access_changed";

    /// <summary>
    /// Gets the new-run event.
    /// </summary>
    public const string RunStarted = "run_started";

    /// <summary>
    /// Updates the exposed Adaptive Machine sets or current menu cursor.
    /// </summary>
    public const string AdaptiveMachineSetsChanged = "adaptive_machine_sets_changed";

    /// <summary>
    /// Gets the event announcing that an active run may begin background preparation.
    /// </summary>
    public const string ActiveRunPreparationReady = "active_run_preparation_ready";

    /// <summary>
    /// Gets the connection-scoped startup preparation stage event.
    /// </summary>
    public const string StartupPreparationProgress = "startup_preparation_progress";

    /// <summary>
    /// Reports one committed manual save for the next tracker launch.
    /// </summary>
    public const string SavePreview = "save_preview";

    /// <summary>
    /// Gets the metadata-only native rival fusion preparation event.
    /// </summary>
    public const string RivalFusionPrepare = "rival_fusion_prepare";

    /// <summary>
    /// Gets the single ordered rival fusion request event.
    /// </summary>
    public const string RivalFusionRequested = "rival_fusion_requested";

    /// <summary>
    /// Gets the correlated native rival fusion result event.
    /// </summary>
    public const string RivalFusionResult = "rival_fusion_result";

    /// <summary>
    /// Gets the current-state update announcing a changed overworld encounter option.
    /// </summary>
    public const string EncounterModeChanged = "encounter_mode_changed";

    /// <summary>
    /// Gets the current-state update announcing changed gym badge ownership.
    /// </summary>
    public const string BadgesChanged = "badges_changed";

    /// <summary>
    /// Gets the completed-run event.
    /// </summary>
    public const string RunCompleted = "run_completed";

    /// <summary>
    /// Gets a queued, started, or failed seeded-run import lifecycle event.
    /// </summary>
    public const string SeededRunImportStatus = "seeded_run_import_status";

    /// <summary>
    /// Gets the game-to-tracker area-discovery package event.
    /// </summary>
    public const string AreaDiscovery = "area_discovery";

    /// <summary>
    /// Gets the tracker-to-game persisted-discovery acknowledgment event.
    /// </summary>
    public const string AreaDiscoveryAcknowledged = "area_discovery_acknowledged";

    /// <summary>
    /// Gets the starter-selection state event.
    /// </summary>
    public const string StarterSelectionChanged = "starter_selection_changed";

    /// <summary>
    /// Gets the battle-start event.
    /// </summary>
    public const string BattleStarted = "battle_started";

    /// <summary>
    /// Gets the event for a change to an opposing trainer's party indicators.
    /// </summary>
    public const string TrainerPartiesChanged = "trainer_parties_changed";

    /// <summary>
    /// Gets the battle-end event.
    /// </summary>
    public const string BattleEnded = "battle_ended";

    /// <summary>
    /// Gets the initial player send-out event.
    /// </summary>
    public const string PlayerSentOut = "player_sent_out";

    /// <summary>
    /// Gets the player-state update event.
    /// </summary>
    public const string PlayerStateChanged = "player_state_changed";

    /// <summary>
    /// Gets the player move-menu navigation event.
    /// </summary>
    public const string PlayerMoveMenuOpened = "player_move_menu_opened";

    /// <summary>
    /// Identifies a complete change to the player's Experimental Doubles roster.
    /// </summary>
    public const string PlayerRosterChanged = "player_roster_changed";

    /// <summary>
    /// Gets the player battle-target navigation event.
    /// </summary>
    public const string PlayerTargetChanged = "player_target_changed";

    /// <summary>
    /// Gets the initial enemy send-out event.
    /// </summary>
    public const string EnemySentOut = "enemy_sent_out";

    /// <summary>
    /// Gets the enemy-state update event.
    /// </summary>
    public const string EnemyStateChanged = "enemy_state_changed";

    /// <summary>
    /// Gets the event for an opponent leaving its battlefield position.
    /// </summary>
    public const string EnemyLeftField = "enemy_left_field";

    /// <summary>
    /// Gets the observed enemy-move event.
    /// </summary>
    public const string EnemyMoveUsed = "enemy_move_used";

    /// <summary>
    /// Gets the revealed enemy-ability event.
    /// </summary>
    public const string EnemyAbilityRevealed = "enemy_ability_revealed";
}
