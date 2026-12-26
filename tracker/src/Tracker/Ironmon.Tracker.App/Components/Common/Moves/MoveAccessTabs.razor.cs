using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Ironmon.Tracker.App.Components.Common.Moves;

/// <summary>
/// Renders the generated move-access channels and filters compatible Adaptive Machines.
/// </summary>
public partial class MoveAccessTabs
{
    private const int _pageSize = 8;
    private const int _filteredPageSize = 7;
    private const string _scrollPage = "ironmonTrackerUi.scrollMoveAccess";
    private readonly Dictionary<string, PaginationState> _pages = new(StringComparer.Ordinal)
    {
        [MoveAccessTabIds.Learnset] = new(_pageSize),
        [MoveAccessTabIds.Egg] = new(_pageSize),
        [MoveAccessTabIds.Machine] = new(_pageSize),
        [MoveAccessTabIds.Tutor] = new(_pageSize),
        [MoveAccessTabIds.PartnerMachine] = new(_filteredPageSize)
    };
    private ElementReference _element;
    private bool _scrollToTop;
    private bool _showSources;

    /// <summary>
    /// Gets or sets the name shown above the move source counts.
    /// </summary>
    [Parameter]
    public string? SpeciesName { get; set; }

    /// <summary>
    /// Gets or sets the displayed fusion components, when supplied with the overview.
    /// </summary>
    [Parameter]
    public IReadOnlyList<PokemonRelationSnapshot>? FusionBases { get; set; }
    private string _partnerMachineQuery = string.Empty;
    private IReadOnlyList<MoveAccessEntrySnapshot> _matchingPartnerMachines = [];
    private string _selectedTab = MoveAccessTabIds.Learnset;
    private MoveAccessEntrySnapshot? _selectedMove;

    /// <summary>
    /// Gets the page retained for the current channel of this species.
    /// </summary>
    private PaginationState CurrentPage => _pages[_selectedTab];

    /// <summary>
    /// Gets whether this channel has a visible source column with at least one label.
    /// </summary>
    private bool ShowSourceHeading => _selectedTab != MoveAccessTabIds.PartnerMachine && GetRows().Any(move => !string.IsNullOrWhiteSpace(move.SourceLabel));

    /// <summary>
    /// Gets the browser runtime used to reveal the start of each move page.
    /// </summary>
    [Inject]
    private IJSRuntime JavaScript { get; set; } = null!;

    /// <summary>
    /// Gets or sets the generated move-access channels.
    /// </summary>
    [Parameter]
    public MoveAccessSnapshot Access { get; set; } = new();

    /// <summary>
    /// Keeps the selected page within updated move-access bounds.
    /// </summary>
    protected override void OnParametersSet()
    {
        if (_selectedTab == MoveAccessTabIds.PartnerMachine && Access.PartnerMachineMoves is null)
            SelectTab(MoveAccessTabIds.Learnset);

        UpdateMatchingPartnerMachines();
        CurrentPage.Clamp(GetRows().Count);
    }

    /// <summary>
    /// Reveals the first move after a page or category change.
    /// </summary>
    /// <param name="firstRender">Whether this is the initial render.</param>
    /// <returns>The content scrolling task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_scrollToTop)
            return;

