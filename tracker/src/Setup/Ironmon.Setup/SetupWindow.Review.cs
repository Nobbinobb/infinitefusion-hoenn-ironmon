using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Ironmon.Setup.Core;
using Ironmon.Updater.Core;
using Ironmon.Updater.Infrastructure;

namespace Ironmon.Setup;

/// <summary>
/// Presents authenticated installation details, prerequisite consent and per-file decisions.
/// </summary>
internal sealed partial class SetupWindow
{
    private const string _numberFormat = "N1";
    private const string _dateFormat = "g";

    /// <summary>
    /// Chooses the review, recovery or blocking state and exposes only applicable actions.
    /// </summary>
    private void RenderReview()
    {
        if (_session.UpdateTarget is null || _showConflicts)
            _back = Action(UpdaterText.SetupWindowBack, BackFromReview, _backIcon);

        if (_showConflicts && _session.Review is { } conflictReview)
        {
            Heading(UpdaterText.SetupWindowReviewChangedFiles);
            RenderConflict(conflictReview);
            return;
        }

        bool ready = _session.Review is not null && _session.Error is null && !_session.WasCancelled;
        _retry = AsyncAction(UpdaterText.SetupWindowCheckAgain, ReviewAsync, !ready && _session.RecoveryId is null, _refreshIcon);
        if (ready && _session.Review is { } review)
        {
            Heading(UpdaterText.SetupWindowReadyToInstall);
            RenderReviewDetails(review, _retry);
            _install = AsyncAction(review.AlreadyCurrent ? UpdaterText.SetupWindowFinishSetup : UpdaterText.SetupWindowInstall, () => _session.InstallAsync(_sprites, _shortcut, _webViewConsent), true, _downloadIcon);
            return;
        }

        if (_session.RecoveryId is not null)
        {
            Heading(UpdaterText.SetupWindowRecoverInstallation);
            Card(Section(_session.Status, _refreshIcon), Description(UpdaterText.SetupWindowRecoveryRestoresACompleteInstallationFromItsVerifiedBackups));
            _install = AsyncAction(UpdaterText.SetupWindowRecoverInstallation, _session.RecoverAsync, true, _refreshIcon);
            _actions.Children.Add(_retry);
        }
        else if (_session.NeedsRunConfirmation)
        {
            Heading(UpdaterText.SetupWindowFinishYourRunFirst);
            Card(Message(_session.Error ?? _session.Status), Divider(), Option(UpdaterText.SetupWindowMyIronmonRunIsFinished, _noActiveRun, value => { _noActiveRun = value; Refresh(); }, consent: true));
        }
        else
        {
            Heading(ReviewStatus());
            Card(Message(_session.Error ?? _session.Status));
        }
    }

    /// <summary>
    /// Distinguishes initial checks, cancellation, recovery and a failed review.
    /// </summary>
    /// <returns>The heading for a review without an installable plan.</returns>
    private string ReviewStatus()
    {
        if (_session.WasCancelled)
            return UpdaterText.UpdaterWindowUpdateCancelled;

        if (_session.Error is not null)
            return _session.Review is null ? UpdaterText.SetupWindowUnableToReviewInstallation : UpdaterText.UpdaterWindowUpdateAttention;

        return _session.InstallationRoot is null ? UpdaterText.SetupWindowCheckingYourInstallation : UpdaterText.SetupWindowCheckAgain;
    }

    /// <summary>
    /// Displays bounded instructions or an error, with the entire diagnostic available on hover.
    /// </summary>
    /// <param name="text">The message from the current operation.</param>
    /// <returns>The wrapped message.</returns>
    private TextBlock Message(string text)
        => new() { Text = text, ToolTip = text, Foreground = Brush(_warning), TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 170, Margin = new Thickness(0, 8, 0, 12) };

