using Ironmon.Tracker.Connection.Obtainability;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Research;

/// <summary>
/// Renders complete deterministic information returned by a post-run lookup.
/// </summary>
public partial class PokemonLookupCard
{
    private string? _pendingMemberId;
    private string? _pendingPokemonId;
    private bool _identityOpen;

    private readonly Dictionary<PokemonInformationPage, PokemonLookupSnapshot> _sections = [];
    private readonly LatestRequestCoordinator<PokemonInformationPage> _sectionRequests = new();
    private PokemonInformationPage _selectedPage = PokemonInformationPage.Overview;
    private PokemonLookupSupplementalData? _overview;
    private PokemonInformationPage? _loadingPage;
    private string? _observedSpeciesId;
    private string? _sectionError;
    private AbilitySnapshot? _selectedAbility;
    private PokemonObtainabilitySnapshot _obtainability = new();
    private bool _evolutionGraphOpen;
    private DebugDevelopmentAction? _pendingDevelopmentAction;
    private string? _developmentError;
    private bool _developmentLoading;

    /// <summary>
    /// Gets the current team available to a Tools swap.
    /// </summary>
    [CascadingParameter(Name = nameof(DebugRoster))]
    public PlayerRosterSnapshot? DebugRoster { get; set; }

    /// <summary>
    /// Gets the selected individual in a single-player run.
    /// </summary>
    [CascadingParameter(Name = nameof(DebugPlayer))]
    public PlayerPokemonSnapshot? DebugPlayer { get; set; }

    /// <summary>
    /// Gets whether battle currently prevents a swap.
    /// </summary>
    [CascadingParameter(Name = nameof(DebugBattle))]
    public bool DebugBattle { get; set; }

    /// <summary>
    /// Gets the explicitly chosen runner, or null until one has been chosen.
    /// </summary>
    private PlayerPokemonSnapshot? PendingMember
        => DebugRoster is { Members.Count: > 1 } ? DebugRoster.Members.FirstOrDefault(member => member.MemberId is not null && member.MemberId == _pendingMemberId) : DebugPlayer;

    /// <summary>
    /// Gets or sets the request client used to load a selected information section.
    /// </summary>
    [Inject]
    private TrackerRequestClient Connection { get; set; } = null!;

    /// <summary>
    /// Gets or sets the reconstructed Pokemon information.
    /// </summary>
    [Parameter]
    public PokemonLookupSnapshot Pokemon { get; set; } = null!;

    /// <summary>
    /// Gets or sets optional live instance diagnostics to merge into the shared pages.
    /// </summary>
    [Parameter]
    public DebugPokemonInspectorSnapshot? Inspector { get; set; }

    /// <summary>
    /// Gets or sets the completed-run reconstruction recipe.
    /// </summary>
    [Parameter]
    public CompletedRunRecipePayload? Recipe { get; set; }

    /// <summary>
    /// Gets or sets whether the card represents an authorized active-run lookup.
    /// </summary>
    [Parameter]
    public bool DebugMode { get; set; }

    /// <summary>
    /// Gets or sets the optional live source that owns the represented active-run Pokemon.
    /// </summary>
    [Parameter]
    public DebugPokemonTarget? DebugTarget { get; set; }

    /// <summary>
    /// Gets or sets the enemy battler position when the live source is an enemy.
    /// </summary>
    [Parameter]
    public int? DebugEnemyPosition { get; set; }

    /// <summary>
    /// Gets or sets the connected game installation directory.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the callback invoked when a related Pokemon is selected.
    /// </summary>
    [Parameter]
    public EventCallback<string> PokemonSelected { get; set; }

    /// <summary>
    /// Gets or sets the callback invoked when an information page is selected.
    /// </summary>
    [Parameter]
    public EventCallback<PokemonInformationPage> InformationPageSelected { get; set; }

    /// <summary>
    /// Gets the explicit owned member selected for active-run development commands.
    /// </summary>
    [CascadingParameter(Name = "SelectedDebugMember")]
    public string? SelectedDebugMember { get; set; }

