using Ironmon.Tracker.App.Components.Common.Moves;
using Ironmon.Tracker.App.Components.Common.Sprites;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Components.Debug;

/// <summary>
/// Renders a searchable picker for one development catalog.
/// </summary>
public partial class DevelopmentCatalogPicker
{
    private const string _resultsIdPrefix = "development-options-";
    private readonly string _resultsId = _resultsIdPrefix + Guid.NewGuid();
    private string _query = string.Empty;
    private string? _observedSelectedId;
    private bool _open;

    /// <summary>
    /// Gets the display name of the committed option, or null when nothing is selected.
    /// </summary>
    private string? SelectedName => Options.FirstOrDefault(option => option.Id == SelectedId)?.Name;

    /// <summary>
    /// Gets or sets the selected move's metadata, or null when the team has no information about it.
    /// </summary>
    private (string Type, MoveCategory Category)? SelectedMove { get; set; }

    /// <summary>
    /// Gets the type color when the picker is closed and the selected move is known.
    /// </summary>
    private string? SelectedMoveClass => !_open && SelectedMove is { } move ? MovePresentation.GetTypeColorClass(move.Type) : null;

    /// <summary>
    /// Gets or sets the complete selectable catalog.
    /// </summary>
    [Parameter]
    public IReadOnlyList<DebugDevelopmentCatalogEntry> Options { get; set; } = [];

    /// <summary>
    /// Gets or sets the local installation for evolution choices.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the Pokémon whose evolution is being selected.
    /// </summary>
    [Parameter]
    public string? EvolutionSource { get; set; }

    /// <summary>
    /// Gets or sets the current team for move labels already available to the player.
    /// </summary>
    [Parameter]
    public IReadOnlyList<PlayerPokemonSnapshot> Runners { get; set; } = [];

    /// <summary>
    /// Currently assigned moves in slot order, for identifying moves already equipped.
    /// </summary>
    [Parameter]
    public string?[] MoveSlots { get; set; } = [];

    /// <summary>
    /// Finds the move type and category only when the game has already shared them.
    /// </summary>
    /// <param name="id">The move identifier to look up, or null for an empty selection.</param>
    /// <returns>The first matching type and category, or null if no runner knows the move.</returns>
    private (string Type, MoveCategory Category)? FindMove(string? id)
    {
        foreach (var runner in Runners)
        {
            if (runner.Moves.Concat(runner.StoredMoves).FirstOrDefault(move => move.Id == id) is { } known)
                return (known.Type, known.Category);

            if (runner.LevelUpMoves.FirstOrDefault(move => move.Id == id) is { } learned)
                return (learned.Type, learned.Category);
        }
        return null;
    }

    /// <summary>
    /// Resolves move information for a catalog entry and marks moves assigned to another slot.
    /// </summary>
    /// <param name="id">The option's move identifier.</param>
    /// <returns>Known move data with an optional one-based slot number, or null for an unknown move.</returns>
    private (string Type, MoveCategory Category, int? AssignedSlot)? GetMoveOption(string id)
    {
        var metadata = id == SelectedId ? SelectedMove : FindMove(id);
        if (metadata is not { } move)
            return null;

        int slot = Array.IndexOf(MoveSlots, id);
        int? assignedSlot = id != SelectedId && slot >= 0 ? slot + 1 : null;
        return (move.Type, move.Category, assignedSlot);
    }

    /// <summary>
    /// Resolves an evolution option against the persistent species artwork cache.
    /// </summary>
    /// <param name="id">The species or fusion identifier from the catalog.</param>
    /// <returns>The resolved sprite path, or null if no artwork is available.</returns>
    private string? SpeciesSprite(string id)
        => ArchivedPokemonSpriteLoader.Resolve(GameRoot, id.Contains(':') ? id : id + ":0", null);

    /// <summary>
    /// Gets or sets the selected stable identifier.
    /// </summary>
    [Parameter]
    public string? SelectedId { get; set; }

    /// <summary>
    /// Gets or sets the callback raised when the committed selection changes.
    /// </summary>
    [Parameter]
    public EventCallback<string?> SelectedIdChanged { get; set; }

