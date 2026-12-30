using Ironmon.Tracker.Connection.Nicknames;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace Ironmon.Tracker.App.Components.Settings.Nicknames;

/// <summary>
/// Edits local nickname preferences and the current provider's exact replacements.
/// </summary>
public partial class NicknameOptions
{
    private const string _naming = "naming";
    private const string _edits = "edits";
    private const string _sharing = "sharing";
    private const string _true = "true";
    private const string _false = "false";
    private const int _pageSize = 5;
    private const int _newIndex = -1;
    private const int _limit = NicknameReplacement.NameLimit;
    private const int _sourceLimit = NicknameReplacement.SourceLimit;
    private const string _emptySource = "Nickname.Options.EmptySource";
    private const string _longSource = "Nickname.Options.LongSource";
    private const string _unsafeSource = "Nickname.Options.UnsafeSource";
    private const string _duplicate = "Nickname.Options.Duplicate";
    private const string _emptyTarget = "Nickname.Options.EmptyTarget";
    private const string _spaces = "Nickname.Options.Spaces";
    private const string _longTarget = "Nickname.Options.LongTarget";
    private const string _unsafeTarget = "Nickname.Options.UnsafeTarget";
    private const string _unsupported = "Nickname.Options.Unsupported";
    private const string _unchanged = "Nickname.Options.Unchanged";
    private static readonly (string Key, NicknameFields? Value)[] _profiles =
    [
        ("Nickname.Options.Full", NicknameFields.Full),
        ("Nickname.Options.Basic", NicknameFields.Basic),
        ("Nickname.Options.Slots", NicknameFields.None),
        ("Nickname.Options.Custom", null)
    ];
    private static readonly (string Key, NicknameFields Value)[] _fields =
    [
        ("Nickname.Options.Species", NicknameFields.Species),
        ("Nickname.Options.Level", NicknameFields.Level),
        ("Nickname.Options.Types", NicknameFields.Types),
        ("Nickname.Options.Fusion", NicknameFields.Fusion),
        ("Nickname.Options.Gender", NicknameFields.Gender),
        ("Nickname.Options.Nature", NicknameFields.Nature),
        ("Nickname.Options.Shiny", NicknameFields.Shiny),
        ("Nickname.Options.Height", NicknameFields.Height),
        ("Nickname.Options.Weight", NicknameFields.Weight),
        ("Nickname.Options.EggGroups", NicknameFields.EggGroups),
        ("Nickname.Options.Category", NicknameFields.Category),
        ("Nickname.Options.Components", NicknameFields.Components)
    ];

    private bool? _customInvalid;
    private bool _customSharing;
    private int _numberVersion;
    private int _page;
    private int[] _matches = [];
    private string _query = string.Empty;
    private int? _editing;
    private string _suggestion = string.Empty;
    private string _replacement = string.Empty;
    private bool _suggestionTouched;
    private bool _replacementTouched;
    private bool _outside;
    private (int Index, NicknameReplacement Rule, string Query, ImmutableArray<NicknameReplacement> Remaining)? _removed;
    private ElementReference _find;
    private ElementReference _from;
    private ElementReference _to;
    private ElementReference _undo;
    private ElementReference _add;
    private ElementReference _picker;
    private readonly Dictionary<int, ElementReference> _entries = [];
    private Func<ElementReference>? _pendingFocus;

    /// <summary>
    /// Gets or sets the preferences saved by the parent dialog.
    /// </summary>
    [Parameter, EditorRequired]
    public required NicknameSettings Settings { get; set; }

    /// <summary>
    /// Gets or sets the current tab identifier. The connection tab belongs to the parent dialog.
    /// </summary>
    [Parameter, EditorRequired]
    public required string Tab { get; set; }

    /// <summary>
    /// Gets or sets the callback that persists the next complete set of preferences.
    /// </summary>
    [Parameter]
    public EventCallback<NicknameSettings> SettingsChanged { get; set; }

    /// <summary>
    /// Gets the matching disclosure preset, or null while customizing individual fields.
    /// </summary>
    private NicknameFields? SelectedPreset =>
        !_customSharing && Settings.Sharing is NicknameFields.None or NicknameFields.Basic or NicknameFields.Full ? Settings.Sharing : null;

    /// <summary>
    /// Preserves deliberately selected invalid-name behavior and refreshes the current search.
    /// </summary>
    protected override void OnParametersSet()
    {
        _customInvalid ??= Settings.AutomaticApply != Settings.RejectInvalid;
        if (_removed is { } pending && pending.Remaining != Settings.Replacements)
            _removed = null;

        if (Tab == _edits)
            RefreshMatches();
    }

