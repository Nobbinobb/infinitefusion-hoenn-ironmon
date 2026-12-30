using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Ironmon.Tracker.Connection.Nicknames;
using Ironmon.Tracker.Protocol.Nicknames;

namespace Ironmon.Tracker.App.Nicknames;

/// <summary>
/// Owns the nickname listener independently of the game, navigation and settings dialogs.
/// </summary>
public sealed class NicknameProvider : INicknameExchange, IAsyncDisposable
{
    internal const int InitialPort = 38_522;
    internal const int MinimumPort = 1024;
    internal const string PortUnavailable = "Nickname.Error.PortUnavailable";
    internal const string ReservedPort = "Nickname.Error.Reserved";
    internal const string InvalidPort = "Nickname.Error.Port";
    internal const string LoadError = "Nickname.Error.Load";
    internal const string SaveError = "Nickname.Error.Save";

    private readonly NicknameListener _listener = new();
    private readonly SemaphoreSlim _changes = new(1, 1);
    private readonly NicknameProfileStore _store;
    private NicknameProfile _profile = new();
    private bool _disposed;
    private bool _unreadable;

    /// <summary>
    /// Creates the user-local configuration and subscribes to authenticated app changes.
    /// </summary>
    /// <param name="storage">The tracker profile directory.</param>
    public NicknameProvider(TrackerKnowledgeOptions storage)
    {
        _store = new(storage);
        _listener.Changed += OnConnectionChanged;
    }

    /// <summary>
    /// Reports configuration, listener and client status changes.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Gets whether automatic listening is enabled.
    /// </summary>
    public bool Enabled => _profile.Enabled;

    /// <summary>
    /// Gets whether the loopback socket is actually bound.
    /// </summary>
    public bool Listening => _listener.IsListening;

    /// <summary>
    /// Gets the saved local port or the suggested initial port.
    /// </summary>
    public int Port => _profile.Port == 0 ? InitialPort : _profile.Port;

    /// <summary>
    /// Gets the display name of the currently authenticated client, if present.
    /// </summary>
    public string? ConnectedApp => _listener.ConnectedApp;

    /// <summary>
    /// Gets the last authenticated display name for this pairing, if any.
    /// </summary>
    public string? PairedApp => _profile.AppName;

    /// <summary>
    /// Gets the current preferences and private replacements for this pairing.
    /// </summary>
    public NicknameSettings Settings => _profile.Settings;

    /// <summary>
    /// Gets the local generation used to forget outstanding edits after key rotation.
    /// </summary>
    public int Generation { get; private set; }

    /// <summary>
    /// Gets the localized error key for the latest failed operation, or null on success.
    /// </summary>
    public string? Error { get; private set; }

    /// <summary>
    /// Gets the private setup code for an explicit reveal or copy operation.
    /// </summary>
    /// <returns>The setup code, or null if no listener is available.</returns>
    public string? GetSetupCode()
        => Listening && Enabled ? NicknameProtocol.CreateSetupCode(Port, _profile.Key) : null;

    /// <summary>
    /// Restores the existing listener without requiring a settings visit or game process.
    /// </summary>
    /// <returns>Completion of profile loading and the first binding attempt.</returns>
    public async Task StartAsync()
    {
        await _changes.WaitAsync();
        try
        {
            if (_disposed)
                return;

            _profile = await _store.LoadAsync();
            if (Enabled)
                await _listener.StartAsync(Port, _profile.Key);
        }
        catch (SocketException)
        {
            Error = PortUnavailable;
        }
        catch (Exception error) when (IsStorageFailure(error))
        {
            _unreadable = true;
            Error = LoadError;
        }
        finally
        {
            _changes.Release();
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Requests names from the current pairing, snapshotting the sharing policy before sending.
    /// </summary>
    /// <param name="request">The attempt, member data and target slots.</param>
    /// <param name="cancellationToken">Cancels only this attempt.</param>
    /// <returns>The provider reply for the original pairing, or an unavailable decision.</returns>
    public async Task<NicknameReply> RequestAsync(NicknameRequest request, CancellationToken cancellationToken)
    {
        Task<NicknameReply> reply;
        await _changes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_disposed || !Enabled || request.Generation != Generation)
                return new(NicknameReplyStatus.Unavailable, []);

            reply = _listener.RequestAsync(request, Settings, cancellationToken);
        }
        finally
        {
            _changes.Release();
        }

        return await reply.ConfigureAwait(false);
    }

