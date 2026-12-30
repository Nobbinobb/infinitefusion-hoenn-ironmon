namespace Ironmon.Tracker.App.Controls;

/// <summary>
/// Routes the active device to the current nickname screen and suppresses held keys across screen changes.
/// </summary>
internal sealed class NicknameControlInput
{
    private const string _keyboard = "keyboard";
    private const string _xbox = "xbox";
    private const string _playStation = "playstation";
    private const string _unbound = "-";
    private const char _join = '+';
    private readonly HashSet<int> _blockedKeys = [];
    private readonly Dictionary<string, HashSet<string>> _blockedButtons = [];
    private IReadOnlySet<int> _previousKeys = new HashSet<int>();
    private IReadOnlyList<ControllerReading> _previousControllers = [];
    private ControllerReading? _controller;
    private int _context;

    /// <summary>
    /// Gets the active device family for button hints, or null outside naming.
    /// </summary>
    internal string? Device => _context switch
    {
        0 => null,
        _ when _controller is null => _keyboard,
        _ when ControlNames.IsPlayStation(_controller.Name) => _playStation,
        _ => _xbox
    };

    /// <summary>
    /// Reads a foreground poll. Only the device with the newest input can activate nickname actions.
    /// </summary>
    /// <param name="profiles">The configured bindings.</param>
    /// <param name="context">The game screen identifier, or zero during gameplay.</param>
    /// <param name="keys">Currently held virtual keys.</param>
    /// <param name="controllers">Currently attached devices and their held controls.</param>
    /// <returns>The held actions for the current context.</returns>
    internal HashSet<string> Read(ControlProfiles profiles, int context, IReadOnlySet<int> keys, IReadOnlyList<ControllerReading> controllers)
    {
        string? previousDevice = _controller?.Identity;
        UpdateDevice(keys, controllers);
        if (context != _context)
        {
            _context = context;
            BlockHeldControls(keys, controllers);
        }
        else if (context != 0 && previousDevice != _controller?.Identity)
        {
            BlockHeldControls(_previousKeys, _previousControllers);
        }

        _previousKeys = keys;
        _previousControllers = controllers;
        _blockedKeys.IntersectWith(keys);
        bool naming = context != 0;
        IReadOnlyList<ControlAction> actions = naming ? ControlCatalog.NicknameActions : ControlCatalog.Actions;
        HashSet<string> held = [];
        if (keys.Count > 0 && (!naming || _controller is null))
        {
            IReadOnlySet<int> active = _blockedKeys.Count == 0 ? keys : keys.Except(_blockedKeys).ToHashSet();
            held = ControlMatcher.Match(actions.ToDictionary(action => action.Id, profiles.Keyboard), active, naming);
        }

        foreach (ControllerReading controller in controllers)
        {
            IReadOnlySet<string> active = controller.Pressed;
            if (_blockedButtons.TryGetValue(controller.Identity, out HashSet<string>? blocked))
            {
                blocked.IntersectWith(active);
                active = active.Except(blocked).ToHashSet();
                if (blocked.Count == 0)
                    _blockedButtons.Remove(controller.Identity);
            }

            if (active.Count == 0 || (naming && controller != _controller))
                continue;

            var bindings = actions.ToDictionary(action => action.Id, action => profiles.Controller(action, controller.Identity, controller.Mapped));
            held.UnionWith(ControlMatcher.Match(bindings, active, naming));
        }

        return held;
    }

    /// <summary>
    /// Formats the first configured alternative for each button on the active device.
    /// </summary>
    /// <param name="profiles">The configured bindings.</param>
    /// <returns>Button labels indexed by nickname action, or null outside naming.</returns>
    internal IReadOnlyDictionary<string, string>? Labels(ControlProfiles profiles)
    {
        if (_context == 0)
            return null;

        bool playStation = Device == _playStation;
        Dictionary<string, string> labels = [];
        foreach (ControlAction action in ControlCatalog.NicknameActions.Where(action => ControlCatalog.IsNicknameAction(action.Id)))
        {
            IEnumerable<string>? chord = _controller is null
                ? profiles.Keyboard(action).FirstOrDefault(slot => slot.Length > 0)?.Select(ControlNames.Keyboard)
                : profiles.Controller(action, _controller.Identity, _controller.Mapped).FirstOrDefault(slot => slot.Length > 0)?.Select(token => ControlNames.Controller(token, playStation));
            labels[action.Id] = chord is null ? _unbound : string.Join(_join, chord);
        }

        return labels;
    }

    /// <summary>
    /// Tracks new presses during gameplay so the opening screen shows the correct prompts.
    /// </summary>
    /// <param name="keys">Currently held virtual keys.</param>
    /// <param name="controllers">Currently attached devices and their held controls.</param>
    private void UpdateDevice(IReadOnlySet<int> keys, IReadOnlyList<ControllerReading> controllers)
    {
        _controller = controllers.FirstOrDefault(device => device.Identity == _controller?.Identity);
        foreach (ControllerReading device in controllers.Where(device => device.Pressed.Count > 0))
        {
            ControllerReading? previous = _previousControllers.FirstOrDefault(item => item.Identity == device.Identity);
            if (previous is null || !device.Pressed.IsSubsetOf(previous.Pressed))
                _controller = device;
        }

        if (!keys.IsSubsetOf(_previousKeys))
            _controller = null;
    }

    /// <summary>
    /// Requires controls held on a previous screen or device to be released before they can activate again.
    /// </summary>
    /// <param name="keys">Keys held at the transition.</param>
    /// <param name="controllers">Controller snapshots at the transition.</param>
    private void BlockHeldControls(IReadOnlySet<int> keys, IReadOnlyList<ControllerReading> controllers)
    {
        _blockedKeys.UnionWith(keys);
        _blockedButtons.Clear();
        foreach (ControllerReading controller in controllers.Where(device => device.Pressed.Count > 0))
            _blockedButtons[controller.Identity] = [.. controller.Pressed];
    }
}
