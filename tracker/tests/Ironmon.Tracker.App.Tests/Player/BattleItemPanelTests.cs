using Ironmon.Tracker.App.Components.Common.Sprites;
using Ironmon.Tracker.App.Components.Player;
using Ironmon.Tracker.App.Tests.Settings;
using Ironmon.Tracker.Connection.Areas;
using Ironmon.Tracker.Connection.Diagnostics;
using Ironmon.Tracker.Connection.Knowledge;
using Ironmon.Tracker.Connection.Transport;
using Ironmon.Tracker.Protocol.Live;
using Ironmon.Tracker.Protocol.Pokemon;
using Ironmon.Tracker.Protocol.Transport;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using System.Net;
using System.Text;

namespace Ironmon.Tracker.App.Tests.Player;

/// <summary>
/// Exercises the rendered inventory through the same command session as the connected tracker.
/// </summary>
public sealed class BattleItemPanelTests
{
    private const string _battle = "battle-1";
    private const string _command = "command-7";
    private const string _actor = "Cinder";
    private const string _partner = "Clover";
    private const string _potion = "Potion";
    private const string _ether = "Ether";
    private const string _ball = "Poké Ball";
    private const string _original = "Grass Knot";
    private const string _temporary = "Copied move";
    private const string _fire = "FIRE";
    private const string _foe = "Sentle";
    private const string _other = "Vulruff";
    private const string _changed = "The command changed.";
    private const string _outOfBattle = "Out of battle";
    private const string _between = "Between turns";
    private const string _usePartner = "Use Potion on Clover";
    private const string _useActor = "Use Potion on Cinder";
    private const string _turn = "Cinder’s turn";
    private const string _preview = "→ 39";
    private const string _pickOriginal = "Choose an original move for Ether";
    private const string _useMove = "Use Ether on Grass Knot";
    private const string _throw = "Throw Poké Ball at Sentle";
    private const string _wholeTeam = "Throwing a ball uses the whole team’s turn.";
    private const string _ineligible = "no_effect";

    /// <summary>
    /// Checks recipient changes, advisory HP, original PP targets, rejected use and a successful retry.
    /// </summary>
    /// <returns>Completion of rendering and both simulated game replies.</returns>
    [Fact]
    public async Task OriginalMoveSelectionSurvivesRejectionAndQueuesOnce()
    {
        await WithPanel(async (panel, html, stream, session) =>
        {
            Assert.Contains(_turn, html());
            Assert.Contains(_usePartner, html());
            Assert.Contains(_preview, html());
            Assert.Equal(_actor, panel.BuildRequest()!.ActorId);
            Assert.Equal(_partner, panel.BuildRequest()!.RecipientId);
            await Click(panel, () => panel.SelectRecipient(_actor));
            Assert.Contains(_useActor, html());
            Assert.Contains(_turn, html());
            await Click(panel, () => panel.SelectRecipient(_partner));
            await Click(panel, () => panel.SelectCategory(BattleItemCategory.Status));
            Assert.Null(panel.BuildRequest());
            await Click(panel, () => panel.SelectCategory(BattleItemCategory.PpRestore));
            Assert.Contains(_pickOriginal, html());
            Assert.DoesNotContain(_temporary, html());
            Assert.Null(panel.BuildRequest());
            BattleItemSnapshot ether = panel.SelectedItem!;
            await panel.PickItem(ether, new() { Detail = 1 });
            await panel.PickItem(ether, new() { Detail = 2 });
            Assert.Equal(0, stream.Length);
            PlayerMoveSnapshot move = Assert.Single(panel.PartyMoves);
            await EventCallback.Factory.Create(panel, () => panel.PickMove(0, move, new() { Detail = 1 })).InvokeAsync();
            Assert.Contains(_useMove, html());
            Task pending = EventCallback.Factory.Create(panel, () => panel.PickMove(0, move, new() { Detail = 2 })).InvokeAsync();
            Assert.False(pending.IsCompleted);
            Assert.Null(panel.BuildRequest());
            await panel.UseItem();
            BattleItemUseRequestPayload request = Reply(stream, session, false);
            await pending;
            Assert.Equal(_command, request.CommandId);
            Assert.Equal(_original, request.MoveId);
            Assert.Equal(0, request.MoveIndex);
            Assert.Contains(_changed, html());
            Assert.Contains(_useMove, html());
            Assert.Equal(2, panel.SelectedItem!.Quantity);
            Task retry = panel.UseItem();
            Assert.Equal(_ether, Reply(stream, session, true).ItemId);
            await retry;
        });
    }

