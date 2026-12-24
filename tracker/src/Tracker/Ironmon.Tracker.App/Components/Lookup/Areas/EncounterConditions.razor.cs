using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Areas;

/// <summary>
/// Shows mutually exclusive time, weather and fusion rate pickers for a live run.
/// </summary>
public partial class EncounterConditions
{
    private const string _auto = "auto";
    private const string _conditionPrefix = "Encounter.Condition.";
    private const string _morning = "morning";
    private const string _midday = "midday";
    private const string _afternoon = "afternoon";
    private const string _evening = "evening";
    private const string _night = "night";
    private const string _forecast = "forecast";
    private const string _clear = "clear";
    private const string _rain = "rain";
    private const string _sunny = "sunny";
    private const string _wind = "wind";
    private const string _fog = "fog";
    private const string _storm = "storm";
    private const string _snow = "snow";
    private const string _horizon = "M2 19h20M6 22h12M6 16a6 6 0 0 1 12 0M3 9l2 2M21 9l-2 2M1 15h2M21 15h2";
    private const string _sun = "M17 12a5 5 0 1 1-10 0a5 5 0 1 1 10 0M12 2v2M12 20v2M2 12h2M20 12h2M5 5l1 1M18 18l1 1M5 19l1-1M18 6l1-1";
    private const string _cloud = "M5 15a4 4 0 0 1 0-8a7 7 0 0 1 13 1a3.5 3.5 0 0 1 1 7";
    private const string _clock = "M21 12a9 9 0 1 1-18 0a9 9 0 1 1 18 0M12 6v6h5";
    private const string _moon = "M20 15a9 9 0 0 1-11-11a9 9 0 1 0 11 11Z";
    private const string _cloudSun = "M7 17a3 3 0 0 0 0 6h11a4 4 0 0 0 0-8a6 6 0 0 0-11 2M5 11a5 5 0 0 1 9-4M2 10h1M9 2v1M3 4l1 1M15 4l1-1";
    private const string _circle = "M22 12a10 10 0 1 1-20 0a10 10 0 1 1 20 0";
    private const string _breeze = "M4 8h9a3 3 0 1 0-3-3M2 12h17a3 3 0 1 0-2-5M4 16h10a3 3 0 1 1-3 3";
    private const string _mist = "M5 12a3 3 0 1 1 1-6a6 6 0 0 1 11 0a3 3 0 1 1 2 6M2 16h20M5 20h14";
    private const string _flake = "M12 2v20M3 7l18 10M3 17L21 7M9 4l3 3 3-3M9 20l3-3 3 3M4 11l4-1-1-4M17 18l-1-4 4-1M4 13l4 1-1 4M17 6l-1 4 4 1";
    private const string _rising = "M12 9V2M9 5l3-3 3 3";
    private const string _setting = "M12 2v7M9 6l3 3 3-3";
    private const string _lateSun = "M14 12a2 2 0 1 1-4 0a2 2 0 1 1 4 0";
    private const string _rainfall = "M8 14v4M12 16v6M16 14v4";
    private const string _lightning = "M13 11l-4 6h6l-4 6";
    private static readonly string[] _times = [_auto, _morning, _midday, _afternoon, _evening, _night];
    private static readonly string[] _weather = [_auto, _clear, _rain, _sunny, _wind, _fog, _storm, _snow];
    private static readonly int[] _same = [10, 20, 30, 40, 50];
    private static readonly int[] _mixed = [5, 10, 20, 30, 40];
    private static readonly EncounterAction[] _conditions = [EncounterAction.Time, EncounterAction.Weather];
    private static readonly EncounterAction[] _rates = [EncounterAction.Same, EncounterAction.Mixed];
    private bool _conditionsOpen;
    private bool _ratesOpen;

    /// <summary>
    /// Gets or sets the confirmed choices and permissions.
    /// </summary>
    [Parameter, EditorRequired]
    public required EncounterControlState State { get; set; }

    /// <summary>
    /// Gets or sets whether a request is pending.
    /// </summary>
    [Parameter]
    public bool Busy { get; set; }

    /// <summary>
    /// Gets or sets the selected change to pass to the game.
    /// </summary>
    [Parameter]
    public EventCallback<EncounterControlRequest> Changed { get; set; }

