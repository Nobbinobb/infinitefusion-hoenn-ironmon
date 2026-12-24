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
}
