using System.Security.Cryptography;
using System.Net;
using Ironmon.ReleaseTool;
using Ironmon.Updater.Infrastructure;

namespace Ironmon.Updater.Tests;

/// <summary>
/// Exercises the independently published signed worker contract without fixture signing keys in production.
/// </summary>
public sealed class StandaloneUpdaterBundleTests
{
    private const string KeyId = "fixture-worker";
    private const string LegacyWorkerVersion = "1.0.0";
    private const string WorkerVersion = "1.2.3";
    private const string NextWorkerVersion = "1.2.4";
    private const string DraftWorkerVersion = "1.2.5";
    private const string Executable = "fixture.exe";
    private const string Candidate = "worker";
    private const string Trust = "trust.json";
    private const string Preferences = "discovery";

    /// <summary>
    /// Verifies an independently signed worker and rejects a replacement binary or mismatched public tag.
    /// </summary>
    [Fact]
    public void SignedWorkerBindsExactBytesAndVersion()
    {
        using var workspace = new TestWorkspace();
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var trust = workspace.PathFor(Trust);
        File.WriteAllBytes(trust, ReleaseJson.Serialize(new Dictionary<string, string> { [KeyId] = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()) }));
        var exe = workspace.PathFor(Executable);
        File.WriteAllBytes(exe, [1, 2, 3]);
        var candidate = workspace.PathFor(Candidate);
        StandaloneUpdaterBundle.Create(candidate, exe, WorkerVersion);
        var secret = key.ExportPkcs8PrivateKey();
        try
        {
            ReleaseSigning.SignWorker(candidate, trust, KeyId, secret);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }

        var manifest = StandaloneUpdaterBundle.Verify(candidate, trust, true);
        var signature = File.ReadAllBytes(PlainPaths.Child(candidate, StandaloneUpdater.SignatureName));
        var verifier = new ReleaseVerifier(ReleaseBundle.ReadTrust(trust));
        var evidence = new ReleaseEvidence(manifest, signature, []);
        Assert.Equal(WorkerVersion, StandaloneUpdater.ReadVerified(verifier, evidence, WorkerVersion).Version);
        Assert.Throws<InvalidDataException>(() => StandaloneUpdater.ReadVerified(verifier, evidence, NextWorkerVersion));

