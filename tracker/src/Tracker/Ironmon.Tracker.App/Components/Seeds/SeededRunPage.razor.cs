using Microsoft.AspNetCore.Components;
using Ironmon.Tracker.App.Files;

namespace Ironmon.Tracker.App.Components.Seeds;

/// <summary>
/// Presents explicit seeded-run token export, validation, confirmation, and import status.
/// </summary>
public partial class SeededRunPage : IDisposable
{
    private TrackerConnectionSnapshot _connection = new(TrackerConnectionStatus.Stopped, null, null, null);
    private string _importToken = string.Empty;
    private string? _activeImportTokenId;
    private string? _operationMessage;
    private SeedTokenData? _validatedToken;
    private bool _operationSucceeded;
    private bool _exportBusy;
    private bool _busy;
    private bool _rejected;
    private string? _reviewRunId;
    private string? _reviewWarning;
    private const string _source = "Prism.Seed.Source";
    private const string _abandon = "Prism.Seed.Abandon";
    private const string _noStatistics = "Prism.Seed.AbandonUnknown";
    private const string _fallback = "Prism.Seed.Attempt";
    private const string _run = "Prism.Run";
    private const string _importHelp = "Prism.Seed.Import";

    /// <summary>
    /// Gets or sets the action that returns to the preceding view.
    /// </summary>
    [Parameter]
    public EventCallback BackRequested { get; set; }

    /// <summary>
    /// Gets the localized import instructions split at the first file extension, or the full text if absent.
    /// </summary>
    private string[] ImportHelp => Text[_importHelp].Value.Split(SeedTokenConstants.FileExtension, 2, StringSplitOptions.None);

    /// <summary>
    /// Gets the current run label, using save and attempt data when the game provides them.
    /// </summary>
    private string SourceName => _connection.CurrentState?.AttemptStatistics switch
    {
        { SaveSlot: { Length: > 0 } slot } stats => Text[_source, slot, stats.AttemptNumber],
        { } stats => Text[_run, stats.AttemptNumber],
        null => Text[_fallback]
    };

    /// <summary>
    /// Gets the connected format, with the live roster as a fallback for older game builds.
    /// </summary>
    private bool Doubles => _connection.CurrentState?.Rules is { } rules
        ? rules.RunFormat == RunManagementProtocol.ExperimentalDoubles : _connection.CurrentState?.Roster is not null;

    /// <summary>
    /// Gets whether the run named during review is still connected and eligible for replacement.
    /// </summary>
    private bool SameAttempt => CanUseActiveRun && _reviewRunId == _connection.CurrentState?.RunId && _reviewRunId == ConnectionState.Snapshot.CurrentState?.RunId;

    /// <summary>
    /// Gets or initializes the seeded-run token codec.
    /// </summary>
    [Inject]
    private SeedTokenCodec Codec { get; set; } = null!;

    /// <summary>
    /// Gets or initializes the connected-game request client.
    /// </summary>
    [Inject]
    private TrackerRequestClient Requests { get; set; } = null!;

    /// <summary>
    /// Gets or initializes the current connection state.
    /// </summary>
    [Inject]
    private TrackerConnectionState ConnectionState { get; set; } = null!;

    /// <summary>
    /// Gets whether an active game run is available for explicit seed sharing.
    /// </summary>
    private bool CanUseActiveRun => _connection.Status == TrackerConnectionStatus.Connected
        && _connection.CurrentState?.IronmonActive == true
        && !string.IsNullOrWhiteSpace(_connection.CurrentState.RunId);

    /// <summary>
    /// Gets whether a local action or accepted game transaction owns the sharing workflow.
    /// </summary>
    private bool OperationLocked => _busy || _exportBusy || _activeImportTokenId is not null;

