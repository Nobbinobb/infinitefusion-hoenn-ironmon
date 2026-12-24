namespace Ironmon.Tracker.App.Components.Navigation;

/// <summary>
/// Connects the live encounter list to the settings dialog within one tracker window.
/// </summary>
public sealed class EncounterControlNavigation
{
    /// <summary>
    /// Occurs when the user requests the encounter preferences.
    /// </summary>
    public event Action? SettingsRequested;

    /// <summary>
    /// Occurs when the user requests live encounters.
    /// </summary>
    public event Action? LookupRequested;

    /// <summary>
    /// Gets whether the next Features render should open the configuration dialog.
    /// </summary>
    public bool PendingSettings { get; set; }

    /// <summary>
    /// Gets whether the next live lookup should open the selected or current area.
    /// </summary>
    public bool PendingLookup { get; set; }

    /// <summary>
    /// Gets or sets the last live encounter selection, scoped to a run.
    /// </summary>
    public (string Run, string Area)? Selection { get; set; }

    /// <summary>
    /// Opens the configuration dialog on the Features page.
    /// </summary>
    public void OpenSettings()
    {
        PendingSettings = true;
        SettingsRequested?.Invoke();
    }

    /// <summary>
    /// Opens the active run's encounter list.
    /// </summary>
    public void OpenLookup()
    {
        PendingLookup = true;
        LookupRequested?.Invoke();
    }
}
