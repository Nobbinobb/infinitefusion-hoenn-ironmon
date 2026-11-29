using Ironmon.Tracker.Collection;
using System.Text.Json.Nodes;

namespace Ironmon.Tracker.Tests.Collection;

/// <summary>
/// Verifies compact archived runner chronology from exact retained collection evidence.
/// </summary>
public sealed partial class CollectionStoreTests
{
    private const string _legacyHistoryFormat = "run_history_format";
    private const string _postCutAttempt = "99999999999999999999999999999999";

    /// <summary>
    /// Preserves observations from an unversioned journal and recognizes a previously imported archive after reopening the store.
    /// </summary>
    /// <returns>The asynchronous collection and archive verification.</returns>
    [Fact]
    public async Task LegacyJournalFactsAndArchiveReceiptsSurviveReopen()
    {
        using TestDirectory directory = new();
        using TestDirectory external = new();
        string archive = Path.Combine(external.Path, _historyFilename);
        JsonObject runner = HistoryPayload(_runnerOne, _historyStarterId, _historyStarterName, 5);
        JsonObject next = runner.DeepClone().AsObject();
        next[_historyLevelProperty] = 9;
        JsonElement victory = JsonSerializer.SerializeToElement(new { result = _alphaWon, completion_kind = _alphaCompletionKind, completion_milestone = _alphaMilestone, completion_trainer_class_ids = new[] { _alphaTrainer } });
        await using (GameplayCollectionStore original = new(directory.Path))
        {
            await original.AcceptBatchAsync(WithoutRunHistoryFormat(Batch(_stream, [
                HistoryOccurrence(runner, 1, _branch),
                HistoryOccurrence(next, 2, _branch),
                Occurrence(_damageEvent, HistoryDamage(40), 3),
                Occurrence(_attemptEndEvent, victory, 4)])));
            Assert.True((await original.ExportHistoryAsync(archive)).EligibleBytes > 0);
        }

        await using (GameplayCollectionStore reopened = new(directory.Path))
        {
            RunPokemonHistoryEntry retained = Assert.Single(await reopened.GetRunPokemonHistoryAsync([_attempt]));
            Assert.Equal(_historyStarterName, retained.Name);
            Assert.Equal(9, retained.HighestLevel);
            Assert.Equal(9, Assert.Single(await reopened.GetOwnedConfigurationsAsync([_attempt])).GetProperty(_historyLevelProperty).GetInt32());
            Assert.Contains(await reopened.GetAchievementsAsync(true), item => item.Id == Guid.Parse(_alphaIdentity));
            Assert.False((await reopened.ImportHistoryAsync(archive)).AlreadyImported);
        }

        await using GameplayCollectionStore afterImport = new(directory.Path);
        Assert.True((await afterImport.ImportHistoryAsync(archive)).AlreadyImported);
    }

    /// <summary>
    /// Replays pending pre-cut observations exactly once and keeps a current attempt's archive notifications and Pokémon separate.
    /// </summary>
    /// <returns>The legacy backlog and current successor delivery verification.</returns>
    [Fact]
    public async Task LegacyJournalRetainsFactsOnRetryAndKeepsCurrentAttemptSeparate()
    {
        using TestDirectory directory = new();
        await using GameplayCollectionStore store = new(directory.Path);
        List<string> notifications = [];
        store.OwnedHistoryChanged += notifications.AddRange;
        JsonElement runner = HistoryOccurrence(HistoryPayload(_runnerOne, _historyStarterId, _historyStarterName, 5), 1, _branch);
        JsonElement sameStreamWithCurrentFormat = Batch(_stream, [runner, Occurrence(_damageEvent, Damage(40), 2)]);
        JsonElement legacy = WithoutRunHistoryFormat(sameStreamWithCurrentFormat);
        JsonElement first = await store.AcceptBatchAsync(legacy);
        JsonElement retry = await store.AcceptBatchAsync(legacy);
        Assert.Equal(_secondSequence, first.GetProperty(_prefixProperty).GetString());
        Assert.Equal(_secondSequence, retry.GetProperty(_prefixProperty).GetString());
        Assert.Equal(40L, ReadScalar(directory.Path, _damageScalarSql));
        Assert.Empty(notifications);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.AcceptBatchAsync(sameStreamWithCurrentFormat));

