using Native = Microsoft.UI.Xaml.Controls;

namespace Ironmon.Tracker.App;

/// <summary>
/// Keeps the native close command across the full width of the single-action launch alert.
/// </summary>
internal sealed partial class LaunchFailureDialog : Native.ContentDialog
{
    private const string _closeButton = "CloseButton";
    private const string _contentScrollViewer = "ContentScrollViewer";
    private const string _title = "Title";

    /// <summary>
    /// Spans the available command columns while preserving WinUI focus and dismissal behavior.
    /// </summary>
    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild(_contentScrollViewer) is Native.ScrollViewer { Content: Native.Grid body })
        {
            body.Padding = new Microsoft.UI.Xaml.Thickness(23, 22, 25, 27);
        }

        if (GetTemplateChild(_title) is Native.ContentControl heading)
        {
            heading.Margin = new Microsoft.UI.Xaml.Thickness(-1, 0, 0, 11);
        }

        if (GetTemplateChild(_closeButton) is Native.Button { Parent: Native.Grid commands } button
            && commands.ColumnDefinitions.Count > 1)
        {
            Native.Grid.SetColumn(button, 0);
            Native.Grid.SetColumnSpan(button, commands.ColumnDefinitions.Count);
            commands.Padding = new Microsoft.UI.Xaml.Thickness(24, 21, 25, 21);
            button.MinHeight = 36;
            button.CornerRadius = new Microsoft.UI.Xaml.CornerRadius(4);
            button.FontWeight = Microsoft.UI.Text.FontWeights.Medium;
            if (!new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast)
            {
                button.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 58, 58, 58));
                button.BorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 213, 235, 255));
                button.BorderThickness = new Microsoft.UI.Xaml.Thickness(2);
            }
        }
    }
}
