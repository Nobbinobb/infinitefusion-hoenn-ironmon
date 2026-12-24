using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Components.Lookup.Research;

/// <summary>
/// Edits a species name or ID, keeping search submission separate from clearing a filtered result.
/// </summary>
public partial class SpeciesSearchField
{
    private ElementReference _input;
    private bool _restoreFocus;

    /// <summary>
    /// Gets or sets the currently edited query.
    /// </summary>
    [Parameter, EditorRequired]
    public string Value { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the change handler for query edits, including clearing the field.
    /// </summary>
    [Parameter]
    public EventCallback<string> ValueChanged { get; set; }

    /// <summary>
    /// Gets or sets the accessible field name.
    /// </summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the search hint.
    /// </summary>
    [Parameter, EditorRequired]
    public string Placeholder { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the action for submitting a search or browsing all species.
    /// </summary>
    [Parameter, EditorRequired]
    public string ActionLabel { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets whether to block edits while the parent is calculating a fusion.
    /// </summary>
    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>
    /// Gets or sets whether a search is pending.
    /// </summary>
    [Parameter]
    public bool Busy { get; set; }

    /// <summary>
    /// Gets or sets the action for submitting the current query.
    /// </summary>
    [Parameter]
    public EventCallback Search { get; set; }

    /// <summary>
    /// Returns keyboard focus once any pending requests let the input receive it again.
    /// </summary>
    /// <param name="firstRender">Whether this is the initial render.</param>
    /// <returns>Completion when focus has been restored.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_restoreFocus || Disabled)
            return;

        _restoreFocus = false;
        await _input.FocusAsync();
    }

    /// <summary>
    /// Submits the query when Enter is pressed and the search can run.
    /// </summary>
    /// <param name="args">The keyboard event.</param>
    /// <returns>Completion of the search action.</returns>
    private Task HandleKeyDown(KeyboardEventArgs args)
        => !Busy && !Disabled && args.Key == TrackerKeyboardKeys.Enter ? Search.InvokeAsync() : Task.CompletedTask;

    /// <summary>
    /// Clears the query and requests focus after the parent has reset its results.
    /// </summary>
    /// <returns>Completion of any resulting search.</returns>
    private Task ClearAsync()
    {
        _restoreFocus = true;
        return ValueChanged.InvokeAsync(string.Empty);
    }
}
