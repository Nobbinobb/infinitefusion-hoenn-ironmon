using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Player;

/// <summary>
/// Displays the original runner's game-verified requirements without choosing an evolution.
/// </summary>
public partial class EvolutionRequirements
{
    /// <summary>
    /// Gets or sets the presenter's ordered requirement list.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<EvolutionSnapshot> Requirements { get; set; } = [];

    /// <summary>
    /// Gets or sets the selected runner's current level.
    /// </summary>
    [Parameter]
    public int Level { get; set; }

    /// <summary>
    /// Gets or sets the installation directory for item art.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets whether to show the inline summary or every requirement.
    /// </summary>
    [Parameter]
    public RequirementDisplay Display { get; set; }

    /// <summary>
    /// Gets or sets the callback for opening the complete list.
    /// </summary>
    [Parameter]
    public EventCallback ShowAll { get; set; }

    /// <summary>
    /// Gets the leading requirement in display order, or null for a final evolution.
    /// </summary>
    private EvolutionSnapshot? FirstRequirement => Requirements.FirstOrDefault();

    /// <summary>
    /// Gets the inline readiness tooltip when a requirement is available.
    /// </summary>
    private string? SummaryDescription => FirstRequirement is { } first ? Description(first) : null;

    /// <summary>
    /// Places eligible stones before reached levels while preserving the game order within each group.
    /// </summary>
    /// <param name="requirements">The current original runner's requirement snapshots.</param>
    /// <returns>A display list that leaves the supplied list unchanged.</returns>
    internal static IReadOnlyList<EvolutionSnapshot> OrderForDisplay(IReadOnlyList<EvolutionSnapshot> requirements)
    {
        return requirements.Count < 2 ? requirements : [.. requirements.OrderBy(requirement => requirement switch
        {
            { Ready: true, ItemInBag: true } => 0,
            { Ready: true, Kind: EvolutionRequirementKind.Level } => 1,
            { Ready: true } => 2,
            _ => 3
        })];
    }

    /// <summary>
    /// Describes a verified result without assuming a level or carried item meets any extra restrictions.
    /// </summary>
    /// <param name="requirement">The game-supplied method details.</param>
    /// <returns>The readiness label or a neutral indicator.</returns>
    private string Description(EvolutionSnapshot requirement)
    {
        return requirement switch
        {
            { Ready: true, ItemInBag: true } => Text["Player.Evolution.InBag"],
            { Ready: true, Kind: EvolutionRequirementKind.Level } => Text["Player.Evolution.LevelReached"],
            { Ready: true } => Text["Player.Evolution.Met"],
            { ItemInBag: false } => Text["Player.Evolution.NotInBag"],
            { Level: int minimum } when minimum > Level => Text["Player.Evolution.Progress", Level, minimum],
            { Ready: false } => Text["Player.Evolution.NotMet"],
            _ => Text["Player.Evolution.Unknown"]
        };
    }
}