    /// <summary>
    /// Checks target identity, disallowed positions, replacement and the same-row shortcut.
    /// </summary>
    /// <returns>Completion of opponent selection and simulated game registration.</returns>
    [Fact]
    public async Task ThrowRequiresTheSameEligibleVisibleOpponent()
    {
        await WithPanel(async (panel, html, stream, session) =>
        {
            await Click(panel, () => panel.SelectCategory(BattleItemCategory.Other));
            Assert.Contains(_wholeTeam, html());
            Assert.Null(panel.BuildRequest());
            await panel.PickOpponent(panel.Enemies[0], new() { Detail = 1 });
            Assert.Null(panel.BuildRequest());
            EnemyPokemonSnapshot target = panel.Enemies[1];
            await EventCallback.Factory.Create(panel, () => panel.PickOpponent(target, new() { Detail = 1 })).InvokeAsync();
            Assert.Contains(_throw, html());
            await panel.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(BattleItemPanel.Enemies)] = new[] { Foe(_other, 3) }
            }));
            Assert.Null(panel.BuildRequest());
            Assert.Equal(0, stream.Length);
            await Click(panel, () => panel.SelectCategory(BattleItemCategory.Healing));
            BattleItemSnapshot potion = panel.SelectedItem!;
            await panel.PickItem(potion, new() { Detail = 1 });
            Task pending = panel.PickItem(potion, new() { Detail = 2 });
            Assert.Equal(_potion, Reply(stream, session, true).ItemId);
            await pending;
        });
    }

    /// <summary>
    /// Checks the field and closed command states without allowing a request to escape.
    /// </summary>
    /// <returns>Completion of both state transitions.</returns>
    [Fact]
    public async Task BrowsingDoesNotSendItemActions()
    {
        await WithPanel(async (panel, html, stream, session) =>
        {
            await panel.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(BattleItemPanel.InBattle)] = false
            }));
            Assert.Contains(_outOfBattle, html());
            Assert.Null(panel.BuildRequest());
            await panel.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(BattleItemPanel.Roster)] = null,
                [nameof(BattleItemPanel.Player)] = Runner(_actor, false),
                [nameof(BattleItemPanel.InBattle)] = true
            }));
            Assert.Contains(_between, html());
            await panel.UseItem();
            Assert.Equal(0, stream.Length);
        }, false);
    }

    /// <summary>
    /// Dispatches a component event and its associated rerender.
    /// </summary>
    /// <param name="panel">The mounted inventory.</param>
    /// <param name="callback">The user action.</param>
    /// <returns>The completion of the render event.</returns>
    private static Task Click(BattleItemPanel panel, Action callback)
        => EventCallback.Factory.Create(panel, callback).InvokeAsync();

    /// <summary>
    /// Reads exactly one outgoing request and answers its correlation identifier.
    /// </summary>
    /// <param name="stream">The in-memory game transport.</param>
    /// <param name="session">The tracker session.</param>
    /// <param name="accepted">Whether the game registered this item.</param>
    /// <returns>The outgoing action.</returns>
    private static BattleItemUseRequestPayload Reply(MemoryStream stream, TrackerRequestSession session, bool accepted)
    {
        TrackerMessage request = TrackerMessageCodec.Deserialize(Encoding.UTF8.GetString(stream.ToArray()).Trim());
        Assert.Equal(_battle, request.BattleId);
        stream.SetLength(0);
        BattleItemUseResponsePayload response = new() { Accepted = accepted, Message = _changed };
        Assert.True(session.TryComplete(TrackerMessageFactory.CreateResponse(request.RequestId!, response, request.RunId, request.BattleId)));
        return TrackerJson.DeserializePayload<BattleItemUseRequestPayload>(request.Payload);
    }

    /// <summary>
    /// Renders the production component using a memory-backed request session and its normal localized resources.
    /// </summary>
    /// <param name="run">Interactions to perform inside the renderer.</param>
    /// <param name="closes">Whether the last action should close the panel.</param>
    /// <returns>Completion after all interactions and callback assertions.</returns>
    private static async Task WithPanel(Func<BattleItemPanel, Func<string>, MemoryStream, TrackerRequestSession, Task> run, bool closes = true)
    {
        using MemoryStream stream = new();
        await using TrackerMessageWriter writer = new(stream, true);
        using TrackerRequestSession session = new(new TrackerDiagnosticsStore());
        session.Connect(writer);
        TrackerKnowledgeOptions storage = new(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));
        TrackerRequestClient client = new(session, new(0, _battle, false, TimeSpan.FromSeconds(2)), new(), new AreaDiscoveryStore(storage));
        PanelActivator activator = new();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddLocalization(options => options.ResourcesPath = TrackerLocalizationConstants.ResourcesPath);
        services.AddSingleton(client);
        services.AddSingleton(new PokemonSpriteDialogService());
        services.AddSingleton<IComponentActivator>(activator);
        services.AddSingleton<IJSRuntime, SettingsJsRuntime>();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using HtmlRenderer renderer = new(provider, provider.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            int closed = 0;
            PlayerPokemonSnapshot member = Runner(_partner);
            var view = await renderer.RenderComponentAsync<BattleItemPanel>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(BattleItemPanel.Player)] = member,
                [nameof(BattleItemPanel.Moves)] = member.StoredMoves,
                [nameof(BattleItemPanel.InBattle)] = true,
                [nameof(BattleItemPanel.BattleId)] = _battle,
                [nameof(BattleItemPanel.Enemies)] = new[] { Foe(_other, 1), Foe(_foe, 3) },
                [nameof(BattleItemPanel.Roster)] = new PlayerRosterSnapshot { Members = [Runner(_actor), member], ActorId = _actor, CommandId = _command },
                [nameof(BattleItemPanel.Closed)] = EventCallback.Factory.Create(activator, () => { closed++; })
            }));
            await run(activator.Panel!, () => WebUtility.HtmlDecode(view.ToHtmlString()), stream, session);
            Assert.Equal(closes ? 1 : 0, closed);
        });
    }

    /// <summary>
    /// Creates a visible opponent.
    /// </summary>
    /// <param name="name">The opponent's identity.</param>
    /// <param name="position">The battle position.</param>
    /// <returns>The opponent's public data.</returns>
    private static EnemyPokemonSnapshot Foe(string name, int position)
        => new() { EnemyId = name, Position = position, SpeciesId = name, SpeciesName = name };

    /// <summary>
    /// Creates one runner with game-provided advice.
    /// </summary>
    /// <param name="name">The runner identity.</param>
    /// <param name="open">Whether the game is accepting commands.</param>
    /// <returns>A player snapshot.</returns>
    private static PlayerPokemonSnapshot Runner(string name, bool open = true)
    {
        return new()
        {
            MemberId = name,
            Nickname = name,
            PokemonId = name,
            SpeciesId = name,
            SpeciesName = name,
            CurrentHp = 19,
            MaximumHp = 50,
            Status = string.Empty,
            Gender = string.Empty,
            Ability = string.Empty,
            Transformed = true,
            Moves = [new() { Id = _temporary, Name = _temporary, Type = _fire }],
            StoredMoves = [new() { Id = _original, Name = _original, Type = _fire, CurrentPp = 4, TotalPp = 20 }],
            Healing = new()
            {
                CommandOpen = open,
                CommandId = open ? _command : null,
                Items =
                [
                    new() { Id = _potion, Name = _potion, Quantity = 2, Description = _potion, RecoveryHp = 20 },
                    new() { Id = _ether, Name = _ether, Quantity = 2, Description = _ether, Category = BattleItemCategory.PpRestore, RequiresMove = true, MoveIndices = [0] },
                    new() { Id = _ball, Name = _ball, Quantity = 1, Description = _ball, Category = BattleItemCategory.Other, RequiresOpponent = true, PokeBall = true, TargetPositions = [3] },
                    new() { Id = _ineligible, Name = _ineligible, Quantity = 1, Description = _ineligible, Category = BattleItemCategory.Status, Unavailable = _ineligible }
                ]
            }
        };
    }

    /// <summary>
    /// Captures the production inventory during normal component activation.
    /// </summary>
    private sealed class PanelActivator : IComponentActivator
    {
        /// <summary>
        /// Gets the current inventory.
        /// </summary>
        internal BattleItemPanel? Panel { get; private set; }

        /// <summary>
        /// Creates one component and records the inventory instance.
        /// </summary>
        /// <param name="componentType">The requested component type.</param>
        /// <returns>A new component.</returns>
        public IComponent CreateInstance(Type componentType)
        {
            IComponent component = (IComponent)Activator.CreateInstance(componentType)!;
            if (component is BattleItemPanel panel)
                Panel = panel;

            return component;
        }
    }
}
