namespace Ironmon.Tracker.App;

/// <summary>
/// Presents recovery guidance when Microsoft Edge WebView2 is unavailable.
/// </summary>
internal sealed class WebView2MissingPage : ContentPage
{
    private const string _midnight = "#0D1022";
    private const string _dusk = "#363A63";
    private const string _text = "#E2E9FF";
    private const string _accent = "#B6A1FF";
    private const string _button = "#214B5A";
    private const string _outline = "#52C5BB";
    private const string _emblem = "◉";
    private static readonly Uri _downloadPage = new(TrackerApplicationConstants.WebView2DownloadUrl);

    /// <summary>
    /// Initializes the WebView2 recovery page.
    /// </summary>
    /// <param name="text">The localized tracker text.</param>
    internal WebView2MissingPage(IStringLocalizer<TrackerResources> text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Title = text["App.WebView.AppTitle"];
        Background = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0.55, 0.8),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(_dusk), 0f),
                new GradientStop(Color.FromArgb(_midnight), 1f)
            }
        };
        Label emblem = new()
        {
            Text = _emblem, TextColor = Color.FromArgb(_accent), FontSize = 58,
            HorizontalTextAlignment = TextAlignment.Center
        };
        Label heading = new()
        {
            Text = text["App.WebView.WebView2RequiredHeading"],
            FontSize = 24,
            HorizontalTextAlignment = TextAlignment.Center,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White
        };
        Label description = new()
        {
            Text = text["App.WebView.WebView2RequiredDescription"],
            FontSize = 15,
            HorizontalTextAlignment = TextAlignment.Center,
            TextColor = Color.FromArgb(_text)
        };
        Button installButton = new()
        {
            Text = text["App.WebView.WebView2DownloadButton"],
            BackgroundColor = Color.FromArgb(_button),
            BorderColor = Color.FromArgb(_outline),
            BorderWidth = 1,
            CornerRadius = 11,
            HorizontalOptions = LayoutOptions.Center,
            Padding = new Thickness(18, 12),
            TextColor = Colors.White
        };
        installButton.Clicked += OpenDownloadPage;
        Content = new VerticalStackLayout
        {
            Padding = new Thickness(32),
            Spacing = 18,
            VerticalOptions = LayoutOptions.Center,
            Children = { emblem, heading, description, installButton }
        };
    }

    /// <summary>
    /// Opens Microsoft's WebView2 Runtime download page.
    /// </summary>
    /// <param name="sender">The recovery button.</param>
    /// <param name="args">The click event arguments.</param>
    private async void OpenDownloadPage(object? sender, EventArgs args)
        => await Launcher.Default.OpenAsync(_downloadPage);
}
