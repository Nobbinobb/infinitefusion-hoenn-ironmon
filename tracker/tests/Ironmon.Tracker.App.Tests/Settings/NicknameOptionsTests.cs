using System.Reflection;
using Ironmon.Tracker.App.Components.Common.Forms;
using Ironmon.Tracker.App.Components.Settings.Nicknames;
using Ironmon.Tracker.Connection.Nicknames;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;

namespace Ironmon.Tracker.App.Tests.Settings;

/// <summary>
/// Exercises the provider preference panels with local callbacks and no running game.
/// </summary>
public sealed class NicknameOptionsTests
{
    private const BindingFlags _private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string _naming = "naming";
    private const string _edits = "edits";
    private const string _sharing = "sharing";
    private const string _approval = "SetApprovalAsync";
    private const string _rejection = "SetRejectionAsync";
    private const string _response = "nickname-response";
    private const string _attempts = "nickname-attempts";
    private const string _review = "nickname-review";
    private const string _individual = "nickname-individual";
    private const string _starter = "nickname-starter";
    private const string _pivot = "nickname-pivot";
    private const string _preset = "SelectPresetAsync";
    private const string _share = "SetFieldAsync";
    private const string _edit = "Edit";
    private const string _save = "SaveRuleAsync";
    private const string _remove = "RemoveAsync";
    private const string _undo = "UndoAsync";
    private const string _search = "Search";
    private const string _page = "SetPage";
    private const string _queryField = "_query";
    private const string _sourceField = "_suggestion";
    private const string _targetField = "_replacement";
    private const string _berry = "Blue_Berry";
    private const string _short = "Blueberry";

    /// <summary>
    /// Checks the automatic invalid-name default, independent override and bounded second values.
    /// </summary>
    /// <returns>Completion of rendering and interaction checks.</returns>
    [Fact]
    public Task ApprovalAndTimingRetainExplicitChoices()
    {
        return RenderAsync(_naming, new(), async (options, html, controls) =>
        {
            Assert.Contains("Timing &amp; fallback", html());
            Assert.Contains("Review time (sec)", html());
            Assert.DoesNotContain("Nickname.Options.", html());
            Assert.Contains("id=\"nickname-response\" type=\"number\" min=\"1\" max=\"600\" value=\"5\"", html());
            Assert.Contains("id=\"nickname-attempts\" type=\"number\" min=\"1\" max=\"10\" value=\"3\"", html());
            Assert.Contains("id=\"nickname-review\" type=\"number\" min=\"0\" max=\"600\" value=\"0\"", html());
            await controls.ToggleAsync(_individual, false);
            await controls.ToggleAsync(_starter, false);
            Assert.False(options.Settings.IndividualRerolls);
            Assert.False(options.Settings.AfterStarter);
            Assert.True(options.Settings.AfterPivot);
            await controls.ToggleAsync(_pivot, false);
            Assert.False(options.Settings.AfterPivot);
            await InvokeAsync(options, _approval, true);
            Assert.True(options.Settings.AutomaticApply);
            Assert.True(options.Settings.RejectInvalid);
            Assert.False(options.Settings.AutomaticRequest);
            await InvokeAsync(options, _rejection, new ChangeEventArgs { Value = bool.FalseString });
            await InvokeAsync(options, _approval, false);
            await InvokeAsync(options, _approval, true);
            Assert.False(options.Settings.RejectInvalid);

            await controls.SetNumberAsync(_response, 765);
            Assert.Equal(600, options.Settings.ResponseSeconds);
            await controls.SetNumberAsync(_response, null);
            Assert.Equal(600, options.Settings.ResponseSeconds);
            await controls.SetNumberAsync(_response, -1);
            await controls.SetNumberAsync(_attempts, 11);
            await controls.SetNumberAsync(_review, "9.5");
            Assert.Equal(1, options.Settings.ResponseSeconds);
            Assert.Equal(10, options.Settings.Attempts);
            Assert.Equal(10, options.Settings.ReviewSeconds);
            await controls.SetNumberAsync(_review, -1);
            Assert.Equal(0, options.Settings.ReviewSeconds);
            Assert.False(options.Settings.AfterStarter);
            Assert.False(options.Settings.RejectInvalid);
        });
    }

