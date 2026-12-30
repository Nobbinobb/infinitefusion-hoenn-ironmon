namespace Ironmon.Tracker.Tests.Connection;

/// <summary>
/// Verifies focused inbound game-state and event processing.
/// </summary>
public sealed class TrackerGameEventProcessorTests
{
    private const string _preparedRunId = "prepared-run";
    private const string _testGenerationProfileId = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string _startupIdentity = "startup-processor";
    private const string _startupPhase = "loading_save";
    private const string _initialCatches = "before-catch";
    private const string _updatedCatches = "after-catch";

    /// <summary>
    /// Initializes inbound game event processor tests.
    /// </summary>
    public TrackerGameEventProcessorTests()
    {
    }

    /// <summary>
    /// Verifies the roster survives other battle events, drops retired members, and clears on recovery into Singles.
    /// </summary>
    [Fact]
    public void DoublesRosterRemainsAtomicAcrossBattleEventsAndLegacyRecovery()
    {
        PlayerPokemonSnapshot Member(string id, int? position) => new()
        {
            PokemonId = id, MemberId = id, Position = position, SpeciesId = id, SpeciesName = id,
            Nickname = id, Gender = "male", Ability = "Static", Status = "NONE", Healing = new()
        };
        PlayerPokemonSnapshot first = Member("first", 0);
        PlayerPokemonSnapshot second = Member("second", 2);
        PlayerRosterSnapshot roster = new() { Members = [first, second], ActorId = second.MemberId, CommandId = "3" };
        GameCurrentStatePayload recovery = new(true, "doubles", "battle", 8) { Roster = roster };
        TrackerRunState state = new();
        state.Recover(TrackerJson.DeserializePayload<GameCurrentStatePayload>(TrackerJson.SerializePayload(recovery)));
        Assert.Equal(["first", "second"], state.Snapshot.Roster!.Members.Select(member => member.MemberId));
        state.StartBattle(new BattleSnapshot { BattleId = "battle" });
        state.OpenPlayerMoveMenu(new PlayerMoveMenuOpenedPayload { PokemonId = "second" });
        state.UpdatePlayerTarget(new PlayerTargetChangedPayload { Position = 2 });
        Assert.Equal("second", state.Snapshot.MoveMenuPokemonId);
        Assert.Equal(2, state.Snapshot.Battle!.SelectedTargetPosition);
        Assert.Equal("3", state.Snapshot.Roster.CommandId);
        state.UpdateRoster(new PlayerRosterSnapshot { Members = [first, Member("new", null)] });
        Assert.DoesNotContain(state.Snapshot.Roster.Members, member => member.MemberId == "second");
        state.Recover(new GameCurrentStatePayload(true, "singles", null, 1, player: first));
        Assert.Null(state.Snapshot.Roster);
        Assert.Same(first, state.Snapshot.Player);
    }

    /// <summary>
    /// Verifies triples, replacements and empty field positions keep their native identifiers in screen order.
    /// </summary>
    [Fact]
    public void EnemyChangesKeepNativePositionsInFieldOrder()
    {
        EnemyPokemonSnapshot Enemy(string id, int position) => new() { EnemyId = id, SpeciesName = id, SpeciesId = id, Position = position };
        TrackerRunState state = new();
        EnemyPokemonSnapshot right = Enemy("right", 1);
        EnemyPokemonSnapshot center = Enemy("center", 3);
        EnemyPokemonSnapshot left = Enemy("left", 5);
        state.Recover(new GameCurrentStatePayload(true, _preparedRunId, _startupIdentity, 1, battle: new() { BattleId = _startupIdentity }, enemies: [center, left, right]));
        Assert.Equal([left, center, right], state.Snapshot.Enemies);
        state.RemoveEnemy(new() { EnemyId = center.EnemyId, Position = center.Position });
        Assert.Equal([left, right], state.Snapshot.Enemies);
        state.UpdatePlayerTarget(new() { Position = right.Position });
        Assert.Equal(right.Position, state.Snapshot.Battle!.SelectedTargetPosition);
        EnemyPokemonSnapshot replacement = Enemy("replacement", 3);
        state.UpdateEnemy(replacement, true);
        Assert.Equal([left, replacement, right], state.Snapshot.Enemies);
        state.RemoveEnemy(new() { EnemyId = center.EnemyId, Position = center.Position });
        Assert.Equal([left, replacement, right], state.Snapshot.Enemies);
    }

