using System.Text.Json;
using Ironmon.Updater.Core;

namespace Ironmon.Updater.Infrastructure;

/// <summary>
/// Performs non-blocking release discovery with an explicit test opt-in, authenticated caching, and monotonic channel observations.
/// </summary>
public sealed partial class ReleaseDiscovery : IUpdateReleaseProvider, IDisposable
{
    private const string CacheName = "discovery.json";
    private const string DraftProperty = "draft";
    private const string PrereleaseProperty = "prerelease";
    private const string TagProperty = "tag_name";
    private const string HtmlProperty = "html_url";
    private const string AssetsProperty = "assets";
    private const string NameProperty = "name";
    private const string DownloadProperty = "browser_download_url";
    private const string TagSegment = "tag/";
    private const string TagPrefix = "v";
    private readonly ReleaseHttpClient _http;
    private readonly ReleaseVerifier _verifier;
    private readonly TimeProvider _clock;
    private readonly string _cachePath;
    private readonly bool _offerOnly;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ReleaseDiscoveryResult? _startupObservation;

    /// <summary>
    /// Creates a discovery client without performing startup I/O or network requests.
    /// </summary>
    /// <param name="http">The bounded public release transport.</param>
    /// <param name="verifier">The independently configured updater trust.</param>
    /// <param name="cacheDirectory">The caller-owned user cache outside the game.</param>
    /// <param name="clock">The cache and retry clock.</param>
    public ReleaseDiscovery(ReleaseHttpClient http, ReleaseVerifier verifier, string cacheDirectory, TimeProvider? clock = null)
        : this(http, verifier, cacheDirectory, false, clock)
    {
    }

    /// <summary>
    /// Creates discovery for a tracker that delegates installation review to an independent updater.
    /// </summary>
    /// <param name="http">The bounded public release transport.</param>
    /// <param name="verifier">The independently configured updater trust.</param>
    /// <param name="cacheDirectory">The caller-owned user cache outside the game.</param>
    /// <param name="offerOnly">Whether discovery understands only the stable release offer fields.</param>
    /// <param name="clock">The cache and retry clock.</param>
    public ReleaseDiscovery(ReleaseHttpClient http, ReleaseVerifier verifier, string cacheDirectory, bool offerOnly, TimeProvider? clock = null)
    {
        _http = http;
        _verifier = verifier;
        _clock = clock ?? TimeProvider.System;
        _offerOnly = offerOnly;
        _cachePath = PlainPaths.Child(PlainPaths.Full(cacheDirectory), CacheName);
        _testCachePath = PlainPaths.Child(PlainPaths.Full(cacheDirectory), TestCacheName);
        _preferencesPath = PlainPaths.Child(PlainPaths.Full(cacheDirectory), PreferencesName);
        _updaterPreferencesPath = PlainPaths.Child(PlainPaths.Full(cacheDirectory), UpdaterPreferencesName);
        IncludeTestReleases = ReadPreferences(_preferencesPath);
        IncludeTestUpdaterReleases = ReadPreferences(_updaterPreferencesPath);
    }

    /// <summary>
    /// Bridges authenticated discovery to the tracker-independent startup probe.
    /// </summary>
    /// <param name="cancellationToken">The caller cancellation token.</param>
    /// <returns>The latest authenticated target, or null when checking is unavailable.</returns>
    public async Task<UpdateRelease?> GetLatestAsync(CancellationToken cancellationToken)
    {
        var result = await CheckAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (result.Release is null)
            return null;

        var manifest = _verifier.Verify(result.Release.Manifest, result.Release.Signatures);
        return new UpdateRelease(ReleaseProtocol.ParseVersion(manifest.IronmonVersion), manifest.Game.PreferredCommit);
    }

