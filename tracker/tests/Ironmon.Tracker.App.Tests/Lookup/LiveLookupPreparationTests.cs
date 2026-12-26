using Ironmon.Tracker.Access;
using Ironmon.Tracker.App.Components.Common.Sprites;
using Ironmon.Tracker.App.Components.Lookup;
using Ironmon.Tracker.App.Components.Lookup.Areas;
using Ironmon.Tracker.Connection.Access;
using Ironmon.Tracker.Connection.Areas;
using Ironmon.Tracker.Connection.Diagnostics;
using Ironmon.Tracker.Connection.Knowledge;
using Ironmon.Tracker.Connection.RunState;
using Ironmon.Tracker.Connection.Transport;
using Ironmon.Tracker.Core.Coverage;
using Ironmon.Tracker.Protocol.Connection;
using Ironmon.Tracker.Protocol.Live;
using Ironmon.Tracker.Protocol.Lookup;
using Ironmon.Tracker.Protocol.Pokemon;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Reflection;
using System.Resources;

namespace Ironmon.Tracker.App.Tests.Lookup;

/// <summary>
/// Renders the production lookup gate across idle, progress, error, completion, and new-run transitions.
/// </summary>
public sealed class LiveLookupPreparationTests
{
    private const string _runId = "lookup-run";
    private const string _secondRunId = "next-lookup-run";
    private const string _version = "0.8.5";
    private const string _rootName = "IronmonLookupUiTests";
    private const string _tabRole = "role=\"tablist\"";
    private const string _backgroundHeading = "<h3>Preparing in the background</h3>";
    private const string _prioritizeAction = "Prioritize calculation";
    private const string _resourceName = "Ironmon.Tracker.App.Resources.Localization.TrackerResources";
    private const string _movesFrom = "Moves from";
    private const string _firstMember = "lead-12";
    private const string _secondMember = "partner-47";
    private const string _bothMembers = "both-runners";
    private const string _fire = "FIRE";
    private const string _electric = "ELECTRIC";
    private const string _poolFingerprint = "0123456789abcdef";
    private const string _changeMember = "SelectCoverageMember";
    private const string _selectSection = "SelectSection";
    private const string _openTrainerPokemon = "OpenPokemon";
    private const string _trainerDetail = "tracker-base-area-pokemon-lookup";
    private const BindingFlags _handler = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>
    /// Verifies preparation, area navigation and aggregate coverage through the same mounted live Lookup.
    /// </summary>
    /// <param name="doubles">Whether the connected game supplies two selectable runners.</param>
    /// <param name="trainerLookupAccess">Whether the connected development game authorizes trainer Pokémon detail lookup.</param>
    /// <returns>Completion after rendering the lookup and checking the run transitions.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task WorldTabsFollowFullActivePreparationAndResetForNewRuns(bool doubles, bool trainerLookupAccess)
    {
        string root = Path.Combine(Path.GetTempPath(), _rootName, Guid.NewGuid().ToString());
        TrackerKnowledgeOptions storage = new(root);
        TrackerConnectionState state = new();
        AreaDiscoveryStore discoveries = new(storage);
        using DiagnosticAccessService access = new(storage, new DiagnosticAccessTokenValidator(new DiagnosticAccessKeyring([])));
        using TrackerRequestSession session = new(new TrackerDiagnosticsStore());
        TrackerRequestClient requests = new(session, new TrackerConnectionOptions(0, _version, trainerLookupAccess, TimeSpan.FromSeconds(2)), state, discoveries);
        GameHandshakePayload game = new(_version, _version, true, trainerLookupAccess, root, _runId, null);
        PlayerPokemonSnapshot lead = Runner(doubles ? _firstMember : null, "Charmander", _fire);
        PlayerRosterSnapshot? roster = doubles ? new() { Members = [lead, Runner(_secondMember, "Pikachu", _electric)] } : null;
        TrackerRunState runs = new();
        TypeCoverageContextPayload coverage = new() { TrainerPolicy = "normal_only", NormalPoolSize = 4, NormalPoolFingerprint = _poolFingerprint, FusionPoolFingerprint = _poolFingerprint };
        GameCurrentStatePayload current = new(true, _runId, null, 0, player: lead, typeCoverage: coverage) { Roster = roster };
        state.Publish(TrackerConnectionStatus.Connected, game, current);
        runs.Recover(current);
        LookupActivator activator = new();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<Microsoft.JSInterop.IJSRuntime, Ironmon.Tracker.App.Tests.Settings.SettingsJsRuntime>();
        services.AddSingleton(state);
        services.AddSingleton(requests);
        services.AddSingleton(discoveries);
        services.AddSingleton(new TrackerKnowledgeStore(storage));
        services.AddSingleton(new PokemonSpriteDialogService());
        services.AddSingleton(access);
        services.AddSingleton(runs);
        services.AddSingleton<IComponentActivator>(activator);
        services.AddSingleton(new TypeCoverageDataset
        {
            GameVersion = _version, NormalPoolSize = 4, NormalPoolFingerprint = _poolFingerprint, FusionPoolFingerprint = _poolFingerprint,
            Profiles = [new() { Types = ["GRASS"], NormalCount = 3 }, new() { Types = ["WATER"], NormalCount = 1 }]
        });
        services.AddSingleton<IStringLocalizer<TrackerResources>>(new LookupLocalizer());
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using HtmlRenderer renderer = new(provider, provider.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            Dictionary<string, object?> parameters = new() { [nameof(LiveLookup.Roster)] = roster, [nameof(LiveLookup.SelectedMemberId)] = lead.MemberId };
            parameters[nameof(LiveLookup.SelectedMemberChanged)] = EventCallback.Factory.Create<string>(this, id =>
            {
                parameters[nameof(LiveLookup.SelectedMemberId)] = id;
                return activator.Lookup!.SetParametersAsync(ParameterView.FromDictionary(parameters));
            });
            HtmlRootComponent view = await renderer.RenderComponentAsync<LiveLookup>(ParameterView.FromDictionary(parameters));
            Assert.Contains("Calculate lookup data", view.ToHtmlString());
            Assert.DoesNotContain(_tabRole, view.ToHtmlString());
            Assert.DoesNotContain(_movesFrom, view.ToHtmlString());

            requests.ObtainabilityProgress.Begin(_runId, TrackerObtainabilityProgressScope.ActiveRun);
            requests.ObtainabilityProgress.Report(_runId, TrackerObtainabilityProgressScope.ActiveRun, new PokemonObtainabilityResponsePayload { Complete = true });
            Assert.DoesNotContain(_tabRole, view.ToHtmlString());
            Assert.Contains(_backgroundHeading, view.ToHtmlString());
            Assert.Contains(_prioritizeAction, view.ToHtmlString());
            Assert.DoesNotContain(_movesFrom, view.ToHtmlString());

            requests.ObtainabilityProgress.Fail(_runId, TrackerObtainabilityProgressScope.ActiveRun, "Calculation failed.");
            Assert.Contains("Retry calculation", view.ToHtmlString());
            Assert.DoesNotContain(_prioritizeAction, view.ToHtmlString());
            Assert.DoesNotContain(_tabRole, view.ToHtmlString());

            requests.ObtainabilityProgress.Begin(_runId, TrackerObtainabilityProgressScope.ArchivedRun);
            requests.ObtainabilityProgress.Report(_runId, TrackerObtainabilityProgressScope.ArchivedRun, new PokemonObtainabilityResponsePayload { BackgroundComplete = true });
            Assert.DoesNotContain(_tabRole, view.ToHtmlString());

            requests.ObtainabilityProgress.Report(_runId, TrackerObtainabilityProgressScope.ActiveRun, new PokemonObtainabilityResponsePayload { BackgroundComplete = true });
            string prepared = view.ToHtmlString();
            Assert.Contains(_tabRole, prepared);
            Assert.Contains("Trainers", prepared);
            Assert.Contains("Encounters", prepared);
            Assert.Contains("Items", prepared);
            Assert.Contains("Type Coverage", prepared);
            Assert.DoesNotContain("Calculate lookup data", prepared);
            await CheckCoverageAsync(activator, view, runs, doubles);
            await CheckEncounterReturnAsync(activator, view, trainerLookupAccess);
            if (trainerLookupAccess)
                await CheckLeavingTrainerDetailsAsync(activator, view);

            state.Publish(TrackerConnectionStatus.Connected, game, new GameCurrentStatePayload(true, _secondRunId, null, 1));
            Assert.Contains("Calculate lookup data", view.ToHtmlString());
            Assert.DoesNotContain(_tabRole, view.ToHtmlString());
            Assert.DoesNotContain(_movesFrom, view.ToHtmlString());
        });
    }

    /// <summary>
    /// Opens an encounter in the available detail view, then verifies Back restores its original scroll anchor.
    /// </summary>
    /// <param name="components">The live lookup and its mounted area explorer.</param>
    /// <param name="view">The rendered tracker markup.</param>
    /// <param name="fullLookup">Whether the current game authorizes arbitrary species lookup.</param>
    /// <returns>Completion after verifying the forward and return navigation.</returns>
    private static async Task CheckEncounterReturnAsync(LookupActivator components, HtmlRootComponent view, bool fullLookup)
    {
        const string entryId = "encounter:1:0:Land:0";
        await SelectSectionAsync(components.Lookup!, LiveLookupSection.Encounters);
        AreaLookupExplorer areas = components.Areas!;
        const string move = "Thunder Shock";
        const string ability = "Static";
        AreaEncounterSpecies species = new("PIKACHU:0", "Pikachu", null, 5, 7, false)
        {
            BattleSet = new()
            {
                Abilities = [new() { Id = "STATIC", Name = ability, Description = string.Empty }],
                Moves = [new() { Id = "THUNDERSHOCK", Name = move, Type = _electric, Source = string.Empty, Origin = string.Empty }],
                MoveSets = [new() { Levels = [5, 6, 7], MoveIds = ["THUNDERSHOCK"] }]
            }
        };
        var open = typeof(AreaLookupExplorer).GetMethod("OpenEncounterPokemon", _handler)!;
        await EventCallback.Factory.Create(areas, () => { open.Invoke(areas, [entryId, species]); }).InvokeAsync();
        string detail = view.ToHtmlString();
        Assert.Contains("Back to encounters", detail);
        if (!fullLookup)
        {
            Assert.Contains("Starting moves", detail);
            Assert.Contains(move, detail);
            Assert.Contains(ability, detail);
        }

        Assert.DoesNotContain("Back to trainers", detail);
        var close = typeof(AreaLookupExplorer).GetMethod("ClosePokemon", _handler)!;
        await EventCallback.Factory.Create(areas, () => { close.Invoke(areas, []); }).InvokeAsync();
        Assert.DoesNotContain("Back to encounters", view.ToHtmlString());
        Assert.Equal(entryId, typeof(AreaLookupExplorer).GetField("_pendingScrollKey", _handler)!.GetValue(areas));
    }

    /// <summary>
    /// Opens the trainer's Pokémon detail and uses each sibling area tab while the same explorer remains mounted.
    /// </summary>
    /// <param name="components">The live outer navigation and its real area explorer.</param>
    /// <param name="view">The retained tracker markup.</param>
    /// <returns>Completion after verifying the old detail closes on both destinations.</returns>
    private static async Task CheckLeavingTrainerDetailsAsync(LookupActivator components, HtmlRootComponent view)
    {
        foreach (var destination in new[] { LiveLookupSection.Items, LiveLookupSection.Encounters })
        {
            await SelectSectionAsync(components.Lookup!, LiveLookupSection.Trainers);
            var areas = components.Areas!;
            var open = typeof(AreaLookupExplorer).GetMethod(_openTrainerPokemon, _handler)!;
            await EventCallback.Factory.Create(areas, () => { open.Invoke(areas, ["route-trainer", "PIKACHU:0"]); }).InvokeAsync();
            Assert.Contains(_trainerDetail, view.ToHtmlString());
            Assert.Contains("Back to trainers", view.ToHtmlString());
            await SelectSectionAsync(components.Lookup!, destination);
            Assert.Same(areas, components.Areas);
            Assert.DoesNotContain(_trainerDetail, view.ToHtmlString());
            Assert.DoesNotContain("Back to trainers", view.ToHtmlString());
        }
    }

    /// <summary>
    /// Checks section-specific placement and verifies how many of the three Grass and one Water opponents take double damage.
    /// </summary>
    /// <param name="components">The mounted lookup and coverage panel receiving user input.</param>
    /// <param name="view">The retained HTML output, including the production coverage calculator.</param>
    /// <param name="runs">The live source of moveset and roster updates.</param>
    /// <param name="doubles">Whether this run should support switching the move source.</param>
    /// <returns>Completion of the section changes and the selected runner's coverage calculation.</returns>
    private static async Task CheckCoverageAsync(LookupActivator components, HtmlRootComponent view, TrackerRunState runs, bool doubles)
    {
        LiveLookup lookup = components.Lookup!;
        foreach (var section in new[] { LiveLookupSection.Encounters, LiveLookupSection.Trainers, LiveLookupSection.Items })
        {
            await SelectSectionAsync(lookup, section);
            Assert.DoesNotContain(_movesFrom, view.ToHtmlString());
        }

        await SelectSectionAsync(lookup, LiveLookupSection.TypeCoverage);
        string first = WebUtility.HtmlDecode(view.ToHtmlString());
        Assert.Contains("FIRE is available from a current damaging move.", first);
        Assert.Matches(@"2×</span>\s*<strong>3</strong>", first);
        if (!doubles)
        {
            Assert.DoesNotContain(_movesFrom, first);
            Assert.DoesNotContain(_bothMembers, first);
            return;
        }

        Assert.Contains(_movesFrom, first);
        Assert.Matches($"""<option(?=[^>]*value="{_firstMember}")(?=[^>]*\bselected\b)""", first);
        Assert.Contains("Pikachu</option>", first);
        var change = typeof(LiveLookup).GetMethod(_changeMember, _handler)!;
        await (Task)change.Invoke(lookup, [new ChangeEventArgs { Value = _secondMember }])!;
        string second = WebUtility.HtmlDecode(view.ToHtmlString());
        Assert.Equal(_secondMember, lookup.SelectedMemberId);
        Assert.Matches($"""<option(?=[^>]*value="{_secondMember}")(?=[^>]*\bselected\b)""", second);
        Assert.Contains("ELECTRIC is available from a current damaging move.", second);
        Assert.DoesNotContain("FIRE is available from a current damaging move.", second);
        Assert.Matches(@"2×</span>\s*<strong>1</strong>", second);

        await SelectSectionAsync(lookup, LiveLookupSection.Items);
        Assert.DoesNotContain(_movesFrom, view.ToHtmlString());
        await SelectSectionAsync(lookup, LiveLookupSection.TypeCoverage);
        Assert.Equal(second, WebUtility.HtmlDecode(view.ToHtmlString()));

        await EventCallback.Factory.Create(lookup, () => (Task)change.Invoke(lookup, [new ChangeEventArgs { Value = _bothMembers }])!).InvokeAsync();
        string combined = WebUtility.HtmlDecode(view.ToHtmlString());
        Assert.Matches($"""<option(?=[^>]*value="{_bothMembers}")(?=[^>]*\bselected\b)[^>]*>Both Pokémon</option>""", combined);
        Assert.Equal(_secondMember, lookup.SelectedMemberId);
        Assert.Contains("FIRE is available from a current damaging move.", combined);
        Assert.Contains("ELECTRIC is available from a current damaging move.", combined);
        Assert.Matches(@"2×</span>\s*<strong>4</strong>", combined);

        var panel = components.Coverage!;
        await EventCallback.Factory.Create(panel, () => { typeof(TypeCoveragePanel).GetMethod("ToggleType", _handler)!.Invoke(panel, [_fire]); }).InvokeAsync();
        runs.UpdateRoster(new() { Members = [Runner(_secondMember, "Pikachu", _electric), Runner(_firstMember, "Charmander", "ICE")] });
        string manual = WebUtility.HtmlDecode(view.ToHtmlString());
        Assert.Contains("ICE is available from a current damaging move.", manual);
        Assert.DoesNotContain("FIRE is available from a current damaging move.", manual);
        Assert.Matches(@"2×</span>\s*<strong>1</strong>", manual);
        await EventCallback.Factory.Create(panel, () => { typeof(TypeCoveragePanel).GetMethod("ResetToCurrentMoves", _handler)!.Invoke(panel, null); }).InvokeAsync();
        Assert.Matches(@"2×</span>\s*<strong>4</strong>", WebUtility.HtmlDecode(view.ToHtmlString()));

        await (Task)change.Invoke(lookup, [new ChangeEventArgs { Value = _secondMember }])!;
        Assert.Equal(second, WebUtility.HtmlDecode(view.ToHtmlString()));
    }

    /// <summary>
    /// Dispatches the same section selection and rerender that the tab's click callback performs.
    /// </summary>
    /// <param name="lookup">The mounted lookup component.</param>
    /// <param name="section">The tab to open.</param>
    /// <returns>Completion of the click and resulting render.</returns>
    private static Task SelectSectionAsync(LiveLookup lookup, LiveLookupSection section)
        => EventCallback.Factory.Create(lookup, () => { typeof(LiveLookup).GetMethod(_selectSection, _handler)!.Invoke(lookup, [section]); }).InvokeAsync();

    /// <summary>
    /// Creates a runner with one damaging move and an independent stable identity.
    /// </summary>
    /// <param name="member">The Doubles member identity, or null for Singles.</param>
    /// <param name="name">The species name displayed by the picker.</param>
    /// <param name="type">The damaging move's type.</param>
    /// <returns>The player's current snapshot with a single move source.</returns>
    private static PlayerPokemonSnapshot Runner(string? member, string name, string type)
        => new()
        {
            MemberId = member,
            PokemonId = name,
            SpeciesId = name,
            SpeciesName = name,
            Nickname = name,
            Gender = string.Empty,
            Ability = string.Empty,
            Status = string.Empty,
            Healing = new(),
            Moves = [new() { Id = type, Name = type, Type = type, Category = MoveCategory.Special }]
        };

    /// <summary>
    /// Captures the production lookup instance while letting its real child components render.
    /// </summary>
    private sealed class LookupActivator : IComponentActivator
    {
        /// <summary>
        /// Gets the mounted lookup used for callbacks.
        /// </summary>
        internal LiveLookup? Lookup { get; private set; }

        /// <summary>
        /// Gets the area explorer shared by the Trainers, Encounters and Items sections.
        /// </summary>
        internal AreaLookupExplorer? Areas { get; private set; }

        /// <summary>
        /// Gets the coverage calculator for the selected moves.
        /// </summary>
        internal TypeCoveragePanel? Coverage { get; private set; }

        /// <summary>
        /// Creates the requested production component and records the parent lookup.
        /// </summary>
        /// <param name="componentType">The component requested by the renderer.</param>
        /// <returns>The new component instance.</returns>
        public IComponent CreateInstance(Type componentType)
        {
            IComponent component = (IComponent)Activator.CreateInstance(componentType)!;
            if (component is LiveLookup lookup)
            {
                Lookup = lookup;
            }
            else if (component is AreaLookupExplorer areas)
            {
                Areas = areas;
            }
            else if (component is TypeCoveragePanel coverage)
            {
                Coverage = coverage;
            }

            return component;
        }
    }

    /// <summary>
    /// Reads the production resource set without depending on the desktop assembly's startup services.
    /// </summary>
    private sealed class LookupLocalizer : IStringLocalizer<TrackerResources>
    {
        private readonly ResourceManager _resources = new(_resourceName, typeof(TrackerResources).Assembly);

        /// <summary>
        /// Gets production text for one resource key.
        /// </summary>
        public LocalizedString this[string name] => new(name, _resources.GetString(name) ?? name);

        /// <summary>
        /// Gets formatted production text for one resource key.
        /// </summary>
        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(this[name].Value, arguments));

        /// <summary>
        /// Provides the unused resource enumeration contract.
        /// </summary>
        /// <param name="includeParentCultures">Whether parent cultures should be included.</param>
        /// <returns>An empty sequence because rendering requests keys directly.</returns>
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
