using Microsoft.AspNetCore.Components;
using Ironmon.Tracker.App.Files;
using System.Globalization;

namespace Ironmon.Tracker.App.Components.Access;

/// <summary>
/// Presents diagnostic-access activation, inline inspection, and removal.
/// </summary>
public partial class DiagnosticAccessPage : IDisposable
{
    private const string _activeClass = "active";
    private const string _problemClass = "problem";
    private const string _noneClass = "none";
    private const string _expirationFormat = "MMM d, yyyy 'at' HH:mm";
    private DiagnosticAccessSnapshot _snapshot = DiagnosticAccessSnapshot.None();
    private string _token = string.Empty;
    private string? _operationMessage;
    private bool _operationSucceeded;
    private bool _busy;
    private bool _identifiersOpen;
    private const int ShowAllThreshold = 6;
    private const int PreviewCount = 5;
    private bool _expanded;
    private bool _focusActivate;
    private ElementReference _activate;

    /// <summary>
    /// Gets the total number of distinct known permissions.
    /// </summary>
    private int PermissionCount => DirectCapabilities.Count + IncludedCapabilities.Count;

    /// <summary>
    /// Gets the number of permission names to show in both sections.
    /// </summary>
    private int VisibleCount => PermissionCount <= ShowAllThreshold || _expanded ? PermissionCount : PreviewCount;

    /// <summary>
    /// Gets the preview slots remaining after reserving space for included permissions.
    /// </summary>
    private int VisibleDirectCount => Math.Min(DirectCapabilities.Count, Math.Max(1, VisibleCount - IncludedCapabilities.Count));

    /// <summary>
    /// Gets or sets whether this page supplies its own heading when hosted independently.
    /// </summary>
    [Parameter]
    public bool ShowHeading { get; set; } = true;

    /// <summary>
    /// Gets or initializes the tracker-owned diagnostic-access lifecycle service.
    /// </summary>
    [Inject]
    private DiagnosticAccessService AccessService { get; set; } = null!;

    /// <summary>
    /// Gets capabilities included by a broader direct grant.
    /// </summary>
    private IReadOnlyList<string> IncludedCapabilities
        => _snapshot.Grant is null ? [] : [.. _snapshot.Grant.EffectiveCapabilities.Except(_snapshot.Grant.DirectCapabilities, StringComparer.Ordinal)];

    /// <summary>
    /// Gets direct signed capabilities or every supported capability in developer mode.
    /// </summary>
    private IReadOnlyList<string> DirectCapabilities
    {
        get
        {
            IReadOnlyList<string> direct = _snapshot.State == DiagnosticAccessState.DeveloperOverride ? _snapshot.EffectiveCapabilities : _snapshot.Grant?.DirectCapabilities ?? [];
            return [.. direct.Where(DiagnosticCapabilityCatalog.IsKnown).OrderBy(PreviewOrder)];
        }
    }

    /// <summary>
    /// Keeps the Pokémon inspection permissions together at the start of the preview.
    /// </summary>
    /// <param name="capability">The signed or locally granted capability identifier.</param>
    /// <returns>The display order, preserving catalog order for other permissions.</returns>
    private static int PreviewOrder(string capability)
    {
        return capability switch
        {
            DiagnosticCapabilities.PokemonAllActive => 0,
            DiagnosticCapabilities.PokemonOverview => 1,
            DiagnosticCapabilities.PokemonAbilities => 2,
            DiagnosticCapabilities.PokemonBaseStats => 3,
            DiagnosticCapabilities.PokemonMoveAccess => 4,
            _ => 5
        };
    }