    /// <summary>
    /// Verifies only allowed fields are presented and preset changes retain other preferences.
    /// </summary>
    /// <returns>Completion of rendering and sharing checks.</returns>
    [Fact]
    public Task SharingPresetsAndIndividualFieldsUseTheSameSelection()
    {
        return RenderAsync(_sharing, new() { Attempts = 6 }, async (options, html, _) =>
        {
            Assert.Contains("Revealed components", html());
            Assert.DoesNotContain("ability", html(), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("moves", html(), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Nickname.Options.", html());
            await InvokeAsync(options, _preset, NicknameFields.Basic);
            await InvokeAsync(options, _share, NicknameFields.Gender, true);
            Assert.Equal(NicknameFields.Basic | NicknameFields.Gender, options.Settings.Sharing);
            Assert.Contains("aria-pressed=\"true\">Custom", html());
            await InvokeAsync(options, _share, NicknameFields.Gender, false);
            Assert.Equal(NicknameFields.Basic, options.Settings.Sharing);
            Assert.Contains("aria-pressed=\"true\">Basic", html());
            await InvokeAsync(options, _preset, NicknameFields.None);
            Assert.Equal(NicknameFields.None, options.Settings.Sharing);
            Assert.Equal(6, options.Settings.Attempts);
        });
    }

    /// <summary>
    /// Keeps exact source spelling while validating and normalizing the proposed replacement.
    /// </summary>
    /// <returns>Completion of editing and validation checks.</returns>
    [Fact]
    public Task ReplacementsValidateBeforeSavingAndMatchCaseExactly()
    {
        return RenderAsync(_edits, new() { Replacements = [new(_berry, _short)] }, async (options, html, _) =>
        {
            Assert.Contains("Save new edits", html());
            Assert.Contains("Use saved replacements", html());
            Assert.DoesNotContain("Nickname.Options.", html());
            await InvokeAsync(options, _edit, -1);
            SetField(options, _sourceField, _berry);
            SetField(options, _targetField, new string('x', 17));
            await InvokeAsync(options, _save);
            Assert.Contains("already has a replacement", html());
            Assert.Contains("17 / 16", html());
            Assert.Single(options.Settings.Replacements);
            SetField(options, _sourceField, _berry.ToLowerInvariant());
            SetField(options, _targetField, _berry);
            await InvokeAsync(options, _save);
            Assert.Contains("Unsupported character", html());
            Assert.Single(options.Settings.Replacements);
            SetField(options, _targetField, "Cafe\u0301");
            await InvokeAsync(options, _save);
            Assert.Equal(new NicknameReplacement(_berry.ToLowerInvariant(), "Café"), options.Settings.Replacements[0]);
            Assert.Equal(new NicknameReplacement(_berry, _short), options.Settings.Replacements[1]);
        });
    }

    /// <summary>
    /// Reports each field's first error when length, spacing and invisible characters overlap.
    /// </summary>
    /// <returns>Completion of rejected edits and their rendered validation checks.</returns>
    [Fact]
    public Task ReplacementErrorsRetainFieldSpecificPriority()
    {
        return RenderAsync(_edits, new(), async (options, html, _) =>
        {
            const string invisible = "Blue\u200BBerry";
            await InvokeAsync(options, _edit, -1);
            SetField(options, _sourceField, new string('x', 128) + '\u200B');
            SetField(options, _targetField, " " + new string('x', 16) + '\u200B');
            await InvokeAsync(options, _save);
            Assert.Contains("Keep the original to 128 characters or fewer.", html());
            Assert.Contains("Remove spaces at the start or end.", html());
            Assert.DoesNotContain("Remove invisible characters", html());

            SetField(options, _sourceField, invisible);
            SetField(options, _targetField, invisible);
            await InvokeAsync(options, _save);
            Assert.Contains("Remove invisible characters from the original.", html());
            Assert.Contains("Remove invisible characters from the replacement.", html());
            Assert.DoesNotContain("Unsupported character", html());
            Assert.Empty(options.Settings.Replacements);
        });
    }

    /// <summary>
    /// Excludes only the edited row from duplicate checks and normalizes before comparing or counting.
    /// </summary>
    /// <returns>Completion of the conflict and composed-name checks.</returns>
    [Fact]
    public Task EditingKeepsItsOwnSuggestionAndCountsComposedCharacters()
    {
        const string composed = "Café";
        const string decomposed = "Cafe\u0301";
        NicknameSettings initial = new() { Replacements = [new(_berry, _short), new(composed, _short)] };
        return RenderAsync(_edits, initial, async (options, html, _) =>
        {
            await InvokeAsync(options, _edit, 1);
            SetField(options, _sourceField, _berry);
            await InvokeAsync(options, _save);
            Assert.Contains("That suggestion already has a replacement.", html());
            SetField(options, _sourceField, composed);
            SetField(options, _targetField, decomposed);
            await InvokeAsync(options, _save);
            Assert.Contains("Choose a different replacement.", html());
            Assert.Equal(initial, options.Settings);

            string prefix = new('x', 12);
            SetField(options, _targetField, prefix + decomposed);
            await InvokeAsync(options, _save);
            Assert.Equal(initial.Replacements[0], options.Settings.Replacements[0]);
            Assert.Equal(new NicknameReplacement(composed, prefix + composed), options.Settings.Replacements[1]);
        });
    }

    /// <summary>
    /// Keeps a filter when an edited rule leaves the results and clears it to reveal a new rule.
    /// </summary>
    /// <returns>Completion of both saves and their rendered search checks.</returns>
    [Fact]
    public Task FilteredEditsPreserveSearchWhileNewRulesStayVisible()
    {
        const string apple = "Apple";
        const string maple = "Maple";
        return RenderAsync(_edits, new() { Replacements = [new(_berry, _short)] }, async (options, html, _) =>
        {
            SetField(options, _queryField, _short);
            await InvokeAsync(options, _search);
            await InvokeAsync(options, _edit, 0);
            SetField(options, _targetField, apple);
            await InvokeAsync(options, _save);
            Assert.Contains("This entry no longer matches your search.", html());
            Assert.DoesNotContain(apple, html());

            await InvokeAsync(options, _edit, -1);
            SetField(options, _sourceField, maple);
            SetField(options, _targetField, apple);
            await InvokeAsync(options, _save);
            Assert.Contains(maple, html());
            Assert.Contains(_berry, html());
            Assert.Equal(new NicknameReplacement(maple, apple), options.Settings.Replacements[0]);
            Assert.Equal(new NicknameReplacement(_berry, apple), options.Settings.Replacements[1]);
        });
    }

    /// <summary>
    /// Keeps the draft visible when the game updates a matching replacement during a search.
    /// </summary>
    /// <returns>Completion of the rendered editor and save checks.</returns>
    [Fact]
    public Task LearnedChangesKeepTheFilteredDraftEditable()
    {
        const string learned = "Apple";
        const string draft = "Pear";
        NicknameSettings initial = new() { Replacements = [new(_berry, _short)] };
        return RenderAsync(_edits, initial, async (options, html, _) =>
        {
            SetField(options, _queryField, _short);
            await InvokeAsync(options, _search);
            await InvokeAsync(options, _edit, 0);
            SetField(options, _targetField, draft);
            await UpdateAsync(options, initial with { Replacements = [new(_berry, learned), new(learned, draft)] });
            Assert.Contains("id=\"nickname-target\"", html());
            Assert.Contains(draft, html());
            await InvokeAsync(options, _save);
            Assert.Equal(new NicknameReplacement(_berry, draft), options.Settings.Replacements[0]);
            Assert.Equal(new NicknameReplacement(learned, draft), options.Settings.Replacements[1]);
        });
    }

    /// <summary>
    /// Checks filtered pagination, removal on the final page, undo and a storage rollback.
    /// </summary>
    /// <returns>Completion of the search and undo interactions.</returns>
    [Fact]
    public Task UndoRestoresFilteredPositionWithoutDuplicatingRolledBackRows()
    {
        NicknameSettings initial = new()
        {
            Replacements = [.. Enumerable.Range(1, 12).Select(i => new NicknameReplacement($"Source{i}", i % 2 == 0 ? $"Berry{i}" : $"Apple{i}"))]
        };
        return RenderAsync(_edits, initial, async (options, html, _) =>
        {
            Assert.Contains("Page 3 of 3", html());
            SetField(options, _queryField, "bErRy");
            await InvokeAsync(options, _search);
            Assert.Contains("Page 2 of 2", html());
            Assert.DoesNotContain("Apple1", html());
            await InvokeAsync(options, _page, 1);
            Assert.Contains("Berry12", html());
            await InvokeAsync(options, _remove, 11);
            Assert.DoesNotContain("Replacement pages", html());
            Assert.Contains("Undo removal", html());
            await InvokeAsync(options, _undo);
            Assert.Contains("Berry12", html());
            Assert.DoesNotContain("Berry2", html());
            Assert.Equal(12, options.Settings.Replacements.Length);

            await InvokeAsync(options, _remove, 11);
            await UpdateAsync(options, initial);
            Assert.DoesNotContain("Undo removal", html());
            await InvokeAsync(options, _undo);
            Assert.Equal(initial, options.Settings);
        });
    }

    /// <summary>
    /// Renders the real panel and gives it the same settings feedback as the enclosing dialog.
    /// </summary>
    /// <param name="tab">Tab identifier.</param>
    /// <param name="settings">Initial preferences.</param>
    /// <param name="check">Checks for the rendered component and its current markup.</param>
    /// <returns>Completion of rendering and the supplied checks.</returns>
    private static async Task RenderAsync(string tab, NicknameSettings settings, Func<NicknameOptions, Func<string>, OptionsActivator, Task> check)
    {
        OptionsActivator activator = new();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddLocalization(options => options.ResourcesPath = TrackerLocalizationConstants.ResourcesPath);
        services.AddSingleton<IComponentActivator>(activator);
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using HtmlRenderer renderer = new(provider, provider.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            Dictionary<string, object?> parameters = new()
            {
                [nameof(NicknameOptions.Tab)] = tab,
                [nameof(NicknameOptions.Settings)] = settings,
                [nameof(NicknameOptions.SettingsChanged)] = EventCallback.Factory.Create<NicknameSettings>(activator, next => UpdateAsync(activator.Options, next))
            };
            var view = await renderer.RenderComponentAsync<NicknameOptions>(ParameterView.FromDictionary(parameters));
            await check(activator.Options, view.ToHtmlString, activator);
        });
    }

    /// <summary>
    /// Returns an updated settings snapshot to the component.
    /// </summary>
    /// <param name="options">Panel under test.</param>
    /// <param name="settings">New preferences from the parent.</param>
    /// <returns>Completion of the parameter update.</returns>
    private static Task UpdateAsync(NicknameOptions options, NicknameSettings settings)
        => options.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(NicknameOptions.Settings)] = settings }));

    /// <summary>
    /// Assigns the value normally supplied by a text input binding.
    /// </summary>
    /// <param name="options">Panel under test.</param>
    /// <param name="name">Name of the bound field.</param>
    /// <param name="value">Text supplied by the user.</param>
    private static void SetField(NicknameOptions options, string name, string value)
        => typeof(NicknameOptions).GetField(name, _private)!.SetValue(options, value);

    /// <summary>
    /// Invokes a panel handler on the renderer dispatcher and renders the resulting changes.
    /// </summary>
    /// <param name="options">Panel under test.</param>
    /// <param name="name">Handler name.</param>
    /// <param name="args">Bound handler arguments.</param>
    /// <returns>Completion of the handler and rerender.</returns>
    private static async Task InvokeAsync(NicknameOptions options, string name, params object[] args)
    {
        if (typeof(NicknameOptions).GetMethod(name, _private)!.Invoke(options, args) is Task task)
            await task;

        await options.SetParametersAsync(ParameterView.Empty);
    }

    /// <summary>
    /// Captures the panel instance created by the production renderer.
    /// </summary>
    private sealed class OptionsActivator : IComponentActivator
    {
        private readonly List<NumberField> _numbers = [];
        private readonly List<ToggleField> _switches = [];

        /// <summary>
        /// Gets the active nickname panel.
        /// </summary>
        internal NicknameOptions Options { get; private set; } = null!;

        /// <summary>
        /// Creates a requested Razor component.
        /// </summary>
        /// <param name="componentType">Component to instantiate.</param>
        /// <returns>New instance registered with the renderer.</returns>
        public IComponent CreateInstance(Type componentType)
        {
            IComponent component = (IComponent)Activator.CreateInstance(componentType)!;
            if (component is NicknameOptions options)
            {
                Options = options;
            }
            else if (component is NumberField number)
            {
                _numbers.Add(number);
            }
            else if (component is ToggleField toggle)
            {
                _switches.Add(toggle);
            }

            return component;
        }

        /// <summary>
        /// Dispatches a change through a number control's production binding.
        /// </summary>
        /// <param name="id">DOM identifier of the numeric field.</param>
        /// <param name="value">Typed text, a step button value, or null to empty the field.</param>
        /// <returns>Completion of the bound preference update.</returns>
        internal Task SetNumberAsync(string id, object? value)
            => _numbers.Last(field => field.ControlId == id).Changed.InvokeAsync(new ChangeEventArgs { Value = value });

        /// <summary>
        /// Dispatches a change through a switch's production binding.
        /// </summary>
        /// <param name="id">DOM identifier of the switch.</param>
        /// <param name="value">Desired switch state.</param>
        /// <returns>Completion of the bound preference update.</returns>
        internal Task ToggleAsync(string id, bool value)
            => _switches.Last(field => field.ControlId == id).ValueChanged.InvokeAsync(value);
    }
}
