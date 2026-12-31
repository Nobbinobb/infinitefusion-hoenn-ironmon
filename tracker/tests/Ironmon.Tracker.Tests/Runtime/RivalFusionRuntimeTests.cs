using System.Diagnostics;
using Ironmon.Tracker.Connection.Obtainability;
using Xunit.Abstractions;

namespace Ironmon.Tracker.Tests.Runtime;

/// <summary>
/// Measures the real bundled-game rival request and verifies native animation completion against a live tracker worker.
/// </summary>
/// <remarks>
/// Initializes the acceptance test with its retained diagnostic output.
/// </remarks>
/// <param name="output">The test diagnostic sink.</param>
public sealed class RivalFusionRuntimeTests(ITestOutputHelper output)
{
    private const string _manifest = "src/load_order.json";
    private const string _outputDirectory = "data/rival-fusion-runtime";
    private const string _entryPoint = "tests/runtime/Starter-Rival-Acceptance.rb";
    private const string _executable = "InfiniteFusion2.exe";
    private const string _gameIni = "Game.ini";
    private const string _dllPattern = "*.dll";
    private const string _configuration = "mkxp.json";
    private const string _gameRootVariable = "IRONMON_TEST_GAME_ROOT";
    private const string _sourceVariable = "IRONMON_SMOKE_SOURCE_ROOT";
    private const string _outputVariable = "IRONMON_SMOKE_OUTPUT_ROOT";
    private const string _portVariable = "IRONMON_RIVAL_TRACKER_PORT";
    private const string _scenarioVariable = "IRONMON_RIVAL_REGRESSIONS";
    private const string _cold = "cold";
    private const string _starterPrepared = "starter-prepared";
    private const string _reconnect = "reconnect";
    private const string _management = "management";
    private const string _restartSignal = "restart-tracker.txt";
    private const string _collectionVariable = "IRONMON_GAMEPLAY_COLLECTION_TEST_MODE";
    private const string _suspended = "suspended";
    private const string _testOrganization = "IronmonRuntimeTests";
    private const string _result = "starter-rival-result.txt";
    private const string _workerTiming = "fusion-worker-timing.txt";
    private const string _animationTiming = "fusion-animation-timing.txt";
    private const string _stdout = "stdout.log";
    private const string _stderr = "stderr.log";
    private const string _diagnostics = "tracker-diagnostics.json";
    private const string _idFormat = "N";
    private const string _trackerVersion = "0.9.0";
    private const string _category = "Category";
    private const string _acceptance = "RivalAcceptance";
    private const string _passed = "Passed";

    /// <summary>
    /// Compares the cold fallback with a starter-prepared request on a fresh tracker and verifies the lab animation.
    /// </summary>
    /// <returns>Completion after the owned native process and tracker listener have stopped.</returns>
    [Fact]
    [Trait(_category, _acceptance)]
    public async Task RivalFusionRoundTripAndAnimationCompleteInBundledGame()
    {
        IReadOnlyList<TrackerDiagnosticEntry> cold = await RunBundledGameAsync(_cold);
        IReadOnlyList<TrackerDiagnosticEntry> prepared = await RunBundledGameAsync(_starterPrepared);
        Assert.Equal(ReadRivalResult(cold, false), ReadRivalResult(prepared, true));
    }