    /// <summary>
    /// Removes the lifecycle subscription when the page closes.
    /// </summary>
    public void Dispose()
    {
        AccessService.Changed -= HandleAccessChanged;
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Subscribes to effective-access changes.
    /// </summary>
    protected override void OnInitialized()
    {
        _snapshot = AccessService.Snapshot;
        AccessService.Changed += HandleAccessChanged;
    }

    /// <summary>
    /// Offers activation only after the new draft has rendered and the action is enabled.
    /// </summary>
    /// <param name="firstRender">Whether this is the initial render.</param>
    /// <returns>The completion of the keyboard focus change.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_focusActivate)
            return;

        _focusActivate = false;
        if (_snapshot.State == DiagnosticAccessState.None)
            await _activate.FocusAsync();
    }

    /// <summary>
    /// Expands or collapses the entire permission list.
    /// </summary>
    private void TogglePermissions()
        => _expanded = !_expanded;

    /// <summary>
    /// Toggles inline signed-token identifiers.
    /// </summary>
    private void ToggleIdentifiers()
        => _identifiersOpen = !_identifiersOpen;

    /// <summary>
    /// Gets the heading for active, expired, invalid, or local developer access.
    /// </summary>
    /// <returns>The localized current-access heading.</returns>
    private string GetCurrentTitle()
    {
        return _snapshot.State switch
        {
            DiagnosticAccessState.DeveloperOverride => Text["Access.Grants.Developer"],
            DiagnosticAccessState.Active => Text["Redesign.Access.Current"],
            _ => Text["Redesign.Access.Stored"]
        };
    }

    /// <summary>
    /// Updates the pasted compact token.
    /// </summary>
    /// <param name="args">The text-input event.</param>
    private void UpdateToken(ChangeEventArgs args)
    {
        _token = args.Value?.ToString() ?? string.Empty;
        ClearOperationMessage();
    }

