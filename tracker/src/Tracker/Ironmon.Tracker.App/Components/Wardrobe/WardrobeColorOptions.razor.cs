using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Wardrobe;

/// <summary>
/// Displays native base hair colors or skin tones in the wardrobe editor.
/// </summary>
public partial class WardrobeColorOptions
{
    private const string _swatchPrefix = "--ow-swatch:";

    /// <summary>
    /// Gets or sets the localized name of the color group.
    /// </summary>
    [Parameter]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the selectable native color indices in display order.
    /// </summary>
    [Parameter]
    public IReadOnlyList<int> Choices { get; set; } = [];

    /// <summary>
    /// Gets or sets the colors supplied by the game for each native index.
    /// </summary>
    [Parameter, EditorRequired]
    public required IReadOnlyDictionary<int, string> Colors { get; set; }

    /// <summary>
    /// Gets or sets the selected native color index.
    /// </summary>
    [Parameter]
    public int Value { get; set; }

    /// <summary>
    /// Gets or sets whether to include the color group name beside the swatches.
    /// </summary>
    [Parameter]
    public bool ShowLabel { get; set; }

    /// <summary>
    /// Gets or sets whether the game currently rejects editing.
    /// </summary>
    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>
    /// Gets or sets the callback for the chosen native index.
    /// </summary>
    [Parameter]
    public EventCallback<int> Changed { get; set; }

    /// <summary>
    /// Creates a native color swatch declaration with a neutral loading fallback.
    /// </summary>
    /// <param name="choice">The native variant or skin tone index.</param>
    /// <returns>The color declaration.</returns>
    private string ColorStyle(int choice)
        => _swatchPrefix + (Colors.TryGetValue(choice, out string? value) ? value : WardrobeUi.NeutralColor);
}