    /// <summary>
    /// Checks the first rival exchange recorded on the real connection and reads the assigned species.
    /// </summary>
    /// <param name="entries">Protocol activity retained by this scenario's tracker.</param>
    /// <param name="starterPrepared">Whether starter selection should have sent preparation before the request.</param>
    /// <returns>The species number returned for the ordered pair.</returns>
    private static int ReadRivalResult(IReadOnlyList<TrackerDiagnosticEntry> entries, bool starterPrepared)
    {
        TrackerDiagnosticEntry requested = Assert.Single(entries, entry => entry.Name == TrackerEvents.RivalFusionRequested);
        IEnumerable<TrackerDiagnosticEntry> preparations = entries.TakeWhile(entry => entry != requested)
            .Where(entry => entry.Name == TrackerEvents.RivalFusionPrepare);
        if (starterPrepared)
        {
            TrackerMessage prepare = TrackerMessageCodec.Deserialize(Assert.Single(preparations).RawValue);
            TrackerMessage request = TrackerMessageCodec.Deserialize(requested.RawValue);
            RivalFusionWorkPayload preparation = TrackerJson.DeserializePayload<RivalFusionWorkPayload>(prepare.Payload);
            RivalFusionWorkPayload work = TrackerJson.DeserializePayload<RivalFusionWorkPayload>(request.Payload);
            Assert.Equal(request.RunId, prepare.RunId);
            Assert.Equal(work.SessionId, preparation.SessionId);
            Assert.True(JsonElement.DeepEquals(TrackerJson.SerializePayload(work.Recipe), TrackerJson.SerializePayload(preparation.Recipe)));
            Assert.Null(preparation.RequestId);
            Assert.Null(preparation.BodyId);
            Assert.Null(preparation.HeadId);
        }
        else
        {
            Assert.Empty(preparations);
        }

        TrackerDiagnosticEntry reply = Assert.Single(entries, entry => entry.Name == TrackerEvents.RivalFusionResult);
        TrackerMessage message = TrackerMessageCodec.Deserialize(reply.RawValue);
        return Assert.IsType<int>(TrackerJson.DeserializePayload<RivalFusionResultPayload>(message.Payload).SpeciesNumber);
    }

    /// <summary>
    /// Restarts a cold tracker on the same port and verifies that the running game prepares the rival before resuming.
    /// </summary>
    /// <returns>Completion after the game and both isolated tracker listeners have stopped.</returns>
    [Fact]
    [Trait(_category, _acceptance)]
    public async Task TrackerRestartPreparesOpeningRivalBeforeGameResumes()
        => await RunBundledGameAsync(_reconnect);

    /// <summary>
    /// Exercises the native tracker run picker, failed Continue recovery and retry with isolated saves.
    /// </summary>
    /// <returns>Completion after the managed title and save scenarios pass in the bundled game.</returns>
    [Fact]
    [Trait(_category, _acceptance)]
    public async Task TrackerRunManagementRecoversFromFailedContinue()
        => await RunBundledGameAsync(_management);

    /// <summary>
    /// Runs one isolated native game and tracker for a rival or run management scenario.
    /// </summary>
    /// <param name="scenario">The native rival or run management scenario to execute.</param>
    /// <returns>The tracker diagnostics from the isolated scenario.</returns>
    private async Task<IReadOnlyList<TrackerDiagnosticEntry>> RunBundledGameAsync(string scenario)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Rival acceptance requires Infinite Fusion's Windows runtime.");

        string sourceRoot = FindSourceRoot();
        string gameRoot = Environment.GetEnvironmentVariable(_gameRootVariable) ?? Directory.GetParent(sourceRoot)!.FullName;
        string runRoot = Path.Combine(sourceRoot, _outputDirectory, Guid.NewGuid().ToString(_idFormat));
        using NativeRuntimeFixture runtime = new(sourceRoot);
        string engineRoot = runtime.DirectoryPath;
        Directory.CreateDirectory(runRoot);
        foreach (string path in Directory.EnumerateFiles(gameRoot, _dllPattern).Concat([Path.Combine(gameRoot, _executable), Path.Combine(gameRoot, _gameIni)]))
            File.Copy(path, Path.Combine(engineRoot, Path.GetFileName(path)));

