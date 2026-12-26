using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Settings;

/// <summary>
/// Supplies the four feature groups and reports local and connected save outcomes.
/// </summary>
public partial class TrackerSettingsPage
{
    private const string SwitchPrefix = "Prism.Switch.";
    private const string HelpPrefix = "Prism.Help.";
    private const string CountKey = "Prism.SavedCount";
    private const string NoLimitKey = "Prism.Starter.NoLimit";
    private const string LimitKey = "Prism.Starter.Limit";
    private const string ScenerySavedKey = "Prism.Scenery.Saved";
    private const string SceneryLocalKey = "Prism.Scenery.Local";
    private const string SavedKey = "Redesign.Settings.SavedLocally";
    private const string AutomaticKey = "Redesign.Settings.AutomaticChanges";
    private const string DeferredKey = "Prism.ChangesPending";
    private const string SendingKey = "Prism.ChangesSending";
    private const string AppliedKey = "Prism.ChangesApplied";
    private const string LaunchKey = "Prism.MinimizeLaunch";
    private const string FailedKey = "Prism.ChangesError";
    private const string PaintedChangedName = "PaintedSceneryChanged";
    private const string AutoSelectKey = "Settings.Starter.AutoSelectStarter";
    private const string AutoSelectDescription = "Redesign.Settings.AutoSelectDescription";
    private bool _battleControls;
    private bool _painted;
    private string? _feedback;
    private int _saveSequence;

    /// <summary>
    /// Gets or sets the callback for returning from Settings.
    /// </summary>
    [Parameter]
    public EventCallback BackRequested { get; set; }

    /// <summary>
    /// Gets or sets the session artwork switch shared across all scenes.
    /// </summary>
    [CascadingParameter(Name = PaintedChangedName)]
    private EventCallback<bool> PaintedSceneryChanged { get; set; }

    /// <summary>
    /// Gets or sets the request to configure encounters from Lookup.
    /// </summary>
    [CascadingParameter]
    private Navigation.EncounterControlNavigation? EncounterNavigation { get; set; }

    /// <summary>
    /// Gets the current save or synchronization message.
    /// </summary>
    private string SaveFeedback => _feedback is not null ? Text[_feedback].Value : _localSettingsSaved ? Text[SavedKey].Value : Status ?? Text[AutomaticKey].Value;

    /// <summary>
    /// Gets the status icon for confirmed, pending and unconfirmed changes.
    /// </summary>
    private UiIconKind SaveIcon => _feedback switch
    {
        DeferredKey or SendingKey or LaunchKey => UiIconKind.Clock,
        FailedKey or SceneryLocalKey => UiIconKind.Info,
        ScenerySavedKey or AppliedKey => UiIconKind.CheckCircle,
        _ => _localSettingsSaved ? UiIconKind.CheckCircle : UiIconKind.Info
    };

    /// <summary>
    /// Gets the switches for overworld UI.
    /// </summary>
    private IReadOnlyList<FeatureOption> OverworldFeatures =>
    [
        CreateOption(nameof(ConnectionOptions.Features.AchievementPopups), ConnectionOptions.Features.AchievementPopups, enabled => HandleFeaturesChanged(ConnectionOptions.Features with { AchievementPopups = enabled })),
        CreateOption(nameof(ConnectionOptions.Features.RepelCounter), ConnectionOptions.Features.RepelCounter, enabled => HandleFeaturesChanged(ConnectionOptions.Features with { RepelCounter = enabled })),
        CreateOption(nameof(ConnectionOptions.Features.SpeedIndicator), ConnectionOptions.Features.SpeedIndicator, enabled => HandleFeaturesChanged(ConnectionOptions.Features with { SpeedIndicator = enabled }))
    ];

