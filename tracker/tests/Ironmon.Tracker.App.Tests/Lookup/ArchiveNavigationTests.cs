using Ironmon.Tracker.App.Components.Common.Sprites;
using Ironmon.Tracker.App.Components.Lookup;
using Ironmon.Tracker.App.Components.Lookup.Archive;
using Ironmon.Tracker.App.Components.Lookup.Research;
using Ironmon.Tracker.App.Seeds;
using Ironmon.Tracker.App.Tests.Settings;
using Ironmon.Tracker.Connection.Access;
using Ironmon.Tracker.Connection.Areas;
using Ironmon.Tracker.Connection.CompletedRuns;
using Ironmon.Tracker.Connection.Diagnostics;
using Ironmon.Tracker.Connection.Knowledge;
using Ironmon.Tracker.Connection.Obtainability;
using Ironmon.Tracker.Connection.Transport;
using Ironmon.Tracker.Protocol.Lookup;
using Ironmon.Tracker.Protocol.Pokemon;
using Ironmon.Tracker.Protocol.Transport;
using Ironmon.Tracker.Seeds;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Sections;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using System.Reflection;
using System.Resources;

namespace Ironmon.Tracker.App.Tests.Lookup;

/// <summary>
/// Verifies archive navigation scope, real run selection, and save-file history filtering.
/// </summary>
public sealed partial class ArchiveNavigationTests
{
    private const string _fixture = "navigation-fixture";
    private const string _firstRun = "first-run";
    private const string _secondRun = "second-run";
    private const string _legacyRun = "legacy-run";
    private const string _firstSlot = "File A";
    private const string _secondSlot = "File B";
    private const string _result = "lost";
    private const string _resourceName = "Ironmon.Tracker.App.Resources.Localization.TrackerResources";
    private const string _render = "StateHasChanged";
    private const string _selectRun = "SelectRun";
    private const string _showHistory = "ShowHistory";
    private const string _toggle = "Toggle";
    private const string _selectFile = "SelectFile";
    private const string _pickRun = "SelectRunAsync";
    private const string _pickerMenu = "archive-run-menu";
    private const string _pickerCapture = "IRONMON_PRISM_CAPTURE";
    private const string _pickerPreview = "archive-picker.html";
    private const string _openHistory = "OpenHistoryAsync";
    private const string _keyDown = "HandleKeyDown";
    private const string _selectSlot = "SelectSlot";
    private const string _selectSection = "SelectSection";
    private const string _selectedSection = "_selectedSection";
    private const string _historyRun = "OpenHistoryRun";
    private const string _runTabs = "tracker-base-lookup-tabs tracker-base-archive-tabs";
    private const string _navigationSection = "archive-navigation";
    private const BindingFlags _members = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string _historyEntries = "_entries";
    private const string _openHistoryPokemon = "OpenPokemonAsync";
    private const string _historyPokemonId = "B117H339:0";
    private const string _historyPokemonName = "Syldra";
    private const string _historyPreviewVariable = "IRONMON_ARCHIVE_HISTORY_PREVIEW";
    private const string _historyNativeFixtureVariable = "IRONMON_ARCHIVE_HISTORY_NATIVE_FIXTURE";
    private const string _historyGameRootProperty = "game_root";
    private const string _historyEvolutionId = "RAICHU:0";
    private const string _historyEvolutionName = "Raichu with a very long remembered nickname";
    private const string _historyStarterId = "PIKACHU:0";
    private const string _historyStarterName = "Pikachu";

