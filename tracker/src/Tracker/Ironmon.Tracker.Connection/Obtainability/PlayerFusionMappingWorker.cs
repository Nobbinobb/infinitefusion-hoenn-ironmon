using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Numerics;
using System.Text;

namespace Ironmon.Tracker.Connection.Obtainability;

/// <summary>
/// Reproduces deterministic player-fusion mappings and reverse pairings outside the game runtime.
/// </summary>
internal sealed class PlayerFusionMappingWorker
{
    private static readonly int _maximumParallelism = Math.Max(1, Environment.ProcessorCount * 3 / 8);
    private const ulong FnvOffsetBasis = 14_695_981_039_346_656_037;
    private const ulong FnvPrime = 1_099_511_628_211;
    private const int PairingSeedStream = 2;
    private const int MaterialIdBits = 10;
    private const int MaterialIdMask = (1 << MaterialIdBits) - 1;
    private const int GuaranteedNonWeakerGap = 40;
    private const int MaximumBonusBasis = 500;
    private const int MaximumLossPoints = 80;
    private const int MaximumCachedStates = 2;
    private const int PairingRelaxationStep = 5;
    private readonly PlayerFusionMappingWorkerCatalog _catalog;
    private readonly ConcurrentDictionary<PlayerFusionStateKey, Lazy<WorkerState>> _states = new();

    /// <summary>
    /// Initializes a worker from the embedded generated game-data catalog.
    /// </summary>
    internal PlayerFusionMappingWorker()
        : this(PlayerFusionMappingWorkerCatalog.Load())
    {
    }

    /// <summary>
    /// Initializes a worker from one validated catalog.
    /// </summary>
    /// <param name="catalog">The generated deterministic game-data catalog.</param>
    internal PlayerFusionMappingWorker(PlayerFusionMappingWorkerCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        _catalog = catalog;
    }

    /// <summary>
    /// Maps every unordered pair from a bounded normal-material set while retaining CPU capacity for the connected game.
    /// </summary>
    /// <param name="seed">The Ironmon run seed.</param>
    /// <param name="generatorVersion">The player-fusion generator schema version.</param>
    /// <param name="materialIds">The distinct normal material identifiers.</param>
    /// <param name="cancellationToken">The token that cancels parallel work.</param>
    /// <returns>The mappings in stable unordered-pair order.</returns>
    internal IReadOnlyList<PlayerFusionMappedPair> MapAll(long seed, int generatorVersion, IReadOnlyList<int> materialIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(materialIds);
        if (!PlayerFusionMappingWorkerCatalog.SupportsPlayerFusionGeneratorVersion(generatorVersion))
            throw new NotSupportedException($"Player-fusion generator {generatorVersion} is unsupported by the worker catalog.");

        int[] materials = [.. materialIds.Distinct().Order()];
        if (materials.Any(value => value <= 0 || value > _catalog.NormalSpeciesCount))
            throw new ArgumentOutOfRangeException(nameof(materialIds), "Every fusion material must be a normal species in the generated catalog.");

        WorkerState state = GetState(seed, generatorVersion);
        int pairCount = checked(materials.Length * (materials.Length + 1) / 2);
        PlayerFusionMappedPair[] mappings = new PlayerFusionMappedPair[pairCount];
        Parallel.For(0, materials.Length, new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = _maximumParallelism }, firstIndex =>
        {
            int outputIndex = PairOffset(materials.Length, firstIndex);
            for (int secondIndex = firstIndex; secondIndex < materials.Length; secondIndex++)
            {
                int first = materials[firstIndex];
                int second = materials[secondIndex];
                (int firstResult, int secondResult) = SelectResults(state, first, second);
                mappings[outputIndex++] = new PlayerFusionMappedPair(first, second, firstResult, secondResult);
            }
        });

