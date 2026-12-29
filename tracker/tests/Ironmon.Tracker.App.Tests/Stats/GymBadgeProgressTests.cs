using Ironmon.Tracker.App.Components.Common.Sprites;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using System.Resources;

namespace Ironmon.Tracker.App.Tests.Stats;

/// <summary>
/// Verifies individual badge ownership and the display-only progress strip.
/// </summary>
public sealed class GymBadgeProgressTests
{
    private const string _earnedClass = "tracker-base-badge earned";
    private const string _unknownClass = "tracker-base-badge unknown";
    private const string _buttonTag = "<button";
    private const string _dialogRole = "role=\"dialog\"";
    private const string _sheetPath = "Graphics/Pictures/Trainer Card/icon_badges.png";
    private const string _imageSource = "data:image/png;base64,";
    private const string _fallbackIcon = "tracker-base-line-icon";

    /// <summary>
    /// Keeps out-of-order ownership distinct and provides no badge dialog action.
    /// </summary>
    [Fact]
    public async Task NonSequentialBadgesRetainTheirIdentity()
    {
        string html = await RenderAsync([true, false, true, false, false, false, false, true]);

        Assert.Equal(3, html.Split(_earnedClass).Length - 1);
        Assert.Contains("Stone Badge &#xB7; Earned", html);
        Assert.Contains("Knuckle Badge &#xB7; Not earned", html);
        Assert.Contains("Rain Badge &#xB7; Earned", html);
        Assert.DoesNotContain(_buttonTag, html);
        Assert.DoesNotContain(_dialogRole, html);
    }

    /// <summary>
    /// Avoids presenting absent legacy data as eight unearned badges.
    /// </summary>
    [Fact]
    public async Task MissingOwnershipRemainsUnknown()
    {
        string html = await RenderAsync(null);

        Assert.Equal(8, html.Split(_unknownClass).Length - 1);
        Assert.DoesNotContain(_earnedClass, html);
    }

    /// <summary>
    /// Checks the count-only save preview and a later refresh with a readable sheet and complete ownership.
    /// </summary>
    /// <returns>Completion after the same strip has rendered both states.</returns>
    [Fact]
    public async Task SavedRunKeepsEightSlotsAndRecoversWhenArtworkAppears()
    {
        DirectoryInfo root = Directory.CreateTempSubdirectory();
        try
        {
            BadgeActivator activator = new();
            ServiceCollection services = new();
            services.AddLogging();
            services.AddSingleton<IComponentActivator>(activator);
            services.AddSingleton<IStringLocalizer<TrackerResources>>(new BadgeLocalizer());
            await using ServiceProvider provider = services.BuildServiceProvider();
            await using HtmlRenderer renderer = new(provider, provider.GetRequiredService<ILoggerFactory>());
            await renderer.Dispatcher.InvokeAsync(async () =>
            {
                Dictionary<string, object?> parameters = new()
                {
                    [nameof(GymBadgeProgress.GameRoot)] = root.FullName,
                    [nameof(GymBadgeProgress.FullHeading)] = true,
                    [nameof(GymBadgeProgress.ReportedCount)] = 2
                };
                var view = await renderer.RenderComponentAsync<GymBadgeProgress>(ParameterView.FromDictionary(parameters));
                string initial = view.ToHtmlString();
                Assert.Contains("Hoenn badges", initial);
                Assert.Contains("2 / 8", initial);
                Assert.Equal(8, initial.Split(_fallbackIcon).Length - 1);
                Assert.Equal(8, initial.Split(_unknownClass).Length - 1);
                Assert.DoesNotContain(_imageSource, initial);

                string sheet = Path.Combine(root.FullName, _sheetPath);
                Directory.CreateDirectory(Path.GetDirectoryName(sheet)!);
                File.WriteAllBytes(sheet, [1, 2, 3]);
                parameters[nameof(GymBadgeProgress.Badges)] = new[] { true, false, false, true, false, false, false, true };
                await activator.Strip.SetParametersAsync(ParameterView.FromDictionary(parameters));
                string refreshed = view.ToHtmlString();
                Assert.Equal(8, refreshed.Split(_imageSource).Length - 1);
                Assert.Equal(3, refreshed.Split(_earnedClass).Length - 1);
                Assert.Contains("3 / 8", refreshed);
                Assert.DoesNotContain(_unknownClass, refreshed);
            });
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>
    /// Exposes the mounted component to a second parameter update.
    /// </summary>
    private sealed class BadgeActivator : IComponentActivator
    {
        /// <summary>
        /// Gets the strip mounted by this renderer.
        /// </summary>
        internal GymBadgeProgress Strip { get; } = new();

        /// <summary>
        /// Creates child components while retaining the badge strip.
        /// </summary>
        /// <param name="componentType">The requested Blazor component type.</param>
        /// <returns>The component to render.</returns>
        public IComponent CreateInstance(Type componentType)
            => componentType == typeof(GymBadgeProgress) ? Strip : (IComponent)Activator.CreateInstance(componentType)!;
    }

    /// <summary>
    /// Renders the production badge strip with localized names.
    /// </summary>
    /// <param name="badges">The individual ownership flags.</param>
    /// <returns>The rendered strip.</returns>
    private static async Task<string> RenderAsync(IReadOnlyList<bool>? badges)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<IStringLocalizer<TrackerResources>>(new BadgeLocalizer());
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using HtmlRenderer renderer = new(provider, provider.GetRequiredService<ILoggerFactory>());
        Dictionary<string, object?> parameters = new() { [nameof(GymBadgeProgress.Badges)] = badges };
        return await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<GymBadgeProgress>(ParameterView.FromDictionary(parameters))).ToHtmlString());
    }

    /// <summary>
    /// Resolves the production badge resource strings for component tests.
    /// </summary>
    private sealed class BadgeLocalizer : IStringLocalizer<TrackerResources>
    {
        private const string _resourceName = "Ironmon.Tracker.App.Resources.Localization.TrackerResources";
        private readonly ResourceManager _resources = new(_resourceName, typeof(TrackerResources).Assembly);

        /// <summary>
        /// Gets the production text for one resource key.
        /// </summary>
        public LocalizedString this[string name] => new(name, _resources.GetString(name) ?? name);

        /// <summary>
        /// Gets formatted production text for one resource key.
        /// </summary>
        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(this[name].Value, arguments));

        /// <summary>
        /// Returns an empty enumeration because tests request individual resource keys.
        /// </summary>
        /// <param name="includeParentCultures">Whether parent cultures are included.</param>
        /// <returns>An empty resource enumeration.</returns>
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
