using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup;

/// <summary>
/// Shows up to five consecutive pages and lets the owner load a page directly.
/// </summary>
public partial class LookupPager
{
    private const int _visiblePageLimit = 5;
    private const string _resultRangeKey = "Lookup.Search.ResultRange";

    /// <summary>
    /// Gets or sets the page the owner has finished loading.
    /// </summary>
    [Parameter, EditorRequired]
    public PaginationState State { get; set; } = null!;

    /// <summary>
    /// Gets or sets the total result count.
    /// </summary>
    [Parameter]
    public int Total { get; set; }

    /// <summary>
    /// Gets or sets the accessible description of this result list.
    /// </summary>
    [Parameter]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets whether to suspend navigation while an update is pending.
    /// </summary>
    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>
    /// Shows the current and last page between the arrow controls in a result header.
    /// </summary>
    [Parameter]
    public bool Compact { get; set; }

    /// <summary>
    /// Gets or sets the callback for a requested zero-based page.
    /// </summary>
    [Parameter, EditorRequired]
    public EventCallback<int> Selected { get; set; }

    /// <summary>
    /// Gets the number of pages in this result set.
    /// </summary>
    private int PageCount => State.GetMaximumPage(Total) + 1;

    /// <summary>
    /// Gets the zero-based page indices centered on the current page where possible.
    /// </summary>
    private IEnumerable<int> VisiblePageIndices
    {
        get
        {
            int count = PageCount;
            int start = Math.Clamp(State.PageIndex - _visiblePageLimit / 2, 0, Math.Max(0, count - _visiblePageLimit));
            return Enumerable.Range(start, Math.Min(_visiblePageLimit, count));
        }
    }

    /// <summary>
    /// Gets the announcement of the visible one-based result range.
    /// </summary>
    private string ResultRange
    {
        get
        {
            (int first, int last) = State.GetRange(Total);
            return Text[_resultRangeKey, first, last, Total];
        }
    }
}
