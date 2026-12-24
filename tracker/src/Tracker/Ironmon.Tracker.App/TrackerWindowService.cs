using Microsoft.UI.Windowing;

namespace Ironmon.Tracker.App;

/// <summary>
/// Temporarily expands the fixed tracker window to its current monitor and restores its compact placement.
/// </summary>
public sealed class TrackerWindowService
{
    private Window? _window;
    private OverlappedPresenter? _presenter;
    private double _normalHeight;
    private double _normalWidth;
    private double _normalX;
    private double _normalY;

    /// <summary>
    /// Initializes native tracker-window coordination.
    /// </summary>
    public TrackerWindowService()
    {
    }

    /// <summary>
    /// Gets whether the native tracker window currently occupies its monitor work area.
    /// </summary>
    public bool IsMaximized { get; private set; }

    /// <summary>
    /// Toggles the tracker between its compact placement and the current monitor work area.
    /// </summary>
    /// <returns>Whether the window is maximized after the operation.</returns>
    public Task<bool> ToggleMaximizedAsync()
        => MainThread.InvokeOnMainThreadAsync(ToggleMaximized);

    /// <summary>
    /// Restores the compact tracker window when it is currently maximized.
    /// </summary>
    /// <returns>A task representing the native window operation.</returns>
    public Task RestoreAsync()
        => MainThread.InvokeOnMainThreadAsync(Restore);

    /// <summary>
    /// Attaches the native window and keeps normal tracker resizing disabled.
    /// </summary>
    /// <param name="window">The MAUI tracker window.</param>
    /// <param name="presenter">The native overlapped-window presenter.</param>
    internal void Attach(Window window, OverlappedPresenter presenter)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(presenter);
        _window = window;
        _presenter = presenter;
        if (window.Page is { } page)
        {
            page.SizeChanged += FitContent;
            FitContent(page, EventArgs.Empty);
        }
        presenter.IsMaximizable = false;
        presenter.IsResizable = false;
    }

    /// <summary>
    /// Minimizes the window while connection services keep running.
    /// </summary>
    internal void Minimize()
        => _presenter?.Minimize();

    /// <summary>
    /// Restores the attached tracker window to display startup failures.
    /// </summary>
    internal void Show()
        => _presenter?.Restore();

    /// <summary>
    /// Compensates for Windows title bars and frame insets using the first measured page size in logical pixels.
    /// </summary>
    /// <param name="sender">The native page containing the tracker web view.</param>
    /// <param name="args">The page layout change.</param>
    private void FitContent(object? sender, EventArgs args)
    {
        if (_window is null || sender is not Page page || page.Width < 1 || page.Height < 1 || _window.Width < 1 || _window.Height < 1)
            return;

        page.SizeChanged -= FitContent;
        if (IsMaximized)
            return;

        const double contentWidth = 480;
        const double contentHeight = 810;
        double width = contentWidth + Math.Clamp(_window.Width - page.Width, 0, 60);
        double height = contentHeight + Math.Clamp(_window.Height - page.Height, 0, 90);
        _window.MinimumWidth = _window.MinimumHeight = 0;
        _window.MaximumWidth = width;
        _window.MaximumHeight = height;
        _window.Width = _window.MinimumWidth = width;
        _window.Height = _window.MinimumHeight = height;
    }

    /// <summary>
    /// Performs the native maximize or restore operation on the UI thread.
    /// </summary>
    /// <returns>Whether the window is maximized after the operation.</returns>
    private bool ToggleMaximized()
    {
        if (_window is null || _presenter is null)
            return false;

        if (IsMaximized)
        {
            Restore();
            return false;
        }

        _normalX = _window.X;
        _normalY = _window.Y;
        _normalWidth = _window.Width;
        _normalHeight = _window.Height;
        _window.MaximumWidth = double.PositiveInfinity;
        _window.MaximumHeight = double.PositiveInfinity;
        _presenter.IsResizable = true;
        _presenter.IsMaximizable = true;
        _presenter.Maximize();
        IsMaximized = true;
        return true;
    }

    /// <summary>
    /// Restores the captured compact placement and fixed-size policy on the UI thread.
    /// </summary>
    private void Restore()
    {
        if (!IsMaximized || _window is null || _presenter is null)
            return;

        _presenter.Restore();
        _window.X = _normalX;
        _window.Y = _normalY;
        _window.Width = _normalWidth;
        _window.Height = _normalHeight;
        _window.MinimumWidth = _window.MaximumWidth = _normalWidth;
        _window.MinimumHeight = _window.MaximumHeight = _normalHeight;
        _presenter.IsMaximizable = false;
        _presenter.IsResizable = false;
        IsMaximized = false;
    }
}
