using System.Globalization;

namespace Ironmon.Updater.Core;

/// <summary>
/// Provides the labels shared by the native Setup and tracker update views.
/// </summary>
public static partial class UpdaterText
{
    /// <summary>
    /// Gets the banner label for the exact release chosen by the tracker.
    /// </summary>
    public static string SetupWindowUpdate
        => Get(nameof(SetupWindowUpdate));

    /// <summary>
    /// Gets the destination label for a new installation.
    /// </summary>
    public static string SetupWindowNewInstallation
        => Get(nameof(SetupWindowNewInstallation));

    /// <summary>
    /// Gets the destination label for an existing game.
    /// </summary>
    public static string SetupWindowExistingInstallation
        => Get(nameof(SetupWindowExistingInstallation));

    /// <summary>
    /// Gets the resolved game folder label.
    /// </summary>
    public static string SetupWindowDestination
        => Get(nameof(SetupWindowDestination));

    /// <summary>
    /// Gets the preferred package badge.
    /// </summary>
    public static string SetupWindowRecommended
        => Get(nameof(SetupWindowRecommended));

    /// <summary>
    /// Gets the explanation for an unavailable runtime package.
    /// </summary>
    public static string SetupWindowMissingRuntime
        => Get(nameof(SetupWindowMissingRuntime));

    /// <summary>
    /// Gets the desktop shortcut description.
    /// </summary>
    public static string SetupWindowShortcutHint
        => Get(nameof(SetupWindowShortcutHint));

    /// <summary>
    /// Gets the release selector title.
    /// </summary>
    public static string SetupWindowVersion
        => Get(nameof(SetupWindowVersion));

    /// <summary>
    /// Gets the short label for automatic release selection.
    /// </summary>
    public static string SetupWindowLatest
        => Get(nameof(SetupWindowLatest));

    /// <summary>
    /// Gets the caption for the release selector.
    /// </summary>
    public static string SetupWindowAdvanced
        => Get(nameof(SetupWindowAdvanced));

    /// <summary>
    /// Gets the badge for a published prerelease.
    /// </summary>
    public static string SetupWindowTestRelease
        => Get(nameof(SetupWindowTestRelease));

    /// <summary>
    /// Gets the authenticated review heading.
    /// </summary>
    public static string SetupWindowDetails
        => Get(nameof(SetupWindowDetails));

    /// <summary>
    /// Gets the explanation of when the applications will close.
    /// </summary>
    public static string SetupWindowSaveWarning
        => Get(nameof(SetupWindowSaveWarning));

    /// <summary>
    /// Gets the completed installation heading.
    /// </summary>
    public static string SetupWindowVerified
        => Get(nameof(SetupWindowVerified));

    /// <summary>
    /// Gets the completion message for a tracker update.
    /// </summary>
    public static string SetupWindowUpdateReady
        => Get(nameof(SetupWindowUpdateReady));

    /// <summary>
    /// Gets the reminder shown while applying an installation.
    /// </summary>
    public static string SetupWindowKeepClosed
        => Get(nameof(SetupWindowKeepClosed));

    /// <summary>
    /// Gets the status while inspecting the requested game directory.
    /// </summary>
    public static string SetupWindowReviewFolder
        => Get(nameof(SetupWindowReviewFolder));

    /// <summary>
    /// Gets the heading while applying an installation.
    /// </summary>
    public static string SetupWindowProgress
        => Get(nameof(SetupWindowProgress));

    /// <summary>
    /// Gets the combined game and Ironmon download step.
    /// </summary>
    public static string SetupWindowDownloadGame
        => Get(nameof(SetupWindowDownloadGame));

    /// <summary>
    /// Gets the package download step for an existing game.
    /// </summary>
    public static string SetupWindowDownloadIronmon
        => Get(nameof(SetupWindowDownloadIronmon));

    /// <summary>
    /// Gets the download step for a tracker update.
    /// </summary>
    public static string SetupWindowDownloadUpdate
        => Get(nameof(SetupWindowDownloadUpdate));

    /// <summary>
    /// Gets the package verification step.
    /// </summary>
    public static string SetupWindowVerifyDownload
        => Get(nameof(SetupWindowVerifyDownload));

    /// <summary>
    /// Gets the staging step for a new installation.
    /// </summary>
    public static string SetupWindowPrepareFiles
        => Get(nameof(SetupWindowPrepareFiles));

