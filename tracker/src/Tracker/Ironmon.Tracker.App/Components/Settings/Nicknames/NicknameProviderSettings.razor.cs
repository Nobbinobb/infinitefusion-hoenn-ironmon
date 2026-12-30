using Ironmon.Tracker.App.Nicknames;
using Ironmon.Tracker.Connection.Nicknames;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Components.Settings.Nicknames;

/// <summary>
/// Shows local pairing status and edits preferences without issuing gameplay requests.
/// </summary>
public partial class NicknameProviderSettings : IDisposable
{
    private const string Connection = "connection";
    private const string Mask = "•••• •••• •••• ••••";
    private static readonly (string Id, string Label)[] _tabs =
    [
        (Connection, "Nickname.Provider.Connection"),
        ("naming", "Nickname.Provider.Naming"),
        ("edits", "Nickname.Provider.Edits"),
        ("sharing", "Nickname.Provider.Sharing")
    ];

    private string _tab = Connection;
    private bool _open;
    private bool _busy;
    private bool _reveal;
    private bool _copied;
    private int? _port;
    private string? _notice;
    private string? _dialogError;
    private (NicknameSettings Settings, int Generation)? _pendingSettings;
    private Confirmation _dialog;

    /// <summary>
    /// Gets the application-lifetime nickname service.
    /// </summary>
    [Inject]
    private NicknameProvider Provider { get; set; } = null!;

    /// <summary>
    /// Gets an actionable error on the outer settings row when the dialog is closed.
    /// </summary>
    private string? RowError => !_open && Provider.Error is { } key ? Text[key].Value : null;

    /// <summary>
    /// Gets the status of the naming app separately from the listener.
    /// </summary>
    private string StatusKey => Provider switch
    {
        { Enabled: false } => "Nickname.Provider.Disabled",
        { Listening: false } => "Nickname.Provider.Offline",
        { ConnectedApp: not null } => "Nickname.Provider.Connected",
        { PairedApp: not null } => "Nickname.Provider.Reconnecting",
        _ => "Nickname.Provider.Waiting"
    };

    /// <summary>
    /// Stops observing the listener when navigating away.
    /// </summary>
    public void Dispose()
    {
        Provider.Changed -= Refresh;
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Starts observing live connection status.
    /// </summary>
    protected override void OnInitialized()
        => Provider.Changed += Refresh;

    /// <summary>
    /// Refreshes the dialog on the render thread after a listener notification.
    /// </summary>
    private void Refresh()
        => _ = InvokeAsync(StateHasChanged);

    /// <summary>
    /// Opens the dialog at the connection tab.
    /// </summary>
    private void Open()
    {
        SelectTab(Connection);
        _open = true;
    }

    /// <summary>
    /// Hides the dialog and masks sensitive information.
    /// </summary>
    private void Close()
    {
        _open = false;
        _reveal = false;
    }

    /// <summary>
    /// Switches sections without carrying a revealed key or operation feedback across tabs.
    /// </summary>
    /// <param name="id">The selected tab identifier.</param>
    private void SelectTab(string id)
    {
        _tab = id;
        _notice = null;
        _reveal = _copied = false;
    }

    /// <summary>
    /// Applies a master switch change from either the feature list or the dialog.
    /// </summary>
    /// <param name="enabled">Whether to accept a provider connection.</param>
    /// <returns>Completion of persistence and the listener transition.</returns>
    private async Task SetEnabledAsync(bool enabled)
    {
        _busy = true;
        SelectTab(_tab);
        await Provider.SetEnabledAsync(enabled);
        _busy = false;
    }

    /// <summary>
    /// Saves preferences made in the other tabs.
    /// </summary>
    /// <param name="settings">The new preferences.</param>
    /// <param name="previous">Preferences used to render the edited controls.</param>
    /// <param name="generation">Pairing that owns these preferences.</param>
    /// <returns>Completion of local persistence.</returns>
    private async Task SaveOptionsAsync(NicknameSettings settings, NicknameSettings previous, int generation)
    {
        _pendingSettings = (settings, generation);
        await Provider.SaveSettingsAsync(settings, previous, generation);
        if (ReferenceEquals(_pendingSettings?.Settings, settings))
            _pendingSettings = null;
    }

    /// <summary>
    /// Copies the setup code only on an explicit click.
    /// </summary>
    /// <returns>Completion of the clipboard operation.</returns>
    private async Task CopyAsync()
    {
        if (Provider.GetSetupCode() is not { } code)
            return;

        _notice = null;
        try
        {
            await Clipboard.Default.SetTextAsync(code);
            _copied = true;
        }
        catch (Exception)
        {
            _copied = false;
            _notice = "Nickname.Error.Copy";
        }
    }

    /// <summary>
    /// Stages a port change for confirmation.
    /// </summary>
    private void EditPort()
    {
        _port = Provider.Port;
        _dialog = Confirmation.Port;
        _reveal = false;
    }

    /// <summary>
    /// Requests confirmation before revoking a pairing.
    /// </summary>
    private void ConfirmReplacement()
    {
        _reveal = false;
        _dialog = Confirmation.Replace;
    }

    /// <summary>
    /// Discards an unconfirmed connection change.
    /// </summary>
    private void Dismiss()
    {
        if (_dialog == Confirmation.Port)
            Provider.DismissPortError();

        _dialogError = null;
        _dialog = Confirmation.None;
    }

    /// <summary>
    /// Accepts the port editor with Enter.
    /// </summary>
    /// <param name="args">The key event from the port editor.</param>
    /// <returns>Completion of the requested operation, if applicable.</returns>
    private Task HandlePortKeyAsync(KeyboardEventArgs args)
        => args.Key == TrackerKeyboardKeys.Enter ? ConfirmAsync() : Task.CompletedTask;

    /// <summary>
    /// Commits the selected change and keeps the editor open on failure.
    /// </summary>
    /// <returns>Completion of the confirmed change.</returns>
    private async Task ConfirmAsync()
    {
        if (_busy)
            return;

        bool changePort = _dialog == Confirmation.Port;
        if (changePort && _port == Provider.Port && Provider.Listening)
        {
            Dismiss();
            return;
        }

        _busy = true;
        bool saved = changePort ? await Provider.SetPortAsync(_port ?? 0) : await Provider.ReplaceCodeAsync();
        _busy = false;
        if (!saved)
        {
            _dialogError = Provider.Error;
            return;
        }

        Dismiss();
        _copied = false;
        _notice = (Provider.Listening, changePort) switch
        {
            (false, _) => "Nickname.Provider.SavedDisabled",
            (true, true) => "Nickname.Provider.PortSaved",
            (true, false) => "Nickname.Provider.Replaced"
        };
    }

    /// <summary>
    /// Identifies the pending connection change.
    /// </summary>
    private enum Confirmation
    {
        /// <summary>
        /// No confirmation is open.
        /// </summary>
        None = 0,

        /// <summary>
        /// Rebind the listener.
        /// </summary>
        Port = 1,

        /// <summary>
        /// Disconnect the app and revoke its credential.
        /// </summary>
        Replace = 2
    }
}
