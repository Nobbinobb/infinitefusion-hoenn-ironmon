using Ironmon.Tracker.App.Components.Navigation;
using Ironmon.Tracker.App.Components.Pages;
using Ironmon.Tracker.Connection.RunState;
using Ironmon.Tracker.Connection.Transport;
using Ironmon.Tracker.Protocol.Connection;
using Ironmon.Tracker.Protocol;
using Ironmon.Tracker.Protocol.Live;
using Ironmon.Tracker.Protocol.Pokemon;

namespace Ironmon.Tracker.App.Tests.Common;

/// <summary>
/// Exercises the shared Prism presentation using game observations and the production shell.
/// </summary>
public sealed partial class StartupPreparationPanelTests
{
    private const string _prismRunner = "Cinder";
    private const string _testGame = "IRONMON_PRISM_GAME";
    private const string _captureDirectory = "IRONMON_PRISM_CAPTURE";
    private const string _spriteDirectory = "Graphics/CustomBattlers/local_sprites/IronmonTracker/";
    private const string _runnerSprite = _spriteDirectory + "custom-482-133-a.png";
    private const string _partnerSprite = _spriteDirectory + "custom-401-184-main.png";
    private const string _foeSprite = _spriteDirectory + "custom-161-7-main.png";
    private const string _fixtureVersion = "1.0.0";
    private const string _fire = "FIRE";
    private const string _fireNormalLandscape = "src=\"scenery/fire-normal-pixel.avif\"";
    private const string _normal = "NORMAL";
    private const string _paralyzed = "PARALYSIS";
    private const string _opponent = "Sentle";
    private const string _water = "WATER";
    private const string _openDrawer = "OpenDrawer";
    private const string _showStart = "ShowStart";
    private const string _cycle = "SelectShortcutView";
    private const string _runState = "RunState";