        JsonElement newRunner = HistoryOccurrence(HistoryPayload(_runnerOne, _historyFusionId, _historyFusionName, 8), 1, _historySecondBranch);
        JsonObject newOccurrence = JsonNode.Parse(newRunner.GetRawText())!.AsObject();
        newOccurrence[_lookupAttempt] = _postCutAttempt;
        await store.AcceptBatchAsync(Batch(_successor, [JsonSerializer.SerializeToElement(newOccurrence)], _stream, _secondSequence));
        Assert.Equal(_postCutAttempt, Assert.Single(notifications));
        Assert.Equal(_historyStarterName, Assert.Single(await store.GetRunPokemonHistoryAsync([_attempt])).Name);
        Assert.Equal(_historyFusionName, Assert.Single(await store.GetRunPokemonHistoryAsync([_postCutAttempt])).Name);
        AssertIntegrity(directory.Path);
    }

    /// <summary>
    /// Produces a collection batch in the format written before run history was versioned.
    /// </summary>
    /// <param name="batch">The fixture's otherwise unchanged collection batch.</param>
    /// <returns>The unmarked journal batch.</returns>
    private static JsonElement WithoutRunHistoryFormat(JsonElement batch)
    {
        JsonObject legacy = JsonNode.Parse(batch.GetRawText())!.AsObject();
        legacy.Remove(_legacyHistoryFormat);
        return JsonSerializer.SerializeToElement(legacy);
    }

    private const string _historySpeciesProperty = "species_identity";
    private const string _historyCanonicalProperty = "canonical_species_id";
    private const string _historyDisplayProperty = "display_metadata";
    private const string _historyNameProperty = "species_name";
    private const string _historyLookupProperty = "species_id";
    private const string _historySpriteProperty = "sprite_path";
    private const string _historyRoleProperty = "ownership_role";
    private const string _historyCommitProperty = "team_commit_context";
    private const string _historyRetainedProperty = "retained_after_commit";
    private const string _historyLevelProperty = "level";
    private const string _historySourceProperty = "source_kind";
    private const string _historyAcquisitionProperty = "acquisition";
    private const string _historyLineageProperty = "lineage";
    private const string _historyTransformationProperty = "transformation_kind";
    private const string _historyReasonsProperty = "change_reasons";
    private const string _historyStarter = "starter";
    private const string _historyCombatPartner = "combat_partner";
    private const string _unregisteredPokemonEvent = "pokemon.unregistered_test_event";
    private const string _thirdSequence = "3";
    private const string _fourthSequence = "4";
    private const string _historyFusion = "fuse";
    private const string _historyEvolution = "evolution";
    private const string _historyExit = "runner_exit";
    private const string _historyUtility = "utility";
    private const string _historyStarterId = "PIKACHU";
    private const string _historyFusionId = "B117H339";
    private const string _historyEvolvedId = "B186H302";
    private const string _historySprite = "Graphics/CustomBattlers/local_sprites/retained.png";
    private const string _historyStarterName = "Pikachu";
    private const string _historyFusionName = "Syldra";
    private const string _historyEvolvedName = "Evolved Syldra";
    private const string _historyFormSuffix = ":0";
    private const string _historyNicknameProperty = "nickname";
    private const string _historyLegacyName = "Legacy nickname";
    private const string _historyContextProperty = "history_context";
    private const string _historyParentProperty = "saved_parent";
    private const string _historyBranchProperty = "branch_id";
    private const string _historyStreamProperty = "stream_id";
    private const string _historySequenceProperty = "sequence";
    private const string _historySecondBranch = "77777777777777777777777777777777";
    private const string _historyThirdBranch = "88888888888888888888888888888888";
    private const string _historyAncestryKnownProperty = "ancestry_known";

    /// <summary>
    /// Keeps saved ancestors and their actual peaks while pruning unsaved pivots and evolutions across process restarts.
    /// </summary>
    /// <returns>The exact saved-cursor regression task.</returns>
    [Fact]
    public async Task RunnerHistoryFollowsSavedCursorsAcrossReloadsAndStreams()
    {
        using TestDirectory directory = new();
        await using (GameplayCollectionStore store = new(directory.Path))
        {
            JsonObject starter = HistoryPayload(_runnerOne, _historyStarterId, _historyStarterName, 5);
            starter[_historyAcquisitionProperty] = new JsonObject { [_historySourceProperty] = _historyStarter };
            JsonObject savedStarter = starter.DeepClone().AsObject();
            savedStarter[_historyLevelProperty] = 12;
            JsonObject discardedPivot = HistoryPayload(_runnerTwo, _historyEvolvedId, _historyEvolvedName, 80);
            JsonObject continuedStarter = starter.DeepClone().AsObject();
            continuedStarter[_captureKindProperty] = _configurationChange;
            continuedStarter[_historyLevelProperty] = 15;
            JsonObject savedPivot = HistoryPayload(_candidateOne, _historyFusionId, _historyFusionName, 10);
            savedPivot[_historyLineageProperty] = new JsonObject { [_historyTransformationProperty] = _historyFusion };
            JsonObject discardedEvolution = HistoryPayload(_candidateOne, _historyEvolvedId, _historyEvolvedName, 99);
            JsonElement[] firstStream = [
                HistoryOccurrence(starter, 1, _branch), HistoryOccurrence(savedStarter, 2, _branch), HistoryOccurrence(discardedPivot, 3, _branch),
                HistoryOccurrence(continuedStarter, 4, _historySecondBranch, _branch, _stream, 2), HistoryOccurrence(savedPivot, 5, _historySecondBranch, _branch, _stream, 2),
                HistoryOccurrence(discardedEvolution, 6, _historySecondBranch, _branch, _stream, 2)];
            await store.AcceptBatchAsync(Batch(_stream, firstStream));
            JsonObject final = savedPivot.DeepClone().AsObject();
            final[_captureKindProperty] = _configurationChange;
            final[_historyLevelProperty] = 15;
            await store.AcceptBatchAsync(Batch(_successor, [HistoryOccurrence(final, 1, _historyThirdBranch, _historySecondBranch, _stream, 5)], _stream, "6"));
        }

        await using GameplayCollectionStore reopened = new(directory.Path);
        IReadOnlyList<RunPokemonHistoryEntry> history = await reopened.GetRunPokemonHistoryAsync([_attempt]);
        Assert.Equal([_historyFusionName, _historyStarterName], history.Select(entry => entry.Name));
        Assert.Equal([15, 15], history.Select(entry => entry.HighestLevel));
        Assert.Equal([RunPokemonTransition.FusionPivot, RunPokemonTransition.Starter], history.Select(entry => entry.Transition));
        AssertIntegrity(directory.Path);
    }

    /// <summary>
    /// Removes obsolete legacy starter selections only at a recorded reload branch boundary.
    /// </summary>
    /// <returns>The legacy archive repair regression task.</returns>
    [Fact]
    public async Task RunnerHistoryRestartsAtLegacyStarterReselection()
    {
        using TestDirectory directory = new();
        await using GameplayCollectionStore store = new(directory.Path);
        JsonObject starter = HistoryPayload(_runnerOne, _historyStarterId, _historyStarterName, 5);
        starter[_historyAcquisitionProperty] = new JsonObject { [_historySourceProperty] = _historyStarter };
        JsonObject pivot = HistoryPayload(_runnerTwo, _historyFusionId, _historyFusionName, 40);
        JsonElement reselected = Occurrence(_ownedEvent, JsonSerializer.SerializeToElement(starter), 3);
        JsonObject reselectedEvent = JsonNode.Parse(reselected.GetRawText())!.AsObject();
        reselectedEvent[_historyBranchProperty] = _historySecondBranch;
        await store.AcceptBatchAsync(Batch(_stream, [Occurrence(_ownedEvent, JsonSerializer.SerializeToElement(starter), 1), Occurrence(_ownedEvent, JsonSerializer.SerializeToElement(pivot), 2), JsonSerializer.SerializeToElement(reselectedEvent)]));
        RunPokemonHistoryEntry entry = Assert.Single(await store.GetRunPokemonHistoryAsync([_attempt]));
        Assert.Equal(_historyStarterName, entry.Name);
        Assert.Equal(5, entry.HighestLevel);
    }

    /// <summary>
    /// Starts a clean timeline when the loaded save contains no parent cursor for the current attempt.
    /// </summary>
    /// <returns>The no-saved-parent regression task.</returns>
    [Fact]
    public async Task RunnerHistoryFreshBranchDropsUnsavedEarlierRunner()
    {
        using TestDirectory directory = new();
        await using GameplayCollectionStore store = new(directory.Path);
        JsonObject discarded = HistoryPayload(_runnerOne, _historyFusionId, _historyFusionName, 40);
        JsonObject current = HistoryPayload(_runnerTwo, _historyStarterId, _historyStarterName, 5);
        await store.AcceptBatchAsync(Batch(_stream, [HistoryOccurrence(discarded, 1, _branch), HistoryOccurrence(current, 2, _historySecondBranch)]));
        RunPokemonHistoryEntry entry = Assert.Single(await store.GetRunPokemonHistoryAsync([_attempt]));
        Assert.Equal(_historyStarterName, entry.Name);
        Assert.Equal(5, entry.HighestLevel);
        Assert.Equal(RunPokemonTransition.FirstRecorded, entry.Transition);
    }

    /// <summary>
    /// Replays ownership after a legacy pre-load observation without assigning that observation to the run.
    /// </summary>
    /// <returns>The asynchronous archive and acknowledgment verification.</returns>
    [Fact]
    public async Task RunnerHistoryReplaysBoundRecordsAfterUnboundLegacyObservation()
    {
        using TestDirectory directory = new();
        await using GameplayCollectionStore store = new(directory.Path);
        JsonObject early = JsonSerializer.SerializeToNode(Occurrence(_ownedEvent, JsonSerializer.SerializeToElement(HistoryPayload(_runnerOne, _historyStarterId, _historyStarterName, 5)), 1))!.AsObject();
        early[_lookupAttempt] = null;
        JsonElement retained = Occurrence(_ownedEvent, JsonSerializer.SerializeToElement(HistoryPayload(_runnerTwo, _historyFusionId, _historyFusionName, 9)), 2);
        await store.AcceptBatchAsync(Batch(_stream, [JsonSerializer.SerializeToElement(early), retained]));
        RunPokemonHistoryEntry entry = Assert.Single(await store.GetRunPokemonHistoryAsync([_attempt]));
        Assert.Equal(_historyFusionName, entry.Name);
    }

    /// <summary>
    /// Preserves legacy ancestors when an existing populated save has no exact checkpoint yet.
    /// </summary>
    /// <returns>The unknown-ancestry compatibility verification task.</returns>
    [Fact]
    public async Task RunnerHistoryDoesNotEraseLegacyHistoryForUnknownSaveAncestry()
    {
        using TestDirectory directory = new();
        await using GameplayCollectionStore store = new(directory.Path);
        JsonObject starter = HistoryPayload(_runnerOne, _historyStarterId, _historyStarterName, 5);
        starter[_historyAcquisitionProperty] = new JsonObject { [_historySourceProperty] = _historyStarter };
        JsonObject fusion = HistoryPayload(_runnerTwo, _historyFusionId, _historyFusionName, 10);
        JsonObject evolved = HistoryPayload(_runnerTwo, _historyEvolvedId, _historyEvolvedName, 20);
        evolved[_historyReasonsProperty] = new JsonArray(_historyEvolution);
        await store.AcceptBatchAsync(Batch(_stream, [Occurrence(_ownedEvent, JsonSerializer.SerializeToElement(starter), 1), Occurrence(_ownedEvent, JsonSerializer.SerializeToElement(fusion), 2), HistoryOccurrence(evolved, 3, _historySecondBranch, ancestryKnown: false)]));
        IReadOnlyList<RunPokemonHistoryEntry> history = await store.GetRunPokemonHistoryAsync([_attempt]);
        Assert.Equal([_historyEvolvedName, _historyFusionName, _historyStarterName], history.Select(entry => entry.Name));
    }

    /// <summary>
    /// Adds exact branch ancestry to one retained configuration occurrence.
    /// </summary>
    /// <param name="payload">The complete retained configuration.</param>
    /// <param name="sequence">The occurrence sequence within its delivery stream.</param>
    /// <param name="branch">The current unique load branch.</param>
    /// <param name="parentBranch">The saved ancestor branch, or null for a fresh timeline.</param>
    /// <param name="parentStream">The ancestor's producer stream.</param>
    /// <param name="parentSequence">The last source sequence included in that save.</param>
    /// <param name="ancestryKnown">Whether the loaded save has exact ancestry rather than legacy unknown coverage.</param>
    /// <returns>The independent occurrence with its saved branch cursor.</returns>
    /// <param name="runnerLane">The optional doubles lane for interleaved owned snapshots.</param>
    private static JsonElement HistoryOccurrence(JsonObject payload, int sequence, string branch, string? parentBranch = null, string? parentStream = null, int parentSequence = 0, bool ancestryKnown = true, int? runnerLane = null)
    {
        JsonObject copy = payload.DeepClone().AsObject();
        copy[_historyContextProperty] = new JsonObject
        {
            [_historyBranchProperty] = branch,
            [_historyAncestryKnownProperty] = ancestryKnown,
            [_historyParentProperty] = parentBranch is null ? null : new JsonObject { [_historyBranchProperty] = parentBranch, [_historyStreamProperty] = parentStream, [_historySequenceProperty] = parentSequence.ToString(System.Globalization.CultureInfo.InvariantCulture) }
        };

        if (runnerLane.HasValue)
            copy[_historyContextProperty]!["runner_lane"] = runnerLane.Value;

        JsonObject occurrence = JsonNode.Parse(Occurrence(_ownedEvent, JsonSerializer.SerializeToElement(copy), sequence).GetRawText())!.AsObject();
        occurrence[_historyBranchProperty] = branch;
        return JsonSerializer.SerializeToElement(occurrence);
    }

    /// <summary>
    /// Uses retained legacy names and explicitly partial history without inventing a starter or an image.
    /// </summary>
    /// <returns>The partial-history compatibility verification task.</returns>
    [Fact]
    public async Task RunnerHistoryDoesNotInventStarterForPartialCoverage()
    {
        using TestDirectory directory = new();
        await using GameplayCollectionStore store = new(directory.Path);
        JsonObject baseline = HistoryPayload(_runnerOne, _historyStarterId, _historyStarterName, 5);
        baseline[_captureKindProperty] = _lookupBaseline;
        JsonObject observed = baseline.DeepClone().AsObject();
        observed[_captureKindProperty] = _configurationChange;
        observed[_historyDisplayProperty] = new JsonObject { [_historyNicknameProperty] = _historyLegacyName };
        observed[_historyLevelProperty] = 10;
        await store.AcceptBatchAsync(Batch(_stream, [Occurrence(_ownedEvent, JsonSerializer.SerializeToElement(baseline), 1), Occurrence(_ownedEvent, JsonSerializer.SerializeToElement(observed), 2)]));
        RunPokemonHistoryEntry entry = Assert.Single(await store.GetRunPokemonHistoryAsync([_attempt]));
        Assert.Equal(RunPokemonTransition.FirstRecorded, entry.Transition);
        Assert.Equal(_historyLegacyName, entry.Name);
        Assert.Equal(_historyStarterId + _historyFormSuffix, entry.SpeciesId);
        Assert.Equal(10, entry.HighestLevel);
        Assert.Null(entry.SpritePath);
    }

    /// <summary>
    /// Preserves starter, fusion and evolution stints, per-stint peak levels and newest-first ordering after reopening.
    /// </summary>
    /// <returns>The complete durable collection history regression task.</returns>
    [Fact]
    public async Task RunnerHistoryRetainsTransitionsPeakLevelsAndExactAttemptScope()
    {
        using TestDirectory directory = new();
        JsonObject starter = HistoryPayload(_runnerOne, _historyStarterId, _historyStarterName, 5);
        starter[_historyAcquisitionProperty] = new JsonObject { [_historySourceProperty] = _historyStarter };
        JsonObject starterPeak = starter.DeepClone().AsObject();
        starterPeak[_captureKindProperty] = _configurationChange;
        starterPeak[_historyLevelProperty] = 12;
        JsonObject fusion = HistoryPayload(_runnerTwo, _historyFusionId, _historyFusionName, 9);
        fusion[_historyLineageProperty] = new JsonObject { [_historyTransformationProperty] = _historyFusion };
        JsonObject fusionPeak = fusion.DeepClone().AsObject();
        fusionPeak[_captureKindProperty] = _configurationChange;
        fusionPeak[_historyLevelProperty] = 20;
        JsonObject lowered = fusionPeak.DeepClone().AsObject();
        lowered[_historyLevelProperty] = 7;
        JsonObject evolved = HistoryPayload(_runnerTwo, _historyEvolvedId, _historyEvolvedName, 21);
        evolved[_captureKindProperty] = _configurationChange;
        evolved[_historyReasonsProperty] = new JsonArray(_historyEvolution);
        JsonObject evolvedPeak = evolved.DeepClone().AsObject();
        evolvedPeak[_historyLevelProperty] = 25;
        JsonObject returned = lowered.DeepClone().AsObject();
        returned[_historyLevelProperty] = 8;
        returned[_historyReasonsProperty] = new JsonArray(_historyEvolution);
        JsonObject retired = evolvedPeak.DeepClone().AsObject();
        retired[_captureKindProperty] = _historyExit;
        retired[_historyLevelProperty] = 99;
        JsonObject utility = HistoryPayload(_candidateOne, _historyStarterId, _historyStarterName, 90);
        utility[_historyRoleProperty] = _historyUtility;
        JsonObject candidate = utility.DeepClone().AsObject();
        candidate[_historyCommitProperty]![_historyRetainedProperty] = false;
        JsonObject foreign = JsonNode.Parse(Occurrence(_ownedEvent, JsonSerializer.SerializeToElement(starter), 12).GetRawText())!.AsObject();
        foreign[_lookupAttempt] = _successor;
        List<IReadOnlyList<string>> changed = [];
        await using (GameplayCollectionStore store = new(directory.Path))
        {
            store.OwnedHistoryChanged += _ => throw new InvalidOperationException("A view listener failed after the durable commit.");
            store.OwnedHistoryChanged += changed.Add;
            JsonElement[] events = [.. new[] { starter, starterPeak, fusion, fusionPeak, lowered, evolved, evolvedPeak, returned, retired, utility, candidate }
                .Select((payload, index) => Occurrence(_ownedEvent, JsonSerializer.SerializeToElement(payload), index + 1)), JsonSerializer.SerializeToElement(foreign)];
            await store.AcceptBatchAsync(Batch(_stream, events));
            Assert.Single(changed);
            Assert.Contains(_attempt, changed[0]);
            Assert.Contains(_successor, changed[0]);
            await store.AcceptBatchAsync(Batch(_stream, events));
        }

        await using GameplayCollectionStore reopened = new(directory.Path);
        IReadOnlyList<RunPokemonHistoryEntry> history = await reopened.GetRunPokemonHistoryAsync([_attempt, _attempt]);
        Assert.Equal(4, history.Count);
        Assert.Equal([4, 3, 2, 1], history.Select(entry => entry.Order));
        Assert.Equal([8, 25, 20, 12], history.Select(entry => entry.HighestLevel));
        Assert.Equal([RunPokemonTransition.Evolution, RunPokemonTransition.Evolution, RunPokemonTransition.FusionPivot, RunPokemonTransition.Starter], history.Select(entry => entry.Transition));
        Assert.Equal(_historyFusionName, history[0].Name);
        Assert.Equal(_historyFusionId + _historyFormSuffix, history[0].SpeciesId);
        Assert.Equal(_historySprite, history[0].SpritePath);
        Assert.Single(await reopened.GetRunPokemonHistoryAsync([_successor]));
        Assert.Empty(await reopened.GetRunPokemonHistoryAsync([_branch]));
        Assert.Empty(await reopened.GetRunPokemonHistoryAsync([]));
        AssertIntegrity(directory.Path);
    }

    /// <summary>
    /// Creates a complete retained configuration using the shared validated collection fixture.
    /// </summary>
    /// <param name="individual">The retained individual identity.</param>
    /// <param name="species">The native species identity.</param>
    /// <param name="name">The recorded Pokemon species name.</param>
    /// <param name="level">The recorded configuration level.</param>
    /// <returns>A complete native ownership payload.</returns>
    private static JsonObject HistoryPayload(string individual, string species, string name, int level)
    {
        JsonObject payload = JsonNode.Parse(_ownedPayload)!.AsObject();
        payload[_ownedEntityProperty] = individual;
        payload[_historySpeciesProperty]![_historyCanonicalProperty] = species;
        payload[_historyLevelProperty] = level;
        payload[_historyDisplayProperty] = new JsonObject { [_historyNameProperty] = name, [_historyLookupProperty] = species + _historyFormSuffix, [_historySpriteProperty] = _historySprite };
        return payload;
    }

    /// <summary>
    /// Replays a journal containing partner recovery and archives both runners from its successor stream.
    /// </summary>
    /// <returns>The asynchronous collection roundtrip.</returns>
    [Fact]
    public async Task RunnerHistoryReplaysBothDoublesLanesAfterPartnerRecovery()
    {
        using TestDirectory directory = new();
        JsonObject first = HistoryPayload(_runnerOne, _historyStarterId, _historyStarterName, 5);
        JsonObject second = HistoryPayload(_runnerTwo, _historyFusionId, _historyFusionName, 6);
        second[_historyAcquisitionProperty] = new JsonObject { [_historySourceProperty] = _historyCombatPartner };
        JsonObject peak = first.DeepClone().AsObject();
        peak[_historyLevelProperty] = 8;
        JsonElement recovery = JsonSerializer.SerializeToElement(new { donor_ref = _runnerOne, recipient_ref = _runnerTwo, donor_hp = 10, recipient_hp = 10, one_hp_grace = false });
        JsonElement priorBatch = Batch(_stream, [
            Occurrence(_damageEvent, Damage(10), 1),
            Occurrence(CollectionReducerTestTokens.PartnerRecovery, recovery, 2),
            Occurrence(_closedEvent, JsonSerializer.Deserialize<JsonElement>(_emptyPayload), 3)]);
        JsonElement nextBatch = Batch(_successor, [
            HistoryOccurrence(first, 1, _branch, runnerLane: 0),
            HistoryOccurrence(second, 2, _branch, runnerLane: 1),
            HistoryOccurrence(peak, 3, _branch, runnerLane: 0),
            Occurrence(_attemptEndEvent, JsonSerializer.Deserialize<JsonElement>(_terminalPayload), 4)], _stream, _thirdSequence);
        await using (GameplayCollectionStore store = new(directory.Path))
        {
            JsonElement priorAck = await store.AcceptBatchAsync(priorBatch);
            Assert.Equal(_thirdSequence, priorAck.GetProperty(_prefixProperty).GetString());
            JsonElement nextAck = await store.AcceptBatchAsync(nextBatch);
            Assert.Equal(_fourthSequence, nextAck.GetProperty(_prefixProperty).GetString());
        }

        await using GameplayCollectionStore reopened = new(directory.Path);
        await reopened.AcceptBatchAsync(nextBatch);
        IReadOnlyList<RunPokemonHistoryEntry> history = await reopened.GetRunPokemonHistoryAsync([_attempt]);
        Assert.Equal([0, 1], history.Select(entry => entry.RunnerLane));
        Assert.Equal([_historyStarterName, _historyFusionName], history.Select(entry => entry.Name));
        Assert.Equal([8, 6], history.Select(entry => entry.HighestLevel));
        Assert.Equal(RunPokemonTransition.CombatPartner, history[1].Transition);
        Assert.Equal(10L, ReadScalar(directory.Path, _damageScalarSql));
    }

    /// <summary>
    /// Keeps ownership and its delivery receipt uncommitted when a batch contains an unknown event type.
    /// </summary>
    /// <returns>The asynchronous rejection and replay verification.</returns>
    [Fact]
    public async Task RunnerHistoryRejectsUnregisteredEventsAtomically()
    {
        using TestDirectory directory = new();
        await using GameplayCollectionStore store = new(directory.Path);
        JsonElement runner = HistoryOccurrence(HistoryPayload(_runnerOne, _historyStarterId, _historyStarterName, 5), 1, _branch, runnerLane: 0);
        JsonElement unknown = Occurrence(_unregisteredPokemonEvent, JsonSerializer.Deserialize<JsonElement>(_emptyPayload), 2);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.AcceptBatchAsync(Batch(_stream, [runner, unknown])));
        Assert.Empty(await store.GetRunPokemonHistoryAsync([_attempt]));
        JsonElement ack = await store.AcceptBatchAsync(Batch(_stream, [runner]));
        Assert.Equal(_firstSequence, ack.GetProperty(_prefixProperty).GetString());
        Assert.Single(await store.GetRunPokemonHistoryAsync([_attempt]));
    }
}
