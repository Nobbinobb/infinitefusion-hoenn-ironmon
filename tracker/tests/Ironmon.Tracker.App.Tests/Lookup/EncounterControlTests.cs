using Ironmon.Tracker.App.Components.Common.Forms;
using Ironmon.Tracker.App.Components.Common.Sprites;
using Ironmon.Tracker.App.Components.Lookup.Areas;
using Ironmon.Tracker.App.Components.Settings;
using Ironmon.Tracker.App.Tests.Settings;
using Ironmon.Tracker.Connection.Transport;
using Ironmon.Tracker.Protocol.Connection;
using Ironmon.Tracker.Protocol.Lookup;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using System.Net;

namespace Ironmon.Tracker.App.Tests.Lookup;

/// <summary>
/// Verifies the production encounter controls and their live versus archived boundary.
/// </summary>
public sealed class EncounterControlTests
{
    private const string _control = "encounter-enable";
    private const string _ban = "Encounter.Ban";
    private const string _mixed = "Encounter.Mixed";
    private const string _night = "night";
    private const string _sun = "sunny";
    private const string _paused = "Sunny paused";
    private const string _morning = "Morning";
    private const string _rates = "Fusion rates";
    private const string _default = "Default";
    private const string _sameHelp = "Boost chance fusions";
    private const string _first = "encounter:17:0:Land:1";
    private const string _second = "encounter:17:0:Land:2";
    private const string _grass = "grass";
    private const string _method = "Land";
    private const string _name = "Clover";
    private const string _other = "Cinder";
    private const string _firstProtection = "Clover is the last available first draw";
    private const string _boostFirst = "Toggle boost for Clover";
    private const string _boostOther = "Toggle boost for Cinder";
    private const string _locked = "class=\"encounter-locked\"";
    private const string _lockedHint = "Encounter this slot or pair in this run to unlock changes.";
    private const string _captureDirectory = "IRONMON_PRISM_CAPTURE";
    private const string _liveCapture = "controls-live.html";
    private const string _archiveCapture = "controls-archive.html";
    private const string _hundredPercent = "100%";
    private const string _rateTwenty = "20%";
    private const string _rateThirty = "30%";

    /// <summary>
    /// Reduces the page size only for the taller archived fusion rows.
    /// </summary>
    /// <param name="archive">Whether the view is Run History.</param>
    /// <param name="fusionList">Whether the separate chance fusion tab is selected.</param>
    /// <param name="slots">The game-supplied split between slots and pairs.</param>
    /// <param name="expected">The number of rows that fit with the pager.</param>
    [Theory]
    [InlineData(true, false, 12, 7)]
    [InlineData(true, true, 12, 6)]
    [InlineData(true, false, 0, 6)]
    [InlineData(false, true, 12, 7)]
    [InlineData(false, false, 0, 7)]
    public void ArchiveFusionsUseShorterPages(bool archive, bool fusionList, int slots, int expected)
        => Assert.Equal(expected, AreaLookupExplorer.EncounterPageSize(archive, fusionList, slots));

