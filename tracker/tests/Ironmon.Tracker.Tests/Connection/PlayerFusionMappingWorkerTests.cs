using Ironmon.Tracker.Connection.Obtainability;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;

namespace Ironmon.Tracker.Tests.Connection;

/// <summary>
/// Verifies the run-wide fusion recipe table and its integration with the game and tracker.
/// </summary>
public sealed class PlayerFusionMappingWorkerTests
{
    private const string DefaultFormSuffix = ":0";
    private const string ColdStartJobId = "cold-start-worker-job";
    private const string ColdStartRunId = "cold-start-worker-run";
    private const string DirectProofJobId = "direct-proof-job";
    private const string _nincadaObtainabilityJob = "nincada-obtainability";
    private const string _pokeBall = "POKEBALL";
    private const string FusionBodyPrefix = "B";
    private const string FusionHeadSeparator = "H";
    private const string MismatchedSourceCatalogFingerprint = "0000000000000000";
    private const string RuntimePoolEncounterJobId = "runtime-index-pool-encounters";
    private const string RuntimePoolJobId = "runtime-index-pool-worker";
    private const string WorkerRunId = "worker-run";
    private const string WildMappingKind = "wild";
    private const string IsolatedComponentFailure = "no component-disjoint reverse partner anywhere";
    private const string CompletePairingFailure = "could not form complete component-disjoint reverse pairs";

    /// <summary>
    /// Checks every shipped category against the source roster independently of the release exporter.
    /// </summary>
    [Fact]
    public void PackagedMaterialCategoriesMatchEveryNormalPair()
    {
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        int[] totals = new int[catalog.NormalSpeciesCount + 1];
        foreach (PlayerFusionNormalSpecies species in catalog.NormalSpecies)
            totals[species.Id] = species.Stats.Sum();

        int[][] groups = FusionMaterialCategories.ForTotals(totals);
        List<int>[] expected = [[], [], [], [], [], [], []];
        int row = 0;
        for (int first = 1; first < totals.Length; first++)
        {
            for (int second = first; second < totals.Length; second++)
            {
                int gap = Math.Abs(totals[first] - totals[second]);
                int group = gap switch
                {
                    <= 40 => 0,
                    <= 100 => 1,
                    <= 150 => 2,
                    <= 200 => 3,
                    <= 250 => 4,
                    <= 300 => 5,
                    _ => 6
                };
                expected[group].Add(row++);
            }
        }
        Assert.Equal(expected.Length, groups.Length);
        for (int group = 0; group < expected.Length; group++)
            Assert.Equal(expected[group], groups[group]);

        Assert.Same(groups, FusionMaterialCategories.ForTotals(totals));
        totals[1]++;
        Assert.Throws<InvalidDataException>(() => FusionMaterialCategories.ForTotals(totals));
    }

    /// <summary>
    /// Verifies the exact-tie allocation and oriented canonical recipes of two equally strong reverse families.
    /// </summary>
    [Fact]
    public void EqualStrengthFamiliesPreferAnUnusedPlayableOrientation()
    {
        int[] reverse = [0, 0, 0, 0, 8, 12, 0, 0, 4, 0, 0, 0, 5];
        int[] fusionBst = [.. reverse.Select(mate => mate == 0 ? 0 : 400)];
        ulong[] fusionTypes = [.. reverse.Select(mate => mate == 0 ? 0UL : 1UL)];
        PlayerFusionRecipeAllocator allocator = new(2026, [0, 400, 400, 400], [0, 1, 1, 1], reverse, fusionBst, fusionTypes, [[0, 1, 2, 3, 4, 5], [], [], [], [], [], []]);

        Assert.Equal([5, 5, 8, 8, 5, 5], allocator.Allocate());
        Assert.Equal([0, 0, 0, 0, (3 << 10) | 1, (1 << 10) | 1, 0, 0, (1 << 10) | 3, 0, 0, 0, (2 << 10) | 1], allocator.CanonicalMaterials());
    }

    /// <summary>
    /// Checks that a high-BST self-pair can use the existing high-material exception to retain a playable reverse.
    /// </summary>
    [Fact]
    public void HighStrengthSelfPairCanUseABackedFamilyWhenItsOriginalReverseIsUnreachable()
    {
        int[] reverse = [0, 0, 0, 4, 3, 6, 5];
        int[] fusionBst = [0, 0, 0, 755, 755, 700, 700];
        ulong[] fusionTypes = [0, 0, 0, 1, 1, 1, 1];
        PlayerFusionRecipeAllocator allocator = new(2026, [0, 720, 650], [0, 1, 1], reverse, fusionBst, fusionTypes, [[0, 2], [1], [], [], [], [], []]);

        int[] forward = allocator.Allocate();
        int[] canonical = allocator.CanonicalMaterials();
        Assert.Contains(forward[0], new[] { 5, 6 });
        Assert.All(forward, result =>
        {
            Assert.NotEqual(0, canonical[result]);
            Assert.NotEqual(0, canonical[reverse[result]]);
        });
    }

    /// <summary>
    /// Verifies the continuous range's breakpoint and both upside and downside caps.
    /// </summary>
    [Theory]
    [InlineData(700, 700, 700, 750)]
    [InlineData(600, 560, 600, 635)]
    [InlineData(600, 559, 600, 635)]
    [InlineData(600, 550, 592, 633)]
    [InlineData(600, 500, 563, 625)]
    [InlineData(600, 200, 520, 610)]
    [InlineData(600, 100, 520, 608)]
    [InlineData(300, 100, 260, 310)]
    public void FusionBstRangeMatchesContinuousRule(int firstBst, int secondBst, int expectedMinimum, int expectedMaximum)
    {
        (int minimum, int maximum) = PlayerFusionMappingWorker.FusionBstRange(firstBst, secondBst);

        Assert.Equal(expectedMinimum, minimum);
        Assert.Equal(expectedMaximum, maximum);
    }

    /// <summary>
    /// Verifies global reverse pairs remain close in strength across representative seeds.
    /// </summary>
    [Theory]
    [InlineData(1_187_411_801)]
    [InlineData(1_792_136_788)]
    [InlineData(1_689)]
    [InlineData(2_895)]
    [InlineData(116_872_428)]
    [InlineData(1_434_294_273)]
    [InlineData(1_851_036_422)]
    [InlineData(1_430_761_594)]
    public void GlobalReversePairsRemainStrengthCompatible(long seed)
    {
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        PlayerFusionMappingWorker worker = new(catalog);

        PlayerFusionPairingAudit audit = worker.AuditPairing(seed, catalog.PlayerFusionGeneratorVersion);

        Assert.Equal(catalog.CustomFusionPool.Count / 2, audit.PairCount);
        Assert.True(audit.MaximumLegalRangeWidth > 0);
        Assert.True(audit.MaximumBstDifference <= audit.EffectiveMaximumPairDifference, $"Seed {seed} has a global reverse pair differing by {audit.MaximumBstDifference} BST, while the effective pairing limit is {audit.EffectiveMaximumPairDifference} BST.");
        Assert.True(audit.PairsWithoutSharedType <= audit.PairCount / 100, $"Seed {seed} has {audit.PairsWithoutSharedType} global reverse pairs without a shared type.");
    }

