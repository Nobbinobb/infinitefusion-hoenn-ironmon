using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Pages;

/// <summary>
/// Presents the selected save and its optional recorded rules.
/// </summary>
public partial class SaveCard
{
    private const string _timeFormat = "{0}:{1:00}:{2:00}";

    /// <summary>
    /// Gets or sets the selected loadable file.
    /// </summary>
    [Parameter]
    public GameSaveSlotPayload Slot { get; set; } = new();

    /// <summary>
    /// Gets or sets the game directory for the portrait.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets whether this is the most recently saved file.
    /// </summary>
    [Parameter]
    public bool Latest { get; set; }

    /// <summary>
    /// Gets or sets whether this card still awaits verification by the game.
    /// </summary>
    [Parameter]
    public bool Cached { get; set; }

    /// <summary>
    /// Gets or sets whether recorded rules are visible.
    /// </summary>
    [Parameter]
    public bool ShowRules { get; set; }

    /// <summary>
    /// Gets or sets the rule visibility callback.
    /// </summary>
    [Parameter]
    public EventCallback<bool> ShowRulesChanged { get; set; }

    /// <summary>
    /// Formats elapsed time without wrapping the hours after one day.
    /// </summary>
    /// <param name="seconds">The saved play time in seconds.</param>
    /// <returns>Hours, minutes and seconds for the save card or file picker.</returns>
    internal static string FormatPlayTime(long seconds)
        => string.Format(_timeFormat, seconds / 3600, seconds / 60 % 60, seconds % 60);
}