        return mappings;
    }

    /// <summary>
    /// Maps one ordered normal-material pair using the same retained state as obtainability preparation.
    /// </summary>
    /// <param name="seed">The run seed.</param>
    /// <param name="generatorVersion">The player-fusion generator schema.</param>
    /// <param name="bodyId">The normal Body material.</param>
    /// <param name="headId">The normal Head material.</param>
    /// <returns>The numeric custom fusion result in the requested orientation.</returns>
    internal int MapOrderedPair(long seed, int generatorVersion, int bodyId, int headId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(bodyId, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bodyId, _catalog.NormalSpeciesCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(headId, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(headId, _catalog.NormalSpeciesCount);
        if (!PlayerFusionMappingWorkerCatalog.SupportsPlayerFusionGeneratorVersion(generatorVersion))
            throw new NotSupportedException($"Player-fusion generator {generatorVersion} is unsupported by the worker catalog.");

        WorkerState state = GetState(seed, generatorVersion);
        (int first, int second) = SelectResults(state, Math.Min(bodyId, headId), Math.Max(bodyId, headId));
        return bodyId <= headId ? first : second;
    }

    /// <summary>
    /// Gets the complete sorted set of custom fusions that have a playable ingredient recipe in this seed.
    /// </summary>
    /// <param name="seed">Run seed.</param>
    /// <param name="generatorVersion">Run-pinned recipe generation version.</param>
    /// <returns>Sorted backed numeric fusion identifiers.</returns>
    internal IReadOnlyList<int> RecipeSpeciesIds(long seed, int generatorVersion)
        => GetState(seed, generatorVersion).Recipes.Value.Backed;

    /// <summary>
    /// Returns the three complete immutable tables for the game-side recipe cache.
    /// </summary>
    /// <param name="seed">Run seed.</param>
    /// <returns>Forward choices, canonical material orders and reciprocal reverse identifiers.</returns>
    internal (int[] Forward, int[] Canonical, IReadOnlyList<int> Reverse) ExportRecipeTable(long seed)
    {
        WorkerState state = GetState(seed, 3);
        RecipeTable recipes = state.Recipes.Value;
        return (recipes.Forward, recipes.Canonical, state.ReversePartners);
    }

    /// <summary>
    /// Reports the global reverse-pair quality for regression tests and diagnostics.
    /// </summary>
    /// <param name="seed">The Ironmon run seed.</param>
    /// <param name="generatorVersion">The player-fusion generator schema version.</param>
    /// <returns>The pairing count, strength differences, shared-type coverage, material range width, and effective relaxation.</returns>
    internal PlayerFusionPairingAudit AuditPairing(long seed, int generatorVersion)
    {
        WorkerState state = GetState(seed, generatorVersion);
        int maximumBstDifference = state.Pairs.Max(pair => Math.Abs(pair.First.Bst - pair.Second.Bst));
        int pairsWithoutSharedType = state.Pairs.Count(pair => (pair.First.TypeMask & pair.Second.TypeMask) == 0);
        return new PlayerFusionPairingAudit(state.Pairs.Count, maximumBstDifference, pairsWithoutSharedType, state.MaximumLegalRangeWidth, state.EffectiveMaximumPairDifference, state.RelaxationSteps);
    }

    /// <summary>
    /// Returns the seed-specific global reverse partner for one custom fusion.
    /// </summary>
    /// <param name="seed">The Ironmon run seed.</param>
    /// <param name="generatorVersion">The player-fusion generator schema version.</param>
    /// <param name="resultId">The numeric custom-fusion identifier.</param>
    /// <returns>The numeric identifier of the paired reverse fusion.</returns>
    internal int ReversePartner(long seed, int generatorVersion, int resultId)
    {
        WorkerState state = GetState(seed, generatorVersion);
        if (resultId <= _catalog.NormalSpeciesCount || resultId >= state.ReversePartners.Count || state.ReversePartners[resultId] == 0)
            throw new ArgumentOutOfRangeException(nameof(resultId), "The result must belong to the paired custom-fusion pool.");

        return state.ReversePartners[resultId];
    }

    /// <summary>
    /// Resolves the reverse for an archived fusion only when its family has playable material recipes.
    /// </summary>
    /// <param name="seed">Archived seed.</param>
    /// <param name="generatorVersion">Pinned mapping version.</param>
    /// <param name="resultId">Oriented result identifier.</param>
    /// <returns>The backed reverse, or null if the requested result has no playable recipe.</returns>
    internal int? GetPlayableReversePartner(long seed, int generatorVersion, int resultId)
    {
        WorkerState state = GetState(seed, generatorVersion);
        return resultId > _catalog.NormalSpeciesCount && resultId < state.ReversePartners.Count && state.Recipes.Value.Canonical[resultId] != 0
            ? state.ReversePartners[resultId] : null;
    }

    /// <summary>
    /// Reads an already-built reverse partner without rebuilding an evicted seed or waiting for work.
    /// </summary>
    /// <param name="seed">The Ironmon run seed.</param>
    /// <param name="generatorVersion">The player-fusion generator schema version.</param>
    /// <param name="resultId">The numeric custom-fusion identifier.</param>
    /// <returns>The prepared reverse partner, or null when the state or species is unavailable.</returns>
    internal int? GetPreparedReversePartner(long seed, int generatorVersion, int resultId)
    {
        if (!_states.TryGetValue(new(seed, generatorVersion), out Lazy<WorkerState>? prepared) || !prepared.IsValueCreated)
            return null;

        WorkerState state = prepared.Value;
        if (!state.Recipes.IsValueCreated || resultId <= _catalog.NormalSpeciesCount || resultId >= state.ReversePartners.Count || state.Recipes.Value.Canonical[resultId] == 0)
            return null;

        return state.ReversePartners[resultId];
    }

    /// <summary>
    /// Gets or builds the expensive seed-specific mapping state shared by material requests and obtainability work.
    /// </summary>
    /// <param name="seed">The Ironmon run seed.</param>
    /// <param name="generatorVersion">The player-fusion generator schema version.</param>
    /// <returns>The retained deterministic mapping state.</returns>
    private WorkerState GetState(long seed, int generatorVersion)
    {
        if (!PlayerFusionMappingWorkerCatalog.SupportsPlayerFusionGeneratorVersion(generatorVersion))
            throw new NotSupportedException($"Player-fusion generator {generatorVersion} is unsupported by the worker catalog.");

        PlayerFusionStateKey key = new(seed, generatorVersion);
        Lazy<WorkerState> state = _states.GetOrAdd(key, value => new Lazy<WorkerState>(() => BuildState(value.Seed, CancellationToken.None), LazyThreadSafetyMode.ExecutionAndPublication));
        TrimStates(key);
        return state.Value;
    }

    /// <summary>
    /// Exports the complete seeded reverse pairing without enumerating material assignments.
    /// </summary>
    /// <param name="seed">The active run seed.</param>
    /// <param name="generatorVersion">The supported player-fusion generator version.</param>
    /// <returns>Base64-encoded little-endian species pairs in exact generator order and orientation.</returns>
    /// <exception cref="NotSupportedException">Thrown when the generator version has no retained implementation.</exception>
    internal string ExportReversePairing(long seed, int generatorVersion)
    {
        if (!PlayerFusionMappingWorkerCatalog.SupportsPlayerFusionGeneratorVersion(generatorVersion))
            throw new NotSupportedException($"Player-fusion generator {generatorVersion} is unsupported by the worker catalog.");

        WorkerState state = GetState(seed, generatorVersion);
        byte[] packed = new byte[checked(state.Pairs.Count * sizeof(uint) * 2)];
        for (int index = 0; index < state.Pairs.Count; index++)
        {
            TargetPair pair = state.Pairs[index];
            BinaryPrimitives.WriteUInt32LittleEndian(packed.AsSpan(index * 8, 4), (uint)pair.First.Id);
            BinaryPrimitives.WriteUInt32LittleEndian(packed.AsSpan(index * 8 + 4, 4), (uint)pair.Second.Id);
        }

        return Convert.ToBase64String(packed);
    }

    /// <summary>
    /// Exports normal-species stats already calculated for fusion preparation without rebuilding an evicted seed.
    /// </summary>
    /// <param name="seed">The active run seed.</param>
    /// <param name="generatorVersion">The player-fusion generator version identifying the retained state.</param>
    /// <returns>Identity-keyed base64 six-byte stat rows, or null when the prepared state is unavailable.</returns>
    internal IReadOnlyDictionary<string, string>? ExportPreparedBaseStats(long seed, int generatorVersion)
    {
        if (!_states.TryGetValue(new(seed, generatorVersion), out Lazy<WorkerState>? prepared) || !prepared.IsValueCreated)
            return null;

        WorkerState state = prepared.Value;
        Dictionary<string, string> rows = new(StringComparer.Ordinal);
        foreach (PlayerFusionNormalSpecies species in _catalog.NormalSpecies)
        {
            byte[] values = [.. state.Stats[species.Id].Select(value => checked((byte)value))];
            rows.Add(species.Identity, Convert.ToBase64String(values));
        }

        return rows;
    }

    /// <summary>
    /// Bounds retained seed-specific mapping state while preserving the requested entry.
    /// </summary>
    /// <param name="currentKey">The state currently being requested.</param>
    private void TrimStates(PlayerFusionStateKey currentKey)
    {
        if (_states.Count <= MaximumCachedStates)
            return;

        foreach (PlayerFusionStateKey key in _states.Keys.Where(key => key != currentKey).Take(_states.Count - MaximumCachedStates))
            _states.TryRemove(key, out _);
    }

    /// <summary>
    /// Computes the stable flat output offset for one triangular material row.
    /// </summary>
    /// <param name="materialCount">The number of distinct normal materials in the ordered input set.</param>
    /// <param name="firstIndex">The zero-based position of the row's first material.</param>
    /// <returns>The first output position for the row of unordered pairs beginning with that material.</returns>
    private static int PairOffset(int materialCount, int firstIndex)
        => checked(firstIndex * materialCount - firstIndex * (firstIndex - 1) / 2);

    /// <summary>
    /// Builds the seed-specific randomized stats, reciprocal pairs, and shared recipe calculation.
    /// </summary>
    /// <param name="seed">The Ironmon run seed.</param>
    /// <param name="cancellationToken">The token checked during species preparation and pairing.</param>
    /// <returns>The complete mapping state for the worker's validated catalog and requested seed.</returns>
    private WorkerState BuildState(long seed, CancellationToken cancellationToken)
    {
        int[][] stats = new int[_catalog.NormalSpeciesCount + 1][];
        ulong[] types = new ulong[_catalog.NormalSpeciesCount + 1];
        foreach (PlayerFusionNormalSpecies species in _catalog.NormalSpecies)
        {
            cancellationToken.ThrowIfCancellationRequested();
            stats[species.Id] = DistributeStats(seed, species);
            types[species.Id] = species.TypeMask;
        }

        TargetData[] targets = [.. _catalog.CustomFusionPool.Select(target => CreateTargetData(target, stats, seed))];
        int maximumLegalRangeWidth = MaximumFusionRangeWidth(stats);
        (TargetPair[] pairs, int effectiveMaximumPairDifference, int relaxationSteps) = BuildVersionedTargetPairs(seed, PairingSeedStream, targets, maximumLegalRangeWidth, cancellationToken);
        int maximumSpeciesId = checked(_catalog.NormalSpeciesCount * _catalog.NormalSpeciesCount + _catalog.NormalSpeciesCount);
        int[] reversePartners = new int[maximumSpeciesId + 1];
        foreach (TargetPair pair in pairs)
        {
            reversePartners[pair.First.Id] = pair.Second.Id;
            reversePartners[pair.Second.Id] = pair.First.Id;
        }

        Lazy<RecipeTable> recipes = new(() =>
        {
            int[] bst = new int[reversePartners.Length];
            ulong[] fusionTypes = new ulong[reversePartners.Length];
            foreach (TargetData target in targets)
            {
                bst[target.Id] = target.Bst;
                fusionTypes[target.Id] = target.TypeMask;
            }
            int[] totals = [.. stats.Select(values => values?.Sum() ?? 0)];
            PlayerFusionRecipeAllocator allocator = new(seed, totals, types, reversePartners, bst, fusionTypes, FusionMaterialCategories.ForTotals(totals));
            int[] forward = allocator.Allocate();
            int[] canonical = allocator.CanonicalMaterials();
            return new RecipeTable(forward, canonical, Array.AsReadOnly(Enumerable.Range(0, canonical.Length).Where(id => canonical[id] != 0).ToArray()));
        });

        return new WorkerState(stats, pairs, reversePartners, recipes, maximumLegalRangeWidth, effectiveMaximumPairDifference, relaxationSteps);
    }

    /// <summary>
    /// Creates one custom target's numeric identity, generated BST, types, and components.
    /// </summary>
    /// <param name="target">The catalog target with packed Body and Head components and a type mask.</param>
    /// <param name="stats">The generated normal-species stat arrays indexed by numeric species identifier.</param>
    /// <param name="seed">The run seed selecting each stat's fixed inheritance ratio.</param>
    /// <returns>The target's numeric identity, components, generated BST, and catalog type mask.</returns>
    private TargetData CreateTargetData(PlayerFusionTargetSpecies target, IReadOnlyList<int[]> stats, long seed)
    {
        int body = target.PackedComponents >> MaterialIdBits;
        int head = target.PackedComponents & MaterialIdMask;
        int id = checked(body * _catalog.NormalSpeciesCount + head);
        return new TargetData(id, body, head, FusionBaseStats.Total(seed, id, stats[body], stats[head], _catalog.BaseStatFormulaVersion), target.TypeMask);
    }

    /// <summary>
    /// Reproduces the Ruby base-stat distributor for one normal species.
    /// </summary>
    /// <param name="seed">The Ironmon run seed.</param>
    /// <param name="species">The normal species identity and original stats used to preserve its BST.</param>
    /// <returns>The generated HP, Attack, Defense, Special Attack, Special Defense, and Speed values.</returns>
    private static int[] DistributeStats(long seed, PlayerFusionNormalSpecies species)
    {
        const int minimumStat = 5;
        const int maximumStat = 255;
        const int weightRange = 1_000_000;
        string[] statNames = ["HP", "ATTACK", "DEFENSE", "SPECIAL_ATTACK", "SPECIAL_DEFENSE", "SPEED"];
        int total = species.Stats.Sum();
        int[] values = [.. Enumerable.Repeat(minimumStat, 6)];
        int[] capacities = [.. Enumerable.Repeat(maximumStat - minimumStat, 6)];
        ulong[] weights = [.. statNames.Select(stat => 1UL + DeterministicValue(1, seed, "base_stats", species.Identity, stat, "weight") % weightRange)];
        int remaining = total - minimumStat * 6;
        while (remaining > 0)
        {
            int[] active = [.. Enumerable.Range(0, 6).Where(index => capacities[index] > 0)];
            ulong totalWeight = active.Aggregate(0UL, (sum, index) => sum + weights[index]);
            int roundTotal = remaining;
            List<(ulong Remainder, int Index)> remainders = [];
            int distributed = 0;
            foreach (int index in active)
            {
                ulong numerator = (ulong)roundTotal * weights[index];
                int allocation = Math.Min((int)(numerator / totalWeight), capacities[index]);
                values[index] += allocation;
                capacities[index] -= allocation;
                remaining -= allocation;
                distributed += allocation;
                remainders.Add((numerator % totalWeight, index));
            }

            foreach ((ulong _, int index) in remainders.OrderByDescending(value => value.Remainder).ThenBy(value => value.Index))
            {
                if (remaining <= 0)
                    break;

                if (capacities[index] <= 0)
                    continue;

                values[index]++;
                capacities[index]--;
                remaining--;
                distributed++;
            }

            if (distributed <= 0)
                throw new InvalidOperationException($"Base-stat distribution made no progress for {species.Identity}.");
        }
        return values;
    }

    /// <summary>
    /// Applies the pinned pairing policy while retaining the original material-strength formula.
    /// </summary>
    /// <param name="seed">The Ironmon run seed.</param>
    /// <param name="generatorVersion">The retained player-fusion policy version.</param>
    /// <param name="targets">Every eligible custom result with its generated metrics and components.</param>
    /// <param name="initialMaximumPairDifference">The widest material-result interval used as the initial pairing limit.</param>
    /// <param name="cancellationToken">The token checked during roster validation and pairing.</param>
    /// <returns>The first complete pairing, its effective BST limit, and the number of five-point relaxation steps.</returns>
    private static (TargetPair[] Pairs, int EffectiveMaximumPairDifference, int RelaxationSteps) BuildVersionedTargetPairs(long seed, int generatorVersion, IReadOnlyList<TargetData> targets, int initialMaximumPairDifference, CancellationToken cancellationToken)
    {
        EnsureComponentDisjointPartnersExist(targets, cancellationToken);
        int targetSpan = targets.Max(target => target.Bst) - targets.Min(target => target.Bst);
        int minimumRequiredDifference = MinimumDisjointPairDifference(targets, cancellationToken);
        int shortfall = Math.Max(0, minimumRequiredDifference - initialMaximumPairDifference);
        int relaxationSteps = (shortfall + PairingRelaxationStep - 1) / PairingRelaxationStep;
        int maximumPairDifference = initialMaximumPairDifference;
        if (relaxationSteps > 0)
            maximumPairDifference = Math.Min(initialMaximumPairDifference + relaxationSteps * PairingRelaxationStep, targetSpan);

        while (true)
        {
            try
            {
                TargetPair[] pairs = BuildTargetPairs(seed, generatorVersion, targets, maximumPairDifference, true, cancellationToken);
                return (pairs, maximumPairDifference, relaxationSteps);
            }
            catch (StrengthPairingRetryException exception)
            {
                if (maximumPairDifference >= targetSpan)
                    throw new InvalidOperationException($"The custom fusion pool could not form complete component-disjoint reverse pairs across its full {targetSpan}-BST span.", exception);

                maximumPairDifference = Math.Min(maximumPairDifference + PairingRelaxationStep, targetSpan);
                relaxationSteps++;
            }
        }
    }

    /// <summary>
    /// Finds the smallest strength limit at which every target has at least one component-disjoint candidate.
    /// </summary>
    /// <param name="targets">The complete roster, already validated to contain a disjoint candidate for every target.</param>
    /// <param name="cancellationToken">The token checked while evaluating candidate strength buckets.</param>
    /// <returns>The largest distance from any target to its nearest disjoint candidate, in BST points.</returns>
    private static int MinimumDisjointPairDifference(IReadOnlyList<TargetData> targets, CancellationToken cancellationToken)
    {
        IGrouping<int, TargetData>[] buckets = [.. targets.GroupBy(target => target.Bst)];
        int requiredDifference = 0;
        foreach (IGrouping<int, TargetData> bucket in buckets)
        {
            IGrouping<int, TargetData>[]? otherBuckets = null;
            foreach (TargetData target in bucket)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (bucket.Any(candidate => !SharesComponent(target, candidate)))
                    continue;

                otherBuckets ??= [.. buckets.Where(other => other.Key != bucket.Key).OrderBy(other => Math.Abs(other.Key - bucket.Key))];
                IGrouping<int, TargetData> nearest = otherBuckets.First(other => other.Any(candidate => !SharesComponent(target, candidate)));
                requiredDifference = Math.Max(requiredDifference, Math.Abs(nearest.Key - bucket.Key));
            }
        }

        return requiredDifference;
    }

    /// <summary>
    /// Rejects structurally isolated targets before attempting any strength relaxation.
    /// </summary>
    /// <param name="targets">The complete custom-result roster.</param>
    /// <param name="cancellationToken">The token checked while counting component coverage.</param>
    /// <exception cref="InvalidOperationException">Thrown when a result has no component-disjoint partner anywhere in the roster.</exception>
    private static void EnsureComponentDisjointPartnersExist(IReadOnlyList<TargetData> targets, CancellationToken cancellationToken)
    {
        Dictionary<int, int> componentCounts = [];
        Dictionary<(int First, int Second), int> componentPairCounts = [];
        foreach (TargetData target in targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            componentCounts[target.BodyId] = componentCounts.GetValueOrDefault(target.BodyId) + 1;
            if (target.HeadId == target.BodyId)
                continue;

            componentCounts[target.HeadId] = componentCounts.GetValueOrDefault(target.HeadId) + 1;
            (int, int) components = (Math.Min(target.BodyId, target.HeadId), Math.Max(target.BodyId, target.HeadId));
            componentPairCounts[components] = componentPairCounts.GetValueOrDefault(components) + 1;
        }

        foreach (TargetData target in targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int overlapping = componentCounts[target.BodyId];
            if (target.HeadId != target.BodyId)
            {
                (int, int) components = (Math.Min(target.BodyId, target.HeadId), Math.Max(target.BodyId, target.HeadId));
                overlapping += componentCounts[target.HeadId] - componentPairCounts[components];
            }

            if (overlapping == targets.Count)
                throw new InvalidOperationException($"Custom fusion {target.Id} ({target.Bst} BST) has no component-disjoint reverse partner anywhere in the custom fusion pool.");
        }
    }

    /// <summary>
    /// Builds one complete global pairing at a fixed strength limit without retaining failed partial rosters.
    /// </summary>
    /// <param name="seed">The Ironmon run seed.</param>
    /// <param name="generatorVersion">The player-fusion schema used to rank targets deterministically.</param>
    /// <param name="targets">Every eligible custom fusion with its generated metrics and components.</param>
    /// <param name="maximumPairDifference">The largest permitted BST difference between reverse partners.</param>
    /// <param name="retryStrengthFailures">Whether strength failures request a version-2 retry instead of the original version-1 error.</param>
    /// <param name="cancellationToken">The token checked while constructing and validating partner eligibility.</param>
    /// <returns>The complete reverse pairs in the generator's exact order and orientation.</returns>
    private static TargetPair[] BuildTargetPairs(long seed, int generatorVersion, IReadOnlyList<TargetData> targets, int maximumPairDifference, bool retryStrengthFailures, CancellationToken cancellationToken)
    {
        int bestMaximumBstDifference = int.MaxValue;
        pairingAttempt: for (int attempt = 0; attempt < 16; attempt++)
        {
            TargetData[] ordered = [.. targets
                .OrderBy(target => target.Bst)
                .ThenBy(target => DeterministicValue(generatorVersion, seed, "player_fusion", "pairing_rank", attempt, target.Id))];
            List<TargetPair> pairs = [];
            for (int position = 0; position < ordered.Length; position += 2)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int partner = FindStrengthPartner(ordered, position, true, maximumPairDifference);
                if (partner < 0)
                    partner = FindStrengthPartner(ordered, position, false, maximumPairDifference);

                if (partner < 0)
                {
                    EnsureStrengthPartnerExists(ordered[position], targets, maximumPairDifference, cancellationToken);
                    EnsureStrengthPartnerExists(ordered[position + 1], targets, maximumPairDifference, cancellationToken);
                    bool repaired = RepairStrengthPair(pairs, ordered[position], ordered[position + 1], maximumPairDifference, cancellationToken);
                    if (repaired)
                        continue;

                    continue pairingAttempt;
                }

                (ordered[position + 1], ordered[partner]) = (ordered[partner], ordered[position + 1]);
                pairs.Add(new TargetPair(ordered[position], ordered[position + 1]));
            }

            int maximumBstDifference = pairs.Max(pair => Math.Abs(pair.First.Bst - pair.Second.Bst));
            bestMaximumBstDifference = Math.Min(bestMaximumBstDifference, maximumBstDifference);
            if (maximumBstDifference <= maximumPairDifference)
                return [.. pairs];
        }

        throw new StrengthPairingRetryException($"The custom fusion pool could not form strength-matched reverse pairs; the best maximum difference was {bestMaximumBstDifference} BST.");
    }

    /// <summary>
    /// Finds the first remaining disjoint partner within the strength limit and optional shared-type requirement.
    /// </summary>
    /// <param name="ordered">The current target order, including any earlier partner swaps.</param>
    /// <param name="position">The zero-based position of the target requiring a partner.</param>
    /// <param name="requireSharedType">Whether the partner must share at least one type with the target.</param>
    /// <param name="maximumPairDifference">The largest permitted BST difference between the two targets.</param>
    /// <returns>The eligible partner's position, or minus one when no candidate is found.</returns>
    private static int FindStrengthPartner(IReadOnlyList<TargetData> ordered, int position, bool requireSharedType, int maximumPairDifference)
    {
        TargetData first = ordered[position];
        for (int candidatePosition = position + 1; candidatePosition < ordered.Count; candidatePosition++)
        {
            TargetData second = ordered[candidatePosition];
            if (second.Bst - first.Bst > maximumPairDifference)
                break;

            if (SharesComponent(first, second))
                continue;

            if (requireSharedType && (first.TypeMask & second.TypeMask) == 0)
                continue;

            return candidatePosition;
        }
        return -1;
    }

    /// <summary>
    /// Rejects an isolated fusion before retrying repairs that cannot produce a legal partner.
    /// </summary>
    /// <param name="target">The custom fusion whose global partner eligibility must be checked.</param>
    /// <param name="targets">The complete eligible custom-fusion set.</param>
    /// <param name="maximumPairDifference">The largest permitted BST difference between reverse partners.</param>
    /// <param name="cancellationToken">The token checked while examining possible partners.</param>
    /// <exception cref="InvalidOperationException">Thrown when no component-disjoint target is within the strength limit.</exception>
    private static void EnsureStrengthPartnerExists(TargetData target, IReadOnlyList<TargetData> targets, int maximumPairDifference, CancellationToken cancellationToken)
    {
        int? nearestDifference = null;
        foreach (TargetData candidate in targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (SharesComponent(target, candidate))
                continue;

            int difference = Math.Abs(target.Bst - candidate.Bst);
            nearestDifference = Math.Min(nearestDifference ?? int.MaxValue, difference);
            if (difference <= maximumPairDifference)
                return;
        }

        string nearest = nearestDifference is int required ? $"; the nearest requires {required} BST" : string.Empty;
        throw new StrengthPairingRetryException($"Custom fusion {target.Id} ({target.Bst} BST) has no disjoint reverse partner within {maximumPairDifference} BST{nearest}.");
    }

    /// <summary>
    /// Re-pairs two blocked targets with the best compatible earlier pair.
    /// </summary>
    /// <param name="pairs">The existing ordered pairs, replaced and extended only when a repair succeeds.</param>
    /// <param name="currentFirst">The first blocked target requiring a reverse partner.</param>
    /// <param name="currentSecond">The second blocked target requiring a reverse partner.</param>
    /// <param name="maximumPairDifference">The largest permitted BST difference between reverse partners.</param>
    /// <param name="cancellationToken">The token checked during the repair search.</param>
    /// <returns>True when a direct repair or alternating-chain repair incorporates both blocked targets.</returns>
    private static bool RepairStrengthPair(List<TargetPair> pairs, TargetData currentFirst, TargetData currentSecond, int maximumPairDifference, CancellationToken cancellationToken)
    {
        ((int Distance, int TypePenalty, int PairIndex) Score, int PairIndex, TargetPair First, TargetPair Second)? best = null;
        for (int pairIndex = 0; pairIndex < pairs.Count; pairIndex++)
        {
            TargetPair previous = pairs[pairIndex];
            for (int orientation = 0; orientation < 2; orientation++)
            {
                TargetData previousFirst = orientation == 0 ? previous.First : previous.Second;
                TargetData previousSecond = orientation == 0 ? previous.Second : previous.First;
                TargetPair first = new(currentFirst, previousFirst);
                TargetPair second = new(currentSecond, previousSecond);
                if (SharesComponent(first.First, first.Second) || SharesComponent(second.First, second.Second))
                    continue;

                if (Math.Abs(first.First.Bst - first.Second.Bst) > maximumPairDifference || Math.Abs(second.First.Bst - second.Second.Bst) > maximumPairDifference)
                    continue;

                int typePenalty = ((first.First.TypeMask & first.Second.TypeMask) == 0 ? 1 : 0)
                    + ((second.First.TypeMask & second.Second.TypeMask) == 0 ? 1 : 0);

                int distance = Math.Abs(first.First.Bst - first.Second.Bst) + Math.Abs(second.First.Bst - second.Second.Bst);
                (int Distance, int TypePenalty, int PairIndex) score = (distance, typePenalty, pairIndex);
                if (best is null || score.CompareTo(best.Value.Score) < 0)
                    best = (score, pairIndex, first, second);
            }
        }

        if (best is null)
            return RepairStrengthChain(pairs, currentFirst, currentSecond, maximumPairDifference, cancellationToken);

        pairs.RemoveAt(best.Value.PairIndex);
        pairs.Add(best.Value.First);
        pairs.Add(best.Value.Second);
        return true;
    }

    /// <summary>
    /// Repairs a blocked pair through a deterministic alternating chain without relaxing strength or component eligibility.
    /// </summary>
    /// <param name="pairs">The existing ordered pairs, updated only after a complete repair chain is found.</param>
    /// <param name="currentFirst">The first blocked target that starts the repair search.</param>
    /// <param name="currentSecond">The second blocked target that must close the repair chain.</param>
    /// <param name="maximumPairDifference">The largest permitted BST difference between reverse partners.</param>
    /// <param name="cancellationToken">The token checked during the repair search.</param>
    /// <returns>True when an alternating chain incorporates both targets; otherwise false without modifying the pairs.</returns>
    private static bool RepairStrengthChain(List<TargetPair> pairs, TargetData currentFirst, TargetData currentSecond, int maximumPairDifference, CancellationToken cancellationToken)
    {
        if (pairs.Count == 0)
            return false;

        const int start = -1;
        int orientationCount = pairs.Count * 2;
        int wordCount = (orientationCount + 63) / 64;
        int maxBst = pairs.Max(pair => Math.Max(pair.First.Bst, pair.Second.Bst));
        ulong[][] atMost = [.. Enumerable.Range(0, maxBst + 2).Select(_ => new ulong[wordCount])];
        for (int orientation = 0; orientation < orientationCount; orientation++)
            atMost[Partner(orientation).Bst + 1][orientation >> 6] |= 1UL << (orientation & 63);

        for (int bound = 1; bound < atMost.Length; bound++)
        {
            for (int word = 0; word < wordCount; word++)
                atMost[bound][word] |= atMost[bound - 1][word];
        }

        // The bit positions preserve pair and orientation order. Each visited orientation leaves the search once.
        ulong[] unvisited = (ulong[])atMost[^1].Clone();
        int[] previous = new int[orientationCount];
        Queue<int> queue = new();
        queue.Enqueue(start);
        while (queue.TryDequeue(out int pathEnd))
        {
            cancellationToken.ThrowIfCancellationRequested();
            TargetData current = Displaced(pathEnd);
            ulong[] below = atMost[Math.Clamp(current.Bst - maximumPairDifference, 0, atMost.Length - 1)];
            ulong[] above = atMost[Math.Clamp(current.Bst + maximumPairDifference + 1, 0, atMost.Length - 1)];
            for (int word = 0; word < wordCount; word++)
            {
                ulong candidates = unvisited[word] & above[word] & ~below[word];
                while (candidates != 0)
                {
                    int orientation = word * 64 + BitOperations.TrailingZeroCount(candidates);
                    candidates &= candidates - 1;
                    if (SharesComponent(current, Partner(orientation)) || PathContainsPair(pathEnd, orientation / 2))
                        continue;

                    previous[orientation] = pathEnd;
                    if (StrengthPairCompatible(Displaced(orientation), currentSecond, maximumPairDifference))
                    {
                        ApplyPath(orientation);
                        return true;
                    }

                    unvisited[word] &= ~(1UL << (orientation & 63));
                    queue.Enqueue(orientation);
                }
            }
        }

        return false;

        TargetData Partner(int orientation)
        {
            TargetPair pair = pairs[orientation / 2];
            return (orientation & 1) == 0 ? pair.First : pair.Second;
        }

        TargetData Displaced(int orientation) => orientation == start ? currentFirst : Partner(orientation ^ 1);

        bool PathContainsPair(int path, int pairIndex)
        {
            for (int edge = path; edge != start; edge = previous[edge])
            {
                if (edge / 2 == pairIndex)
                    return true;
            }

            return false;
        }

        void ApplyPath(int path)
        {
            List<TargetPair> replacements = [];
            List<int> removed = [];
            for (int edge = path; edge != start; edge = previous[edge])
            {
                replacements.Add(new TargetPair(Displaced(previous[edge]), Partner(edge)));
                removed.Add(edge / 2);
            }

            TargetData last = Displaced(path);
            foreach (int pairIndex in removed.OrderDescending())
                pairs.RemoveAt(pairIndex);

            replacements.Reverse();
            pairs.AddRange(replacements);
            pairs.Add(new TargetPair(last, currentSecond));
        }
    }

    /// <summary>
    /// Determines whether a repair edge preserves the global strength and disjoint-component constraints.
    /// </summary>
    /// <param name="first">The first candidate reverse partner.</param>
    /// <param name="second">The second candidate reverse partner.</param>
    /// <param name="maximumPairDifference">The largest permitted BST difference between the candidates.</param>
    /// <returns>True when the candidates share no component and satisfy the strength limit.</returns>
    private static bool StrengthPairCompatible(TargetData first, TargetData second, int maximumPairDifference)
        => Math.Abs(first.Bst - second.Bst) <= maximumPairDifference && !SharesComponent(first, second);

    /// <summary>
    /// Determines whether two custom targets share either normal component.
    /// </summary>
    /// <param name="first">The first custom target with its Body and Head components.</param>
    /// <param name="second">The second custom target with its Body and Head components.</param>
    /// <returns>True when either component of the first target equals either component of the second.</returns>
    private static bool SharesComponent(TargetData first, TargetData second)
        => first.BodyId == second.BodyId || first.BodyId == second.HeadId || first.HeadId == second.BodyId || first.HeadId == second.HeadId;

    /// <summary>
    /// Selects both deterministic result orientations for one unordered material pair.
    /// </summary>
    /// <param name="state">The complete seed-specific mapping state.</param>
    /// <param name="firstId">The lower numeric normal-material identifier, used as Body for the first result.</param>
    /// <param name="secondId">The higher or equal normal-material identifier, used as Body for the second result.</param>
    /// <returns>The selected first result and its global reverse partner in material orientation order.</returns>
    private static (int First, int Second) SelectResults(WorkerState state, int firstId, int secondId)
    {
        int position = PairOffset(state.Stats.Count - 1, firstId - 1) + secondId - firstId;
        int result = state.Recipes.Value.Forward[position];
        return (result, state.ReversePartners[result]);
    }

    /// <summary>
    /// Calculates the inclusive player-fusion BST range from the stronger and weaker materials.
    /// </summary>
    /// <param name="firstBst">The generated BST of the first normal material.</param>
    /// <param name="secondBst">The generated BST of the second normal material.</param>
    /// <returns>The inclusive minimum and maximum permitted result BSTs.</returns>
    internal static (int Minimum, int Maximum) FusionBstRange(int firstBst, int secondBst)
    {
        int higher = Math.Max(firstBst, secondBst);
        int lower = Math.Min(firstBst, secondBst);
        int gap = higher - lower;
        int bonusBasis = Math.Min(higher, MaximumBonusBasis);
        int maximum = higher + 10 * bonusBasis / (100 + gap);
        if (gap <= GuaranteedNonWeakerGap)
            return (higher, maximum);

        int curveLoss = bonusBasis * (gap - GuaranteedNonWeakerGap) / (4 * (100 + gap));
        int loss = Math.Min(MaximumLossPoints, Math.Min(3 * higher / 20, curveLoss));
        int minimum = Math.Max(lower, higher - loss);
        return (minimum, maximum);
    }

    /// <summary>
    /// Calculates the widest legal result interval produced by any two normal-material BSTs.
    /// </summary>
    /// <param name="stats">The generated normal-species stat arrays indexed by numeric identifier, with position zero unused.</param>
    /// <returns>The largest difference between the upper and lower bounds of any material pair's legal BST range.</returns>
    private static int MaximumFusionRangeWidth(IReadOnlyList<int[]> stats)
    {
        int[] values = [.. stats.Skip(1).Where(value => value is not null).Select(value => value.Sum()).Distinct()];
        int maximum = 0;
        foreach (int first in values)
        {
            foreach (int second in values)
            {
                (int minimum, int upper) = FusionBstRange(first, second);
                maximum = Math.Max(maximum, upper - minimum);
            }
        }
        return maximum;
    }

    /// <summary>
    /// Computes a delimiter-joined deterministic FNV-1a value.
    /// </summary>
    /// <param name="parts">The ordered hash components joined with a vertical-bar delimiter.</param>
    /// <returns>The unsigned 64-bit FNV-1a hash of the joined components encoded as UTF-8.</returns>
    private static ulong DeterministicValue(params object[] parts)
        => Fnv1a(string.Join('|', parts));

    /// <summary>
    /// Computes a UTF-8 FNV-1a value from one initial state.
    /// </summary>
    /// <param name="input">The text whose UTF-8 bytes are appended to the hash state.</param>
    /// <param name="initialValue">The initial hash state, or the standard FNV-1a offset basis for a new hash.</param>
    /// <returns>The unsigned 64-bit FNV-1a state after consuming every input byte.</returns>
    private static ulong Fnv1a(string input, ulong initialValue = FnvOffsetBasis)
    {
        ulong value = initialValue;
        foreach (byte item in Encoding.UTF8.GetBytes(input))
        {
            value ^= item;
            value *= FnvPrime;
        }

        return value;
    }

    /// <summary>
    /// Holds the ordered material table and the sorted set of physically backed fusion identifiers.
    /// </summary>
    /// <remarks>
    /// Records the forward and inverse tables produced by a complete allocation for one seed.
    /// </remarks>
    /// <param name="Forward">One oriented outcome per unordered material pair.</param>
    /// <param name="Canonical">Minimum-widening ordered material recipe indexed by result.</param>
    /// <param name="Backed">All species with at least one playable recipe.</param>
    private sealed record RecipeTable(int[] Forward, int[] Canonical, IReadOnlyList<int> Backed);

    /// <summary>
    /// Stores reusable seed-specific species and mapping data.
    /// </summary>
    /// <remarks>
    /// Binds the run's generated stats and reciprocal pairing to one shared recipe calculation.
    /// </remarks>
    /// <param name="Stats">Generated stat arrays by normal identifier.</param>
    /// <param name="Pairs">Ordered reciprocal target families.</param>
    /// <param name="ReversePartners">Reverse species indexed by fusion identifier.</param>
    /// <param name="Recipes">Seed-wide allocation shared by every mapping request.</param>
    /// <param name="MaximumLegalRangeWidth">Maximum native material range width.</param>
    /// <param name="EffectiveMaximumPairDifference">Actual allowed reverse-family strength difference.</param>
    /// <param name="RelaxationSteps">Strength relaxation steps needed by this catalogue.</param>
    private sealed record WorkerState(IReadOnlyList<int[]> Stats, IReadOnlyList<TargetPair> Pairs, IReadOnlyList<int> ReversePartners, Lazy<RecipeTable> Recipes, int MaximumLegalRangeWidth, int EffectiveMaximumPairDifference, int RelaxationSteps);


    /// <summary>
    /// Identifies a failed reverse-pairing pass that can be retried at the next strength limit.
    /// </summary>
    /// <remarks>
    /// Initializes the retry signal with the reason the previous pass failed.
    /// </remarks>
    /// <param name="message">The strength-pass failure description.</param>
    private sealed class StrengthPairingRetryException(string message) : InvalidOperationException(message);

    /// <summary>
    /// Stores one custom result's seed-specific metrics and components.
    /// </summary>
    /// <remarks>
    /// Initializes a custom result with its numeric identity, ordered material components, generated BST, and catalog type mask.
    /// </remarks>
    /// <param name="Id">The numeric fusion species identifier.</param>
    /// <param name="BodyId">The body component identifier.</param>
    /// <param name="HeadId">The head component identifier.</param>
    /// <param name="Bst">The generated fusion BST.</param>
    /// <param name="TypeMask">The target's type mask.</param>
    private sealed record TargetData(int Id, int BodyId, int HeadId, int Bst, ulong TypeMask);

    /// <summary>
    /// Stores one global, reversible pair of custom fusion results.
    /// </summary>
    /// <remarks>
    /// Initializes a reverse pair in the exact order and orientation retained by the deterministic generator.
    /// </remarks>
    /// <param name="First">The first custom result.</param>
    /// <param name="Second">The result's unique global reverse partner.</param>
    private sealed record TargetPair(TargetData First, TargetData Second);



}

