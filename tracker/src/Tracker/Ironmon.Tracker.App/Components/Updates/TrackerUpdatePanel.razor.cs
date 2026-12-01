using System.Globalization;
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
    private const string DateFormat = "g";
    private const string CaptureScroll = "ironmonUpdateNavigation.capture";
    private const string RestoreScroll = "ironmonUpdateNavigation.restore";
    private ElementReference _root;
    private int? _dialogHandle;
    private bool _disposed;
    private bool _dialogTransition;
    private bool _versionsExpanded;
    private bool _releaseChoicesLoaded;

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
    /// Gets whether the shared dialog shell contains the invitation or full update view.
    /// </summary>
    private bool DialogVisible => Session.IsOpen || Session.ShowStartupPrompt;

    /// <summary>
    /// Gets a retained explicit selection that disappeared from the refreshed release catalog.
    /// </summary>
    private string? MissingSelectedVersion => Session.SelectedReleaseVersion is { } version && !Session.ReleaseChoices.Any(choice => choice.Version == version) ? version : null;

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
            _ = InvokeAsync(StateHasChanged);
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
    /// Formats actual byte counts using the selected interface culture.
    /// </summary>
    /// <param name="bytes">The measured or signed number of bytes.</param>
    /// <returns>The localized number of mebibytes.</returns>
    private static string Megabytes(long bytes)
        => (bytes / (1024d * 1024d)).ToString(NumberFormat, CultureInfo.CurrentCulture);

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
}