    /// <summary>
    /// Keeps the latest and historical species in their own stable team lanes after an evolution.
    /// </summary>
    /// <returns>The rendered history verification task.</returns>
    [Fact]
    public async Task DoublesHistoryGroupsEachMemberAndMarksBothLatestStages()
    {
        await RenderAsync<ArchiveHost>([], async (components, html) =>
        {
            ArchivePokemonHistory history = components.Get<ArchivePokemonHistory>();
            Collection.RunPokemonHistoryEntry[] entries =
            [
                new(3, _historyPokemonId, _historyPokemonName, null, 27, Collection.RunPokemonTransition.FusionPivot) { RunnerLane = 1 },
                new(2, _historyEvolutionId, _historyEvolutionName, null, 19, Collection.RunPokemonTransition.Evolution) { RunnerLane = 0 },
                new(1, _historyStarterId, _historyStarterName, null, 10, Collection.RunPokemonTransition.Starter) { RunnerLane = 0 }
            ];
            typeof(ArchivePokemonHistory).GetField(_historyEntries, _members)!.SetValue(history, entries);
            await InvokeAsync(history, _render);
            string markup = html();
            Assert.Contains("<h4>Team member 1</h4>", markup);
            Assert.Contains("<h4>Team member 2</h4>", markup);
            Assert.Equal(2, markup.Split("Last Pokémon · ", StringSplitOptions.None).Length - 1);
            Assert.True(markup.IndexOf(_historyStarterName, StringComparison.Ordinal) < markup.IndexOf("<h4>Team member 2", StringComparison.Ordinal));
        });
    }

    /// <summary>
    /// Inspects the starting and final sets, newest-first swaps, and the separate Woods grant after a protocol round trip.
    /// </summary>
    /// <returns>Completion after rendering each archived view with the shared move rows.</returns>
    [Fact]
    public async Task ArchivedAdaptiveMachinesRetainTheExactEarlierReward()
    {
        const string start = "Tackle";
        const string award = "Growl";
        const string final = "Ember";
        const string firstDonor = "Lombre";
        const string latestDonor = "Electrike";
        const string woods = "Petalburg Woods";
        const string type = "NORMAL";
        const string source = "partner_machine";
        const string label = "Adaptive Machine";
        const string openReward = "OpenReward";
        const string showFinal = "ShowFinal";
        const string closeEntry = "CloseEntry";
        ArchivedAdaptiveMachineSetsPayload snapshot = new()
        {
            StartingSets = [[start]],
            FinalSets = [[final]],
            Moves = new[] { start, award, final }.ToDictionary(name => name, name =>
                new MoveAccessEntrySnapshot { Id = name, Name = name, Type = type, Source = source, SourceLabel = label }),
            Replacements =
            [
                new() { Donor = firstDonor, PreviousMoves = [start], Moves = [award] },
                new() { Donor = latestDonor, PreviousMoves = [award], Moves = [final] }
            ],
            Reward = new() { Area = woods, Moves = [award] }
        };

        var saved = TrackerJson.DeserializePayload<ArchivedAdaptiveMachineSetsPayload>(TrackerJson.SerializePayload(snapshot));
        await RenderAsync<ArchivedAdaptiveMachineSets>(new() { [nameof(ArchivedAdaptiveMachineSets.Archive)] = saved }, async (components, html) =>
        {
            ArchivedAdaptiveMachineSets view = components.Get<ArchivedAdaptiveMachineSets>();
            string overview = html();
            Assert.Contains(start, overview);
            Assert.Contains("am-all-sets", overview);
            Assert.Contains(woods, overview);
            await InvokeAsync(view, "OpenLog");
            string log = html();
            Assert.Contains(latestDonor, log);
            Assert.True(log.IndexOf(latestDonor, StringComparison.Ordinal) < log.IndexOf(firstDonor, StringComparison.Ordinal));
            await InvokeAsync(view, "OpenReplacement", saved.Replacements[0]);
            Assert.Contains(start, html());
            Assert.Contains(award, html());
            await InvokeAsync(view, closeEntry);
            Assert.Contains(firstDonor, html());
            await InvokeAsync(view, "CloseLog");
            await InvokeAsync(view, showFinal);
            Assert.Contains(final, html());
            await InvokeAsync(view, openReward);
            Assert.Contains(award, html());
            Assert.DoesNotContain(final, html());
            await InvokeAsync(view, closeEntry);
            Assert.Contains(final, html());
        });
    }