/// <summary>
/// Stores both custom results selected for one unordered normal-material pair.
/// </summary>
/// <remarks>
/// Initializes the deterministic mapping with numerically ordered materials and both result orientations, including the partner of a same-species result.
/// </remarks>
/// <param name="FirstMaterialId">The lower-position material identifier.</param>
/// <param name="SecondMaterialId">The upper-position material identifier.</param>
/// <param name="FirstResultId">The result when the first material is Body.</param>
/// <param name="SecondResultId">The result when the second material is Body.</param>
internal sealed record PlayerFusionMappedPair(int FirstMaterialId, int SecondMaterialId, int FirstResultId, int SecondResultId);

/// <summary>
/// Identifies one reusable seed-specific player-fusion mapping state.
/// </summary>
/// <remarks>
/// Initializes a state identity from the seed and player-fusion schema within one worker's validated catalog.
/// </remarks>
/// <param name="Seed">The Ironmon run seed.</param>
/// <param name="GeneratorVersion">The player-fusion generator schema version.</param>
internal sealed record PlayerFusionStateKey(long Seed, int GeneratorVersion);

/// <summary>
/// Summarizes the strength and type quality of one global reverse pairing.
/// </summary>
/// <remarks>
/// Initializes the audit with complete-pair quality, the material range width, and effective relaxation metadata.
/// </remarks>
/// <param name="PairCount">The number of global reverse pairs.</param>
/// <param name="MaximumBstDifference">The largest BST gap within one global reverse pair.</param>
/// <param name="PairsWithoutSharedType">The number of pairs whose results share no type.</param>
/// <param name="MaximumLegalRangeWidth">The widest result interval allowed by the material formula.</param>
/// <param name="EffectiveMaximumPairDifference">The first strength limit that produced a complete reverse pairing.</param>
/// <param name="RelaxationSteps">The number of five-point expansions, including a final span-capped expansion when needed.</param>
internal sealed record PlayerFusionPairingAudit(int PairCount, int MaximumBstDifference, int PairsWithoutSharedType, int MaximumLegalRangeWidth, int EffectiveMaximumPairDifference, int RelaxationSteps);
