using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Ironmon.Updater.Core;
using Ironmon.Updater.Infrastructure;

namespace Ironmon.Setup;

/// <summary>
/// Renders the shared painted header, Setup navigation and themed native controls.
/// </summary>
internal sealed partial class SetupWindow
{
    private const string _muted = "SetupMuted";
    private const string _border = "SetupBorder";
    private const string _surface = "SetupSurface";
    private const string _accent = "SetupAccent";
    private const string _warning = "SetupWarning";
    private const string _selected = "SetupSelected";
    private const string _notSelected = "SetupNotSelected";
    private const string _line = "SetupLine";
    private const string _soft = "SetupSoft";
    private const string _link = "SetupLinkButton";
    private const string _consent = "SetupConsent";
    private const string _selectedCard = "SetupSelectedCard";
    private const string _separator = "  ·  ";
    private const string _transition = "   →   ";
    private const string _folderIcon = "M2,6 Q2,4 4,4 H9 L11,7 H20 Q22,7 22,9 V18 Q22,20 20,20 H4 Q2,20 2,18 Z M2,10 H22";
    private const string _packageIcon = "M12,2 L22,7.5 V17 L12,22 L2,17 V7.5 Z M2,7.5 L12,13 L22,7.5 M12,13 V22 M7,5 L17,10";
    private const string _nextIcon = "M3,12 H21 M13,4 L21,12 L13,20";
    private const string _backIcon = "M21,12 H3 M11,4 L3,12 L11,20";
    private const string _downloadIcon = "M12,2 V16 M6,10 L12,16 L18,10 M3,15 V19 Q3,21 5,21 H19 Q21,21 21,19 V15";
    private const string _checkIcon = "M4,12 L10,18 L21,6";
    private const string _refreshIcon = "M3,11 A9,9 0 0 1 20,8 M20,3 V8 H15 M21,13 A9,9 0 0 1 4,16 M4,21 V16 H9";
    private const string _warningIcon = "M12,2 L23,21 H1 Z M12,9 V13 M12,17 V17.4";
    private const string _monitorIcon = "M2,4 H22 V17 H2 Z M12,17 V21 M8,21 H16";
    private const string _fileIcon = "M5,2 H14 L20,8 V22 H5 Z M14,2 V8 H20 M9,12 H16 M9,16 H14";
    private const string _gameIcon = "M8,5 H16 Q21,5 22,17 Q22,22 17,17 L15,15 H9 L7,17 Q2,22 2,17 Q3,5 8,5 Z M6,10 H10 M8,8 V12 M15,11 H15.4 M18,9 H18.4";
    private const string _helpIcon = "M22,12 A10,10 0 1 0 2,12 A10,10 0 1 0 22,12 M9,9 A3,3 0 1 1 13,12 L12,13 V14 M12,17 V17.3";

    /// <summary>
    /// Leaves additional room for the review table on short displays.
    /// </summary>
    /// <param name="sender">The client area of the native window.</param>
    /// <param name="args">The available size in device-independent units.</param>
    private void ResizeLayout(object sender, SizeChangedEventArgs args)
    {
        bool compact = args.NewSize.Height < 590;
        _banner.Height = _session.UpdateTarget is null ? compact ? 86 : 112 : compact ? 116 : 136;
        _steps.Margin = new Thickness(6, compact ? 10 : 14, 6, compact ? 10 : 14);
    }

    /// <summary>
    /// Crops the lake at its original aspect ratio and keeps the moon in view as the banner widens.
    /// </summary>
    /// <param name="sender">The painted header.</param>
    /// <param name="args">The new header dimensions.</param>
    private void CropBanner(object sender, SizeChangedEventArgs args)
    {
        var ratio = args.NewSize.Width / args.NewSize.Height;
        var width = Math.Min(1, ratio / 3);
        var height = Math.Min(1, 3 / ratio);
        var top = Math.Min((1 - height) * 0.39, 0.277 - height * 0.16);
        _lake.Viewbox = new Rect((1 - width) * 0.76, top, width, height);
    }