    /// <summary>
    /// Removes lifecycle subscriptions when the page closes.
    /// </summary>
    public void Dispose()
    {
        ConnectionState.Changed -= HandleConnectionChanged;
        Requests.SeededRunImportStatusChanged -= HandleImportStatusChanged;
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Subscribes to connection and import-lifecycle changes.
    /// </summary>
    protected override void OnInitialized()
    {
        _connection = ConnectionState.Snapshot;
        ConnectionState.Changed += HandleConnectionChanged;
        Requests.SeededRunImportStatusChanged += HandleImportStatusChanged;
    }

    /// <summary>
    /// Requests the active recipe and creates a new share token only after the export action.
    /// </summary>
    /// <returns>The recipe for the same connected run that requested the export.</returns>
    private async Task<RunReproductionRecipePayload> ExportRecipeAsync()
    {
        string? runId = _connection.CurrentState?.RunId;
        RunReproductionRecipePayload recipe = await Requests.ExportSeededRunAsync();
        if (!CanUseActiveRun || ConnectionState.Snapshot.CurrentState?.RunId != runId)
            throw new InvalidOperationException("The selected run is no longer active.");

        return recipe;
    }

    /// <summary>
    /// Serializes active-run export actions with destructive import actions.
    /// </summary>
    /// <param name="busy">Whether the export panel owns an operation.</param>
    private void HandleExportBusyChanged(bool busy)
        => _exportBusy = busy;

    /// <summary>
    /// Updates the pasted token and clears any prior confirmation.
    /// </summary>
    /// <param name="args">The text-input event.</param>
    private void UpdateImportToken(ChangeEventArgs args)
    {
        _importToken = args.Value?.ToString() ?? string.Empty;
        _validatedToken = null;
        ClearOperationMessage();
    }

    /// <summary>
    /// Loads a bounded seeded-run token file without validating or importing it yet.
    /// </summary>
    /// <returns>The completion of the picker and bounded read.</returns>
    private async Task LoadImportFileAsync()
    {
        if (OperationLocked)
            return;

        _busy = true;
        try
        {
            string? token = await TrackerFilePicker.LoadSeedTokenAsync();
            if (token is null)
                return;

            _importToken = token;
            _validatedToken = null;
            _operationSucceeded = true;
            _operationMessage = Text["Prism.Seed.Loaded"];
        }
        catch (InvalidDataException)
        {
            _operationSucceeded = false;
            _operationMessage = Text["Prism.File.Oversize"];
        }
        catch (Exception exception) when (TrackerFilePicker.IsReadFailure(exception))
        {
            _operationSucceeded = false;
            _operationMessage = Text["Seeds.Errors.LoadFailed"];
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>
    /// Validates a pasted or loaded token locally before exposing the destructive action.
    /// </summary>
    /// <returns>The completion of local validation and review preparation.</returns>
    private async Task ValidateImportAsync()
    {
        if (OperationLocked || !CanUseActiveRun || string.IsNullOrWhiteSpace(_importToken))
            return;

        BeginOperation();
        _validatedToken = null;
        _rejected = false;
        _reviewRunId = _connection.CurrentState?.RunId;
        _reviewWarning = _connection.CurrentState?.AttemptStatistics is { SaveSlot: { Length: > 0 } slot } stats
            ? Text[_abandon, stats.AttemptNumber, slot] : Text[_noStatistics];
        try
        {
            SeedTokenValidationResult result = await Codec.ValidateAsync(_importToken.Trim());
            if (!result.IsValid)
            {
                _operationMessage = GetValidationMessage(result.Status);
                return;
            }

            _validatedToken = result.Data;
            _operationSucceeded = true;
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>
    /// Sends the normalized token inputs after explicit destructive confirmation.
    /// </summary>
    /// <returns>The completion of the initial game request, before any queued work finishes.</returns>
    private async Task ConfirmImportAsync()
    {
        SeedTokenData? token = _validatedToken;
        if (token is null || OperationLocked || !SameAttempt || _rejected)
            return;

        BeginOperation();
        _activeImportTokenId = token.TokenId;
        try
        {
            SeededRunImportStatusPayload status = await Requests.ImportSeededRunAsync(new SeededRunImportRequestPayload
            {
                TokenId = token.TokenId,
                Seed = token.Seed,
                GameVersion = token.GameVersion,
                IronmonVersion = token.IronmonVersion,
                DataMode = token.DataMode,
                Configuration = token.Configuration,
                CompatibilityFingerprint = token.CompatibilityFingerprint
            });

            if (_activeImportTokenId != token.TokenId)
                return;

            ApplyImportStatus(status);
            if (!_rejected)
                _validatedToken = null;
        }
        catch (Exception exception) when (IsConnectionFailure(exception))
        {
            if (_activeImportTokenId != token.TokenId)
                return;

            _activeImportTokenId = null;
            _operationMessage = exception is InvalidOperationException ? Text["Seeds.Errors.ImportFailed"] : Text["Seeds.Status.ConnectionLost"];
            _rejected = true;
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>
    /// Dismisses token review without submitting an import or cancelling an accepted request.
    /// </summary>
    private void CloseImportDialog()
    {
        if (OperationLocked)
            return;

        _validatedToken = null;
        _reviewRunId = null;
        ClearOperationMessage();
    }

    /// <summary>
    /// Refreshes active-run availability after a connection transition.
    /// </summary>
    /// <param name="sender">The connection-state publisher.</param>
    /// <param name="args">The empty event arguments.</param>
    private void HandleConnectionChanged(object? sender, EventArgs args)
    {
        TrackerConnectionSnapshot current = ConnectionState.Snapshot;
        _ = InvokeAsync(() =>
        {
            _connection = current;
            if (_connection.Status != TrackerConnectionStatus.Connected && _activeImportTokenId is not null)
            {
                _activeImportTokenId = null;
                _validatedToken = null;
                _operationSucceeded = false;
                _operationMessage = Text["Seeds.Status.ConnectionLost"];
            }

            StateHasChanged();
        });
    }

    /// <summary>
    /// Applies one asynchronous game-owned import lifecycle transition.
    /// </summary>
    /// <param name="status">The import status payload.</param>
    private void HandleImportStatusChanged(SeededRunImportStatusPayload status)
    {
        _ = InvokeAsync(() =>
        {
            if (_activeImportTokenId != status.TokenId)
                return;

            ApplyImportStatus(status);
            StateHasChanged();
        });
    }

    /// <summary>
    /// Maps a game-owned lifecycle status to accurate interface feedback.
    /// </summary>
    /// <param name="status">The received lifecycle status.</param>
    private void ApplyImportStatus(SeededRunImportStatusPayload status)
    {
        _rejected = status.Status is SeededRunImportStatus.Rejected or SeededRunImportStatus.Failed;
        if (status.Status == SeededRunImportStatus.Started)
            _validatedToken = null;

        _operationSucceeded = status.Status is SeededRunImportStatus.Accepted or SeededRunImportStatus.Queued or SeededRunImportStatus.Started;
        _operationMessage = status.Status switch
        {
            SeededRunImportStatus.Accepted => Text["Seeds.Status.Accepted"],
            SeededRunImportStatus.Queued => Text["Seeds.Status.Queued"],
            SeededRunImportStatus.Started => Text["Seeds.Status.Started"],
            SeededRunImportStatus.Rejected => Text["Prism.Seed.Rejected", status.Message],
            SeededRunImportStatus.Failed => Text["Seeds.Status.Failed", status.Message],
            _ => status.Message
        };

        if (status.Status is SeededRunImportStatus.Started or SeededRunImportStatus.Rejected or SeededRunImportStatus.Failed)
            _activeImportTokenId = null;
    }

    /// <summary>
    /// Gets localized validation feedback without exposing untrusted token text.
    /// </summary>
    /// <param name="status">The local validation outcome.</param>
    /// <returns>The bounded localized failure.</returns>
    private string GetValidationMessage(SeedTokenValidationStatus status)
    {
        return status switch
        {
            SeedTokenValidationStatus.UnsupportedAlgorithm or SeedTokenValidationStatus.UnsupportedType => Text["Seeds.Errors.Unsupported"],
            SeedTokenValidationStatus.UnknownKey => Text["Seeds.Errors.UnknownKey"],
            SeedTokenValidationStatus.InvalidSignature => Text["Seeds.Errors.InvalidSignature"],
            SeedTokenValidationStatus.InvalidClaims => Text["Seeds.Errors.InvalidClaims"],
            _ => Text["Seeds.Errors.Malformed"]
        };
    }

    /// <summary>
    /// Gets whether an exception represents a recoverable game-connection failure.
    /// </summary>
    /// <param name="exception">The caught exception.</param>
    /// <returns>Whether the operation should present connection-safe feedback.</returns>
    private static bool IsConnectionFailure(Exception exception)
        => exception is IOException or InvalidOperationException or TrackerProtocolException or TimeoutException;

    /// <summary>
    /// Starts one serialized interface operation and clears prior feedback.
    /// </summary>
    private void BeginOperation()
    {
        _busy = true;
        ClearOperationMessage();
    }

    /// <summary>
    /// Clears transient operation feedback.
    /// </summary>
    private void ClearOperationMessage()
    {
        _operationMessage = null;
        _operationSucceeded = false;
    }
}
