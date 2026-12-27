namespace Ironmon.Tracker.App;

/// <summary>
/// Owns the Ironmon Tracker application lifetime and main window.
/// </summary>
public partial class App : Application
{
    private const string _dialogMaxWidth = "ContentDialogMaxWidth";
    private readonly TrackerConnectionService _connectionService;
    private readonly TrackerGlobalShortcutService _shortcutService;
    private readonly IStringLocalizer<TrackerResources> _text;
    private readonly TrackerWindowService _windowService;
    private readonly TrackerGameLauncher _gameLauncher;
    private readonly IAchievementNotificationOverlay? _achievementOverlay;
    private readonly CancellationTokenSource _startupCancellation = new();

    /// <summary>
    /// Initializes the tracker application.
    /// </summary>
    /// <param name="connectionService">The local game connection service.</param>
    /// <param name="shortcutService">The foreground-safe global shortcut service.</param>
    /// <param name="text">The localized tracker text.</param>
    /// <param name="windowService">The native tracker-window coordinator.</param>
    /// <param name="compatibility">The background installation revalidation service.</param>
    /// <param name="gameLauncher">The optional automatic game-start coordinator.</param>
    /// <param name="achievementOverlay">The application-owned desktop notification renderer, when available.</param>
    public App(TrackerConnectionService connectionService, TrackerGlobalShortcutService shortcutService, IStringLocalizer<TrackerResources> text, TrackerWindowService windowService, TrackerInstallationCompatibility compatibility, TrackerGameLauncher gameLauncher, IAchievementNotificationOverlay? achievementOverlay = null)
    {
        ArgumentNullException.ThrowIfNull(connectionService);
        ArgumentNullException.ThrowIfNull(shortcutService);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(windowService);
        ArgumentNullException.ThrowIfNull(gameLauncher);
        _connectionService = connectionService;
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
        window.Created += HandleWindowCreated;
        window.Destroying += HandleWindowDestroying;
        return window;
    }

    /// <summary>
    /// Starts the game after the tracker window exists and reports a failure without closing the tracker.
    /// </summary>
    /// <param name="sender">The newly created tracker window.</param>
    /// <param name="args">The native window creation event.</param>
    private async void HandleWindowCreated(object? sender, EventArgs args)
    {
        if (sender is not Window window)
            return;

        window.Created -= HandleWindowCreated;
        if (TrackerStartupSettings.StartMinimized)
            _windowService.Minimize();

        string? errorKey = await _gameLauncher.StartAsync(_startupCancellation.Token);
        if (errorKey is not null && !_startupCancellation.IsCancellationRequested)
        {
            _gameLauncher.ReportFailure();
            _windowService.Show();
            await ShowLaunchFailureAsync(window, errorKey, _startupCancellation.Token);
        }
    }

    /// <summary>
    /// Attaches the native recovery dialog only once WinUI has connected the page to its visual tree.
    /// </summary>
    /// <param name="window">The owning tracker window.</param>
    /// <param name="errorKey">The localized game startup failure key.</param>
    /// <param name="cancellation">Cancellation on window destruction.</param>
    /// <returns>Completion after closing the alert or abandoning startup.</returns>
    private async Task ShowLaunchFailureAsync(Window window, string errorKey, CancellationToken cancellation)
    {
        if (window.Page is not { } page)
            return;

        if (!page.IsLoaded)
        {
            TaskCompletionSource loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
            EventHandler handler = (_, _) => loaded.TrySetResult();
            page.Loaded += handler;
            try
            {
                await loaded.Task.WaitAsync(cancellation);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                return;
            }
            finally
            {
                page.Loaded -= handler;
            }
        }

        if (cancellation.IsCancellationRequested || window.Handler?.PlatformView is not Microsoft.UI.Xaml.Window native ||
            native.Content?.XamlRoot is not { } root)
            return;

        LaunchFailureDialog alert = new()
        {
            XamlRoot = root,
            RequestedTheme = Microsoft.UI.Xaml.ElementTheme.Dark,
            Title = _text[TrackerGameLauncher.ErrorTitleKey].Value,
            Content = _text[errorKey].Value,
            CloseButtonText = _text[TrackerGameLauncher.CloseKey].Value
        };
        alert.Resources[_dialogMaxWidth] = 396d;
        await alert.ShowAsync();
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
        _startupCancellation.Cancel();
        await _shortcutService.StopAsync();
        await _connectionService.StopAsync();
        if (_achievementOverlay is not null)
            await _achievementOverlay.DisposeAsync();
    }
}