    /// <summary>
    /// Shows the reviewed version and distinguishes explicit test releases from automatic stable installs.
    /// </summary>
    /// <param name="title">The task currently displayed in the window.</param>
    private void Heading(string title)
    {
        _heading.Text = title;
        bool update = _session.UpdateTarget is not null;
        _versions.Visibility = update ? Visibility.Visible : Visibility.Collapsed;
        _testBadge.Visibility = _session.IsTestRelease ? Visibility.Visible : Visibility.Collapsed;
        var version = _session.Review?.Manifest.IronmonVersion ?? _session.SelectedReleaseVersion;
        if (update)
        {
            _eyebrow.Text = _page == 3 ? UpdaterText.SetupWindowComplete : UpdaterText.SetupWindowUpdate;
            var current = _session.Review?.Authorization.Request.CurrentVersion;
            _current.Text = _page != 3 && current is not null && current != version ? current + _transition : string.Empty;
            _target.Text = version;
            return;
        }

        if (_page == 0)
        {
            _eyebrow.Text = UpdaterText.SetupWindowBrand;
            return;
        }

        var label = _session.Destination?.InstalledFlavor is null && _session.Review?.Authorization.Purpose is null or InstallationPurpose.InstallGame
            ? UpdaterText.SetupWindowNewInstallation : UpdaterText.SetupWindowExistingInstallation;
        var release = version ?? UpdaterText.SetupWindowLatest;
        _eyebrow.Text = (label + _separator + (_session.IsTestRelease ? UpdaterText.SetupVersionsTestRelease(release) : release)).ToUpper(CultureInfo.CurrentCulture);
    }

    /// <summary>
    /// Shows numbered Setup steps and completion checks only when the player is choosing installation options.
    /// </summary>
    private void RenderSteps()
    {
        if (_session.UpdateTarget is not null)
        {
            _steps.Visibility = Visibility.Collapsed;
            _banner.Margin = new Thickness(0, 0, 0, 14);
            return;
        }

        _steps.Children.Clear();
        _steps.ColumnDefinitions.Clear();
        string[] labels = [UpdaterText.SetupWindow1Location, UpdaterText.SetupWindow2Options, UpdaterText.SetupWindow3Install, UpdaterText.SetupWindow4Ready];
        for (int index = 0; index < labels.Length; index++)
        {
            bool active = index == _page;
            bool complete = index < _page;
            if (index > 0)
            {
                _steps.ColumnDefinitions.Add(new ColumnDefinition());
                var connector = new Border { Background = Brush(index <= _page ? _selected : _border), Height = 1, Margin = new Thickness(12, 0, 12, 0) };
                Grid.SetColumn(connector, _steps.ColumnDefinitions.Count - 1);
                _steps.Children.Add(connector);
            }

            var color = Brush(active ? _selected : _muted);
            var step = new StackPanel { Orientation = Orientation.Horizontal };
            step.Children.Add(new Border
            {
                Width = 25,
                Height = 25,
                CornerRadius = new CornerRadius(13),
                BorderThickness = new Thickness(1),
                BorderBrush = Brush(active || complete ? _selected : _border),
                Background = Brush(active ? _selected : complete ? _selectedCard : _surface),
                Child = complete ? Outline(_checkIcon, _selected, 13) : new TextBlock
                {
                    Text = (index + 1).ToString(CultureInfo.CurrentCulture),
                    Foreground = active ? Brush(_surface) : color,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 12,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            });
            step.Children.Add(new TextBlock { Text = labels[index], VerticalAlignment = VerticalAlignment.Center, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 0), Foreground = color });
            _steps.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(step, _steps.ColumnDefinitions.Count - 1);
            _steps.Children.Add(step);
        }
    }