    /// <summary>
    /// Gets the switches for battle.
    /// </summary>
    private IReadOnlyList<FeatureOption> BattleFeatures =>
    [
        CreateOption(nameof(ConnectionOptions.Features.BattleQuickItems), ConnectionOptions.Features.BattleQuickItems, enabled => HandleFeaturesChanged(ConnectionOptions.Features with { BattleQuickItems = enabled })),
        CreateOption(nameof(ConnectionOptions.Features.QuickRun), ConnectionOptions.Features.QuickRun, enabled => HandleFeaturesChanged(ConnectionOptions.Features with { QuickRun = enabled }))
    ];

    /// <summary>
    /// Gets the switches for starter rules.
    /// </summary>
    private IReadOnlyList<FeatureOption> StarterFeatures =>
    [
        CreateOption(nameof(ConnectionOptions.Features.FavoriteClause), ConnectionOptions.Features.FavoriteClause, enabled => HandleFeaturesChanged(ConnectionOptions.Features with { FavoriteClause = enabled }), Text[CountKey, _favorites.Count]),
        CreateOption(nameof(ConnectionOptions.Features.EnforceBstLimit), ConnectionOptions.Features.EnforceBstLimit, enabled => HandleFeaturesChanged(ConnectionOptions.Features with { EnforceBstLimit = enabled }), MaximumStarterBaseStatTotal is int limit ? Text[LimitKey, limit] : Text[NoLimitKey]),
        new(nameof(AutoSelectStarter), Text[AutoSelectKey], Text[AutoSelectDescription], AutoSelectStarter, HandleAutoSelectChanged)
    ];

    /// <summary>
    /// Gets the switches for game session.
    /// </summary>
    private IReadOnlyList<FeatureOption> SessionFeatures =>
    [
        CreateOption(nameof(TrackerStartupSettings.StartMinimized), TrackerStartupSettings.StartMinimized, enabled => { HandleStartMinimizedChanged(enabled); return Task.CompletedTask; }),
        CreateOption(nameof(TrackerStartupSettings.AutomaticReset), TrackerStartupSettings.AutomaticReset, HandleAutomaticResetChanged)
    ];

    /// <summary>
    /// Opens the feature controls when requested by Lookup.
    /// </summary>
    protected override void OnParametersSet()
    {
        if (EncounterNavigation?.PendingSettings == true)
            _settingsTab = SettingsTab.Features;
    }

    /// <summary>
    /// Applies the change to this session and stores the cross-file default when available.
    /// </summary>
    /// <param name="painted">Whether to start with painted scenery.</param>
    /// <returns>A task completed after the shared artwork change.</returns>
    private async Task SelectSceneryAsync(bool painted)
    {
        _painted = painted;
        try
        {
            TrackerStartupSettings.PaintedScenery = painted;
            _feedback = ScenerySavedKey;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            _feedback = SceneryLocalKey;
        }

        await PaintedSceneryChanged.InvokeAsync(painted);
    }

    /// <summary>
    /// Applies a switch through its owning service.
    /// </summary>
    /// <param name="change">The selected setting and requested value.</param>
    /// <returns>The completion of the change and any game synchronization.</returns>
    private Task ApplyFeatureAsync((FeatureOption Option, bool Value) change)
        => change.Option.Change(change.Value);

    /// <summary>
    /// Opens the controls editor either from the tab or from a battle switch's help.
    /// </summary>
    /// <param name="battle">Whether to focus the battle category on entry.</param>
    private void OpenControls(bool battle)
    {
        _battleControls = battle;
        _settingsTab = SettingsTab.Controls;
    }

    /// <summary>
    /// Resolves a switch's localized label and help from the stable setting key.
    /// </summary>
    /// <param name="key">The preference name and control identifier.</param>
    /// <param name="value">The persisted switch state.</param>
    /// <param name="change">The asynchronous persistence action.</param>
    /// <param name="summary">The optional current setting summary.</param>
    /// <returns>The current view of the feature switch.</returns>
    private FeatureOption CreateOption(string key, bool value, Func<bool, Task> change, string? summary = null)
        => new(key, Text[SwitchPrefix + key], Text[HelpPrefix + key], value, change, summary);
}
