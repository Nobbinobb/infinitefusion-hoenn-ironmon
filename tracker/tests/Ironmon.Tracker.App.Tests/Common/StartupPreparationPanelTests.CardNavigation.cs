using Ironmon.Tracker.App.Components.Navigation;
using Ironmon.Tracker.App.Components.Pages;
using Ironmon.Tracker.App.Controls;
using Ironmon.Tracker.Protocol.Live;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Tests.Common;

/// <summary>
/// Exercises card selection through the rendered home shell and its configured input service.
/// </summary>
public sealed partial class StartupPreparationPanelTests
{
    private const string _rosterChooser = "Choose a team member";
    private const string _firstRunner = "Runner one";
    private const string _secondRunner = "Runner two";
    private const string _shortcutProperty = "ShortcutService";
    private const string _dispatchMethod = "DispatchShortcuts";
    private const string _controller = "test-controller";

    /// <summary>
    /// Opens each side separately and cycles its visible cards once per press with remapped physical controls.
    /// </summary>
    /// <returns>Completion after testing the production card markup and navigation events.</returns>
    [Fact]
    public async Task DoublesCardsFollowTheirOwnKeyboardAndControllerBindings()
    {
        ControlProfiles profiles = new(() => null, _ => { });
        profiles.SetKeyboardSlot(ControlCatalog.Player, 0, [0x45]);
        profiles.Remember(_controller, _controller, true);
        profiles.SetControllerSlot(_controller, ControlCatalog.Player, 0, [ControlInput.Back, ControlInput.LeftShoulder]);
        var controllerBindings = ControlCatalog.Actions.ToDictionary(action => action.Id, action => profiles.Controller(action, _controller, true));
        HashSet<string> playerActions = ControlMatcher.Match(controllerBindings, new HashSet<string> { ControlInput.Back, ControlInput.LeftShoulder });
        var roster = new PlayerRosterSnapshot { Members = [Runner(_secondRunner, 19, 2), Runner(_firstRunner, 17, 0)] };
        await WithHomeAsync((_, activator, markup) =>
        {
            Home home = activator.Home!;
            var shortcuts = (TrackerGlobalShortcutService)typeof(Home).GetProperty(_shortcutProperty, _members)!.GetValue(home)!;
            var dispatch = typeof(TrackerGlobalShortcutService).GetMethod(_dispatchMethod, _members)!;
            void Controller(HashSet<string> actions) => dispatch.Invoke(shortcuts, [actions]);

            string enemyCard = markup();
            int leftEnemy = enemyCard.IndexOf("Second opponent", StringComparison.Ordinal);
            int rightEnemy = enemyCard.IndexOf("First opponent", StringComparison.Ordinal);
            Assert.True(leftEnemy >= 0 && leftEnemy < rightEnemy);
            Assert.DoesNotContain(_rosterChooser, markup());
            Controller(playerActions);
            Assert.Contains(_firstRunner + " selected.", markup());
            Assert.Contains("Lv. 19", markup());
            Controller(playerActions);
            Assert.Contains(_firstRunner + " selected.", markup());
            Controller([]);
            Controller(playerActions);
            Assert.Contains(_secondRunner + " selected.", markup());
            KeyboardEventArgs key = new() { Key = "e", Code = "KeyE" };
            Navigate(home, _handleKeyDown, key);
            Assert.Contains(_firstRunner + " selected.", markup());
            Navigate(home, _handleKeyDown, new KeyboardEventArgs { Key = "e", Code = "KeyE", Repeat = true });
            Navigate(home, _handleKeyDown, new KeyboardEventArgs { Key = "g", Code = "KeyG" });
            Assert.Contains(_firstRunner + " selected.", markup());
            shortcuts.TrackerKeyUp(key);
            Navigate(home, _handleKeyDown, key);
            Assert.Contains(_secondRunner + " selected.", markup());
            Navigate(home, _handleGlobalView, TrackerView.Enemy);
            Assert.Equal(_secondEnemyId, typeof(Home).GetField(_selectedEnemyId, _members)!.GetValue(home));
            Assert.DoesNotContain(_rosterChooser, markup());
            Navigate(home, _handleGlobalView, TrackerView.Enemy);
            Assert.Equal(_firstEnemyId, typeof(Home).GetField(_selectedEnemyId, _members)!.GetValue(home));
            Navigate(home, _toggleSettings);
            Navigate(home, _handleGlobalView, TrackerView.Enemy);
            Assert.Equal(_secondEnemyId, typeof(Home).GetField(_selectedEnemyId, _members)!.GetValue(home));
        }, withEnemies: true, roster: roster, renderCards: true, profiles: profiles);
    }

    /// <summary>
    /// Keeps the single-runner card free of partner navigation on repeated Player presses.
    /// </summary>
    /// <returns>Completion after verifying the legacy card markup.</returns>
    [Fact]
    public async Task SinglesPlayerShortcutKeepsOneCard()
    {
        await WithHomeAsync((_, activator, markup) =>
        {
            Navigate(activator.Home!, _handleGlobalView, TrackerView.Player);
            Assert.DoesNotContain(_rosterChooser, markup());
            string original = markup();
            Navigate(activator.Home!, _handleGlobalView, TrackerView.Player);
            Assert.Equal(original, markup());
        }, renderCards: true);
    }

    /// <summary>
    /// Creates an ordinary named roster member with sufficient data to render the production card.
    /// </summary>
    /// <param name="name">The distinct name and stable runner identity.</param>
    /// <param name="level">The current level displayed in the roster selector.</param>
    /// <param name="position">The current native battler position.</param>
    /// <returns>The player snapshot used by the rendered tracker.</returns>
    private static PlayerPokemonSnapshot Runner(string name, int level, int position)
        => new() { PokemonId = name, MemberId = name, Nickname = name, SpeciesName = name, SpeciesId = _enemySpeciesId, Gender = string.Empty, Status = string.Empty, Ability = string.Empty, Healing = new(), Level = level, Position = position };
}