    /// <summary>
    /// Checks the master, clear permission defaults and retention of disabled preferences.
    /// </summary>
    /// <returns>Completion after the master and one independent rate preference have changed.</returns>
    [Fact]
    public async Task SettingsKeepSixPreferencesWhileDisabled()
    {
        await WithRenderer(async (renderer, controls) =>
        {
            TrackerFeatureSettings settings = new();
            var view = await renderer.RenderComponentAsync<EncounterControlSettings>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(EncounterControlSettings.Features)] = settings,
                [nameof(EncounterControlSettings.FeaturesChanged)] = EventCallback.Factory.Create<TrackerFeatureSettings>(this, value => { settings = value; })
            }));
            EncounterControlSettings panel = controls.Settings!;
            await EventCallback.Factory.Create(panel, panel.Configure).InvokeAsync();
            Assert.Contains(_sameHelp, view.ToHtmlString());
            Assert.Equal(8, controls.Switches.Count);
            Assert.Equal(6, controls.Switches.Count(toggle => toggle.Disabled));
            Assert.True(controls.Switches.Single(toggle => toggle.ControlId == _ban).Value);
            ToggleField master = controls.Switches.Single(toggle => toggle.ControlId == _control);
            ToggleField mixed = controls.Switches.Single(toggle => toggle.ControlId == _mixed);
            await mixed.ValueChanged.InvokeAsync(true);
            Assert.False(settings.EncounterMixed);
            await master.ValueChanged.InvokeAsync(true);
            await panel.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(EncounterControlSettings.Features)] = settings }));
            Assert.False(mixed.Disabled);
            await mixed.ValueChanged.InvokeAsync(true);
            await panel.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(EncounterControlSettings.Features)] = settings }));
            await master.ValueChanged.InvokeAsync(false);
            Assert.False(settings.EncounterControls);
            Assert.True(settings.EncounterBan && settings.EncounterMixed && !settings.EncounterSame);
        });
    }

    /// <summary>
    /// Checks mutually exclusive disclosures with locked sunshine and independent rate presets.
    /// </summary>
    /// <returns>Completion after rendering each disclosure.</returns>
    [Fact]
    public async Task PickersFoldWithoutLosingTheConfirmedConditions()
    {
        await WithRenderer(async (renderer, controls) =>
        {
            EncounterControlState state = new()
            {
                Time = _night, Weather = _sun, SunshinePaused = true, Same = 30, Mixed = 20,
                Permissions = [EncounterAction.Time, EncounterAction.Weather, EncounterAction.Same, EncounterAction.Mixed]
            };
            var view = await renderer.RenderComponentAsync<EncounterConditions>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(EncounterConditions.State)] = state
            }));
            Assert.Contains(_rates, view.ToHtmlString());
            Assert.Contains(_paused, view.ToHtmlString());
            Assert.DoesNotContain(_rateThirty, view.ToHtmlString());
            EncounterConditions picker = controls.Conditions!;
            await EventCallback.Factory.Create(picker, picker.ToggleConditions).InvokeAsync();
            Assert.Contains(_morning, view.ToHtmlString());
            await EventCallback.Factory.Create(picker, picker.ToggleRates).InvokeAsync();
            Assert.DoesNotContain(_morning, view.ToHtmlString());
            Assert.Contains(_default, view.ToHtmlString());
            Assert.Contains(_rateThirty, view.ToHtmlString());
            Assert.Contains(_rateTwenty, view.ToHtmlString());
            Assert.Contains(_paused, view.ToHtmlString());
        });
    }

    /// <summary>
    /// Checks that full disclosure alone cannot grant actions and an archive never offers them.
    /// </summary>
    /// <returns>Completion after rendering live and read-only views.</returns>
    [Fact]
    public async Task GridShowsOnlyGameApprovedActionsAndGuardsTheLastSlot()
    {
        await WithRenderer(async (renderer, controls) =>
        {
            EncounterControlState state = new()
            {
                Permissions = [EncounterAction.Ban, EncounterAction.Boost],
                Rows = new Dictionary<string, EncounterRowOdds>
                {
                    [_first] = new() { Chance = 100, CanEdit = true, ProtectedSlot = true },
                    [_second] = new() { Chance = 0, CanEdit = false }
                }
            };
            AreaLookupDetailResponsePayload page = new()
            {
                AreaId = _grass, Name = _grass, TotalCount = 2,
                Encounters =
                [
                    new() { EntryId = _first, DetailsRevealed = true, SpeciesName = _name, SpeciesId = _name, EncounterType = _method, Slot = 1, Encountered = true },
                    new() { EntryId = _second, DetailsRevealed = true, SpeciesName = _other, SpeciesId = _other, EncounterType = _method, Slot = 2 }
                ]
            };
            EncounterControlRequest? received = null;
            Dictionary<string, object?> parameters = new()
            {
                [nameof(EncounterGrid.Environment)] = new AreaEncounterEnvironmentPayload { Key = _grass, SlotCount = 2 },
                [nameof(EncounterGrid.Page)] = page,
                [nameof(EncounterGrid.State)] = state,
                [nameof(EncounterGrid.Changed)] = EventCallback.Factory.Create<EncounterControlRequest>(this, value => { received = value; })
            };
            var live = await renderer.RenderComponentAsync<EncounterGrid>(ParameterView.FromDictionary(parameters));
            string html = WebUtility.HtmlDecode(live.ToHtmlString());
            Assert.Contains(_hundredPercent, html);
            Assert.Contains(_firstProtection, html);
            Assert.Contains(_boostFirst, html);
            Assert.DoesNotContain(_boostOther, html);
            Assert.Contains(_locked, html);
            Assert.Contains(_lockedHint, html);
            if (Environment.GetEnvironmentVariable(_captureDirectory) is { Length: > 0 } directory)
                await File.WriteAllTextAsync(Path.Combine(directory, _liveCapture), live.ToHtmlString());
            await controls.Actions.Single(action => action.Name == _name).Changed.InvokeAsync(EncounterAction.Boost);
            Assert.Equal(_first, received?.EntryId);
            Assert.Equal(EncounterAction.Boost, received?.Action);
            parameters.Remove(nameof(EncounterGrid.Changed));
            parameters.Remove(nameof(EncounterGrid.State));
            var archive = await renderer.RenderComponentAsync<EncounterGrid>(ParameterView.FromDictionary(parameters));
            Assert.DoesNotContain(_boostFirst, archive.ToHtmlString());
            Assert.DoesNotContain(_firstProtection, archive.ToHtmlString());
            Assert.DoesNotContain(_locked, archive.ToHtmlString());
            if (Environment.GetEnvironmentVariable(_captureDirectory) is { Length: > 0 } archiveDirectory)
                await File.WriteAllTextAsync(Path.Combine(archiveDirectory, _archiveCapture), archive.ToHtmlString());
        });
    }

    /// <summary>
    /// Runs one isolated production Razor check.
    /// </summary>
    /// <param name="action">Steps to run on the renderer dispatcher.</param>
    /// <returns>Completion after rendering and component disposal.</returns>
    private static async Task WithRenderer(Func<HtmlRenderer, Controls, Task> action)
    {
        Controls controls = new();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddLocalization(options => options.ResourcesPath = TrackerLocalizationConstants.ResourcesPath);
        services.AddSingleton(new TrackerConnectionState());
        services.AddSingleton(new PokemonSpriteDialogService());
        services.AddSingleton<IComponentActivator>(controls);
        services.AddSingleton<IJSRuntime, SettingsJsRuntime>();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using HtmlRenderer renderer = new(provider, provider.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(() => action(renderer, controls));
    }

    /// <summary>
    /// Captures the interactive controls while retaining normal dependency injection.
    /// </summary>
    private sealed class Controls : IComponentActivator
    {
        /// <summary>
        /// Gets the permission editor.
        /// </summary>
        internal EncounterControlSettings? Settings { get; private set; }

        /// <summary>
        /// Gets the current run's condition and rate controls.
        /// </summary>
        internal EncounterConditions? Conditions { get; private set; }

        /// <summary>
        /// Gets the master and individual switches.
        /// </summary>
        internal List<ToggleField> Switches { get; } = [];

        /// <summary>
        /// Gets the row action controls.
        /// </summary>
        internal List<EncounterActions> Actions { get; } = [];

        /// <summary>
        /// Creates and captures a production component.
        /// </summary>
        /// <param name="componentType">The requested type.</param>
        /// <returns>A new component.</returns>
        public IComponent CreateInstance(Type componentType)
        {
            IComponent component = (IComponent)Activator.CreateInstance(componentType)!;
            if (component is EncounterControlSettings settings)
            {
                Settings = settings;
            }
            else if (component is EncounterConditions conditions)
            {
                Conditions = conditions;
            }
            else if (component is ToggleField toggle)
            {
                Switches.Add(toggle);
            }
            else if (component is EncounterActions actions)
            {
                Actions.Add(actions);
            }

            return component;
        }
    }
}
