using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Battle;

/// <summary>
/// Keeps each participant's inspection control separate from its selection button.
/// </summary>
/// <typeparam name="TSlot">The player or opponent snapshot for a single field position.</typeparam>
public partial class BattleSlotSelector<TSlot>
{
    /// <summary>
    /// Gets each displayed slot with the identifier used for rendering and selection.
    /// </summary>
    private IEnumerable<(TSlot Slot, string? Id)> Entries => Slots.Select(slot => (slot, SlotKey(slot)));

    /// <summary>
    /// Gets or sets the participants in field order.
    /// </summary>
    [Parameter]
    public IEnumerable<TSlot> Slots { get; set; } = [];

    /// <summary>
    /// Gets or sets the participant identity selector.
    /// </summary>
    [Parameter]
    public Func<TSlot, string?> SlotKey { get; set; } = default!;

    /// <summary>
    /// Gets or sets the displayed participant identifier.
    /// </summary>
    [Parameter]
    public string? Selection { get; set; }

    /// <summary>
    /// Gets or sets the selection callback.
    /// </summary>
    [Parameter]
    public EventCallback<string?> Selected { get; set; }

    /// <summary>
    /// Gets or sets the button content.
    /// </summary>
    [Parameter]
    public RenderFragment<TSlot> Content { get; set; } = default!;

    /// <summary>
    /// Gets or sets the independent inspection control.
    /// </summary>
    [Parameter]
    public RenderFragment<TSlot> Portrait { get; set; } = default!;

    /// <summary>
    /// Gets or sets an optional selection announcement.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>
    /// Gets or sets the side style.
    /// </summary>
    [Parameter]
    public string? Class { get; set; }

    /// <summary>
    /// Gets or sets the selector label.
    /// </summary>
    [Parameter]
    public string Label { get; set; } = string.Empty;
}
