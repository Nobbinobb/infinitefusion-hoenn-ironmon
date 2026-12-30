namespace Ironmon.Tracker.App;

/// <summary>
/// Owns the Ironmon Tracker application lifetime and main window.
/// </summary>
public partial class App : Application
{
    private const string _dialogMaxWidth = "ContentDialogMaxWidth";
    private readonly TrackerConnectionService _connectionService;
    private readonly Nicknames.NicknameProvider _nicknameProvider;
    private readonly TrackerGlobalShortcutService _shortcutService;
    private readonly IStringLocalizer<TrackerResources> _text;
    private readonly TrackerWindowService _windowService;
    private readonly TrackerGameLauncher _gameLauncher;
    private readonly IAchievementNotificationOverlay? _achievementOverlay;
    private bool _windowClosing;
    private bool _launchAlertOpen;

    /// <summary>
    /// Initializes the tracker application.
    /// </summary>
    /// <param name="connectionService">The local game connection service.</param>
    /// <param name="shortcutService">The foreground-safe global shortcut service.</param>
    /// <param name="text">The localized tracker text.</param>
    /// <param name="windowService">The native tracker-window coordinator.</param>
    /// <param name="compatibility">The background installation revalidation service.</param>
    /// <param name="gameLauncher">The Play coordinator reporting launch errors to the native window.</param>
    /// <param name="nicknameProvider">The independent, opt-in local provider listener.</param>
    /// <param name="achievementOverlay">The application-owned desktop notification renderer, when available.</param>
    public App(TrackerConnectionService connectionService, TrackerGlobalShortcutService shortcutService, IStringLocalizer<TrackerResources> text, TrackerWindowService windowService, TrackerInstallationCompatibility compatibility, TrackerGameLauncher gameLauncher, Nicknames.NicknameProvider nicknameProvider, IAchievementNotificationOverlay? achievementOverlay = null)
    {
        ArgumentNullException.ThrowIfNull(connectionService);
        ArgumentNullException.ThrowIfNull(shortcutService);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(windowService);
        ArgumentNullException.ThrowIfNull(gameLauncher);
        _connectionService = connectionService;
        _nicknameProvider = nicknameProvider;
        _shortcutService = shortcutService;
        _text = text;
        _windowService = windowService;
        _gameLauncher = gameLauncher;
        _achievementOverlay = achievementOverlay;
        if (achievementOverlay is not null)
            _connectionService.Requests.AttachAchievementOverlay(achievementOverlay);

        _ = compatibility.Inspection;
        InitializeComponent();
        _connectionService.Start();
        _ = _nicknameProvider.StartAsync();
        _shortcutService.Start();
    }

    /// <summary>
    /// Creates the compact fixed-size tracker window.
    /// </summary>
    /// <param name="activationState">The platform activation state when available.</param>
    /// <returns>The configured tracker window.</returns>
    protected override Window CreateWindow(IActivationState? activationState)
    {
        Page page = WebView2Runtime.IsAvailable() ? new MainPage() : new WebView2MissingPage(_text);
        Window window = new(page)
        {
            Title = _text["App.Native.AppTitle"],
            Width = TrackerApplicationConstants.WindowWidth,
            Height = TrackerApplicationConstants.WindowHeight,
            MinimumWidth = TrackerApplicationConstants.WindowWidth,
            MinimumHeight = TrackerApplicationConstants.WindowHeight,
            MaximumWidth = TrackerApplicationConstants.WindowWidth,
            MaximumHeight = TrackerApplicationConstants.WindowHeight
        };
        window.HandlerChanged += HandleWindowHandlerChanged;
        _gameLauncher.LaunchFailed += HandleLaunchFailed;
        window.Destroying += HandleWindowDestroying;
        return window;
    }

    /// <summary>
    /// Dispatches a failed Play attempt to the native tracker window.
    /// </summary>
    private void HandleLaunchFailed()
        => MainThread.BeginInvokeOnMainThread(ShowLaunchFailure);

    /// <summary>
    /// Shows a single native recovery dialog while the owning window remains open.
    /// </summary>
    private async void ShowLaunchFailure()
    {
        if (_windowClosing || _launchAlertOpen || _gameLauncher.FailureKey is not { } errorKey
            || Windows.FirstOrDefault()?.Handler?.PlatformView is not Microsoft.UI.Xaml.Window native
            || native.Content?.XamlRoot is not { } root)
        {
            return;
        }

        _windowService.Show();
        LaunchFailureDialog alert = new()
        {
            XamlRoot = root,
            RequestedTheme = Microsoft.UI.Xaml.ElementTheme.Dark,
            Title = _text[TrackerGameLauncher.ErrorTitleKey].Value,
            Content = _text[errorKey].Value,
            CloseButtonText = _text[TrackerGameLauncher.CloseKey].Value
        };
        alert.Resources[_dialogMaxWidth] = 396d;
        _launchAlertOpen = true;
        try
        {
            await alert.ShowAsync();
        }
        catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            System.Diagnostics.Debug.WriteLine(error);
        }
        finally
        {
            _launchAlertOpen = false;
        }
    }

    /// <summary>
    /// Connects native window control once the Windows window is available.
    /// </summary>
    /// <param name="sender">The tracker window whose native handler changed.</param>
    /// <param name="args">The handler-change event arguments.</param>
    private void HandleWindowHandlerChanged(object? sender, EventArgs args)
    {
        if (sender is not Window window || window.Handler?.PlatformView is not Microsoft.UI.Xaml.Window platformWindow)
            return;

        IntPtr windowHandle = Microsoft.Maui.Platform.WindowExtensions.GetWindowHandle(platformWindow);
        Microsoft.UI.WindowId windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(windowHandle);
        Microsoft.UI.Windowing.AppWindow appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);
        if (appWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
            _windowService.Attach(window, presenter);

        window.HandlerChanged -= HandleWindowHandlerChanged;
    }

    /// <summary>
    /// Stops the local listener when the native tracker window closes.
    /// </summary>
    /// <param name="sender">The window raising the event.</param>
    /// <param name="args">The window destruction event arguments.</param>
    private async void HandleWindowDestroying(object? sender, EventArgs args)
    {
        _windowClosing = true;
        _gameLauncher.LaunchFailed -= HandleLaunchFailed;
        _gameLauncher.CancelPending();
        await _nicknameProvider.DisposeAsync();
        await _shortcutService.StopAsync();
        await _connectionService.StopAsync();
        if (_achievementOverlay is not null)
            await _achievementOverlay.DisposeAsync();
    }
}