    /// <summary>
    /// Discards an incomplete legacy receipt before deserialization while keeping a different active run selectable.
    /// </summary>
    /// <param name="legacyRun">The identifier in the legacy receipt.</param>
    /// <param name="keepActive">Whether the active current-format run survives recovery.</param>
    [Theory]
    [InlineData("different", true)]
    [InlineData("current", false)]
    public void OldFlatReceiptDoesNotBlockReconnect(string legacyRun, bool keepActive)
    {
        JsonElement payload = JsonSerializer.SerializeToElement(new { ironmon_active = true, run_id = "current", sequence = 5, completed_run = new { run_id = legacyRun, schema_version = 1, player_fusion_generator_version = 2 } });
        GameCurrentStatePayload result = TrackerGameEventProcessor.ReadSnapshot(payload);
        Assert.Equal(keepActive, result.IronmonActive);
        Assert.Null(result.CompletedRun);
    }

    /// <summary>
    /// Verifies recovery and live events update their owning stores without socket lifecycle involvement.
    /// </summary>
    [Fact]
    public async Task ProcessorRecoversAndRoutesLiveState()
    {
        string root = Path.Combine(Path.GetTempPath(), "IronmonTrackerTests", Guid.NewGuid().ToString("N"));
        try
        {
            TrackerKnowledgeOptions storage = new(root);
            TrackerDiagnosticsStore diagnostics = new();
            TrackerConnectionState connectionState = new(storage);
            TrackerRunState runState = new();
            TrackerKnowledgeStore knowledge = new(storage);
            AreaDiscoveryStore areaDiscoveries = new(storage);
            CompletedRunArchive completedRuns = new(storage);
            TrackerConnectionOptions options = new(0, "0.7.8", false, TimeSpan.FromSeconds(2));
            using TrackerRequestSession requestSession = new(diagnostics);
            TrackerRequestClient requestClient = new(requestSession, options, connectionState, areaDiscoveries);
            TrackerGameEventProcessor processor = new(connectionState, runState, knowledge, areaDiscoveries, completedRuns, requestSession, requestClient);
            GameHandshakePayload game = new("6.8.0", "0.7.8", true, false, TrackerTestPaths.GameRoot, "run-1", "battle-1") { NicknameProtocolVersion = 1 };
            knowledge.SelectRun(game.RunId);
            TrackerConnectionSnapshot beforeStartup = connectionState.Snapshot;
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(ControlProtocol.NicknameEvent, 0, new { context = 17 }), game, CancellationToken.None);
            Assert.Equal(17, requestClient.NicknameControlContext);
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(ControlProtocol.NicknameEvent, 0, new { context = -1 }), game, CancellationToken.None);
            Assert.Equal(17, requestClient.NicknameControlContext);
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(ControlProtocol.NicknameEvent, 0, new { context = 0 }), game, CancellationToken.None);
            Assert.Equal(0, requestClient.NicknameControlContext);
            Assert.Same(beforeStartup, connectionState.Snapshot);

            const string file = "File A";
            const string revision = "saved-revision";
            GameSaveSlotPayload preview = new() { Slot = file, Revision = revision, Occupied = true, Manual = true, Ironmon = true, Loadable = true };
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.SavePreview, 0, preview), game, CancellationToken.None);
            Assert.Same(beforeStartup, connectionState.Snapshot);
            Assert.Equal(revision, Assert.Single(new TrackerConnectionState(storage).SavePreviews.Read(game.GameRoot)).Revision);

            StartupPreparationProgressPayload startup = new() { PreparationId = _startupIdentity, Status = StartupPreparationProgressPayload.RunningStatus, Phase = _startupPhase };
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.StartupPreparationProgress, 0, startup, string.Empty), game, CancellationToken.None);
            TrackerStartupPreparationSnapshot loading = connectionState.StartupPreparation.Snapshot;
            Assert.Equal(TrackerStartupPreparationStatus.Running, loading.Status);
            Assert.Same(beforeStartup, connectionState.Snapshot);
            Assert.Equal(game.RunId, knowledge.RunId);
            ObservedMoveSnapshot move = new()
            {
                Id = "ABSORB",
                Name = "Absorb",
                Source = "unknown",
                Origin = "enemy_use",
                Type = "GRASS",
                Power = 20,
                Accuracy = 100,
                TotalPp = 25,
                PpAfterUse = 24
            };

            EnemyPokemonSnapshot enemy = new()
            {
                EnemyId = "enemy-1",
                Position = 1,
                SpeciesId = "BELLOSSOM:0",
                SpeciesName = "Bellossom",
                Level = 12,
                LastMove = move
            };

            GameCurrentStatePayload recovered = new(true, "run-1", "battle-1", 4, new BattleSnapshot { BattleId = "battle-1" }, enemies: [enemy])
            {
                Roster = new PlayerRosterSnapshot { CatchPartnerRevision = _initialCatches }
            };
            requestClient.ObtainabilityProgress.Begin("previous-run", TrackerObtainabilityProgressScope.ActiveRun);
            processor.RecoverCurrentState(game, recovered);

            Assert.Same(loading, connectionState.StartupPreparation.Snapshot);

            Assert.Same(recovered, connectionState.Snapshot.CurrentState);
            Assert.Same(TrackerObtainabilityProgressSnapshot.Idle, requestClient.ObtainabilityProgress.Snapshot);
            Assert.Same(enemy, Assert.Single(runState.Snapshot.Enemies));
            Assert.Equal(12, knowledge.GetHighestLevel("BELLOSSOM:0"));
            Assert.Equal("ABSORB", Assert.Single(knowledge.GetDisplayedMoves("BELLOSSOM:0", 12)).Id);
            Assert.Equal(_initialCatches, knowledge.CatchPartnerRevision);
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.PlayerRosterChanged, 5,
                new PlayerRosterSnapshot { CatchPartnerRevision = _updatedCatches }, recovered.RunId), game, CancellationToken.None);
            Assert.Equal(_updatedCatches, knowledge.CatchPartnerRevision);

            requestClient.ObtainabilityProgress.Begin(recovered.RunId, TrackerObtainabilityProgressScope.ActiveRun);
            requestClient.ObtainabilityProgress.Report(recovered.RunId, TrackerObtainabilityProgressScope.ActiveRun, new PokemonObtainabilityResponsePayload { BackgroundComplete = true });
            processor.RecoverCurrentState(game, recovered);
            Assert.Equal(_initialCatches, knowledge.CatchPartnerRevision);
            Assert.Equal(TrackerObtainabilityProgressStatus.Complete, requestClient.ObtainabilityProgress.GetActiveRunSnapshot(recovered.RunId).Status);
            processor.RecoverCurrentState(game, new GameCurrentStatePayload(true, _preparedRunId, null, 4));
            Assert.Null(knowledge.CatchPartnerRevision);
            Assert.Same(TrackerObtainabilityProgressSnapshot.Idle, requestClient.ObtainabilityProgress.GetActiveRunSnapshot(_preparedRunId));
            Assert.Same(TrackerObtainabilityProgressSnapshot.Idle, requestClient.ObtainabilityProgress.GetActiveRunSnapshot(recovered.RunId));
            processor.RecoverCurrentState(game, recovered);

            FusionAssignmentRecipePayload assignmentRecipe = new()
            {
                SourceFingerprint = string.Empty,
                TaxonomyFingerprint = string.Empty,
                MethodFingerprint = string.Empty,
                BaseStatSourceFingerprint = string.Empty,
                TargetPoolFingerprint = string.Empty
            };
            GameCurrentStatePayload prematureAssignments = new(true, game.RunId, null, 4, fusionAssignments: assignmentRecipe);
            GameCurrentStatePayload readyAssignments = new(true, game.RunId, null, 4, fusionAssignments: assignmentRecipe, activeRunPreparationReady: true);
            Assert.False(TrackerRequestClient.IsActiveFusionAssignmentPreparationEligible(prematureAssignments));
            Assert.True(TrackerRequestClient.IsActiveFusionAssignmentPreparationEligible(readyAssignments));

            SeededRunImportStatusPayload? publishedStatus = null;
            requestClient.SeededRunImportStatusChanged += status => publishedStatus = status;
            SeededRunImportStatusPayload status = new() { TokenId = "token-1", Status = SeededRunImportStatus.Queued, Message = "Queued" };
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.SeededRunImportStatus, 5, status, "run-1"), game, CancellationToken.None);
            Assert.Equal(status.TokenId, publishedStatus?.TokenId);

            bool[] badges = [true, false, true, false, false, false, false, false];
            GameCurrentStatePayload badgeUpdate = new(true, game.RunId, null, 5, badges: badges);
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.BadgesChanged, 5, badgeUpdate, game.RunId), game, CancellationToken.None);
            Assert.Equal(badges, connectionState.Snapshot.CurrentState?.Badges);
            Assert.Same(enemy, Assert.Single(runState.Snapshot.Enemies));
            GameCurrentStatePayload staleBadges = new(true, _preparedRunId, null, 5, badges: []);
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.BadgesChanged, 5, staleBadges, _preparedRunId), game, CancellationToken.None);
            Assert.Equal(badges, connectionState.Snapshot.CurrentState?.Badges);

            int completedRunSelections = 0;
            completedRuns.SelectionRequested += (_, _) => completedRunSelections++;
            CompletedRunRecipePayload legacyRecipe = CreateCompletedRecipe("old-run", 1);
            GameCurrentStatePayload compatibleState = new(true, "run-1", null, 5, completedRun: legacyRecipe, badges: badges);
            processor.RecoverCurrentState(game, compatibleState);
            Assert.Null(connectionState.Snapshot.CurrentState!.CompletedRun);
            Assert.Equal("run-1", connectionState.Snapshot.CurrentState.RunId);
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.RunCompleted, 5, new RunCompletedEventPayload { Recipe = legacyRecipe }, "old-run"), game, CancellationToken.None);
            Assert.DoesNotContain(completedRuns.Recipes, recipe => recipe.RunId == legacyRecipe.RunId);

            CompletedRunRecipePayload completedRecipe = CreateCompletedRecipe("run-1");
            RunCompletedEventPayload completion = new() { Recipe = completedRecipe, RequestArchiveSelection = false };
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.RunCompleted, 6, completion, "run-1"), game, CancellationToken.None);
            Assert.Equal("run-1", Assert.Single(completedRuns.Recipes).RunId);
            Assert.Equal(0, completedRunSelections);
            Assert.Equal(completedRecipe.Statistics?.SaveSlot, connectionState.Snapshot.CurrentState?.AttemptStatistics?.SaveSlot);
            Assert.Equal(1, connectionState.Snapshot.CurrentState?.AttemptStatistics?.AttemptsLost);
            Assert.Equal(badges, connectionState.Snapshot.CurrentState?.Badges);

            GameCurrentStatePayload preparationReady = new(true, "run-1", null, 7, activeRunPreparationReady: true);
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.ActiveRunPreparationReady, 7, preparationReady, "run-1"), game, CancellationToken.None);
            Assert.True(connectionState.Snapshot.CurrentState?.ActiveRunPreparationReady);
            Assert.Same(loading, connectionState.StartupPreparation.Snapshot);

            EnemyAbilityRevealedPayload ability = new()
            {
                EnemyId = "enemy-1",
                SpeciesId = "BELLOSSOM:0",
                Ability = new AbilitySnapshot { Id = "CHLOROPHYLL", Name = "Chlorophyll", Description = "Boosts Speed in sunshine." }
            };
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.EnemyAbilityRevealed, 7, ability, "run-1"), game, CancellationToken.None);
            Assert.Equal("CHLOROPHYLL", Assert.Single(knowledge.GetAbilities("BELLOSSOM:0")).Id);

            BattleSnapshot activeBattle = new() { BattleId = "battle-1", TrainerParties = [[TrainerPartyCondition.Healthy], [TrainerPartyCondition.Damaged]] };
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.BattleStarted, 8, activeBattle, "run-1", "battle-1"), game, CancellationToken.None);

            PlayerMoveMenuOpenedPayload moveMenu = new() { PokemonId = "player-1" };
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.PlayerMoveMenuOpened, 9, moveMenu, "run-1", "battle-1"), game, CancellationToken.None);
            Assert.Equal("player-1", runState.Snapshot.MoveMenuPokemonId);

            PlayerTargetChangedPayload target = new() { Position = 3 };
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.PlayerTargetChanged, 10, target, "run-1", "battle-1"), game, CancellationToken.None);
            Assert.Equal(3, runState.Snapshot.Battle?.SelectedTargetPosition);
            Assert.Equal(TrainerPartyCondition.Damaged, Assert.Single(runState.Snapshot.Battle!.TrainerParties![1]));

            BattleSnapshot updatedParty = new() { BattleId = activeBattle.BattleId, SelectedTargetPosition = 3, TrainerParties = [[TrainerPartyCondition.Damaged], [TrainerPartyCondition.Defeated]] };
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.TrainerPartiesChanged, 10, updatedParty, game.RunId, activeBattle.BattleId), game, CancellationToken.None);
            Assert.Equal(TrainerPartyCondition.Defeated, Assert.Single(runState.Snapshot.Battle!.TrainerParties![1]));
            Assert.Equal(moveMenu.PokemonId, runState.Snapshot.MoveMenuPokemonId);

            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.PlayerTargetChanged, 11, new PlayerTargetChangedPayload(), "run-1", "battle-1"), game, CancellationToken.None);
            Assert.Null(runState.Snapshot.Battle?.SelectedTargetPosition);

            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.EnemyStateChanged, 12, enemy, "run-1", "battle-1"), game, CancellationToken.None);
            Assert.Equal("player-1", runState.Snapshot.MoveMenuPokemonId);
            EnemyPokemonSnapshot replacement = new()
            {
                EnemyId = "enemy-2",
                Position = 1,
                SpeciesId = "VILEPLUME:0",
                SpeciesName = "Vileplume",
                Level = 14
            };

            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.EnemySentOut, 13, replacement, "run-1", "battle-1"), game, CancellationToken.None);
            Assert.Null(runState.Snapshot.MoveMenuPokemonId);
            Assert.Equal("enemy-2", Assert.Single(runState.Snapshot.Enemies).EnemyId);

            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.PlayerMoveMenuOpened, 14, moveMenu, "run-1", "battle-1"), game, CancellationToken.None);
            Assert.Equal("player-1", runState.Snapshot.MoveMenuPokemonId);
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.EnemyLeftField, 15, new EnemyLeftFieldPayload { EnemyId = enemy.EnemyId, Position = 1 }, "run-1", "battle-1"), game, CancellationToken.None);
            Assert.Equal(replacement.EnemyId, Assert.Single(runState.Snapshot.Enemies).EnemyId);
            await processor.ProcessAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.EnemyLeftField, 16, new EnemyLeftFieldPayload { EnemyId = replacement.EnemyId, Position = 1 }, "run-1", "battle-1"), game, CancellationToken.None);
            Assert.Empty(runState.Snapshot.Enemies);

            Dictionary<string, object?> requestPayload = [];
            TrackerMessage request = TrackerMessageFactory.CreateRequest("request-1", TrackerCommands.CurrentState, requestPayload, "run-1");
            await Assert.ThrowsAsync<ArgumentException>(() => processor.ProcessAsync(request, game, CancellationToken.None));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    /// <summary>
    /// Creates a minimal valid completed-run recipe for event routing.
    /// </summary>
    /// <param name="runId">The completed run identifier.</param>
    /// <param name="schemaVersion">The archived recipe format to emit.</param>
    /// <returns>The completed-run recipe.</returns>
    private static CompletedRunRecipePayload CreateCompletedRecipe(string runId, int schemaVersion = CompletedRunRecipePayload.CurrentSchemaVersion) => new()
    {
        SchemaVersion = schemaVersion,
        RunId = runId,
        Seed = 123,
        Result = "lost",
        GenerationProfileId = _testGenerationProfileId,
        GameVersion = "6.8.0",
        IronmonVersion = "0.7.8",
        Configuration = new RunConfigurationPayload { SchemaVersion = 1, WildPolicy = "mixed", TrainerPolicy = "mixed", UnfusionSetting = "random_component" },
        SpeciesGenerator = new SpeciesGeneratorRecipePayload { Version = 1, PoolFingerprint = "species" },
        AbilityGenerator = new AbilityGeneratorRecipePayload { Version = 1, PoolSize = 100, PoolFingerprint = "abilities" },
        BaseStatGenerator = new BaseStatGeneratorRecipePayload { Version = 1, SourceFingerprint = "base-stats" },
        PlayerFusionGenerator = new PlayerFusionGeneratorRecipePayload { Version = 3, PoolSize = 100, PoolFingerprint = "fusions" },
        ItemGenerator = new ItemGeneratorRecipePayload
        {
            Version = 1,
            RulesVersion = 1,
            GroundPoolSize = 600,
            GroundTotalWeight = 600,
            GroundPoolFingerprint = "ground-items",
            TmPoolSize = 124,
            TmPoolFingerprint = "tm-items",
            ResultBans = ["DNASPLICERS"],
            ResultBanFingerprint = "item-bans",
            ShopPolicyVersion = 1
        },
        Statistics = new RunStatisticsPayload
        {
            SchemaVersion = 1,
            AttemptNumber = 1,
            SaveSlot = "File A",
            Result = "lost",
            AttemptsStarted = 1,
            AttemptsLost = 1
        }
    };
}
