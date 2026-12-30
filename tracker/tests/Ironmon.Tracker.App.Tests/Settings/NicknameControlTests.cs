using Ironmon.Tracker.App.Controls;
using Ironmon.Tracker.Protocol.Connection;
using Ironmon.Tracker.Protocol.Transport;

namespace Ironmon.Tracker.App.Tests.Settings;

/// <summary>
/// Exercises input routing across the game, nickname review and focused text entry.
/// </summary>
public sealed class NicknameControlTests
{
    private const string _keyboard = "keyboard";
    private const string _xbox = "xbox";
    private const string _playStation = "playstation";
    private const string _dualSense = "DualSense";
    private const string _contextProperty = "nickname_context";
    private const string _deviceProperty = "nickname_device";
    private const string _labelsProperty = "nickname_labels";
    private const string _confirm = "Enter";
    private const string _chord = "Ctrl+R";
    private const string _shoulder = "L1";
    private const string _cross = "Cross";
    private const string _triangle = "Triangle";
    private const string _unbound = "-";
    private const string _reroll = "Y";

    /// <summary>
    /// Checks the same physical inputs invoke only commands appropriate for the active screen.
    /// </summary>
    [Fact]
    public void PromptIsolatesGameplayAndTrackerShortcuts()
    {
        ControlProfiles profiles = new(() => null, _ => { });
        NicknameControlInput input = new();
        Assert.Equal([ControlCatalog.BattleMoveSwap], input.Read(profiles, 0, new HashSet<int> { 0x52 }, []));
        Assert.Empty(input.Read(profiles, 1, new HashSet<int> { 0x52 }, []));
        Assert.Empty(input.Read(profiles, 1, new HashSet<int> { 0x41, 0x76, 0x11, 0x31 }, []));
        Assert.Equal([ControlCatalog.NicknameReroll], input.Read(profiles, 1, new HashSet<int> { 0x52 }, []));
        Assert.Equal([ControlCatalog.NicknameEdit], input.Read(profiles, 1, new HashSet<int> { 0x45 }, []));
        Assert.Empty(input.Read(profiles, 2, new HashSet<int> { 0x45 }, []));
        Assert.Empty(input.Read(profiles, 2, new HashSet<int> { 0x27 }, []));
        Assert.Equal([ControlCatalog.NicknameApply], input.Read(profiles, 2, new HashSet<int> { 0x0D }, []));
        Assert.Empty(input.Read(profiles, 3, new HashSet<int> { 0x0D }, []));
        Assert.Equal([ControlCatalog.NicknameSkip], input.Read(profiles, 3, new HashSet<int> { 0x1B }, []));
        Assert.Empty(input.Read(profiles, 0, new HashSet<int> { 0x1B }, []));
        Assert.Empty(input.Read(profiles, 0, new HashSet<int>(), []));
        Assert.Contains(ControlCatalog.Cancel, input.Read(profiles, 0, new HashSet<int> { 0x1B }, []));
    }

