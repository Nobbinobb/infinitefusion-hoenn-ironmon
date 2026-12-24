using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Ironmon.Updater.Core;
using Ironmon.Updater.Infrastructure;
using Microsoft.Win32;

namespace Ironmon.Setup;

/// <summary>
/// Presents the installation destination, release catalog and package options.
/// </summary>
internal sealed partial class SetupWindow
{
    private const string _packageGroup = "TrackerPackage";
    private const string _helpSymbol = "?";
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly TextBlock _previewLabel = new() { FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _previewPath = new() { TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13, Margin = new Thickness(0, 3, 0, 0) };
    private readonly StackPanel _preview = new() { Margin = new Thickness(0, 12, 0, 0) };

    /// <summary>
    /// Displays the location picker and the independently expandable release catalog.
    /// </summary>
    private void RenderLocation()
    {
        Heading(UpdaterText.SetupWindowChooseYourGameFolder);
        var instructions = Description(UpdaterText.SetupWindowChooseAParentOrExistingGameFolder(SetupPreparation.InstallationDirectoryName));
        instructions.FontSize = 14;
        instructions.Foreground = Brush(_soft);
        instructions.Margin = new Thickness(0, 10, 0, 12);
        var folder = new DockPanel();
        var browse = Action(UpdaterText.SetupWindowBrowse, () =>
        {
            var picker = new OpenFolderDialog { Title = UpdaterText.SetupWindowChooseTheInfiniteFusionInstallationFolder };
            if (picker.ShowDialog(this) == true)
                _destination.Text = picker.FolderName;
        }, _folderIcon);

        DockPanel.SetDock(browse, Dock.Right);
        folder.Children.Add(browse);
        folder.Children.Add(_destination);
        if (_preview.Parent is Panel parent)
            parent.Children.Remove(_preview);

        if (_preview.Children.Count == 0)
        {
            _previewLabel.Foreground = Brush(_selected);
            _preview.Children.Add(Divider());
            var details = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var icon = Outline(_folderIcon, _selected);
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Margin = new Thickness(0, 2, 10, 0);
            details.Children.Add(icon);
            var text = new StackPanel();
            text.Children.Add(_previewLabel);
            text.Children.Add(_previewPath);
            details.Children.Add(text);
            _preview.Children.Add(details);
        }

        _preview.Visibility = _advancedVersions ? Visibility.Collapsed : Visibility.Visible;
        Card(Section(UpdaterText.SetupWindowInstallationFolder, _folderIcon), instructions, folder, _preview).Padding = new Thickness(17, 16, 17, 16);
        SchedulePreview();
        AddVersionSelection();
        _continue = AsyncAction(UpdaterText.SetupWindowContinue, ContinueAsync, true, _nextIcon);
    }

    /// <summary>
    /// Defers read-only folder inspection while the user is still editing the path.
    /// </summary>
    private void SchedulePreview()
    {
        _previewTimer.Stop();
        _previewLabel.Text = UpdaterText.SetupWindowReviewFolder;
        _previewPath.Text = _destination.Text;
        _previewPath.ToolTip = _destination.Text;
        _previewTimer.Start();
    }

    /// <summary>
    /// Previews the same destination that Continue validates, ignoring results for earlier edits.
    /// </summary>
    /// <param name="sender">The folder preview timer.</param>
    /// <param name="args">The elapsed timer event.</param>
    private async void InspectFolder(object? sender, EventArgs args)
    {
        _previewTimer.Stop();
        string selection = _destination.Text;
        string label;
        string detail;
        try
        {
            var destination = await Task.Run(() => SetupPreparation.ResolveDestination(selection));
            detail = destination.Root;
            bool existing = destination.InstalledFlavor is not null || string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(selection)), detail, StringComparison.OrdinalIgnoreCase);
            label = existing ? UpdaterText.SetupWindowExistingInstallation : UpdaterText.SetupWindowNewInstallation;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException or System.Text.Json.JsonException)
        {
            label = UpdaterText.SetupWindowDestination;
            detail = error.Message;
        }