        _scrollToTop = false;
        try
        {
            await JavaScript.InvokeVoidAsync(_scrollPage, _element);
        }
        catch (JSDisconnectedException)
        {
        }
    }

    /// <summary>
    /// Clears the compatibility search and returns to the first results page.
    /// </summary>
    private void ClearPartnerMachineFilter()
        => FilterPartnerMachines(new ChangeEventArgs());

    /// <summary>
    /// Filters Adaptive Machine compatibility by machine number, move name, type, or damage category.
    /// </summary>
    /// <param name="args">The search input.</param>
    private void FilterPartnerMachines(ChangeEventArgs args)
    {
        _partnerMachineQuery = args.Value?.ToString() ?? string.Empty;
        UpdateMatchingPartnerMachines();
        _pages[MoveAccessTabIds.PartnerMachine].Reset();
    }

    /// <summary>
    /// Applies the search whenever the selected species or filter changes.
    /// </summary>
    private void UpdateMatchingPartnerMachines()
    {
        string query = _partnerMachineQuery.Trim();
        IReadOnlyList<MoveAccessEntrySnapshot> moves = Access.PartnerMachineMoves ?? [];
        if (query.Length == 0)
        {
            _matchingPartnerMachines = moves;
            return;
        }

        MoveCategory category = query switch
        {
            _ when query.Equals(Text["Common.Move.Physical"], StringComparison.OrdinalIgnoreCase) => MoveCategory.Physical,
            _ when query.Equals(Text["Common.Move.Special"], StringComparison.OrdinalIgnoreCase) => MoveCategory.Special,
            _ when query.Equals(Text["Common.Move.Status"], StringComparison.OrdinalIgnoreCase) => MoveCategory.Status,
            _ => MoveCategory.Unknown
        };

        _matchingPartnerMachines = category != MoveCategory.Unknown
            ? [.. moves.Where(move => move.Category == category)]
            : [.. moves.Where(move => move.ItemName?.Contains(query, StringComparison.OrdinalIgnoreCase) == true
                || move.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || move.Type.Contains(query, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>
    /// Displays a page without changing the saved positions in other channels.
    /// </summary>
    /// <param name="index">The requested zero-based page index.</param>
    private void SelectPage(int index)
    {
        CurrentPage.Select(Math.Clamp(index, 0, CurrentPage.GetMaximumPage(GetRows().Count)));
        _selectedMove = null;
        _scrollToTop = true;
    }

    /// <summary>
    /// Selects one move-access channel.
    /// </summary>
    /// <param name="tab">The selected channel identifier.</param>
    private void SelectTab(string tab)
    {
        _selectedTab = tab;
        _selectedMove = null;
        CurrentPage.Clamp(GetRows().Count);
        _scrollToTop = true;
    }

    /// <summary>
    /// Gets the CSS class for one channel tab.
    /// </summary>
    /// <param name="tab">The represented channel identifier.</param>
    /// <returns>The tab CSS classes.</returns>
    private string GetTabClass(string tab)
        => _selectedTab == tab ? TrackerUiConstants.SelectedCssClass : string.Empty;

    /// <summary>
    /// Gets the rows for the selected channel.
    /// </summary>
    /// <returns>The selected move-access rows.</returns>
    private IReadOnlyList<MoveAccessEntrySnapshot> GetRows()
    {
        return _selectedTab switch
        {
            MoveAccessTabIds.PartnerMachine => _matchingPartnerMachines,
            MoveAccessTabIds.Egg => Access.EggMoves,
            MoveAccessTabIds.Machine => Access.MachineMoves,
            MoveAccessTabIds.Tutor => Access.TutorMoves,
            _ => Access.Learnset
        };
    }

    /// <summary>
    /// Gets the heading for the selected channel.
    /// </summary>
    /// <returns>The visible channel heading.</returns>
    private string GetHeading()
    {
        return _selectedTab switch
        {
            MoveAccessTabIds.PartnerMachine => Text["Common.MoveAccess.TmTrCompatibilityHeading"],
            MoveAccessTabIds.Egg => Text["Common.MoveAccess.EggMovesHeading"],
            MoveAccessTabIds.Machine => Text["Common.MoveAccess.TmTrCompatibilityHeading"],
            MoveAccessTabIds.Tutor => Text["Common.MoveAccess.SupportedTutorMovesHeading"],
            _ => Text["Common.MoveAccess.LevelUpLearnsetHeading"]
        };
    }

    /// <summary>
    /// Gets the acquisition label shown before one move.
    /// </summary>
    /// <param name="move">The represented move row.</param>
    /// <returns>The primary acquisition label.</returns>
    private string GetPrimaryLabel(MoveAccessEntrySnapshot move)
    {
        if (move.LearnedLevel is not null)
            return move.LearnedLevel == MoveAccessConstants.EvolutionLearnedLevel ? Text["Common.MoveAccess.Evolution"] : Text["Common.MoveAccess.LevelValue", move.LearnedLevel];

        if (!string.IsNullOrWhiteSpace(move.ItemName))
            return move.ItemName;

        if (!string.IsNullOrWhiteSpace(move.TutorName))
            return move.TutorName;

        return Text["Common.MoveAccess.Egg"];
    }

    /// <summary>
    /// Opens the move source breakdown for the displayed species.
    /// </summary>
    private void OpenSources()
        => _showSources = true;

    /// <summary>
    /// Dismisses the breakdown without changing the selected move channel.
    /// </summary>
    private void CloseSources()
        => _showSources = false;

    /// <summary>
    /// Opens full information for one generated move.
    /// </summary>
    /// <param name="move">The selected move.</param>
    private void SelectMove(MoveAccessEntrySnapshot move)
        => _selectedMove = move;

    /// <summary>
    /// Closes the generated move information.
    /// </summary>
    private void CloseMove()
        => _selectedMove = null;
}
