using Ironmon.Tracker.Connection.Obtainability;
using System.Security.Cryptography;

namespace Ironmon.Tracker.Tests.Connection;

/// <summary>
/// Verifies reciprocal combat partners and the acquisition and evolution requirements for obtaining fusions.
/// </summary>
public sealed class CombatPartnerClosureTests
{
    /// <summary>
    /// Verifies that reaching a combat partner reopens its earlier evolution branches and preserves the stone cost,
    /// starter choice, and acquisition source of the original evolution.
    /// </summary>
    [Fact]
    public void PartnerEvolutionUsesTheSameResourcesAndReopensEarlierBranches()
    {
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        PlayerFusionEvolutionBranch itemBranch = catalog.EvolutionBranches.First(b => b.ItemOptions.Count == 1 && !string.IsNullOrEmpty(b.ItemOptions[0]));
        PlayerFusionEvolutionBranch freeBranch = catalog.EvolutionBranches.First(b => b.ItemOptions.Contains(string.Empty));
        string item = itemBranch.ItemOptions[0];
        int n = catalog.NormalSpeciesCount;
        int[] partners = new int[n + 9];
        for (int id = n + 1; id < partners.Length; id++)
            partners[id] = (id - n) % 2 == 1 ? id + 1 : id - 1;

        FusionEvolutionAssignedBranch Edge(PlayerFusionEvolutionBranch branch, int target) => new(default, branch.Identity, n + target, 650);
        FusionEvolutionSourceAssignment[] graph =
        [
            new((1 << 10) + 2, 300, [Edge(freeBranch, 5), Edge(itemBranch, 7)]),
            new((1 << 10) + 3, 900, [Edge(itemBranch, 1)])
        ];

        PlayerFusionProofPlan start = new(new Dictionary<string, int>(), new Dictionary<string, string> { ["starter"] = "2" },
            new Dictionary<string, int> { ["single-source"] = 1 }, 1, 0);

        Dictionary<int, List<PlayerFusionProofPlan>> plans = new() { [n + 3] = [start] };
        Dictionary<string, int> supply = new() { [item] = 1 };
        var executable = PlayerFusionMappingCoordinator.CloseCombatPartnerEvolutions(plans, graph, supply, 1, catalog, partners);
        Assert.Equal(2, executable.Sum(source => source.Branches.Count));
        Assert.False(plans.ContainsKey(n + 7));
        PlayerFusionProofPlan result = Assert.Single(plans[n + 6]);
        Assert.Equal(1, result.Items[item]);
        Assert.Equal("2", result.Constraints["starter"]);
        Assert.Equal(1, result.SourceUses["single-source"]);
        plans.Clear();
        Assert.Empty(PlayerFusionMappingCoordinator.CloseCombatPartnerEvolutions(plans, graph, supply, 0, catalog, partners));
        Assert.Empty(plans);
    }

    /// <summary>
    /// Verifies that each fusion orientation needs a compatible independent acquisition of its head.
    /// </summary>
    [Fact]
    public void MaterialFusionNeedsACompatibleIncomingSource()
    {
        Dictionary<string, int> empty = [];
        PlayerFusionProofPlan first = new(empty, new Dictionary<string, string> { ["starter"] = "1" }, new Dictionary<string, int> { ["gift"] = 1 }, 1, 0);
        PlayerFusionProofPlan second = new(empty, new Dictionary<string, string>(), empty, 1, 1);
        PlayerFusionMappedPair mapping = new(1, 2, 801, 802);
        Dictionary<int, List<PlayerFusionProofPlan>> all = new() { [1] = [first], [2] = [second] };
        Dictionary<int, List<PlayerFusionProofPlan>> bodies = new(all);
        Dictionary<int, List<PlayerFusionProofPlan>> incoming = [];
        HashSet<int> free = [];
        long order = 2;
        PlayerFusionMappingCoordinator.AddCombatMaterialProofs(mapping, all, bodies, incoming, free, empty, ref order);
        Assert.False(all.ContainsKey(801));
        incoming.Add(2, [first]);
        PlayerFusionMappingCoordinator.AddCombatMaterialProofs(mapping, all, bodies, incoming, free, empty, ref order);
        Assert.False(all.ContainsKey(801));
        incoming[2] = [second];
        PlayerFusionMappingCoordinator.AddCombatMaterialProofs(mapping, all, bodies, incoming, free, empty, ref order);
        Assert.Equal("1", Assert.Single(all[801]).Constraints["starter"]);
        Assert.False(all.ContainsKey(802));

        incoming[1] = [first];
        PlayerFusionMappingCoordinator.AddCombatMaterialProofs(mapping, all, bodies, incoming, free, empty, ref order);
        Assert.Equal(1, Assert.Single(all[802]).SourceUses["gift"]);
    }