        File.WriteAllBytes(PlainPaths.Child(candidate, StandaloneUpdater.ExecutableName), [3, 2, 1]);
        Assert.Throws<InvalidDataException>(() => StandaloneUpdaterBundle.Verify(candidate, trust, true));
    }

    /// <summary>
    /// Switches updater channels, promotes an exact test worker, and rejects a replayed older stable worker.
    /// </summary>
    [Fact]
    public async Task NewWorkerCanLaunchTheSameReleaseWithoutChangingTheGameOrTracker()
    {
        using var workspace = new TestWorkspace();
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var verifier = new ReleaseVerifier(new Dictionary<string, byte[]> { [KeyId] = key.ExportSubjectPublicKeyInfo() });
        var legacyTag = StandaloneUpdater.TagPrefix + LegacyWorkerVersion;
        var stableTag = ReleaseProtocol.StandaloneUpdaterTagPrefix + WorkerVersion;
        var testTag = ReleaseProtocol.StandaloneUpdaterTagPrefix + NextWorkerVersion;
        byte[] legacy = [1, 2, 3];
        byte[] stable = [4, 5, 6];
        byte[] test = [7, 8, 9];
        var legacyRelease = new { tag_name = legacyTag, draft = false, prerelease = true };
        var stableRelease = new { tag_name = stableTag, draft = false, prerelease = false };
        var testRelease = new { tag_name = testTag, draft = false, prerelease = true };
        var draftRelease = new { tag_name = ReleaseProtocol.StandaloneUpdaterTagPrefix + DraftWorkerVersion, draft = true, prerelease = true };
        var feed = new[] { legacyRelease };
        using var transport = new ReleaseHttpClient(new Handler(uri =>
        {
            if (uri.AbsoluteUri == ReleaseProtocol.ReleaseListUrl)
                return ReleaseJson.Serialize(feed);

            var (version, binary) = uri.Segments[^2].TrimEnd('/') switch
            {
                var tag when tag == legacyTag => (LegacyWorkerVersion, legacy),
                var tag when tag == stableTag => (WorkerVersion, stable),
                var tag when tag == testTag => (NextWorkerVersion, test),
                _ => throw new InvalidOperationException()
            };
            var worker = new StandaloneUpdaterManifest(StandaloneUpdater.DocumentType, 1, ReleaseProtocol.Repository, version, binary.Length, TransactionStorage.Hash(binary));
            var manifest = ReleaseJson.Serialize(worker);
            return uri.Segments[^1] switch
            {
                StandaloneUpdater.ManifestName => manifest,
                StandaloneUpdater.SignatureName => SignDescriptor(key, manifest),
                StandaloneUpdater.ExecutableName => binary,
                _ => throw new InvalidOperationException()
            };
        }), TimeProvider.System);
        var downloads = new ReleaseDownloadStore(workspace.PathFor(Candidate), transport);
        var defaultUpdater = new StandaloneUpdater(transport, verifier, downloads);
        var preferences = workspace.PathFor(Preferences);
        var discovery = new ReleaseDiscovery(transport, verifier, preferences);
        var updater = new StandaloneUpdater(transport, verifier, downloads, discovery);
        var target = new StandaloneUpdateTarget(workspace.Root, SignedReleaseFixture.VersionB, TransactionStorage.Hash([7]));
        var launched = new List<byte[]>();

        var recordLaunch = (System.Diagnostics.ProcessStartInfo start) =>
        {
            Assert.Equal(target, StandaloneUpdateTarget.ReadArguments([.. start.ArgumentList]));
            launched.Add(File.ReadAllBytes(start.FileName));
        };

        await defaultUpdater.LaunchAsync(target, recordLaunch, CancellationToken.None);
        feed = [legacyRelease with { prerelease = false }];
        await defaultUpdater.LaunchAsync(target, recordLaunch, CancellationToken.None);
        feed = [testRelease, legacyRelease, stableRelease, draftRelease];
        await discovery.SetIncludeTestReleasesAsync(true);
        await updater.LaunchAsync(target, recordLaunch, CancellationToken.None);

        await discovery.SetIncludeTestUpdaterReleasesAsync(true);
        await discovery.SetIncludeTestReleasesAsync(false);
        var restarted = new ReleaseDiscovery(transport, verifier, preferences);
        Assert.False(restarted.IncludeTestReleases);
        Assert.True(restarted.IncludeTestUpdaterReleases);
        var restartedUpdater = new StandaloneUpdater(transport, verifier, downloads, restarted);
        await restartedUpdater.LaunchAsync(target, recordLaunch, CancellationToken.None);

        await restarted.SetIncludeTestUpdaterReleasesAsync(false);
        await restartedUpdater.LaunchAsync(target, recordLaunch, CancellationToken.None);
        feed = [testRelease with { prerelease = false }, stableRelease, legacyRelease];
        var testedBytes = test;
        test = [10, 11, 12];
        await Assert.ThrowsAsync<InvalidDataException>(() => restartedUpdater.LaunchAsync(target, recordLaunch, CancellationToken.None));
        test = testedBytes;
        await restartedUpdater.LaunchAsync(target, recordLaunch, CancellationToken.None);

        feed = [stableRelease, legacyRelease];
        await Assert.ThrowsAsync<InvalidDataException>(() => restartedUpdater.LaunchAsync(target, recordLaunch, CancellationToken.None));
        Assert.Collection(launched, bytes => Assert.Equal(legacy, bytes), bytes => Assert.Equal(legacy, bytes), bytes => Assert.Equal(stable, bytes), bytes => Assert.Equal(test, bytes),
            bytes => Assert.Equal(stable, bytes), bytes => Assert.Equal(test, bytes));
    }

    /// <summary>
    /// Signs one exact descriptor with ephemeral test trust.
    /// </summary>
    /// <param name="key">The fixture's ephemeral signing key.</param>
    /// <param name="descriptor">The exact worker descriptor payload.</param>
    /// <returns>The detached signature document.</returns>
    private static byte[] SignDescriptor(ECDsa key, byte[] descriptor)
    {
        var signature = key.SignData(descriptor, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return ReleaseJson.Serialize(new ReleaseSignatures(ReleaseProtocol.SignatureDocument, 1, [new ReleaseSignature(KeyId, ReleaseProtocol.Algorithm, Convert.ToBase64String(signature))]));
    }

    /// <summary>
    /// Supplies worker discovery and downloads without calling GitHub.
    /// </summary>
    /// <remarks>
    /// Constructs a handler for the current fixture release.
    /// </remarks>
    /// <param name="read">The bounded response for the requested URI.</param>
    private sealed class Handler(Func<Uri, byte[]> read) : HttpMessageHandler
    {
        /// <summary>
        /// Returns the requested fixture bytes in an HTTP response.
        /// </summary>
        /// <param name="request">The actual request generated by the release client.</param>
        /// <param name="cancellationToken">The caller's cancellation token.</param>
        /// <returns>The fixture response.</returns>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(read(request.RequestUri!)) });
    }
}
