using Ironmon.Tracker.App.Components.Common.Sprites;
using Ironmon.Tracker.App.Components.Player;
using Ironmon.Tracker.Protocol.Pokemon;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using System.Net;

namespace Ironmon.Tracker.App.Tests.Player;

/// <summary>
/// Checks verified readiness, stable order and the destination-free summary and list.
/// </summary>
public sealed class EvolutionRequirementsTests
{
    private const string _first = "Level 16";
    private const string _met = "Level 12";
    private const string _later = "Level 14";
    private const string _fire = "Fire Stone";
    private const string _water = "Water Stone";
    private const string _fireId = "FIRESTONE";
    private const string _waterId = "WATERSTONE";
    private const string _unverified = "Trade";
    private const string _blocked = "Level 10 (Night)";
    private const string _ready = "requirement-ready";
    private const string _inBag = "In bag";
    private const string _reached = "Level reached";
    private const string _notMet = "Not met";
    private const string _progress = "15 / 16";
    private const string _more = "+6";
    private const string _disabled = "disabled";
    private const string _dialog = "aria-haspopup";

    /// <summary>
    /// Checks verified carried items, levels, remaining conditions and the unchanged source order.
    /// </summary>
    /// <returns>Completion after rendering both presentations.</returns>
    [Fact]
    public async Task VerifiedItemsLeadTheSummaryAndEveryMetMethodIsChecked()
    {
        EvolutionSnapshot[] methods =
        [
            new() { Requirement = _first, Kind = EvolutionRequirementKind.Level, Level = 16, Ready = false },
            new() { Requirement = _met, Kind = EvolutionRequirementKind.Level, Level = 12, Ready = true },
            new() { Requirement = _unverified },
            new() { Requirement = _fire, Kind = EvolutionRequirementKind.Item, ItemId = _fireId, Ready = true, ItemInBag = true },
            new() { Requirement = _later, Kind = EvolutionRequirementKind.Level, Level = 14, Ready = true },
            new() { Requirement = _water, Kind = EvolutionRequirementKind.Item, ItemId = _waterId, Ready = true, ItemInBag = true },
            new() { Requirement = _blocked, Kind = EvolutionRequirementKind.Level, Level = 10, Ready = false }
        ];
        var ordered = EvolutionRequirements.OrderForDisplay(methods);
        Assert.Equal(_first, methods[0].Requirement);
        Assert.Equal([_fire, _water, _met, _later, _first, _unverified, _blocked], ordered.Select(requirement => requirement.Requirement));
        string summary = await Render(ordered, RequirementDisplay.Summary);
        Assert.Contains(_ready, summary);
        Assert.Contains(_fire, summary);
        Assert.DoesNotContain(_water, summary);
        Assert.Contains(_more, summary);
        Assert.Contains(_dialog, summary);
        string list = await Render(ordered, RequirementDisplay.All);
        Assert.Equal(4, list.Split(_ready).Length - 1);
        Assert.Equal(2, list.Split(_inBag).Length - 1);
        Assert.Equal(2, list.Split(_reached).Length - 1);
        Assert.Contains(_notMet, list);
        Assert.Contains(_progress, list);
    }

    /// <summary>
    /// Ensures a carried item or apparent level threshold cannot turn an unverified method green.
    /// </summary>
    /// <returns>Completion after rendering neutral and single requirements.</returns>
    [Fact]
    public async Task UnknownMethodsKeepTheirOrderAndOneRequirementStaysInline()
    {
        EvolutionSnapshot first = new() { Requirement = _blocked, Kind = EvolutionRequirementKind.Level, Level = 10 };
        EvolutionSnapshot item = new() { Requirement = _fire, Kind = EvolutionRequirementKind.Item, ItemInBag = true, Ready = false };
        var ordered = EvolutionRequirements.OrderForDisplay([first, item]);
        Assert.Same(first, ordered[0]);
        Assert.DoesNotContain(_ready, await Render(ordered, RequirementDisplay.All));
        string single = await Render([first], RequirementDisplay.Summary);
        Assert.Contains(_disabled, single);
        Assert.DoesNotContain(_dialog, single);
        Assert.DoesNotContain(_ready, single);
    }

    /// <summary>
    /// Renders the required presentation with production localization.
    /// </summary>
    /// <param name="methods">The player's display-ordered method snapshots.</param>
    /// <param name="display">The requested presentation.</param>
    /// <returns>The decoded Razor markup.</returns>
    private static async Task<string> Render(IReadOnlyList<EvolutionSnapshot> methods, RequirementDisplay display)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddLocalization(options => options.ResourcesPath = TrackerLocalizationConstants.ResourcesPath);
        services.AddSingleton(new PokemonSpriteDialogService());
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using HtmlRenderer renderer = new(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var view = await renderer.RenderComponentAsync<EvolutionRequirements>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(EvolutionRequirements.Requirements)] = methods,
                [nameof(EvolutionRequirements.Display)] = display,
                [nameof(EvolutionRequirements.Level)] = 15
            }));
            return WebUtility.HtmlDecode(view.ToHtmlString());
        });
    }
}
