namespace Ironmon.Setup.Core;

/// <summary>
/// Identifies the work visible in the installation checklist, independently of individual file measurements.
/// </summary>
public enum SetupStep
{
    /// <summary>
    /// Retrieves the selected release and any required game content.
    /// </summary>
    Download = 0,

    /// <summary>
    /// Extracts the package and verifies its contents.
    /// </summary>
    VerifyDownload = 1,

    /// <summary>
    /// Stages replacement files and backs up affected local files.
    /// </summary>
    PrepareFiles = 2,

    /// <summary>
    /// Installs the browser runtime when required and approved.
    /// </summary>
    InstallWebView = 3,

    /// <summary>
    /// Waits for applications using the selected installation to exit.
    /// </summary>
    CloseApplications = 4,

    /// <summary>
    /// Rechecks the prepared transaction and applies its changes.
    /// </summary>
    InstallFiles = 5,

    /// <summary>
    /// Confirms the installed files and components before commit.
    /// </summary>
    VerifyInstallation = 6,

    /// <summary>
    /// Creates the requested desktop shortcut.
    /// </summary>
    CreateShortcut = 7,

    /// <summary>
    /// Downloads the selected sprite library.
    /// </summary>
    DownloadSprites = 8,

    /// <summary>
    /// Suspends forward progress while the previous files are restored.
    /// </summary>
    RestoreFiles = 9
}
