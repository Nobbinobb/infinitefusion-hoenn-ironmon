using Ironmon.Tracker.App.Components.Common.Moves;
using Ironmon.Tracker.App.Components.Common.Sprites;
using Ironmon.Tracker.App.Components.Debug;
using Ironmon.Tracker.App.Components.Lookup;
using Ironmon.Tracker.App.Components.Lookup.Areas;
using Ironmon.Tracker.App.Components.Lookup.Research;
using Ironmon.Tracker.App.Tests.Settings;
using Ironmon.Tracker.Connection.Access;
using Ironmon.Tracker.Connection.Knowledge;
using Ironmon.Tracker.Connection.Transport;
using Ironmon.Tracker.Protocol.Connection;
using Ironmon.Tracker.Protocol.Debug;
using Ironmon.Tracker.Protocol.Live;
using Ironmon.Tracker.Protocol.Lookup;
using Ironmon.Tracker.Protocol.Pokemon;
using Ironmon.Tracker.Protocol.Transport;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using System.Reflection;
using System.Resources;

namespace Ironmon.Tracker.App.Tests.Lookup;

/// <summary>
/// Checks research disclosure, ability details, and the active-run-only swap confirmation boundary.
/// </summary>
public sealed partial class PokemonResearchTests
{
    private const string _speciesId = "GENGAR";
    private const string _speciesName = "Gengar";
    private const string _partnerId = "PIDGEOT";
    private const string _partnerName = "Pidgeot";
    private const string _partnerLabel = "Combat partner";
    private const string _partnerRow = "class=\"lookup-catch-partner\"";
    private const string _collapsedPartnerLabel = "<span>Partner ·</span>";
    private const string _partnerMachineSourceLabel = "Adaptive Machine";
    private const string _selectRelation = "SelectAsync";
    private const string _abilityId = "SUPERLUCK";
    private const string _abilityName = "Super Luck";
    private const string _originalId = "KEENEYE";
    private const string _originalName = "Keen Eye";
    private const string _description = "Heightens the critical-hit ratios of moves.";
    private const string _storageName = "IronmonResearchTests";
    private const string _version = "test";
    private const string _publish = "Publish";
    private const string _requestSwap = "RequestDevelopmentAction";
    private const string _cancelSwap = "CancelDevelopmentAction";
    private const string _confirmSwap = "ConfirmDevelopmentActionAsync";
    private const string _selectSlot = "SelectSlotAsync";
    private const string _render = "StateHasChanged";
    private const string _selectMovePage = "SelectPage";
    private const string _selectMove = "SelectMove";
    private const string _closeMove = "CloseMove";
    private const string _selectTab = "SelectTab";
    private const string _normalType = "Normal";
    private const string _movePrefix = "Move ";
    private const string _moveRow = "class=\"move-access-row ";
    private const string _wideNickname = "WWWWWWWWWWWWWWWW";
    private const string _female = "Female";
    private const string _electricType = "Electric";
    private const string _fightingType = "Fighting";
    private const string _resourceName = "Ironmon.Tracker.App.Resources.Localization.TrackerResources";
    private const string _descriptionJson = "{\"ability_id\":\"SUPERLUCK\",\"ability_name\":\"Super Luck\",\"ability_description\":\"Heightens the critical-hit ratios of moves.\"}";
    private const string _trainerOccurrencesField = "_trainerOccurrences";
    private const string _trainerErrorField = "_trainerOccurrenceError";
    private const string _trainerId = "trainer:1";
    private const string _trainerName = "Ben";
    private const string _trainerType = "Youngster";
    private const string _return = "ReturnAsync";
    private const string _returnToTrainer = "Back to trainers";
    private const string _returnToResults = "Results";
    private const string _lookupField = "_lookup";
    private const string _detailField = "_showDetail";
    private const string _queryField = "_query";
    private const string _matchesField = "_matches";
    private const string _searchedField = "_searched";
    private const BindingFlags _instanceMembers = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>
    /// Preserves the full result layout and type badges on short final pages.
    /// </summary>
    /// <param name="total">The full match count including any earlier pages.</param>
    /// <param name="singleColumn">Whether a single column and type badges should be visible.</param>
    /// <returns>Completion after rendering the shared results.</returns>
    [Theory]
    [InlineData(7, true)]
    [InlineData(16, false)]
    public async Task ResultLayoutDependsOnTheFullSearch(int total, bool singleColumn)
    {
        Dictionary<string, object?> parameters = new()
        {
            [nameof(SpeciesResults.Total)] = total,
            [nameof(SpeciesResults.Matches)] = new PokemonSearchMatch[]
            {
                new() { SpeciesName = _speciesName, SpeciesId = _speciesId, Types = [_electricType] },
                new() { SpeciesName = _partnerName, SpeciesId = _partnerId, Types = [_fightingType] }
            }
        };
        await RenderAsync<SpeciesResults>(parameters, false, (_, html) =>
        {
            Assert.Equal(singleColumn, html().Contains("prism-wide-results", StringComparison.Ordinal));
            Assert.Equal(singleColumn, html().Contains(_electricType, StringComparison.Ordinal));
            Assert.Contains(_speciesName, html());
            Assert.Contains(_partnerName, html());
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Keeps trainer return navigation separate from the normal explorer's retained search results.
    /// </summary>
    /// <param name="fromTrainer">Whether the containing trainer view supplies the return destination.</param>
    /// <returns>The return navigation rendering and interaction verification task.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReturnDestinationPreservesNormalResultsAndTrainerContext(bool fromTrainer)
    {
        int returns = 0;
        Dictionary<string, object?> parameters = fromTrainer ? new()
        {
            [nameof(PokemonLookupExplorer.ReturnRequested)] = EventCallback.Factory.Create(this, () => returns++),
            [nameof(PokemonLookupExplorer.ReturnLabel)] = _returnToTrainer
        } : [];

        await RenderAsync<PokemonLookupExplorer>(parameters, false, async (component, html) =>
        {
            PokemonSearchMatch[] matches = [new() { SpeciesId = _speciesId, SpeciesName = _speciesName }];
            typeof(PokemonLookupExplorer).GetField(_matchesField, _instanceMembers)!.SetValue(component, matches);
            typeof(PokemonLookupExplorer).GetField(_queryField, _instanceMembers)!.SetValue(component, _speciesName);
            typeof(PokemonLookupExplorer).GetField(_searchedField, _instanceMembers)!.SetValue(component, true);
            typeof(PokemonLookupExplorer).GetField(_lookupField, _instanceMembers)!.SetValue(component, new PokemonLookupSnapshot
            {
                Identity = new() { SpeciesId = _speciesId, SpeciesName = _speciesName },
                Section = PokemonLookupSection.Abilities,
                Abilities = new() { Values = [new() { Id = _abilityId, Name = _abilityName, Description = _description }] }
            });
            typeof(PokemonLookupExplorer).GetField(_detailField, _instanceMembers)!.SetValue(component, true);
            await InvokeAsync(component, _render);
            string breadcrumb = html().Split("research-breadcrumb", StringSplitOptions.None)[1].Split("</div>", StringSplitOptions.None)[0];
            Assert.Contains(fromTrainer ? _returnToTrainer : _returnToResults, breadcrumb);
            Assert.DoesNotContain(fromTrainer ? _returnToResults : _returnToTrainer, breadcrumb);
            Assert.DoesNotContain("tracker-base-button", breadcrumb);

            await InvokeAsync(component, _return);
            Assert.Equal(fromTrainer ? 1 : 0, returns);
            Assert.Equal(fromTrainer, typeof(PokemonLookupExplorer).GetField(_detailField, _instanceMembers)!.GetValue(component));
            Assert.Same(matches, typeof(PokemonLookupExplorer).GetField(_matchesField, _instanceMembers)!.GetValue(component));
            Assert.Equal(_speciesName, typeof(PokemonLookupExplorer).GetField(_queryField, _instanceMembers)!.GetValue(component));
            if (fromTrainer)
            {
                Assert.DoesNotContain("research-search-field", html());
            }
            else
            {
                Assert.Contains("research-search-field", html());
                Assert.Contains("research-search-match", html());
                Assert.Contains(_speciesName, html());
            }
        });
    }

    /// <summary>
    /// Keeps a trainer return action available after a requested lookup fails without exposing unrelated search.
    /// </summary>
    /// <returns>The failed lookup navigation verification task.</returns>
    [Fact]
    public async Task FailedTrainerLookupRetainsReturnAndHidesSearch()
    {
        int returns = 0;
        await RenderAsync<PokemonLookupExplorer>(new()
        {
            [nameof(PokemonLookupExplorer.DebugMode)] = true,
            [nameof(PokemonLookupExplorer.RequestedSpeciesId)] = _speciesId,
            [nameof(PokemonLookupExplorer.ReturnRequested)] = EventCallback.Factory.Create(this, () => returns++),
            [nameof(PokemonLookupExplorer.ReturnLabel)] = _returnToTrainer
        }, true, async (component, html) =>
        {
            Assert.Contains(_returnToTrainer, html());
            Assert.Contains("role=\"alert\"", html());
            Assert.DoesNotContain("research-search-field", html());
            Assert.DoesNotContain(_returnToResults, html());
            await InvokeAsync(component, _return);
            Assert.Equal(1, returns);
        });
    }

    /// <summary>
    /// Verifies the overview identifies the partner before its name and lets the player follow the relationship in both directions.
    /// </summary>
    /// <returns>The completed overview navigation checks.</returns>
    [Fact]
    public async Task CombatPartnerLinkFollowsBothSidesOfThePair()
    {
        PokemonRelationButton? link = null;
        string? selected = null;
        Dictionary<string, object?> parameters = new()
        {
            [nameof(PokemonLookupSupplementalData.Pokemon)] = PartnerOverview(_speciesId, _speciesName, _partnerId, _partnerName),
            [nameof(PokemonLookupSupplementalData.PokemonSelected)] = EventCallback.Factory.Create<string>(this, id => selected = id)
        };
        await RenderAsync<PokemonLookupSupplementalData>(parameters, false, async (component, html) =>
        {
            Assert.NotNull(link);
            Assert.True(link.IsCombatPartner);
            Assert.Contains($"<span class=\"partner-label\">{_partnerLabel}</span>", html());
            Assert.True(html().IndexOf(_partnerLabel, StringComparison.Ordinal) < html().IndexOf($"<strong>{_partnerName}</strong>", StringComparison.Ordinal));
            await InvokeAsync(link, _selectRelation);
            Assert.Equal(_partnerId, selected);

            parameters[nameof(PokemonLookupSupplementalData.Pokemon)] = PartnerOverview(_partnerId, _partnerName, _speciesId, _speciesName);
            await component.SetParametersAsync(ParameterView.FromDictionary(parameters));
            Assert.Contains($"<strong>{_speciesName}</strong>", html());
            Assert.Equal(_speciesId, link.Relation.SpeciesId);
            await InvokeAsync(link, _selectRelation);
            Assert.Equal(_speciesId, selected);
        }, created: child =>
        {
            if (child is PokemonRelationButton relation)
                link = relation;
        });
    }

    /// <summary>
    /// Verifies inline trainer results survive active lookup and only deferred lists make another request.
    /// </summary>
    /// <param name="pending">Whether the overview requires a separate trainer request.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TrainerOccurrencesReuseInlineResultsAndLoadDeferredLists(bool pending)
    {
        TrainerOccurrenceSearchResponsePayload trainers = new()
        {
            Pending = pending,
            Total = pending ? 0 : 1,
            Matches = pending ? [] : [new()
            {
                TrainerId = _trainerId, TrainerName = _trainerName, TrainerType = _trainerType,
                SourceSpeciesId = _speciesId, SourceSpeciesName = _speciesName, Slot = 1, Level = 5
            }]
        };

        await RenderAsync<PokemonLookupSupplementalData>(new()
        {
            [nameof(PokemonLookupSupplementalData.Pokemon)] = new PokemonLookupSnapshot
            {
                Identity = new() { SpeciesId = _speciesId, SpeciesName = _speciesName },
                Overview = new() { TrainerOccurrences = trainers }
            },
            [nameof(PokemonLookupSupplementalData.DebugMode)] = true
        }, true, (component, html) =>
        {
            Assert.Same(trainers, typeof(PokemonLookupSupplementalData).GetField(_trainerOccurrencesField, _instanceMembers)!.GetValue(component));
            object? error = typeof(PokemonLookupSupplementalData).GetField(_trainerErrorField, _instanceMembers)!.GetValue(component);
            Assert.Equal(pending, error is not null);
            if (!pending)
            {
                Assert.DoesNotContain(_trainerName, html());
                Assert.Contains("prism-occurrence-link", html());
                const string showTrainers = "_showTrainers";
                const string render = "StateHasChanged";
                typeof(PokemonLookupSupplementalData).GetField(showTrainers, _instanceMembers)!.SetValue(component, true);
                typeof(ComponentBase).GetMethod(render, _instanceMembers)!.Invoke(component, null);
                Assert.Contains(_trainerName, html());
            }

            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Retains crowded identity details and accessible icon-only obtainability in a permanent compact header.
    /// </summary>
    /// <param name="speciesId">A long ordinary, form, or fusion identifier.</param>
    /// <param name="speciesName">The matching catalog display name.</param>
    /// <param name="inspect">Whether an individual nickname, gender, and level are present.</param>
    /// <param name="status">The three-state obtainability indicator.</param>
    /// <returns>The production header rendering task.</returns>
    [Theory]
    [InlineData("FLETCHINDER", "Fletchinder", true, PokemonObtainabilityStatus.Obtainable)]
    [InlineData("B377H367", "Chandeldreigon", true, PokemonObtainabilityStatus.Unobtainable)]
    [InlineData("CASTFORM_SNOWY", "Castform", true, PokemonObtainabilityStatus.Calculating)]
    [InlineData("B377H367", "Chandeldreigon", false, PokemonObtainabilityStatus.Obtainable)]
    [InlineData(_speciesId, _speciesName, true, PokemonObtainabilityStatus.Obtainable)]
    public async Task CompactIdentityRetainsNamesIdAndStatus(string speciesId, string speciesName, bool inspect, PokemonObtainabilityStatus status)
    {
        string nickname = speciesId == _speciesId ? speciesName : _wideNickname;
        DebugPokemonInspectorSnapshot? inspector = inspect ? new()
        {
            Identity = new()
            {
                PokemonId = _version, Nickname = nickname, SpeciesId = speciesId, SpeciesName = speciesName,
                Gender = _female, Level = 100, ActiveAbilitySlot = _version, ActiveAbilityId = _abilityId, ActiveAbilityName = _abilityName
            }
        } : null;
        await RenderAsync<PokemonLookupCard>(new()
        {
            [nameof(PokemonLookupCard.Pokemon)] = new PokemonLookupSnapshot
            {
                Identity = new() { SpeciesId = speciesId, SpeciesName = speciesName, Types = [_electricType, _fightingType], Obtainability = new() { Status = status } },
                Section = PokemonLookupSection.Abilities,
                Abilities = new() { Values = [new() { Id = _abilityId, Name = _abilityName, Description = _description }] }
            },
            [nameof(PokemonLookupCard.Inspector)] = inspector,
            [nameof(PokemonLookupCard.DebugMode)] = inspect
        }, true, async (card, html) =>
        {
            string header = html().Split("</header>", StringSplitOptions.None)[0];
            Assert.Contains(speciesName, header);
            Assert.Contains(speciesId, header);
            Assert.Contains(_electricType, header);
            Assert.Contains(_fightingType, header);
            Assert.Contains("pokemon-obtainability-mark", header);
            Assert.DoesNotContain("research-header-toggle", html());
            Assert.DoesNotContain("scrollResearch", html());
            if (inspect)
            {
                Assert.Contains($">{speciesName}</h2>", header);
                Assert.Equal(nickname != speciesName, header.Contains($"research-species-name\">{nickname}</span>", StringComparison.Ordinal));
                Assert.Contains("100", header);
                Assert.Contains(_female, header);
                Assert.Contains("research-instance", header);
            }

            Assert.Contains(status == PokemonObtainabilityStatus.Obtainable ? "aria-label=\"Obtainable\"" : status == PokemonObtainabilityStatus.Unobtainable ? "aria-label=\"Not obtainable\"" : "aria-label=\"Calculating\"", header);
            await Task.CompletedTask;
        });
    }

    /// <summary>
    /// Shows the catch partner only on a disclosed encounter with an available partner preview.
    /// </summary>
    /// <param name="revealed">Whether the species behind this slot has been disclosed.</param>
    /// <param name="authorized">Whether the page provides a partner preview.</param>
    /// <returns>Completion after checking the encounter row.</returns>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task EncounterPreviewRespectsDisclosure(bool revealed, bool authorized)
    {
        AreaEncounterEntryPayload encounter = new() { EntryId = "slot", EncounterType = "Land", SpeciesName = "Pikachu", DetailsRevealed = revealed };
        PokemonRelationSnapshot partner = new() { SpeciesName = "Eevee", SpeciesId = "EEVEE:0", Label = "Combat partner" };
        await RenderAsync<AreaEncounterRow>(new() { [nameof(AreaEncounterRow.Encounter)] = encounter, [nameof(AreaEncounterRow.CatchPartner)] = authorized ? partner : null }, false, (_, html) =>
        {
            string row = System.Net.WebUtility.HtmlDecode(html());
            bool visible = revealed && authorized;
            Assert.Equal(visible, row.Contains(_partnerRow, StringComparison.Ordinal));
            Assert.Equal(visible, row.Contains(_collapsedPartnerLabel, StringComparison.Ordinal));
            Assert.Equal(visible, row.Contains(partner.SpeciesName, StringComparison.Ordinal));
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Restores each move channel's page after changing channels or opening a move dialog.
    /// </summary>
    /// <param name="channel">The move channel to exercise.</param>
    /// <returns>The rendering and paging verification task.</returns>
    [Theory]
    [InlineData(MoveAccessTabIds.Learnset)]
    [InlineData(MoveAccessTabIds.Egg)]
    [InlineData(MoveAccessTabIds.Machine)]
    [InlineData(MoveAccessTabIds.Tutor)]
    [InlineData(MoveAccessTabIds.PartnerMachine)]
    public async Task MoveChannelsRetainIndependentPagesAndFilteredResults(string channel)
    {
        bool partnerMachines = channel == MoveAccessTabIds.PartnerMachine;
        int pageSize = partnerMachines ? 7 : 8;
        MoveAccessEntrySnapshot[] moves = [.. Enumerable.Range(1, 31).Select(index => new MoveAccessEntrySnapshot
        {
            Id = $"{_movePrefix}{index:00}",
            Name = $"{_movePrefix}{index:00}",
            Type = _normalType,
            Category = (index % 3) switch { 1 => MoveCategory.Physical, 2 => MoveCategory.Special, _ => MoveCategory.Status },
            LearnedLevel = channel == MoveAccessTabIds.Learnset ? index : null,
            Source = channel,
            SourceLabel = partnerMachines ? _partnerMachineSourceLabel : string.Empty,
            ItemName = partnerMachines ? $"AM{index:00}" : channel == MoveAccessTabIds.Machine ? $"TM{index:00}" : null,
            TutorName = channel == MoveAccessTabIds.Tutor ? _normalType : null
        })];

        await RenderAsync<MoveAccessTabs>(new()
        {
            [nameof(MoveAccessTabs.Access)] = new MoveAccessSnapshot { Learnset = moves, EggMoves = moves, MachineMoves = moves, TutorMoves = moves, PartnerMachineMoves = channel == MoveAccessTabIds.PartnerMachine ? moves : null }
        }, false, async (component, html) =>
        {
            Assert.Equal(channel == MoveAccessTabIds.PartnerMachine, html().Contains(">AM</button>", StringComparison.Ordinal));
            await InvokeAsync(component, _selectTab, channel);
            Assert.DoesNotContain(_partnerMachineSourceLabel, html());
            if (partnerMachines)
                Assert.Contains(">AM01</strong>", html());

            Assert.Equal(pageSize, html().Split(_moveRow, StringSplitOptions.None).Length - 1);
            Assert.Contains("Move 01", html());
            Assert.Contains(moves[pageSize - 1].Name, html());
            Assert.DoesNotContain(moves[pageSize].Name, html());
            await InvokeAsync(component, _selectMovePage, 1);
            Assert.Equal(pageSize, html().Split(_moveRow, StringSplitOptions.None).Length - 1);
            Assert.DoesNotContain(moves[pageSize - 1].Name, html());
            Assert.Contains(moves[pageSize].Name, html());
            Assert.Contains(moves[pageSize * 2 - 1].Name, html());
            await InvokeAsync(component, _selectMove, moves[pageSize]);
            Assert.Contains("role=\"dialog\"", html());
            Assert.Equal(channel == MoveAccessTabIds.Learnset, html().Contains(">Learned at</dt>", StringComparison.Ordinal));
            await InvokeAsync(component, _closeMove);
            Assert.DoesNotContain("role=\"dialog\"", html());
            string other = channel == MoveAccessTabIds.Learnset ? MoveAccessTabIds.Egg : MoveAccessTabIds.Learnset;
            await InvokeAsync(component, _selectTab, other);
            Assert.Contains("Move 01", html());
            await InvokeAsync(component, _selectMovePage, 2);
            await InvokeAsync(component, _selectTab, channel);
            Assert.Contains(moves[pageSize].Name, html());
            Assert.DoesNotContain("Move 01", html());
            await InvokeAsync(component, _selectMovePage, 99);
            Assert.Equal(31 % pageSize, html().Split(_moveRow, StringSplitOptions.None).Length - 1);
            Assert.Contains("Move 31", html());
            await InvokeAsync(component, _selectTab, other);
            Assert.Contains("Move 17", html());
            await InvokeAsync(component, _selectTab, channel);
            Assert.Contains("Move 31", html());
            if (channel == MoveAccessTabIds.PartnerMachine)
            {
                await InvokeAsync(component, "FilterPartnerMachines", new ChangeEventArgs { Value = "am31" });
                Assert.Contains(">AM31</strong>", html());
                Assert.Contains("Move 31", html());
                Assert.DoesNotContain("Move 17", html());
                await InvokeAsync(component, "FilterPartnerMachines", new ChangeEventArgs { Value = "move 17" });
                Assert.Contains("Move 17", html());
                Assert.DoesNotContain("Move 31", html());
                await InvokeAsync(component, "FilterPartnerMachines", new ChangeEventArgs { Value = _normalType });
                Assert.Contains("Move 01", html());
                foreach ((string query, string expected, string excluded, int count) in new[] { ("  PhysiCAL ", "Move 01", "Move 02", 11), ("special", "Move 02", "Move 03", 10), ("status", "Move 03", "Move 01", 10) })
                {
                    await InvokeAsync(component, "FilterPartnerMachines", new ChangeEventArgs { Value = query });
                    Assert.Contains(expected, html());
                    Assert.DoesNotContain(excluded, html());
                    Assert.Contains($"{count} moves", html());
                    Assert.Equal(pageSize, html().Split(_moveRow, StringSplitOptions.None).Length - 1);
                    await InvokeAsync(component, _selectMovePage, 1);
                    Assert.Equal(count - pageSize, html().Split(_moveRow, StringSplitOptions.None).Length - 1);
                }

                await InvokeAsync(component, _selectMove, moves[23]);
                Assert.Contains("role=\"dialog\"", html());
                await InvokeAsync(component, _closeMove);
                await InvokeAsync(component, _selectTab, other);
                await InvokeAsync(component, _selectTab, channel);
                Assert.Contains("value=\"status\"", html());
                Assert.Contains(">AM24</strong>", html());
                Assert.DoesNotContain(">AM03</strong>", html());
                await InvokeAsync(component, "FilterPartnerMachines", new ChangeEventArgs { Value = "no matching move" });
                Assert.Contains("No compatible moves match your search", html());
            }
            await InvokeAsync(component, _selectTab, MoveAccessTabIds.Learnset);
            await component.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(MoveAccessTabs.Access)] = new MoveAccessSnapshot { Learnset = [moves[0]] } }));
            Assert.Equal(1, html().Split(_moveRow, StringSplitOptions.None).Length - 1);
            Assert.Contains("Move 01", html());
            Assert.DoesNotContain("lookup-pager", html());
        });
    }

    /// <summary>
    /// Keeps swap unavailable for archives and unprivileged active-run lookup.
    /// </summary>
    /// <param name="active">Whether the card represents an active run.</param>
    /// <param name="authorized">Whether the game and tracker authorize development access.</param>
    /// <returns>A task representing rendering and optional confirmation checks.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SwapRequiresActiveRunPermissionAndConfirmation(bool active, bool authorized)
    {
        await RenderAsync<PokemonLookupCard>(new()
        {
            [nameof(PokemonLookupCard.Pokemon)] = new PokemonLookupSnapshot
            {
                Identity = new() { SpeciesId = _speciesId, SpeciesName = _speciesName },
                Section = PokemonLookupSection.Abilities,
                Abilities = new() { Values = [new() { Id = _abilityId, Name = _abilityName, Description = _description }] }
            },
            [nameof(PokemonLookupCard.DebugMode)] = active
        }, authorized, async (card, html) =>
        {
            Assert.DoesNotContain("research-swap", html());
            card.DebugPlayer = new PlayerPokemonSnapshot
            {
                PokemonId = _partnerId,
                SpeciesId = _partnerId,
                Nickname = _partnerName,
                SpeciesName = _partnerName,
                Ability = _originalId,
                Gender = string.Empty,
                Status = string.Empty,
                Healing = new()
            };
            await InvokeAsync(card, _cancelSwap);
            Assert.Equal(active && authorized, html().Contains("research-swap", StringComparison.Ordinal));
            Assert.DoesNotContain("role=\"dialog\"", html());
            if (!active || !authorized)
                return;

            await InvokeAsync(card, _requestSwap, DebugDevelopmentAction.SwapPokemon);
            Assert.Contains("role=\"dialog\"", html());
            Assert.Contains(_speciesName, html());
            Assert.Contains("tracker-base-dialog-scope", html());
            await InvokeAsync(card, _cancelSwap);
            Assert.DoesNotContain("role=\"dialog\"", html());
            await InvokeAsync(card, _requestSwap, DebugDevelopmentAction.SwapPokemon);
            await InvokeAsync(card, _confirmSwap);
            Assert.Contains("role=\"dialog\"", html());
            Assert.Contains("role=\"alert\"", html());
            Assert.DoesNotContain("disabled", html().Split("development-confirmation-actions", StringSplitOptions.None)[1]);
        });
    }

    /// <summary>
    /// Keeps slot names, eligibility, provenance, and component-only descriptions while hiding raw IDs.
    /// </summary>
    /// <returns>A task representing the rendered slot and description selection.</returns>
    [Fact]
    public async Task RedesignedSlotsOpenComponentDescriptionsWithoutDuplicatingIdentifiers()
    {
        AbilitySnapshot? selected = null;
        DebugAbilitySlotSnapshot slot = new()
        {
            Group = DebugAbilitySlotGroup.BodyGenerated, Kind = DebugAbilitySlotKind.Hidden, Index = 2,
            AbilityId = _abilityId, AbilityName = _abilityName, AbilityDescription = _description,
            OriginalAbilityId = _originalId, OriginalAbilityName = _originalName,
            Eligibility = DebugAbilityEligibility.Universal, RestrictedSourceReplaced = true
        };

        await RenderAsync<DebugAbilitySlots>(new()
        {
            [nameof(DebugAbilitySlots.Slots)] = new[] { slot },
            [nameof(DebugAbilitySlots.Selected)] = EventCallback.Factory.Create<AbilitySnapshot>(this, value => selected = value)
        }, false, async (component, html) =>
        {
            Assert.Contains(_abilityName, html());
            Assert.Contains(_originalName, html());
            Assert.Contains("Hidden 2", html());
            Assert.Contains("Universal", html());
            Assert.DoesNotContain(_abilityId, html());
            Assert.DoesNotContain(_originalId, html());
            await InvokeAsync(component, _selectSlot, slot);
            Assert.Equal(_description, selected?.Description);
        });
    }

    /// <summary>
    /// Reads the optional slot description through the same snake-case protocol contract as the game.
    /// </summary>
    [Fact]
    public void ComponentDescriptionDeserializesFromGamePayload()
    {
        DebugAbilitySlotSnapshot slot = System.Text.Json.JsonSerializer.Deserialize<DebugAbilitySlotSnapshot>(_descriptionJson, TrackerJson.Options)!;
        Assert.Equal(_description, slot.AbilityDescription);
    }

    /// <summary>
    /// Creates the overview for one member of a reciprocal pair.
    /// </summary>
    /// <param name="speciesId">The selected species identifier.</param>
    /// <param name="name">The selected species name.</param>
    /// <param name="partnerId">The partner species identifier.</param>
    /// <param name="partnerName">The partner species name.</param>
    /// <returns>The selected species and its navigable combat partner.</returns>
    private static PokemonLookupSnapshot PartnerOverview(string speciesId, string name, string partnerId, string partnerName)
    {
        return new()
        {
            Identity = new() { SpeciesId = speciesId, SpeciesName = name },
            Overview = new() { CombatPartner = new() { SpeciesId = partnerId, SpeciesName = partnerName, Label = _partnerLabel } }
        };
    }

    /// <summary>
    /// Renders real components with an isolated request client that cannot contact a game.
    /// </summary>
    /// <typeparam name="T">The component under test.</typeparam>
    /// <param name="parameters">The component inputs.</param>
    /// <param name="authorized">Whether the detached connection grants development access.</param>
    /// <param name="check">The checks performed on the render dispatcher.</param>
    /// <param name="collection">Optional actual collection storage for owned Pokemon records.</param>
    /// <param name="created">Optional observer for nested production component instances.</param>
    /// <param name="prepareKnowledge">Optional battle observations to persist before rendering encounter details.</param>
    /// <returns>A task representing rendering and checks.</returns>
    private static async Task RenderAsync<T>(Dictionary<string, object?> parameters, bool authorized, Func<T, Func<string>, Task> check, Ironmon.Tracker.Collection.GameplayCollectionStore? collection = null, Action<IComponent>? created = null, Action<TrackerKnowledgeStore>? prepareKnowledge = null) where T : IComponent
    {
        string directory = Path.Combine(Path.GetTempPath(), _storageName, Guid.NewGuid().ToString());
        TrackerKnowledgeOptions storage = new(directory);
        TrackerConnectionState state = new();
        GameHandshakePayload game = new(_version, _version, true, authorized, directory, null, null);
        typeof(TrackerConnectionState).GetMethod(_publish, _instanceMembers)!.Invoke(state, [TrackerConnectionStatus.Connected, game, null, null]);
        TrackerKnowledgeStore knowledge = new(storage);
        prepareKnowledge?.Invoke(knowledge);
        await using TrackerConnectionService connection = new(new(0, _version, authorized, TimeSpan.FromSeconds(1)), new(), state, new(), knowledge, new(storage), new(storage));
        ResearchActivator<T> activator = new() { Created = created };
        ServiceCollection services = new();
        services.AddLogging();
        if (collection is not null)
            services.AddSingleton(collection);

        services.AddSingleton(connection.Requests);
        services.AddSingleton(knowledge);
        services.AddSingleton(new DiagnosticAccessService(storage, new(new([])), false));
        services.AddSingleton(state);
        services.AddSingleton(new PokemonSpriteDialogService());
        services.AddSingleton<IComponentActivator>(activator);
        services.AddSingleton<IJSRuntime, SettingsJsRuntime>();
        services.AddSingleton<IStringLocalizer<TrackerResources>, ResearchLocalizer>();
        try
        {
            await using ServiceProvider provider = services.BuildServiceProvider();
            await using HtmlRenderer renderer = new(provider, provider.GetRequiredService<ILoggerFactory>());
            await renderer.Dispatcher.InvokeAsync(async () =>
            {
                var view = await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters));
                await check(activator.Component!, view.ToHtmlString);
            });
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// Invokes a component interaction and updates its rendered state on the dispatcher.
    /// </summary>
    /// <param name="component">The production component.</param>
    /// <param name="method">The interaction method.</param>
    /// <param name="arguments">The interaction arguments.</param>
    /// <returns>A task representing the interaction and render.</returns>
    private static async Task InvokeAsync(IComponent component, string method, params object[] arguments)
    {
        if (component.GetType().GetMethod(method, _instanceMembers)!.Invoke(component, arguments) is Task task)
            await task;

        typeof(ComponentBase).GetMethod(_render, _instanceMembers)!.Invoke(component, null);
    }

    /// <summary>
    /// Captures the real component instance created by the renderer.
    /// </summary>
    /// <typeparam name="T">The component to capture.</typeparam>
    private sealed class ResearchActivator<T> : IComponentActivator where T : IComponent
    {
        /// <summary>
        /// Gets the captured production component.
        /// </summary>
        internal T? Component { get; private set; }

        /// <summary>
        /// Gets or initializes the observer used to inspect nested component interactions.
        /// </summary>
        internal Action<IComponent>? Created { get; init; }

        /// <summary>
        /// Creates the requested component and captures the matching instance.
        /// </summary>
        /// <param name="componentType">The component type requested by the renderer.</param>
        /// <returns>The new component.</returns>
        public IComponent CreateInstance(Type componentType)
        {
            IComponent component = (IComponent)Activator.CreateInstance(componentType)!;
            if (component is T match)
                Component = match;

            Created?.Invoke(component);

            return component;
        }
    }

    /// <summary>
    /// Resolves production research strings without desktop startup.
    /// </summary>
    private sealed class ResearchLocalizer : IStringLocalizer<TrackerResources>
    {
        private readonly ResourceManager _resources = new(_resourceName, typeof(TrackerResources).Assembly);

        /// <summary>
        /// Gets the localized value for one key.
        /// </summary>
        public LocalizedString this[string name] => new(name, _resources.GetString(name) ?? name);

        /// <summary>
        /// Gets the formatted localized value for one key.
        /// </summary>
        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(this[name].Value, arguments));

        /// <summary>
        /// Returns the unused enumeration contract for these key-based tests.
        /// </summary>
        /// <param name="includeParentCultures">Whether parent resources should be included.</param>
        /// <returns>An empty resource sequence.</returns>
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