        string configuration = JsonSerializer.Serialize(new { gameFolder = gameRoot, customScript = Path.Combine(sourceRoot, _entryPoint), vsync = false, frameSkip = false, dataPathOrg = _testOrganization, dataPathApp = Path.GetFileName(runRoot) });
        await File.WriteAllTextAsync(Path.Combine(engineRoot, _configuration), configuration);
        TrackerKnowledgeOptions storage = new(runRoot);
        TrackerDiagnosticsStore diagnostics = new();
        TrackerConnectionState state = new();
        TrackerConnectionOptions options = new(0, _trackerVersion, false, TimeSpan.FromSeconds(5));
        await using TrackerConnectionService service = new(options, diagnostics, state, new TrackerRunState(), new TrackerKnowledgeStore(storage), new AreaDiscoveryStore(storage), new CompletedRunArchive(storage));
        service.Start();
        Assert.True(service.BoundPort > 0);
        ProcessStartInfo start = new(Path.Combine(engineRoot, _executable))
        {
            WorkingDirectory = engineRoot,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.Environment[FusionRecipeServer.PipeEnvironmentVariable] = FusionRecipeServer.PipeNameForPort(service.BoundPort);
        start.Environment[_sourceVariable] = sourceRoot;
        start.Environment[_outputVariable] = runRoot;
        start.Environment[_portVariable] = service.BoundPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
        start.Environment[_collectionVariable] = _suspended;
        start.Environment[_scenarioVariable] = scenario;
        output.WriteLine($"Rival {scenario} acceptance evidence: {runRoot}");
        using Process process = Process.Start(start) ?? throw new InvalidOperationException("The owned rival acceptance runtime did not start.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        try
        {
            if (scenario == _reconnect)
            {
                using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(120));
                while (!File.Exists(Path.Combine(runRoot, _restartSignal)) && !process.HasExited)
                    await Task.Delay(50, timeout.Token);

                if (!process.HasExited)
                {
                    TrackerConnectionOptions reconnectOptions = new(service.BoundPort, _trackerVersion, false, TimeSpan.FromSeconds(5));
                    await service.StopAsync();
                    await using TrackerConnectionService replacement = new(reconnectOptions, diagnostics, new TrackerConnectionState(), new TrackerRunState(), new TrackerKnowledgeStore(storage), new AreaDiscoveryStore(storage), new CompletedRunArchive(storage));
                    replacement.Start();
                    await process.WaitForExitAsync(timeout.Token);
                }
            }
            else
            {
                await process.WaitForExitAsync().WaitAsync(scenario == _management ? TimeSpan.FromMinutes(5) : TimeSpan.FromSeconds(120));
            }
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }

            string standardOutput = await stdout;
            string standardError = await stderr;
            await File.WriteAllTextAsync(Path.Combine(runRoot, _stdout), standardOutput);
            await File.WriteAllTextAsync(Path.Combine(runRoot, _stderr), standardError);
            output.WriteLine(standardOutput);
            output.WriteLine(standardError);
            await File.WriteAllTextAsync(Path.Combine(runRoot, _diagnostics), JsonSerializer.Serialize(diagnostics.Entries));
        }

        string result = File.Exists(Path.Combine(runRoot, _result)) ? await File.ReadAllTextAsync(Path.Combine(runRoot, _result)) : string.Empty;
        output.WriteLine(result);
        Assert.True(process.ExitCode == 0, result);
        Assert.StartsWith(_passed, result);
        if (scenario != _management)
            output.WriteLine(await File.ReadAllTextAsync(Path.Combine(runRoot, _workerTiming)));
        if (scenario == _starterPrepared)
            output.WriteLine(await File.ReadAllTextAsync(Path.Combine(runRoot, _animationTiming)));

        return diagnostics.Entries;
    }

    /// <summary>
    /// Locates the canonical source checkout from the built test assembly.
    /// </summary>
    /// <returns>The ancestor containing the source manifest.</returns>
    private static string FindSourceRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, _manifest)))
                return directory.FullName;
        }

        throw new DirectoryNotFoundException("The Ironmon source checkout was not found.");
    }
}