    /// <summary>
    /// Reports the disposition of proposed names and persists only approved, applied corrections.
    /// </summary>
    /// <param name="completion">The outcome, selected slots and any approved edits.</param>
    /// <param name="cancellationToken">Cancels the operation before settlement.</param>
    /// <returns>Completion of provider notification and any protected profile update.</returns>
    public async Task CompleteAsync(NicknameCompletion completion, CancellationToken cancellationToken)
    {
        if (completion.Generation != Generation || _disposed)
            return;

        if (completion is { Outcome: NicknameCompletion.Applied, Replacements.Length: > 0 })
            await ChangeAsync(profile => Learn(profile, completion), generation: completion.Generation, cancellationToken: cancellationToken).ConfigureAwait(false);

        await _listener.CompleteAsync(completion, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Enables or pauses the listener, keeping credentials and replacements intact.
    /// </summary>
    /// <param name="enabled">Whether to listen now and at subsequent starts.</param>
    /// <returns>Whether the change was saved.</returns>
    public Task<bool> SetEnabledAsync(bool enabled)
        => ChangeAsync(profile => profile with { Enabled = enabled }, reconnect: true);

    /// <summary>
    /// Changes the endpoint without changing the paired key or its replacements.
    /// </summary>
    /// <param name="port">The proposed loopback port.</param>
    /// <returns>Whether the port was accepted and persisted.</returns>
    public Task<bool> SetPortAsync(int port)
    {
        if (_unreadable)
            return Task.FromResult(false);

        if (IsValidPort(port))
            return ChangeAsync(profile => profile with { Port = port }, reconnect: true);

        Error = port == TrackerProtocol.Port ? ReservedPort : InvalidPort;
        Changed?.Invoke();
        return Task.FromResult(false);
    }

    /// <summary>
    /// Persists the local options without sending a game message or restarting a client.
    /// </summary>
    /// <param name="settings">The updated preferences.</param>
    /// <returns>Whether the preferences were saved.</returns>
    public Task<bool> SaveSettingsAsync(NicknameSettings settings)
        => SaveSettingsAsync(settings, Settings, Generation);

    /// <summary>
    /// Revokes access and clears only the rules belonging to the former credential.
    /// </summary>
    /// <returns>Whether the replacement credential was persisted.</returns>
    public Task<bool> ReplaceCodeAsync()
    {
        return ChangeAsync(profile => profile with
        {
            Key = RandomNumberGenerator.GetBytes(NicknameProtocol.KeySize),
            AppName = null,
            Settings = profile.Settings with { Replacements = [] }
        }, reconnect: true, rotate: true);
    }

    /// <summary>
    /// Stops accepting clients and closes the authenticated session on tracker shutdown.
    /// </summary>
    /// <returns>Completion of listener shutdown.</returns>
    public async ValueTask DisposeAsync()
    {
        await _changes.WaitAsync();
        try
        {
            if (_disposed)
                return;

            _disposed = true;
            _listener.Changed -= OnConnectionChanged;
            await _listener.DisposeAsync();
        }
        finally
        {
            _changes.Release();
        }
    }

    /// <summary>
    /// Commits a dialog edit without losing corrections received since that dialog was rendered.
    /// </summary>
    /// <param name="settings">Preferences after editing.</param>
    /// <param name="previous">Preferences displayed before the edit.</param>
    /// <param name="generation">The pairing that owned the edited preferences.</param>
    /// <returns>Whether the edited preferences were saved to the same pairing.</returns>
    internal Task<bool> SaveSettingsAsync(NicknameSettings settings, NicknameSettings previous, int generation)
        => ChangeAsync(profile => profile with { Settings = MergeSettings(previous, settings, profile.Settings) }, generation: generation);

    /// <summary>
    /// Checks the user-selectable port range, excluding the existing game connection.
    /// </summary>
    /// <param name="port">The proposed TCP port.</param>
    /// <returns>Whether the port can be configured.</returns>
    internal static bool IsValidPort(int port)
        => port is >= MinimumPort and <= IPEndPoint.MaxPort && port != TrackerProtocol.Port;

    /// <summary>
    /// Discards an error for a proposed port while preserving any issue on the saved endpoint.
    /// </summary>
    internal void DismissPortError()
    {
        if (Error is InvalidPort or ReservedPort or PortUnavailable)
            Error = Enabled && !Listening ? PortUnavailable : null;
    }

    /// <summary>
    /// Preserves newly learned corrections while giving explicit edits and deletions priority.
    /// </summary>
    /// <param name="previous">The settings shown in the dialog.</param>
    /// <param name="updated">The settings after the user's edit.</param>
    /// <param name="current">The latest persisted preferences for the same pairing.</param>
    /// <returns>The edited preferences and all concurrent changes to untouched replacements.</returns>
    private static NicknameSettings MergeSettings(NicknameSettings previous, NicknameSettings updated, NicknameSettings current)
    {
        if (previous.Replacements == current.Replacements)
            return updated;

        if (previous.Replacements == updated.Replacements)
            return updated with { Replacements = current.Replacements };

        var before = previous.Replacements.ToDictionary(rule => rule.Suggestion, StringComparer.Ordinal);
        var latest = current.Replacements.ToDictionary(rule => rule.Suggestion, StringComparer.Ordinal);
        List<NicknameReplacement> merged = [];
        foreach (NicknameReplacement rule in updated.Replacements)
        {
            latest.Remove(rule.Suggestion, out NicknameReplacement? learned);
            NicknameReplacement? selected = before.GetValueOrDefault(rule.Suggestion) == rule ? learned : rule;
            if (selected is not null)
                merged.Add(selected);
        }

        merged.AddRange(current.Replacements.Where(rule => latest.ContainsKey(rule.Suggestion) && !before.ContainsKey(rule.Suggestion)));
        return updated with { Replacements = [.. merged] };
    }

    /// <summary>
    /// Merges corrections into the latest profile while holding the profile change gate.
    /// </summary>
    /// <param name="profile">The latest saved settings.</param>
    /// <param name="completion">Confirmed replacements from an applied request.</param>
    /// <returns>The updated profile, or the original after opt-out.</returns>
    private static NicknameProfile Learn(NicknameProfile profile, NicknameCompletion completion)
    {
        if (!profile.Enabled || profile.Settings.Memory == NicknameMemory.Never)
            return profile;

        var rules = profile.Settings.Replacements;
        foreach (NicknameReplacement edit in completion.Replacements)
        {
            if (!edit.CanSave())
                continue;

            NicknameReplacement? old = rules.FirstOrDefault(rule => rule.Suggestion == edit.Suggestion);
            if (old != edit)
                rules = old is null ? rules.Add(edit) : rules.Replace(old, edit);
        }

        return profile with { Settings = profile.Settings with { Replacements = rules } };
    }

    /// <summary>
    /// Serializes connection changes and profile writes so an old callback cannot undo a revocation.
    /// </summary>
    /// <param name="update">Creates a new snapshot from the latest committed profile.</param>
    /// <param name="reconnect">Whether the listener must be updated.</param>
    /// <param name="rotate">Whether the user confirmed replacement of the key.</param>
    /// <param name="generation">Reject stale edits from an older pairing when supplied.</param>
    /// <param name="cancellationToken">Cancels before the profile transaction begins.</param>
    /// <returns>Whether the requested change succeeded.</returns>
    private async Task<bool> ChangeAsync(Func<NicknameProfile, NicknameProfile> update, bool reconnect = false, bool rotate = false, int? generation = null, CancellationToken cancellationToken = default)
    {
        await _changes.WaitAsync(cancellationToken);
        try
        {
            if (_disposed || (_unreadable && !rotate) || (generation.HasValue && generation != Generation))
                return false;

            NicknameProfile next = update(_profile);
            if (reconnect)
            {
                if (next.Enabled)
                {
                    next = await BindAsync(next);
                }
                else
                {
                    await _listener.StopAsync();
                }
            }

            if (next != _profile)
                await _store.SaveAsync(next);

            _profile = next;
            _unreadable = false;
            if (rotate)
                Generation++;

            Error = Enabled && !Listening ? PortUnavailable : null;
            return true;
        }
        catch (SocketException)
        {
            Error = PortUnavailable;
            return false;
        }
        catch (Exception error) when (IsStorageFailure(error))
        {
            Error = SaveError;
            if (reconnect)
                await RestoreListenerAsync();

            return false;
        }
        finally
        {
            _changes.Release();
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Tries the suggested port on first use and falls back to a free port only before setup.
    /// </summary>
    /// <param name="next">The proposed active profile.</param>
    /// <returns>The configuration with the actual listener port.</returns>
    private async Task<NicknameProfile> BindAsync(NicknameProfile next)
    {
        try
        {
            await _listener.StartAsync(next.Port == 0 ? InitialPort : next.Port, next.Key);
        }
        catch (SocketException) when (next.Port == 0)
        {
            await _listener.StartAsync(0, next.Key);
        }

        return next with { Port = _listener.Port };
    }

    /// <summary>
    /// Reverts a listener change when the new pairing could not be saved.
    /// </summary>
    /// <returns>Completion of the rollback attempt.</returns>
    private async Task RestoreListenerAsync()
    {
        if (!Enabled)
        {
            await _listener.StopAsync();
            return;
        }

        try
        {
            await _listener.StartAsync(Port, _profile.Key);
        }
        catch (SocketException)
        {
            await _listener.StopAsync();
        }
    }

    /// <summary>
    /// Records a newly authenticated name for the reconnect state without trusting it as identity.
    /// </summary>
    private void OnConnectionChanged()
    {
        if (ConnectedApp is { } name && name != PairedApp)
        {
            _ = ChangeAsync(profile => ConnectedApp == name ? profile with { AppName = name } : profile);
        }
        else
        {
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Identifies recoverable profile access and Windows protection failures.
    /// </summary>
    /// <param name="error">The failure reported by storage or deserialization.</param>
    /// <returns>Whether settings can report the failure without stopping the tracker.</returns>
    private static bool IsStorageFailure(Exception error)
        => error is IOException or InvalidDataException or UnauthorizedAccessException or CryptographicException or JsonException or COMException or ArgumentException;
}
