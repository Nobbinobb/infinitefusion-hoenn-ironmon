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
    private const string _grassland = "grassland";
    private static readonly HashSet<string> _illustrations =
    [
        "dark", "dragon", "dragon-ghost", "dragon-steel", "fairy-flying", "fairy-grass",
        "fairy-water", "fighting-steel", "fire", "fire-normal", "fire-rock", "flying-water",
        "grass", "grass-poison", "ice", _normal, "normal-water", "rock", "water"
    ];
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
    /// Gets or sets whether to use the full landscape illustration when one is available.
    /// </summary>
    [Parameter]
    public bool FullScene { get; set; }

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
            if (Scene is not null)
            {
                string format = Scene == _grassland && !FullScene ? _webp : _avif;
                return string.Format(CultureInfo.InvariantCulture, _scenePath, Scene, StyleName, format);
            }

            var ids = (Types ?? []).Select(type => type.ToLowerInvariant()).Where(_types.Contains).Distinct().Take(2).Order(StringComparer.Ordinal);
            string key = string.Join('-', ids.DefaultIfEmpty(_normal));
            bool illustrated = FullScene && _illustrations.Contains(key);
            return string.Format(CultureInfo.InvariantCulture, _scenePath, key, StyleName, illustrated ? _avif : _webp);
        }
    }
}