    /// <summary>
    /// Verifies the tracker can consume the same generated semantic source catalog as the game.
    /// </summary>
    [Fact]
    public void ObtainabilitySourceCatalogContainsParsedSourcesAndResources()
    {
        ObtainabilitySourceCatalog catalog = ObtainabilitySourceCatalog.Load();

        Assert.Equal(1, catalog.SchemaVersion);
        Assert.Equal(16, catalog.Fingerprint.Length);
        Assert.NotEmpty(catalog.Sources);
        Assert.NotEmpty(catalog.Resources);
        Assert.Contains(catalog.Sources, source => source.MappingKind == WildMappingKind && source.MappingContext.Count > 0);
        Assert.Contains(catalog.Resources, resource => resource.Repeatable);
        Assert.Contains(catalog.Resources, resource => resource.TmGift);
    }

    /// <summary>
    /// Verifies every generated cross-runtime mapping and the explicit autogenerated-sprite exclusion.
    /// </summary>
    [Fact]
    public void MapAllMatchesRubyReferenceMappings()
    {
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        PlayerFusionMappingWorker worker = new(catalog);
        int[] materials = [.. catalog.VerificationMappings.SelectMany(mapping => new[] { mapping.FirstMaterialId, mapping.SecondMaterialId }).Distinct()];

        Dictionary<(int First, int Second), PlayerFusionMappedPair> actual = worker.MapAll(catalog.VerificationSeed, catalog.VerificationGeneratorVersion, materials)
            .ToDictionary(mapping => (mapping.FirstMaterialId, mapping.SecondMaterialId));

        Assert.Contains("japeal", catalog.ExcludedSpriteAuthors, StringComparer.OrdinalIgnoreCase);
        foreach (PlayerFusionReferenceMapping expected in catalog.VerificationMappings)
        {
            PlayerFusionMappedPair mapping = actual[(expected.FirstMaterialId, expected.SecondMaterialId)];
            Assert.Equal(expected.FirstResultId, mapping.FirstResultId);
            Assert.Equal(expected.SecondResultId, mapping.SecondResultId);
            Assert.Equal(expected.FirstResultId, worker.MapOrderedPair(catalog.VerificationSeed, catalog.VerificationGeneratorVersion, expected.FirstMaterialId, expected.SecondMaterialId));
            if (expected.FirstMaterialId != expected.SecondMaterialId)
                Assert.Equal(expected.SecondResultId, worker.MapOrderedPair(catalog.VerificationSeed, catalog.VerificationGeneratorVersion, expected.SecondMaterialId, expected.FirstMaterialId));
        }
    }

    /// <summary>
    /// Verifies the current generator completes the formerly isolated full roster deterministically without reusing components or partners.
    /// </summary>
    [Fact]
    public void AdaptivePairingCompletesIsolatedSeedWithStableReciprocalPartners()
    {
        const long seed = 1_271_448_503;
        const int generatorVersion = 3;
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        catalog = catalog.WithBaseStatFingerprint(catalog.LegacyBaseStatSourceFingerprint);
        PlayerFusionMappingWorker worker = new(catalog);

        PlayerFusionPairingAudit audit = worker.AuditPairing(seed, generatorVersion);
        string exported = worker.ExportReversePairing(seed, generatorVersion);
        byte[] pairs = Convert.FromBase64String(exported);

        Assert.Equal(catalog.CustomFusionPool.Count / 2, audit.PairCount);
        Assert.Equal(catalog.CustomFusionPool.Count * sizeof(uint), pairs.Length);
        Assert.True(audit.RelaxationSteps > 0);
        Assert.Equal(audit.MaximumLegalRangeWidth + 5 * audit.RelaxationSteps, audit.EffectiveMaximumPairDifference);
        Assert.True(audit.MaximumBstDifference <= audit.EffectiveMaximumPairDifference);
        Assert.True(audit.EffectiveMaximumPairDifference >= 97);
        HashSet<int> seen = [];
        for (int offset = 0; offset < pairs.Length; offset += 8)
        {
            int first = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(pairs.AsSpan(offset, 4)));
            int second = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(pairs.AsSpan(offset + 4, 4)));
            int firstBody = (first - 1) / catalog.NormalSpeciesCount;
            int firstHead = first - firstBody * catalog.NormalSpeciesCount;
            int secondBody = (second - 1) / catalog.NormalSpeciesCount;
            int secondHead = second - secondBody * catalog.NormalSpeciesCount;