    /// <summary>
    /// Restores keyboard focus after replacing a row or transferring it to another page.
    /// </summary>
    /// <param name="firstRender">Whether this is the initial render.</param>
    /// <returns>Completion of the pending focus operation, if any.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        Func<ElementReference>? focus = _pendingFocus;
        _pendingFocus = null;
        if (Tab == _edits && focus is not null)
            await focus().FocusAsync();
    }

    /// <summary>
    /// Formats a Boolean for an explicit accessibility attribute.
    /// </summary>
    /// <param name="value">Current state.</param>
    /// <returns>The lowercase attribute value.</returns>
    private static string Pressed(bool value)
        => value ? _true : _false;

    /// <summary>
    /// Submits only changed preferences to the parent.
    /// </summary>
    /// <param name="next">Proposed preferences.</param>
    /// <returns>Completion of the save, or a completed task for unchanged preferences.</returns>
    private Task SaveAsync(NicknameSettings next)
        => next == Settings ? Task.CompletedTask : SettingsChanged.InvokeAsync(next);

    /// <summary>
    /// Selects the invalid-name default associated with the approval mode until explicitly overridden.
    /// </summary>
    /// <param name="automatic">Whether valid suggestions bypass review.</param>
    /// <returns>Completion of the preference change.</returns>
    private Task SetApprovalAsync(bool automatic)
        => SaveAsync(Settings with { AutomaticApply = automatic, RejectInvalid = _customInvalid == true ? Settings.RejectInvalid : automatic });

    /// <summary>
    /// Overrides the approval mode's default invalid-name behavior.
    /// </summary>
    /// <param name="args">Selected rejection policy.</param>
    /// <returns>Completion of the preference change.</returns>
    private Task SetRejectionAsync(ChangeEventArgs args)
    {
        _customInvalid = true;
        return SaveAsync(Settings with { RejectInvalid = Equals(args.Value, bool.TrueString) });
    }

    /// <summary>
    /// Rounds and bounds a timer in seconds or an attempt count. Empty input restores the saved value.
    /// </summary>
    /// <param name="args">Typed value or integer from a step button.</param>
    /// <param name="min">Inclusive lower bound.</param>
    /// <param name="max">Inclusive upper bound.</param>
    /// <param name="update">Edit to apply to the bounded number.</param>
    /// <returns>Completion of the preference change.</returns>
    private Task SetNumberAsync(ChangeEventArgs args, int min, int max, Func<int, NicknameSettings> update)
    {
        if (!double.TryParse(args.Value?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number))
        {
            _numberVersion++;
            return Task.CompletedTask;
        }

        int bounded = (int)Math.Round(Math.Clamp(number, min, max), MidpointRounding.AwayFromZero);
        if (bounded != number)
            _numberVersion++;

        return SaveAsync(update(bounded));
    }

    /// <summary>
    /// Changes the policy for learning new edits independently of applying existing corrections.
    /// </summary>
    /// <param name="memory">Selected policy.</param>
    /// <returns>Completion of the preference change.</returns>
    private Task SetMemoryAsync(NicknameMemory memory)
        => SaveAsync(Settings with { Memory = memory });

    /// <summary>
    /// Chooses a disclosure preset or leaves all current selections available for customization.
    /// </summary>
    /// <param name="fields">Preset fields, or null to enter custom mode.</param>
    /// <returns>Completion of any resulting preference change.</returns>
    private Task SelectPresetAsync(NicknameFields? fields)
    {
        _customSharing = fields is null;
        return fields is null ? Task.CompletedTask : SaveAsync(Settings with { Sharing = fields.Value });
    }

    /// <summary>
    /// Updates one disclosure field and matches the closest exact preset.
    /// </summary>
    /// <param name="field">Single field flag.</param>
    /// <param name="enabled">Whether to include the field.</param>
    /// <returns>Completion of the preference change.</returns>
    private Task SetFieldAsync(NicknameFields field, bool enabled)
        => SelectPresetAsync(enabled ? Settings.Sharing | field : Settings.Sharing & ~field);

    /// <summary>
    /// Checks both spellings against the current search without changing exact-match semantics for edits.
    /// </summary>
    /// <param name="rule">Replacement to match.</param>
    /// <returns>Whether either spelling contains the query.</returns>
    private bool Matches(NicknameReplacement rule)
        => rule.Suggestion.Contains(_query, StringComparison.OrdinalIgnoreCase) || rule.Replacement.Contains(_query, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Keeps an active editor visible if the game learns a replacement during a search.
    /// </summary>
    private void RefreshMatches()
    {
        _matches = [.. Enumerable.Range(0, Settings.Replacements.Length).Where(i => i == _editing || Matches(Settings.Replacements[i]))];
        int active = _editing is int index ? Array.IndexOf(_matches, index) : -1;
        _page = active >= 0 ? active / _pageSize : Math.Clamp(_page, 0, Math.Max(0, _matches.Length - 1) / _pageSize);
    }

    /// <summary>
    /// Enumerates the editable rows on the current page, including a new rule above the list.
    /// </summary>
    /// <returns>Indices in the unfiltered settings array, with minus one for a new rule.</returns>
    private IEnumerable<int> VisibleRows()
    {
        if (_editing == _newIndex)
            yield return _newIndex;

        foreach (int index in _matches.Skip(_page * _pageSize).Take(_pageSize))
            yield return index;
    }

    /// <summary>
    /// Starts a new search on the first page.
    /// </summary>
    private void Search()
    {
        _outside = false;
        _page = 0;
        RefreshMatches();
    }

    /// <summary>
    /// Clears the query and returns focus to the search box.
    /// </summary>
    private void ClearSearch()
    {
        _query = string.Empty;
        Search();
        _pendingFocus = () => _find;
    }

    /// <summary>
    /// Gives Escape to the search box while it contains a query.
    /// </summary>
    /// <param name="args">Key pressed in the search field.</param>
    private void HandleSearchKey(KeyboardEventArgs args)
    {
        if (args.Key == TrackerKeyboardKeys.Escape && _query.Length > 0)
            ClearSearch();
    }

    /// <summary>
    /// Changes pages and moves focus to the page picker when a boundary disables the clicked arrow.
    /// </summary>
    /// <param name="page">Zero-based page index.</param>
    private void SetPage(int page)
    {
        _page = page;
        _outside = false;
        if (page == 0 || (page + 1) * _pageSize >= _matches.Length)
            _pendingFocus = () => _picker;
    }

    /// <summary>
    /// Opens a local draft without committing any change.
    /// </summary>
    /// <param name="index">Index in the complete list, or minus one for an addition.</param>
    private void Edit(int index)
    {
        _editing = index;
        _outside = _suggestionTouched = _replacementTouched = false;
        _suggestion = index == _newIndex ? string.Empty : Settings.Replacements[index].Suggestion;
        _replacement = index == _newIndex ? string.Empty : Settings.Replacements[index].Replacement;
        _pendingFocus = () => index == _newIndex ? _from : _to;
    }

    /// <summary>
    /// Marks the suggestion ready to show validation errors.
    /// </summary>
    private void TouchSource()
        => _suggestionTouched = true;

    /// <summary>
    /// Marks the replacement ready to show validation errors.
    /// </summary>
    private void TouchTarget()
        => _replacementTouched = true;

    /// <summary>
    /// Checks the original spelling exactly and the replacement in canonical composed form.
    /// </summary>
    /// <returns>Each field's first error or null, the replacement length in Unicode scalars and the normalized name.</returns>
    private (string? Source, string? Target, int Length, string Name) Validation()
    {
        string name = _replacement.Normalize();
        int length = name.EnumerateRunes().Count();
        return (ValidateSuggestion(_suggestion), ValidateReplacement(name, length), length, name);
    }

    /// <summary>
    /// Checks the exact suggestion against the source rules and all other saved entries.
    /// </summary>
    /// <param name="suggestion">The spelling supplied by the provider.</param>
    /// <returns>The first localized error, or null for a valid suggestion.</returns>
    private string? ValidateSuggestion(string suggestion)
    {
        if (string.IsNullOrWhiteSpace(suggestion))
            return Text[_emptySource];

        if (suggestion.EnumerateRunes().Count() > _sourceLimit)
            return Text[_longSource];

        if (NicknameReplacement.HasHiddenCharacters(suggestion))
            return Text[_unsafeSource];

        if (IsDuplicateSuggestion(suggestion))
            return Text[_duplicate];

        return null;
    }

    /// <summary>
    /// Excludes the row being edited from the exact spelling comparison.
    /// </summary>
    /// <param name="suggestion">The original spelling to look up.</param>
    /// <returns>Whether another entry already uses this suggestion.</returns>
    private bool IsDuplicateSuggestion(string suggestion)
        => Settings.Replacements.Where((_, index) => index != _editing).Any(rule => rule.Suggestion == suggestion);

    /// <summary>
    /// Checks the normalized replacement in display priority order.
    /// </summary>
    /// <param name="name">The composed replacement.</param>
    /// <param name="length">Length of the composed name in Unicode scalars.</param>
    /// <returns>The first localized error, or null for a valid replacement.</returns>
    private string? ValidateReplacement(string name, int length)
    {
        if (string.IsNullOrWhiteSpace(name))
            return Text[_emptyTarget];

        if (name.Trim() != name)
            return Text[_spaces];

        if (length > _limit)
            return Text[_longTarget];

        if (NicknameReplacement.HasHiddenCharacters(name))
            return Text[_unsafeTarget];

        if (FirstUnsupportedCharacter(name) is { Value: > 0 } invalid)
            return Text[_unsupported, invalid.ToString()];

        if (_suggestion == name)
            return Text[_unchanged];

        return null;
    }

    /// <summary>
    /// Finds the first character outside the nickname alphabet after checking for hidden characters.
    /// </summary>
    /// <param name="name">The composed replacement.</param>
    /// <returns>The unsupported scalar, or the default rune when all characters are allowed.</returns>
    private static Rune FirstUnsupportedCharacter(string name)
        => name.EnumerateRunes().FirstOrDefault(rune => !rune.IsBmp || !NicknameReplacement.Alphabet.Contains((char)rune.Value));

    /// <summary>
    /// Cancels an inline edit before allowing Escape to close the parent dialog.
    /// </summary>
    /// <param name="args">Pressed key.</param>
    private void HandleEditorKey(KeyboardEventArgs args)
    {
        if (args.Key == TrackerKeyboardKeys.Escape && _editing.HasValue)
            Cancel();
    }

    /// <summary>
    /// Lets Enter validate and save a draft from either input.
    /// </summary>
    /// <param name="args">Pressed key.</param>
    /// <returns>Completion of the save, if requested.</returns>
    private Task HandleInputKeyAsync(KeyboardEventArgs args)
        => args.Key == TrackerKeyboardKeys.Enter ? SaveRuleAsync() : Task.CompletedTask;

    /// <summary>
    /// Discards an uncommitted draft.
    /// </summary>
    private void Cancel()
    {
        if (_editing is int index)
            FocusRule(index);

        _editing = null;
        RefreshMatches();
    }

    /// <summary>
    /// Restores focus to a visible rule, or to the add button for a cancelled addition.
    /// </summary>
    /// <param name="index">Index in the complete list.</param>
    private void FocusRule(int index)
        => _pendingFocus = () => index == _newIndex ? _add : _entries.GetValueOrDefault(index, _add);

    /// <summary>
    /// Inserts a new exact mapping or updates the selected row while preserving the active search.
    /// </summary>
    /// <returns>Completion of persistence, or focus transfer to the first invalid input.</returns>
    private async Task SaveRuleAsync()
    {
        if (_editing is not int index)
            return;

        _suggestionTouched = _replacementTouched = true;
        var result = Validation();
        if (result is not { Source: null, Target: null })
        {
            _pendingFocus = () => result.Source is not null ? _from : _to;
            return;
        }

        var (rules, savedIndex) = ApplyRule(index, new(_suggestion, result.Name));

        _editing = null;
        _removed = null;
        await SaveAsync(Settings with { Replacements = rules });
        RefreshMatches();
        if (_outside)
        {
            _pendingFocus = () => _find;
            return;
        }

        FocusRule(savedIndex);
    }

    /// <summary>
    /// Keeps the active search when editing and reveals a newly inserted rule on the first page.
    /// </summary>
    /// <param name="index">Index of the edited entry, or minus one for a new rule.</param>
    /// <param name="pair">The validated suggestion and replacement.</param>
    /// <returns>The updated list and the saved rule's index in that list.</returns>
    private (ImmutableArray<NicknameReplacement> Rules, int Index) ApplyRule(int index, NicknameReplacement pair)
    {
        if (index != _newIndex)
        {
            _outside = !Matches(pair);
            return (Settings.Replacements.SetItem(index, pair), index);
        }

        _page = 0;
        if (!Matches(pair))
            _query = string.Empty;

        return (Settings.Replacements.Insert(0, pair), 0);
    }

    /// <summary>
    /// Deletes the selected mapping and retains only the latest deletion for undo.
    /// </summary>
    /// <param name="index">Index in the complete list.</param>
    /// <returns>Completion of the preference change.</returns>
    private async Task RemoveAsync(int index)
    {
        ImmutableArray<NicknameReplacement> remaining = Settings.Replacements.RemoveAt(index);
        _removed = (index, Settings.Replacements[index], _query, remaining);
        _editing = null;
        _outside = false;
        await SaveAsync(Settings with { Replacements = remaining });
        if (_removed.HasValue)
            _pendingFocus = () => _undo;
    }

    /// <summary>
    /// Restores the deleted mapping at its prior position and reveals its filtered page.
    /// </summary>
    /// <returns>Completion of the preference change.</returns>
    private async Task UndoAsync()
    {
        if (_removed is not { } deleted || deleted.Remaining != Settings.Replacements)
            return;

        _removed = null;
        if (!Matches(deleted.Rule))
            _query = deleted.Query;

        ImmutableArray<NicknameReplacement> rules = Settings.Replacements.Insert(deleted.Index, deleted.Rule);
        _page = rules.Take(deleted.Index).Count(Matches) / _pageSize;
        await SaveAsync(Settings with { Replacements = rules });
        FocusRule(deleted.Index);
    }
}
