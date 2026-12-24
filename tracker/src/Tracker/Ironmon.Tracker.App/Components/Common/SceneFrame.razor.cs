using Microsoft.AspNetCore.Components;
using System.Globalization;

namespace Ironmon.Tracker.App.Components.Common;

/// <summary>
/// Places foreground content over artwork selected by scene or visible types.
/// </summary>
public partial class SceneFrame
{
    private const string _pixel = "pixel";
    private const string _painted = "painted";
    private const string _normal = "normal";
    private const string _scenePath = "scenery/{0}-{1}.{2}";
    private const string _webp = "webp";
    private const string _avif = "avif";
    private static readonly HashSet<string> _types = ["normal", "fire", "water", "electric", "grass", "ice", "fighting", "poison", "ground", "flying", "psychic", "bug", "rock", "ghost", "dragon", "dark", "steel", "fairy"];

    /// <summary>
    /// Gets or sets the visible types of the subject.
    /// </summary>
    [Parameter]
    public IReadOnlyList<string>? Types { get; set; }

    /// <summary>
    /// Gets or sets the fixed background in a non-battle scene.
    /// </summary>
    [Parameter]
    public string? Scene { get; set; }

    /// <summary>
    /// Gets or sets the feature layout class.
    /// </summary>
    [Parameter]
    public string? Class { get; set; }

    /// <summary>
    /// Gets or sets whether to offer the session artwork switch.
    /// </summary>
    [Parameter]
    public bool Switchable { get; set; } = true;

    /// <summary>
    /// Gets or sets the foreground controls.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>
    /// Gets or sets the session artwork preference.
    /// </summary>
    [CascadingParameter(Name = ArtworkSwitch.SceneryParameter)]
    public bool Painted { get; set; }

    /// <summary>
    /// Gets the style used by both the image path and its container.
    /// </summary>
    private string StyleName => Painted ? _painted : _pixel;

    /// <summary>
    /// Resolves the canonical unordered type pair or the requested scenic illustration.
    /// </summary>
    private string Source
    {
        get
        {
            var ids = (Types ?? []).Select(type => type.ToLowerInvariant()).Where(_types.Contains).Distinct().Take(2).Order(StringComparer.Ordinal);
            string key = string.Join('-', ids);
            return string.Format(CultureInfo.InvariantCulture, _scenePath, Scene ?? (key.Length == 0 ? _normal : key), StyleName, Scene is null ? _webp : _avif);
        }
    }
}
