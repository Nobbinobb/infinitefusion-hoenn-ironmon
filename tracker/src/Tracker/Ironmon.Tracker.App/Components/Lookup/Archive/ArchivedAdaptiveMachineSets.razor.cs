using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Components.Lookup.Archive;

/// <summary>
/// Shows the exact saved Adaptive Machine sets, swaps, and Woods reward for one completed run.
/// </summary>
public partial class ArchivedAdaptiveMachineSets
{
    private readonly PaginationState _log = new(6);
    private bool _logOpen;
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
    private static char SetLetter(int index)
        => (char)('A' + index);

    /// <summary>
    /// Displays the sets drawn at the start of the archived run.
    /// </summary>
    private void ShowStarting()
    {
        _final = false;
        _setIndex = _setIndex < DisplayedSets.Count ? _setIndex : 0;
    }

    /// <summary>
    /// Displays the sets when the archived run ended.
    /// </summary>
    private void ShowFinal()
    {
        _final = true;
        _setIndex = _setIndex < DisplayedSets.Count ? _setIndex : 0;
    }

    /// <summary>
    /// Switches the set displayed at the current snapshot point.
    /// </summary>
    /// <param name="index">The zero-based index to inspect.</param>
    private void SelectSet(int index)
        => _setIndex = index;

    /// <summary>
    /// Opens the most recently viewed page of replacements.
    /// </summary>
    private void OpenLog()
        => _logOpen = true;

    /// <summary>
    /// Returns to the selected starting or final sets.
    /// </summary>
    private void CloseLog()
        => _logOpen = false;

    /// <summary>
    /// Returns from one archived machine page at a time.
    /// </summary>
    /// <param name="args">The pressed key.</param>
    /// <returns>Completion of navigation to the previous page.</returns>
    private Task HandleKeyDown(KeyboardEventArgs args)
    {
        if (args.Key != "Escape")
            return Task.CompletedTask;

        if (_replacement is not null || _rewardOpen)
        {
            CloseEntry();
        }
        else if (_logOpen)
        {
            CloseLog();
        }
        else
        {
            return Back.InvokeAsync();
        }

        return Task.CompletedTask;
    }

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