    /// <summary>
    /// Resolves a named color from the native theme.
    /// </summary>
    /// <param name="name">The resource key.</param>
    /// <returns>The shared brush.</returns>
    private Brush Brush(string name)
        => (Brush)FindResource(name);

    /// <summary>
    /// Draws a decorative outline beside a visible text label.
    /// </summary>
    /// <param name="geometry">The path commands.</param>
    /// <param name="color">The theme brush key.</param>
    /// <param name="size">The icon height and width in device-independent units.</param>
    /// <returns>The centered outline.</returns>
    private System.Windows.Shapes.Path Outline(string geometry, string color = _accent, int size = 17)
    {
        return new System.Windows.Shapes.Path
        {
            Width = size,
            Height = size,
            Data = Geometry.Parse(geometry),
            Stroke = Brush(color),
            StrokeThickness = size > 20 ? 2.5 : 1.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
    }

    /// <summary>
    /// Creates a card heading with a matching outline icon.
    /// </summary>
    /// <param name="text">The heading.</param>
    /// <param name="geometry">The section icon.</param>
    /// <returns>The heading row.</returns>
    private StackPanel Section(string text, string geometry)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Outline(geometry));
        row.Children.Add(new TextBlock { Text = text, FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(10, 0, 0, 0) });
        return row;
    }

    /// <summary>
    /// Groups related controls in a bordered gradient panel.
    /// </summary>
    /// <param name="children">The controls in reading order.</param>
    /// <returns>The panel added to the current page.</returns>
    private Border Card(params UIElement[] children)
    {
        var content = new StackPanel();
        foreach (var child in children)
            content.Children.Add(child);

        var panel = new Border
        {
            Child = content,
            Background = Brush(_surface),
            BorderBrush = Brush(_border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(17, 12, 17, 12),
            Margin = new Thickness(0, 0, 0, 12)
        };
        _body.Children.Add(panel);
        return panel;
    }

    /// <summary>
    /// Separates neighboring controls inside a shared card.
    /// </summary>
    /// <returns>A one-unit rule.</returns>
    private Border Divider()
        => new() { Background = Brush(_line), Height = 1 };

    /// <summary>
    /// Creates secondary text beneath a choice or field.
    /// </summary>
    /// <param name="text">The explanatory text.</param>
    /// <returns>The wrapped description.</returns>
    private TextBlock Description(string text)
        => new() { Text = text, FontSize = 12, Foreground = Brush(_muted), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };

    /// <summary>
    /// Creates a button with an optional icon and a plain accessible text label.
    /// </summary>
    /// <param name="text">The button label.</param>
    /// <param name="action">The action to invoke.</param>
    /// <param name="icon">The optional outline geometry.</param>
    /// <returns>The native button.</returns>
    private static Button Action(string text, Action action, string? icon = null)
    {
        var button = new Button { Content = text, Tag = icon, Margin = new Thickness(9, 0, 0, 0), MinWidth = 90 };
        button.Click += (_, _) => action();
        return button;
    }

    /// <summary>
    /// Creates a button for a serialized session operation.
    /// </summary>
    /// <param name="text">The button label.</param>
    /// <param name="action">The asynchronous operation.</param>
    /// <param name="primary">Whether Enter invokes the action.</param>
    /// <param name="icon">The optional outline geometry.</param>
    /// <returns>The native button.</returns>
    private static Button AsyncAction(string text, Func<Task> action, bool primary = false, string? icon = null)
    {
        var button = Action(text, async () => await action(), icon);
        button.IsDefault = primary;
        return button;
    }

    /// <summary>
    /// Styles a secondary action within a card or beside the primary footer controls.
    /// </summary>
    /// <param name="button">The configured action.</param>
    /// <returns>The compact button.</returns>
    private Button Link(Button button)
    {
        button.Style = (Style)FindResource(_link);
        button.Margin = new Thickness(0);
        button.MinWidth = 0;
        button.FontSize = 13;
        return button;
    }
}
