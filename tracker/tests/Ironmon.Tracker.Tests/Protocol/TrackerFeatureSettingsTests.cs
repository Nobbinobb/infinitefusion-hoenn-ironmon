using System.Text.Json;

namespace Ironmon.Tracker.Tests.Protocol;

/// <summary>
/// Checks feature defaults and independent configuration across protocol serialization.
/// </summary>
public sealed class TrackerFeatureSettingsTests
{
    private const string Version = "test";
    private const string PartialFeatures = "{\"repel_counter\":false}";
    private const string SavedFavorite = "BULBASAUR";
    private const string _encounterRow = "encounter:17:0:Land:1";
    private const string _encounterResponse = """{"revision":7,"permissions":["ban","mixed"],"same":10,"mixed":30,"rows":{"encounter:17:0:Land:1":{"draw":42.86,"chance":42.86,"can_edit":true,"protected_slot":true}}}""";

    /// <summary>
    /// Checks the opt-in defaults, retained preferences and live encounter wire format.
    /// </summary>
    [Fact]
    public void EncounterControlsRemainOptInAndPreserveIndividualPreferences()
    {
        TrackerFeatureSettings defaults = new();
        Assert.False(defaults.EncounterControls);
        Assert.True(defaults.EncounterBan);
        Assert.False(defaults.EncounterBoost || defaults.EncounterTime || defaults.EncounterWeather || defaults.EncounterSame || defaults.EncounterMixed);
        TrackerFeatureSettings saved = defaults with { EncounterBan = false, EncounterMixed = true };
        Assert.Equal(saved, TrackerJson.DeserializePayload<TrackerFeatureSettings>(TrackerJson.SerializePayload(saved)));
        EncounterControlState controls = JsonSerializer.Deserialize<EncounterControlState>(_encounterResponse, TrackerJson.Options)!;
        Assert.Equal([EncounterAction.Ban, EncounterAction.Mixed], controls.Permissions);
        Assert.Equal(30, controls.Mixed);
        Assert.True(controls.Rows[_encounterRow].ProtectedSlot);
        Assert.Equal(42.86, controls.Rows[_encounterRow].Chance);
    }

    /// <summary>
    /// Keeps omitted switches enabled when reading older or partial preferences.
    /// </summary>
    [Fact]
    public void MissingSwitchesRemainEnabled()
    {
        TrackerFeatureSettings restored = JsonSerializer.Deserialize<TrackerFeatureSettings>(PartialFeatures, TrackerJson.Options)!;
        Assert.Equal(new TrackerFeatureSettings() with { RepelCounter = false }, restored);
        Assert.True(new TrackerSettingsPayload().AutoSelectStarter);
        Assert.True(new TrackerHandshakePayload(Version, false).AutoSelectStarter);
    }

    /// <summary>
    /// Preserves disabled switches alongside their untouched favorite list and BST ceiling.
    /// </summary>
    [Fact]
    public void DisabledFeaturesKeepTheirConfiguration()
    {
        TrackerFeatureSettings disabled = new() { AchievementPopups = false, RepelCounter = false, SpeedIndicator = false, BattleQuickItems = false, QuickRun = false, FavoriteClause = false, EnforceBstLimit = false };
        TrackerSettingsPayload saved = new() { Features = disabled, MaximumStarterBaseStatTotal = 400, FavoriteSpeciesIds = [SavedFavorite] };
        TrackerSettingsPayload restored = TrackerJson.DeserializePayload<TrackerSettingsPayload>(TrackerJson.SerializePayload(saved));
        Assert.Equal(disabled, restored.Features);
        Assert.Equal(400, restored.MaximumStarterBaseStatTotal);
        Assert.Equal([SavedFavorite], restored.FavoriteSpeciesIds);
        TrackerHandshakePayload handshake = new(Version, false) { Features = disabled };
        TrackerHandshakePayload reconnected = TrackerJson.DeserializePayload<TrackerHandshakePayload>(TrackerJson.SerializePayload(handshake));
        Assert.Equal(disabled, reconnected.Features);
    }
}
