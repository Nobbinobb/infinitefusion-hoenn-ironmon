namespace Ironmon.Tracker.App.Components.Settings;

/// <summary>
/// Describes a feature switch, its current state and its owning persistence action.
/// </summary>
/// <remarks>
/// Constructs the immutable parameters from the current settings snapshot.
/// </remarks>
/// <param name="Key">Stable switch identifier.</param>
/// <param name="Label">Localized visible name.</param>
/// <param name="Help">Localized explanation.</param>
/// <param name="Value">Current switch value.</param>
/// <param name="Change">Receives the requested value and completes after persistence.</param>
/// <param name="Summary">Optional saved value displayed even while disabled.</param>
public sealed record FeatureOption(string Key, string Label, string Help, bool Value, Func<bool, Task> Change, string? Summary = null);
