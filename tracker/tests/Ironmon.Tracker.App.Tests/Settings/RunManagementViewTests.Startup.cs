using System.IO.Pipelines;
using System.Reflection;
using Ironmon.Tracker.App.Components.Common.Sprites;
using Ironmon.Tracker.App.Components.Pages;
using Ironmon.Tracker.Connection.Areas;
using Ironmon.Tracker.Connection.Diagnostics;
using Ironmon.Tracker.Connection.Knowledge;
using Ironmon.Tracker.Connection.Transport;
using Ironmon.Tracker.Protocol.Connection;
using Ironmon.Tracker.Protocol.Transport;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace Ironmon.Tracker.App.Tests.Settings;

/// <summary>
/// Exercises the real run picker, request serializer and connection state across startup.
/// </summary>
public sealed partial class RunManagementViewTests
{
    private const string _fileA = "File A";
    private const string _fileB = "File B";
    private const string _oldRevision = "old";
    private const string _revision = "committed";
    private const string _menu = "live-menu";
    private const string _version = "test";
    private const string _session = "session";
    private const string _other = "other";
    private const string _continue = "ContinueAsync";
    private const string _cancel = "CancelContinue";
    private const string _next = "Next";
    private const string _cached = "cached";
    private const string _queued = "queued";
    private const string _draft = "draft";
    private const string _missing = "missing";
    private const string _timeout = "_waitingSince";
    private const string _previewDirectory = "save-previews";
    private const string _previewPattern = "*.json";
    private const BindingFlags _methods = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>
    /// Verifies installation isolation, committed revisions, corruption recovery and removal of stale files.
    /// </summary>
    [Fact]
    public void SavePreviewsAreScopedAndContainOnlyPlayableManualFiles()
    {
        using var root = new TemporaryDirectory();
        TrackerKnowledgeOptions options = new(root.Path);
        TrackerConnectionState state = new(options);
        state.SavePreviews.Replace(root.Path, LiveMenu([Preview(_fileA, _oldRevision), Preview(_fileB), Preview(AutoSlot, manual: false), new() { Slot = _other, Manual = true }]));
        state.SavePreviews.Update(root.Path, Preview(_fileA));
        state.SavePreviews.Replace(root.Path, new() { State = RunManagementProtocol.StartingState });
        TrackerConnectionState fresh = new(options);
        Assert.Empty(fresh.SavePreviews.Read(Path.Combine(root.Path, _other)));
        var files = fresh.SavePreviews.Read(root.Path.ToLowerInvariant() + Path.DirectorySeparatorChar);
        Assert.Equal([_fileA, _fileB], files.Select(slot => slot.Slot));
        Assert.Equal(_revision, files[0].Revision);
        string file = Assert.Single(Directory.GetFiles(Path.Combine(root.Path, _previewDirectory), _previewPattern));
        Assert.DoesNotContain(_menu, File.ReadAllText(file));
        File.WriteAllText(file, _other);
        TrackerConnectionState recovered = new(options);
        Assert.Empty(recovered.SavePreviews.Read(root.Path));
        recovered.SavePreviews.Replace(root.Path, LiveMenu([Preview(_fileB)]));
        Assert.Equal(_fileB, Assert.Single(new TrackerConnectionState(options).SavePreviews.Read(root.Path)).Slot);
        recovered.SavePreviews.Replace(root.Path, LiveMenu([]));
        Assert.Empty(new TrackerConnectionState(options).SavePreviews.Read(root.Path));
    }

