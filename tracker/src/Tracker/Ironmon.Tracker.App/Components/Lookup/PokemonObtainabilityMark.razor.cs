using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup;

/// <summary>
/// Renders one consistent compact run-obtainability indicator.
/// </summary>
public partial class PokemonObtainabilityMark
{
    private const string _calculatingIcon = "…";
    private const string _obtainableIcon = "✓";
    private const string _partnerOnlyIcon = "⇄";
    private const string _partnerOnlyClass = "partner-only";
    private const string _transformationClass = "action-only";
    private const string _unobtainableIcon = "×";

    /// <summary>
    /// Gets or sets the available run-obtainability state.
    /// </summary>
    [Parameter]
    public PokemonObtainabilityStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets whether the completed proof requires the reciprocal combat partner.
    /// </summary>
    [Parameter]
    public bool PartnerOnly { get; set; }

    /// <summary>
    /// Gets or sets whether the indicator uses a text label instead of a glyph.
    /// </summary>
    [Parameter]
    public bool ShowLabel { get; set; }

    /// <summary>
    /// Gets or sets whether a visible status label also includes its compact status icon.
    /// </summary>
    [Parameter]
    public bool IncludeIcon { get; set; }

    /// <summary>
    /// Gets the current display state, preserving partner-only precedence over an action restriction.
    /// </summary>
    private PokemonObtainabilityStatus DisplayStatus => PartnerOnly && RequiresTransformation(Status)
        ? PokemonObtainabilityStatus.Obtainable
        : Status is { } status && Enum.IsDefined(status) ? status : PokemonObtainabilityStatus.Calculating;

    /// <summary>
    /// Indicates whether every route to a species spends a transformation action.
    /// </summary>
    /// <param name="status">The authorized status, or null when hidden.</param>
    /// <returns>True when the species uses the amber check mark.</returns>
    internal static bool RequiresTransformation(PokemonObtainabilityStatus? status)
    {
        return status is PokemonObtainabilityStatus.UnfusionOnly or PokemonObtainabilityStatus.ReversalOnly
            or PokemonObtainabilityStatus.FusionOnly or PokemonObtainabilityStatus.TransformationRequired;
    }

    /// <summary>
    /// Gets the localized accessible status label.
    /// </summary>
    private string Label => DisplayStatus switch
    {
        PokemonObtainabilityStatus.Obtainable when PartnerOnly => Text["Lookup.Obtainability.PartnerOnly"],
        PokemonObtainabilityStatus.Obtainable => Text["Lookup.Obtainability.Obtainable"],
        PokemonObtainabilityStatus.UnfusionOnly => Text["Lookup.Obtainability.UnfusionOnly"],
        PokemonObtainabilityStatus.ReversalOnly => Text["Lookup.Obtainability.ReversalOnly"],
        PokemonObtainabilityStatus.FusionOnly => Text["Lookup.Obtainability.FusionOnly"],
        PokemonObtainabilityStatus.TransformationRequired => Text["Lookup.Obtainability.TransformationRequired"],
        PokemonObtainabilityStatus.Unobtainable => Text["Lookup.Obtainability.Unobtainable"],
        _ => Text["Lookup.Obtainability.Calculating"]
    };

    /// <summary>
    /// Gets the compact status glyph.
    /// </summary>
    private string Icon => DisplayStatus switch
    {
        PokemonObtainabilityStatus.Obtainable when PartnerOnly => _partnerOnlyIcon,
        PokemonObtainabilityStatus.Unobtainable => _unobtainableIcon,
        PokemonObtainabilityStatus.Calculating => _calculatingIcon,
        _ => _obtainableIcon
    };

    /// <summary>
    /// Gets the visual classes for the requested presentation.
    /// </summary>
    private string CssClass => ShowLabel && !IncludeIcon
        ? $"obtainability-state {StatusClass}"
        : $"pokemon-obtainability-mark {StatusClass}";

    /// <summary>
    /// Gets the visual treatment for the status and its confirmed acquisition route.
    /// </summary>
    private string StatusClass => DisplayStatus switch
    {
        PokemonObtainabilityStatus.Obtainable when PartnerOnly => _partnerOnlyClass,
        var status when RequiresTransformation(status) => _transformationClass,
        _ => DisplayStatus.ToString().ToLowerInvariant()
    };
}
