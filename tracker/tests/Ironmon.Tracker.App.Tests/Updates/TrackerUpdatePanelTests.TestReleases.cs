using System.Reflection;
using Ironmon.Tracker.App.Components.Updates;
using Ironmon.Updater.Infrastructure;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Tests.Updates;

/// <summary>
/// Exercises the persistent test-update checkbox through the production panel renderer.
/// </summary>
public sealed partial class TrackerUpdatePanelTests
{
    private const string TestReleaseChange = "ChangeTestReleasesAsync";
    private const string TestUpdaterReleaseChange = "ChangeTestUpdaterReleasesAsync";

    /// <summary>
    /// Shows both signed builds during startup and review and hands the exact replacement to the stable updater.
    /// </summary>
    /// <returns>Completion after the recorded standalone launch.</returns>
    [Fact]
    public async Task SameVersionTestBuildShowsBuildNumbersAndPinsTheHandoff()
    {
        using var fixture = new TrackerUpdateTestFixture { IsTestRelease = true };
        await fixture.InstallBuildAsync(1);
        var updater = new RecordedUpdater();
        fixture.UseStandaloneUpdater(updater);
        await fixture.Discovery.SetIncludeTestReleasesAsync(true);
        await fixture.Session.StartAsync();
        Assert.True(fixture.Session.ShowStartupPrompt, fixture.Session.Error);
        await RenderAsync(fixture, async (component, html) =>
        {
            Assert.Contains("Build 1", html());
            Assert.Contains("Build 2", html());
            await fixture.Session.OpenAsync();
            Assert.Contains("Build 1", html());
            Assert.Contains("Build 2", html());
            await InvokeVersionsAsync(component, ToggleVersions);
            Assert.Contains("Ironmon 0.9.0 (build 1)", html());
            Assert.Contains("Ironmon 0.9.0 (build 2)", html());
            await InvokeVersionsAsync(component, ToggleVersions);
            Assert.False(fixture.Session.IncludeTestUpdaterReleases);
            Assert.True(fixture.Session.CanUpdate, fixture.Session.Error);
            await fixture.Session.UpdateAsync();
            Assert.Equal(SignedReleaseFixture.VersionB, updater.Target?.Version);
            Assert.Equal(TransactionStorage.Hash(fixture.Release.Evidence.Manifest), updater.Target?.ManifestSha256);
            Assert.False(fixture.ArchiveStarted.Task.IsCompleted);
        });
    }

    /// <summary>
    /// Exposes the opt-in when stable is current and marks the offered test version after the real checkbox callback.
    /// </summary>
    [Fact]
    public async Task CurrentStableTrackerCanOptIntoAnExplicitlyLabeledTestUpdate()
    {
        using var fixture = new TrackerUpdateTestFixture();
        await fixture.EnableHistoryAsync();
        fixture.CatalogHistory.LatestReleaseIsTest = true;
        fixture.ObservedVersion = SignedReleaseFixture.VersionB;
        await fixture.Session.OpenFromSettingsAsync();
        Assert.Null(fixture.Session.AvailableVersion);
        await RenderAsync(fixture, async (component, html) =>
        {
            Assert.Contains("Include test releases", html());
            Assert.DoesNotContain("Test release</p>", html());
            var change = typeof(TrackerUpdatePanel).GetMethod(TestReleaseChange, BindingFlags.Instance | BindingFlags.NonPublic)!;
            await (Task)change.Invoke(component, [new ChangeEventArgs { Value = true }])!;
            Assert.True(fixture.Session.IncludeTestReleases);
            Assert.Equal(SignedReleaseFixture.VersionC, fixture.Session.AvailableVersion);
            Assert.Contains("Test release", html());
            await InvokeVersionsAsync(component, ToggleVersions);
            Assert.Contains("Latest test release:", html());
            Assert.DoesNotContain("Latest stable: " + SignedReleaseFixture.VersionC, html());
        });
    }

    /// <summary>
    /// Saves the updater opt-in from the actual settings panel while retaining the offered game and tracker release.
    /// </summary>
    [Fact]
    public async Task TestUpdaterCanBeEnabledIndependentlyOfGameTestReleases()
    {
        using var fixture = new TrackerUpdateTestFixture();
        fixture.UseStandaloneUpdater(new RecordedUpdater());
        await fixture.Session.OpenFromSettingsAsync();
        var offeredVersion = fixture.Session.AvailableVersion;
        Assert.NotNull(offeredVersion);

        await RenderAsync(fixture, async (component, html) =>
        {
            Assert.Contains("Use test updater builds", html());
            Assert.False(fixture.Session.IncludeTestUpdaterReleases);
            var change = typeof(TrackerUpdatePanel).GetMethod(TestUpdaterReleaseChange, BindingFlags.Instance | BindingFlags.NonPublic)!;
            await (Task)change.Invoke(component, [new ChangeEventArgs { Value = true }])!;
            Assert.True(fixture.Discovery.IncludeTestUpdaterReleases);
            Assert.False(fixture.Session.IncludeTestReleases);
            Assert.Equal(offeredVersion, fixture.Session.AvailableVersion);
        });
    }
}
