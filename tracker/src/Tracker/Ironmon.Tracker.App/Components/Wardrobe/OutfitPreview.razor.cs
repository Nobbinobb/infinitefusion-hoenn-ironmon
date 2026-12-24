using Ironmon.Tracker.Protocol.Wardrobe;
using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Wardrobe;

/// <summary>
/// Presents one game-rendered trainer over the selected Dusk room.
/// </summary>
public partial class OutfitPreview
{
    private static readonly (string Mode, string Label)[] Poses = [(WardrobeProtocol.Portrait, WardrobeUi.Portrait), (WardrobeProtocol.Front, WardrobeUi.Front), (WardrobeProtocol.Back, WardrobeUi.Back), (WardrobeProtocol.Left, WardrobeUi.Left), (WardrobeProtocol.Right, WardrobeUi.Right), (WardrobeProtocol.Bike, WardrobeUi.Bike)];

    /// <summary>
    /// Gets or sets the current native image, or null while loading.
    /// </summary>
    [Parameter]
    public string? Image { get; set; }

    /// <summary>
    /// Gets or sets the accessible outfit name.
    /// </summary>
    [Parameter]
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the currently displayed pose.
    /// </summary>
    [Parameter]
    public string Pose { get; set; } = WardrobeProtocol.Portrait;

    /// <summary>
    /// Gets or sets whether pose changes are unavailable.
    /// </summary>
    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>
    /// Gets or sets whether the preview is expanded.
    /// </summary>
    [Parameter]
    public bool Zoomed { get; set; }

    /// <summary>
    /// Gets or sets the expansion toggle callback.
    /// </summary>
    [Parameter]
    public EventCallback ZoomChanged { get; set; }

    /// <summary>
    /// Gets or sets the requested game preview pose callback.
    /// </summary>
    [Parameter]
    public EventCallback<string> PoseChanged { get; set; }

    /// <summary>
    /// Cycles forward or back through the ordered native poses.
    /// </summary>
    /// <param name="delta">One for next or negative one for previous.</param>
    /// <returns>The completion of the owner's pose change.</returns>
    private Task StepAsync(int delta)
    {
        int position = Array.FindIndex(Poses, item => item.Mode == Pose);
        return PoseChanged.InvokeAsync(Poses[(position + delta + Poses.Length) % Poses.Length].Mode);
    }
}