    /// <summary>
    /// Checks deferred actions against actual serialized commands after a cold tracker restart.
    /// </summary>
    /// <param name="scenario">The change between the cached display and the live menu.</param>
    /// <returns>Completion after the next tracker request has been checked.</returns>
    [Theory]
    [InlineData(_continue)]
    [InlineData(_cancel)]
    [InlineData(_oldRevision)]
    [InlineData(_other)]
    [InlineData(_session)]
    [InlineData(_draft)]
    [InlineData(_missing)]
    [InlineData(_timeout)]
    public async Task CachedContinueRequiresTheSameLiveFileAndSession(string scenario)
    {
        using var root = new TemporaryDirectory();
        FieldInfo preferences = typeof(Preferences).GetFields(BindingFlags.Static | BindingFlags.NonPublic).Single(field => typeof(IPreferences).IsAssignableFrom(field.FieldType));
        object? original = preferences.GetValue(null);
        preferences.SetValue(null, new TrackerGameLauncherTests.StartupPreferences());
        try
        {
            TrackerKnowledgeOptions storage = new(root.Path);
            new TrackerConnectionState(storage).SavePreviews.Update(root.Path, Preview(_fileA));
            TrackerConnectionState state = new(storage);
            state.Publish(TrackerConnectionStatus.Waiting);
            TrackerGameLauncher launcher = new(() => root.Path, _ => false, (_, _) => throw new InvalidOperationException(), () => throw new InvalidOperationException());
            Pipe pipe = new(new PipeOptions(useSynchronizationContext: false));
            using TrackerMessageReader reader = new(pipe.Reader.AsStream());
            await using TrackerMessageWriter writer = new(pipe.Writer.AsStream());
            using TrackerRequestSession session = new(new TrackerDiagnosticsStore());
            session.Connect(writer);
            TrackerRequestClient requests = new(session, new(0, _version, false, TimeSpan.FromSeconds(2)), state, new AreaDiscoveryStore(storage));
            CapturingActivator activator = new();
            ServiceCollection services = new();
            services.AddLogging();
            services.AddSingleton<Microsoft.JSInterop.IJSRuntime, SettingsJsRuntime>();
            services.AddSingleton(state);
            services.AddSingleton<PokemonSpriteDialogService>();
            services.AddSingleton(requests);
            services.AddSingleton<IComponentActivator>(activator);
            services.AddSingleton<IStringLocalizer<TrackerResources>>(new ViewLocalizer());
            await using ServiceProvider provider = services.BuildServiceProvider();
            await using HtmlRenderer renderer = new(provider, provider.GetRequiredService<ILoggerFactory>());
            await renderer.Dispatcher.InvokeAsync(async () =>
            {
                var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(TrackerPlayPage.Launcher)] = launcher });
                var view = await renderer.RenderComponentAsync<TrackerPlayPage>(parameters);
                TrackerPlayPage page = activator.Page!;
                Assert.Contains("Last known save", view.ToHtmlString());
                Assert.Contains("Continue", view.ToHtmlString());
                if (scenario == _draft)
                {
                    typeof(TrackerPlayPage).GetMethod(BeginNewMethod, _methods)!.Invoke(page, null);
                    Render(page);
                    Assert.Contains("choice-bar", view.ToHtmlString());
                    typeof(TrackerPlayPage).GetMethod(_next, _methods)!.Invoke(page, null);
                    Render(page);
                    Assert.DoesNotContain(_fileA, view.ToHtmlString());
                    Assert.Contains("Waiting for game", view.ToHtmlString());
                }
                else
                {
                    GameSaveSlotPayload cached = Assert.Single(state.SavePreviews.Read(root.Path));
                    MethodInfo click = typeof(TrackerPlayPage).GetMethod(_continue, _methods)!;
                    if (scenario == _continue)
                        ExportPreview(_cached, view.ToHtmlString());

                    await (Task)click.Invoke(page, [cached])!;
                    await (Task)click.Invoke(page, [cached])!;
                    Render(page);
                    Assert.Contains("Waiting to load File A", view.ToHtmlString());
                    Assert.Contains("Cancel", view.ToHtmlString());
                    if (scenario == _continue)
                        ExportPreview(_queued, view.ToHtmlString());

                    if (scenario == _cancel)
                        typeof(TrackerPlayPage).GetMethod(_cancel, _methods)!.Invoke(page, null);
                }

                state.Publish(TrackerConnectionStatus.Handshaking);
                string installation = scenario == _other ? Path.Combine(root.Path, _other) : root.Path;
                GameHandshakePayload game = new(_version, _version, false, false, installation, null, null) { SessionId = _session, ManagementProtocolVersion = RunManagementProtocol.Version };
                state.Publish(TrackerConnectionStatus.Connected, game);
                using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(8));
                TrackerMessage startup = (await reader.ReadAsync(deadline.Token))!;
                Assert.Equal(RunManagementProtocol.SnapshotCommand, startup.Command);
                Assert.True(session.TryComplete(TrackerMessageFactory.CreateResponse(startup.RequestId!, new GameManagementPayload { State = RunManagementProtocol.StartingState, ProtocolVersion = RunManagementProtocol.Version })));
                TrackerMessage menu = (await reader.ReadAsync(deadline.Token))!;
                Assert.Equal(RunManagementProtocol.SnapshotCommand, menu.Command);
                Assert.DoesNotContain("Game in progress", view.ToHtmlString());
                if (scenario == _session)
                {
                    state.Publish(TrackerConnectionStatus.Waiting);
                    game = new(_version, _version, false, false, installation, null, null) { SessionId = _other, ManagementProtocolVersion = RunManagementProtocol.Version };
                    state.Publish(TrackerConnectionStatus.Connected, game);
                    Assert.True(session.TryComplete(TrackerMessageFactory.CreateResponse(menu.RequestId!, LiveMenu([Preview(_fileA)]))));
                    menu = (await reader.ReadAsync(deadline.Token))!;
                    Assert.Equal(RunManagementProtocol.SnapshotCommand, menu.Command);
                }