    /// <summary>
    /// Gets or sets the optional settings shortcut.
    /// </summary>
    [Parameter]
    public EventCallback Settings { get; set; }

    /// <summary>
    /// Shows or hides conditions without changing the active values.
    /// </summary>
    internal void ToggleConditions()
    {
        _conditionsOpen = !_conditionsOpen;
        _ratesOpen = false;
    }

    /// <summary>
    /// Shows or hides rates without changing the active values.
    /// </summary>
    internal void ToggleRates()
    {
        _ratesOpen = !_ratesOpen;
        _conditionsOpen = false;
    }

    /// <summary>
    /// Requests the default encounter weights for the current environment.
    /// </summary>
    /// <returns>Completion when the caller has processed the reset.</returns>
    private Task ResetAsync()
        => Changed.InvokeAsync(new() { Action = EncounterAction.Reset });

    /// <summary>
    /// Checks the selected condition, treating an unset value as automatic.
    /// </summary>
    /// <param name="action">The time or weather picker.</param>
    /// <param name="value">The candidate condition.</param>
    /// <returns>Whether the condition is currently selected.</returns>
    private bool IsSelectedCondition(EncounterAction action, string value)
        => ((action == EncounterAction.Time ? State.Time : State.Weather) ?? _auto) == value;

    /// <summary>
    /// Requests a time or weather change, releasing a repeated choice.
    /// </summary>
    /// <param name="action">The time or weather picker.</param>
    /// <param name="value">The selected condition.</param>
    /// <returns>Completion when the caller has processed the selection.</returns>
    private Task SelectConditionAsync(EncounterAction action, string value)
        => Changed.InvokeAsync(new() { Action = action, Condition = IsSelectedCondition(action, value) ? _auto : value });

    /// <summary>
    /// Gets the percentage choices for one kind of encounter pair.
    /// </summary>
    /// <param name="action">The same-environment or mixed-environment picker.</param>
    /// <returns>The allowed percentages, starting with the default.</returns>
    private static IReadOnlyList<int> GetRates(EncounterAction action)
        => action == EncounterAction.Same ? _same : _mixed;

    /// <summary>
    /// Checks whether one percentage is the current rate.
    /// </summary>
    /// <param name="action">The rate picker.</param>
    /// <param name="value">The candidate percentage.</param>
    /// <returns>Whether the percentage is currently selected.</returns>
    private bool IsSelectedRate(EncounterAction action, int value)
        => (action == EncounterAction.Same ? State.Same : State.Mixed) == value;

    /// <summary>
    /// Requests a new encounter rate.
    /// </summary>
    /// <param name="action">The rate picker.</param>
    /// <param name="value">The selected percentage.</param>
    /// <returns>Completion when the caller has processed the selection.</returns>
    private Task SelectRateAsync(EncounterAction action, int value)
        => Changed.InvokeAsync(new() { Action = action, Rate = value });

    /// <summary>
    /// Checks the game-approved permissions.
    /// </summary>
    /// <param name="action">The desired change.</param>
    /// <returns>Whether this picker is currently available.</returns>
    private bool Allows(EncounterAction action)
        => State.Permissions.Contains(action);

    /// <summary>
    /// Selects the localization key for one condition.
    /// </summary>
    /// <param name="value">The wire value.</param>
    /// <returns>The key for the visible choice.</returns>
    private static string ConditionKey(string value)
        => _conditionPrefix + value;

    /// <summary>
    /// Reuses a condition's symbol in both the picker and its collapsed summary.
    /// </summary>
    /// <param name="value">The selected weather or time value.</param>
    /// <returns>The line artwork for a twenty-four unit icon.</returns>
    private static string ConditionPath(string value)
    {
        return value switch
        {
            _morning => _horizon + _rising,
            _midday or _sunny => _sun,
            _afternoon => _sun + _lateSun,
            _evening => _horizon + _setting,
            _night => _moon,
            _forecast => _cloudSun,
            _clear => _circle,
            _rain => _cloud + _rainfall,
            _wind => _breeze,
            _fog => _mist,
            _storm => _cloud + _lightning,
            _snow => _flake,
            _ => _clock
        };
    }
}