    /// <summary>
    /// Builds the component and download summary from the signed review.
    /// </summary>
    /// <param name="review">The authenticated installation review.</param>
    /// <param name="retry">The action to request a fresh installation plan.</param>
    private void RenderReviewDetails(SetupReview review, Button retry)
    {
        List<ReviewDetail> rows =
        [
            new(_folderIcon, UpdaterText.SetupWindowDestination, review.Authorization.Request.InstallationRoot, string.Empty),
            new(_packageIcon, UpdaterText.SetupReviewIronmon, review.Manifest.IronmonVersion, DownloadSize(review.PackageBytes), SizeHint: UpdaterText.SetupReviewIronmonSizeHint),
            new(_gameIcon, UpdaterText.SetupReviewGame, review.Manifest.Game.VersionLabel, DownloadSize(review.IncludesGame ? review.GameDownloadBytes : 0, review.IncludesGame), SizeHint: UpdaterText.SetupReviewGameEstimateHint),
            new(_monitorIcon, UpdaterText.SetupReviewTrackerPackage, PackageLabel(review.Authorization.Request.Flavor), string.Empty)
        ];

        bool showSetupOptions = _session.UpdateTarget is null;
        if (showSetupOptions)
        {
            var spriteEstimate = _session.SpriteDownloadEstimate;
            var spriteSize = spriteEstimate is null ? UpdaterText.SetupReviewVaries : DownloadSize(spriteEstimate.Bytes, true);
            var spriteHint = spriteEstimate is null ? UpdaterText.SetupReviewSpritesSizeHint : UpdaterText.SetupReviewSpritesMeasuredHint(spriteEstimate.MeasuredAt.ToLocalTime().ToString(_dateFormat, CultureInfo.CurrentCulture));
            rows.Add(new(_downloadIcon, UpdaterText.SetupReviewSpriteLibrary, Selection(_sprites), _sprites ? spriteSize : string.Empty, _sprites, SizeHint: spriteHint));
            rows.Add(new(_nextIcon, UpdaterText.SetupReviewDesktopShortcut, Selection(_shortcut), string.Empty, _shortcut));
        }

        if (_session.NeedsWebView && !_session.IsBusy)
            rows.Add(new(_monitorIcon, UpdaterText.SetupReviewWebView, Selection(_webViewConsent), DownloadSize(_session.WebViewDownloadBytes), _webViewConsent, true));

        var summary = SetupDownloadSummary.Create(review, _session.NeedsWebView && _webViewConsent, _session.WebViewDownloadBytes, showSetupOptions && _sprites, _session.SpriteDownloadEstimate?.Bytes);
        var totalHint = review.SupportDownloadBytes > 0 ? UpdaterText.SetupReviewTotalHint(DownloadSize(review.SupportDownloadBytes)) : UpdaterText.SetupReviewCachedTotalHint;
        if (summary.Incomplete)
            totalHint += Environment.NewLine + UpdaterText.SetupReviewIncompleteHint;

        int conflicts = review.Plan.Entries.Count(entry => entry.Action == FilePlanAction.Conflict);
        var details = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(retry, Dock.Right);
        header.Children.Add(Link(retry));
        header.Children.Add(Section(UpdaterText.SetupWindowDetails, _packageIcon));
        details.Children.Add(header);
        int height = rows.Count switch
        {
            >= 7 => conflicts > 0 ? 23 : 26,
            6 => conflicts > 0 ? 27 : 32,
            5 => conflicts > 0 ? 23 : 28,
            _ => 36
        };
        foreach (var row in rows)
        {
            details.Children.Add(Divider());
            details.Children.Add(DetailRow(row, height));
        }

        if (conflicts > 0)
        {
            details.Children.Add(Divider());
            var changes = new DockPanel();
            var button = Link(Action(UpdaterText.SetupWindowChangedFilesCount(conflicts), () =>
            {
                _conflictIndex = 0;
                _showConflicts = true;
                Render();
            }, _nextIcon));
            button.Foreground = Brush(_warning);
            DockPanel.SetDock(button, Dock.Right);
            changes.Children.Add(button);
            changes.Children.Add(DetailLabel(_fileIcon, UpdaterText.SetupReviewLocalChanges));
            details.Children.Add(changes);
        }

        var total = new DockPanel { Margin = new Thickness(0, 5, 0, 2), ToolTip = totalHint };
        var totalSize = DownloadSize(summary.KnownBytes, summary.Estimated || summary.Incomplete);
        var amount = new TextBlock { Text = summary.Incomplete ? UpdaterText.SetupReviewPartialSize(totalSize) : totalSize, Foreground = Brush(_selected), FontWeight = FontWeights.Bold, FontSize = 16 };
        DockPanel.SetDock(amount, Dock.Right);
        total.Children.Add(amount);
        total.Children.Add(DetailLabel(_downloadIcon, UpdaterText.SetupReviewEstimatedDownload));
        details.Children.Add(Divider());
        details.Children.Add(total);
        details.Children.Add(Description(UpdaterText.SetupReviewRunHistorySpace));
        var card = Card(details);
        card.Padding = new Thickness(17, 6, 17, 8);
        card.Margin = new Thickness(0, 0, 0, 8);
        RenderReminder();
    }