    /// <summary>
    /// Gets the backup step for an existing game.
    /// </summary>
    public static string SetupWindowBackUpFiles
        => Get(nameof(SetupWindowBackUpFiles));

    /// <summary>
    /// Gets the approved browser runtime step.
    /// </summary>
    public static string SetupWindowInstallWebView
        => Get(nameof(SetupWindowInstallWebView));

    /// <summary>
    /// Gets the application exit step.
    /// </summary>
    public static string SetupWindowCloseApplications
        => Get(nameof(SetupWindowCloseApplications));

    /// <summary>
    /// Gets the application check for an empty destination.
    /// </summary>
    public static string SetupWindowCheckApplications
        => Get(nameof(SetupWindowCheckApplications));

    /// <summary>
    /// Gets the file replacement step.
    /// </summary>
    public static string SetupWindowInstallFiles
        => Get(nameof(SetupWindowInstallFiles));

    /// <summary>
    /// Gets the combined game and tracker installation step.
    /// </summary>
    public static string SetupWindowInstallGame
        => Get(nameof(SetupWindowInstallGame));

    /// <summary>
    /// Gets the final installation check.
    /// </summary>
    public static string SetupWindowVerifyInstallation
        => Get(nameof(SetupWindowVerifyInstallation));

    /// <summary>
    /// Gets the label for the active checklist item.
    /// </summary>
    public static string SetupWindowInProgress
        => Get(nameof(SetupWindowInProgress));

    /// <summary>
    /// Gets the accessible status of an upcoming item.
    /// </summary>
    public static string SetupWindowPending
        => Get(nameof(SetupWindowPending));

    /// <summary>
    /// Gets the accessible status of a completed item.
    /// </summary>
    public static string SetupWindowCompleted
        => Get(nameof(SetupWindowCompleted));

    /// <summary>
    /// Gets the status of an unsuccessful optional step.
    /// </summary>
    public static string SetupWindowNeedsAttention
        => Get(nameof(SetupWindowNeedsAttention));

    /// <summary>
    /// Gets the description of the recovery tool download during backup preparation.
    /// </summary>
    public static string SetupWindowRecoveryDownload
        => Get(nameof(SetupWindowRecoveryDownload));

    /// <summary>
    /// Gets the completed update banner label.
    /// </summary>
    public static string SetupWindowComplete
        => Get(nameof(SetupWindowComplete));

    /// <summary>
    /// Gets the window title for a tracker-launched update.
    /// </summary>
    public static string SetupWindowUpdater
        => Get(nameof(SetupWindowUpdater));

    /// <summary>
    /// Gets the accessible name of the minimize button.
    /// </summary>
    public static string SetupWindowMinimize
        => Get(nameof(SetupWindowMinimize));

    /// <summary>
    /// Gets the accessible name of the maximize button.
    /// </summary>
    public static string SetupWindowMaximize
        => Get(nameof(SetupWindowMaximize));

    /// <summary>
    /// Gets the accessible name of the restore button.
    /// </summary>
    public static string SetupWindowRestore
        => Get(nameof(SetupWindowRestore));

    /// <summary>
    /// Formats the share of the entire installation completed so far.
    /// </summary>
    /// <param name="fraction">The completed share from zero to one.</param>
    /// <returns>The labeled overall percentage.</returns>
    public static string SetupWindowOverallProgress(double fraction)
        => string.Format(CultureInfo.CurrentCulture, Get(nameof(SetupWindowOverallProgress)), fraction);

    /// <summary>
    /// Formats the duration since the current operation began.
    /// </summary>
    /// <param name="milliseconds">The running time of the operation in milliseconds.</param>
    /// <returns>The labeled elapsed time.</returns>
    public static string SetupWindowElapsed(long milliseconds)
        => string.Format(CultureInfo.CurrentCulture, Get(nameof(SetupWindowElapsed)), TimeSpan.FromMilliseconds(milliseconds));

    /// <summary>
    /// Formats the file counter beneath the overall progress bar.
    /// </summary>
    /// <param name="completed">The number of files processed.</param>
    /// <param name="total">The total number of files in this operation.</param>
    /// <returns>The localized file count.</returns>
    public static string SetupWindowFileCount(long completed, long total)
        => string.Format(CultureInfo.CurrentCulture, Get(nameof(SetupWindowFileCount)), completed, total);
}