    /// <summary>
    /// Gets or sets the search-input placeholder.
    /// </summary>
    [Parameter]
    public string Placeholder { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the accessible label shared by the search input and results.
    /// </summary>
    [Parameter]
    public string AriaLabel { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the message shown when no catalog entries match.
    /// </summary>
    [Parameter]
    public string EmptyText { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets whether the picker is disabled.
    /// </summary>
    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>
    /// Gets or sets whether the committed selection has an explicit clear action.
    /// </summary>
    [Parameter]
    public bool AllowClear { get; set; }

    /// <summary>
    /// Gets or sets the localized accessible label for clearing the selection.
    /// </summary>
    [Parameter]
    public string ClearLabel { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets whether clearing the search input also clears the committed selection.
    /// </summary>
    [Parameter]
    public bool ClearSelectionOnInput { get; set; } = true;

    /// <summary>
    /// Synchronizes an externally changed selection with the visible search text.
    /// </summary>
    protected override void OnParametersSet()
    {
        SelectedMove = FindMove(SelectedId);
        if (SelectedId == _observedSelectedId)
            return;

        _observedSelectedId = SelectedId;
        _query = SelectedName ?? string.Empty;
        _open = false;
    }

    /// <summary>
    /// Gets all matches for the current search, with name prefixes first.
    /// </summary>
    private IReadOnlyList<DebugDevelopmentCatalogEntry> FilteredOptions
    {
        get
        {
            string query = _query.Trim();
            if (query.Length == 0)
                return Options;

            return [.. Options
                .Where(option => option.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                    || option.Id.Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(option => option.Name.StartsWith(query, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1)
                .ThenBy(option => option.Name, StringComparer.CurrentCultureIgnoreCase)];
        }
    }

    /// <summary>
    /// Shows the complete picker while keeping the committed selection separate from the query.
    /// </summary>
    private void Open()
    {
        if (_open || Disabled)
            return;

        _query = string.Empty;
        _open = true;
    }

    /// <summary>
    /// Closes the result list and restores the committed selection text.
    /// </summary>
    private void Close()
    {
        _open = false;
        _query = SelectedName ?? string.Empty;
    }

    /// <summary>
    /// Clears the committed selection and lets the parent restore it if validation rejects removal.
    /// </summary>
    /// <returns>A task representing selection notification.</returns>
    private async Task ClearAsync()
    {
        if (Disabled || !AllowClear)
            return;

        _query = string.Empty;
        _observedSelectedId = null;
        _open = false;
        await SelectedIdChanged.InvokeAsync(null);
    }

    /// <summary>
    /// Updates the search text and optionally clears an emptied committed selection.
    /// </summary>
    /// <param name="args">The search input change.</param>
    /// <returns>A task representing selection notification.</returns>
    private async Task HandleInput(ChangeEventArgs args)
    {
        _query = args.Value?.ToString() ?? string.Empty;
        bool clearedSelection = ClearSelectionOnInput && SelectedId is not null && _query.Length == 0;
        _open = !clearedSelection;
        if (clearedSelection)
        {
            _observedSelectedId = null;
            await SelectedIdChanged.InvokeAsync(null);
        }
    }

    /// <summary>
    /// Selects the first match with Enter or closes the result list with Escape.
    /// </summary>
    /// <param name="args">The keyboard event.</param>
    /// <returns>A task representing the keyboard action.</returns>
    private async Task HandleKeyDown(KeyboardEventArgs args)
    {
        if (args.Key == TrackerKeyboardKeys.Escape)
        {
            Close();
            return;
        }

        if (args.Key == TrackerKeyboardKeys.Enter && _open && !string.IsNullOrWhiteSpace(_query) && FilteredOptions.FirstOrDefault() is DebugDevelopmentCatalogEntry first)
            await SelectAsync(first);
    }

    /// <summary>
    /// Commits one selected catalog entry and closes the result list.
    /// </summary>
    /// <param name="option">The selected entry.</param>
    /// <returns>A task representing selection notification.</returns>
    private async Task SelectAsync(DebugDevelopmentCatalogEntry option)
    {
        _query = option.Name;
        _observedSelectedId = option.Id;
        _open = false;
        await SelectedIdChanged.InvokeAsync(option.Id);
    }
}
