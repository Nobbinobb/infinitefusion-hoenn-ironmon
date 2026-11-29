using Ironmon.SpriteLibrary;
using System.Text.Json;

namespace Ironmon.Tracker.Connection.Knowledge;

/// <summary>
/// Owns remembered move discoveries and manual enemy annotations for the active run.
/// </summary>
/// <remarks>
/// Incoming move presentations are retained as supplied. Callers complete any negotiated display deferrals
/// before submitting observations so persisted knowledge contains explicit presentations rather than unresolved markers.
/// </remarks>
public sealed class TrackerKnowledgeStore
{
    private readonly TrackerKnowledgeOptions _options;
    private readonly Lock _sync = new();
    private readonly Dictionary<(string BattleId, string EnemyId, int Position, int PartyIndex), List<ObservedMoveSnapshot>> _encounterMoves = [];
    private PersistedRunKnowledge _knowledge = new();
    private string? _activeBattleId;
    private long _abilityRevision;
    private string? _runId;

    /// <summary>
    /// Initializes the tracker knowledge store.
    /// </summary>
    /// <param name="options">The tracker-owned persistence location.</param>
    /// <exception cref="ArgumentNullException">Thrown when options is null.</exception>
    public TrackerKnowledgeStore(TrackerKnowledgeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    /// <summary>
    /// Occurs after remembered knowledge or annotations change.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Gets the revision of the selected run's observed species and ability combinations.
    /// </summary>
    public long AbilityRevision
    {
        get
        {
            lock (_sync)
                return _abilityRevision;
        }
    }

    /// <summary>
    /// Copies observed ability IDs for encounter disclosure. Large runs send observations only for species on the requested page.
    /// </summary>
    /// <param name="runId">The run being inspected.</param>
    /// <param name="pageSpecies">Species on the disclosed page, or null for the bounded initial request.</param>
    /// <returns>The observations, or null when the page identities are needed to bound the request.</returns>
    internal Dictionary<string, string[]>? GetAreaAbilityObservations(string runId, IEnumerable<string>? pageSpecies = null)
    {
        lock (_sync)
        {
            if (runId != _runId)
                return [];

            if (pageSpecies is null && _knowledge.Abilities.Count > 2 * TrackerProtocol.MaximumSearchPageSize)
                return null;

            Dictionary<string, string[]> observed = [];
            foreach (string id in pageSpecies?.Distinct() ?? _knowledge.Abilities.Keys.AsEnumerable())
                if (_knowledge.Abilities.TryGetValue(id, out List<AbilitySnapshot>? abilities))
                    observed[id] = [.. abilities.Select(ability => ability.Id)];

            return observed;
        }
    }

    /// <summary>
    /// Gets the loaded game's revision of catch-confirmed partnerships in the selected run.
    /// </summary>
    public string? CatchPartnerRevision
    {
        get
        {
            lock (_sync)
                return field;
        }
        private set;
    }

    /// <summary>
    /// Refreshes encounter disclosures when a catch commits or a saved roster is restored.
    /// </summary>
    /// <param name="revision">The revision from the game's retained roster, or null before a catch.</param>
    internal void ObserveCatchPartnerRevision(string? revision)
    {
        lock (_sync)
        {
            if (CatchPartnerRevision == revision)
                return;
            CatchPartnerRevision = revision;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Gets the active run identifier when one is selected.
    /// </summary>
    public string? RunId
    {
        get
        {
            lock (_sync)
                return _runId;
        }
    }

    /// <summary>
    /// Gets the most recent non-fatal persistence error.
    /// </summary>
    public string? LastError { get; private set; }

    /// <summary>
    /// Selects and loads tracker-owned knowledge for a run.
    /// </summary>
    /// <param name="runId">The active run identifier, or null outside a run.</param>
    public void SelectRun(string? runId)
    {
        lock (_sync)
        {
            if (string.Equals(_runId, runId, StringComparison.Ordinal))
                return;

            _runId = runId;
            CatchPartnerRevision = null;
            _knowledge = Load(runId);
            _abilityRevision++;
            _activeBattleId = null;
            _encounterMoves.Clear();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Records legal level-up moves exposed by the player's current snapshot.
    /// </summary>
    /// <param name="player">The complete player snapshot.</param>
    public void ObservePlayer(PlayerPokemonSnapshot player)
    {
        ArgumentNullException.ThrowIfNull(player);
        string originalSpeciesId = player.OriginalSpeciesId ?? player.SpeciesId;
        ObserveMoves(originalSpeciesId, player.LevelUpMoves.Where(move => move.Source == "level_up"));
        if (player.StoredAbilityDetails is not null)
        {
            ObserveAbility(originalSpeciesId, player.StoredAbilityDetails);
        }
        else if (!player.Transformed && player.AbilityDetails is not null)
        {
            ObserveAbility(player.SpeciesId, player.AbilityDetails);
        }

        if (player.Transformed && player.CopiedAbilityDetails is not null)
            ObserveAbility(player.SpeciesId, player.CopiedAbilityDetails);
    }

    /// <summary>
    /// Records the visible level and any ability included in a legal enemy snapshot.
    /// </summary>
    /// <param name="enemy">The complete legal enemy snapshot.</param>
    public void ObserveEnemy(EnemyPokemonSnapshot enemy)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        bool changed = false;
        lock (_sync)
        {
            if (_runId is null)
                return;

            int highestLevel = _knowledge.HighestLevels.GetValueOrDefault(enemy.SpeciesId);
            if (enemy.Level > highestLevel)
            {
                _knowledge.HighestLevels[enemy.SpeciesId] = enemy.Level;
                changed = true;
            }

            if (enemy.LastAbility is not null)
                changed |= AddAbility(enemy.SpeciesId, enemy.LastAbility);

            if (changed)
                Save();
        }

        if (changed)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Records an ability made observable by an enemy activation.
    /// </summary>
    /// <param name="observation">The enemy ability-reveal observation.</param>
    public void ObserveEnemyAbility(EnemyAbilityRevealedPayload observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ObserveAbility(observation.SpeciesId, observation.Ability);
    }

    /// <summary>
    /// Starts a fresh battle scope for opponent-specific PP observations.
    /// </summary>
    /// <param name="battleId">The newly active battle identifier.</param>
    public void StartBattle(string battleId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(battleId);
        lock (_sync)
        {
            if (string.Equals(_activeBattleId, battleId, StringComparison.Ordinal))
                return;

            _activeBattleId = battleId;
            _encounterMoves.Clear();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Ends the active battle scope for opponent-specific PP observations.
    /// </summary>
    public void EndBattle()
    {
        lock (_sync)
        {
            if (_activeBattleId is null && _encounterMoves.Count == 0)
                return;

            _activeBattleId = null;
            _encounterMoves.Clear();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Records a move made observable by enemy use.
    /// </summary>
    /// <param name="battleId">The active battle identifier, or <see langword="null"/> to skip encounter-specific recording.</param>
    /// <param name="observation">The enemy move-use observation.</param>
    public void ObserveEnemyMove(string? battleId, EnemyMoveUsedPayload observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        bool discoveryChanged = ObserveMoves(observation.SpeciesId, [CopyWithPp(observation.Move, null)], false);
        bool encounterChanged = ObserveEncounterMove(battleId, observation);
        if (discoveryChanged || encounterChanged)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Gets the newest four applicable remembered moves for an enemy level.
    /// </summary>
    /// <param name="speciesId">The stable species and form identifier.</param>
    /// <param name="level">The enemy's visible level.</param>
    /// <returns>The remembered moves in chronological moveset order.</returns>
    public IReadOnlyList<ObservedMoveSnapshot> GetDisplayedMoves(string speciesId, int level)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(speciesId);
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        lock (_sync)
        {
            if (!_knowledge.Moves.TryGetValue(speciesId, out List<ObservedMoveSnapshot>? moves))
                return [];

            IReadOnlyList<DiscoveredMove> selected = MoveDiscoveryRules.SelectDisplayedMoves(moves.Select(ToCoreDiscovery), level);
            return [.. selected.Select(discovery => CopyWithPp(SelectObservation(moves, discovery), null))];
        }
    }

    /// <summary>
    /// Gets remembered moves with PP observations belonging only to one opposing Pokemon encounter.
    /// </summary>
    /// <param name="speciesId">The stable species and form identifier.</param>
    /// <param name="level">The enemy's visible level.</param>
    /// <param name="battleId">The active battle identifier, or <see langword="null"/> to omit encounter-specific PP.</param>
    /// <param name="enemyId">The battle-stable enemy identifier.</param>
    /// <param name="position">The opposing battler position.</param>
    /// <param name="partyIndex">The position in the opposing trainer's party.</param>
    /// <returns>The remembered moves with only this opponent's observed PP.</returns>
    public IReadOnlyList<ObservedMoveSnapshot> GetDisplayedMoves(string speciesId, int level, string? battleId, string enemyId, int position, int partyIndex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(speciesId);
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(enemyId);
        lock (_sync)
        {
            if (!_knowledge.Moves.TryGetValue(speciesId, out List<ObservedMoveSnapshot>? moves))
                return [];

            IReadOnlyList<DiscoveredMove> selected = MoveDiscoveryRules.SelectDisplayedMoves(moves.Select(ToCoreDiscovery), level);
            List<ObservedMoveSnapshot>? encounterMoves = null;
            if (!string.IsNullOrWhiteSpace(battleId))
                _encounterMoves.TryGetValue((battleId, enemyId, position, partyIndex), out encounterMoves);

            return [.. selected.Select(discovery => SelectEncounterObservation(moves, encounterMoves, discovery))];
        }
    }

    /// <summary>
    /// Gets all legally discovered abilities for a species and form, ordered by name.
    /// </summary>
    /// <param name="speciesId">The stable species and form identifier.</param>
    /// <returns>The remembered abilities ordered by localized name.</returns>
    public IReadOnlyList<AbilitySnapshot> GetAbilities(string speciesId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(speciesId);
        lock (_sync)
        {
            if (!_knowledge.Abilities.TryGetValue(speciesId, out List<AbilitySnapshot>? abilities))
                return [];

            return [.. abilities.OrderBy(ability => ability.Name, StringComparer.CurrentCulture)];
        }
    }

    /// <summary>
    /// Gets the highest level encountered for a species and form.
    /// </summary>
    /// <param name="speciesId">The stable species and form identifier.</param>
    /// <returns>The highest encountered level, or zero when the species has not been observed.</returns>
    public int GetHighestLevel(string speciesId) => GetHighestLevel(speciesId, null);

    /// <summary>
    /// Gets the highest level encountered for a species and form in the requested run.
    /// </summary>
    /// <param name="speciesId">The stable species and form identifier.</param>
    /// <param name="runId">The expected run identifier, or null to use the selected run.</param>
    /// <returns>The highest encountered level, or zero for an unobserved species or a different run.</returns>
    public int GetHighestLevel(string speciesId, string? runId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(speciesId);
        lock (_sync)
            return runId is null || _runId == runId ? _knowledge.HighestLevels.GetValueOrDefault(speciesId) : 0;
    }

    /// <summary>
    /// Gets a diagnostic snapshot with copies of the tracker-owned knowledge collections.
    /// </summary>
    /// <remarks>
    /// Dictionary and list containers are copied; contained move and ability snapshot objects are shared.
    /// </remarks>
    /// <returns>The active run's copied knowledge collections and current persistence error.</returns>
    public TrackerKnowledgeSnapshot GetDiagnosticSnapshot()
    {
        lock (_sync)
        {
            Dictionary<string, IReadOnlyList<ObservedMoveSnapshot>> moves = _knowledge.Moves.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<ObservedMoveSnapshot>)[.. pair.Value]);
            Dictionary<string, IReadOnlyList<AbilitySnapshot>> abilities = _knowledge.Abilities.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<AbilitySnapshot>)[.. pair.Value]);
            Dictionary<string, int> highestLevels = new(_knowledge.HighestLevels);
            Dictionary<string, IReadOnlyDictionary<string, EnemyStatAnnotation>> annotations = _knowledge.Annotations.ToDictionary(pair => pair.Key, pair => (IReadOnlyDictionary<string, EnemyStatAnnotation>)new Dictionary<string, EnemyStatAnnotation>(pair.Value));
            return new TrackerKnowledgeSnapshot(_runId, moves, abilities, highestLevels, annotations, LastError);
        }
    }

    /// <summary>
    /// Gets one manual enemy-stat annotation.
    /// </summary>
    /// <param name="speciesId">The stable species and form identifier.</param>
    /// <param name="stat">The annotated stat.</param>
    /// <returns>The current annotation, or <see cref="EnemyStatAnnotation.Empty"/> when none has been recorded.</returns>
    public EnemyStatAnnotation GetAnnotation(string speciesId, EnemyStat stat)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(speciesId);
        lock (_sync)
        {
            if (!_knowledge.Annotations.TryGetValue(speciesId, out Dictionary<string, EnemyStatAnnotation>? annotations))
                return EnemyStatAnnotation.Empty;

            return annotations.GetValueOrDefault(stat.ToString(), EnemyStatAnnotation.Empty);
        }
    }

    /// <summary>
    /// Cycles one annotation forward or backward and persists the result.
    /// </summary>
    /// <param name="speciesId">The stable species and form identifier.</param>
    /// <param name="stat">The annotated stat.</param>
    /// <param name="forward">Whether to cycle forward.</param>
    public void CycleAnnotation(string speciesId, EnemyStat stat, bool forward)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(speciesId);
        lock (_sync)
        {
            Dictionary<string, EnemyStatAnnotation> annotations = GetOrCreateAnnotations(speciesId);
            EnemyStatAnnotation current = annotations.GetValueOrDefault(stat.ToString(), EnemyStatAnnotation.Empty);
            annotations[stat.ToString()] = Cycle(current, forward);
            Save();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Records a set of observed moves and persists changes.
    /// </summary>
    /// <param name="speciesId">The stable species and form identifier.</param>
    /// <param name="observations">The legal move observations.</param>
    /// <param name="publishChange">Whether to publish a change event immediately.</param>
    /// <returns>True when persisted discovery data changed.</returns>
    private bool ObserveMoves(string speciesId, IEnumerable<ObservedMoveSnapshot> observations, bool publishChange = true)
    {
        bool changed = false;
        lock (_sync)
        {
            if (_runId is null)
                return false;

            List<ObservedMoveSnapshot> moves = GetOrCreateMoves(speciesId);
            foreach (ObservedMoveSnapshot observation in observations)
            {
                int index = moves.FindIndex(move => MatchesDiscovery(move, observation));
                if (index >= 0 && TrackerKnowledgeSnapshotComparer.AreEquivalent(moves[index], observation))
                    continue;

                if (index >= 0)
                {
                    moves[index] = observation;
                }
                else
                {
                    moves.Add(observation);
                }

                changed = true;
            }

            if (changed)
                Save();
        }

        if (changed && publishChange)
            Changed?.Invoke(this, EventArgs.Empty);
        return changed;
    }

    /// <summary>
    /// Records the remaining PP observed for one specific opposing Pokemon.
    /// </summary>
    /// <param name="battleId">The active battle identifier, or <see langword="null"/> when no battle is active.</param>
    /// <param name="observation">The enemy move-use observation.</param>
    /// <returns>True when encounter-specific PP state changed.</returns>
    private bool ObserveEncounterMove(string? battleId, EnemyMoveUsedPayload observation)
    {
        if (string.IsNullOrWhiteSpace(battleId))
            return false;

        bool changed = false;
        lock (_sync)
        {
            if (_runId is null || !string.Equals(_activeBattleId, battleId, StringComparison.Ordinal))
                return false;

            var key = (battleId, observation.EnemyId, observation.Position, observation.PartyIndex);
            if (!_encounterMoves.TryGetValue(key, out List<ObservedMoveSnapshot>? moves))
            {
                moves = [];
                _encounterMoves.Add(key, moves);
            }

            int index = moves.FindIndex(move => MatchesMove(move, observation.Move));
            if (index >= 0 && TrackerKnowledgeSnapshotComparer.AreEquivalent(moves[index], observation.Move))
                return false;

            if (index >= 0)
            {
                moves[index] = observation.Move;
            }
            else
            {
                moves.Add(observation.Move);
            }

            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// Records one legally known ability and persists a new discovery.
    /// </summary>
    /// <param name="speciesId">The stable species and form identifier.</param>
    /// <param name="ability">The legally known ability.</param>
    private void ObserveAbility(string speciesId, AbilitySnapshot ability)
    {
        bool changed;
        lock (_sync)
        {
            if (_runId is null)
                return;

            changed = AddAbility(speciesId, ability);
            if (changed)
                Save();
        }

        if (changed)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Adds or refreshes one ability in mutable knowledge.
    /// </summary>
    /// <param name="speciesId">The stable species and form identifier.</param>
    /// <param name="ability">The ability observation.</param>
    /// <returns>True when persisted data changed.</returns>
    private bool AddAbility(string speciesId, AbilitySnapshot ability)
    {
        if (!_knowledge.Abilities.TryGetValue(speciesId, out List<AbilitySnapshot>? abilities))
        {
            abilities = [];
            _knowledge.Abilities.Add(speciesId, abilities);
        }

        int index = abilities.FindIndex(candidate => candidate.Id == ability.Id);
        if (index >= 0 && TrackerKnowledgeSnapshotComparer.AreEquivalent(abilities[index], ability))
            return false;

        if (index >= 0)
        {
            abilities[index] = ability;
        }
        else
        {
            abilities.Add(ability);
            _abilityRevision++;
        }

        return true;
    }

    /// <summary>
    /// Gets or creates move storage for a species and form.
    /// </summary>
    /// <param name="speciesId">The stable species and form identifier.</param>
    /// <returns>The mutable move collection.</returns>
    private List<ObservedMoveSnapshot> GetOrCreateMoves(string speciesId)
    {
        if (!_knowledge.Moves.TryGetValue(speciesId, out List<ObservedMoveSnapshot>? moves))
        {
            moves = [];
            _knowledge.Moves.Add(speciesId, moves);
        }

        return moves;
    }

    /// <summary>
    /// Gets or creates annotation storage for a species and form.
    /// </summary>
    /// <param name="speciesId">The stable species and form identifier.</param>
    /// <returns>The mutable annotation map.</returns>
    private Dictionary<string, EnemyStatAnnotation> GetOrCreateAnnotations(string speciesId)
    {
        if (!_knowledge.Annotations.TryGetValue(speciesId, out Dictionary<string, EnemyStatAnnotation>? annotations))
        {
            annotations = [];
            _knowledge.Annotations.Add(speciesId, annotations);
        }

        return annotations;
    }

    /// <summary>
    /// Loads persisted knowledge without making persistence failure fatal.
    /// </summary>
    /// <param name="runId">The selected run identifier, or <see langword="null"/> outside a run.</param>
    /// <returns>The loaded knowledge with legacy species-level PP removed, or empty knowledge when no saved data can be loaded.</returns>
    private PersistedRunKnowledge Load(string? runId)
    {
        LastError = null;
        if (runId is null)
            return new PersistedRunKnowledge();

        try
        {
            string path = GetRunPath(runId);
            if (!File.Exists(path))
                return new PersistedRunKnowledge();

            PersistedRunKnowledge knowledge = JsonSerializer.Deserialize<PersistedRunKnowledge>(File.ReadAllText(path), TrackerJson.Options) ?? new PersistedRunKnowledge();
            RemovePersistedPp(knowledge);
            return knowledge;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            LastError = exception.Message;
            return new PersistedRunKnowledge();
        }
    }

    /// <summary>
    /// Removes legacy species-level PP values that predate encounter-scoped tracking.
    /// </summary>
    /// <param name="knowledge">The loaded mutable run knowledge.</param>
    private static void RemovePersistedPp(PersistedRunKnowledge knowledge)
    {
        foreach (List<ObservedMoveSnapshot> moves in knowledge.Moves.Values)
        {
            for (int index = 0; index < moves.Count; index++)
            {
                if (moves[index].PpAfterUse.HasValue)
                    moves[index] = CopyWithPp(moves[index], null);
            }
        }
    }

    /// <summary>
    /// Atomically saves active run knowledge without making persistence failure fatal.
    /// </summary>
    private void Save()
    {
        if (_runId is null)
            return;

        try
        {
            string path = GetRunPath(_runId);
            TrackerAtomicFileWriter.WriteAllText(path, JsonSerializer.Serialize(_knowledge, TrackerJson.Options));
            LastError = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LastError = exception.Message;
        }
    }

    /// <summary>
    /// Gets the safe persistence path for one run identifier.
    /// </summary>
    /// <param name="runId">The run identifier.</param>
    /// <returns>The run knowledge path.</returns>
    private string GetRunPath(string runId)
    {
        string fileName = string.Concat(runId.Select(character => char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '_'));
        return Path.Combine(_options.RootDirectory, TrackerStorageNames.RunsDirectory, $"{fileName}{TrackerStorageNames.JsonExtension}");
    }

    /// <summary>
    /// Determines whether two observations identify the same retained discovery.
    /// </summary>
    /// <param name="left">The retained observation.</param>
    /// <param name="right">The incoming observation.</param>
    /// <returns>True when both observations identify the same discovery.</returns>
    private static bool MatchesDiscovery(ObservedMoveSnapshot left, ObservedMoveSnapshot right)
        => left.Id == right.Id && left.LearnedLevel == right.LearnedLevel && left.LearnOrder == right.LearnOrder && left.Origin == right.Origin;

    /// <summary>
    /// Converts a persisted protocol observation into the core discovery rule model.
    /// </summary>
    /// <param name="observation">The persisted observation.</param>
    /// <returns>The core discovery.</returns>
    private static DiscoveredMove ToCoreDiscovery(ObservedMoveSnapshot observation)
    {
        MoveLearnSource source = observation.Source switch
        {
            "level_up" => MoveLearnSource.LevelUp,
            _ => MoveLearnSource.Unknown
        };

        MoveDiscoveryOrigin origin = observation.Origin switch
        {
            "enemy_use" => MoveDiscoveryOrigin.EnemyUse,
            "player_level_up" => MoveDiscoveryOrigin.PlayerLevelUp,
            _ => MoveDiscoveryOrigin.PlayerInitial
        };

        return new DiscoveredMove(observation.Id, observation.LearnedLevel, observation.LearnOrder, source, origin);
    }

    /// <summary>
    /// Selects display metadata for one core-selected discovery.
    /// </summary>
    /// <param name="observations">All retained protocol observations.</param>
    /// <param name="discovery">The selected core discovery.</param>
    /// <returns>The preferred display observation.</returns>
    private static ObservedMoveSnapshot SelectObservation(IEnumerable<ObservedMoveSnapshot> observations, DiscoveredMove discovery)
    {
        return observations.Where(move => move.Id == discovery.MoveId && move.LearnedLevel == discovery.LearnedLevel && move.LearnOrder == discovery.LearnOrder)
            .OrderByDescending(move => move.PpAfterUse.HasValue)
            .First();
    }

    /// <summary>
    /// Selects display metadata and overlays PP only from the requested opponent encounter.
    /// </summary>
    /// <param name="discoveries">All retained species-level discoveries.</param>
    /// <param name="encounterMoves">Move observations for the requested opponent.</param>
    /// <param name="discovery">The selected core discovery.</param>
    /// <returns>The move display snapshot.</returns>
    private static ObservedMoveSnapshot SelectEncounterObservation(IEnumerable<ObservedMoveSnapshot> discoveries, IEnumerable<ObservedMoveSnapshot>? encounterMoves, DiscoveredMove discovery)
    {
        ObservedMoveSnapshot persisted = SelectObservation(discoveries, discovery);
        ObservedMoveSnapshot? encounter = encounterMoves?.LastOrDefault(move => MatchesMove(move, persisted));
        return encounter ?? CopyWithPp(persisted, null);
    }

    /// <summary>
    /// Determines whether two observations describe the same move in one opponent's moveset.
    /// </summary>
    /// <param name="left">The first observation.</param>
    /// <param name="right">The second observation.</param>
    /// <returns>True when the move identity and learnset position match.</returns>
    private static bool MatchesMove(ObservedMoveSnapshot left, ObservedMoveSnapshot right)
        => left.Id == right.Id && left.LearnedLevel == right.LearnedLevel && left.LearnOrder == right.LearnOrder;

    /// <summary>
    /// Copies a move observation with new remaining PP while retaining its explicit display and local completion provenance.
    /// </summary>
    /// <param name="move">The source observation.</param>
    /// <param name="ppAfterUse">The remaining PP value, or <see langword="null"/> to remove encounter-specific PP.</param>
    /// <returns>A new observation with the requested PP and the source's presentation, deferral state, and transient completion provenance.</returns>
    private static ObservedMoveSnapshot CopyWithPp(ObservedMoveSnapshot move, int? ppAfterUse)
    {
        ObservedMoveSnapshot copy = new()
        {
            Id = move.Id,
            Name = move.Name,
            LearnedLevel = move.LearnedLevel,
            LearnOrder = move.LearnOrder,
            Source = move.Source,
            Origin = move.Origin,
            Type = move.Type,
            Category = move.Category,
            Description = move.Description,
            Power = move.Power,
            PowerPresentation = move.PowerPresentation,
            PowerPresentationDeferred = move.PowerPresentationDeferred,
            Accuracy = move.Accuracy,
            TotalPp = move.TotalPp,
            PpAfterUse = ppAfterUse
        };

        if (move.CompletedDeferredPowerPresentation)
            copy.CompletePowerPresentation(move.PowerPresentation!);

        return copy;
    }

    /// <summary>
    /// Cycles an annotation in the requested direction.
    /// </summary>
    /// <param name="annotation">The current annotation.</param>
    /// <param name="forward">Whether to cycle forward.</param>
    /// <returns>The next annotation.</returns>
    private static EnemyStatAnnotation Cycle(EnemyStatAnnotation annotation, bool forward) => (annotation, forward) switch
    {
        (EnemyStatAnnotation.Empty, true) => EnemyStatAnnotation.Plus,
        (EnemyStatAnnotation.Plus, true) => EnemyStatAnnotation.Minus,
        (EnemyStatAnnotation.Minus, true) => EnemyStatAnnotation.Empty,
        (EnemyStatAnnotation.Empty, false) => EnemyStatAnnotation.Minus,
        (EnemyStatAnnotation.Minus, false) => EnemyStatAnnotation.Plus,
        (EnemyStatAnnotation.Plus, false) => EnemyStatAnnotation.Empty,
        _ => EnemyStatAnnotation.Empty
    };
}
