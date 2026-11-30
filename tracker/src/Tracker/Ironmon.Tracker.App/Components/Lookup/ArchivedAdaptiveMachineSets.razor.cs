using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup;

/// <summary>
/// Shows the exact saved Adaptive Machine sets, swaps, and Woods reward for one completed run.
/// </summary>
public partial class ArchivedAdaptiveMachineSets
{
    private bool _final;
    private int _setIndex;
    private AdaptiveMachineReplacementPayload? _replacement;
    private bool _rewardOpen;

    /// <summary>
    /// Gets or sets the recorded starting and final sets and their history.
    /// </summary>
    [Parameter, EditorRequired]
    public required ArchivedAdaptiveMachineSetsPayload Archive { get; set; }

    /// <summary>
    /// Gets or sets the callback that returns to the archived run summary.
    /// </summary>
    [Parameter]
    public EventCallback Back { get; set; }

    /// <summary>
    /// Gets the currently displayed starting or final sets.
    /// </summary>
    private IReadOnlyList<IReadOnlyList<string>> DisplayedSets => _final ? Archive.FinalSets : Archive.StartingSets;

    /// <summary>
    /// Converts a zero-based set index to its shared menu letter.
    /// </summary>
    /// <param name="index">The zero-based index of the set.</param>
    /// <returns>The letter displayed in the game and tracker.</returns>
    private static char SetLetter(int index) => (char)('A' + index);

    /// <summary>
    /// Displays the sets drawn at the start of the archived run.
    /// </summary>
    private void ShowStarting() => _final = false;

    /// <summary>
    /// Displays the sets when the archived run ended.
    /// </summary>
    private void ShowFinal() => _final = true;

    /// <summary>
    /// Switches the set displayed at the current snapshot point.
    /// </summary>
    /// <param name="index">The zero-based index to inspect.</param>
    private void SelectSet(int index) => _setIndex = index;

    /// <summary>
    /// Opens the before and after moves of a recorded swap.
    /// </summary>
    /// <param name="replacement">The selected event.</param>
    private void OpenReplacement(AdaptiveMachineReplacementPayload replacement)
    {
        _setIndex = replacement.SetIndex;
        _replacement = replacement;
    }

    /// <summary>
    /// Opens the exact set received in Petalburg Woods.
    /// </summary>
    private void OpenReward()
    {
        _setIndex = Archive.Reward!.SetIndex;
        _rewardOpen = true;
    }

    /// <summary>
    /// Returns from a replacement or award to the set overview.
    /// </summary>
    private void CloseEntry()
    {
        _replacement = null;
        _rewardOpen = false;
    }

    /// <summary>
    /// Formats the donor and available location for an archived replacement.
    /// </summary>
    /// <param name="replacement">The swap to describe.</param>
    /// <returns>The donor alone or the donor and location.</returns>
    private string FormatReplacement(AdaptiveMachineReplacementPayload replacement)
        => string.IsNullOrWhiteSpace(replacement.Area) ? replacement.Donor : Text["AdaptiveMachines.ReplacementContext", replacement.Donor, replacement.Area];
}
