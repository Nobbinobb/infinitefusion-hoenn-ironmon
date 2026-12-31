using System.Globalization;
using Ironmon.Updater.Core;
using Ironmon.Updater.Infrastructure;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Ironmon.Tracker.App.Components.Updates;

/// <summary>
/// Presents tracker-owned update review over the unchanged originating tracker view.
/// </summary>
public partial class TrackerUpdatePanel : IAsyncDisposable
{
    private const string AttachDialog = "ironmonDialog.attach";
    private const string DetachDialog = "ironmonDialog.detach";
    private const string EscapeKey = "Escape";
    private const string NumberFormat = "N1";
    private const string TimeFormat = "t";
    private const string DateFormat = "g";
    private const string CaptureScroll = "ironmonUpdateNavigation.capture";
    private const string RestoreScroll = "ironmonUpdateNavigation.restore";
    private const string DownloadingKey = "Prism.Update.Downloading";
    private const string AmountKey = "Prism.Update.Amount";
    private ElementReference _root;
    private int? _dialogHandle;
    private bool _disposed;
    private bool _dialogTransition;
    private bool _versionsExpanded;
    private bool _releaseChoicesLoaded;
    private TrackerUpdateReview? _filesReview;
    private bool _notesExpanded;

    /// <summary>
    /// Gets the shared signed update workflow and observable review state.
    /// </summary>
    [Inject]
    private TrackerUpdateSession Session { get; set; } = null!;

    /// <summary>
    /// Gets the existing accessible dialog focus and inert-background bridge.
    /// </summary>
    [Inject]
    private IJSRuntime JavaScript { get; set; } = null!;

    /// <summary>
    /// Gets the bounded navigation registry shared with mounted tracker surfaces.
    /// </summary>
    [Inject]
    private TrackerUpdateNavigation Navigation { get; set; } = null!;

    /// <summary>
    /// Formats the most recent check in local time and retains the date for older checks.
    /// </summary>
    /// <param name="checkedAt">The timestamp reported by the update session.</param>
    /// <returns>The localized last check label.</returns>
    private string CheckedLabel(DateTimeOffset checkedAt)
    {
        var local = checkedAt.ToLocalTime();
        return local.Date == DateTime.Today
            ? Text["Prism.Update.Today", local.ToString(TimeFormat, CultureInfo.CurrentCulture)].Value
            : Text[UpdateText.CheckedAt, local.ToString(DateFormat, CultureInfo.CurrentCulture)].Value;
    }

    /// <summary>
    /// Gets whether the shared dialog shell contains the invitation or full update view.
    /// </summary>
    private bool DialogVisible => Session.IsOpen || Session.ShowStartupPrompt;

    /// <summary>
    /// Gets whether the catalog currently replaces the release summary in the same dialog.
    /// </summary>
    private bool VersionsVisible => _versionsExpanded && Session.CanApplyUpdates && Session.LatestVersion is not null && !Session.NeedsRecovery;

    /// <summary>
    /// Distinguishes two builds of one version without changing the catalog selection key.
    /// </summary>
    /// <param name="version">The observed Ironmon version, if known.</param>
    /// <param name="build">The signed sequence for a build-only update, otherwise null.</param>
    /// <returns>The localized catalog label.</returns>
    private string CatalogLabel(string? version, long? build)
        => build is { } sequence ? Text[UpdateText.ReleaseBuild, version!, sequence].Value : Text[UpdateText.ReleaseVersion, version ?? Text[UpdateText.UnknownVersion].Value].Value;

    /// <summary>
    /// Gets the game version bundled with the latest release, if reported by the catalog.
    /// </summary>
    private string? LatestGameVersion => Session.ReleaseChoices.FirstOrDefault(choice => choice.Version == Session.LatestVersion)?.GameVersion;

    /// <summary>
    /// Gets the explicit catalog options, including the latest release only when selected by version.
    /// </summary>
    private IEnumerable<SetupReleaseChoice> ReleaseOptions
        => Session.ReleaseChoices.Where(choice => choice.Version != Session.LatestVersion || choice.Version == Session.SelectedReleaseVersion);

    /// <summary>
    /// Gets whether the installed tracker can offer an update or recovery action.
    /// </summary>
    private bool HasAction => Session.CanApplyUpdates && (Session.NeedsRecovery || Session.AvailableVersion is not null);

    /// <summary>
    /// Gets the localized time of the last update check, or null before the first check.
    /// </summary>
    private string? LastCheck => Session.CheckedAt is { } checkedAt ? CheckedLabel(checkedAt) : null;

    /// <summary>
    /// Gets the number of conflicting files, or null when no conflict review is available.
    /// </summary>
    private int? ConflictCount
    {
        get
        {
            if (Session.NeedsRecovery || Session.Review is not { } review)
                return null;

            int count = review.Plan.Entries.Count(entry => entry.Action == FilePlanAction.Conflict);
            return count > 0 ? count : null;
        }
    }

