using Ironmon.Tracker.App.Components.Lookup.Areas;
using Ironmon.Tracker.Protocol.Live;
using Ironmon.Tracker.Protocol.Lookup;
using Ironmon.Tracker.Protocol.Pokemon;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Tests.Lookup;

/// <summary>
/// Exercises generated encounter previews through the components used by active and archived runs.
/// </summary>
public sealed partial class PokemonResearchTests
{
    private const string _encounterSlot = "encounter:1:0:Land:0";
    private const string _encounterId = "B624H152:0";
    private const string _encounterPartnerId = "B152H624:0";
    private const string _toggleEncounterSpecies = "ToggleSpecies";
    private const string _quickAttack = "Quick Attack";
    private const string _wingAttack = "Wing Attack";
    private const string _seenMove = "Previously seen move";
    private const string _expandedPartnerLabel = "class=\"encounter-partner-caption\">Partner on catch</span>";
    private const string _hiddenBadge = "<span class=\"encounter-hidden-ability\">Hidden</span>";
    private const string _hiddenAbility = _abilityName + @"\s*" + _hiddenBadge;
    private const string _buttonEnd = "</button>";
    private const string _captureDirectory = "IRONMON_PRISM_CAPTURE";
    private const string _abilityCapture = "encounter-abilities.html";
    private const string _fusionCapture = "fusion-{0}-{1}.html";

    /// <summary>
    /// Exercises the compact fusion header together with a battle set that fills two ability rows.
    /// </summary>
    /// <param name="weighted">Whether the game supplies a partner draw for live controls.</param>
    /// <returns>Completion after checking the collapsed and expanded row.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CompactFusionRetainsSourceWhenSixAbilitiesExpand(bool weighted)
    {
        const string origin = "standard_cross";
        const string environment = "grass";
        const string firstTable = "LandMorning";
        const string secondTable = "WaterNight";
        const string entryId = $"encounter_fusion:1:{origin}:0:{firstTable}:2:0:{secondTable}:3";
        string[] abilities = ["Overgrow", "Aerilate", "Contrary", "Air Lock", "Static", "Adaptability"];
        string[] moves = ["Feint Attack", "Mystical Fire", "Fury Swipes", "Heat Wave"];
        AreaEncounterFusionEntryPayload fusion = new()
        {
            EntryId = entryId, Origin = origin, Environment = environment, FirstEncounterType = firstTable,
            FirstSlot = 2, SecondEncounterType = secondTable, SecondSlot = 3, FusionChancePercent = 5, SpeciesId = _encounterId,
            SpeciesName = _speciesName, MinimumLevel = 3, MaximumLevel = 4, DetailsRevealed = true, Encountered = true
        };
        AreaEncounterBattleSetsPayload sets = new()
        {
            Wild = new()
            {
                Abilities = [.. abilities.Select(name => new AbilitySnapshot { Id = name, Name = name, Description = _description })],
                HiddenAbilityIds = abilities[2..],
                Moves = [.. moves.Select(EncounterMove)],
                MoveSets = [new() { Levels = [3], MoveIds = moves }, new() { Levels = [4], MoveIds = moves[1..] }]
            }
        };
        EncounterControlState state = new() { Rows = new Dictionary<string, EncounterRowOdds> { [entryId] = new() { Partner = 16, Chance = 4 } } };
        await RenderAsync<AreaEncounterRow>(new()
        {
            [nameof(AreaEncounterRow.Fusion)] = fusion,
            [nameof(AreaEncounterRow.Compact)] = true,
            [nameof(AreaEncounterRow.BattleSets)] = sets,
            [nameof(AreaEncounterRow.State)] = weighted ? state : null
        }, false, async (component, html) =>
        {
            foreach (bool expanded in new[] { false, true })
            {
                if (expanded)
                    await InvokeAsync(component, _toggleEncounterSpecies, _encounterId);
                string markup = System.Net.WebUtility.HtmlDecode(html());
                Assert.Contains(weighted ? "Morning grass #2 → Night water #3" : "Morning grass #2 + Night water #3", markup);
                Assert.Equal(expanded ? 4 : 0, markup.Split(_hiddenBadge).Length - 1);
                if (expanded)
                {
                    Assert.All(abilities, name => Assert.Contains(name, markup));
                    AssertStartingMoves(markup, moves);
                }
                if (Environment.GetEnvironmentVariable(_captureDirectory) is { Length: > 0 } directory)
                    await File.WriteAllTextAsync(Path.Combine(directory, string.Format(_fusionCapture, weighted, expanded)), html());
            }
        });
    }