    /// <summary>
    /// Opens recorded runners through the normal selected-run Pokemon tab, including repeated selections.
    /// </summary>
    /// <returns>The rendered history and integrated navigation verification task.</returns>
    [Fact]
    public async Task RunnerHistoryShowsNewestFirstAndOpensNormalArchivedPokemon()
    {
        string? nativeFixture = Environment.GetEnvironmentVariable(_historyNativeFixtureVariable);
        using System.Text.Json.JsonDocument? native = string.IsNullOrWhiteSpace(nativeFixture) ? null : System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(nativeFixture));
        Dictionary<string, object?> parameters = native is null ? [] : new() { [nameof(ArchiveHost.GameRoot)] = native.RootElement.GetProperty(_historyGameRootProperty).GetString() };
        await RenderAsync<ArchiveHost>(parameters, async (components, html) =>
        {
            ArchiveView archive = components.Get<ArchiveView>();
            ArchivePokemonHistory history = components.Get<ArchivePokemonHistory>();
            Collection.RunPokemonHistoryEntry[] entries =
            [
                new(3, _historyPokemonId, _historyPokemonName, null, 27, Collection.RunPokemonTransition.FusionPivot),
                new(2, _historyEvolutionId, _historyEvolutionName, null, 19, Collection.RunPokemonTransition.Evolution),
                new(1, _historyStarterId, _historyStarterName, null, 16, Collection.RunPokemonTransition.Starter)
            ];
            if (native is not null)
            {
                string gameRoot = native.RootElement.GetProperty(_historyGameRootProperty).GetString()!;
                entries = [.. entries.Select(entry => entry with { SpritePath = ArchivedPokemonSpriteLoader.Resolve(gameRoot, entry.SpeciesId, null) })];
                Assert.All(entries, entry => Assert.NotNull(entry.SpritePath));
            }
            typeof(ArchivePokemonHistory).GetField(_historyEntries, _members)!.SetValue(history, entries);
            await InvokeAsync(history, _render);
            if (native is not null)
                Assert.Equal(entries.Length, html().Split("class=\"pokemon-sprite-image\"", StringSplitOptions.None).Length - 1);
            Assert.Contains("Last Pokémon · Fusion pivot", html());
            Assert.Contains("Lv. 27", html());
            Assert.True(html().IndexOf("<strong>Syldra</strong>", StringComparison.Ordinal) < html().IndexOf("<strong>Pikachu</strong>", StringComparison.Ordinal));
            string? preview = Environment.GetEnvironmentVariable(_historyPreviewVariable);
            if (!string.IsNullOrWhiteSpace(preview))
                await File.WriteAllTextAsync(preview, html());

            await InvokeAsync(history, _openHistoryPokemon, _historyPokemonId);
            PokemonLookupExplorer first = components.Get<PokemonLookupExplorer>();
            Assert.Equal(ArchiveSection.Pokemon, typeof(ArchiveView).GetField(_selectedSection, _members)!.GetValue(archive));
            Assert.Equal(_historyPokemonId, first.RequestedSpeciesId);
            await InvokeAsync(archive, _selectSection, ArchiveSection.Summary);
            await InvokeAsync(history, _openHistoryPokemon, _historyPokemonId);
            Assert.NotSame(first, components.Get<PokemonLookupExplorer>());
            Assert.Equal(_historyPokemonId, components.Get<PokemonLookupExplorer>().RequestedSpeciesId);
            await InvokeAsync(archive, _selectRun, _firstRun);
            Assert.Null(components.Get<PokemonLookupExplorer>().RequestedSpeciesId);
        });
    }

    /// <summary>
    /// Keeps the history view outside run tabs and lets header navigation reopen the selected run.
    /// </summary>
    /// <returns>The integrated archive navigation verification task.</returns>
    [Fact]
    public async Task HeaderSelectionAndGlobalHistoryHaveSeparateScopes()
    {
        await RenderAsync<ArchiveHost>([], async (components, html) =>
        {
            Assert.Contains("archive-run-trigger", html());
            Assert.Contains(_runTabs, html());
            ArchiveView archive = components.Get<ArchiveView>();
            PokemonLookupExplorer explorer = components.Get<PokemonLookupExplorer>();
            await InvokeAsync(archive, _selectSection, ArchiveSection.Pokemon);
            await InvokeAsync(archive, _selectSection, ArchiveSection.Summary);
            await InvokeAsync(archive, _selectSection, ArchiveSection.Pokemon);
            Assert.Same(explorer, components.Get<PokemonLookupExplorer>());
            Assert.Contains("aria-label=\"Pokémon\"", html());
            Assert.Contains("aria-selected=\"true\"", html());
            await InvokeAsync(archive, _showHistory);
            Assert.DoesNotContain(_runTabs, html());
            Assert.Contains("Save-file history", html());
            await InvokeAsync(archive, _selectRun, _secondRun);
            Assert.Equal(ArchiveSection.Pokemon, typeof(ArchiveView).GetField(_selectedSection, _members)!.GetValue(archive));
            Assert.Contains(_runTabs, html());
            Assert.Contains("Run 2", html());
            Assert.DoesNotContain("archive-save-history", html());
            await InvokeAsync(archive, _selectRun, _fixture);
            Assert.Contains("Run 2", html());
            await InvokeAsync(archive, _showHistory);
            await InvokeAsync(archive, _historyRun, _firstRun);
            Assert.Equal(ArchiveSection.Summary, typeof(ArchiveView).GetField(_selectedSection, _members)!.GetValue(archive));
        });
    }

    /// <summary>
    /// Keeps the header picker mounted when the archive refreshes between focusing and clicking a control.
    /// </summary>
    /// <returns>Completion after filtering and selecting an archived run through the header outlet.</returns>
    [Fact]
    public async Task HeaderPickerSurvivesArchiveRefreshUntilRunSelection()
    {
        await RenderAsync<ArchiveHost>([], async (components, html) =>
        {
            ArchiveView archive = components.Get<ArchiveView>();
            await InvokeAsync(archive, _selectRun, _firstRun);
            ArchiveRunPicker picker = components.Get<ArchiveRunPicker>();
            await InvokeAsync(picker, _toggle);
            Assert.Contains(_pickerMenu, html());
            if (Environment.GetEnvironmentVariable(_pickerCapture) is { Length: > 0 } directory)
                await File.WriteAllTextAsync(Path.Combine(directory, _pickerPreview), html());

            await InvokeAsync(archive, _render);
            Assert.Same(picker, components.Get<ArchiveRunPicker>());
            Assert.Contains(_pickerMenu, html());
            await InvokeAsync(picker, _selectFile, _secondSlot);
            await InvokeAsync(archive, _render);
            Assert.Contains(_pickerMenu, html());
            Assert.Contains("Run 2", html());
            Assert.Equal(_firstRun, picker.SelectedRecipe?.RunId);
            await InvokeAsync(picker, _pickRun, _secondRun);
            Assert.DoesNotContain(_pickerMenu, html());
            Assert.Equal(_secondRun, components.Get<ArchiveRunPicker>().SelectedRecipe?.RunId);
        });
    }

    /// <summary>
    /// Exposes legacy recipes and global history while allowing keyboard dismissal.
    /// </summary>
    /// <returns>The picker interaction verification task.</returns>
    [Fact]
    public async Task PickerRetainsLegacyRunsAndDismissesBeforeHistory()
    {
        int historyRequests = 0;
        await RenderAsync<ArchiveRunPicker>(new()
        {
            [nameof(ArchiveRunPicker.Recipes)] = new[] { CreateRecipe(_firstRun, _firstSlot, 1), CreateRecipe(_legacyRun, null, 0) },
            [nameof(ArchiveRunPicker.HistoryRequested)] = EventCallback.Factory.Create(this, () => historyRequests++)
        }, async (components, html) =>
        {
            ArchiveRunPicker picker = components.Get<ArchiveRunPicker>();
            await InvokeAsync(picker, _toggle);
            Assert.Contains("Save file not recorded", html());
            Assert.Contains("All save files", html());
            await InvokeAsync(picker, _keyDown, new KeyboardEventArgs { Key = "Escape" });
            Assert.DoesNotContain("archive-run-menu", html());
            await InvokeAsync(picker, _toggle);
            await InvokeAsync(picker, _openHistory);
            Assert.Equal(1, historyRequests);
            Assert.DoesNotContain("archive-run-menu", html());
        });
    }

    /// <summary>
    /// Checks the archived team labels without resolving an active run or disclosing unrecorded forms.
    /// </summary>
    [Fact]
    public void RecordedSpeciesUsesDexAndFusionIdentitiesForKnownForms()
    {
        var starter = RecordedSpecies.Describe("EEVEE:0");
        Assert.Equal("#133", starter.Label);
        Assert.Equal("NORMAL", Assert.Single(starter.Types));

        var fusion = RecordedSpecies.Describe("B296H148:0");
        Assert.Equal("B296H148", fusion.Label);
        Assert.Equal(new[] { "DRAGON", "STEEL" }, fusion.Types);

        var unknown = RecordedSpecies.Describe("EEVEE:99");
        Assert.Equal("EEVEE:99", unknown.Label);
        Assert.Empty(unknown.Types);
    }

    /// <summary>
    /// Opens the active run on its own page and resets paging when browsing other files.
    /// </summary>
    /// <returns>The archive picker interaction check.</returns>
    [Fact]
    public async Task RunPickerFollowsSelectedFileAndRestoresItsPageWhenReopened()
    {
        CompletedRunRecipePayload selected = CreateRecipe(_firstRun, _firstSlot, 31);
        CompletedRunRecipePayload[] recipes =
        [
            .. Enumerable.Range(32, 6).Select(number => CreateRecipe(_firstRun + number, _firstSlot, number)),
            selected,
            CreateRecipe(_secondRun, _secondSlot, 42)
        ];
        await RenderAsync<ArchiveRunPicker>(new()
        {
            [nameof(ArchiveRunPicker.Recipes)] = recipes,
            [nameof(ArchiveRunPicker.SelectedRecipe)] = selected
        }, async (components, html) =>
        {
            ArchiveRunPicker picker = components.Get<ArchiveRunPicker>();
            await InvokeAsync(picker, _toggle);
            Assert.Contains("Page 2 of 2", html());
            Assert.Contains("Run 31", html());
            Assert.DoesNotContain("Run 42", html());
            await InvokeAsync(picker, _selectFile, _secondSlot);
            Assert.Contains("Run 42", html());
            Assert.DoesNotContain("archive-pager", html());
            await InvokeAsync(picker, _keyDown, new KeyboardEventArgs { Key = "Escape" });
            await InvokeAsync(picker, _toggle);
            Assert.Contains("Page 2 of 2", html());
            Assert.DoesNotContain("Run 42", html());
        });
    }

    /// <summary>
    /// Filters recorded runs by file without substituting archive counts for authoritative totals.
    /// </summary>
    /// <returns>The history rendering verification task.</returns>
    [Fact]
    public async Task HistoryFiltersFilesAndKeepsUnknownRecipesAccessible()
    {
        CompletedRunRecipePayload first = CreateRecipe(_firstRun, _firstSlot, 31);
        CompletedRunRecipePayload second = CreateRecipe(_secondRun, _secondSlot, 42);
        await RenderAsync<SaveSlotAttemptHistory>(new()
        {
            [nameof(SaveSlotAttemptHistory.Slots)] = new[] { new KeyValuePair<string, RunStatisticsPayload>(_firstSlot, first.Statistics!), new KeyValuePair<string, RunStatisticsPayload>(_secondSlot, second.Statistics!) },
            [nameof(SaveSlotAttemptHistory.CurrentSaveSlot)] = _firstSlot,
            [nameof(SaveSlotAttemptHistory.Recipes)] = new[] { first, second, CreateRecipe(_legacyRun, null, 0) }
        }, async (components, html) =>
        {
            Assert.Contains("Run 31", html());
            Assert.DoesNotContain("Run 42", html());
            Assert.Contains("Save file not recorded", html());
            Assert.Contains("<strong>7</strong>", html());
            await InvokeAsync(components.Get<SaveSlotAttemptHistory>(), _selectSlot, _secondSlot);
            Assert.DoesNotContain("Run 31", html());
            Assert.Contains("Run 42", html());
            var history = components.Get<SaveSlotAttemptHistory>();
            await InvokeAsync(history, _keyDown, new KeyboardEventArgs { Key = "ArrowRight" });
            Assert.Contains("aria-selected=\"true\">Unassigned", html());
            await InvokeAsync(history, _keyDown, new KeyboardEventArgs { Key = "ArrowRight" });
            Assert.Contains("Run 31", html());
            Assert.DoesNotContain("Run 42", html());
        });
    }

    /// <summary>
    /// Creates a valid deterministic recipe with optional recorded statistics.
    /// </summary>
    /// <param name="id">The run identifier.</param>
    /// <param name="slot">The save-file identity, or null for a legacy recipe.</param>
    /// <param name="attempt">The recorded attempt number.</param>
    /// <param name="collectionAttempts">The exact ownership histories associated with this archived run.</param>
    /// <returns>A recipe accepted by the production archive.</returns>
    private static CompletedRunRecipePayload CreateRecipe(string id, string? slot, int attempt, IReadOnlyList<string>? collectionAttempts = null)
        => new()
        {
            RunId = id, Result = _result, GenerationProfileId = new string('a', 64), GameVersion = _fixture, IronmonVersion = _fixture,
            Configuration = new() { SchemaVersion = 1, WildPolicy = _fixture, TrainerPolicy = _fixture, UnfusionSetting = _fixture },
            SpeciesGenerator = new() { Version = 1, PoolFingerprint = _fixture }, AbilityGenerator = new() { Version = 1, PoolSize = 1, PoolFingerprint = _fixture }, PlayerFusionGenerator = new() { Version = 3, PoolSize = 1, PoolFingerprint = _fixture },
            Statistics = slot is null ? null : new() { SchemaVersion = 1, Result = _result, SaveSlot = slot, AttemptNumber = attempt, AttemptsStarted = 7 },
            CollectionAttemptIds = collectionAttempts ?? []
        };

    /// <summary>
    /// Renders production components with isolated persistence and an optional fixture transport.
    /// </summary>
    /// <typeparam name="T">The root component type.</typeparam>
    /// <param name="parameters">The component parameters.</param>
    /// <param name="check">The rendered interaction checks.</param>
    /// <param name="prepareCollection">Optional durable ownership fixture preparation before rendering.</param>
    /// <param name="connect">Optional setup for a test-owned game connection.</param>
    /// <returns>The complete rendering and verification task.</returns>
    private static async Task RenderAsync<T>(Dictionary<string, object?> parameters, Func<CapturingActivator, Func<string>, Task> check, Func<Ironmon.Tracker.Collection.GameplayCollectionStore, Task>? prepareCollection = null, Action<TrackerRequestSession, TrackerConnectionState, DiagnosticAccessService>? connect = null) where T : IComponent
    {
        string directory = Path.Combine(Path.GetTempPath(), _fixture, Guid.NewGuid().ToString());
        TrackerKnowledgeOptions storage = new(directory);
        CompletedRunArchive archive = new(storage);
        archive.Store(CreateRecipe(_firstRun, _firstSlot, 1), false);
        archive.Store(CreateRecipe(_secondRun, _secondSlot, 2), false);
        TrackerConnectionState state = new();
        using TrackerRequestSession session = new(new TrackerDiagnosticsStore());
        using DiagnosticAccessService access = new(storage, new(new([])), false);
        connect?.Invoke(session, state, access);
        TrackerRequestClient requests = new(session, new TrackerConnectionOptions(0, _fixture, false, TimeSpan.FromSeconds(1)), state, new AreaDiscoveryStore(storage), access);
        CapturingActivator components = new();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<IComponentActivator>(components);
        services.AddSingleton<IStringLocalizer<TrackerResources>, Localizer>();
        services.AddSingleton<IJSRuntime, SettingsJsRuntime>();
        services.AddSingleton<PokemonSpriteDialogService>();
        services.AddSingleton<TrackerWindowService>();
        services.AddSingleton(archive);
        services.AddSingleton(_ => new Ironmon.Tracker.Collection.GameplayCollectionStore(storage.RootDirectory));
        services.AddSingleton(state);
        services.AddSingleton(requests);
        services.AddSingleton(new AreaDiscoveryStore(storage));
        services.AddSingleton(new TrackerKnowledgeStore(storage));
        services.AddSingleton(access);
        services.AddSingleton(new SeedTokenCodec(SeedTokenSharedKey.Material));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<SeedTokenFileSaver>();
        try
        {
            await using ServiceProvider provider = services.BuildServiceProvider();
            if (prepareCollection is not null)
                await prepareCollection(provider.GetRequiredService<Ironmon.Tracker.Collection.GameplayCollectionStore>());

            await using HtmlRenderer renderer = new(provider, provider.GetRequiredService<ILoggerFactory>());
            await renderer.Dispatcher.InvokeAsync(async () =>
            {
                var view = await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters));
                await check(components, () => System.Net.WebUtility.HtmlDecode(view.ToHtmlString()));
            });
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// Invokes a production event handler and refreshes the rendered component.
    /// </summary>
    /// <param name="component">The rendered component.</param>
    /// <param name="method">The event handler name.</param>
    /// <param name="arguments">The event arguments.</param>
    /// <returns>The handler and rendering task.</returns>
    private static async Task InvokeAsync(IComponent component, string method, params object[] arguments)
    {
        if (component.GetType().GetMethod(method, _members)!.Invoke(component, arguments) is Task task)
            await task;

        typeof(ComponentBase).GetMethod(_render, _members)!.Invoke(component, null);
    }

    /// <summary>
    /// Hosts the real archive and its application-header section outlet.
    /// </summary>
    private sealed class ArchiveHost : ComponentBase
    {
        /// <summary>
        /// Gets or sets the fixture installation used for optional native sprite verification.
        /// </summary>
        [Parameter]
        public string? GameRoot { get; set; }

        /// <summary>
        /// Renders the outlet before the component that supplies its content.
        /// </summary>
        /// <param name="builder">The render tree builder.</param>
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<SectionOutlet>(0);
            builder.AddAttribute(1, nameof(SectionOutlet.SectionName), _navigationSection);
            builder.CloseComponent();
            builder.OpenComponent<ArchiveView>(2);
            builder.AddAttribute(3, nameof(ArchiveView.GameRoot), GameRoot);
            builder.CloseComponent();
        }
    }

    /// <summary>
    /// Retains real component instances for invoking production interactions.
    /// </summary>
    private sealed class CapturingActivator : IComponentActivator
    {
        private readonly Dictionary<Type, IComponent> _components = [];

        /// <summary>
        /// Gets a rendered component instance.
        /// </summary>
        /// <typeparam name="T">The requested component type.</typeparam>
        /// <returns>The captured component.</returns>
        public T Get<T>() where T : IComponent
            => (T)_components[typeof(T)];

        /// <summary>
        /// Creates and captures a production component.
        /// </summary>
        /// <param name="componentType">The requested component type.</param>
        /// <returns>The new component.</returns>
        public IComponent CreateInstance(Type componentType)
        {
            IComponent component = (IComponent)Activator.CreateInstance(componentType)!;
            _components[componentType] = component;
            return component;
        }
    }

    /// <summary>
    /// Resolves production resources without desktop startup.
    /// </summary>
    private sealed class Localizer : IStringLocalizer<TrackerResources>
    {
        private readonly ResourceManager _resources = new(_resourceName, typeof(TrackerResources).Assembly);

        /// <summary>
        /// Gets a production resource.
        /// </summary>
        public LocalizedString this[string name] => new(name, _resources.GetString(name) ?? name);

        /// <summary>
        /// Gets a formatted production resource.
        /// </summary>
        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(this[name].Value, arguments));

        /// <summary>
        /// Returns the unused resource enumeration contract.
        /// </summary>
        /// <param name="includeParentCultures">Whether parent resources should be included.</param>
        /// <returns>An empty resource sequence.</returns>
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
