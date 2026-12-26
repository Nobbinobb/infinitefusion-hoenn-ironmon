namespace Ironmon.Tracker.App;

/// <summary>
/// Presents recovery guidance when Microsoft Edge WebView2 is unavailable.
/// </summary>
internal sealed class WebView2MissingPage : ContentPage
{
    private const string _midnight = "#0C1025";
    private const string _horizon = "#151B36";
    private const string _dusk = "#343662";
    private const string _title = "#F7FAFF";
    private const string _text = "#D6E2FC";
    private const string _iconBackground = "#16131F";
    private const string _iconBorder = "#3C4265";
    private const string _buttonStart = "#26565E";
    private const string _buttonEnd = "#224558";
    private const string _outline = "#54ADA0";
    private const string _buttonText = "#B1FFED";
    private const string _emblem = "appiconLogo.scale-400.png";
    private const string _externalLink = "   ↗";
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
            EndPoint = new Point(0, 1),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(_horizon), 0f),
                new GradientStop(Color.FromArgb(_midnight), 1f)
            }
        };
        Border emblem = new()
        {
            BackgroundColor = Color.FromArgb(_iconBackground),
            Stroke = Color.FromArgb(_iconBorder),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 22 },
            Shadow = new Shadow { Brush = Brush.Black, Offset = new Point(0, 5), Radius = 16, Opacity = 0.4f },
            WidthRequest = 90,
            HeightRequest = 90,
            HorizontalOptions = LayoutOptions.Center,
            Content = new Image { Source = _emblem, Aspect = Aspect.AspectFit }
        };
        Label heading = new()
        {
            Text = text["App.WebView.WebView2RequiredHeading"],
            FontSize = 26,
            CharacterSpacing = -0.3,
            Margin = new Thickness(0, -2, 0, -3),
            HorizontalTextAlignment = TextAlignment.Center,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb(_title)
        };
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level1);
        Label description = new()
        {
            Text = text["App.WebView.WebView2RequiredDescription"],
            FontSize = 16,
            LineHeight = 1.45,
            MaximumWidthRequest = 347,
            Margin = new Thickness(0, -1, 0, 7),
            HorizontalOptions = LayoutOptions.Center,
            HorizontalTextAlignment = TextAlignment.Center,
            TextColor = Color.FromArgb(_text)
        };
        Button installButton = new()
        {
            Text = text["App.WebView.WebView2DownloadButton"].Value + _externalLink,
            Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.32),
                EndPoint = new Point(1, 0.68),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(_buttonStart), 0f),
                    new GradientStop(Color.FromArgb(_buttonEnd), 1f)
                }
            },
            BorderColor = Color.FromArgb(_outline),
            BorderWidth = 1,
            CornerRadius = 11,
            FontSize = 15,
            FontFamily = "Segoe UI Semibold",
            MinimumHeightRequest = 46,
            HorizontalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(19, 13, 21, 11),
            TextColor = Color.FromArgb(_buttonText)
        };
        SemanticProperties.SetDescription(installButton, text["App.WebView.WebView2DownloadButton"]);
        installButton.Clicked += OpenDownloadPage;
        VerticalStackLayout recovery = new()
        {
            Padding = new Thickness(32),
            Spacing = 20,
            VerticalOptions = LayoutOptions.Center,
            Children = { emblem, heading, description, installButton }
        };
        Content = new Grid
        {
            Background = new RadialGradientBrush
            {
                Center = new Point(0.085, 0),
                Radius = 0.75,
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(_dusk), 0f),
                    new GradientStop(Color.FromArgb(_dusk).WithAlpha(0f), 1f)
                }
            },
            Children = { recovery }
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
