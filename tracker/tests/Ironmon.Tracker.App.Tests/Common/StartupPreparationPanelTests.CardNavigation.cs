using Ironmon.Tracker.App.Components.Navigation;
using Ironmon.Tracker.App.Components.Pages;
using Ironmon.Tracker.App.Controls;
using Ironmon.Tracker.Connection.RunState;
using Ironmon.Tracker.Protocol.Live;
using Ironmon.Tracker.Protocol.Pokemon;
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
    /// Keeps starter selection exclusive until the game has supplied the player's starters and closed the picker.
    /// </summary>
    /// <returns>Completion after opening, closing, and reopening the starter picker with live sets available.</returns>
    [Fact]
    public async Task StarterSelectionHidesAndClosesAdaptiveMachineSets()
    {
        const string runStateProperty = "RunState";
        const string openSets = "OpenAdaptiveMachineSets";
        const string starterHeading = "Choose your starter";
        const string setsTitle = "AM Sets";
        const string firstSet = "Set A";

        await WithHomeAsync((_, activator, markup) =>
        {
            Home home = activator.Home!;
            var runs = (TrackerRunState)typeof(Home).GetProperty(runStateProperty, _members)!.GetValue(home)!;
            runs.UpdateAdaptiveMachineSets(new() { Sets = [[]], Moves = new Dictionary<string, MoveAccessEntrySnapshot>() });
            Assert.DoesNotContain(setsTitle, markup());

            runs.UpdateStarterSelection(new() { Active = true });
            runs.UpdateRoster(new() { Members = [Runner(_firstRunner, 5, 0), Runner(_secondRunner, 5, 2)] });
            Assert.Contains(starterHeading, markup());
            Assert.DoesNotContain(setsTitle, markup());

            runs.UpdateStarterSelection(new());
            Assert.Contains(setsTitle, markup());
            Navigate(home, openSets);
            Assert.Contains(firstSet, markup());

            runs.UpdateStarterSelection(new() { Active = true });
            Assert.Contains(starterHeading, markup());
            Assert.DoesNotContain(setsTitle, markup());
            runs.UpdateStarterSelection(new());
            Assert.Contains(setsTitle, markup());
            Assert.DoesNotContain(firstSet, markup());
        }, renderCards: true);
    }

    /// <summary>
    /// Keeps the inspected AM set and its move dialog mounted across live roster updates.
    /// </summary>
    /// <returns>Completion after switching through the sets and inspecting a move on Set E.</returns>
    [Fact]
    public async Task AdaptiveMachineBrowsingKeepsTheSetAndMoveDialogDuringRosterUpdates()
    {
        const string runStateProperty = "RunState";
        const string openSets = "OpenAdaptiveMachineSets";
        const string setEMove = "Growl";
        PlayerRosterSnapshot roster = new() { Members = [Runner(_firstRunner, 5, 0), Runner(_secondRunner, 5, 2)] };
        string[] moveNames = ["Tackle", "Splash", "Ember", "Water Gun", setEMove];
        AdaptiveMachineSetsSnapshot sets = new()
        {
            Sets = [.. moveNames.Select(name => new[] { name })],
            Moves = moveNames.ToDictionary(name => name, name => new MoveAccessEntrySnapshot { Id = name, Name = name, Type = "NORMAL", Source = "partner_machine", SourceLabel = "Adaptive Machine" })
        };

        await WithHomeAsync((_, activator, markup) =>
        {
            Home home = activator.Home!;
            var runs = (TrackerRunState)typeof(Home).GetProperty(runStateProperty, _members)!.GetValue(home)!;
            runs.UpdateAdaptiveMachineSets(sets);
            Navigate(home, openSets);

            for (int index = 1; index < moveNames.Length; index++)
            {
                Assert.True(activator.MachineSetPicker!.SelectedIndexChanged.InvokeAsync(index).IsCompletedSuccessfully);
                runs.UpdateRoster(roster);
                Assert.Equal(index, activator.MachineSetPicker.SelectedIndex);
                Assert.Contains(moveNames[index], markup());
            }

            Assert.True(activator.MachineMoveRow!.Selected.InvokeAsync().IsCompletedSuccessfully);
            runs.UpdateRoster(roster);
            Assert.Equal(4, activator.MachineSetPicker!.SelectedIndex);
            Assert.Contains("aria-label=\"" + setEMove + "\"", markup());
            Assert.Contains("role=\"dialog\"", markup());
        }, roster: roster, renderCards: true);
    }

    /// <summary>
    /// Opens live AM menus, returns to the player card on close, and hides claimed sets until a new run.
    /// </summary>
    /// <returns>Completion after following the game cursor, both menu closures, and a new starter selection.</returns>
    [Fact]
    public async Task AdaptiveMachineChoiceNavigatesToPlayerAndFollowsTheGameCursor()
    {
        const string runStateProperty = "RunState";
        const string moveId = "TACKLE";
        const string otherMoveId = "GROWL";
        const string moveName = "Tackle";
        const string otherMoveName = "Growl";
        const string source = "partner_machine";
        const string sourceLabel = "Adaptive Machine";
        const string type = "NORMAL";
        const string choiceId = "replacement";
        const string kind = "replace";
        const string rewardChoiceId = "woods-reward";
        const string rewardKind = "reward";
        PlayerRosterSnapshot roster = new() { Members = [Runner(_firstRunner, 17, 0), Runner(_secondRunner, 19, 2)] };
        IReadOnlyList<IReadOnlyList<string>> sets = [[moveId], [otherMoveId]];
        Dictionary<string, MoveAccessEntrySnapshot> catalog = new()
        {
            [moveId] = new() { Id = moveId, Name = moveName, Type = type, Source = source, SourceLabel = sourceLabel },
            [otherMoveId] = new() { Id = otherMoveId, Name = otherMoveName, Type = type, Source = source, SourceLabel = sourceLabel }
        };

        await WithHomeAsync((_, activator, markup) =>
        {
            Home home = activator.Home!;
            var runs = (TrackerRunState)typeof(Home).GetProperty(runStateProperty, _members)!.GetValue(home)!;
            Assert.DoesNotContain("AM Sets", markup());
            runs.UpdateAdaptiveMachineSets(new() { Sets = sets, Moves = catalog });
            Assert.Contains("AM Sets", markup());
            Navigate(home, _handleGlobalView, TrackerView.Enemy);
            runs.UpdateAdaptiveMachineSets(new()
            {
                Sets = sets,
                Moves = catalog,
                Choice = new() { Id = choiceId, Kind = kind, SetIndex = 1, Donor = _firstRunner, DonorMoveCount = 1, OfferedMoves = [moveId] }
            });
            string active = markup();
            Assert.Contains(_firstRunner + "&#x2019;s moves", active);
            Assert.Contains("Growl", active);
            Assert.Contains("Tackle", active);
            Assert.Contains("AM Sets", active);

            runs.UpdateAdaptiveMachineSets(new() { Sets = sets, Moves = catalog });
            string afterSwap = markup();
            Assert.Contains("AM Sets", afterSwap);
            Assert.DoesNotContain("Set B", afterSwap);
            Assert.Contains(_secondRunner, afterSwap);

            runs.UpdateAdaptiveMachineSets(new() { Sets = sets, Moves = catalog, Choice = new() { Id = rewardChoiceId, Kind = rewardKind, SetIndex = 0 } });
            Assert.Contains("Set A", markup());
            runs.UpdateAdaptiveMachineSets(new() { Sets = sets, Moves = catalog, RewardClaimed = true });
            runs.UpdateRoster(roster);
            string afterReward = markup();
            Assert.DoesNotContain("AM Sets", afterReward);
            Assert.DoesNotContain("Set A", afterReward);
            Assert.Contains(_secondRunner, afterReward);

            runs.UpdateStarterSelection(new() { Active = true });
            runs.UpdateAdaptiveMachineSets(new() { Sets = sets, Moves = catalog });
            Assert.DoesNotContain("AM Sets", markup());
            runs.UpdateStarterSelection(new());
            Assert.Contains("AM Sets", markup());
        }, roster: roster, renderCards: true);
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