    /// <summary>
    /// Gets the snapshot for the selected section, falling back to the overview identity while it loads.
    /// </summary>
    /// <returns>The selected section snapshot.</returns>
    private PokemonLookupSnapshot ActivePokemon
        => _sections.GetValueOrDefault(_selectedPage) ?? Pokemon;

    /// <summary>
    /// Gets the selected Abilities section.
    /// </summary>
    private PokemonLookupAbilitiesSnapshot AbilitySection
        => ActivePokemon.Abilities ?? throw new InvalidOperationException("The Abilities lookup response is missing its section payload.");

    /// <summary>
    /// Gets the selected Stats section.
    /// </summary>
    private PokemonLookupStatsSnapshot StatsSection
        => ActivePokemon.Stats ?? throw new InvalidOperationException("The Stats lookup response is missing its section payload.");

    /// <summary>
    /// Gets the required live inspector Stats section.
    /// </summary>
    private DebugPokemonStatsSnapshot InspectorStats
        => Inspector?.Stats ?? throw new InvalidOperationException("The live inspector response is missing its Stats section payload.");

    /// <summary>
    /// Gets the selected Moves section.
    /// </summary>
    private PokemonLookupMovesSnapshot MovesSection
        => ActivePokemon.Moves ?? throw new InvalidOperationException("The Moves lookup response is missing its section payload.");

    /// <summary>
    /// Gets the selected Evolutions section.
    /// </summary>
    private PokemonLookupEvolutionsSnapshot EvolutionSection
        => ActivePokemon.Evolutions ?? throw new InvalidOperationException("The Evolutions lookup response is missing its section payload.");

    /// <summary>
    /// Gets whether the represented run authorizes its complete obtainability domain.
    /// </summary>
    private bool CanShowObtainability => !DebugMode || TrackerDiagnosticCapabilityRules.HasRunObtainability(Connection);

    /// <summary>
    /// Gets whether active-run lookup displays its authorized Pokémon swap action.
    /// </summary>
    private bool ShowDevelopmentActions => DebugMode && Inspector is null && !DebugBattle && DebugPlayer is not null && CanSwapPokemon;

    /// <summary>
    /// Gets whether active-run lookup may replace the current player Pokémon.
    /// </summary>
    private bool CanSwapPokemon => Connection.HasDiagnosticCapability(DiagnosticCapabilities.DevelopmentSwapPokemon);

    /// <summary>
    /// Gets whether exact generated evolution results are visible.
    /// </summary>
    private bool HasEvolutionResults
        => !DebugMode || Connection.HasDiagnosticCapability(DiagnosticCapabilities.EvolutionResults);

    /// <summary>
    /// Gets whether generated evolution candidate pools are visible.
    /// </summary>
    private bool HasEvolutionCandidates
        => !DebugMode || Connection.HasDiagnosticCapability(DiagnosticCapabilities.EvolutionCandidates);

    /// <summary>
    /// Standard evolutions return their native line in place of randomized candidate lists.
    /// </summary>
    private bool HasNativeEvolutionLine
        => HasEvolutionResults && ActivePokemon.Evolutions is { } section
            && (section.NativeTargets.Count > 0 || section.NativePredecessors.Count > 0);

    /// <summary>
    /// Enumerates the native evolution line with predecessors first.
    /// </summary>
    /// <returns>Each displayed relation and whether it belongs to the predecessor list.</returns>
    private IEnumerable<(PokemonRelationSnapshot Entry, bool Previous)> GetNativeEvolutions()
    {
        PokemonLookupEvolutionsSnapshot section = EvolutionSection;
        foreach (var entry in section.NativePredecessors.Concat(section.NativeTargets))
            yield return (entry, section.NativePredecessors.Contains(entry));
    }

    /// <summary>
    /// Identifies the fusion component involved in a native evolution when the overview permits it.
    /// </summary>
    /// <param name="entry">The related species displayed in the native evolution line.</param>
    /// <param name="previous">Whether the relation leads to a predecessor.</param>
    /// <returns>The component role and species name, or null when the side cannot be displayed.</returns>
    private (bool IsHead, string SpeciesName)? GetEvolutionComponent(PokemonRelationSnapshot entry, bool previous)
    {
        if (Pokemon.Overview?.FusionBases is not [var body, var head]
            || (DebugMode && !Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonOverview))
            || RecordedSpecies.NativeEvolutionSide(Pokemon.Identity.SpeciesId, entry.SpeciesId, previous) is not { } side)
        {
            return null;
        }

