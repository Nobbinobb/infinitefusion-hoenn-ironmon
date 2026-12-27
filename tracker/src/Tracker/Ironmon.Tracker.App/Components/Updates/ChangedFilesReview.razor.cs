using Ironmon.Updater.Core;
using Ironmon.Updater.Infrastructure;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Updates;

/// <summary>
/// Collects consent for the exact file list in one captured review, keeping partial choices local.
/// </summary>
public partial class ChangedFilesReview
{
    private readonly HashSet<string> _selected = new(StringComparer.Ordinal);
    private (FilePlanEntry Entry, string Directory, string Name)[] _conflicts = [];

    /// <summary>
    /// Gets or sets the exact immutable review shown in this dialog.
    /// </summary>
    [Parameter]
    public TrackerUpdateReview Review { get; set; } = null!;

    /// <summary>
    /// Gets or sets the action after each replacement has been selected.
    /// </summary>
    [Parameter]
    public EventCallback<TrackerUpdateReview> Approved { get; set; }

    /// <summary>
    /// Gets or sets the action that dismisses and discards this selection.
    /// </summary>
    [Parameter]
    public EventCallback Cancelled { get; set; }

    /// <summary>
    /// Gets or sets the action that creates a fresh review after a blocking conflict.
    /// </summary>
    [Parameter]
    public EventCallback CheckAgain { get; set; }

    /// <summary>
    /// Gets whether a folder or other structural change prevents approval.
    /// </summary>
    private bool Blocked { get; set; }

    /// <summary>
    /// Gets whether the user selected every required replacement.
    /// </summary>
    private bool Complete => !Blocked && _selected.Count > 0 && _conflicts.All(file => _selected.Contains(file.Entry.Path));

    /// <summary>
    /// Prepares the conflict list and approval state for the supplied immutable review.
    /// </summary>
    protected override void OnParametersSet()
    {
        _conflicts = [.. Review.Plan.Entries.Where(entry => entry.Action == FilePlanAction.Conflict).Select(DescribeFile)];
        Blocked = _conflicts.Any(file => !file.Entry.CanReplaceAfterBackup);
    }

    /// <summary>
    /// Separates the display name from its directory while retaining the original consent path.
    /// </summary>
    /// <param name="entry">The conflicting entry from the captured review.</param>
    /// <returns>The original entry, its directory including the last separator, and its name.</returns>
    private static (FilePlanEntry Entry, string Directory, string Name) DescribeFile(FilePlanEntry entry)
    {
        int nameStart = entry.Path.LastIndexOfAny(['/', '\\']) + 1;
        return (entry, entry.Path[..nameStart], entry.Path[nameStart..]);
    }

    /// <summary>
    /// Updates a local choice without changing updater consent.
    /// </summary>
    /// <param name="entry">The displayed file plan entry.</param>
    /// <param name="selected">Whether the user selected its replacement.</param>
    private void SelectFile(FilePlanEntry entry, bool selected)
    {
        if (selected && entry.CanReplaceAfterBackup)
        {
            _selected.Add(entry.Path);
        }
        else
        {
            _selected.Remove(entry.Path);
        }
    }

    /// <summary>
    /// Returns the reviewed plan only after all conflicts have been explicitly resolved.
    /// </summary>
    /// <returns>The completion of approval dispatch.</returns>
    private Task ConfirmAsync()
        => Complete ? Approved.InvokeAsync(Review) : Task.CompletedTask;
}