                if (scenario == _timeout)
                    Set(page, _timeout, DateTimeOffset.UtcNow.AddMinutes(-1));

                var live = LiveMenu(scenario == _missing ? [Preview(_fileB)] : [Preview(_fileA, scenario == _oldRevision ? _oldRevision : _revision), Preview(_fileB, modified: 42)]);
                Assert.True(session.TryComplete(TrackerMessageFactory.CreateResponse(menu.RequestId!, live)));
                TrackerMessage next = (await reader.ReadAsync(deadline.Token))!;
                if (scenario == _continue)
                {
                    Assert.Equal(RunManagementProtocol.ContinueCommand, next.Command);
                    Assert.DoesNotContain("Waiting to load", view.ToHtmlString());
                    Assert.Contains("Loading File A", view.ToHtmlString());
                    var action = TrackerJson.DeserializePayload<GameManagementRequestPayload>(next.Payload);
                    Assert.Equal(_fileA, action.Slot);
                    Assert.Equal(_menu, action.MenuId);
                    Assert.Equal(_revision, action.Revision);
                    Assert.False(action.Overwrite);
                    Assert.True(session.TryComplete(TrackerMessageFactory.CreateResponse(next.RequestId!, new GameManagementResponsePayload { Accepted = true })));
                    next = (await reader.ReadAsync(deadline.Token))!;
                }

                Assert.Equal(RunManagementProtocol.SnapshotCommand, next.Command);
                Assert.DoesNotContain("Last known save", view.ToHtmlString());
                if (scenario is _oldRevision or _missing)
                    Assert.Contains("This file changed", view.ToHtmlString());

                if (scenario == _timeout)
                    Assert.Contains("Check the game and try again", view.ToHtmlString());

                if (scenario is _draft or _missing)
                    Assert.Contains(_fileB, view.ToHtmlString());
            });
        }
        finally
        {
            preferences.SetValue(null, original);
        }
    }

    /// <summary>
    /// Builds a loadable slot with a controllable identity.
    /// </summary>
    /// <param name="slot">The file name.</param>
    /// <param name="revision">The opaque file revision.</param>
    /// <param name="manual">Whether this is a manual save.</param>
    /// <param name="modified">The modification timestamp in seconds.</param>
    /// <returns>A file preview for the picker.</returns>
    private static GameSaveSlotPayload Preview(string slot, string revision = _revision, bool manual = true, long modified = 1)
        => new() { Slot = slot, Revision = revision, Manual = manual, ModifiedSeconds = modified, Ironmon = true, Loadable = true, Occupied = true, Rules = new(), AttemptNumber = 4 };

    /// <summary>
    /// Wraps live slots in a command-capable menu.
    /// </summary>
    /// <param name="slots">The files reported by the game.</param>
    /// <returns>A current protocol title snapshot.</returns>
    private static GameManagementPayload LiveMenu(IReadOnlyList<GameSaveSlotPayload> slots)
        => new() { State = RunManagementProtocol.TitleScreenState, MenuId = _menu, Slots = slots, ProtocolVersion = RunManagementProtocol.Version };

    /// <summary>
    /// Owns the private tracker data created by one test case.
    /// </summary>
    private sealed class TemporaryDirectory : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory(TestRootName);

        /// <summary>
        /// Gets the temporary installation and data path.
        /// </summary>
        internal string Path => _root.FullName;

        /// <summary>
        /// Removes this case's private tracker data after the renderer closes.
        /// </summary>
        public void Dispose()
            => _root.Delete(true);
    }
}
