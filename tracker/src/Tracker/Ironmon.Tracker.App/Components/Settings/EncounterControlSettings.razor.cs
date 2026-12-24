using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Settings;

/// <summary>
/// Edits encounter permissions independently of the active run's choices.
/// </summary>
public partial class EncounterControlSettings
{
    private const string _time = "Encounter.Time";
    private const string _weather = "Encounter.Weather";
    private const string _ban = "Encounter.Ban";
    private const string _boost = "Encounter.Boost";
    private const string _same = "Encounter.Same";
    private const string _mixed = "Encounter.Mixed";
    private bool _open;

    /// <summary>
    /// Gets or sets the current user preferences.
    /// </summary>
    [Parameter, EditorRequired]
    public required TrackerFeatureSettings Features { get; set; }

    /// <summary>
    /// Gets or sets the callback saving and synchronizing the updated preferences.
    /// </summary>
    [Parameter]
    public EventCallback<TrackerFeatureSettings> FeaturesChanged { get; set; }

    /// <summary>
    /// Gets the connected run state for the link to live lookup.
    /// </summary>
    [Inject]
    private TrackerConnectionState ConnectionState { get; set; } = null!;

    /// <summary>
    /// Gets or sets the current window's optional navigation commands.
    /// </summary>
    [CascadingParameter]
    private EncounterControlNavigation? Navigation { get; set; }

    /// <summary>
    /// Opens the settings dialog without modifying a preference.
    /// </summary>
    internal void Configure()
        => _open = true;

    /// <summary>
    /// Opens the dialog when arriving from the live area header.
    /// </summary>
    protected override void OnParametersSet()
    {
        if (Navigation?.PendingSettings != true)
            return;

        Navigation.PendingSettings = false;
        Configure();
    }

    /// <summary>
    /// Closes the encounter permissions dialog.
    /// </summary>
    private void Close()
        => _open = false;

    /// <summary>
    /// Lists the independent switches and their setting updates in display order.
    /// </summary>
    /// <returns>Label keys, current values and edits retaining the other preferences.</returns>
    private IEnumerable<(string Key, bool Value, Func<bool, TrackerFeatureSettings> Update)> Options()
    {
        yield return (_time, Features.EncounterTime, value => Features with { EncounterTime = value });
        yield return (_weather, Features.EncounterWeather, value => Features with { EncounterWeather = value });
        yield return (_ban, Features.EncounterBan, value => Features with { EncounterBan = value });
        yield return (_boost, Features.EncounterBoost, value => Features with { EncounterBoost = value });
        yield return (_same, Features.EncounterSame, value => Features with { EncounterSame = value });
        yield return (_mixed, Features.EncounterMixed, value => Features with { EncounterMixed = value });
    }

    /// <summary>
    /// Changes the master switch while keeping all six preferences.
    /// </summary>
    /// <param name="enabled">Whether live controls are allowed.</param>
    /// <returns>Completion of the settings change.</returns>
    private Task SetEnabled(bool enabled)
        => FeaturesChanged.InvokeAsync(Features with { EncounterControls = enabled });

    /// <summary>
    /// Changes an available permission.
    /// </summary>
    /// <param name="update">The selected setting's edit.</param>
    /// <param name="enabled">Whether this permission is granted.</param>
    /// <returns>Completion of the settings change, or a completed task when disabled.</returns>
    private Task SetPreference(Func<bool, TrackerFeatureSettings> update, bool enabled)
        => Features.EncounterControls ? FeaturesChanged.InvokeAsync(update(enabled)) : Task.CompletedTask;
}