    /// <summary>
    /// Checks that only the hidden ability among three revealed abilities gets the inline label.
    /// </summary>
    /// <returns>Completion after rendering the encounter battle set.</returns>
    [Fact]
    public async Task HiddenAbilityLabelStaysInsideItsOwnButton()
    {
        const string hidden = "Long Reach";
        const string first = "Aroma Veil";
        const string second = "Mummy";
        AreaEncounterSpecies species = new(_encounterId, _speciesName, null, 4, 6, true)
        {
            BattleSet = new()
            {
                Abilities =
                [
                    new() { Id = first, Name = first, Description = _description },
                    new() { Id = second, Name = second, Description = _description },
                    new() { Id = hidden, Name = hidden, Description = _description }
                ],
                HiddenAbilityIds = [hidden]
            }
        };
        await RenderAsync<EncounterBattleSet>(new() { [nameof(EncounterBattleSet.Pokemon)] = species }, false, async (_, html) =>
        {
            string button = Assert.Single(html().Split(_buttonEnd), part => part.Contains(_hiddenBadge));
            Assert.Contains(hidden, button);
            if (Environment.GetEnvironmentVariable(_captureDirectory) is { Length: > 0 } directory)
                await File.WriteAllTextAsync(Path.Combine(directory, _abilityCapture), html());
        });
    }

    /// <summary>
    /// Opens the generated wild or partner set without diagnostics and keeps an undisclosed row concealed.
    /// </summary>
    /// <param name="derived">Whether the displayed row is a derived fusion.</param>
    /// <param name="revealed">Whether the game has disclosed the row.</param>
    /// <returns>Completion after checking disclosure and both detail actions.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task EncounterDiscoveryUnlocksOnlyTheSelectedBattleSet(bool derived, bool revealed)
    {
        AreaEncounterEntryPayload row = new() { EntryId = _encounterSlot, EncounterType = "Land", SpeciesId = _encounterId, SpeciesName = _speciesName, IndependentFusion = true, MinimumLevel = 3, MaximumLevel = 4, DetailsRevealed = revealed, Encountered = revealed };
        AreaEncounterFusionEntryPayload fusion = new() { EntryId = _encounterSlot, Origin = "standard", Environment = "grass", FirstEncounterType = "Land", SecondEncounterType = "Land", SpeciesId = _encounterId, SpeciesName = _speciesName, MinimumLevel = 3, MaximumLevel = 4, DetailsRevealed = revealed, Encountered = revealed };
        PokemonRelationSnapshot partner = new() { SpeciesId = _encounterPartnerId, SpeciesName = _partnerName, Label = _partnerLabel };
        AreaEncounterBattleSetsPayload sets = new()
        {
            Wild = new() { Moves = [EncounterMove(_quickAttack)], MoveSets = [new() { Levels = [3, 4], MoveIds = [_quickAttack] }], Abilities = [new() { Id = _abilityId, Name = _abilityName, Description = _description }], HiddenAbilityIds = [_abilityId], UnrevealedAbilityCount = 1 },
            Partner = new() { Moves = [EncounterMove(_wingAttack)], MoveSets = [new() { Levels = [3, 4], MoveIds = [_wingAttack] }], Abilities = [new() { Id = _originalId, Name = _originalName, Description = _description }] }
        };

        AreaEncounterSpecies? opened = null;
        EncounterBattleSet? preview = null;
        await RenderAsync<AreaEncounterRow>(new()
        {
            [nameof(AreaEncounterRow.Encounter)] = derived ? null : row,
            [nameof(AreaEncounterRow.Fusion)] = derived ? fusion : null,
            [nameof(AreaEncounterRow.CatchPartner)] = partner,
            [nameof(AreaEncounterRow.BattleSets)] = sets,
            [nameof(AreaEncounterRow.PokemonSelected)] = EventCallback.Factory.Create<AreaEncounterSpecies>(this, species => opened = species)
        }, false, async (component, html) =>
        {
            Assert.Null(preview);
            Assert.Contains("Lv. 3–4", System.Net.WebUtility.HtmlDecode(html()));
            await InvokeAsync(component, _toggleEncounterSpecies, _encounterId);
            if (!revealed)
            {
                Assert.Null(preview);
                Assert.DoesNotContain(_quickAttack, html());
                Assert.DoesNotContain(_abilityName, html());
                Assert.DoesNotContain(_partnerName, html());
                Assert.DoesNotContain(_partnerRow, html());
                Assert.DoesNotContain("encounter-species-toggle", html());
                return;
            }

            Assert.Contains("Starting moves", html());
            Assert.DoesNotContain("Encounter level", html());
            Assert.Contains(_expandedPartnerLabel, html());
            Assert.Matches(_hiddenAbility, html());
            Assert.Contains("Unrevealed", html());
            Assert.Contains(_quickAttack, html());
            Assert.DoesNotContain(_wingAttack, html());
            Assert.DoesNotContain(_seenMove, html());
            Assert.DoesNotContain("role=\"alert\"", html());
            await preview!.PokemonSelected.InvokeAsync(preview.Pokemon);
            Assert.Equal(_encounterId, opened!.SpeciesId);
            Assert.Same(sets.Wild, opened.BattleSet);

            await InvokeAsync(component, _toggleEncounterSpecies, _encounterPartnerId);
            Assert.Contains(_originalName, html());
            Assert.Contains(_wingAttack, html());
            Assert.DoesNotContain(_abilityName, html());
            Assert.DoesNotContain(_hiddenBadge, html());
            Assert.DoesNotContain(_quickAttack, html());
            Assert.DoesNotContain("Unrevealed", html());
            await preview!.PokemonSelected.InvokeAsync(preview.Pokemon);
            Assert.Equal(_encounterPartnerId, opened!.SpeciesId);
            Assert.True(opened.Partner);
            Assert.Same(sets.Partner, opened.BattleSet);
            Assert.Equal(4, opened.MaximumLevel);
            await InvokeAsync(component, _toggleEncounterSpecies, _encounterPartnerId);
            Assert.DoesNotContain("Starting moves", html());
        }, created: component =>
        {
            if (component is EncounterBattleSet set)
                preview = set;
        }, prepareKnowledge: knowledge =>
        {
            knowledge.SelectRun("encounter-run");
            knowledge.ObserveEnemyMove(null, new EnemyMoveUsedPayload { EnemyId = _encounterSlot, SpeciesId = _encounterId, Move = EncounterMove(_seenMove) });
        });
    }