    /// <summary>
    /// Verifies a freely obtainable spent runner cannot pay for a fusion, while an independent body route can use its own available resources.
    /// </summary>
    [Fact]
    public void FusionRequiresTheResourcesOfAnEligibleBody()
    {
        const string stone = "MOONSTONE";
        Dictionary<string, int> empty = [];
        PlayerFusionProofPlan spent = new(empty, new Dictionary<string, string>(), empty, 1, 0);
        PlayerFusionProofPlan eligible = spent with { Items = new Dictionary<string, int> { [stone] = 1 } };
        PlayerFusionMappedPair mapping = new(1, 2, 801, 802);
        Dictionary<int, List<PlayerFusionProofPlan>> all = new() { [1] = [spent], [2] = [spent] };
        Dictionary<int, List<PlayerFusionProofPlan>> bodies = [];
        Dictionary<int, List<PlayerFusionProofPlan>> incoming = new() { [2] = [eligible] };
        Dictionary<string, int> supply = new() { [stone] = 1 };
        HashSet<int> free = [];
        long order = 2;

        PlayerFusionMappingCoordinator.AddCombatMaterialProofs(mapping, all, bodies, incoming, free, supply, ref order);
        Assert.False(all.ContainsKey(801));
        bodies[1] = [eligible];
        PlayerFusionMappingCoordinator.AddCombatMaterialProofs(mapping, all, bodies, incoming, free, supply, ref order);
        Assert.False(all.ContainsKey(801));
        supply[stone] = 2;
        PlayerFusionMappingCoordinator.AddCombatMaterialProofs(mapping, all, bodies, incoming, free, supply, ref order);
        Assert.Equal(2, Assert.Single(all[801]).Items[stone]);
        Assert.False(all.ContainsKey(802));
    }

    /// <summary>
    /// Verifies a valid material route removes exclusivity even when a free partner grant already dominates every resulting plan.
    /// </summary>
    [Fact]
    public void DominatedMaterialRouteStillCountsAsAnIndependentAcquisition()
    {
        PlayerFusionProofPlan freePlan = new(new Dictionary<string, int>(), new Dictionary<string, string>(), new Dictionary<string, int>(), 1, 0);
        PlayerFusionMappedPair mapping = new(1, 2, 801, 802);
        Dictionary<int, List<PlayerFusionProofPlan>> owned = new() { [1] = [freePlan], [801] = [freePlan], [802] = [freePlan] };
        Dictionary<int, List<PlayerFusionProofPlan>> bodies = new() { [1] = [freePlan] };
        Dictionary<int, List<PlayerFusionProofPlan>> incoming = [];
        Dictionary<int, List<IReadOnlyDictionary<string, int>>> nonPartner = [];
        HashSet<int> free = [801, 802];
        long order = 1;

        PlayerFusionMappingCoordinator.AddCombatMaterialProofs(mapping, owned, bodies, incoming, free, new Dictionary<string, int>(), ref order, nonPartner);
        Assert.Empty(nonPartner);
        incoming[2] = [freePlan];
        PlayerFusionMappingCoordinator.AddCombatMaterialProofs(mapping, owned, bodies, incoming, free, new Dictionary<string, int>(), ref order, nonPartner);
        Assert.Equal(801, Assert.Single(nonPartner.Keys));
        Assert.Same(freePlan, Assert.Single(owned[801]));
    }