    /// <summary>
    /// Gets the current progress label key and whether the installer reports package bytes, or null when idle.
    /// </summary>
    private (string StatusKey, bool Package)? BusyProgress
    {
        get
        {
            if (!Session.IsBusy)
                return null;

            bool package = Session.Progress is { Stage: InstallationStage.DownloadingPackage, Total: > 0 };
            bool downloading = package || (Session.Progress is null && Session.Download is not null);
            return (downloading ? DownloadingKey : UpdateText.PhasePrefix + Session.Phase, package);
        }
    }

    /// <summary>
    /// Gets a retained explicit selection that disappeared from the refreshed release catalog.
    /// </summary>
    private string? MissingSelectedVersion => Session.SelectedReleaseVersion is { } version && !Session.ReleaseChoices.Any(choice => choice.Version == version) ? version : null;

    /// <summary>
    /// Restores background focusability when the dialog host leaves the renderer.
    /// </summary>
    /// <returns>The asynchronous focus cleanup.</returns>
    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        Session.Changed -= HandleChanged;
        Navigation.Capture = null;
        Navigation.OpenUpdates = null;
        Navigation.IsUpdateOpen = false;
        if (_dialogHandle is { } handle)
        {
            _dialogHandle = null;
            try
            {
                await JavaScript.InvokeVoidAsync(DetachDialog, handle);
            }
            catch (JSDisconnectedException)
            {
            }
        }
    }

    /// <summary>
    /// Subscribes to progress without delaying the first normal tracker render.
    /// </summary>
    protected override void OnInitialized()
    {
        Session.Changed += HandleChanged;
        Navigation.Capture = CaptureNavigationAsync;
        Navigation.OpenUpdates = Session.OpenFromSettingsAsync;
    }

    /// <summary>
    /// Starts the quiet check after first render and maintains the focus trap only while details are open.
    /// </summary>
    /// <param name="firstRender">Whether the tracker has just rendered.</param>
    /// <returns>The dialog focus transition.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_dialogTransition)
            return;

        _dialogTransition = true;
        try
        {
            if (firstRender)
            {
                _ = Session.StartAsync();
                var scroll = Navigation.TakeScroll();
                if (scroll.ValueKind != System.Text.Json.JsonValueKind.Undefined)
                    await JavaScript.InvokeVoidAsync(RestoreScroll, scroll);
            }

            if (DialogVisible && _dialogHandle is null)
                _dialogHandle = await JavaScript.InvokeAsync<int>(AttachDialog, _root);

            if ((_disposed || !DialogVisible) && _dialogHandle is { } handle)
            {
                _dialogHandle = null;
                await JavaScript.InvokeVoidAsync(DetachDialog, handle);
            }
        }
        catch (JSDisconnectedException)
        {
            return;
        }
        finally
        {
            _dialogTransition = false;
        }

        if (!_disposed && DialogVisible != (_dialogHandle is not null))
            StateHasChanged();
    }

    /// <summary>
    /// Displays the full release notes over the update review.
    /// </summary>
    private void ExpandNotes()
        => _notesExpanded = true;

    /// <summary>
    /// Returns to the current review without changing the selected release.
    /// </summary>
    private void CollapseNotes()
        => _notesExpanded = false;

    /// <summary>
    /// Starts fresh per-file selection bound to this exact captured review.
    /// </summary>
    private void OpenFiles()
    {
        if (Session.IsBusy || Session.Review is not { } review)
            return;

        _filesReview = review;
        foreach (var entry in review.Plan.Entries.Where(entry => Session.IsApproved(entry.Path)))
            Session.Approve(entry.Path, false);
    }

    /// <summary>
    /// Closes a file review without committing any selection.
    /// </summary>
    private void CancelFiles()
        => _filesReview = null;

    /// <summary>
    /// Discards an obstructed review before checking the installation again.
    /// </summary>
    /// <returns>The completion of the new update check.</returns>
    private Task CheckFilesAsync()
    {
        CancelFiles();
        return Session.CheckAsync();
    }

    /// <summary>
    /// Transfers explicit approvals only while the same review is still current.
    /// </summary>
    /// <param name="review">The review whose replaceable paths were individually selected.</param>
    private void ApproveFiles(TrackerUpdateReview review)
    {
        if (Session.IsBusy || !ReferenceEquals(_filesReview, review) || !ReferenceEquals(Session.Review, review))
            return;

        CancelFiles();
        foreach (var entry in review.Plan.Entries.Where(entry => entry.Action == FilePlanAction.Conflict))
            Session.Approve(entry.Path, true);
    }

    /// <summary>
    /// Expands the optional release choices and loads their signed availability only on first use.
    /// </summary>
    /// <returns>The completed first catalog request, when the section is opening.</returns>
    private async Task ToggleReleaseChoicesAsync()
    {
        if (Session.IsBusy)
            return;

        _versionsExpanded = !_versionsExpanded;
        if (_versionsExpanded && !_releaseChoicesLoaded)
            await RefreshReleaseChoicesAsync();
    }

    /// <summary>
    /// Refreshes the eligible update targets while retaining the user's explicit selection.
    /// </summary>
    /// <returns>The completed signed release catalog request.</returns>
    private async Task RefreshReleaseChoicesAsync()
    {
        if (Session.IsBusy)
            return;

        _releaseChoicesLoaded = true;
        await Session.LoadReleaseChoicesAsync();
    }

    /// <summary>
    /// Forwards the test release toggle to the release channel handler.
    /// </summary>
    /// <param name="enabled">Whether to include test releases.</param>
    /// <returns>Completion of the release channel change.</returns>
    private Task ToggleTestReleasesAsync(bool enabled)
        => ChangeTestReleasesAsync(new() { Value = enabled });

    /// <summary>
    /// Forwards the test updater toggle to the updater channel handler.
    /// </summary>
    /// <param name="enabled">Whether to include test updater releases.</param>
    /// <returns>Completion of the updater channel change.</returns>
    private Task ToggleTestUpdaterReleasesAsync(bool enabled)
        => ChangeTestUpdaterReleasesAsync(new() { Value = enabled });

    /// <summary>
    /// Changes the persistent test-update opt-in and invalidates previously enumerated version choices.
    /// </summary>
    /// <param name="args">The native checkbox's selected state.</param>
    /// <returns>The authenticated check and review for the chosen release channel.</returns>
    private async Task ChangeTestReleasesAsync(ChangeEventArgs args)
    {
        if (Session.IsBusy)
            return;

        _releaseChoicesLoaded = false;
        await Session.SetIncludeTestReleasesAsync(args.Value is true);
    }

    /// <summary>
    /// Persists the channel used to launch the standalone updater.
    /// </summary>
    /// <param name="args">The updater checkbox's selected state.</param>
    /// <returns>The completed preference change.</returns>
    private Task ChangeTestUpdaterReleasesAsync(ChangeEventArgs args)
        => Session.SetIncludeTestUpdaterReleasesAsync(args.Value is true);

    /// <summary>
    /// Returns to the origin with Escape, or requests safe cancellation while work is still running.
    /// </summary>
    /// <param name="args">The focused dialog keyboard event.</param>
    private void HandleKeyDown(KeyboardEventArgs args)
    {
        if (args.Key != EscapeKey)
            return;

        if (Session.ShowStartupPrompt)
        {
            Session.DismissStartupPrompt();
        }
        else if (Session.IsBusy)
        {
            Session.Cancel();
        }
        else if (_notesExpanded)
        {
            CollapseNotes();
        }
        else if (VersionsVisible)
        {
            _versionsExpanded = false;
        }
        else
        {
            Session.Close();
        }
    }

    /// <summary>
    /// Marshals worker progress onto the renderer without modifying the originating view.
    /// </summary>
    private void HandleChanged()
    {
        Navigation.IsUpdateOpen = DialogVisible;
        if (!_disposed)
            _ = InvokeAsync(() =>
            {
                if (!DialogVisible || Session.IsBusy || !ReferenceEquals(Session.Review, _filesReview))
                    _filesReview = null;

                if (!DialogVisible || Session.IsBusy)
                    _notesExpanded = false;

                if (!DialogVisible)
                    _versionsExpanded = false;

                StateHasChanged();
            });
    }

    /// <summary>
    /// Captures component selections and scroll on their owning renderer immediately before handoff.
    /// </summary>
    /// <returns>The bounded opaque resume context.</returns>
    private async Task<string> CaptureNavigationAsync()
    {
        var result = string.Empty;
        await InvokeAsync(async () =>
        {
            try
            {
                var scroll = await JavaScript.InvokeAsync<System.Text.Json.JsonElement>(CaptureScroll);
                result = Navigation.Export(scroll);
            }
            catch (JSDisconnectedException)
            {
            }
        });
        return result;
    }

    /// <summary>
    /// Formats a measured download and its expected size in the active language.
    /// </summary>
    /// <param name="completed">The number of bytes received.</param>
    /// <param name="total">The total number of bytes expected.</param>
    /// <returns>The localized download amount in mebibytes.</returns>
    private string GetAmountLabel(long completed, long total)
        => Text[AmountKey, Megabytes(completed), Megabytes(total)];

    /// <summary>
    /// Formats actual byte counts using the selected interface culture.
    /// </summary>
    /// <param name="bytes">The measured or signed number of bytes.</param>
    /// <returns>The localized number of mebibytes.</returns>
    private static string Megabytes(long bytes)
        => (bytes / (1024d * 1024d)).ToString(NumberFormat, CultureInfo.CurrentCulture);
}
