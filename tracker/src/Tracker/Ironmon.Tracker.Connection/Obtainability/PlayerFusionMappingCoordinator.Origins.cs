namespace Ironmon.Tracker.Connection.Obtainability;

internal sealed partial class PlayerFusionMappingCoordinator
{
    /// <summary>
    /// Keeps the least item costs per acquisition method separately from the bounded ownership proofs.
    /// A cheap reversal must not erase a valid direct catch or a second way to make the same fusion.
    /// </summary>
    internal sealed class FusionOrigins
    {
        private readonly Dictionary<int, List<IReadOnlyDictionary<string, int>>> _direct = [];
        private readonly Dictionary<int, List<IReadOnlyDictionary<string, int>>> _reversed = [];
        private readonly Dictionary<int, List<IReadOnlyDictionary<string, int>>> _created = [];

        /// <summary>
        /// Records a catch, gift or other acquisition that does not require a transformation.
        /// </summary>
        /// <param name="id">The fusion number.</param>
        /// <param name="items">The items consumed by this route.</param>
        internal void Direct(int id, IReadOnlyDictionary<string, int> items)
            => RetainItemCost(_direct, id, items);

        /// <summary>
        /// Records an immediate reversal of a caught fusion.
        /// </summary>
        /// <param name="id">The fusion number after reversal.</param>
        /// <param name="items">The items consumed by this route.</param>
        internal void Reversed(int id, IReadOnlyDictionary<string, int> items)
            => RetainItemCost(_reversed, id, items);

        /// <summary>
        /// Records a compatible pair of retained and incoming materials.
        /// </summary>
        /// <param name="id">The player fusion number.</param>
        /// <param name="items">The items consumed by this route.</param>
        internal void Created(int id, IReadOnlyDictionary<string, int> items)
            => RetainItemCost(_created, id, items);

        /// <summary>
        /// Determines whether another player recipe could change the target or any descendant's label.
        /// </summary>
        /// <param name="id">The target number.</param>
        /// <returns>Whether an item-free direct or player-created route already covers it.</returns>
        internal bool CoversCreation(int id)
        {
            return _direct.TryGetValue(id, out var direct) && direct[0].Count == 0
            || _created.TryGetValue(id, out var created) && created[0].Count == 0;
        }

        /// <summary>
        /// Propagates each origin through executable branches, retaining cumulative item costs and
        /// sharing a route with its combat partner. A direct route always takes precedence.
        /// </summary>
        /// <param name="assignments">The already validated executable evolution branches.</param>
        /// <param name="partners">The reciprocal combat partners, if enabled.</param>
        /// <param name="catalog">The run's generation catalog.</param>
        /// <param name="supply">The available evolution item quantities.</param>
        /// <returns>Two bits per fusion number. Bit zero denotes reversal and bit one denotes player fusion.</returns>
        internal byte[] Pack(IReadOnlyList<FusionEvolutionSourceAssignment> assignments, int[]? partners, PlayerFusionMappingWorkerCatalog catalog, IReadOnlyDictionary<string, int> supply)
        {
            int n = catalog.NormalSpeciesCount;
            var branches = assignments.ToDictionary(a => (a.PackedSourceComponents >> 10) * n + (a.PackedSourceComponents & 0x3FF), a => a.Branches);
            var methods = catalog.EvolutionBranches.ToDictionary(b => b.Identity, b => b.ItemOptions, StringComparer.Ordinal);
            byte[] result = new byte[((n * n + n) >> 2) + 1];
            Propagate(_direct);
            Propagate(_reversed);
            Propagate(_created);
            Mark(_reversed.Keys, 1);
            Mark(_created.Keys, 2);
            return result;

            void Mark(IEnumerable<int> ids, int value)
            {
                foreach (int id in ids)
                {
                    if (!_direct.ContainsKey(id))
                        result[id >> 2] |= (byte)(value << ((id & 3) * 2));
                }
            }

            void Propagate(Dictionary<int, List<IReadOnlyDictionary<string, int>>> costs)
            {
                Queue<(int Species, IReadOnlyDictionary<string, int> Used)> pending = new();
                foreach ((int id, var alternatives) in costs)
                {
                    if (partners is not null || branches.ContainsKey(id))
                    {
                        foreach (var used in alternatives)
                            pending.Enqueue((id, used));
                    }
                }

                while (pending.TryDequeue(out var route))
                {
                    if (partners is not null)
                        Offer(partners[route.Species], route.Used);

                    if (!branches.TryGetValue(route.Species, out var edges))
                        continue;

                    foreach (var edge in edges)
                    {
                        foreach (string item in methods[edge.ComponentBranchIdentity])
                        {
                            if (item.Length == 0)
                            {
                                Offer(edge.TargetId, route.Used);
                                continue;
                            }

                            int count = route.Used.GetValueOrDefault(item) + 1;
                            if (count <= supply.GetValueOrDefault(item))
                                Offer(edge.TargetId, new Dictionary<string, int>(route.Used, StringComparer.Ordinal) { [item] = count });
                        }
                    }
                }

                void Offer(int target, IReadOnlyDictionary<string, int> used)
                {
                    if (RetainItemCost(costs, target, used))
                        pending.Enqueue((target, used));
                }
            }
        }
    }
}