    /// <summary>
    /// Keeps the save reminder and any missing browser prerequisite visible before installation.
    /// </summary>
    private void RenderReminder()
    {
        var help = Action(UpdaterText.SetupReviewWhatHappensNext, () => MessageBox.Show(this, UpdaterText.SetupWindowSaveYourGameBeforeInstallingSetupWillCloseThe, UpdaterText.SetupReviewWhatHappensNext, MessageBoxButton.OK, MessageBoxImage.Information), _helpIcon);
        _leading.Children.Add(Link(help));
        var warning = new StackPanel { Orientation = _session.UpdateTarget is null ? Orientation.Horizontal : Orientation.Vertical };
        warning.Children.Add(new TextBlock { Text = UpdaterText.SetupReviewSaveReminder, Foreground = Brush(_warning), FontWeight = FontWeights.SemiBold });
        if (_session.UpdateTarget is not null && _session.NeedsWebView)
        {
            warning.Children.Add(WebViewOption());
        }
        else if (_session.UpdateTarget is not null)
        {
            warning.Children.Add(Description(UpdaterText.SetupWindowSaveWarning));
        }
        else if (_session.NeedsWebView && !_webViewConsent)
        {
            var prerequisite = Description(UpdaterText.SetupWindowGoBackToOptionsAndSelectTheRequiredMicrosoft);
            prerequisite.Margin = new Thickness(12, 2, 0, 0);
            warning.Children.Add(prerequisite);
        }

        var row = new DockPanel();
        var icon = Outline(_warningIcon, _warning);
        icon.Margin = new Thickness(0, 0, 12, 0);
        row.Children.Add(icon);
        row.Children.Add(warning);
        _body.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(36, 255, 202, 143)), CornerRadius = new CornerRadius(11), Padding = new Thickness(15, 7, 15, 7), Child = row });
    }

    /// <summary>
    /// Keeps the label, value and component size distinct, including the complete path on hover.
    /// </summary>
    /// <param name="row">The component description.</param>
    /// <param name="height">The row height in device-independent units.</param>
    /// <returns>The aligned component row.</returns>
    private DockPanel DetailRow(ReviewDetail row, int height)
    {
        var panel = new DockPanel { Height = height };
        var label = DetailLabel(row.Icon, row.Label, row.Required);
        panel.Children.Add(label);
        if (row.Size.Length > 0)
        {
            var size = new TextBlock { Text = row.Size, ToolTip = row.SizeHint, Foreground = Brush(_muted), TextAlignment = TextAlignment.Right, FontSize = 12, Width = 110, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(size, Dock.Right);
            panel.Children.Add(size);
        }

        var foreground = row.Selected is { } selected ? Brush(selected ? _selected : _notSelected) : Foreground;
        panel.Children.Add(new TextBlock
        {
            Text = row.Value,
            Foreground = foreground,
            FontWeight = FontWeights.SemiBold,
            FontSize = 13,
            ToolTip = row.Value,
            TextAlignment = TextAlignment.Right,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0)
        });
        return panel;
    }

    /// <summary>
    /// Combines an icon, component name and optional required badge.
    /// </summary>
    /// <param name="icon">The component outline.</param>
    /// <param name="text">The component name.</param>
    /// <param name="required">Whether the tracker depends on this prerequisite.</param>
    /// <returns>The visible component label.</returns>
    private StackPanel DetailLabel(string icon, string text, bool required = false)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(Outline(icon, _muted, 15));
        var label = new TextBlock { Text = text, Foreground = Brush(_soft), FontSize = 13, Margin = new Thickness(10, 0, 0, 0) };
        if (required)
            label.Inlines.Add(new System.Windows.Documents.Run(UpdaterText.SetupReviewRequiredBadge) { FontSize = 10, Foreground = Brush(_warning) });

        panel.Children.Add(label);
        return panel;
    }

    /// <summary>
    /// Shows a single changed file with its own backup approval and bounded navigation.
    /// </summary>
    /// <param name="review">The authenticated file plan.</param>
    private void RenderConflict(SetupReview review)
    {
        FilePlanEntry[] conflicts = [.. review.Plan.Entries.Where(entry => entry.Action == FilePlanAction.Conflict)];
        _conflictIndex = Math.Clamp(_conflictIndex, 0, conflicts.Length - 1);
        var entry = conflicts[_conflictIndex];
        var path = new TextBlock { Text = entry.Path, ToolTip = entry.Path, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 80, Margin = new Thickness(0, 12, 0, 12) };
        var details = new StackPanel();
        details.Children.Add(Section(UpdaterText.SetupWindowFileOf(_conflictIndex + 1, conflicts.Length), _fileIcon));
        details.Children.Add(path);
        details.Children.Add(Divider());
        details.Children.Add(Message(entry.CanReplaceAfterBackup ? UpdaterText.SetupWindowThisFileDiffersFromTheReleasedVersionSetupWill : UpdaterText.SetupWindowThisFileOrFolderPreventsInstallationMoveItOut));
        if (entry.CanReplaceAfterBackup)
            details.Children.Add(Option(UpdaterText.SetupWindowBackUpAndReplaceThisFile, _session.IsApproved(entry.Path), value => _session.Approve(entry.Path, value), consent: true));

        Card(details);
        var navigation = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var previous = Action(UpdaterText.SetupWindowPreviousFile, () => { _conflictIndex--; Render(); }, _backIcon);
        previous.IsEnabled = _conflictIndex > 0;
        navigation.Children.Add(previous);
        var next = Action(UpdaterText.SetupWindowNextFile, () => { _conflictIndex++; Render(); }, _nextIcon);
        next.IsEnabled = _conflictIndex < conflicts.Length - 1;
        navigation.Children.Add(next);
        _body.Children.Add(navigation);
    }

    /// <summary>
    /// Formats a known or estimated transfer size separately from option status.
    /// </summary>
    /// <param name="bytes">The published bytes or null when unavailable.</param>
    /// <param name="estimated">Whether the size represents a measured estimate.</param>
    /// <returns>The localized size or unavailable label.</returns>
    private static string DownloadSize(long? bytes, bool estimated = false)
    {
        if (bytes is null)
            return UpdaterText.SetupReviewSizeUnavailable;
        if (bytes == 0)
            return UpdaterText.SetupReviewNoDownload;

        var size = bytes >= 1073741824L ? UpdaterText.SetupReviewGiB((bytes.Value / 1073741824d).ToString(_numberFormat, CultureInfo.CurrentCulture)) : UpdaterText.SetupReviewMiB((bytes.Value / 1048576d).ToString(_numberFormat, CultureInfo.CurrentCulture));
        return estimated ? UpdaterText.SetupReviewEstimatedSize(size) : size;
    }

    /// <summary>
    /// Formats a selection without mixing requirements or download details into its status.
    /// </summary>
    /// <param name="selected">The explicit option state.</param>
    /// <returns>The localized selection status.</returns>
    private static string Selection(bool selected)
        => selected ? UpdaterText.SetupReviewSelected : UpdaterText.SetupReviewNotSelected;

    /// <summary>
    /// Describes one review row without combining its status, requirement and download size.
    /// </summary>
    /// <remarks>
    /// Constructs a presentation row for a version or selected installation component.
    /// </remarks>
    /// <param name="Icon">The outline geometry for this component.</param>
    /// <param name="Label">The component label.</param>
    /// <param name="Value">The version, package type or selection status.</param>
    /// <param name="Size">The independently formatted download size.</param>
    /// <param name="Selected">The optional selected state, or null for plain version rows.</param>
    /// <param name="Required">Whether to display the separate requirement badge.</param>
    /// <param name="SizeHint">The explanation of an estimated or variable size.</param>
    private sealed record ReviewDetail(string Icon, string Label, string Value, string Size, bool? Selected = null, bool Required = false, string? SizeHint = null);
}