        return side == EvolutionCandidateSide.Head ? (true, head.SpeciesName) : (false, body.SpeciesName);
    }

    /// <summary>
    /// Gets whether evolution-generator metadata is visible.
    /// </summary>
    private bool HasEvolutionGeneratorDetails
        => !DebugMode || Connection.HasDiagnosticCapability(DiagnosticCapabilities.EvolutionGeneratorDetails);

    /// <summary>
    /// Refreshes the local sprite when the lookup result changes.
    /// </summary>
    protected override async Task OnParametersSetAsync()
    {
        if (_pendingDevelopmentAction is not null && (!ShowDevelopmentActions || _pendingPokemonId is not null && (PendingMember?.PokemonId != _pendingPokemonId || PendingMember.MemberId != _pendingMemberId)))
            CancelDevelopmentAction();

        bool speciesChanged = !string.Equals(_observedSpeciesId, Pokemon.Identity.SpeciesId, StringComparison.Ordinal);
        if (speciesChanged)
        {
            CancelSectionLoad();
            _observedSpeciesId = Pokemon.Identity.SpeciesId;
            _identityOpen = false;
            _sections.Clear();
            _selectedAbility = null;
            _evolutionGraphOpen = false;
            _sectionError = null;
            _pendingDevelopmentAction = null;
            _developmentError = null;
            PokemonInformationPage incomingPage = (PokemonInformationPage)(int)Pokemon.Section;
            _selectedPage = CanShowPage(incomingPage) ? incomingPage : GetFirstVisiblePage();
        }

        _obtainability = Pokemon.Identity.Obtainability;

        PokemonInformationPage receivedPage = (PokemonInformationPage)(int)Pokemon.Section;
        _sections[receivedPage] = Pokemon;
        if (_loadingPage == receivedPage)
            _loadingPage = null;

        if (speciesChanged && !_sections.ContainsKey(_selectedPage))
            await LoadSectionAsync(_selectedPage);

        await RestoreUpdateNavigationAsync();
    }

    /// <summary>
    /// Opens or dismisses the inspected Pokémon's identity dialog.
    /// </summary>
    /// <param name="visible">Whether to show the identity dialog.</param>
    private void SetIdentityVisible(bool visible)
        => _identityOpen = visible;

    /// <summary>
    /// Gets whether the represented species is a fusion without requiring Overview relationship data.
    /// </summary>
    /// <returns>Whether the represented species is a fusion.</returns>
    private bool IsFusion()
        => Inspector?.Identity.Fusion ?? ActivePokemon.Identity.Fusion;

    /// <summary>
    /// Creates the selected Pokemon's graph node.
    /// </summary>
    /// <returns>The current generated graph node.</returns>
    private EvolutionTargetSnapshot GetCurrentEvolutionNode()
        => new()
        {
            SpeciesId = ActivePokemon.Identity.SpeciesId,
            SpeciesName = ActivePokemon.Identity.SpeciesName,
            SpritePath = ActivePokemon.Identity.SpritePath,
            Types = ActivePokemon.Identity.Types,
            CombatPartner = EvolutionSection.CombatPartner,
            BaseStatTotal = EvolutionSection.CurrentBaseStatTotal,
            StageLevel = EvolutionSection.CurrentStageLevel,
            ObtainabilityStatus = CanShowObtainability ? _obtainability.Status : null,
            PartnerOnly = CanShowObtainability && _obtainability.PartnerOnly
        };

    /// <summary>
    /// Selects one shared Pokemon information page.
    /// </summary>
    /// <param name="page">The requested page.</param>
    /// <returns>A task representing the selected page's information requests.</returns>
    private async Task SelectPageAsync(PokemonInformationPage page)
    {
        if (!CanShowPage(page))
            return;

        if (page == _selectedPage && page == PokemonInformationPage.Overview && _overview is not null)
        {
            await _overview.ReturnToOverviewAsync();
            return;
        }

        if (_selectedPage != page)
            CancelSectionLoad();

        _selectedPage = page;
        _selectedAbility = null;
        _evolutionGraphOpen = false;
        _sectionError = null;
        if (DebugMode && Inspector is not null)
        {
            _loadingPage = page;
            await InformationPageSelected.InvokeAsync(page);
        }
        else
        {
            await Task.WhenAll(InformationPageSelected.InvokeAsync(page), LoadSectionAsync(page));
        }
    }

    /// <summary>
    /// Cancels the previous section lookup when its species or page is no longer visible.
    /// </summary>
    private void CancelSectionLoad()
    {
        _sectionRequests.CancelAll();
        _loadingPage = null;
    }

    /// <summary>
    /// Loads one information section once for the current Pokemon.
    /// </summary>
    /// <param name="page">The requested page.</param>
    /// <returns>A task representing the request.</returns>
    private async Task LoadSectionAsync(PokemonInformationPage page)
    {
        if (_sections.ContainsKey(page) || _loadingPage == page)
            return;

        if (DebugMode && page == PokemonInformationPage.Overview && !Connection.HasDiagnosticCapability(DiagnosticCapabilities.PokemonOverview))
            return;

        if (DebugMode && page == PokemonInformationPage.Evolutions && !Connection.HasDiagnosticCapability(DiagnosticCapabilities.EvolutionResults))
            return;

        if (!DebugMode && Recipe is null)
            return;

        string speciesId = Pokemon.Identity.SpeciesId;
        LatestRequestLease<PokemonInformationPage> request = _sectionRequests.Begin(page);
        _loadingPage = page;
        try
        {
            PokemonLookupSection section = (PokemonLookupSection)(int)page;
            PokemonLookupSnapshot snapshot = DebugMode
                ? await Connection.LookupDebugPokemonAsync(speciesId, section, request.CancellationToken)
                : await Connection.LookupPokemonAsync(Recipe!, speciesId, section, request.CancellationToken);

            if (request.IsCurrent)
                _sections[page] = snapshot;
        }
        catch (OperationCanceledException) when (request.CancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException)
        {
            if (request.IsCurrent)
                _sectionError = exception.Message;
        }
        finally
        {
            if (request.Complete())
                _loadingPage = null;
        }
    }

    /// <summary>
    /// Gets the selected CSS class for one shared information page.
    /// </summary>
    /// <param name="page">The represented page.</param>
    /// <returns>The page button CSS classes.</returns>
    private string GetPageClass(PokemonInformationPage page)
        => page == _selectedPage ? TrackerUiConstants.SelectedCssClass : string.Empty;

    /// <summary>
    /// Gets whether one shared information page has authorized content.
    /// </summary>
    /// <param name="page">The represented page.</param>
    /// <returns>Whether the page should be visible.</returns>
    private bool CanShowPage(PokemonInformationPage page)
    {
        if (!DebugMode)
            return true;

        return page switch
        {
            PokemonInformationPage.Overview => TrackerDiagnosticCapabilityRules.HasAnyOverviewSurface(Connection),
            PokemonInformationPage.Evolutions => TrackerDiagnosticCapabilityRules.HasAnyEvolutionSurface(Connection),
            _ => Connection.HasDiagnosticCapability(TrackerDiagnosticCapabilityRules.GetPokemonInformationCapability(page))
        };
    }

    /// <summary>
    /// Gets the first visible information page in stable UI order.
    /// </summary>
    /// <returns>The first visible page, or Overview when none is available.</returns>
    private PokemonInformationPage GetFirstVisiblePage()
        => Enum.GetValues<PokemonInformationPage>().FirstOrDefault(CanShowPage);

    /// <summary>
    /// Gets the localized label for one shared information page.
    /// </summary>
    /// <param name="page">The represented page.</param>
    /// <returns>The localized page label.</returns>
    private string GetPageText(PokemonInformationPage page)
    {
        return page switch
        {
            PokemonInformationPage.Overview => Text["Debug.Inspector.Overview"],
            PokemonInformationPage.Abilities => Text["Debug.Inspector.Abilities"],
            PokemonInformationPage.Stats => Text["Debug.Inspector.Stats"],
            PokemonInformationPage.Moves => Text["Debug.Inspector.Moves"],
            PokemonInformationPage.Evolutions => Text["Debug.Inspector.Evolutions"],
            _ => throw new ArgumentOutOfRangeException(nameof(page), page, "The Pokemon information page is unsupported.")
        };
    }

    /// <summary>
    /// Gets live ability-slot diagnostics when available, otherwise the reconstructed lookup diagnostics.
    /// </summary>
    /// <returns>The slot diagnostics shown by the shared Abilities page.</returns>
    private IReadOnlyList<DebugAbilitySlotSnapshot> GetAbilitySlots()
        => Inspector?.Abilities?.Slots ?? AbilitySection.Slots;

    /// <summary>
    /// Opens full information for one generated ability.
    /// </summary>
    /// <param name="ability">The selected ability.</param>
    private void SelectAbility(AbilitySnapshot ability)
        => _selectedAbility = ability;

    /// <summary>
    /// Closes the generated ability information.
    /// </summary>
    private void CloseAbility()
        => _selectedAbility = null;

    /// <summary>
    /// Opens the progressively loaded generated evolution graph.
    /// </summary>
    private void OpenEvolutionGraph()
        => _evolutionGraphOpen = true;

    /// <summary>
    /// Closes the generated evolution graph.
    /// </summary>
    private void CloseEvolutionGraph()
        => _evolutionGraphOpen = false;

    /// <summary>
    /// Opens the confirmation dialog for one lookup-driven development action.
    /// </summary>
    /// <param name="action">The requested mutation.</param>
    private void RequestDevelopmentAction(DebugDevelopmentAction action)
    {
        _developmentError = null;
        _pendingDevelopmentAction = action;
        _pendingMemberId = DebugRoster is { Members.Count: > 1 } ? null : SelectedDebugMember;
        _pendingPokemonId = PendingMember?.PokemonId;
    }

    /// <summary>
    /// Captures the selected player identity for confirmation without changing Player navigation.
    /// </summary>
    /// <param name="member">The runner selected in the swap dialog.</param>
    private void ChooseMember(PlayerPokemonSnapshot member)
    {
        if (!ShowDevelopmentActions || _developmentLoading || member.MemberId is null)
            return;

        _pendingMemberId = member.MemberId;
        _pendingPokemonId = member.PokemonId;
    }

    /// <summary>
    /// Cancels the pending lookup-driven development action.
    /// </summary>
    private void CancelDevelopmentAction()
    {
        if (_developmentLoading)
            return;

        _pendingDevelopmentAction = null;
        _developmentError = null;
    }

    /// <summary>
    /// Gets the localized confirmation message for the selected lookup Pokémon.
    /// </summary>
    /// <returns>The confirmation message.</returns>
    private string GetDevelopmentConfirmation()
    {
        string key = _pendingDevelopmentAction switch
        {
            DebugDevelopmentAction.SwapPokemon => "Development.Lookup.ConfirmSwap",
            _ => throw new InvalidOperationException("No lookup-driven development action is pending.")
        };

        return Text[key, Pokemon.Identity.SpeciesName];
    }

    /// <summary>
    /// Applies the confirmed lookup-driven development action to the current player Pokémon.
    /// </summary>
    /// <returns>A task representing the development action.</returns>
    private async Task ConfirmDevelopmentActionAsync()
    {
        if (!ShowDevelopmentActions || _pendingDevelopmentAction is null || _developmentLoading || _pendingPokemonId is null || PendingMember?.PokemonId != _pendingPokemonId || PendingMember.MemberId != _pendingMemberId)
            return;

        DebugDevelopmentAction action = _pendingDevelopmentAction.Value;
        _developmentLoading = true;
        _developmentError = null;
        try
        {
            await Connection.ApplyDebugDevelopmentActionAsync(new DebugDevelopmentActionRequestPayload { Action = action, MemberId = _pendingMemberId, SpeciesId = Pokemon.Identity.SpeciesId });
            _pendingDevelopmentAction = null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException or TrackerProtocolException)
        {
            _developmentError = exception.Message;
        }
        finally
        {
            _developmentLoading = false;
        }
    }
}
