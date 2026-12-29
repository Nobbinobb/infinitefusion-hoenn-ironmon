using System.Security.Cryptography;

namespace Ironmon.Tracker.Connection.Obtainability;

/// <remarks>
/// In Experimental Doubles, obtaining a fusion also makes its combat partner available.
/// Both species inherit the item costs and choices required to reach that pair.
/// </remarks>
internal sealed partial class PlayerFusionMappingCoordinator
{
    private const int _combatPartnerWorkVersion = 2;
    private static readonly IReadOnlyDictionary<string, int> _emptyItemCost = new Dictionary<string, int>();

    /// <summary>
    /// Validates and decodes the reciprocal combat partners for every fusion in the run's pinned pool.
    /// </summary>
    /// <param name="source">The versioned Base64 pairing data and SHA-256 digest supplied by the game.</param>
    /// <param name="count">The number of normal species used in fusion identifiers.</param>
    /// <param name="pool">The ascending species IDs with playable recipes in this seed.</param>
    /// <returns>An array indexed by species ID, containing the partner's species ID for each eligible fusion and zero elsewhere.</returns>
    /// <exception cref="InvalidDataException">The table has an unsupported version, its length or checksum is invalid, or its pairs fail to cover the pool exactly once.</exception>
    /// <exception cref="FormatException">The pairing data has invalid Base64 encoding.</exception>
    internal static int[] DecodeCombatPartners(CombatPartnerWorkPayload source, int count, IReadOnlyList<int> pool)
    {
        if (source.Version != _combatPartnerWorkVersion || pool.Count % 2 != 0 || source.Pairs.Length != (pool.Count * 3 / 2 + 2) / 3 * 4)
            throw new InvalidDataException("Unsupported combat partner table version or length.");

        byte[] bytes = Convert.FromBase64String(source.Pairs);
        if (bytes.Length != pool.Count * 3 / 2 || !Convert.ToHexString(SHA256.HashData(bytes)).Equals(source.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Combat partner table checksum mismatch.");

        int[] map = new int[checked(count * (count + 1) + 1)];
        foreach (int id in pool)
            map[id] = -1;

        int offset = 0;
        foreach (int id in pool)
        {
            if (map[id] > 0)
                continue;
            if (offset > bytes.Length - 3)
                throw new InvalidDataException("The combat partner table ends before its pool.");
            int other = bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16;
            offset += 3;
            if (other <= id || other >= map.Length || map[other] != -1)
                throw new InvalidDataException("The combat partner is outside the available reciprocal pool.");
            map[id] = other;
            map[other] = id;
        }

        return map;
    }

    /// <summary>
    /// Records fusion results obtainable by combining a retained runner with a compatible incoming acquisition.
    /// </summary>
    /// <param name="mapping">The two material species and the fusion result for each orientation.</param>
    /// <param name="all">The general obtainability plans by species ID, updated with the resulting fusion plans.</param>
    /// <param name="bodies">The retained runner plans whose fusion action is still available.</param>
    /// <param name="incoming">The proof plans by species ID for Pokémon that can be acquired as the second material.</param>
    /// <param name="free">The species IDs already proven obtainable without items, restricted choices or limited sources. Newly proven results are added.</param>
    /// <param name="supply">The run-wide evolution item quantities available to the combined plan.</param>
    /// <param name="nextOrder">The next proof order to assign, advanced for each compatible combination examined.</param>
    /// <param name="nonPartner">The optional set of species obtainable through a non-partner action, even if an earlier proof dominates the material plan.</param>
    /// <param name="origins">The optional acquisition costs retained independently for display.</param>
    internal static void AddCombatMaterialProofs(PlayerFusionMappedPair mapping, Dictionary<int, List<PlayerFusionProofPlan>> all,
        Dictionary<int, List<PlayerFusionProofPlan>> bodies, Dictionary<int, List<PlayerFusionProofPlan>> incoming, HashSet<int> free, IReadOnlyDictionary<string, int> supply,
        ref long nextOrder, Dictionary<int, List<IReadOnlyDictionary<string, int>>>? nonPartner = null, FusionOrigins? origins = null)
    {
        long order = nextOrder;
        Combine(mapping.FirstMaterialId, mapping.SecondMaterialId, mapping.FirstResultId);
        if (mapping.FirstMaterialId != mapping.SecondMaterialId)
            Combine(mapping.SecondMaterialId, mapping.FirstMaterialId, mapping.SecondResultId);

        nextOrder = order;

        void Combine(int ownedId, int caughtId, int target)
        {
            if (!bodies.TryGetValue(ownedId, out List<PlayerFusionProofPlan>? owned) || !incoming.TryGetValue(caughtId, out List<PlayerFusionProofPlan>? acquired))
                return;

            foreach (PlayerFusionProofPlan first in owned)
            {
                foreach (PlayerFusionProofPlan second in acquired)
                {
                    bool covered = free.Contains(target) && (nonPartner is null || nonPartner.TryGetValue(target, out var costs) && costs[0].Count == 0);
                    if (covered && (origins is null || origins.CoversCreation(target)))
                        return;

                    if (!MaterialPlansCompatible(first, second, supply))
                        continue;

                    var items = MergeCounts(first.Items, second.Items);
                    origins?.Created(target, items);
                    if (covered)
                        continue;

                    Dictionary<string, string> constraints = new(first.Constraints, StringComparer.Ordinal);
                    foreach ((string key, string value) in second.Constraints)
                        constraints[key] = value;

                    PlayerFusionProofPlan fused = new(items, constraints, MergeCounts(first.SourceUses, second.SourceUses),
                        checked(first.PathLength + second.PathLength + 1), order++);

                    if (nonPartner is not null)
                        RetainItemCost(nonPartner, target, fused.Items);
                    if (!free.Contains(target))
                        AddPlan(all, target, fused);

                    if (fused.Items.Count == 0 && constraints.Count == 0 && fused.SourceUses.Count == 0)
                        free.Add(target);
                }
            }
        }
    }

    /// <summary>
    /// Retains a nondominated evolution-item cost for reaching one species or pair.
    /// </summary>
    /// <param name="costs">The alternative costs indexed by species or pair.</param>
    /// <param name="id">The key for the alternatives.</param>
    /// <param name="candidate">The item counts consumed by this route.</param>
    /// <returns>Whether the new cost can enable an additional route.</returns>
    private static bool RetainItemCost(Dictionary<int, List<IReadOnlyDictionary<string, int>>> costs, int id, IReadOnlyDictionary<string, int> candidate)
    {
        if (!costs.TryGetValue(id, out List<IReadOnlyDictionary<string, int>>? previous))
            costs[id] = previous = [];
        else if (previous.Any(prior => prior.All(item => item.Value <= candidate.GetValueOrDefault(item.Key))))
            return false;

        previous.RemoveAll(prior => candidate.All(item => item.Value <= prior.GetValueOrDefault(item.Key)));
        previous.Add(candidate);
        return true;
    }

    /// <summary>
    /// Finds acquisitions possible before either member of the target's reciprocal pair has been owned.
    /// Each reverse path carries its cumulative evolution costs back to a single feasible material or encounter proof.
    /// </summary>
    /// <param name="entries">The item costs of each valid starting acquisition, before fusion evolution or partner grants.</param>
    /// <param name="assignments">The generated evolution branches that have at least one feasible witness.</param>
    /// <param name="partners">The reciprocal combat partner by numeric fusion identifier.</param>
    /// <param name="catalog">The pinned component catalog with each evolution method's item options.</param>
    /// <param name="supply">The run's available evolution items.</param>
    /// <returns>All independent entries and species first obtainable through a valid evolution.</returns>
    internal static HashSet<int> IndependentEvolutionEntries(Dictionary<int, List<IReadOnlyDictionary<string, int>>> entries, IReadOnlyList<FusionEvolutionSourceAssignment> assignments, int[] partners, PlayerFusionMappingWorkerCatalog catalog, IReadOnlyDictionary<string, int> supply)
    {
        int speciesCount = catalog.NormalSpeciesCount;
        Dictionary<int, List<IReadOnlyDictionary<string, int>>> roots = [];
        foreach ((int id, List<IReadOnlyDictionary<string, int>> costs) in entries)
        {
            if (id > speciesCount)
            {
                foreach (IReadOnlyDictionary<string, int> cost in costs)
                    RetainItemCost(roots, Math.Min(id, partners[id]), cost);
            }
        }

        var methods = catalog.EvolutionBranches.ToDictionary(branch => branch.Identity, branch => branch.ItemOptions, StringComparer.Ordinal);
        Dictionary<int, HashSet<(int Pair, string Item)>> incoming = [];
        foreach (FusionEvolutionSourceAssignment source in assignments)
        {
            int id = (source.PackedSourceComponents >> 10) * speciesCount + (source.PackedSourceComponents & 0x3FF);
            int sourcePair = Math.Min(id, partners[id]);
            foreach (FusionEvolutionAssignedBranch branch in source.Branches)
            {
                if (!incoming.TryGetValue(branch.TargetId, out var predecessors))
                    incoming[branch.TargetId] = predecessors = [];
                foreach (string item in methods[branch.ComponentBranchIdentity])
                    predecessors.Add((sourcePair, item));
            }
        }

        HashSet<int> independent = [.. entries.Keys];
        Dictionary<int, List<IReadOnlyDictionary<string, int>>> visited = [];
        Stack<(int Pair, IReadOnlyDictionary<string, int> Used)> pending = new();
        foreach (int target in incoming.Keys)
        {
            if (independent.Contains(target))
                continue;

            int excluded = Math.Min(target, partners[target]);
            visited.Clear();
            pending.Clear();
            AddPredecessors(target, excluded, _emptyItemCost);
            while (pending.TryPop(out var step))
            {
                if (roots.TryGetValue(step.Pair, out var seeds) && seeds.Any(seed => seed.All(item => item.Value <= supply.GetValueOrDefault(item.Key) - step.Used.GetValueOrDefault(item.Key))))
                {
                    independent.Add(target);
                    break;
                }

                AddPredecessors(step.Pair, excluded, step.Used);
                AddPredecessors(partners[step.Pair], excluded, step.Used);
            }
        }
        return independent;

        void AddPredecessors(int species, int excluded, IReadOnlyDictionary<string, int> used)
        {
            if (!incoming.TryGetValue(species, out var predecessors))
                return;

            foreach ((int pair, string item) in predecessors)
            {
                if (pair == excluded)
                    continue;
                IReadOnlyDictionary<string, int> next = used;
                if (item.Length > 0)
                {
                    int count = used.GetValueOrDefault(item) + 1;
                    if (count > supply.GetValueOrDefault(item))
                        continue;
                    next = new Dictionary<string, int>(used, StringComparer.Ordinal) { [item] = count };
                }
                if (RetainItemCost(visited, pair, next))
                    pending.Push((pair, next));
            }
        }
    }

    /// <summary>
    /// Follows fusion evolutions and partner grants until no newly retained proof can unlock another evolution.
    /// </summary>
    /// <param name="plans">The acquisition proofs by species ID, updated with reachable evolution targets and their partners.</param>
    /// <param name="assignments">The run's generated evolution branches grouped by source fusion.</param>
    /// <param name="supply">The run-wide quantities of evolution items available to each proof.</param>
    /// <param name="order">The first order to assign to a newly derived proof.</param>
    /// <param name="catalog">The worker catalog containing the component evolution branches and their item options.</param>
    /// <param name="partners">The reciprocal partner map indexed by fusion species ID.</param>
    /// <returns>The source assignments with at least one executable branch, each containing only its executable branches.</returns>
    /// <exception cref="InvalidDataException">An evolution refers to an unknown component branch, or a reachable fusion has no entry in the partner map.</exception>
    internal static IReadOnlyList<FusionEvolutionSourceAssignment> CloseCombatPartnerEvolutions(Dictionary<int, List<PlayerFusionProofPlan>> plans,
        IReadOnlyList<FusionEvolutionSourceAssignment> assignments, IReadOnlyDictionary<string, int> supply, long order,
        PlayerFusionMappingWorkerCatalog catalog, int[] partners)
    {
        int n = catalog.NormalSpeciesCount;
        Dictionary<int, FusionEvolutionSourceAssignment> bySource = assignments.ToDictionary(a => (a.PackedSourceComponents >> 10) * n + (a.PackedSourceComponents & 0x3FF));
        Dictionary<string, PlayerFusionEvolutionBranch> branches = catalog.EvolutionBranches.ToDictionary(b => b.Identity, StringComparer.Ordinal);
        Queue<int> queue = new();
        HashSet<int> queued = [];
        HashSet<(int Source, FusionEvolutionAssignedBranch Branch)> executable = [];
        foreach (int id in plans.Keys.ToArray())
        {
            if (id <= n)
                continue;

            Enqueue(id);
            foreach (PlayerFusionProofPlan proof in plans[id].ToArray())
                GrantPartner(id, proof);
        }
        while (queue.TryDequeue(out int id))
        {
            queued.Remove(id);
            foreach (FusionEvolutionAssignedBranch edge in bySource[id].Branches)
            {
                PlayerFusionEvolutionBranch branch = branches.GetValueOrDefault(edge.ComponentBranchIdentity)
                    ?? throw new InvalidDataException("A combat partner evolution references an unknown branch.");

                foreach (PlayerFusionProofPlan source in plans[id].ToArray())
                {
                    foreach (string item in branch.ItemOptions)
                    {
                        PlayerFusionProofPlan? evolved = EvolvePlan(source, item, supply, order);
                        if (evolved is null)
                            continue;

                        order++;
                        executable.Add((id, edge));
                        if (AddPlan(plans, edge.TargetId, evolved))
                        {
                            Enqueue(edge.TargetId);
                            GrantPartner(edge.TargetId, evolved);
                        }
                    }
                }
            }
        }

        List<FusionEvolutionSourceAssignment> result = [];
        foreach ((int id, FusionEvolutionSourceAssignment assignment) in bySource)
        {
            FusionEvolutionAssignedBranch[] allowed = [.. assignment.Branches.Where(b => executable.Contains((id, b)))];
            if (allowed.Length > 0)
                result.Add(assignment with { Branches = allowed });
        }

        return result;

        void Enqueue(int id)
        {
            if (bySource.ContainsKey(id) && queued.Add(id))
                queue.Enqueue(id);
        }

        void GrantPartner(int id, PlayerFusionProofPlan proof)
        {
            if (id >= partners.Length || partners[id] <= 0)
                throw new InvalidDataException("A fusion proof references a species outside its combat partner pool.");

            int mate = partners[id];
            PlayerFusionProofPlan grant = proof with { PathLength = checked(proof.PathLength + 1), Order = order++ };
            if (AddPlan(plans, mate, grant))
                Enqueue(mate);
        }
    }
}
