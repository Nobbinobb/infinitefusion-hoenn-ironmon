using Microsoft.AspNetCore.Components;
using System.Globalization;
using Caption = (string Before, string? Emphasis, string After);

namespace Ironmon.Tracker.App.Components.Common.Sprites;

/// <summary>
/// Renders the application-wide enlarged-sprite dialog outside graph and card stacking contexts.
/// </summary>
public partial class PokemonSpriteDialogHost : IDisposable
{
    private const string _headResourceKey = "Common.BaseStats.Head";
    private const string _bodyResourceKey = "Common.BaseStats.Body";
    private const string _fusionResourceKey = "PokemonSprite.Fusion";
    private const string _componentResourceKey = "Prism.Battle.Component";
    private const string _artistResourceKey = "PokemonSprite.ArtistCredit";
    private PokemonSpritePart _selectedPart;

    /// <summary>
    /// Gets the coordinator that owns the active enlarged-sprite request.
    /// </summary>
    [Inject]
    private PokemonSpriteDialogService Dialog { get; set; } = null!;

    /// <summary>
    /// Gets the active request and its selected image, falling back to the full sprite.
    /// </summary>
    private (PokemonSpriteDialogRequest Request, PokemonSpriteDialogImage Selected)? ActiveImage
    {
        get
        {
            if (Dialog.Current is not { } request)
                return null;

            return (request, request.Images.FirstOrDefault(image => image.Part == _selectedPart) ?? request.Images[0]);
        }
    }

    /// <summary>
    /// Unsubscribes the layout-level host from dialog changes.
    /// </summary>
    public void Dispose()
    {
        Dialog.Changed -= HandleDialogChanged;
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Initializes the requested image selection and subscribes to shared sprite dialog changes.
    /// </summary>
    protected override void OnInitialized()
    {
        _selectedPart = Dialog.Current?.SelectedPart ?? PokemonSpritePart.Fusion;
        Dialog.Changed += HandleDialogChanged;
    }

    /// <summary>
    /// Resets image selection from the current request and schedules the host to render.
    /// </summary>
    private void HandleDialogChanged()
    {
        _selectedPart = Dialog.Current?.SelectedPart ?? PokemonSpritePart.Fusion;
        _ = InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// Selects another image without replacing or stacking the shared dialog.
    /// </summary>
    /// <param name="part">The visual side to enlarge.</param>
    private void SelectImage(PokemonSpritePart part)
    {
        if (Dialog.Current?.Images.Any(image => image.Part == part) == true)
            _selectedPart = part;
    }

    /// <summary>
    /// Formats a component caption with its head or body role marked for emphasis.
    /// </summary>
    /// <param name="part">The displayed sprite part.</param>
    /// <param name="label">The name of the complete Pokémon.</param>
    /// <returns>The component caption, or null when the full sprite is selected.</returns>
    private Caption? GetComponentCaption(PokemonSpritePart part, string label)
    {
        if (part == PokemonSpritePart.Fusion)
            return null;

        string role = GetPartLabel(part);
        return SplitCaption(Text[_componentResourceKey, role, label], role);
    }

    /// <summary>
    /// Formats the credit with the artist's name marked for emphasis.
    /// </summary>
    /// <param name="artist">The artist's name, if supplied with this sprite.</param>
    /// <returns>The localized credit, or null when the artist is unknown.</returns>
    private Caption? GetArtistCredit(string? artist)
        => artist is null ? null : SplitCaption(Text[_artistResourceKey, artist], artist);

    /// <summary>
    /// Splits a translated caption around the first exact occurrence of its emphasized text.
    /// </summary>
    /// <param name="caption">The complete translated caption.</param>
    /// <param name="emphasis">The inserted text to highlight.</param>
    /// <returns>The surrounding text and highlight, or the complete caption without a highlight if absent.</returns>
    private static Caption SplitCaption(string caption, string emphasis)
    {
        int index = caption.IndexOf(emphasis, StringComparison.Ordinal);
        return index < 0
            ? (caption, null, string.Empty)
            : (caption[..index], emphasis, caption[(index + emphasis.Length)..]);
    }

    /// <summary>
    /// Gets the localized role label for an image in the shared viewer.
    /// </summary>
    /// <param name="part">The complete-sprite or visual-component role.</param>
    /// <returns>The localized fusion, head, or body label.</returns>
    private string GetPartLabel(PokemonSpritePart part)
        => Text[part switch { PokemonSpritePart.Head => _headResourceKey, PokemonSpritePart.Body => _bodyResourceKey, _ => _fusionResourceKey }];

    /// <summary>
    /// Closes the active enlarged-sprite dialog.
    /// </summary>
    private void CloseDialog()
        => Dialog.Close();

    /// <summary>
    /// Gets an invariant inline size declaration.
    /// </summary>
    /// <param name="size">The requested square size in pixels.</param>
    /// <returns>The CSS size declaration.</returns>
    private static string GetSizeStyle(int size)
        => string.Create(CultureInfo.InvariantCulture, $"width: {size}px; height: {size}px");
}