    /// <summary>
    /// Shows one starting moveset per attainable battle level in the encounter and partner previews.
    /// </summary>
    /// <param name="partner">Whether the preview describes a wild catch's partner.</param>
    /// <returns>Completion after checking the level range and each displayed starting set.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EncounterLevelSelectorShowsOneStartingMoveset(bool partner)
    {
        const string first = "Whirlwind";
        const string second = "Ice Punch";
        const string third = "Thunder Shock";
        const string fourth = "Wild Charge";
        const string replacement = "Slam";
        AreaEncounterSpecies member = new("CHINGLING:0", "Chingling", null, 3, 4, false, partner)
        {
            BattleSet = new()
            {
                Moves = [.. new[] { replacement, fourth, first, third, second }.Select(EncounterMove)],
                MoveSets =
                [
                    new() { Levels = [3], MoveIds = [first, second, third, fourth] },
                    new() { Levels = [4], MoveIds = [second, third, fourth, replacement] }
                ],
                UnrevealedAbilityCount = 2
            }
        };

        await RenderAsync<EncounterBattleSet>(new() { [nameof(EncounterBattleSet.Pokemon)] = member }, false, async (component, html) =>
        {
            string initial = System.Net.WebUtility.HtmlDecode(html());
            Assert.Contains("Lv. 3–4", initial);
            Assert.Contains(">Lv. 3</option>", initial);
            Assert.Contains(">Lv. 4</option>", initial);
            Assert.Equal(2, initial.Split("</option>").Length - 1);
            Assert.Equal(2, initial.Split("class=\"encounter-unrevealed-ability\"").Length - 1);
            AssertStartingMoves(initial, first, second, third, fourth);

            await InvokeAsync(component, "SelectLevel", 4);
            Assert.Equal(1, html().Split("</select>").Length - 1);
            AssertStartingMoves(html(), second, third, fourth, replacement);
        });
    }

    /// <summary>
    /// Verifies the exact count and relative order of moves in the rendered preview.
    /// </summary>
    /// <param name="markup">The current encounter preview.</param>
    /// <param name="names">The expected names in battle slot order.</param>
    private static void AssertStartingMoves(string markup, params string[] names)
    {
        string[] slots = markup.Split("class=\"tracker-base-lookup-battle-move ");
        Assert.Equal(names.Length, slots.Length - 1);
        for (int i = 0; i < names.Length; i++)
            Assert.Contains($"<strong>{names[i]}</strong>", slots[i + 1]);
    }

    /// <summary>
    /// Creates distinct moves for the two encounter members and previous observations.
    /// </summary>
    /// <param name="name">The move's visible name and fixture identifier.</param>
    /// <returns>The move in the same presentation format supplied by the game.</returns>
    private static ObservedMoveSnapshot EncounterMove(string name)
        => new() { Id = name, Name = name, Type = _normalType, Source = string.Empty, Origin = string.Empty };
}
