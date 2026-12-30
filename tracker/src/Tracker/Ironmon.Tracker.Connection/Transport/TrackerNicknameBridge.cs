using System.Text.Json;
using System.Threading.Channels;
using Ironmon.Tracker.Connection.Nicknames;

namespace Ironmon.Tracker.Connection.Transport;

/// <summary>
/// Routes nickname attempts and slot decisions for a single negotiated game connection.
/// </summary>
internal sealed class TrackerNicknameBridge : IAsyncDisposable
{
    private const string _sessionIdField = "session_id";
    private const string _suggested = "suggested";
    private const string _pass = "pass";
    private const string _invalid = "invalid";
    private const string _unavailable = "unavailable";
    private const int _maximumAttemptsInReview = 3;
    private readonly INicknameExchange _exchange;
    private readonly string _sessionId;
    private readonly TrackerRequestSession _session;
    private readonly TrackerConnectionState _state;
    private readonly TrackerDiagnosticsStore _diagnostics;
    private readonly Dictionary<string, Attempt> _attempts = [];
    private readonly Channel<bool> _changes = Channel.CreateBounded<bool>(1);
    private readonly CancellationTokenSource _lifetime = new();
    private Task _notifications = Task.CompletedTask;

    /// <summary>
    /// Captures the initial settings before the tracker handshake is sent.
    /// </summary>
    /// <param name="exchange">The paired provider and its preferences.</param>
    /// <param name="sessionId">The game process identity.</param>
    /// <param name="session">The shared game writer.</param>
    /// <param name="state">The tracker view of the current run.</param>
    /// <param name="diagnostics">The store for transport failures.</param>
    internal TrackerNicknameBridge(INicknameExchange exchange, string sessionId, TrackerRequestSession session, TrackerConnectionState state, TrackerDiagnosticsStore diagnostics)
    {
        _exchange = exchange;
        _sessionId = sessionId;
        _session = session;
        _state = state;
        _diagnostics = diagnostics;
        InitialSettings = Snapshot();
    }

    /// <summary>
    /// Gets the game-facing preferences without pairing credentials or the correction table.
    /// </summary>
    internal JsonElement InitialSettings { get; }

    /// <summary>
    /// Subscribes after the game writer connects and reconciles changes made during the handshake.
    /// </summary>
    internal void Connect()
    {
        _exchange.Changed += OnChanged;
        _notifications = PublishChangesAsync(_lifetime.Token);
        OnChanged();
    }

    /// <summary>
    /// Starts a nonblocking request or settles a decision in game message order.
    /// </summary>
    /// <param name="message">The arriving nickname event.</param>
    /// <param name="cancellationToken">Stops settlement when the tracker shuts down.</param>
    /// <returns>Completion of dispatch, without waiting for a provider to suggest names.</returns>
    internal async Task HandleAsync(TrackerMessage message, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(message.RunId) || !IsCurrent(message.RunId)
            || message.Payload.ValueKind != JsonValueKind.Object
            || !message.Payload.TryGetProperty(_sessionIdField, out JsonElement session)
            || session.ValueKind != JsonValueKind.String || session.GetString() != _sessionId)
        {
            return;
        }

        if (message.Event == TrackerEvents.NicknameRequested)
        {
            NicknameRequest request = TrackerJson.DeserializePayload<NicknameRequest>(message.Payload);
            if (request.Id is not { Length: > 0 and <= 32 } || !NicknameMessages.IsValid(request)
                || _attempts.ContainsKey(request.Id) || _attempts.Count >= _maximumAttemptsInReview)
            {
                return;
            }

            NicknameRequest external = request with { Id = Guid.NewGuid().ToString(TrackerProtocol.RequestIdFormat) };
            CancellationTokenSource cancellation = new();
            Attempt attempt = new(external, message.RunId, cancellation, RequestAsync(external, cancellation.Token));
            _attempts.Add(request.Id, attempt);
            attempt.Delivery = DeliverAsync(request.Id, attempt, _lifetime.Token);
            return;
        }