    /// <summary>
    /// Checks exact team HP, public bars, stage alignment, stable slots and disclosure boundaries.
    /// </summary>
    /// <returns>Completion after rendering each state on the component dispatcher.</returns>
    [Fact]
    public async Task PrismCardsRespectVisibilityAndRepeatSelection()
    {
        PlayerPokemonSnapshot runner = new()
        {
            PokemonId = _prismRunner, MemberId = _prismRunner, Nickname = _prismRunner, SpeciesName = "Fennevee", SpritePath = _runnerSprite,
            SpeciesId = _enemySpeciesId, Gender = "female", Fusion = true, Status = _paralyzed, Confused = true,
            Ability = "Multiscale", HeldItem = "Silk Scarf", Nature = "Modest", Healing = new() { ItemCount = 11, Percentage = 510.7 }, Level = 67,
            Evolutions = [new() { Kind = EvolutionRequirementKind.Level, Requirement = "Level 16", Level = 16, Ready = true }],
            LearnsetProgress = new() { LearnedMoves = 17, MaximumMoves = 17 },
            CurrentHp = 159, MaximumHp = 196, Position = 0, Types = [_fire, _normal], BaseStatTotal = 342,
            Attack = 108, Defense = 119, SpecialAttack = 174, SpecialDefense = 102, Speed = 125,
            StatStages = new() { Accuracy = -1, Evasion = 2, SpecialAttack = 3, SpecialDefense = 1, Attack = -1, Defense = -2, Speed = 2 },
            Moves = [.. new[] { "Stomping Tantrum", "Parabolic Charge", "Hyperspace Hole", "Grass Knot" }.Select((name, i) => new PlayerMoveSnapshot
            {
                Id = name, Name = name, Type = new[] { "GROUND", "ELECTRIC", "PSYCHIC", "GRASS" }[i],
                Category = i == 0 ? MoveCategory.Physical : MoveCategory.Special, CurrentPp = i + 1, TotalPp = 10, Accuracy = 100, Power = 75
            })]
        };
        PlayerPokemonSnapshot partner = new()
        {
            PokemonId = _secondRunner, MemberId = _secondRunner, Nickname = _secondRunner, SpeciesName = "Roserill",
            SpeciesId = _secondRunner, Gender = "male", Status = string.Empty, Ability = string.Empty, Healing = new(),
            SpritePath = _partnerSprite, Level = 67, Position = 2, CurrentHp = 120, MaximumHp = 132
        };
        PlayerRosterSnapshot roster = new() { Members = [runner, partner] };
        await WithHomeAsync((state, activator, markup) =>
        {
            Home home = activator.Home!;
            if (Environment.GetEnvironmentVariable(_testGame) is { } root)
            {
                GameHandshakePayload game = new(_fixtureVersion, _fixtureVersion, true, false, root, _prismRunner, null);
                state.Publish(TrackerConnectionStatus.Connected, game,
                    new(true, _prismRunner, null, 1, badges: [true, false, true, false, true, false, false, false]));
            }
            var runs = (TrackerRunState)typeof(Home).GetProperty(_runState, _members)!.GetValue(home)!;
            runs.UpdateEnemy(new() { EnemyId = _secondEnemyId, Position = 3, SpeciesId = _enemySpeciesId, SpeciesName = _opponent, Fusion = true, BaseStatTotal = 267, SpritePath = _foeSprite, HpPercent = 43, HpSteps = 40, Level = 14, Types = [_normal, _water] }, true);
            runs.UpdateEnemy(new() { EnemyId = _firstEnemyId, Position = 1, SpeciesId = _enemySpeciesId, SpeciesName = _opponent, Fusion = true, BaseStatTotal = 267, SpritePath = _foeSprite, HpPercent = 21, HpSteps = 20, Level = 14, Types = [_normal, _water] }, true);
            Navigate(home, _selectView, TrackerView.Enemy);
            string enemy = markup();
            Assert.Contains("43%", enemy);
            Assert.Contains("42.55%", enemy);
            Assert.Contains("data-band=\"low\"", enemy);
            Assert.DoesNotContain("159 / 196", enemy);
            Assert.DoesNotContain("159<small> / 196</small>", enemy);
            Assert.DoesNotContain("HP 159 of 196", enemy);
            Assert.DoesNotContain("Silk Scarf", enemy);
            Assert.DoesNotContain("tracker-base-stat-help", enemy);
            Navigate(home, _cycle, TrackerView.Enemy);
            Assert.Contains("21%", markup());
            Assert.Contains("data-band=\"critical\"", markup());
            Navigate(home, _selectView, TrackerView.Player);
            string player = markup();
            Assert.Contains("159<small> / 196</small>", player);
            Assert.Contains("HP 159 of 196", player);
            Assert.Contains(_fireNormalLandscape, player);
            Assert.Contains("Stomping Tantrum", player);
            Assert.Contains("gender-icon", player);
            Assert.Contains("Level 16", player);
            Assert.Contains("17/17", player);
            Assert.Contains("Complete", player);
            Assert.Contains("matchup-slot\">2</span>", player);
            Assert.Contains("matchup-slot\">1</span>", player);
            Assert.Contains("data-stat=\"EVA\"", player);
            Assert.Contains("data-status=\"CONFUSION\"", player);
            Assert.Contains("data-status=\"PARALYSIS\"", player);
            Navigate(home, _openDrawer);
            string drawer = markup();
            Assert.Contains("Run history", drawer);
            Assert.DoesNotContain(">Tools</button>", drawer);
            Navigate(home, _showStart);
            string lake = markup();
            Assert.Contains("prism-lake", lake);
            Assert.DoesNotContain("view-tabs", lake);
            if (Environment.GetEnvironmentVariable(_captureDirectory) is { } path)
            {
                File.WriteAllText(Path.Combine(path, "player.html"), player);
                File.WriteAllText(Path.Combine(path, "enemy.html"), enemy);
                File.WriteAllText(Path.Combine(path, "lake.html"), lake);
                File.WriteAllText(Path.Combine(path, "drawer.html"), drawer);
            }
        }, withEnemies: true, roster: roster, renderCards: true);
    }
}
