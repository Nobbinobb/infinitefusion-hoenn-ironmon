using Ironmon.Tracker.App.Components.Common.Moves;
using Ironmon.Tracker.App.Components.Common.Sprites;
using Ironmon.Tracker.App.Components.Enemy;
using Ironmon.Tracker.App.Components.Player;
using Ironmon.Tracker.Connection.Knowledge;
using Ironmon.Tracker.Connection.RunState;
using Ironmon.Tracker.Protocol.Connection;
using Ironmon.Tracker.Protocol.Live;
using Ironmon.Tracker.Protocol.Pokemon;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Resources;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace Ironmon.Tracker.App.Tests.Sprites;

/// <summary>
/// Verifies exact visual-component ownership, legacy fallback, and one shared sprite viewer.
/// </summary>
public sealed class FusionSpriteComponentsTests
{
    private const string _fixtureFolder = "ironmon-fusion-sprite-tests";
    private const string _spritePath = "Graphics/CustomBattlers/local_sprites/IronmonTracker/custom-94-6-a.png";
    private const string _indexedMainSprite = "Graphics/CustomBattlers/local_sprites/indexed/94/94.6.png";
    private const string _generatedSprite = "Graphics/CustomBattlers/local_sprites/IronmonTracker/autogen-94-6-main.png";
    private const string _creditList = "Data/sprites/Sprite_Credits.csv";
    private const string _proofSuffix = ".credit-sha256";
    private const string _alternateArtist = "alternate artist & collaborator";
    private const string _alternateCredit = "<p class=\"tracker-base-sprite-caption\">Sprite by <b>" + _alternateArtist + "</b></p>";
    private const string _mainArtist = "main artist";
    private const string _headPath = "Graphics/head.png";
    private const string _bodyPath = "Graphics/body.png";
    private const string _metadataFolder = "Graphics/CustomBattlers/local_sprites/IronmonTracker";
    private const string _metadataPrefix = "components-";
    private const string _metadataExtension = ".json";
    private const string _headName = "Gengar";
    private const string _bodyName = "Charizard";
    private const string _fusionName = "Genzard";
    private const string _nickname = "Thunderstorm";
    private const string _recipeIdentity = "B1H2:0";
    private const string _pokemonId = "visual-sprite-player";
    private const string _gender = "male";
    private const string _status = "NONE";
    private const string _ability = "Cursed Body";
    private const string _dialogMarkup = "role=\"dialog\"";
    private const string _componentsMarkup = "tracker-base-fusion-components";
    private const string _selectMethod = "SelectImage";
    private const string _renderMethod = "StateHasChanged";
    private const string _resourceName = "Ironmon.Tracker.App.Resources.Localization.TrackerResources";
    private const string _culture = "en-US";
    private const string _outsidePath = "../outside.png";
    private const string _spriteOpenMethod = "OpenDialog";
    private const string _speciesMarkup = "<p class=\"tracker-base-species\">";
    private const string _badgeMarkup = "tracker-base-badge-art";
    private const string _headAltMarkup = "alt=\"Gengar\"";
    private const string _bodyAltMarkup = "alt=\"Charizard\"";
    private const string _matchupRow = "<span class=\"matchup-values\">";
    private const string _moveStats = "<div class=\"move-stats\">";
    private const string _matchupDetails = "<span class=\"matchup-details\">";
    private const string _matchupSectionEnd = "</section>";
    private const string _hpCaption = "<div class=\"tracker-base-hp-caption\">";
    private const string _hpCaptionEnd = "</div>";
    private const string _conditionBadge = "class=\"condition-badge\"";
    private const string _poison = "POISON";
    private const string _poisonBadge = "data-status=\"POISON\"";
    private const string _confusionBadge = "data-status=\"CONFUSION\"";
    private const string _hiddenStatus = "<span class=\"tracker-sr-only\">Status hidden</span>";

    /// <summary>
    /// Loads displayed head/body metadata independently of a gameplay fusion identity.
    /// </summary>
    /// <returns>A task that completes after the renamed player's rendered identity and badge assertions.</returns>
    [Fact]
    public async Task RenamedPlayerShowsVisualComponentsAndPreservesItsNickname()
    {
        using SpriteFixture fixture = new();
        await RenderAsync<PlayerCard>(fixture, new() { [nameof(PlayerCard.Player)] = Player(), [nameof(PlayerCard.GameRoot)] = fixture.Root }, async (_, html, _) =>
        {
            string rendered = WebUtility.HtmlDecode(html());
            Assert.Contains(_nickname, rendered);
            Assert.Contains(_headName + " + " + _bodyName, rendered);
            Assert.Contains(_componentsMarkup, rendered);
            Assert.DoesNotContain(_speciesMarkup + _fusionName, rendered);
            Assert.Contains(_fusionName, rendered);
            Assert.Equal(8, rendered.Split(_badgeMarkup).Length - 1);
            await Task.CompletedTask;
        });
    }

    /// <summary>
    /// Distinguishes two identically named runners, including two of the same species after a debug swap.
    /// </summary>
    [Fact]
    public void MatchingNicknamesHaveDistinctTeamAndItemLabels()
    {
        PlayerPokemonSnapshot first = Player();
        PlayerPokemonSnapshot second = Player();
        ProductionLocalizer text = new();
        PlayerRosterSnapshot roster = new() { Members = [first, second] };
        Assert.Equal($"{_nickname} · {_fusionName} · slot 1", RosterMemberLabel.Format(roster, first, text));
        Assert.Equal($"{_nickname} · {_fusionName} · slot 2", RosterMemberLabel.Format(roster, second, text));
        Assert.Equal(_nickname, RosterMemberLabel.Format(new() { Members = [first] }, first, text));
    }