        Decision decision = TrackerJson.DeserializePayload<Decision>(message.Payload);
        if (!string.IsNullOrEmpty(decision.Id) && _attempts.TryGetValue(decision.Id, out Attempt? pending) && pending.RunId == message.RunId)
            await SettleAsync(pending, decision, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Releases the provider slots held by the previous run.
    /// </summary>
    /// <returns>Completion of cancellation and settlement of discarded suggestions.</returns>
    internal async Task CancelAllAsync()
    {
        string[] ids = [.. _attempts.Keys];
        foreach (string id in ids)
            await SettleAsync(_attempts[id], new Decision(id, NicknameCompletion.Cancelled, []), CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// Stops preference updates and cancels outstanding attempts before a writer can be reused.
    /// </summary>
    /// <returns>Completion of all work owned by this connection.</returns>
    public async ValueTask DisposeAsync()
    {
        _exchange.Changed -= OnChanged;
        _changes.Writer.TryComplete();
        await _lifetime.CancelAsync().ConfigureAwait(false);
        await CancelAllAsync().ConfigureAwait(false);
        await _notifications.ConfigureAwait(false);
        _lifetime.Dispose();
    }

    /// <summary>
    /// Signals that the latest settings should be sent without awaiting network IO on the settings page.
    /// </summary>
    private void OnChanged()
        => _changes.Writer.TryWrite(true);

    /// <summary>
    /// Projects only the current game-facing settings.
    /// </summary>
    /// <returns>The payload used both in the handshake and in live changes.</returns>
    private JsonElement Snapshot()
    {
        NicknameSettings settings = _exchange.Settings;
        string? provider = _exchange.ConnectedApp;
        return TrackerJson.SerializePayload(new
        {
            SessionId = _sessionId,
            _exchange.Enabled,
            _exchange.Generation,
            Provider = provider,
            Online = provider is not null,
            settings.AutomaticRequest,
            settings.AutomaticApply,
            settings.RejectInvalid,
            settings.IndividualRerolls,
            settings.AfterStarter,
            settings.AfterPivot,
            settings.SkipIfUnavailable,
            settings.ResponseSeconds,
            settings.Attempts,
            settings.ReviewSeconds,
            settings.Memory,
            settings.UseReplacements
        });
    }

    /// <summary>
    /// Sends the latest changed projection in order for this game session.
    /// </summary>
    /// <param name="cancellationToken">Stops writes when the game disconnects.</param>
    /// <returns>Completion when the session ends.</returns>
    private async Task PublishChangesAsync(CancellationToken cancellationToken)
    {
        JsonElement previous = InitialSettings;
        try
        {
            await foreach (bool _ in _changes.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                JsonElement update = Snapshot();
                if (JsonElement.DeepEquals(previous, update))
                    continue;

                await _session.SendEventAsync(TrackerEvents.NicknameSettings, update, null, cancellationToken).ConfigureAwait(false);
                previous = update;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or TrackerProtocolException)
        {
            _diagnostics.RecordError(exception);
        }
    }

    /// <summary>
    /// Checks that game and run still own the naming operation.
    /// </summary>
    /// <param name="runId">The original game run.</param>
    /// <returns>Whether this game session owns the current active run.</returns>
    private bool IsCurrent(string runId)
    {
        TrackerConnectionSnapshot state = _state.Snapshot;
        return state.Game?.SessionId == _sessionId && state.CurrentState is { IronmonActive: true } current && current.RunId == runId;
    }

    /// <summary>
    /// Converts an unavailable provider into an immediate game response.
    /// </summary>
    /// <param name="request">The attempt with an app-facing identifier.</param>
    /// <param name="cancellationToken">Cancels only this provider request.</param>
    /// <returns>The provider reply or a recoverable failure.</returns>
    private async Task<NicknameReply> RequestAsync(NicknameRequest request, CancellationToken cancellationToken)
    {
        try
        {
            if (_exchange.Enabled && request.Generation == _exchange.Generation && _exchange.ConnectedApp is not null)
                return await _exchange.RequestAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or TrackerProtocolException)
        {
            _diagnostics.RecordError(exception);
        }

        return new(NicknameReplyStatus.Unavailable, []);
    }

    /// <summary>
    /// Awaits one app response off the game reader and sends a correlated result.
    /// </summary>
    /// <param name="id">The local game attempt ID, never sent to the provider.</param>
    /// <param name="attempt">The provider attempt and its originating run.</param>
    /// <param name="cancellationToken">Stops sending when the game disconnects.</param>
    /// <returns>Completion when the result reaches the game or the attempt is discarded.</returns>
    private async Task DeliverAsync(string id, Attempt attempt, CancellationToken cancellationToken)
    {
        NicknameRequest request = attempt.Request;
        try
        {
            NicknameReply reply = await attempt.Reply.ConfigureAwait(false);
            if (attempt.Cancellation.IsCancellationRequested || !IsCurrent(attempt.RunId))
                return;

            if (!_exchange.Enabled || request.Generation != _exchange.Generation)
                reply = new(NicknameReplyStatus.Unavailable, []);

            string status = reply.Status switch
            {
                NicknameReplyStatus.Suggested => _suggested,
                NicknameReplyStatus.Passed => _pass,
                NicknameReplyStatus.Invalid => _invalid,
                NicknameReplyStatus.TimedOut => NicknameCompletion.Timeout,
                _ => _unavailable
            };

            var names = reply.Suggestions.Select(item => new { item.Slot, Raw = item.Original, Value = item.Name, Saved = item.Replaced, item.Prior });
            var payload = new { SessionId = _sessionId, Id = id, request.Generation, Status = status, Names = names };
            await _session.SendEventAsync(TrackerEvents.NicknameResult, payload, attempt.RunId, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or TrackerProtocolException)
        {
            _diagnostics.RecordError(exception);
        }
    }

    /// <summary>
    /// Settles only currently held slots and learns from their original provider spellings.
    /// </summary>
    /// <param name="attempt">The request being settled.</param>
    /// <param name="decision">The optional subset of slots and their outcome.</param>
    /// <param name="cancellationToken">Stops settlement at tracker shutdown.</param>
    /// <returns>Completion of the provider notification and any approved edits.</returns>
    private async Task SettleAsync(Attempt attempt, Decision decision, CancellationToken cancellationToken)
    {
        if (decision.Outcome is not (NicknameCompletion.Applied or NicknameCompletion.Rejected or NicknameCompletion.Skipped or NicknameCompletion.Rerolled or NicknameCompletion.Cancelled or NicknameCompletion.Timeout)
            || decision.Edits is not { Length: <= 2 } || decision.Edits.Any(edit => edit is null))
            return;

        int[] slots = decision.Edits.Length == 0 ? [.. attempt.Slots] : [.. decision.Edits.Select(edit => edit.Slot)];
        if (slots.Any(slot => !attempt.Slots.Contains(slot)) || slots.Distinct().Count() != slots.Length)
            return;

        bool waiting = !attempt.Reply.IsCompleted;
        if (waiting && (slots.Length != attempt.Slots.Count || decision.Outcome is not (NicknameCompletion.Timeout or NicknameCompletion.Cancelled or NicknameCompletion.Skipped)))
            return;

        attempt.Slots.ExceptWith(slots);
        if (attempt.Slots.Count == 0)
        {
            _attempts.Remove(decision.Id);
            if (waiting)
                await NotifyAsync(attempt.Request, decision.Outcome, [], slots, CancellationToken.None).ConfigureAwait(false);

            await attempt.Cancellation.CancelAsync().ConfigureAwait(false);
        }

        await attempt.Delivery.ConfigureAwait(false);
        if (attempt.Slots.Count == 0)
            attempt.Cancellation.Dispose();

        NicknameReply reply = await attempt.Reply.ConfigureAwait(false);
        if (waiting || reply.Status != NicknameReplyStatus.Suggested)
            return;

        List<NicknameReplacement> replacements = [];
        if (decision.Outcome == NicknameCompletion.Applied && _exchange.Settings.Memory != NicknameMemory.Never)
        {
            foreach (Edit edit in decision.Edits)
            {
                NicknameSuggestion? original = reply.Suggestions.FirstOrDefault(item => item.Slot == edit.Slot);
                if (original is not null && edit.Remember && !string.IsNullOrWhiteSpace(edit.Value) && edit.Value != original.Original)
                    replacements.Add(new NicknameReplacement(original.Original, edit.Value));
            }
        }

        await NotifyAsync(attempt.Request, decision.Outcome, [.. replacements], slots, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reports an outcome only to the original pairing without interrupting gameplay on a provider failure.
    /// </summary>
    /// <param name="request">The original provider request.</param>
    /// <param name="outcome">The game decision.</param>
    /// <param name="replacements">Approved corrections for the affected slots.</param>
    /// <param name="slots">The one-based slots being settled.</param>
    /// <param name="cancellationToken">Stops reporting at tracker shutdown.</param>
    /// <returns>Completion after the best-effort outcome has been sent.</returns>
    private async Task NotifyAsync(NicknameRequest request, string outcome, NicknameReplacement[] replacements, int[] slots, CancellationToken cancellationToken)
    {
        if (request.Generation != _exchange.Generation)
            return;

        NicknameCompletion completion = new(request.Id, request.Generation, outcome, replacements, slots);
        try
        {
            await _exchange.CompleteAsync(completion, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or TrackerProtocolException)
        {
            _diagnostics.RecordError(exception);
        }
    }

    /// <summary>
    /// Retains only the open slots of a game request.
    /// </summary>
    /// <remarks>
    /// Creates a cancellable provider operation for a single game run.
    /// </remarks>
    /// <param name="request">The opaque provider request.</param>
    /// <param name="runId">The originating run.</param>
    /// <param name="cancellation">The attempt's cancellation source.</param>
    /// <param name="reply">The provider operation started by this attempt.</param>
    private sealed class Attempt(NicknameRequest request, string runId, CancellationTokenSource cancellation, Task<NicknameReply> reply)
    {
        /// <summary>
        /// Gets the request for a specific provider generation.
        /// </summary>
        internal NicknameRequest Request { get; } = request;

        /// <summary>
        /// Gets the owning run identifier.
        /// </summary>
        internal string RunId { get; } = runId;

        /// <summary>
        /// Gets the unsettled one-based slots.
        /// </summary>
        internal HashSet<int> Slots { get; } = [.. request.Targets];

        /// <summary>
        /// Gets the per-attempt cancellation signal.
        /// </summary>
        internal CancellationTokenSource Cancellation { get; } = cancellation;

        /// <summary>
        /// Gets the provider reply including the original suggestion for each slot.
        /// </summary>
        internal Task<NicknameReply> Reply { get; } = reply;

        /// <summary>
        /// Gets or sets the task sending this attempt's reply to the game.
        /// </summary>
        internal Task Delivery { get; set; } = Task.CompletedTask;
    }

    /// <summary>
    /// Identifies a selection of one or more slots from an earlier request.
    /// </summary>
    /// <remarks>
    /// Deserializes the game decision for a correlated attempt.
    /// </remarks>
    /// <param name="Id">The game attempt identifier.</param>
    /// <param name="Outcome">The final disposition.</param>
    /// <param name="Edits">Specific slots to settle or an empty array for the whole attempt.</param>
    private sealed record Decision(string Id, string Outcome, Edit[] Edits);

    /// <summary>
    /// Describes a game-approved change to one provider suggestion.
    /// </summary>
    /// <remarks>
    /// Reads the slot and optional approved correction.
    /// </remarks>
    /// <param name="Slot">The one-based member index.</param>
    /// <param name="Value">The edited name, or null when discarded.</param>
    /// <param name="Remember">Whether the player wants this correction saved.</param>
    private sealed record Edit(int Slot, string? Value, bool Remember);
}