    /// <summary>
    /// Loads a compact token from the selected access file without activating it yet.
    /// </summary>
    /// <returns>A task representing bounded file loading.</returns>
    private async Task ImportTokenFileAsync()
    {
        if (_busy || AccessService.Snapshot.State != DiagnosticAccessState.None)
            return;

        _busy = true;
        try
        {
            string? token = await TrackerFilePicker.LoadAccessTokenAsync();
            if (token is null || AccessService.Snapshot.State != DiagnosticAccessState.None)
                return;

            _token = token;
            _focusActivate = !string.IsNullOrWhiteSpace(_token);
            _operationSucceeded = true;
            _operationMessage = Text["Prism.Access.Loaded"];
        }
        catch (InvalidDataException)
        {
            _operationSucceeded = false;
            _operationMessage = Text["Prism.File.Oversize"];
        }
        catch (Exception exception) when (TrackerFilePicker.IsReadFailure(exception))
        {
            _operationSucceeded = false;
            _operationMessage = Text["Access.Errors.ImportFailed"];
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>
    /// Validates and persists the pasted or imported token.
    /// </summary>
    /// <returns>A task representing activation.</returns>
    private async Task ActivateAsync()
    {
        if (_busy || AccessService.Snapshot.State != DiagnosticAccessState.None || string.IsNullOrWhiteSpace(_token))
            return;

        _busy = true;
        ClearOperationMessage();
        try
        {
            DiagnosticAccessValidationResult result = await AccessService.ActivateAsync(_token);
            if (!result.IsValid)
            {
                _operationMessage = GetValidationMessage(result.Status);
                return;
            }

            _token = string.Empty;
            _operationSucceeded = true;
            _operationMessage = Text["Access.Messages.Activated"];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _operationMessage = Text["Access.Errors.SaveFailed"];
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>
    /// Removes the persisted token and all of its effective access.
    /// </summary>
    private void RemoveAccess()
    {
        if (_busy)
            return;

        _busy = true;
        ClearOperationMessage();
        try
        {
            AccessService.Remove();
            _token = string.Empty;
            _operationSucceeded = true;
            _operationMessage = Text["Access.Messages.Removed"];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _operationMessage = Text["Access.Errors.RemoveFailed"];
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>
    /// Refreshes the page after access changes or expires.
    /// </summary>
    /// <param name="sender">The lifecycle service raising the event.</param>
    /// <param name="args">The empty change event arguments.</param>
    private void HandleAccessChanged(object? sender, EventArgs args)
    {
        _ = InvokeAsync(() =>
        {
            _snapshot = AccessService.Snapshot;
            _identifiersOpen = false;
            _expanded = false;
            _token = string.Empty;
            StateHasChanged();
        });
    }

    /// <summary>
    /// Gets the localized lifecycle state heading.
    /// </summary>
    /// <returns>The concise state heading.</returns>
    private string GetStateHeading()
    {
        return _snapshot.State switch
        {
            DiagnosticAccessState.Active when _snapshot.IsLifetime => Text["Access.State.Lifetime"],
            DiagnosticAccessState.Active => Text["Access.State.Active"],
            DiagnosticAccessState.Expired => Text["Access.State.Expired"],
            DiagnosticAccessState.Invalid => Text["Access.State.Invalid"],
            DiagnosticAccessState.DeveloperOverride => Text["Access.State.Developer"],
            _ => Text["Access.State.None"]
        };
    }

    /// <summary>
    /// Gets the localized lifecycle state description.
    /// </summary>
    /// <returns>The state explanation.</returns>
    private string GetStateDescription()
    {
        return _snapshot.State switch
        {
            DiagnosticAccessState.Active when _snapshot.IsLifetime => Text["Access.State.LifetimeDescription"],
            DiagnosticAccessState.Active when _snapshot.Grant is { } grant => Text["Access.State.ActiveDescription", FormatExpiration(grant)],
            DiagnosticAccessState.Expired when _snapshot.Grant is { ExpiresAt: not null } grant => Text["Prism.ExpiredOn", FormatExpiration(grant)],
            DiagnosticAccessState.Expired => Text["Access.State.ExpiredDescription"],
            DiagnosticAccessState.Invalid => Text["Access.State.InvalidDescription"],
            DiagnosticAccessState.DeveloperOverride => Text["Access.State.DeveloperDescription"],
            _ => Text["Access.State.NoneDescription"]
        };
    }

    /// <summary>
    /// Gets the lifecycle state CSS class.
    /// </summary>
    /// <returns>The state modifier class.</returns>
    private string GetStateClass()
    {
        return _snapshot.State switch
        {
            DiagnosticAccessState.Active or DiagnosticAccessState.DeveloperOverride => _activeClass,
            DiagnosticAccessState.Expired or DiagnosticAccessState.Invalid => _problemClass,
            _ => _noneClass
        };
    }

    /// <summary>
    /// Formats one signed expiration for local display.
    /// </summary>
    /// <param name="grant">The validated signed grant.</param>
    /// <returns>The lifetime label or local expiration value.</returns>
    private string FormatExpiration(DiagnosticAccessGrant grant)
        => grant.ExpiresAt is null ? Text["Access.Details.Never"] : grant.ExpiresAt.Value.ToLocalTime().ToString(_expirationFormat, CultureInfo.CurrentCulture);

    /// <summary>
    /// Gets the localized activation failure for one validation status.
    /// </summary>
    /// <param name="status">The failed validation outcome.</param>
    /// <returns>The bounded user-facing failure.</returns>
    private string GetValidationMessage(DiagnosticAccessValidationStatus status)
    {
        return status switch
        {
            DiagnosticAccessValidationStatus.Expired => Text["Access.Errors.Expired"],
            DiagnosticAccessValidationStatus.UnknownKey => Text["Access.Errors.UnknownKey"],
            DiagnosticAccessValidationStatus.UnsupportedAlgorithm or DiagnosticAccessValidationStatus.UnsupportedType => Text["Access.Errors.Unsupported"],
            DiagnosticAccessValidationStatus.InvalidSignature => Text["Access.Errors.InvalidSignature"],
            DiagnosticAccessValidationStatus.InvalidClaims => Text["Access.Errors.InvalidClaims"],
            _ => Text["Access.Errors.Malformed"]
        };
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
