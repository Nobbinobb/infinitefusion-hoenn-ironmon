using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Areas;

/// <summary>
/// Shows the moves and abilities generated for one disclosed encounter at its listed levels.
/// </summary>
public partial class EncounterBattleSet : IDisposable
{
    private const int _moveSlotCount = 4;
    private AreaEncounterBattleSetPayload? _lastBattleSet;
    private int[] _levels = [];
    private ObservedMoveSnapshot[] _moves = [];
    private int _selectedLevel;
    private string? _description;

    /// <summary>
    /// Gets the highest observed level for the live encounter detail.
    /// </summary>
    [Inject]
    private TrackerKnowledgeStore Knowledge { get; set; } = null!;

    /// <summary>
    /// Gets or sets the disclosed wild Pokémon or catch partner.
    /// </summary>
    [Parameter, EditorRequired]
    public required AreaEncounterSpecies Pokemon { get; set; }

    /// <summary>
    /// Gets or sets the run to consult for the highest observed level, when viewing live encounter details.
    /// </summary>
    [Parameter]
    public string? ObservedRunId { get; set; }

    /// <summary>
    /// Gets or sets the observed species header, updated with the highest level known in this run.
    /// </summary>
    [Parameter]
    public RenderFragment<int>? ObservedHeader { get; set; }

    /// <summary>
    /// Gets or sets the optional action opening this Pokémon's details.
    /// </summary>
    [Parameter]
    public EventCallback<AreaEncounterSpecies> PokemonSelected { get; set; }

    /// <summary>
    /// Stops observing level updates when the encounter detail closes.
    /// </summary>
    public void Dispose()
        => Knowledge.Changed -= HandleKnowledgeChanged;

    /// <summary>
    /// Selects an attainable level and restores its moves when encounter data changes.
    /// </summary>
    protected override void OnParametersSet()
    {
        if (ReferenceEquals(_lastBattleSet, Pokemon.BattleSet))
            return;

        _lastBattleSet = Pokemon.BattleSet;
        _levels = [.. (Pokemon.BattleSet?.MoveSets ?? []).SelectMany(set => set.Levels).Distinct().Order()];
        SelectLevel(_levels.Contains(_selectedLevel) ? _selectedLevel : _levels.FirstOrDefault());
    }

    /// <summary>
    /// Tracks observed levels while the live detail page is open.
    /// </summary>
    protected override void OnInitialized()
    {
        if (ObservedRunId is not null)
            Knowledge.Changed += HandleKnowledgeChanged;
    }

    /// <summary>
    /// Shows the selected ability or move effect.
    /// </summary>
    /// <param name="description">The disclosed effect, or null to clear it.</param>
    private void SelectDescription(string? description)
        => _description = description;

    /// <summary>
    /// Shows the four or fewer starting moves for the selected battle level in slot order.
    /// </summary>
    /// <param name="level">The displayed battle level.</param>
    private void SelectLevel(int level)
    {
        _selectedLevel = level;
        _description = null;
        if (Pokemon.BattleSet is not { } battleSet || battleSet.MoveSets.FirstOrDefault(set => set.Levels.Contains(level)) is not { } selected)
        {
            _moves = [];
            return;
        }

        _moves = [.. selected.MoveIds.Take(_moveSlotCount).Select(id => battleSet.Moves.FirstOrDefault(move => move.Id == id)).OfType<ObservedMoveSnapshot>()];
    }

    /// <summary>
    /// Refreshes the observed level when the tracker records another encounter.
    /// </summary>
    /// <param name="sender">The tracker knowledge store.</param>
    /// <param name="args">The knowledge change notification.</param>
    private void HandleKnowledgeChanged(object? sender, EventArgs args)
        => _ = InvokeAsync(StateHasChanged);
}
