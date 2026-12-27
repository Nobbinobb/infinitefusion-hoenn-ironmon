using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Starter;

/// <summary>
/// Displays one starter with separate selection and sprite-preview actions.
/// </summary>
public partial class StarterChoiceCard
{
    private const string _pairNames = "Starter.Selection.PairNames";
    private static readonly string[] _landscapes = ["grass", "fire-normal", "dragon-ghost"];

    /// <summary>
    /// Gets the scenery assigned to a ball independently of its hidden contents.
    /// </summary>
    /// <param name="index">The zero-based offer index.</param>
    /// <returns>The scene name for the slot artwork.</returns>
    internal static string Landscape(int index)
        => _landscapes[Math.Clamp(index, 0, _landscapes.Length - 1)];

    /// <summary>
    /// Gets or sets the legally visible starter information.
    /// </summary>
    [Parameter, EditorRequired]
    public StarterChoiceSnapshot Choice { get; set; } = null!;

    /// <summary>
    /// Gets or sets whether this slot is the deterministic random pick.
    /// </summary>
    [Parameter]
    public bool RandomPick { get; set; }

    /// <summary>
    /// Gets or sets the optional inclusive BST ceiling.
    /// </summary>
    [Parameter]
    public int? Ceiling { get; set; }

    /// <summary>
    /// Gets or sets whether automatic-selection restrictions apply.
    /// </summary>
    [Parameter]
    public bool AutoSelect { get; set; }

    /// <summary>
    /// Gets or sets the game directory for sprite loading.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets whether the selection action is currently available.
    /// </summary>
    [Parameter]
    public bool CanSelect { get; set; }

    /// <summary>
    /// Gets or sets the callback requesting selection confirmation.
    /// </summary>
    [Parameter]
    public EventCallback Selected { get; set; }

    /// <summary>
    /// Formats a starter or pair consistently on the selection card and its confirmation.
    /// </summary>
    /// <param name="choice">The revealed starter slot.</param>
    /// <param name="text">The active tracker localizer.</param>
    /// <returns>The localized pair of names or the single species name, if available.</returns>
    internal static string GetDisplayName(StarterChoiceSnapshot choice, IStringLocalizer text)
    {
        string name = choice.SpeciesName ?? string.Empty;
        return choice.Partner is { } partner ? text[_pairNames, name, partner.SpeciesName].Value : name;
    }
}
