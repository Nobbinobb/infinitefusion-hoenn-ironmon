using Ironmon.Tracker.Connection.Presentation;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ironmon.Tracker.Connection.Transport;

/// <summary>
/// Applies inbound game events and recovered state to tracker-owned stores.
/// </summary>
/// <remarks>
/// Marked stateless move displays and numeric defense profiles are completed before snapshots reach live state or remembered knowledge.
/// Explicit native presentations remain authoritative. Unsupported deferrals resolve to unknown move displays or unavailable numeric defense advice.
/// </remarks>
internal sealed class TrackerGameEventProcessor
{
    private const string _completedRunProperty = "completed_run";
    private const string _recipeProperty = "recipe";
    private const string _runIdProperty = "run_id";
    private const string _sequenceProperty = "sequence";
    private readonly AreaDiscoveryStore _areaDiscoveries;
    private readonly CompletedRunArchive _completedRuns;
    private readonly TrackerKnowledgeStore _knowledge;
    private readonly TrackerRequestClient _requestClient;
    private readonly TrackerRequestSession _requestSession;
    private readonly TrackerRunState _runState;
    private readonly TrackerConnectionState _state;

    /// <summary>
    /// Initializes the inbound game event processor.
    /// </summary>
    /// <param name="state">The shared connection state.</param>
    /// <param name="runState">The shared live run state.</param>
    /// <param name="knowledge">The tracker-owned discovery and annotation store.</param>
    /// <param name="areaDiscoveries">The tracker-owned area discovery store.</param>
    /// <param name="completedRuns">The tracker-owned completed-run recipe archive.</param>
    /// <param name="requestSession">The active protocol request session.</param>
    /// <param name="requestClient">The public request client receiving game-owned transitions.</param>
    /// <exception cref="ArgumentNullException">Thrown when any dependency is <see langword="null"/>.</exception>
    internal TrackerGameEventProcessor(TrackerConnectionState state, TrackerRunState runState, TrackerKnowledgeStore knowledge, AreaDiscoveryStore areaDiscoveries, CompletedRunArchive completedRuns, TrackerRequestSession requestSession, TrackerRequestClient requestClient)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(runState);
        ArgumentNullException.ThrowIfNull(knowledge);
        ArgumentNullException.ThrowIfNull(areaDiscoveries);
        ArgumentNullException.ThrowIfNull(completedRuns);
        ArgumentNullException.ThrowIfNull(requestSession);
        ArgumentNullException.ThrowIfNull(requestClient);
        _state = state;
        _runState = runState;
        _knowledge = knowledge;
        _areaDiscoveries = areaDiscoveries;
        _completedRuns = completedRuns;
        _requestSession = requestSession;
        _requestClient = requestClient;
    }

    /// <summary>
    /// Selects tracker-owned knowledge for the run declared by a completed handshake.
    /// </summary>
    /// <param name="runId">The connected run identifier, or null outside a run.</param>
    internal void SelectRun(string? runId)
        => _knowledge.SelectRun(runId);

    /// <summary>
    /// Completes deferred displays and applies a current-state snapshot recovered after connection or run start.
    /// </summary>
    /// <param name="game">The connected game handshake.</param>
    /// <param name="state">The authoritative current state.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="game"/> or <paramref name="state"/> is <see langword="null"/>.</exception>
    internal void RecoverCurrentState(GameHandshakePayload game, GameCurrentStatePayload state)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(state);
        state = SupportedSnapshot(state);

        CompleteMovePresentations(state, game.SimpleMovePowerCatalogueFingerprint);
        CompleteDefensePresentations(state, game.DefenseDamageProfileVersion);
        if (!state.IronmonActive || !string.Equals(_state.Snapshot.CurrentState?.RunId, state.RunId, StringComparison.Ordinal))
            _requestClient.ObtainabilityProgress.Reset();

        _requestClient.PrepareActiveFusionAssignments(state);
        _knowledge.SelectRun(state.RunId);
        _knowledge.ObserveCatchPartnerRevision(state.Roster?.CatchPartnerRevision);
        if (state.Battle is not null)
        {
            _knowledge.StartBattle(state.Battle.BattleId);
        }
        else
        {
            _knowledge.EndBattle();
        }

        _state.Publish(TrackerConnectionStatus.Connected, game, state);
        _runState.Recover(state);
        ObserveRecoveredKnowledge(state);
        ObserveCompletedRun(state);
    }

    /// <summary>
    /// Applies one inbound game event in protocol order.
    /// </summary>
    /// <param name="message">The inbound event message.</param>
    /// <param name="game">The connected game handshake.</param>
    /// <param name="cancellationToken">The token that cancels an acknowledgment write.</param>
    /// <returns>A task that completes after the event is applied and any required acknowledgment is written.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="message"/> or <paramref name="game"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when the message is not an event.</exception>
    internal async Task ProcessAsync(TrackerMessage message, GameHandshakePayload game, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(game);
        if (message.Type != TrackerMessageType.Event)
            throw new ArgumentException("The game event processor requires an event message.", nameof(message));

        if (message.Event == ControlProtocol.NicknameEvent)
        {
            if (game.NicknameProtocolVersion == 1 && message.Payload.ValueKind == JsonValueKind.Object
                && message.Payload.TryGetProperty(ControlProtocol.ContextProperty, out JsonElement context)
                && context.ValueKind == JsonValueKind.Number && context.TryGetInt32(out int id) && id >= 0)
            {
                _requestClient.NicknameControlContext = id;
            }

            return;
        }

        if (message.Event == TrackerEvents.SavePreview)
        {
            _state.SavePreviews.Update(game.GameRoot, TrackerJson.DeserializePayload<GameSaveSlotPayload>(message.Payload));
            return;
        }

        if (message.Event == TrackerEvents.StartupPreparationProgress)
        {
            _state.StartupPreparation.Observe(TrackerJson.DeserializePayload<StartupPreparationProgressPayload>(message.Payload));
            return;
        }

        if (message.Event == Ironmon.Tracker.Protocol.Wardrobe.WardrobeProtocol.StateEvent)
        {
            _requestClient.Wardrobe.Observe(TrackerJson.DeserializePayload<Ironmon.Tracker.Protocol.Wardrobe.WardrobeSnapshotPayload>(message.Payload), game);
            return;
        }

        if (message.Event is TrackerEvents.RivalFusionPrepare or TrackerEvents.RivalFusionRequested)
        {
            _requestClient.HandleRivalFusion(message, game, cancellationToken);
            return;
        }

        if (message.Event is TrackerEvents.RunStarted or TrackerEvents.ActiveRunPreparationReady)
        {
            RecoverCurrentState(game, ReadSnapshot(message.Payload));
            return;
        }

        if (message.Event is TrackerEvents.EncounterModeChanged or TrackerEvents.BadgesChanged)
        {
            GameCurrentStatePayload state = SupportedSnapshot(ReadSnapshot(message.Payload));
            CompleteMovePresentations(state, game.SimpleMovePowerCatalogueFingerprint);
            CompleteDefensePresentations(state, game.DefenseDamageProfileVersion);
            if (state.RunId == _state.Snapshot.CurrentState?.RunId)
                _state.Publish(TrackerConnectionStatus.Connected, game, state);

            return;
        }

        if (message.Event == TrackerEvents.AdaptiveMachineSetsChanged)
        {
            if (message.RunId is not null && _state.Snapshot.CurrentState?.RunId == message.RunId)
                _runState.UpdateAdaptiveMachineSets(TrackerJson.DeserializePayload<AdaptiveMachineSetsSnapshot>(message.Payload));

            return;
        }

        if (message.Event == TrackerEvents.RunCompleted)
        {
            if (message.Payload.TryGetProperty(_recipeProperty, out JsonElement receipt) && !CompletedRunRecipePayload.HasCurrentFormat(receipt))
                return;

            RunCompletedEventPayload completion = TrackerJson.DeserializePayload<RunCompletedEventPayload>(message.Payload);
            _completedRuns.Store(completion.Recipe, completion.RequestArchiveSelection);
            PublishCompletedRunState(message, game, completion.Recipe);
            return;
        }

        if(message.Event == TrackerEvents.AreaDiscovery)
        {
            await PersistAndAcknowledgeAreaDiscoveryAsync(message, cancellationToken).ConfigureAwait(false);
            return;
        }

        ApplyLiveEvent(message, game.SimpleMovePowerCatalogueFingerprint, game.DefenseDamageProfileVersion);
    }

    /// <summary>
    /// Ignores pre-cut embedded recipes before deserializing their obsolete payload layout.
    /// </summary>
    /// <param name="payload">The incoming current-state JSON.</param>
    /// <returns>The current-format game state, with any legacy receipt removed.</returns>
    internal static GameCurrentStatePayload ReadSnapshot(JsonElement payload)
    {
        if (!payload.TryGetProperty(_completedRunProperty, out JsonElement receipt) || receipt.ValueKind != JsonValueKind.Object || CompletedRunRecipePayload.HasCurrentFormat(receipt))
            return TrackerJson.DeserializePayload<GameCurrentStatePayload>(payload);

        if (receipt.TryGetProperty(_runIdProperty, out JsonElement previous) && previous.ValueKind == JsonValueKind.String && payload.TryGetProperty(_runIdProperty, out JsonElement active) && active.ValueKind == JsonValueKind.String && previous.GetString() == active.GetString())
            return new(false, null, null, payload.GetProperty(_sequenceProperty).GetInt64());

        JsonObject compatible = JsonNode.Parse(payload.GetRawText())!.AsObject();
        compatible.Remove(_completedRunProperty);
        return TrackerJson.DeserializePayload<GameCurrentStatePayload>(JsonSerializer.SerializeToElement(compatible));
    }

    /// <summary>
    /// Removes a legacy last-completion receipt before resolving history, preparing lookups, or publishing live state.
    /// </summary>
    /// <param name="state">The snapshot supplied by the connected game.</param>
    /// <returns>The compatible snapshot, including the active run when only its last-completed receipt predates the cutoff.</returns>
    private static GameCurrentStatePayload SupportedSnapshot(GameCurrentStatePayload state)
    {
        if (state.FusionAssignments is { PlayerFusionGeneratorVersion: > 0 and < PlayerFusionGeneratorRecipePayload.MaterialRecipeVersion })
            return new(false, null, null, state.Sequence);

        if (state.CompletedRun is not { } completed || CompletedRunRecipeValidator.IsSupported(completed))
            return state;

        if (completed.RunId == state.RunId)
            return new(false, null, null, state.Sequence);

        return new GameCurrentStatePayload(state.IronmonActive, state.RunId, state.BattleId, state.Sequence, state.Battle, state.Player, state.Enemies, state.StarterSelection, state.AttemptStatistics, null, state.TypeCoverage, state.FusionAssignments, state.ActiveRunPreparationReady, state.OverworldEncounters, state.Badges) { Roster = state.Roster, AdaptiveMachineSets = state.AdaptiveMachineSets };
    }

    /// <summary>
    /// Publishes final attempt totals immediately when the connected run completes.
    /// </summary>
    /// <param name="message">The completion event envelope.</param>
    /// <param name="game">The connected game handshake.</param>
    /// <param name="recipe">The completed run recipe.</param>
    private void PublishCompletedRunState(TrackerMessage message, GameHandshakePayload game, CompletedRunRecipePayload recipe)
    {
        GameCurrentStatePayload? current = _state.Snapshot.CurrentState;
        if (current is null || !string.Equals(current.RunId, recipe.RunId, StringComparison.Ordinal))
            return;

        RunStatisticsPayload? statistics = recipe.Statistics ?? current.AttemptStatistics;
        GameCurrentStatePayload completed = new(current.IronmonActive, current.RunId, current.BattleId, message.Sequence ?? current.Sequence, current.Battle, current.Player, current.Enemies, current.StarterSelection, statistics, recipe, current.TypeCoverage, current.FusionAssignments, current.ActiveRunPreparationReady, current.OverworldEncounters, current.Badges) { Roster = _runState.Snapshot.Roster, AdaptiveMachineSets = _runState.Snapshot.AdaptiveMachineSets };
        _state.Publish(TrackerConnectionStatus.Connected, game, completed);
    }

    /// <summary>
    /// Records one idempotent area discovery and acknowledges it only when persistence succeeds.
    /// </summary>
    /// <param name="message">The received discovery event.</param>
    /// <param name="cancellationToken">The token that stops the acknowledgment write.</param>
    /// <returns>A task that completes after a persisted package is acknowledged, or immediately when the package cannot be persisted.</returns>
    /// <exception cref="TrackerProtocolException">Thrown when the event has no run identifier or contains an invalid discovery package.</exception>
    private async Task PersistAndAcknowledgeAreaDiscoveryAsync(TrackerMessage message, CancellationToken cancellationToken)
    {
        string runId = message.RunId ?? throw new TrackerProtocolException("An area discovery requires a run identifier.");
        AreaDiscoveryPackagePayload package = TrackerJson.DeserializePayload<AreaDiscoveryPackagePayload>(message.Payload);
        bool persisted;
        try
        {
            persisted = _areaDiscoveries.RecordPackage(runId, package);
        }
        catch (ArgumentException exception)
        {
            throw new TrackerProtocolException("The area discovery package is invalid.", exception);
        }

        if (!persisted)
            return;

        AreaDiscoveryAcknowledgmentPayload acknowledgment = new() { PackageId = package.PackageId };
        await _requestSession.SendEventAsync(TrackerEvents.AreaDiscoveryAcknowledged, acknowledgment, runId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Selects the event's run and applies a supported live event to the relevant tracker-owned store.
    /// </summary>
    /// <remarks>
    /// Unsupported event names produce no additional state transition.
    /// </remarks>
    /// <param name="message">The validated game event.</param>
    /// <param name="catalogueFingerprint">The connected game's catalogue identity.</param>
    /// <param name="defenseVersion">The connected game's offered numeric defense-profile facts version.</param>
    private void ApplyLiveEvent(TrackerMessage message, string? catalogueFingerprint, int defenseVersion)
    {
        _knowledge.SelectRun(message.RunId);
        Action apply = message.Event switch
        {
            TrackerEvents.BattleStarted => () => ApplyBattleStarted(message),
            TrackerEvents.TrainerPartiesChanged => () => _runState.UpdateTrainerParties(TrackerJson.DeserializePayload<BattleSnapshot>(message.Payload)),
            TrackerEvents.BattleEnded => ApplyBattleEnded,
            TrackerEvents.StarterSelectionChanged => () => _runState.UpdateStarterSelection(TrackerJson.DeserializePayload<StarterSelectionSnapshot>(message.Payload)),
            TrackerEvents.SeededRunImportStatus => () => _requestClient.PublishSeededRunImportStatus(TrackerJson.DeserializePayload<SeededRunImportStatusPayload>(message.Payload)),
            TrackerEvents.PlayerSentOut or TrackerEvents.PlayerStateChanged => () => ApplyPlayerUpdate(message, catalogueFingerprint, defenseVersion),
            TrackerEvents.PlayerRosterChanged => () => ApplyRosterUpdate(message, catalogueFingerprint, defenseVersion),
            TrackerEvents.PlayerMoveMenuOpened => () => _runState.OpenPlayerMoveMenu(TrackerJson.DeserializePayload<PlayerMoveMenuOpenedPayload>(message.Payload)),
            TrackerEvents.PlayerTargetChanged => () => _runState.UpdatePlayerTarget(TrackerJson.DeserializePayload<PlayerTargetChangedPayload>(message.Payload)),
            TrackerEvents.EnemySentOut => () => ApplyEnemyUpdate(message, true, catalogueFingerprint, defenseVersion),
            TrackerEvents.EnemyLeftField => () => _runState.RemoveEnemy(TrackerJson.DeserializePayload<EnemyLeftFieldPayload>(message.Payload)),
            TrackerEvents.EnemyStateChanged => () => ApplyEnemyUpdate(message, false, catalogueFingerprint, defenseVersion),
            TrackerEvents.EnemyMoveUsed => () => ApplyEnemyMoveUsed(message, catalogueFingerprint),
            TrackerEvents.EnemyAbilityRevealed => () => _knowledge.ObserveEnemyAbility(TrackerJson.DeserializePayload<EnemyAbilityRevealedPayload>(message.Payload)),
            _ => () => { }
        };

        apply();
    }

    /// <summary>
    /// Starts live battle state and a fresh encounter-specific enemy PP scope.
    /// </summary>
    /// <param name="message">The battle-start event.</param>
    private void ApplyBattleStarted(TrackerMessage message)
    {
        BattleSnapshot battle = TrackerJson.DeserializePayload<BattleSnapshot>(message.Payload);
        _runState.StartBattle(battle);
        _knowledge.StartBattle(battle.BattleId);
    }

    /// <summary>
    /// Ends live battle state and releases encounter-specific enemy PP observations.
    /// </summary>
    private void ApplyBattleEnded()
    {
        _runState.EndBattle();
        _knowledge.EndBattle();
    }

    /// <summary>
    /// Completes player move displays and numeric defense profiles before live publication and remembered discoveries.
    /// </summary>
    /// <param name="message">The player update event.</param>
    /// <param name="catalogueFingerprint">The connected game's catalogue identity.</param>
    /// <param name="defenseVersion">The connected game's offered numeric defense-profile facts version.</param>
    private void ApplyPlayerUpdate(TrackerMessage message, string? catalogueFingerprint, int defenseVersion)
    {
        PlayerPokemonSnapshot player = TrackerJson.DeserializePayload<PlayerPokemonSnapshot>(message.Payload);
        TrackerSimpleMovePowerPresentation.CompletePlayer(player, catalogueFingerprint);
        TrackerDefenseDamageProfilePresentation.Complete(player.DefensiveOverview, defenseVersion);
        _runState.UpdatePlayer(player);
        _knowledge.ObservePlayer(player);
    }

    /// <summary>
    /// Completes both members before publishing an atomic roster and remembering their disclosed information.
    /// </summary>
    /// <param name="message">The authoritative roster event.</param>
    /// <param name="catalogueFingerprint">The connected game's move presentation catalogue identity.</param>
    /// <param name="defenseVersion">The negotiated defense profile version.</param>
    private void ApplyRosterUpdate(TrackerMessage message, string? catalogueFingerprint, int defenseVersion)
    {
        PlayerRosterSnapshot roster = TrackerJson.DeserializePayload<PlayerRosterSnapshot>(message.Payload);
        _knowledge.ObserveCatchPartnerRevision(roster.CatchPartnerRevision);
        foreach (PlayerPokemonSnapshot member in roster.Members)
        {
            TrackerSimpleMovePowerPresentation.CompletePlayer(member, catalogueFingerprint);
            TrackerDefenseDamageProfilePresentation.Complete(member.DefensiveOverview, defenseVersion);
            _knowledge.ObservePlayer(member);
        }

        _runState.UpdateRoster(roster);
    }

    /// <summary>
    /// Completes the enemy's observed move and numeric defense profiles before live publication and remembered discoveries.
    /// </summary>
    /// <param name="message">The enemy state event.</param>
    /// <param name="sentOut">Whether the event announces a newly sent-out opponent.</param>
    /// <param name="catalogueFingerprint">The connected game's catalogue identity.</param>
    /// <param name="defenseVersion">The connected game's offered numeric defense-profile facts version.</param>
    private void ApplyEnemyUpdate(TrackerMessage message, bool sentOut, string? catalogueFingerprint, int defenseVersion)
    {
        EnemyPokemonSnapshot enemy = TrackerJson.DeserializePayload<EnemyPokemonSnapshot>(message.Payload);
        TrackerSimpleMovePowerPresentation.CompleteObservation(enemy.LastMove, catalogueFingerprint);
        TrackerDefenseDamageProfilePresentation.Complete(enemy.DefensiveOverview, defenseVersion);
        _runState.UpdateEnemy(enemy, sentOut);
        _knowledge.ObserveEnemy(enemy);
        ObserveEnemyMove(message.BattleId, enemy);
    }

    /// <summary>
    /// Completes an enemy move-use presentation before recording species discoveries and encounter-specific PP.
    /// </summary>
    /// <param name="message">The observed move-use event.</param>
    /// <param name="catalogueFingerprint">The connected game's catalogue identity.</param>
    private void ApplyEnemyMoveUsed(TrackerMessage message, string? catalogueFingerprint)
    {
        EnemyMoveUsedPayload observation = TrackerJson.DeserializePayload<EnemyMoveUsedPayload>(message.Payload);
        TrackerSimpleMovePowerPresentation.CompleteObservation(observation.Move, catalogueFingerprint);
        _knowledge.ObserveEnemyMove(message.BattleId, observation);
    }

    /// <summary>
    /// Completes current, stored, and learned player move displays and each enemy's last observed move in place.
    /// </summary>
    /// <param name="state">The decoded inbound current state.</param>
    /// <param name="catalogueFingerprint">The connected game's catalogue identity.</param>
    private static void CompleteMovePresentations(GameCurrentStatePayload state, string? catalogueFingerprint)
    {
        TrackerSimpleMovePowerPresentation.CompletePlayer(state.Player, catalogueFingerprint);
        foreach (PlayerPokemonSnapshot member in state.Roster?.Members ?? [])
            TrackerSimpleMovePowerPresentation.CompletePlayer(member, catalogueFingerprint);

        foreach (EnemyPokemonSnapshot enemy in state.Enemies)
            TrackerSimpleMovePowerPresentation.CompleteObservation(enemy.LastMove, catalogueFingerprint);
    }

    /// <summary>
    /// Completes player and enemy numeric defense profiles before recovered state is published or remembered.
    /// </summary>
    /// <param name="state">The decoded inbound current state.</param>
    /// <param name="defenseVersion">The connected game's offered numeric defense-profile facts version.</param>
    private static void CompleteDefensePresentations(GameCurrentStatePayload state, int defenseVersion)
    {
        TrackerDefenseDamageProfilePresentation.Complete(state.Player?.DefensiveOverview, defenseVersion);
        foreach (PlayerPokemonSnapshot member in state.Roster?.Members ?? [])
            TrackerDefenseDamageProfilePresentation.Complete(member.DefensiveOverview, defenseVersion);

        foreach (EnemyPokemonSnapshot enemy in state.Enemies)
            TrackerDefenseDamageProfilePresentation.Complete(enemy.DefensiveOverview, defenseVersion);
    }

    /// <summary>
    /// Restores legally observable knowledge included in a complete game-state snapshot.
    /// </summary>
    /// <param name="state">The recovered game state.</param>
    private void ObserveRecoveredKnowledge(GameCurrentStatePayload state)
    {
        if (state.Player is not null)
            _knowledge.ObservePlayer(state.Player);

        foreach (PlayerPokemonSnapshot member in state.Roster?.Members ?? [])
            _knowledge.ObservePlayer(member);

        foreach (EnemyPokemonSnapshot enemy in state.Enemies)
        {
            _knowledge.ObserveEnemy(enemy);
            ObserveEnemyMove(state.BattleId, enemy);
        }
    }

    /// <summary>
    /// Persists the completed-run recipe included in recovered game state.
    /// </summary>
    /// <param name="state">The recovered game state.</param>
    private void ObserveCompletedRun(GameCurrentStatePayload state)
    {
        if (state.CompletedRun is not null)
            _completedRuns.Store(state.CompletedRun);
    }

    /// <summary>
    /// Remembers a move included in an enemy snapshot when one is present.
    /// </summary>
    /// <param name="battleId">The active battle identifier, or <see langword="null"/> outside a battle.</param>
    /// <param name="enemy">The complete legal enemy snapshot.</param>
    private void ObserveEnemyMove(string? battleId, EnemyPokemonSnapshot enemy)
    {
        if (enemy.LastMove is null)
            return;

        EnemyMoveUsedPayload observation = new()
        {
            EnemyId = enemy.EnemyId,
            Position = enemy.Position,
            PartyIndex = enemy.PartyIndex,
            SpeciesId = enemy.SpeciesId,
            EnemyLevel = enemy.Level,
            Move = enemy.LastMove
        };

        _knowledge.ObserveEnemyMove(battleId, observation);
    }
}
