using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ironmon.Setup.Tests;

/// <summary>
/// Writes offscreen native layout previews without launching the installer or recovery workflow.
/// </summary>
internal static class WindowPreview
{
    private const string _artifacts = "rendered-setup";
    private const string _fullWindow = "window";

    /// <summary>
    /// Saves the arranged WPF surface at its measured size and 96 dots per inch.
    /// </summary>
    /// <param name="surface">The arranged native controls.</param>
    /// <param name="name">The fixed image file name.</param>
    /// <param name="fullWindow">Whether the preview includes the window frame at its default size.</param>
    internal static void Save(FrameworkElement surface, string name, bool fullWindow = false)
    {
        var bitmap = new RenderTargetBitmap((int)surface.ActualWidth, (int)surface.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(surface);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var directory = Path.Combine(AppContext.BaseDirectory, _artifacts);
        if (fullWindow)
            directory = Path.Combine(directory, _fullWindow);

        Directory.CreateDirectory(directory);
        using var output = File.Create(Path.Combine(directory, name));
        encoder.Save(output);
    }
}