            Assert.True(seen.Add(first));
            Assert.True(seen.Add(second));
            Assert.True(firstBody != secondBody && firstBody != secondHead && firstHead != secondBody && firstHead != secondHead);
            Assert.Equal(second, worker.ReversePartner(seed, generatorVersion, first));
            Assert.Equal(first, worker.ReversePartner(seed, generatorVersion, second));
        }

        Assert.True(seen.SetEquals(catalog.CustomFusionPool.Select(target => (target.PackedComponents >> 10) * catalog.NormalSpeciesCount + (target.PackedComponents & 0x3FF))));
        Assert.Equal(exported, new PlayerFusionMappingWorker(catalog).ExportReversePairing(seed, generatorVersion));
    }

    /// <summary>
    /// Verifies widening cannot hide a pool whose every target reuses the same component.
    /// </summary>
    [Fact]
    public void AdaptivePairingRejectsTargetsWithoutAnyDisjointPartner()
    {
        PlayerFusionMappingWorkerCatalog catalog = RuntimeCatalogForTargets([(1, 2), (1, 3), (1, 4), (1, 5)]);
        PlayerFusionMappingWorker worker = new(catalog);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => worker.AuditPairing(catalog.VerificationSeed, 3));

        Assert.Contains(IsolatedComponentFailure, error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies a structurally unmatched roster stops once its complete BST span has been searched.
    /// </summary>
    [Fact]
    public void AdaptivePairingStopsAtFullSpanWhenNoCompleteMatchingExists()
    {
        PlayerFusionMappingWorkerCatalog catalog = RuntimeCatalogForTargets([(1, 2), (3, 4), (3, 5), (3, 6)]);
        PlayerFusionMappingWorker worker = new(catalog);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => worker.AuditPairing(catalog.VerificationSeed, 3));

        Assert.Contains(CompletePairingFailure, error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies an unknown policy cannot enter pairing through diagnostic entry points.
    /// </summary>
    /// <param name="generatorVersion">The unimplemented policy identifier.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void PairingRejectsUnsupportedPolicyVersions(int generatorVersion)
    {
        PlayerFusionMappingWorker worker = new();

        Assert.Throws<NotSupportedException>(() => worker.AuditPairing(1_271_448_503, generatorVersion));
    }

    /// <summary>
    /// Verifies a migrated sprite pool can replace the embedded pool while all
    /// mapping work remains in the parallel tracker worker.
    /// </summary>
    [Fact]
    public async Task RuntimeIndexMembershipBuildsPoolSpecificParallelWorkers()
    {
        PlayerFusionMappingWorkerCatalog embedded = PlayerFusionMappingWorkerCatalog.Load();
        PlayerFusionTargetSpecies[] retained = [.. embedded.CustomFusionPool.Take(embedded.CustomFusionPool.Count - 2)];
        byte[] membership = new byte[(embedded.NormalSpeciesCount * embedded.NormalSpeciesCount + 7) / 8];
        foreach (PlayerFusionTargetSpecies target in retained)
        {
            int bodyId = target.PackedComponents >> 10;
            int headId = target.PackedComponents & 0x3FF;
            int position = (bodyId - 1) * embedded.NormalSpeciesCount + headId - 1;
            membership[position >> 3] |= (byte)(1 << (position & 7));
        }

        string fingerprint = FusionPoolFingerprint(retained);
        PlayerFusionMappingWorkerCatalog runtime = embedded.WithRuntimeFusionPool(embedded.CustomFusionPoolVersion, retained.Length, fingerprint, Convert.ToBase64String(membership));
        PlayerFusionMappingWorker mappingWorker = new(runtime);
        FusionEvolutionAssignmentWorker evolutionWorker = new(runtime);

        Assert.Equal(retained.Length, runtime.CustomFusionPool.Count);
        Assert.Equal(fingerprint, runtime.CustomFusionPoolFingerprint);
        Assert.Equal(6, mappingWorker.MapAll(runtime.VerificationSeed, runtime.PlayerFusionGeneratorVersion, [1, 4, 7]).Count);
        FusionEvolutionSourceAssignment assignment = evolutionWorker.Generate(runtime.VerificationSeed, runtime.CustomFusionPool[0].PackedComponents);
        Assert.NotNull(assignment);
        Assert.Equal(retained.Length + 2, embedded.CustomFusionPool.Count);

        int[] materials = [.. Enumerable.Range(1, runtime.NormalSpeciesCount)];
        PlayerFusionProofSpeciesPayload[] materialProofs = [.. materials.Select(id => new PlayerFusionProofSpeciesPayload
        {
            SpeciesId = id,
            Plans = [.. Enumerable.Range(1, 4).Select(pathLength => new PlayerFusionProofPlanPayload { PathLength = pathLength })]
        })];

        PlayerFusionClosureWorkPayload work = new()
        {
            JobId = RuntimePoolJobId,
            SourceCatalogFingerprint = ObtainabilitySourceCatalog.Load().Fingerprint,
            Seed = runtime.VerificationSeed,
            GeneratorVersion = runtime.PlayerFusionGeneratorVersion,
            BaseStatSourceFingerprint = runtime.BaseStatSourceFingerprint,
            CustomFusionPoolVersion = runtime.CustomFusionPoolVersion,
            CustomFusionPoolSize = runtime.CustomFusionPool.Count,
            CustomFusionPoolFingerprint = runtime.CustomFusionPoolFingerprint,
            PackedCustomFusionPool = Convert.ToBase64String(membership),
            FusionEvolutionGeneratorVersion = runtime.FusionEvolutionGeneratorVersion,
            FusionEvolutionRulesVersion = runtime.FusionEvolutionRulesVersion,
            EvolutionSourceFingerprint = runtime.EvolutionSourceFingerprint,
            EvolutionTaxonomyFingerprint = runtime.EvolutionTaxonomyFingerprint,
            EvolutionMethodFingerprint = runtime.EvolutionMethodFingerprint,
            MaterialIds = materials,
            BaseProofs = materialProofs,
            CombatIncomingProofs = materialProofs,
            FusionBodyProofs = materialProofs,
            TotalPairs = materials.Length * (materials.Length + 1) / 2
        };

        PlayerFusionMappingCoordinator coordinator = new();
        FusionAssignmentRecipePayload assignmentRecipe = new()
        {
            Seed = work.Seed,
            PlayerFusionGeneratorVersion = work.GeneratorVersion,
            GeneratorVersion = work.FusionEvolutionGeneratorVersion,
            RulesVersion = work.FusionEvolutionRulesVersion,
            SourceFingerprint = work.EvolutionSourceFingerprint,
            TaxonomyFingerprint = work.EvolutionTaxonomyFingerprint,
            MethodFingerprint = work.EvolutionMethodFingerprint,
            BaseStatSourceFingerprint = work.BaseStatSourceFingerprint,
            TargetPoolVersion = work.CustomFusionPoolVersion,
            TargetPoolSize = work.CustomFusionPoolSize,
            TargetPoolFingerprint = work.CustomFusionPoolFingerprint,
            PackedCustomFusionPool = work.PackedCustomFusionPool
        };

        Assert.True(coordinator.PrepareActiveFusionAssignments(WorkerRunId, assignmentRecipe));
        PlayerFusionClosureWorkPayload directWork = new()
        {
            JobId = RuntimePoolEncounterJobId,
            SourceCatalogFingerprint = work.SourceCatalogFingerprint,
            Seed = work.Seed,
            GeneratorVersion = work.GeneratorVersion,
            BaseStatSourceFingerprint = work.BaseStatSourceFingerprint,
            CustomFusionPoolVersion = work.CustomFusionPoolVersion,
            CustomFusionPoolSize = work.CustomFusionPoolSize,
            CustomFusionPoolFingerprint = work.CustomFusionPoolFingerprint,
            PackedCustomFusionPool = work.PackedCustomFusionPool,
            FusionEvolutionGeneratorVersion = work.FusionEvolutionGeneratorVersion,
            FusionEvolutionRulesVersion = work.FusionEvolutionRulesVersion,
            EvolutionSourceFingerprint = work.EvolutionSourceFingerprint,
            EvolutionTaxonomyFingerprint = work.EvolutionTaxonomyFingerprint,
            EvolutionMethodFingerprint = work.EvolutionMethodFingerprint,
            MaterialIds = work.MaterialIds,
            TotalPairs = work.TotalPairs,
            DirectPairOffsets = [work.TotalPairs - 1, materials.Length, 0, 1],
            DirectEncounterOnly = true
        };
        PlayerFusionClosureResultPayload directResult = await coordinator.CreateResultAsync(directWork, CancellationToken.None)
            ?? throw new InvalidOperationException("The migrated runtime-pool encounter result was not created.");

        int[] wildFusions =
        [
            mappingWorker.MapOrderedPair(runtime.VerificationSeed, runtime.PlayerFusionGeneratorVersion, materials[^1], materials[^1]),
            mappingWorker.MapOrderedPair(runtime.VerificationSeed, runtime.PlayerFusionGeneratorVersion, 2, 2),
            mappingWorker.MapOrderedPair(runtime.VerificationSeed, runtime.PlayerFusionGeneratorVersion, 1, 1),
            mappingWorker.MapOrderedPair(runtime.VerificationSeed, runtime.PlayerFusionGeneratorVersion, 1, 2),
            mappingWorker.MapOrderedPair(runtime.VerificationSeed, runtime.PlayerFusionGeneratorVersion, 2, 1)
        ];

        int[] expectedDirect = [.. wildFusions.Distinct().Order()];
        Assert.Equal(expectedDirect, directResult.DirectEncounterFusionIds);
        byte[] packed = Assert.IsType<byte[]>(directResult.PackedDirectUnfusionMaterials);
        Assert.Equal(expectedDirect.Length * sizeof(uint), packed.Length);
        int[] canonical = mappingWorker.ExportRecipeTable(runtime.VerificationSeed).Canonical;
        for (int index = 0; index < expectedDirect.Length; index++)
        {
            int code = BinaryPrimitives.ReadInt32LittleEndian(packed.AsSpan(index * sizeof(uint)));
            Assert.Equal(canonical[expectedDirect[index]], code);
            Assert.Equal(expectedDirect[index], mappingWorker.MapOrderedPair(runtime.VerificationSeed, runtime.PlayerFusionGeneratorVersion, code >> 10, code & 0x3FF));
        }

        Assert.Empty(directResult.ObtainableFusionWords);

        PlayerFusionClosureResultPayload result = await coordinator.CreateResultAsync(work, CancellationToken.None)
            ?? throw new InvalidOperationException("The migrated runtime-pool worker result was not created.");

        Assert.NotEmpty(result.ObtainableFusionWords);
        Assert.Null(result.PackedDirectUnfusionMaterials);
        Assert.True(result.ObtainableCount > materials.Length);
        Assert.Equal(0, coordinator.CachedJobCount);
    }

    /// <summary>
    /// Calculates the runtime-compatible fingerprint for an ordered custom-fusion pool.
    /// </summary>
    /// <param name="pool">The ordered custom-fusion targets to fingerprint.</param>
    /// <returns>The lowercase hexadecimal FNV-1a pool fingerprint.</returns>
    private static string FusionPoolFingerprint(IReadOnlyList<PlayerFusionTargetSpecies> pool)
    {
        const ulong offsetBasis = 14_695_981_039_346_656_037;
        const ulong prime = 1_099_511_628_211;
        ulong value = offsetBasis;
        foreach (PlayerFusionTargetSpecies target in pool)
        {
            int bodyId = target.PackedComponents >> 10;
            int headId = target.PackedComponents & 0x3FF;
            foreach (byte entry in Encoding.UTF8.GetBytes($"B{bodyId}H{headId}"))
            {
                value ^= entry;
                value = unchecked(value * prime);
            }

            value = unchecked(value * prime);
        }

        return value.ToString("x16");
    }

    /// <summary>
    /// Creates a pinned runtime roster with real normal-species metadata and explicitly selected target components.
    /// </summary>
    /// <param name="components">The ordered Body and Head identifiers defining the small roster.</param>
    /// <returns>The validated worker catalog containing only those targets.</returns>
    private static PlayerFusionMappingWorkerCatalog RuntimeCatalogForTargets(IReadOnlyList<(int Body, int Head)> components)
    {
        PlayerFusionMappingWorkerCatalog embedded = PlayerFusionMappingWorkerCatalog.Load();
        PlayerFusionTargetSpecies[] targets = [.. components.Select(pair => new PlayerFusionTargetSpecies((pair.Body << 10) | pair.Head, 0)).OrderBy(target => target.PackedComponents)];
        byte[] membership = new byte[(embedded.NormalSpeciesCount * embedded.NormalSpeciesCount + 7) / 8];
        foreach ((int body, int head) in components)
        {
            int position = (body - 1) * embedded.NormalSpeciesCount + head - 1;
            membership[position >> 3] |= (byte)(1 << (position & 7));
        }

        return embedded.WithRuntimeFusionPool(embedded.CustomFusionPoolVersion, targets.Length, FusionPoolFingerprint(targets), Convert.ToBase64String(membership));
    }

    /// <summary>
    /// Guards the representative full material workload against falling back to game-runtime-scale latency.
    /// </summary>
    [Fact]
    public void MapAllCompletesRepresentativeWorkloadWithinPrototypeBudget()
    {
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        PlayerFusionMappingWorker worker = new(catalog);
        int[] materials = [.. Enumerable.Range(1, catalog.NormalSpeciesCount)];
        Stopwatch stopwatch = Stopwatch.StartNew();

        IReadOnlyList<PlayerFusionMappedPair> mappings = worker.MapAll(catalog.VerificationSeed, catalog.PlayerFusionGeneratorVersion, materials);

        stopwatch.Stop();
        Assert.Equal(catalog.NormalSpeciesCount * (catalog.NormalSpeciesCount + 1) / 2, mappings.Count);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(15), $"Parallel player-fusion mapping took {stopwatch.Elapsed.TotalSeconds:F3} seconds.");

        Dictionary<int, int> reversePartners = [];
        foreach (PlayerFusionMappedPair mapping in mappings)
        {
            Assert.NotEqual(mapping.FirstResultId, mapping.SecondResultId);
            AssertPartner(reversePartners, mapping.FirstResultId, mapping.SecondResultId);
            AssertPartner(reversePartners, mapping.SecondResultId, mapping.FirstResultId);
        }

        PlayerFusionPairingAudit audit = worker.AuditPairing(catalog.VerificationSeed, catalog.PlayerFusionGeneratorVersion);
        Assert.Equal(catalog.CustomFusionPool.Count / 2, audit.PairCount);
        Assert.True(audit.MaximumBstDifference <= audit.EffectiveMaximumPairDifference, $"The widest global reverse pair differs by {audit.MaximumBstDifference} BST, while the effective pairing limit is {audit.EffectiveMaximumPairDifference} BST.");
        Assert.True(audit.PairsWithoutSharedType <= audit.PairCount / 100, $"{audit.PairsWithoutSharedType} global reverse pairs do not share a type.");
    }

    /// <summary>
    /// Verifies one result always has the same global reverse partner.
    /// </summary>
    private static void AssertPartner(Dictionary<int, int> partners, int resultId, int expectedPartnerId)
    {
        if (partners.TryGetValue(resultId, out int actualPartnerId))
        {
            Assert.Equal(expectedPartnerId, actualPartnerId);
        }
        else
        {
            partners.Add(resultId, expectedPartnerId);
        }
    }

    /// <summary>
    /// Verifies every mapped result exposes the same seed-specific global reverse partner as Ruby.
    /// </summary>
    [Fact]
    public void ReversePartnerMatchesRubyReferenceMapping()
    {
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        PlayerFusionMappingWorker worker = new(catalog);
        PlayerFusionReferenceMapping reference = catalog.VerificationMappings[0];

        Assert.Null(worker.GetPreparedReversePartner(catalog.VerificationSeed, catalog.VerificationGeneratorVersion, reference.FirstResultId));
        Assert.Equal(reference.SecondResultId, worker.GetPlayableReversePartner(catalog.VerificationSeed, catalog.VerificationGeneratorVersion, reference.FirstResultId));
        Assert.Equal(reference.FirstResultId, worker.ReversePartner(catalog.VerificationSeed, catalog.VerificationGeneratorVersion, reference.SecondResultId));
        Assert.Equal(reference.SecondResultId, worker.GetPreparedReversePartner(catalog.VerificationSeed, catalog.VerificationGeneratorVersion, reference.FirstResultId));
        Assert.Null(worker.GetPreparedReversePartner(catalog.VerificationSeed, catalog.VerificationGeneratorVersion, 1));
    }

    /// <summary>
    /// Verifies direct wild pairs and caught-fusion reversals remain provable when ordinary material fusion is excluded.
    /// </summary>
    [Fact]
    public async Task CoordinatorIncludesDirectAndReversedFusionProofs()
    {
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        PlayerFusionReferenceMapping directReference = catalog.VerificationMappings.First(mapping => mapping.FirstMaterialId != mapping.SecondMaterialId);
        PlayerFusionReferenceMapping caughtReference = catalog.VerificationMappings.First(mapping => mapping.FirstResultId != directReference.FirstResultId && mapping.FirstResultId != directReference.SecondResultId);
        int[] materials = [.. new[] { directReference.FirstMaterialId, directReference.SecondMaterialId }.Order()];
        PlayerFusionClosureWorkPayload directWork = new()
        {
            JobId = $"{DirectProofJobId}:encounters",
            SourceCatalogFingerprint = ObtainabilitySourceCatalog.Load().Fingerprint,
            Seed = catalog.VerificationSeed,
            GeneratorVersion = catalog.VerificationGeneratorVersion,
            BaseStatSourceFingerprint = catalog.BaseStatSourceFingerprint,
            CustomFusionPoolVersion = catalog.CustomFusionPoolVersion,
            CustomFusionPoolSize = catalog.CustomFusionPool.Count,
            CustomFusionPoolFingerprint = catalog.CustomFusionPoolFingerprint,
            FusionEvolutionGeneratorVersion = catalog.FusionEvolutionGeneratorVersion,
            FusionEvolutionRulesVersion = catalog.FusionEvolutionRulesVersion,
            EvolutionSourceFingerprint = catalog.EvolutionSourceFingerprint,
            EvolutionTaxonomyFingerprint = catalog.EvolutionTaxonomyFingerprint,
            EvolutionMethodFingerprint = catalog.EvolutionMethodFingerprint,
            MaterialIds = materials,
            TotalPairs = 3,
            DirectPairOffsets = [1],
            DirectEncounterOnly = true
        };

        byte[] packedCaught = new byte[2 * sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(packedCaught, caughtReference.FirstResultId);
        BinaryPrimitives.WriteInt32LittleEndian(packedCaught.AsSpan(sizeof(int)), 2);
        PlayerFusionProofSpeciesPayload caught = new() { SpeciesId = caughtReference.FirstResultId, Plans = [new() { PathLength = 1 }] };
        PlayerFusionClosureWorkPayload FinalWork(bool compact) => new()
        {
            JobId = DirectProofJobId,
            SourceCatalogFingerprint = ObtainabilitySourceCatalog.Load().Fingerprint,
            Seed = catalog.VerificationSeed,
            GeneratorVersion = catalog.VerificationGeneratorVersion,
            BaseStatSourceFingerprint = catalog.BaseStatSourceFingerprint,
            CustomFusionPoolVersion = catalog.CustomFusionPoolVersion,
            CustomFusionPoolSize = catalog.CustomFusionPool.Count,
            CustomFusionPoolFingerprint = catalog.CustomFusionPoolFingerprint,
            FusionEvolutionGeneratorVersion = catalog.FusionEvolutionGeneratorVersion,
            FusionEvolutionRulesVersion = catalog.FusionEvolutionRulesVersion,
            EvolutionSourceFingerprint = catalog.EvolutionSourceFingerprint,
            EvolutionTaxonomyFingerprint = catalog.EvolutionTaxonomyFingerprint,
            EvolutionMethodFingerprint = catalog.EvolutionMethodFingerprint,
            MaterialIds = materials,
            TotalPairs = 3,
            ExcludedPairOffsets = [0, 1, 2],
            CombatIncomingProofs = [],
            FusionBodyProofs = [],
            DirectPairOffsets = [1],
            ReversibleFusionIds = [caughtReference.FirstResultId],
            PackedSimpleBaseProofs = compact ? packedCaught : null,
            BaseProofs =
            [
                .. materials.Select(id => new PlayerFusionProofSpeciesPayload
                {
                    SpeciesId = id,
                    Plans = [new PlayerFusionProofPlanPayload { PathLength = 1 }]
                }),
                .. compact ? Array.Empty<PlayerFusionProofSpeciesPayload>() : [caught]
            ]
        };
        PlayerFusionMappingCoordinator coordinator = new();

        PlayerFusionClosureResultPayload directResult = await coordinator.CreateResultAsync(directWork, CancellationToken.None)
            ?? throw new InvalidOperationException("The compatible derived-encounter worker result was not created.");

        int[] expectedDirectEncounterFusions = [directReference.FirstResultId, directReference.SecondResultId];
        Array.Sort(expectedDirectEncounterFusions);
        Assert.Equal(expectedDirectEncounterFusions, directResult.DirectEncounterFusionIds);
        Assert.Empty(directResult.ObtainableFusionWords);
        Assert.Empty(directResult.PackedExecutableEvolutionEdges);
        Assert.False(directResult.IncomingHeadChecked);
        Assert.False(directResult.FusionBodyChecked);
        Assert.Equal(0, directResult.ObtainableCount);

        PlayerFusionClosureResultPayload result = await coordinator.CreateResultAsync(FinalWork(false), CancellationToken.None)
            ?? throw new InvalidOperationException("The compatible direct-proof worker result was not created.");
        PlayerFusionClosureResultPayload compactResult = await coordinator.CreateResultAsync(FinalWork(true), CancellationToken.None)
            ?? throw new InvalidOperationException("The compact direct-proof worker result was not created.");

        Assert.True(IsObtainable(result, directReference.FirstResultId));
        Assert.True(IsObtainable(result, directReference.SecondResultId));
        Assert.True(IsObtainable(result, caughtReference.SecondResultId));
        Assert.True(result.IncomingHeadChecked);
        Assert.True(result.FusionBodyChecked);
        Assert.Equal(expectedDirectEncounterFusions, result.DirectEncounterFusionIds);
        Assert.Equal(result.ObtainableCount, compactResult.ObtainableCount);
        Assert.Equal(result.ObtainableFusionWords, compactResult.ObtainableFusionWords);
        Assert.Equal(result.DirectEncounterFusionIds, compactResult.DirectEncounterFusionIds);
        Assert.Equal(result.PackedExecutableEvolutionEdges, compactResult.PackedExecutableEvolutionEdges);
        Assert.Null(compactResult.PackedDirectUnfusionMaterials);
    }

    /// <summary>
    /// Verifies mixed compact and expanded fusion proofs retain the same ownership, partner flags and stable species order.
    /// </summary>
    [Fact]
    public void CompactProofsRestoreSortedAcquisitionRows()
    {
        PlayerFusionProofSpeciesPayload normal = new() { SpeciesId = 1, Plans = [new() { PathLength = 3 }] };
        PlayerFusionProofSpeciesPayload fusion = new() { SpeciesId = 12, Plans = [new() { PathLength = 7 }] };
        byte[] packed = [15, 0, 0, 0, 9, 0, 0, 0, 10, 0, 0, 0, 2, 0, 0, 0];
        var rows = PlayerFusionMappingCoordinator.ExpandSimpleFusionProofs([normal, fusion], packed, 5, true);
        Assert.Equal([1, 10, 12, 15], rows.Select(row => row.SpeciesId));
        Assert.Equal([3, 1, 7, 4], rows.Select(row => Assert.Single(row.Plans).PathLength));
        Assert.Equal([false, false, false, true], rows.Select(row => row.PartnerOnly));
        foreach (var row in new[] { rows[1], rows[3] })
        {
            Assert.Empty(row.EntryItemCosts);
            Assert.Empty(row.Plans[0].Items);
            Assert.Empty(row.Plans[0].Constraints);
            Assert.Empty(row.Plans[0].SourceUses);
        }
    }

    /// <summary>
    /// Rejects malformed compact ownership and caught witnesses before they can enter the closure.
    /// </summary>
    [Fact]
    public void CompactProofsRejectMalformedFusionRecords()
    {
        PlayerFusionProofSpeciesPayload fused = new() { SpeciesId = 12, Plans = [new() { PathLength = 1 }] };
        Assert.Throws<InvalidDataException>(() => PlayerFusionMappingCoordinator.ExpandSimpleFusionProofs([], [10], 5, true));
        Assert.Throws<InvalidDataException>(() => PlayerFusionMappingCoordinator.ExpandSimpleFusionProofs([], [5, 0, 0, 0, 2, 0, 0, 0], 5, true));
        Assert.Throws<InvalidDataException>(() => PlayerFusionMappingCoordinator.ExpandSimpleFusionProofs([], [31, 0, 0, 0, 2, 0, 0, 0], 5, true));
        Assert.Throws<InvalidDataException>(() => PlayerFusionMappingCoordinator.ExpandSimpleFusionProofs([], [10, 0, 0, 0, 1, 0, 0, 0], 5, true));
        Assert.Throws<InvalidDataException>(() => PlayerFusionMappingCoordinator.ExpandSimpleFusionProofs([], [10, 0, 0, 0, 3, 0, 0, 0], 5, false));
        Assert.Throws<InvalidDataException>(() => PlayerFusionMappingCoordinator.ExpandSimpleFusionProofs([fused], [12, 0, 0, 0, 2, 0, 0, 0], 5, false));
    }

    /// <summary>
    /// Verifies that two obtainable Singles materials require both a retained runner with its fusion action and an independent incoming head.
    /// </summary>
    /// <param name="hasWitnessList">Whether the game provides the incoming acquisition list.</param>
    /// <param name="canAcquireHead">Whether the second material has an incoming acquisition.</param>
    /// <param name="canFuseBody">Whether an eligible route to the first material exists, or null to omit the eligible-body list.</param>
    /// <returns>A task completing after the seeded worker request has been checked.</returns>
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, null)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public async Task SinglesRequiresEligibleBodyAndIncomingHead(bool hasWitnessList, bool canAcquireHead, bool? canFuseBody)
    {
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        PlayerFusionReferenceMapping pair = catalog.VerificationMappings.First(mapping => mapping.FirstMaterialId < mapping.SecondMaterialId);
        int[] materials = [pair.FirstMaterialId, pair.SecondMaterialId];
        PlayerFusionProofSpeciesPayload[] owned = [.. materials.Select(id => new PlayerFusionProofSpeciesPayload
        {
            SpeciesId = id,
            Plans = [new PlayerFusionProofPlanPayload { PathLength = 1 }]
        })];
        PlayerFusionProofSpeciesPayload[] incoming = canAcquireHead ? [owned[1]] : [];
        PlayerFusionProofSpeciesPayload[] bodies = canFuseBody == true ? [owned[0]] : [];
        PlayerFusionClosureWorkPayload work = new()
        {
            JobId = DirectProofJobId,
            SourceCatalogFingerprint = ObtainabilitySourceCatalog.Load().Fingerprint,
            Seed = catalog.VerificationSeed,
            GeneratorVersion = catalog.VerificationGeneratorVersion,
            BaseStatSourceFingerprint = catalog.BaseStatSourceFingerprint,
            CustomFusionPoolVersion = catalog.CustomFusionPoolVersion,
            CustomFusionPoolSize = catalog.CustomFusionPool.Count,
            CustomFusionPoolFingerprint = catalog.CustomFusionPoolFingerprint,
            FusionEvolutionGeneratorVersion = catalog.FusionEvolutionGeneratorVersion,
            FusionEvolutionRulesVersion = catalog.FusionEvolutionRulesVersion,
            EvolutionSourceFingerprint = catalog.EvolutionSourceFingerprint,
            EvolutionTaxonomyFingerprint = catalog.EvolutionTaxonomyFingerprint,
            EvolutionMethodFingerprint = catalog.EvolutionMethodFingerprint,
            MaterialIds = materials,
            TotalPairs = 3,
            ExcludedPairOffsets = [0, 2],
            BaseProofs = owned,
            CombatIncomingProofs = hasWitnessList ? incoming : null,
            FusionBodyProofs = canFuseBody.HasValue ? bodies : null
        };
        PlayerFusionMappingCoordinator coordinator = new();
        PlayerFusionClosureResultPayload? result = await coordinator.CreateResultAsync(work, CancellationToken.None);

        if (!hasWitnessList || !canFuseBody.HasValue)
        {
            Assert.Null(result);
            return;
        }

        Assert.NotNull(result);
        Assert.True(result.IncomingHeadChecked);
        Assert.True(result.FusionBodyChecked);
        bool canFuse = canAcquireHead && canFuseBody.Value;
        Assert.Equal(canFuse, IsObtainable(result, pair.FirstResultId));
        Assert.NotNull(result.PackedFusionOrigins);
        Assert.Equal(canFuse ? 2 : 0, (result.PackedFusionOrigins[pair.FirstResultId >> 2] >> ((pair.FirstResultId & 3) * 2)) & 3);
        Assert.False(IsObtainable(result, pair.SecondResultId));
        Assert.Null(result.PartnerOnlyWords);
        if (!canFuse)
            Assert.Equal(materials.Length, result.ObtainableCount);
    }

    /// <summary>
    /// Checks independent acquisition routes, including a direct path which cannot afford a second evolution item.
    /// </summary>
    [Fact]
    public void FusionOriginsFollowFeasiblePathsAndPreferDirectAcquisitions()
    {
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        PlayerFusionEvolutionBranch method = catalog.EvolutionBranches.First(branch => branch.ItemOptions.Count == 1 && branch.ItemOptions[0].Length > 0);
        Dictionary<string, int> one = new() { [method.ItemOptions[0]] = 1 };
        Dictionary<string, int> none = [];
        PlayerFusionMappingCoordinator.FusionOrigins origins = new();
        int n = catalog.NormalSpeciesCount;
        origins.Direct(n + 1, one);
        origins.Created(n + 1, none);
        origins.Reversed(n + 3, none);
        origins.Reversed(n + 4, none);
        origins.Created(n + 4, none);
        origins.Direct(n + 5, none);
        origins.Reversed(n + 5, none);
        FusionEvolutionAssignedBranch edge = new(FusionComponentSide.Body, method.Identity, n + 2, 400);
        FusionEvolutionSourceAssignment evolution = new((1 << 10) | 1, 350, [edge]);

        byte[] packed = origins.Pack([evolution], null, catalog, one);

        int Origin(int id) => (packed[id >> 2] >> ((id & 3) * 2)) & 3;
        Assert.Equal(0, Origin(n + 1));
        Assert.Equal(2, Origin(n + 2));
        Assert.Equal(1, Origin(n + 3));
        Assert.Equal(3, Origin(n + 4));
        Assert.Equal(0, Origin(n + 5));
    }

    /// <summary>
    /// Verifies that the Nincada component's primary evolution is obtainable and the former bonus's encounter materials require their own acquisition.
    /// </summary>
    [Fact]
    public async Task FormerNincadaBonusRequiresAnotherAcquisition()
    {
        const long seed = 439_888_492;
        const int venonat = 48;
        const int nincada = 382;
        const int wimpod = 474;
        const int bulbasaur = 1;
        const int materialIdBits = 10;
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        PlayerFusionMappingWorker mapping = new(catalog);
        FusionEvolutionAssignmentWorker evolution = new(catalog, mapping);
        PlayerFusionMappingCoordinator coordinator = new();
        int ninsaur = bulbasaur * catalog.NormalSpeciesCount + nincada;
        FusionEvolutionSourceAssignment assignment = evolution.Generate(seed, bulbasaur << materialIdBits | nincada);
        int primary = Assert.Single(assignment.Branches, branch => branch.Side == FusionComponentSide.Head).TargetId;
        int[] directTargets =
        [
            mapping.MapOrderedPair(seed, catalog.PlayerFusionGeneratorVersion, venonat, wimpod),
            mapping.MapOrderedPair(seed, catalog.PlayerFusionGeneratorVersion, wimpod, venonat)
        ];
        Assert.DoesNotContain(primary, directTargets);

        foreach (bool wildEncounter in new[] { false, true })
        {
            PlayerFusionClosureWorkPayload work = new()
            {
                JobId = _nincadaObtainabilityJob,
                SourceCatalogFingerprint = ObtainabilitySourceCatalog.Load().Fingerprint,
                Seed = seed,
                GeneratorVersion = catalog.PlayerFusionGeneratorVersion,
                BaseStatSourceFingerprint = catalog.BaseStatSourceFingerprint,
                CustomFusionPoolVersion = catalog.CustomFusionPoolVersion,
                CustomFusionPoolSize = catalog.CustomFusionPool.Count,
                CustomFusionPoolFingerprint = catalog.CustomFusionPoolFingerprint,
                FusionEvolutionGeneratorVersion = catalog.FusionEvolutionGeneratorVersion,
                FusionEvolutionRulesVersion = catalog.FusionEvolutionRulesVersion,
                EvolutionSourceFingerprint = catalog.EvolutionSourceFingerprint,
                EvolutionTaxonomyFingerprint = catalog.EvolutionTaxonomyFingerprint,
                EvolutionMethodFingerprint = catalog.EvolutionMethodFingerprint,
                BaseProofs = [new() { SpeciesId = ninsaur, Plans = [new() { PathLength = 1 }] }],
                CombatIncomingProofs = [],
                FusionBodyProofs = [],
                ResourceSupply = new Dictionary<string, int> { [_pokeBall] = 1 },
                MaterialIds = [venonat, wimpod],
                TotalPairs = 3,
                DirectPairOffsets = wildEncounter ? [1] : []
            };

            PlayerFusionClosureResultPayload? result = await coordinator.CreateResultAsync(work, CancellationToken.None);

            Assert.NotNull(result);
            Assert.True(IsObtainable(result, primary));
            Assert.Equal(wildEncounter ? directTargets.Distinct().Order() : [], result.DirectEncounterFusionIds);
            Assert.All(directTargets, target => Assert.Equal(wildEncounter, IsObtainable(result, target)));
        }
    }

    /// <summary>
    /// Reads one numeric fusion membership bit from a compact worker result.
    /// </summary>
    /// <param name="result">The compact closure result.</param>
    /// <param name="speciesId">The numeric fusion identifier.</param>
    /// <returns>True when the result marks the fusion obtainable.</returns>
    private static bool IsObtainable(PlayerFusionClosureResultPayload result, int speciesId)
        => (result.ObtainableFusionWords[speciesId >> 5] & 1U << (speciesId & 31)) != 0;

    /// <summary>
    /// Verifies a cold full-material closure cannot deadlock with the concurrently prepared evolution index.
    /// </summary>
    [Fact]
    public async Task CoordinatorColdStartCompletesConcurrentWorkerPreparation()
    {
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        PlayerFusionMappingCoordinator coordinator = new();
        int[] materials = [.. Enumerable.Range(1, catalog.NormalSpeciesCount)];
        PlayerFusionProofSpeciesPayload[] materialProofs = [.. materials.Select(id => new PlayerFusionProofSpeciesPayload
        {
            SpeciesId = id,
            Plans = [new PlayerFusionProofPlanPayload { PathLength = 1 }]
        })];
        PlayerFusionClosureWorkPayload work = new()
        {
            JobId = ColdStartJobId,
            SourceCatalogFingerprint = ObtainabilitySourceCatalog.Load().Fingerprint,
            Seed = 1_851_036_422,
            GeneratorVersion = catalog.PlayerFusionGeneratorVersion,
            BaseStatSourceFingerprint = catalog.BaseStatSourceFingerprint,
            CustomFusionPoolVersion = catalog.CustomFusionPoolVersion,
            CustomFusionPoolSize = catalog.CustomFusionPool.Count,
            CustomFusionPoolFingerprint = catalog.CustomFusionPoolFingerprint,
            FusionEvolutionGeneratorVersion = catalog.FusionEvolutionGeneratorVersion,
            FusionEvolutionRulesVersion = catalog.FusionEvolutionRulesVersion,
            EvolutionSourceFingerprint = catalog.EvolutionSourceFingerprint,
            EvolutionTaxonomyFingerprint = catalog.EvolutionTaxonomyFingerprint,
            EvolutionMethodFingerprint = catalog.EvolutionMethodFingerprint,
            MaterialIds = materials,
            BaseProofs = materialProofs,
            CombatIncomingProofs = materialProofs,
            FusionBodyProofs = materialProofs,
            TotalPairs = materials.Length * (materials.Length + 1) / 2
        };

        FusionAssignmentRecipePayload assignmentRecipe = new()
        {
            Seed = work.Seed,
            PlayerFusionGeneratorVersion = catalog.PlayerFusionGeneratorVersion,
            GeneratorVersion = catalog.FusionEvolutionGeneratorVersion,
            RulesVersion = catalog.FusionEvolutionRulesVersion,
            SourceFingerprint = catalog.EvolutionSourceFingerprint,
            TaxonomyFingerprint = catalog.EvolutionTaxonomyFingerprint,
            MethodFingerprint = catalog.EvolutionMethodFingerprint,
            BaseStatSourceFingerprint = catalog.BaseStatSourceFingerprint,
            TargetPoolVersion = catalog.CustomFusionPoolVersion,
            TargetPoolSize = catalog.CustomFusionPool.Count,
            TargetPoolFingerprint = catalog.CustomFusionPoolFingerprint
        };

        Assert.True(coordinator.PrepareActiveFusionAssignments(ColdStartRunId, assignmentRecipe));
        PlayerFusionClosureResultPayload? result = await coordinator.CreateResultAsync(work, CancellationToken.None, ColdStartRunId).WaitAsync(TimeSpan.FromSeconds(20));

        Assert.NotNull(result);
        Assert.NotEmpty(result.ObtainableFusionWords);
        Assert.Equal(0, coordinator.CachedJobCount);

        Stopwatch pageClock = Stopwatch.StartNew();
        IReadOnlyList<AreaFusionResultPayload>? page = await coordinator.MapAreaFusionsAsync(ColdStartRunId, null,
            [new FusionMaterialAssignmentPayload { BodyId = 25, HeadId = 4 }, new FusionMaterialAssignmentPayload { BodyId = 4, HeadId = 25 }], CancellationToken.None);
        Assert.NotNull(page);
        Assert.Equal(2, page.Count);
        Assert.All(page, entry => Assert.True(IsObtainable(result, entry.SpeciesNumber)));
        Assert.NotEqual(page[0].SpeciesNumber, page[1].SpeciesNumber);
        Assert.True(pageClock.Elapsed < TimeSpan.FromSeconds(1));
        Assert.Null(await coordinator.MapAreaFusionsAsync(WorkerRunId, null, [], CancellationToken.None));
    }

    /// <summary>
    /// Verifies the tracker returns one compact final closure summary.
    /// </summary>
    [Fact]
    public async Task CoordinatorCreatesCompactClosureSummary()
    {
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        PlayerFusionMappingCoordinator coordinator = new();
        int[] materials = [.. Enumerable.Range(1, 519)];
        PlayerFusionProofSpeciesPayload[] materialProofs = [.. materials.Select(id => new PlayerFusionProofSpeciesPayload
        {
            SpeciesId = id,
            Plans = [new PlayerFusionProofPlanPayload { PathLength = 1 }]
        })];
        PlayerFusionClosureWorkPayload work = new()
        {
            JobId = "worker-batch-test",
            SourceCatalogFingerprint = ObtainabilitySourceCatalog.Load().Fingerprint,
            Seed = catalog.VerificationSeed,
            GeneratorVersion = catalog.VerificationGeneratorVersion,
            BaseStatSourceFingerprint = catalog.BaseStatSourceFingerprint,
            CustomFusionPoolVersion = catalog.CustomFusionPoolVersion,
            CustomFusionPoolSize = catalog.CustomFusionPool.Count,
            CustomFusionPoolFingerprint = catalog.CustomFusionPoolFingerprint,
            FusionEvolutionGeneratorVersion = catalog.FusionEvolutionGeneratorVersion,
            FusionEvolutionRulesVersion = catalog.FusionEvolutionRulesVersion,
            EvolutionSourceFingerprint = catalog.EvolutionSourceFingerprint,
            EvolutionTaxonomyFingerprint = catalog.EvolutionTaxonomyFingerprint,
            EvolutionMethodFingerprint = catalog.EvolutionMethodFingerprint,
            MaterialIds = materials,
            BaseProofs = materialProofs,
            CombatIncomingProofs = materialProofs,
            FusionBodyProofs = materialProofs,
            ResourceSupply = catalog.EvolutionBranches
                .SelectMany(branch => branch.ItemOptions)
                .Where(item => !string.IsNullOrEmpty(item))
                .Distinct(StringComparer.Ordinal)
                .ToDictionary(item => item, _ => 2_000, StringComparer.Ordinal),
            TotalPairs = 134_940
        };

        FusionAssignmentRecipePayload assignmentRecipe = new()
        {
            Seed = catalog.VerificationSeed,
            PlayerFusionGeneratorVersion = catalog.VerificationGeneratorVersion,
            GeneratorVersion = catalog.FusionEvolutionGeneratorVersion,
            RulesVersion = catalog.FusionEvolutionRulesVersion,
            SourceFingerprint = catalog.EvolutionSourceFingerprint,
            TaxonomyFingerprint = catalog.EvolutionTaxonomyFingerprint,
            MethodFingerprint = catalog.EvolutionMethodFingerprint,
            BaseStatSourceFingerprint = catalog.BaseStatSourceFingerprint,
            TargetPoolVersion = catalog.CustomFusionPoolVersion,
            TargetPoolSize = catalog.CustomFusionPool.Count,
            TargetPoolFingerprint = catalog.CustomFusionPoolFingerprint
        };
        Assert.True(coordinator.PrepareActiveFusionAssignments(WorkerRunId, assignmentRecipe));

        PlayerFusionReferenceMapping materialReference = catalog.VerificationMappings[0];
        int materialTargetBodyId = (materialReference.FirstResultId - 1) / catalog.NormalSpeciesCount;
        int materialTargetHeadId = materialReference.FirstResultId - materialTargetBodyId * catalog.NormalSpeciesCount;
        PlayerFusionMaterialPage? materialPage = await coordinator.GetActiveFusionMaterialAssignmentsAsync(WorkerRunId, $"{FusionBodyPrefix}{materialTargetBodyId}{FusionHeadSeparator}{materialTargetHeadId}{DefaultFormSuffix}", 0, int.MaxValue, CancellationToken.None);
        Assert.NotNull(materialPage);
        Assert.Contains(materialPage.Assignments, assignment => assignment.BodyId == materialReference.FirstMaterialId && assignment.HeadId == materialReference.SecondMaterialId);
        string materialTargetSpeciesId = $"{FusionBodyPrefix}{materialTargetBodyId}{FusionHeadSeparator}{materialTargetHeadId}{DefaultFormSuffix}";
        Assert.Equal(materialReference.SecondResultId, coordinator.GetPreparedReverseFusion(WorkerRunId, null, materialTargetSpeciesId));
        Assert.Null(coordinator.GetPreparedReverseFusion(null, null, materialTargetSpeciesId));
        Assert.Null(new PlayerFusionMappingCoordinator().GetPreparedReverseFusion(WorkerRunId, null, materialTargetSpeciesId));

        byte[]? membership = await coordinator.GetOccurrenceFusionMaterialsAsync(WorkerRunId, null, $"{FusionBodyPrefix}{materialTargetBodyId}{FusionHeadSeparator}{materialTargetHeadId}{DefaultFormSuffix}", CancellationToken.None);
        Assert.NotNull(membership);
        Assert.Equal((catalog.NormalSpeciesCount * catalog.NormalSpeciesCount + 7) / 8, membership.Length);
        int bitCount = membership.Sum(value => System.Numerics.BitOperations.PopCount((uint)value));
        Assert.Equal(materialPage.Total, bitCount);
        foreach (FusionMaterialAssignmentPayload assignment in materialPage.Assignments)
        {
            int position = (assignment.BodyId - 1) * catalog.NormalSpeciesCount + assignment.HeadId - 1;
            Assert.NotEqual(0, membership[position / 8] & (1 << (position % 8)));
        }

        Assert.Null(await coordinator.GetOccurrenceFusionMaterialsAsync(null, null, $"{FusionBodyPrefix}{materialTargetBodyId}{FusionHeadSeparator}{materialTargetHeadId}{DefaultFormSuffix}", CancellationToken.None));

        PlayerFusionEvolutionReferenceMapping reference = catalog.EvolutionVerificationMappings.First(mapping => mapping.Seed == catalog.VerificationSeed && mapping.Branches.Count > 0);
        int targetId = reference.Branches[0].TargetId;
        int targetBodyId = (targetId - 1) / catalog.NormalSpeciesCount;
        int targetHeadId = targetId - targetBodyId * catalog.NormalSpeciesCount;
        int sourceBodyId = reference.PackedSourceComponents >> 10;
        int sourceHeadId = reference.PackedSourceComponents & 0x3FF;
        int expectedSourceId = sourceBodyId * catalog.NormalSpeciesCount + sourceHeadId;
        string predecessorTarget = $"{FusionBodyPrefix}{targetBodyId}{FusionHeadSeparator}{targetHeadId}{DefaultFormSuffix}";
        Assert.False(coordinator.CanIndexFusionPredecessors(null, null, predecessorTarget));
        Assert.True(coordinator.CanIndexFusionPredecessors(WorkerRunId, null, predecessorTarget));
        IReadOnlyList<EvolutionPredecessorAssignmentPayload>? earlyPredecessorAssignments = await coordinator.GetActiveEvolutionPredecessorAssignmentsAsync(WorkerRunId, predecessorTarget, CancellationToken.None);
        Assert.NotNull(earlyPredecessorAssignments);
        Assert.Contains(earlyPredecessorAssignments, assignment => assignment.SourceId == expectedSourceId && assignment.ComponentBranchIdentity == reference.Branches[0].ComponentBranchIdentity);

        PlayerFusionClosureResultPayload foreground = await coordinator.CreateResultAsync(work, CancellationToken.None, WorkerRunId)
            ?? throw new InvalidOperationException("The compatible foreground worker result was not created.");

        Assert.NotEmpty(foreground.ObtainableFusionWords);
        Assert.NotEmpty(foreground.PackedExecutableEvolutionEdges);
        Assert.True(foreground.PackedExecutableEvolutionEdges.Length < TrackerProtocol.MaximumMessageCharacters / 2);
        Assert.True(foreground.ObtainableCount > materials.Length);
        string serialized = TrackerJson.SerializePayload(new DebugPokemonObtainabilityRequestPayload { Foreground = true, FusionClosureResult = foreground }).GetRawText();
        Assert.True(serialized.Length < TrackerProtocol.MaximumMessageCharacters, $"The complete native closure summary required {serialized.Length} characters.");
        Assert.Equal(0, coordinator.CachedJobCount);

        IReadOnlyList<EvolutionPredecessorAssignmentPayload>? predecessorAssignments = await coordinator.GetActiveEvolutionPredecessorAssignmentsAsync(WorkerRunId, $"{FusionBodyPrefix}{targetBodyId}{FusionHeadSeparator}{targetHeadId}{DefaultFormSuffix}", CancellationToken.None);
        Assert.NotNull(predecessorAssignments);
        Assert.Contains(predecessorAssignments, assignment => assignment.SourceId == expectedSourceId && assignment.ComponentBranchIdentity == reference.Branches[0].ComponentBranchIdentity);

        string incompatibleJson = TrackerJson.SerializePayload(work).GetRawText().Replace(work.SourceCatalogFingerprint, MismatchedSourceCatalogFingerprint, StringComparison.Ordinal);
        using JsonDocument incompatibleDocument = JsonDocument.Parse(incompatibleJson);
        PlayerFusionClosureWorkPayload incompatible = TrackerJson.DeserializePayload<PlayerFusionClosureWorkPayload>(incompatibleDocument.RootElement);
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.CreateResultAsync(incompatible, CancellationToken.None));
        Assert.Contains("source catalogs do not match", error.Message, StringComparison.Ordinal);
    }
}