    /// <summary>
    /// Revalidates the authenticated cache once per process startup or on explicit manual request while respecting server rate limits.
    /// </summary>
    /// <param name="manual">Whether to refresh this process's completed observation.</param>
    /// <param name="cancellationToken">The caller cancellation token.</param>
    /// <returns>A non-fatal availability observation; caller cancellation still propagates.</returns>
    public async Task<ReleaseDiscoveryResult> CheckAsync(bool manual = false, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!manual && _startupObservation is not null)
                return _startupObservation;

            var now = _clock.GetUtcNow();
            DiscoveryCache? cache = null;
            try
            {
                cache = ReadCache();
                var previous = cache?.Release is null ? null : ReadIdentity(cache.Release);
                if (cache is not null && (cache.SchemaVersion != 1 || cache.HighestSequence != (previous?.ReleaseSequence ?? 0)))
                    throw new InvalidDataException(UpdaterText.ReleaseDiscoveryTheReleaseCacheWatermarkDoesNotMatchItsAuthenticated);

                if (cache?.RetryAt > now)
                    return Observe(new ReleaseDiscoveryResult(null, now, cache.RetryAt, UpdaterText.ReleaseDiscoveryReleaseCheckingIsTemporarilyRateLimited));

                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                deadline.CancelAfter(TimeSpan.FromSeconds(10));
                var endpoint = IncludeTestReleases ? ReleaseProtocol.ReleaseListUrl : ReleaseProtocol.LatestReleaseUrl;
                var response = await _http.ReadAsync(new Uri(endpoint), ReleaseJson.ManifestLimit, cache?.ETag, deadline.Token).ConfigureAwait(false);
                ReleaseEvidence evidence;
                bool testRelease;
                if (response.NotModified)
                {
                    evidence = cache?.Release ?? throw new InvalidDataException(UpdaterText.ReleaseDiscoveryAConditionalReleaseResponseHasNoAuthenticatedCachedRelease);
                    testRelease = cache.IsTestRelease;
                }
                else
                {
                    var (version, isTestRelease) = ReadDiscoveryIdentity(response.Bytes);
                    testRelease = isTestRelease;
                    var manifest = await _http.ReadAsync(new Uri(ReleaseProtocol.AssetUrl(version, ReleaseProtocol.ManifestName)), ReleaseJson.ManifestLimit, cancellationToken: deadline.Token).ConfigureAwait(false);
                    var signature = await _http.ReadAsync(new Uri(ReleaseProtocol.AssetUrl(version, ReleaseProtocol.SignatureName)), ReleaseJson.SignatureLimit, cancellationToken: deadline.Token).ConfigureAwait(false);
                    evidence = new ReleaseEvidence(manifest.Bytes, signature.Bytes, []);
                    ReadIdentity(evidence, version);
                }

                var verified = ReadIdentity(evidence);
                if (previous is not null && (verified.ReleaseSequence < previous.ReleaseSequence || ReleaseProtocol.ParseVersion(verified.IronmonVersion) < ReleaseProtocol.ParseVersion(previous.IronmonVersion) || verified.ReleaseSequence == previous.ReleaseSequence && TransactionStorage.Hash(evidence.Manifest) != TransactionStorage.Hash(cache!.Release!.Manifest)))
                    throw new InvalidDataException(UpdaterText.ReleaseDiscoveryTheReleaseFeedAttemptedToRollBackOrReplace);

                var next = new DiscoveryCache(1, now, response.ETag ?? cache?.ETag, null, verified.ReleaseSequence, evidence, testRelease);
                Save(next);
                return Observe(new ReleaseDiscoveryResult(evidence, now, null, null, testRelease));
            }
            catch (ReleaseRateLimitException error)
            {
                try
                {
                    Save(new DiscoveryCache(1, cache?.CheckedAt ?? DateTimeOffset.MinValue, cache?.ETag, error.RetryAt, cache?.HighestSequence ?? 0, cache?.Release, cache?.IsTestRelease ?? false));
                }
                catch (Exception storageError) when (storageError is IOException or UnauthorizedAccessException)
                {
                    return Observe(new ReleaseDiscoveryResult(null, now, error.RetryAt, storageError.Message));
                }

                return Observe(new ReleaseDiscoveryResult(null, now, error.RetryAt, error.Message));
            }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested && error is IOException or InvalidDataException or HttpRequestException or JsonException or FormatException or OperationCanceledException or System.Security.Cryptography.CryptographicException or ArgumentException or InvalidOperationException or KeyNotFoundException or UnauthorizedAccessException)
            {
                var message = error is HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound }
                    ? UpdaterText.ReleaseDiscoveryNoPubliclyAccessibleIronmonReleaseWasFoundCheckThat
                    : error is HttpRequestException or OperationCanceledException
                        ? UpdaterText.ReleaseDiscoveryTheReleaseServiceCouldNotBeReachedCheckYour
                        : error.Message;
                return Observe(new ReleaseDiscoveryResult(null, now, null, message));
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Validates only the needed public GitHub fields while allowing unrelated API metadata to evolve.
    /// </summary>
    /// <param name="bytes">The bounded API document.</param>
    /// <param name="allowTestRelease">Whether explicit installer selection or the tracker testing opt-in may accept a published prerelease.</param>
    /// <returns>The canonical version attached to the fixed repository release.</returns>
    internal static string ValidateApi(byte[] bytes, bool allowTestRelease = false)
    {
        ReleaseJson.Validate(bytes, ReleaseJson.ManifestLimit);
        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;
        var tag = root.GetProperty(TagProperty).GetString() ?? throw new InvalidDataException(UpdaterText.ReleaseDiscoveryTheReleaseTagIsMissing);
        if (root.GetProperty(DraftProperty).GetBoolean() || (!allowTestRelease && root.GetProperty(PrereleaseProperty).GetBoolean()) || !tag.StartsWith(TagPrefix, StringComparison.Ordinal) || root.GetProperty(HtmlProperty).GetString() != ReleaseProtocol.ReleaseBaseUrl + TagSegment + tag)
            throw new InvalidDataException(UpdaterText.ReleaseDiscoveryOnlyPublishedStableReleasesFromTheFixedRepositoryAre);

        var version = tag[TagPrefix.Length..];
        ReleaseProtocol.ParseVersion(version);
        var assets = root.GetProperty(AssetsProperty).EnumerateArray().ToArray();
        if (assets.Length > 256 || assets.Select(asset => asset.GetProperty(NameProperty).GetString()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != assets.Length)
            throw new InvalidDataException(UpdaterText.ReleaseDiscoveryThePublicReleaseAssetNamesAreAmbiguous);

        foreach (var name in new[] { ReleaseProtocol.ManifestName, ReleaseProtocol.SignatureName })
        {
            var matching = assets.Where(asset => asset.GetProperty(NameProperty).GetString() == name).ToArray();
            if (matching.Length != 1 || matching[0].GetProperty(DownloadProperty).GetString() != ReleaseProtocol.AssetUrl(version, name))
                throw new InvalidDataException(UpdaterText.ReleaseDiscoveryTheReleaseIsMissingItsRepositoryBoundManifestOr);
        }

        return version;
    }

    /// <summary>
    /// Creates explicit installation or update selection without sharing the latest-release rollback watermark.
    /// </summary>
    /// <returns>A catalog using the same fixed transport and independently configured trust.</returns>
    public SetupReleaseCatalog CreateSetupCatalog()
        => new(_http, _verifier, _offerOnly);

    /// <summary>
    /// Reads the authenticated identity used to enforce the existing channel watermark.
    /// </summary>
    /// <param name="evidence">The signed release evidence.</param>
    /// <param name="expectedVersion">The known version from public discovery, when available.</param>
    /// <returns>The stable display version and signed sequence.</returns>
    private ReleaseOffer ReadIdentity(ReleaseEvidence evidence, string? expectedVersion = null)
    {
        if (_offerOnly)
            return _verifier.VerifyOffer(evidence, expectedVersion);

        var release = _verifier.Verify(evidence.Manifest, evidence.Signatures, expectedVersion is null ? null : TagPrefix + expectedVersion);
        return new ReleaseOffer(release.IronmonVersion, release.ReleaseSequence, release.Assets.Single(asset => asset.Role == ReleaseProtocol.NotesRole));
    }

    /// <summary>
    /// Records the one automatic observation while allowing explicit checks to refresh it.
    /// </summary>
    /// <param name="result">The completed observation.</param>
    /// <returns>The supplied observation.</returns>
    private ReleaseDiscoveryResult Observe(ReleaseDiscoveryResult result)
    {
        _startupObservation = result;
        return result;
    }

    /// <summary>
    /// Persists a complete checked cache generation without placing mutable cache data in the game directory.
    /// </summary>
    /// <param name="cache">The complete cache state.</param>
    private void Save(DiscoveryCache cache)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(CachePath)!);
        TransactionStorage.WriteDurable(CachePath, ReleaseJson.Serialize(cache));
    }

    /// <summary>
    /// Reauthenticates optional cached observations and lets a damaged cache recover through fresh signed discovery.
    /// </summary>
    /// <returns>The trusted cached generation, or null when it cannot be used.</returns>
    private DiscoveryCache? ReadCache()
    {
        try
        {
            if (!File.Exists(CachePath))
                return null;

            var cache = ReleaseJson.Parse<DiscoveryCache>(TransactionStorage.ReadBytes(CachePath), 4 * ReleaseJson.ManifestLimit);
            var manifest = cache.Release is null ? null : ReadIdentity(cache.Release);
            if (cache.SchemaVersion != 1 || cache.HighestSequence != (manifest?.ReleaseSequence ?? 0))
                return manifest is null ? null : new DiscoveryCache(1, DateTimeOffset.MinValue, null, null, manifest.ReleaseSequence, cache.Release, cache.IsTestRelease);

            return cache;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or FormatException or System.Security.Cryptography.CryptographicException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Releases the request serialization gate; the transport remains owned by its caller.
    /// </summary>
    public void Dispose()
        => _gate.Dispose();

    /// <summary>
    /// Stores the signed high-water observation and conditional-request metadata.
    /// </summary>
    /// <remarks>
    /// Constructs one cache generation; its embedded release is reauthenticated on every new process startup.
    /// </remarks>
    /// <param name="SchemaVersion">The cache schema.</param>
    /// <param name="CheckedAt">The last successful request time.</param>
    /// <param name="ETag">The API entity tag.</param>
    /// <param name="RetryAt">The server retry boundary.</param>
    /// <param name="HighestSequence">The sequence of the authenticated highest observation.</param>
    /// <param name="Release">The exact signed highest observed release.</param>
    /// <param name="IsTestRelease">Whether the cached target was advertised as a prerelease.</param>
    private sealed record DiscoveryCache(int SchemaVersion, DateTimeOffset CheckedAt, string? ETag, DateTimeOffset? RetryAt, long HighestSequence, ReleaseEvidence? Release, bool IsTestRelease = false);
}

/// <summary>
/// Reports release availability independently of tracker startup and gameplay.
/// </summary>
/// <remarks>
/// Constructs a completed non-fatal check result.
/// </remarks>
/// <param name="Release">The authenticated release evidence, if available.</param>
/// <param name="CheckedAt">The observation time.</param>
/// <param name="RetryAt">The earliest permitted retry after rate limiting.</param>
/// <param name="Error">The check failure for optional display or diagnostics.</param>
/// <param name="IsTestRelease">Whether the discovered target is a published prerelease.</param>
public sealed record ReleaseDiscoveryResult(ReleaseEvidence? Release, DateTimeOffset CheckedAt, DateTimeOffset? RetryAt, string? Error, bool IsTestRelease = false);