        if (_page != 0 || _destination.Text != selection)
            return;

        _previewLabel.Text = label;
        _previewPath.Text = detail;
        _previewPath.ToolTip = detail;
    }

    /// <summary>
    /// Describes the actual selection even when the version list is collapsed.
    /// </summary>
    /// <returns>The automatic default, explicit version or unavailability status.</returns>
    private string VersionSummary()
    {
        if (_session.SelectedReleaseVersion is not { } version)
            return UpdaterText.SetupWindowLatest;

        if (!_session.CanReviewReleaseSelection)
            return UpdaterText.SetupVersionsUnavailableChoice(version);

        return _session.IsTestRelease ? UpdaterText.SetupVersionsTestRelease(version) : version;
    }

    /// <summary>
    /// Adds an optional release selector while retaining the automatic latest default and explicit disabled reasons.
    /// </summary>
    private void AddVersionSelection()
    {
        var versions = new ComboBox { MaxDropDownHeight = 240, MinHeight = 30, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brush(_surface), Foreground = Foreground };
        versions.Resources[SystemColors.WindowBrushKey] = Brush(_surface);
        versions.Resources[SystemColors.WindowTextBrushKey] = Foreground;
        versions.Items.Add(new ComboBoxItem { Content = UpdaterText.SetupVersionsLatest, IsSelected = _session.SelectedReleaseVersion is null });
        foreach (var choice in _session.ReleaseChoices)
        {
            var label = choice.CanInstall ? UpdaterText.SetupVersionsChoice(choice.Version, choice.GameVersion!) : UpdaterText.SetupVersionsUnavailableChoice(choice.Version);
            if (choice.IsTestRelease)
                label = UpdaterText.SetupVersionsTestRelease(label);

            var item = new ComboBoxItem { Content = label, Tag = choice.Version, IsEnabled = choice.CanInstall, IsSelected = _session.SelectedReleaseVersion == choice.Version, ToolTip = choice.UnavailableReason };
            ToolTipService.SetShowOnDisabled(item, true);
            versions.Items.Add(item);
        }

        if (_session.SelectedReleaseVersion is { } selected && !_session.ReleaseChoices.Any(choice => choice.Version == selected))
            versions.Items.Add(new ComboBoxItem { Content = UpdaterText.SetupVersionsUnavailableChoice(selected), Tag = selected, IsEnabled = false, IsSelected = true, ToolTip = UpdaterText.SetupVersionsUnavailable });

        AutomationProperties.SetName(versions, UpdaterText.SetupVersionsAdvanced);
        var summary = new TextBlock { Foreground = Brush(_selected), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Text = VersionSummary() };
        versions.SelectionChanged += (_, _) =>
        {
            if (versions.SelectedItem is ComboBoxItem item && item.IsEnabled)
            {
                _session.SelectReleaseVersion(item.Tag as string);
                summary.Text = VersionSummary();
            }
        };

        var row = new Grid { Margin = new Thickness(0, 8, 0, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(versions);
        var refresh = AsyncAction(UpdaterText.SetupVersionsRefresh, RefreshVersionsAsync, icon: _refreshIcon);
        Grid.SetColumn(refresh, 1);
        row.Children.Add(refresh);
        var content = new StackPanel();
        content.Children.Add(row);
        content.Children.Add(Description(UpdaterText.SetupVersionsHint));
        var header = new DockPanel();
        DockPanel.SetDock(summary, Dock.Right);
        header.Children.Add(summary);
        var title = new StackPanel();
        title.Children.Add(Section(UpdaterText.SetupWindowVersion, _packageIcon));
        var caption = Description(UpdaterText.SetupWindowAdvanced);
        caption.Margin = new Thickness(27, 2, 0, 0);
        title.Children.Add(caption);
        header.Children.Add(title);
        var advanced = new Expander { Header = header, Content = content, IsExpanded = _advancedVersions };
        AutomationProperties.SetName(advanced, UpdaterText.SetupVersionsAdvanced);
        advanced.Expanded += async (_, _) =>
        {
            _advancedVersions = true;
            _preview.Visibility = Visibility.Collapsed;
            if (_session.ReleaseChoices.Count == 0)
                await RefreshVersionsAsync();
        };
        advanced.Collapsed += (_, _) =>
        {
            _advancedVersions = false;
            _preview.Visibility = Visibility.Visible;
        };
        _body.Children.Add(advanced);
    }

    /// <summary>
    /// Refreshes current release and game availability before rebuilding the expanded selector.
    /// </summary>
    /// <returns>The complete cancellable availability refresh.</returns>
    private async Task RefreshVersionsAsync()
    {
        await _session.LoadReleaseChoicesAsync();
        Render();
    }

    /// <summary>
    /// Preserves the package on an existing installation and offers both flavors for a fresh one.
    /// </summary>
    private void RenderOptions()
    {
        Heading(UpdaterText.SetupWindowMakeItYours);
        if (!_session.CanSelectRuntimeRequired)
            _flavor = ReleaseProtocol.SelfContained;

        var heading = Section(UpdaterText.SetupWindowPackageSection, _packageIcon);
        heading.Margin = new Thickness(0, 0, 0, 10);
        _body.Children.Add(heading);
        if (_session.Destination?.InstalledFlavor is { } installedFlavor)
        {
            Card(new TextBlock { Text = PackageLabel(installedFlavor), FontWeight = FontWeights.SemiBold }, Description(UpdaterText.SetupWindowSetupKeepsThePackageUsedByThisInstallation));
        }
        else
        {
            var packages = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            packages.ColumnDefinitions.Add(new ColumnDefinition());
            packages.ColumnDefinitions.Add(new ColumnDefinition());
            var included = PackageChoice(ReleaseProtocol.SelfContained, UpdaterText.SetupWindowRecommendedNoSeparateNETInstallationNeeded);
            included.Margin = new Thickness(0, 0, 6, 0);
            packages.Children.Add(included);
            var runtime = _session.CanSelectRuntimeRequired ? UpdaterText.SetupWindowSmallerDownloadRequiresTheMatchingNETRuntime : UpdaterText.SetupWindowMissingRuntime;
            var required = PackageChoice(ReleaseProtocol.RuntimeRequired, runtime);
            required.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(required, 1);
            packages.Children.Add(required);
            _body.Children.Add(packages);
        }

        var extras = new StackPanel();
        extras.Children.Add(Option(UpdaterText.SetupWindowDownloadSpriteSheets, _sprites, value => _sprites = value, UpdaterText.SetupWindowLargeOptionalDownloadYouCanAlsoDownloadSpritesLater));
        extras.Children.Add(Divider());
        extras.Children.Add(Option(UpdaterText.SetupWindowCreateADesktopShortcut, _shortcut, value => _shortcut = value, UpdaterText.SetupWindowShortcutHint));
        if (_session.NeedsWebView)
        {
            extras.Children.Add(Divider());
            extras.Children.Add(WebViewOption());
        }

        Card(extras).Padding = new Thickness(17, 6, 17, 6);
        _back = Action(UpdaterText.SetupWindowBack, () => Navigate(0), _backIcon);
        _continue = AsyncAction(UpdaterText.SetupWindowReviewInstallation, ReviewAsync, true, _nextIcon);
    }

    /// <summary>
    /// Requests separate consent before downloading the required browser runtime from Microsoft.
    /// </summary>
    /// <returns>The unchecked prerequisite unless the player already approved it.</returns>
    private CheckBox WebViewOption()
    {
        return Option(UpdaterText.SetupWindowInstallMicrosoftWebView2RequiredByTheTracker, _webViewConsent, value =>
        {
            _webViewConsent = value;
            if (_session.UpdateTarget is not null)
                Render();
        }, UpdaterText.SetupWindowDownloadedFromMicrosoftAfterYouChooseInstallWindowsMay, true);
    }

    /// <summary>
    /// Names a package by the prerequisite decision the player needs to make.
    /// </summary>
    /// <param name="flavor">The observed or selected package flavor.</param>
    /// <returns>The concise visible package name.</returns>
    private static string PackageLabel(string flavor)
        => flavor == ReleaseProtocol.SelfContained ? UpdaterText.SetupWindowRuntimeIncluded : UpdaterText.SetupWindowRuntimeRequired;

    /// <summary>
    /// Creates one of the two mutually exclusive package choices available to new installations.
    /// </summary>
    /// <param name="flavor">The release package identity.</param>
    /// <param name="description">The prerequisite explanation.</param>
    /// <returns>The themed native radio choice.</returns>
    private FrameworkElement PackageChoice(string flavor, string description)
    {
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = PackageLabel(flavor), FontWeight = FontWeights.SemiBold });
        content.Children.Add(Description(description));
        if (flavor == ReleaseProtocol.SelfContained)
            content.Children.Add(new TextBlock { Text = UpdaterText.SetupWindowRecommended, FontSize = 12, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 0), Foreground = Brush(_selected) });

        var choice = new RadioButton { Content = content, GroupName = _packageGroup, IsChecked = _flavor == flavor, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(choice, PackageLabel(flavor));
        choice.Checked += (_, _) =>
        {
            if (choice.IsEnabled)
                _flavor = flavor;
        };

        if (flavor != ReleaseProtocol.RuntimeRequired || _session.CanSelectRuntimeRequired)
            return choice;

        choice.IsEnabled = false;
        var runtimeUnavailable = TrackerRuntimeCompatibility.TrackerRuntimeUnavailable;
        choice.ToolTip = runtimeUnavailable;
        ToolTipService.SetShowOnDisabled(choice, true);
        AutomationProperties.SetHelpText(choice, runtimeUnavailable);
        var help = Action(_helpSymbol, () => MessageBox.Show(this, runtimeUnavailable, UpdaterText.SetupTrackerRuntimeHelp, MessageBoxButton.OK, MessageBoxImage.Information));
        help.ToolTip = runtimeUnavailable;
        help.Width = 24;
        help.MinWidth = 24;
        help.MinHeight = 24;
        help.Height = 24;
        help.Padding = new Thickness(2);
        help.Margin = new Thickness(5, 0, 0, 0);
        help.VerticalAlignment = VerticalAlignment.Top;
        AutomationProperties.SetName(help, UpdaterText.SetupTrackerRuntimeHelp);
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(choice);
        Grid.SetColumn(help, 1);
        row.Children.Add(help);
        return row;
    }

    /// <summary>
    /// Builds a keyboard-accessible optional choice.
    /// </summary>
    /// <param name="text">The visible label.</param>
    /// <param name="selected">The stored selection.</param>
    /// <param name="changed">The explicit choice callback.</param>
    /// <param name="description">An optional short explanation grouped with its checkbox.</param>
    /// <param name="consent">Whether to require an explicit checkbox instead of an optional switch.</param>
    /// <returns>The native checkbox.</returns>
    private CheckBox Option(string text, bool selected, Action<bool> changed, string? description = null, bool consent = false)
    {
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
        if (description is not null)
            content.Children.Add(Description(description));

        var checkbox = new CheckBox { Content = content, IsChecked = selected };
        if (consent)
            checkbox.Style = (Style)FindResource(_consent);

        AutomationProperties.SetName(checkbox, text);
        checkbox.Click += (_, _) => changed(checkbox.IsChecked == true);
        return checkbox;
    }
}