    /// <summary>
    /// Keeps the original species/level line for unavailable legacy metadata.
    /// </summary>
    /// <returns>A task that completes after the fallback identity assertions.</returns>
    [Fact]
    public async Task LegacySpriteRetainsOriginalSpeciesLine()
    {
        using SpriteFixture fixture = new();
        File.Delete(fixture.MetadataPath);
        await RenderAsync<PlayerCard>(fixture, new() { [nameof(PlayerCard.Player)] = Player(), [nameof(PlayerCard.GameRoot)] = fixture.Root }, async (_, html, _) =>
        {
            string rendered = WebUtility.HtmlDecode(html());
            Assert.DoesNotContain(_componentsMarkup, rendered);
            Assert.Contains(_speciesMarkup + _fusionName, rendered);
            await Task.CompletedTask;
        });
    }

    /// <summary>
    /// Reserves both name lines for unnicknamed players, including older blank nicknames.
    /// </summary>
    /// <param name="nickname">The original species name or a blank nickname.</param>
    /// <returns>A task that completes after rendering both name lines.</returns>
    [Theory]
    [InlineData(_bodyName)]
    [InlineData("")]
    public async Task UnnicknamedPlayerShowsSpeciesOnBothLines(string nickname)
    {
        using SpriteFixture fixture = new();
        PlayerPokemonSnapshot player = new()
        {
            PokemonId = _bodyName, SpeciesId = _bodyName, Nickname = nickname, SpeciesName = _bodyName,
            SpritePath = _bodyPath, Gender = _gender, Status = _status, Ability = _ability, Level = 32, Healing = new()
        };
        await RenderAsync<PlayerCard>(fixture, new() { [nameof(PlayerCard.Player)] = player, [nameof(PlayerCard.GameRoot)] = fixture.Root }, (_, html, _) =>
        {
            string rendered = WebUtility.HtmlDecode(html());
            Assert.Contains($">{_bodyName}</h2>", rendered);
            Assert.Contains(_speciesMarkup + _bodyName, rendered);
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Switches enlarged components in one dialog while retaining the original request.
    /// </summary>
    /// <returns>A task that completes after opening, switching, and closing the shared viewer.</returns>
    [Fact]
    public async Task SharedViewerSwitchesImagesWithoutOpeningAnotherDialog()
    {
        using SpriteFixture fixture = new();
        fixture.WriteCredits();
        string sprite = Path.Combine(fixture.Root, _spritePath);
        File.WriteAllText(sprite + _proofSuffix, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(sprite))));
        await RenderAsync<PokemonSpriteDialogHost>(fixture, [], async (host, html, service) =>
        {
            service.Open(LocalSpriteLoader.Load(fixture.Root, _spritePath)!, _fusionName, 288, fixture.Root, _spritePath, PokemonSpritePart.Head);
            PokemonSpriteDialogRequest request = service.Current!;
            await host.InvokeRenderAsync();
            Assert.Equal(3, request.Images.Count);
            Assert.Equal(1, html().Split(_dialogMarkup).Length - 1);
            Assert.Contains(_headAltMarkup, html());
            Assert.Contains($"title=\"Sprite by {_alternateArtist}\"", WebUtility.HtmlDecode(html()));
            Assert.DoesNotContain(_alternateCredit, WebUtility.HtmlDecode(html()));
            typeof(PokemonSpriteDialogHost).GetMethod(_selectMethod, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(host.Component, [PokemonSpritePart.Body]);
            await host.InvokeRenderAsync();
            Assert.Same(request, service.Current);
            Assert.Equal(1, html().Split(_dialogMarkup).Length - 1);
            Assert.Contains(_bodyAltMarkup, html());
            Assert.DoesNotContain(_alternateCredit, WebUtility.HtmlDecode(html()));
            typeof(PokemonSpriteDialogHost).GetMethod(_selectMethod, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(host.Component, [PokemonSpritePart.Fusion]);
            await host.InvokeRenderAsync();
            Assert.Contains(_alternateCredit, WebUtility.HtmlDecode(html()));
            Assert.DoesNotContain(_mainArtist, html());
            service.Close();
            await host.InvokeRenderAsync();
            Assert.DoesNotContain(_dialogMarkup, html());
        });
    }

    /// <summary>
    /// Credits a directly installed image and excludes generated images and unconfirmed cached renders.
    /// </summary>
    [Fact]
    public void CreditRequiresTheExactInstalledOrConfirmedCachedImage()
    {
        using SpriteFixture fixture = new();
        fixture.WriteCredits();
        string installed = Path.Combine(fixture.Root, _indexedMainSprite);
        Directory.CreateDirectory(Path.GetDirectoryName(installed)!);
        File.Copy(Path.Combine(fixture.Root, _spritePath), installed);
        string generated = Path.Combine(fixture.Root, _generatedSprite);
        File.Copy(installed, generated);
        string source = LocalSpriteLoader.Load(fixture.Root, _indexedMainSprite)!;
        Assert.Equal(_mainArtist, LocalSpriteArtistLoader.Load(fixture.Root, _indexedMainSprite, source));
        Assert.Null(LocalSpriteArtistLoader.Load(fixture.Root, _generatedSprite, source));
        Assert.Null(LocalSpriteArtistLoader.Load(fixture.Root, _spritePath, source));
        File.WriteAllText(Path.Combine(fixture.Root, _spritePath) + _proofSuffix, new string('0', 64));
        Assert.Null(LocalSpriteArtistLoader.Load(fixture.Root, _spritePath, source));
        File.Delete(Path.Combine(fixture.Root, _creditList));
        Assert.Null(LocalSpriteArtistLoader.Load(fixture.Root, _indexedMainSprite, source));
    }

    /// <summary>
    /// Retains the original one-image viewer without component metadata.
    /// </summary>
    [Fact]
    public void MissingMetadataDoesNotInventComponents()
    {
        using SpriteFixture fixture = new();
        File.Delete(fixture.MetadataPath);
        PokemonSpriteDialogService service = new();
        service.Open(LocalSpriteLoader.Load(fixture.Root, _spritePath)!, _fusionName, 288, fixture.Root, _spritePath);
        Assert.Single(service.Current!.Images);
    }

    /// <summary>
    /// Rejects a sidecar belonging to a different recorded sprite variant.
    /// </summary>
    [Fact]
    public void DifferentSpritePathDoesNotSubstituteRecordedComponents()
    {
        using SpriteFixture fixture = new();
        fixture.WriteMetadata(_headName, _bodyName, _bodyPath);
        string json = File.ReadAllText(fixture.MetadataPath).Replace(_spritePath, _headPath, StringComparison.Ordinal);
        File.WriteAllText(fixture.MetadataPath, json);
        Assert.Null(LocalSpriteComponentsLoader.Load(fixture.Root, _spritePath));
    }

    /// <summary>
    /// Rejects component paths outside the owning game installation.
    /// </summary>
    [Fact]
    public void ComponentPathCannotEscapeTheInstallation()
    {
        using SpriteFixture fixture = new();
        fixture.WriteMetadata(_headName, _bodyName, _outsidePath);
        Assert.Null(LocalSpriteComponentsLoader.Load(fixture.Root, _spritePath));
    }

    /// <summary>
    /// Refreshes cached names after a new game-language export.
    /// </summary>
    [Fact]
    public void ChangedMetadataInvalidatesTheParsedCache()
    {
        using SpriteFixture fixture = new();
        Assert.Equal(_headName, LocalSpriteComponentsLoader.Load(fixture.Root, _spritePath)!.Head.Name);
        fixture.WriteMetadata(_bodyName, _headName, _bodyPath);
        File.SetLastWriteTimeUtc(fixture.MetadataPath, DateTime.UtcNow.AddSeconds(2));
        Assert.Equal(_bodyName, LocalSpriteComponentsLoader.Load(fixture.Root, _spritePath)!.Head.Name);
    }

    /// <summary>
    /// Retries metadata that was unavailable during the first render.
    /// </summary>
    [Fact]
    public void MissingMetadataCanAppearAfterTheSpriteCacheIsRepaired()
    {
        using SpriteFixture fixture = new();
        File.Delete(fixture.MetadataPath);
        Assert.Null(LocalSpriteComponentsLoader.Load(fixture.Root, _spritePath));
        fixture.WriteMetadata(_headName, _bodyName, _bodyPath);
        Assert.NotNull(LocalSpriteComponentsLoader.Load(fixture.Root, _spritePath));
    }

    /// <summary>
    /// Falls back when images are removed after a successful component lookup.
    /// </summary>
    [Fact]
    public void RemovedComponentImagesInvalidateCachedPresentation()
    {
        using SpriteFixture fixture = new();
        Assert.NotNull(LocalSpriteComponentsLoader.Load(fixture.Root, _spritePath));
        File.Delete(Path.Combine(fixture.Root, _headPath));
        Assert.Null(LocalSpriteComponentsLoader.Load(fixture.Root, _spritePath));
        PokemonSpriteDialogService service = new();
        service.Open(LocalSpriteLoader.Load(fixture.Root, _spritePath)!, _fusionName, 288, fixture.Root, _spritePath);
        Assert.Single(service.Current!.Images);
    }

    /// <summary>
    /// Uses the upgraded shared viewer from every ordinary sprite control.
    /// </summary>
    /// <returns>A task that completes after the shared sprite control's dialog request is verified.</returns>
    [Fact]
    public async Task SharedSpriteControlOpensFusionAndBothComponents()
    {
        using SpriteFixture fixture = new();
        await RenderAsync<PokemonSprite>(fixture, new() { [nameof(PokemonSprite.GameRoot)] = fixture.Root, [nameof(PokemonSprite.SpritePath)] = _spritePath, [nameof(PokemonSprite.Label)] = _fusionName }, async (sprite, _, service) =>
        {
            typeof(PokemonSprite).GetMethod(_spriteOpenMethod, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(sprite.Component, null);
            Assert.Equal(3, service.Current!.Images.Count);
            Assert.Equal(PokemonSpritePart.Fusion, service.Current.SelectedPart);
            await Task.CompletedTask;
        });
    }

    /// <summary>
    /// Opens the shared fusion viewer from portraits in both roster selectors and the move comparison heading.
    /// </summary>
    /// <returns>A task that completes after checking the image and label supplied by each portrait button.</returns>
    [Fact]
    public async Task BattleSelectorAndMatchupPortraitsOpenTheSharedViewer()
    {
        using SpriteFixture fixture = new();
        PlayerPokemonSnapshot second = new() { PokemonId = _bodyName, MemberId = _bodyName, SpeciesId = _bodyName, Nickname = _bodyName, SpeciesName = _bodyName, SpritePath = _bodyPath, Gender = _gender, Status = _status, Ability = _ability, Healing = new() };
        PlayerRosterSnapshot roster = new() { Members = [Player(), second] };
        EnemyPokemonSnapshot[] enemies =
        [
            new() { EnemyId = _pokemonId, SpeciesId = _recipeIdentity, Position = 1, Level = 17, SpeciesName = _fusionName, SpritePath = _spritePath },
            new() { EnemyId = _bodyName, SpeciesId = _bodyName, Position = 3, Level = 19, SpeciesName = _bodyName, SpritePath = _bodyPath }
        ];
        MoveMatchupTarget[] targets = [new(1, _fusionName, _spritePath, []), new(3, _bodyName, _bodyPath, [])];
        await RenderAsync<PlayerRosterSelector>(fixture, new() { [nameof(PlayerRosterSelector.GameRoot)] = fixture.Root, [nameof(PlayerRosterSelector.Roster)] = roster }, CheckBattlePortraits);
        await RenderAsync<EnemyCard>(fixture, new() { [nameof(EnemyCard.GameRoot)] = fixture.Root, [nameof(EnemyCard.Enemies)] = enemies }, CheckBattlePortraits);
        await RenderAsync<MoveTableHeading>(fixture, new() { [nameof(MoveTableHeading.GameRoot)] = fixture.Root, [nameof(MoveTableHeading.Targets)] = targets }, CheckBattlePortraits);
        await RenderAsync<MoveDetailPanel>(fixture, new() { [nameof(MoveDetailPanel.GameRoot)] = fixture.Root, [nameof(MoveDetailPanel.Targets)] = targets, [nameof(MoveDetailPanel.Category)] = MoveCategory.Special }, CheckBattlePortraits);
    }

    /// <summary>
    /// Verifies visible matchups follow the battle screen before and during native target selection in Singles.
    /// </summary>
    /// <param name="opponents">The number of simultaneous wild opponents.</param>
    /// <param name="highlighted">The native battler position highlighted by the game, if any.</param>
    /// <returns>Completion after checking the rendered card with all four move slots.</returns>
    [Theory]
    [InlineData(2, null)]
    [InlineData(3, null)]
    [InlineData(3, 1)]
    public async Task SinglesCardShowsEveryOpposingMatchupInScreenOrder(int opponents, int? highlighted)
    {
        using SpriteFixture fixture = new();
        PlayerMoveSnapshot attack = new() { Id = "THUNDERBOLT", Name = "Thunderbolt", Type = "ELECTRIC", Category = MoveCategory.Special };
        PlayerMoveSnapshot status = new() { Id = "THUNDERWAVE", Name = "Thunder Wave", Type = "ELECTRIC", Category = MoveCategory.Status };
        string[][] types = [["GROUND"], ["WATER", "FLYING"], ["GRASS", "DRAGON"]];
        EnemyPokemonSnapshot[] enemies = [.. Enumerable.Range(0, opponents).Select(i => new EnemyPokemonSnapshot
        {
            EnemyId = i.ToString(CultureInfo.InvariantCulture),
            Position = i * 2 + 1,
            SpeciesId = _recipeIdentity,
            SpeciesName = _fusionName,
            SpritePath = _spritePath,
            Types = types[i]
        })];
        TrackerRunState run = new();
        run.Recover(new GameCurrentStatePayload(true, _recipeIdentity, _pokemonId, 1, enemies: enemies));
        await RenderAsync<PlayerCard>(fixture, new() { [nameof(PlayerCard.Player)] = Player([attack, status]), [nameof(PlayerCard.GameRoot)] = fixture.Root, [nameof(PlayerCard.Enemies)] = run.Snapshot.Enemies, [nameof(PlayerCard.HighlightedPosition)] = highlighted }, (_, html, _) =>
        {
            string rendered = WebUtility.HtmlDecode(html());
            XElement[] cells = MatchupCells(rendered, _matchupRow, _moveStats);
            Assert.Equal(opponents, cells.Length);
            Assert.Equal("×", cells[^1].Value.Trim());
            Assert.Contains("Slot 1 · " + _fusionName, (string?)cells[^1].Attribute("title"));
            Assert.Equal("effectiveness immune", (string?)Assert.Single(cells[^1].Elements().Elements()).Attribute("class"));
            Assert.Equal("^^", cells[^2].Value.Trim());
            Assert.Contains("Slot 2 · " + _fusionName, (string?)cells[^2].Attribute("title"));
            Assert.Equal("effectiveness increased double", (string?)Assert.Single(cells[^2].Elements().Elements()).Attribute("class"));
            if (opponents == 3)
            {
                Assert.Equal("vv", cells[0].Value.Trim());
                Assert.Contains("Slot 3 · " + _fusionName, (string?)cells[0].Attribute("title"));
                Assert.Equal("effectiveness decreased double", (string?)Assert.Single(cells[0].Elements().Elements()).Attribute("class"));
            }

            if (highlighted.HasValue)
                Assert.Matches("aria-label=\"Slot 1 · " + _fusionName + "\"[^>]*aria-current=\"true\"", rendered);

            int statusStart = rendered.LastIndexOf(_matchupRow, StringComparison.Ordinal);
            Assert.Empty(MatchupCells(rendered[statusStart..], _matchupRow, _moveStats));
            Assert.DoesNotContain("class=\"move-power increased\"", rendered);
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Checks that visible conditions and the hidden-status announcement belong to the enemy HP caption.
    /// </summary>
    /// <param name="visible">Whether the game reports the enemy's HP and conditions.</param>
    /// <returns>Completion after checking the rendered portrait and health markup.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EnemyCardPlacesConditionsInHealthCaption(bool visible)
    {
        using SpriteFixture fixture = new();
        EnemyPokemonSnapshot enemy = new() { EnemyId = _pokemonId, SpeciesId = _recipeIdentity, SpeciesName = _fusionName, Level = 32, HpPercent = visible ? 25 : null, Status = visible ? _poison : null, Confused = visible };
        await RenderAsync<EnemyCard>(fixture, new() { [nameof(EnemyCard.Enemies)] = new[] { enemy } }, (_, html, _) =>
        {
            string[] sections = html().Split(_hpCaption, StringSplitOptions.None);
            Assert.Equal(2, sections.Length);
            Assert.DoesNotContain(_conditionBadge, sections[0]);
            string caption = sections[1][..sections[1].IndexOf(_hpCaptionEnd, StringComparison.Ordinal)];
            if (visible)
            {
                Assert.Contains(_poisonBadge, caption);
                Assert.Contains(_confusionBadge, caption);
                Assert.DoesNotContain(_hiddenStatus, caption);
            }
            else
            {
                Assert.DoesNotContain(_conditionBadge, caption);
                Assert.Contains(_hiddenStatus, caption);
            }

            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Checks the footer's six slots, condition markers and trainer grouping independently of active battler count.
    /// </summary>
    /// <param name="groups">The number of trainers, with zero representing an idle card.</param>
    /// <returns>Completion after rendering the enemy identity footer.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task EnemyCardShowsTrainerParties(int groups)
    {
        const string slotClass = "class=\"party-slot\"";
        const string trainerClass = "class=\"trainer-party\"";
        const string healthy = "data-condition=\"Healthy\"";
        const string damaged = "data-condition=\"Damaged\"";
        const string defeated = "data-condition=\"Defeated\"";
        using SpriteFixture fixture = new();
        IReadOnlyList<IReadOnlyList<TrainerPartyCondition>>? parties = groups switch
        {
            1 => [[TrainerPartyCondition.Healthy, TrainerPartyCondition.Damaged, TrainerPartyCondition.Defeated]],
            2 => [[TrainerPartyCondition.Healthy, TrainerPartyCondition.Damaged], [TrainerPartyCondition.Defeated]],
            _ => null
        };
        EnemyPokemonSnapshot opponent = new() { EnemyId = _pokemonId, SpeciesId = _recipeIdentity, SpeciesName = _fusionName, Level = 32 };
        EnemyPokemonSnapshot[] enemies = groups > 0 ? [opponent] : [];
        await RenderAsync<EnemyCard>(fixture, new() { [nameof(EnemyCard.TrainerParties)] = parties, [nameof(EnemyCard.Enemies)] = enemies }, (_, html, _) =>
        {
            string markup = html();
            Assert.Equal(6, markup.Split(slotClass).Length - 1);
            Assert.Equal(Math.Max(1, groups), markup.Split(trainerClass).Length - 1);
            Assert.Equal(groups > 0, markup.Contains(healthy, StringComparison.Ordinal));
            Assert.Equal(groups > 0, markup.Contains(damaged, StringComparison.Ordinal));
            Assert.Equal(groups > 0, markup.Contains(defeated, StringComparison.Ordinal));
            if (groups == 2)
                Assert.True(markup.IndexOf(defeated, StringComparison.Ordinal) < markup.IndexOf(healthy, StringComparison.Ordinal));

            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Verifies wild capture odds remain below the identity details and follow screen order.
    /// </summary>
    /// <param name="multiple">Whether both wild opponents are on the field.</param>
    /// <returns>Completion after checking the rendered selector and footer.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EnemyCardShowsCatchOddsInFooter(bool multiple)
    {
        const string footer = "tracker-base-identity-footer";
        const string leftChance = "52%";
        const string rightChance = "38%";
        const string catchLabel = "Poké Ball catch chance";
        using SpriteFixture fixture = new();
        EnemyPokemonSnapshot left = new() { EnemyId = _headName, SpeciesId = _headName, SpeciesName = _headName, Position = 3, Level = 12, CatchChancePercent = 52 };
        EnemyPokemonSnapshot right = new() { EnemyId = _bodyName, SpeciesId = _bodyName, SpeciesName = _bodyName, Position = 1, Level = 10, CatchChancePercent = 38 };
        EnemyPokemonSnapshot[] enemies = multiple ? [left, right] : [right];
        await RenderAsync<EnemyCard>(fixture, new() { [nameof(EnemyCard.Enemies)] = enemies }, (_, html, _) =>
        {
            string[] sections = WebUtility.HtmlDecode(html()).Split(footer);
            Assert.Equal(2, sections.Length);
            Assert.DoesNotContain(catchLabel, sections[0]);
            Assert.Contains(catchLabel, sections[1]);
            Assert.Contains(rightChance, sections[1]);
            Assert.Equal(multiple, sections[1].Contains(leftChance, StringComparison.Ordinal));
            if (multiple)
                Assert.True(sections[1].IndexOf(leftChance, StringComparison.Ordinal) < sections[1].IndexOf(rightChance, StringComparison.Ordinal));

            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Verifies an enemy move's left and right icons follow active player positions after the party order has changed.
    /// </summary>
    /// <returns>Completion after checking both visible matchup icons and excluding a fainted runner.</returns>
    [Fact]
    public async Task EnemyCardMatchesActivePlayerFieldPositions()
    {
        using SpriteFixture fixture = new();
        TrackerKnowledgeStore knowledge = new(new TrackerKnowledgeOptions(fixture.Root));
        EnemyPokemonSnapshot enemy = new() { EnemyId = _pokemonId, Position = 1, SpeciesId = _recipeIdentity, SpeciesName = _fusionName, Level = 32 };
        ObservedMoveSnapshot move = new() { Id = "THUNDERBOLT", Name = "Thunderbolt", Type = "ELECTRIC", Category = MoveCategory.Special, Source = "level_up", Origin = "used" };
        knowledge.SelectRun(_recipeIdentity);
        knowledge.StartBattle(_pokemonId);
        knowledge.ObserveEnemyMove(_pokemonId, new EnemyMoveUsedPayload { EnemyId = enemy.EnemyId, SpeciesId = enemy.SpeciesId, Position = enemy.Position, EnemyLevel = enemy.Level, Move = move });
        PlayerPokemonSnapshot Member(int position, string name, string type, int hp)
            => new()
            {
                PokemonId = name, SpeciesId = name, Nickname = name, SpeciesName = name, Gender = _gender, Status = _status, Ability = _ability, Healing = new(),
                Position = position, Types = [type], CurrentHp = hp
            };
        PlayerRosterSnapshot roster = new() { Members = [Member(4, "Right", "GROUND", 7), Member(2, "Middle", "WATER", 0), Member(0, "Left", "WATER", 5)] };
        await RenderAsync<EnemyCard>(fixture, new() { [nameof(EnemyCard.Enemies)] = new[] { enemy }, [nameof(EnemyCard.Roster)] = roster, [nameof(EnemyCard.BattleId)] = _pokemonId }, (_, html, _) =>
        {
            XElement[] cells = MatchupCells(WebUtility.HtmlDecode(html()), _matchupRow, _moveStats);
            Assert.Equal(2, cells.Length);
            Assert.Contains("Slot 1 · Left", (string?)cells[0].Attribute("title"));
            Assert.Equal("^", cells[0].Value.Trim());
            Assert.Contains("Slot 3 · Right", (string?)cells[1].Attribute("title"));
            Assert.Equal("×", cells[1].Value.Trim());
            return Task.CompletedTask;
        }, knowledge);
    }

    /// <summary>
    /// Verifies the move detail identifies each target visually by name, preserves the supplied field order, and distinguishes neutral and unknown results.
    /// </summary>
    /// <param name="defenderType">The first target's visible type.</param>
    /// <param name="icon">The expected effectiveness symbol.</param>
    /// <param name="iconClass">The established battle-card style for the symbol.</param>
    /// <param name="caption">The short result displayed with the icon.</param>
    /// <returns>A task that completes after checking all three targets in the move detail.</returns>
    [Theory]
    [InlineData("WATER", "^", "effectiveness increased single", "Weak")]
    [InlineData("ELECTRIC", "v", "effectiveness decreased single", "Resists")]
    [InlineData("GROUND", "×", "effectiveness immune", "No effect")]
    public async Task MoveDetailShowsNamedTargetsAndEffectivenessInFieldOrder(string defenderType, string icon, string iconClass, string caption)
    {
        using SpriteFixture fixture = new();
        MoveMatchupTarget[] targets = [new(5, _fusionName, null, [defenderType]), new(3, _bodyName, null, ["NORMAL"]), new(1, _fusionName, null, [])];
        await RenderAsync<MoveDetailPanel>(fixture, new() { [nameof(MoveDetailPanel.Targets)] = targets, [nameof(MoveDetailPanel.Type)] = "ELECTRIC", [nameof(MoveDetailPanel.Category)] = MoveCategory.Special }, (_, html, _) =>
        {
            XElement[] cells = MatchupCells(WebUtility.HtmlDecode(html()), _matchupDetails, _matchupSectionEnd);
            Assert.Equal(targets.Length, cells.Length);
            for (int index = 0; index < targets.Length; index++)
            {
                Assert.Equal(targets[index].Name, Assert.Single(cells[index].Elements(), element => (string?)element.Attribute("class") == "matchup-name").Value);
                Assert.DoesNotContain("Slot", cells[index].Value);
                Assert.Contains($"Slot {targets[index].Slot} · {targets[index].Name}", (string?)cells[index].Attribute("aria-label"));
            }

            Assert.Equal(icon, Assert.Single(cells[0].Descendants(), element => (string?)element.Attribute("class") == iconClass).Value.Trim());
            Assert.Contains(caption, cells[0].Value);
            Assert.Contains("Normally effective", (string?)cells[1].Attribute("title"));
            Assert.EndsWith("Neutral", cells[1].Value.Trim());
            Assert.Contains("Unknown", (string?)cells[2].Attribute("title"));
            Assert.EndsWith("Unknown", cells[2].Value.Trim());
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Verifies that the small fusion and ordinary portrait each open their own image and available components.
    /// </summary>
    /// <typeparam name="T">The rendered battle component.</typeparam>
    /// <param name="activator">The component activator holding the rendered portraits.</param>
    /// <param name="markup">The current component markup.</param>
    /// <param name="dialog">The shared dialog receiving the click.</param>
    /// <returns>A completed task after both portrait interactions.</returns>
    private static Task CheckBattlePortraits<T>(CapturingActivator<T> activator, Func<string> markup, PokemonSpriteDialogService dialog) where T : IComponent
    {
        Assert.Contains("aria-haspopup=\"dialog\"", markup());
        int portraitSize = typeof(T) == typeof(MoveDetailPanel) ? 40 : 34;
        PokemonSprite[] portraits = [.. activator.Sprites.Where(sprite => sprite.Size == portraitSize)];
        Assert.Equal(2, portraits.Length);
        foreach (PokemonSprite portrait in portraits)
        {
            Assert.True(portrait.Interactive);
            typeof(PokemonSprite).GetMethod(_spriteOpenMethod, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(portrait, null);
            Assert.Equal(portrait.Label, dialog.Current!.Label);
            Assert.Equal(portrait.SpritePath == _spritePath ? 3 : 1, dialog.Current.Images.Count);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Reads the rendered comparison cells in field order.
    /// </summary>
    /// <param name="markup">The rendered component markup.</param>
    /// <param name="startTag">The opening comparison tag.</param>
    /// <param name="nextTag">The first tag after the comparison.</param>
    /// <returns>The individual target cells.</returns>
    private static XElement[] MatchupCells(string markup, string startTag, string nextTag)
    {
        int start = markup.IndexOf(startTag, StringComparison.Ordinal);
        Assert.True(start >= 0);
        int end = markup.IndexOf(nextTag, start, StringComparison.Ordinal);
        Assert.True(end > start);
        return [.. XElement.Parse(markup[start..end]).Elements()];
    }

    /// <summary>
    /// Creates a player whose gameplay species identity intentionally differs from its visual sprite.
    /// </summary>
    /// <param name="moves">The optional moves currently available to the player.</param>
    /// <returns>A renamed player with visual sprite metadata independent of its gameplay species identity.</returns>
    private static PlayerPokemonSnapshot Player(IReadOnlyList<PlayerMoveSnapshot>? moves = null)
        => new() { PokemonId = _pokemonId, SpeciesId = _recipeIdentity, Nickname = _nickname, SpeciesName = _fusionName, Fusion = true, SpritePath = _spritePath, Gender = _gender, Status = _status, Ability = _ability, Level = 32, Healing = new(), Moves = moves ?? [] };

    /// <summary>
    /// Renders real production components with detached test-owned storage.
    /// </summary>
    /// <typeparam name="T">The production root component to render and capture.</typeparam>
    /// <param name="fixture">The fixture supplying the isolated game directory and sprite metadata.</param>
    /// <param name="parameters">The parameters passed to the root component.</param>
    /// <param name="check">The callback receiving the captured component, current HTML accessor, and shared dialog service on the renderer's dispatcher.</param>
    /// <param name="knowledge">Existing observations to use when rendering known enemy moves.</param>
    /// <returns>A task that completes after rendering, running the assertions, and disposing the test services.</returns>
    private static async Task RenderAsync<T>(SpriteFixture fixture, Dictionary<string, object?> parameters, Func<CapturingActivator<T>, Func<string>, PokemonSpriteDialogService, Task> check, TrackerKnowledgeStore? knowledge = null) where T : IComponent
    {
        ServiceCollection services = new();
        PokemonSpriteDialogService dialog = new();
        CapturingActivator<T> activator = new();
        services.AddLogging();
        services.AddSingleton(dialog);
        services.AddSingleton<IComponentActivator>(activator);
        services.AddSingleton<IJSRuntime, DetachedJs>();
        services.AddSingleton<IStringLocalizer<TrackerResources>, ProductionLocalizer>();
        services.AddSingleton(knowledge ?? new TrackerKnowledgeStore(new TrackerKnowledgeOptions(fixture.Root)));
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using HtmlRenderer renderer = new(provider, provider.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters));
            await check(activator, component.ToHtmlString, dialog);
        });
    }

    /// <summary>
    /// Owns exact-path sprite metadata and distinct image source bytes.
    /// </summary>
    private sealed class SpriteFixture : IDisposable
    {
        /// <summary>
        /// Creates distinct image-source files and the game's component metadata schema in an isolated directory.
        /// </summary>
        public SpriteFixture()
        {
            Directory.CreateDirectory(Path.Combine(Root, _metadataFolder));
            File.WriteAllBytes(Path.Combine(Root, _spritePath), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(Root, _headPath), [4, 5, 6]);
            File.WriteAllBytes(Path.Combine(Root, _bodyPath), [7, 8, 9]);
            string digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(_spritePath.ToLowerInvariant())));
            MetadataPath = Path.Combine(Root, _metadataFolder, _metadataPrefix + digest + _metadataExtension);
            WriteMetadata(_headName, _bodyName, _bodyPath);
        }

        /// <summary>
        /// Gets the isolated installation directory.
        /// </summary>
        public string Root { get; } = Path.Combine(Path.GetTempPath(), _fixtureFolder, Guid.NewGuid().ToString());

        /// <summary>
        /// Gets the cross-language metadata path.
        /// </summary>
        public string MetadataPath { get; }

        /// <summary>
        /// Writes the JSON schema emitted by the bundled game.
        /// </summary>
        /// <param name="head">The display name stored for the visual head.</param>
        /// <param name="body">The display name stored for the visual body.</param>
        /// <param name="bodyPath">The body image path stored in the metadata.</param>
        public void WriteMetadata(string head, string body, string bodyPath)
            => File.WriteAllText(MetadataPath, JsonSerializer.Serialize(new { schema_version = 1, sprite_path = _spritePath, head = new { name = head, sprite_path = _headPath }, body = new { name = body, sprite_path = bodyPath } }));

        /// <summary>
        /// Writes distinct credits for the fusion's main and alternate images.
        /// </summary>
        public void WriteCredits()
        {
            string path = Path.Combine(Root, _creditList);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllLines(path, [$"94.6,{_mainArtist},main,", $"94.6a,{_alternateArtist},alt,"]);
        }

        /// <summary>
        /// Removes only the fixture's uniquely owned temporary directory.
        /// </summary>
        public void Dispose()
            => Directory.Delete(Root, true);
    }

    /// <summary>
    /// Captures a production component for direct UI event verification.
    /// </summary>
    /// <typeparam name="T">The component type whose most recently created instance is retained.</typeparam>
    private sealed class CapturingActivator<T> : IComponentActivator where T : IComponent
    {
        /// <summary>
        /// Gets the portrait controls rendered by the captured component.
        /// </summary>
        public List<PokemonSprite> Sprites { get; } = [];

        /// <summary>
        /// Gets the most recently created instance of the target component type.
        /// </summary>
        public T Component { get; private set; } = default!;

        /// <summary>
        /// Constructs the requested component.
        /// </summary>
        /// <param name="componentType">The component type requested by the renderer.</param>
        /// <returns>The newly constructed component, also retained when it matches <typeparamref name="T"/>.</returns>
        public IComponent CreateInstance(Type componentType)
        {
            IComponent component = (IComponent)Activator.CreateInstance(componentType)!;
            if (component is PokemonSprite sprite)
                Sprites.Add(sprite);

            if (component is T target)
                Component = target;

            return component;
        }

        /// <summary>
        /// Requests a render of the captured component after an interaction.
        /// </summary>
        /// <returns>A completed task after requesting the render on the caller's renderer dispatcher.</returns>
        public Task InvokeRenderAsync()
        {
            typeof(ComponentBase).GetMethod(_renderMethod, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(Component, null);
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Supplies production localization strings to detached views.
    /// </summary>
    private sealed class ProductionLocalizer : IStringLocalizer<TrackerResources>
    {
        private readonly ResourceManager _resources = new(_resourceName, typeof(TrackerResources).Assembly);

        /// <summary>
        /// Gets an English production localization resource.
        /// </summary>
        /// <param name="name">The localization resource key.</param>
        /// <returns>The localized value, or the resource key when no value is available.</returns>
        public LocalizedString this[string name] => new(name, _resources.GetString(name, CultureInfo.GetCultureInfo(_culture)) ?? name);

        /// <summary>
        /// Gets a formatted English production localization resource.
        /// </summary>
        /// <param name="name">The localization resource key.</param>
        /// <param name="arguments">The values substituted into the resource text.</param>
        /// <returns>The formatted localization resource.</returns>
        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(this[name].Value, arguments));

        /// <summary>
        /// Provides the unused localization enumeration contract for these tests.
        /// </summary>
        /// <param name="includeParentCultures">The unused request to include resources from parent cultures.</param>
        /// <returns>An empty sequence because the tests resolve individual resource keys.</returns>
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }

    /// <summary>
    /// Supplies inert browser calls during static rendering.
    /// </summary>
    private sealed class DetachedJs : IJSRuntime
    {
        /// <summary>
        /// Returns a default result without invoking browser JavaScript.
        /// </summary>
        /// <typeparam name="TValue">The expected JavaScript result type.</typeparam>
        /// <param name="identifier">The unused JavaScript function identifier.</param>
        /// <param name="args">The unused JavaScript arguments.</param>
        /// <returns>A completed value task containing the default value of <typeparamref name="TValue"/>.</returns>
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
            => ValueTask.FromResult(default(TValue)!);

        /// <summary>
        /// Returns a default result without invoking browser JavaScript or observing cancellation.
        /// </summary>
        /// <typeparam name="TValue">The expected JavaScript result type.</typeparam>
        /// <param name="identifier">The unused JavaScript function identifier.</param>
        /// <param name="cancellationToken">The unused cancellation token.</param>
        /// <param name="args">The unused JavaScript arguments.</param>
        /// <returns>A completed value task containing the default value of <typeparamref name="TValue"/>.</returns>
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
            => ValueTask.FromResult(default(TValue)!);
    }
}