    /// <summary>
    /// Ensures a held button cannot reapply a name when the keyboard or another controller becomes active.
    /// </summary>
    [Fact]
    public void LastActiveDeviceDrivesHintsAndActions()
    {
        ControlProfiles profiles = new(() => null, _ => { });
        NicknameControlInput input = new();
        ControllerReading playStation = new(_dualSense, _dualSense, true, new HashSet<string> { ControlInput.South });
        ControllerReading xbox = new(_xbox, _xbox, true, new HashSet<string> { ControlInput.North });
        input.Read(profiles, 0, new HashSet<int>(), [playStation]);
        Assert.Empty(input.Read(profiles, 1, new HashSet<int>(), [playStation]));
        Assert.Equal(_playStation, input.Device);
        Assert.Equal(_cross, input.Labels(profiles)![ControlCatalog.NicknameApply]);
        Assert.Equal(_triangle, input.Labels(profiles)![ControlCatalog.NicknameReroll]);
        Assert.Equal([ControlCatalog.NicknameReroll], input.Read(profiles, 1, new HashSet<int>(), [playStation, xbox]));
        Assert.Equal(_xbox, input.Device);
        Assert.Equal(_reroll, input.Labels(profiles)![ControlCatalog.NicknameReroll]);
        Assert.Empty(input.Read(profiles, 1, new HashSet<int> { 0x47 }, [playStation, xbox]));
        Assert.Equal(_keyboard, input.Device);
        Assert.Equal(_confirm, input.Labels(profiles)![ControlCatalog.NicknameApply]);
        Assert.Empty(input.Read(profiles, 1, new HashSet<int>(), [playStation, xbox]));
        Assert.Equal(_keyboard, input.Device);
        ControllerReading held = new(_xbox, _xbox, true, new HashSet<string> { ControlInput.North, ControlInput.DpadRight });
        Assert.Equal([ControlCatalog.Right], input.Read(profiles, 1, new HashSet<int>(), [playStation, held]));
        ControllerReading navigation = new(_dualSense, _dualSense, true, new HashSet<string> { ControlInput.DpadLeft });
        Assert.Equal([ControlCatalog.Left], input.Read(profiles, 1, new HashSet<int>(), [navigation, xbox]));
        Assert.Equal(_playStation, input.Device);
    }

    /// <summary>
    /// Verifies profile edits persist and chords, unbound actions and custom gamepad prompts survive serialization.
    /// </summary>
    [Fact]
    public void RemappedBindingsDoNotReplaceNormalGameplayControls()
    {
        string? stored = null;
        ControlProfiles profiles = new(() => stored, value => stored = value);
        profiles.Remember(_dualSense, _dualSense, true);
        Assert.Empty(profiles.SetKeyboardSlot(ControlCatalog.Up, 1, [0x45]));
        Assert.Empty(profiles.SetKeyboardSlot(ControlCatalog.NicknameEdit, 0, [0x11, 0x52]));
        Assert.Empty(profiles.SetKeyboardSlot(ControlCatalog.NicknameSkip, 0, []));
        Assert.Empty(profiles.SetControllerSlot(_dualSense, ControlCatalog.NicknameApply, 0, [ControlInput.LeftShoulder]));
        profiles = new(() => stored, _ => { });
        NicknameControlInput input = new();
        input.Read(profiles, 4, new HashSet<int>(), []);
        Assert.Equal([ControlCatalog.NicknameEdit], input.Read(profiles, 4, new HashSet<int> { 0x11, 0x52 }, []));
        Assert.Equal(_chord, input.Labels(profiles)![ControlCatalog.NicknameEdit]);
        Assert.Equal(_unbound, input.Labels(profiles)![ControlCatalog.NicknameSkip]);
        ControllerReading playStation = new(_dualSense, _dualSense, true, new HashSet<string> { ControlInput.LeftShoulder });
        HashSet<string> active = input.Read(profiles, 4, new HashSet<int>(), [playStation]);
        Assert.Equal([ControlCatalog.NicknameApply], active);
        ControlStatePayload state = new(true, [ControlCatalog.NicknameApply], [.. active])
        {
            NicknameContext = 4,
            NicknameDevice = input.Device,
            NicknameLabels = input.Labels(profiles)
        };

        var payload = TrackerJson.SerializePayload(state);
        Assert.Equal(4, payload.GetProperty(_contextProperty).GetInt32());
        Assert.Equal(_playStation, payload.GetProperty(_deviceProperty).GetString());
        Assert.Equal(_shoulder, payload.GetProperty(_labelsProperty).GetProperty(ControlCatalog.NicknameApply).GetString());
        input.Read(profiles, 0, new HashSet<int>(), []);
        Assert.Null(input.Device);
        Assert.Null(input.Labels(profiles));
        Assert.DoesNotContain(ControlCatalog.GameActions, ControlCatalog.IsNicknameAction);
        Assert.False(TrackerJson.SerializePayload(new ControlStatePayload(true, ControlCatalog.GameActions, [])).TryGetProperty(_contextProperty, out _));
        Assert.Equal([ControlCatalog.BattleMoveSwap], input.Read(profiles, 0, new HashSet<int> { 0x52 }, []));
    }
}