    /// <summary>
    /// Verifies that entering a target's pair and evolving back cannot prove first acquisition, and a separate route must afford the whole sequence.
    /// </summary>
    [Fact]
    public void FirstAcquisitionExcludesThePairAndChecksWholePathCosts()
    {
        var catalog = PlayerFusionMappingWorkerCatalog.Load();
        int n = catalog.NormalSpeciesCount;
        int[] partners = new int[n + 7];
        for (int i = 1; i <= 6; i++)
            partners[n + i] = n + (i % 2 == 0 ? i - 1 : i + 1);

        var stone = catalog.EvolutionBranches.First(branch => branch.ItemOptions.Count == 1 && branch.ItemOptions[0].Length > 0);
        var free = catalog.EvolutionBranches.First(branch => branch.ItemOptions.Contains(string.Empty));
        string item = stone.ItemOptions[0];
        IReadOnlyDictionary<string, int> noItems = new Dictionary<string, int>();
        Dictionary<int, List<IReadOnlyDictionary<string, int>>> entries = new()
        {
            [n + 1] = [noItems],
            [n + 3] = [new Dictionary<string, int> { [item] = 1 }]
        };
        FusionEvolutionAssignedBranch Edge(PlayerFusionEvolutionBranch method, int target) => new(default, method.Identity, n + target, 650);
        FusionEvolutionSourceAssignment[] graph =
        [
            new((1 << 10) + 1, 300, [Edge(free, 2), Edge(free, 3)]),
            new((1 << 10) + 3, 350, [Edge(stone, 2), Edge(stone, 6)])
        ];

        Dictionary<string, int> supply = new() { [item] = 1 };
        var independent = PlayerFusionMappingCoordinator.IndependentEvolutionEntries(entries, graph, partners, catalog, supply);
        Assert.DoesNotContain(n + 2, independent);
        Assert.Contains(n + 6, independent);
        supply[item] = 2;
        Assert.Contains(n + 2, PlayerFusionMappingCoordinator.IndependentEvolutionEntries(entries, graph, partners, catalog, supply));
    }

    /// <summary>
    /// Verifies that every fusion in the catalog has a reciprocal partner after decoding the packed table
    /// and that decoding rejects an incorrect SHA-256 digest.
    /// </summary>
    [Fact]
    public void PackedTableIsReciprocalAndRejectsWrongDigest()
    {
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        int count = catalog.NormalSpeciesCount;
        int[] ids = [.. catalog.CustomFusionPool.Select(e => (e.PackedComponents >> 10) * count + (e.PackedComponents & 0x3FF)).Order()];
        byte[] data = new byte[ids.Length * 3 / 2];
        for (int i = 1, pos = 0; i < ids.Length; i += 2)
        {
            int mate = ids[i];
            data[pos++] = (byte)mate;
            data[pos++] = (byte)(mate >> 8);
            data[pos++] = (byte)(mate >> 16);
        }

        string packed = Convert.ToBase64String(data);
        var request = new CombatPartnerWorkPayload { Version = 2, Pairs = packed, Sha256 = Convert.ToHexString(SHA256.HashData(data)) };
        int[] partners = PlayerFusionMappingCoordinator.DecodeCombatPartners(request, count, ids);
        Assert.All(ids, id => Assert.Equal(id, partners[partners[id]]));
        Assert.Throws<InvalidDataException>(() => PlayerFusionMappingCoordinator.DecodeCombatPartners(new CombatPartnerWorkPayload { Version = 1, Pairs = packed, Sha256 = request.Sha256 }, count, ids));
        Assert.Throws<InvalidDataException>(() => PlayerFusionMappingCoordinator.DecodeCombatPartners(new CombatPartnerWorkPayload { Version = 2, Pairs = packed, Sha256 = "bad" }, count, ids));
    }
}
