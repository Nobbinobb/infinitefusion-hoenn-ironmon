using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Battle;

/// <summary>
/// Arranges the visible identity, stats, moves and badges for either side of a battle.
/// </summary>
public partial class BattleCard
{
    /// <summary>
    /// Gets or sets whether the subject is an opponent.
    /// </summary>
    [Parameter]
    public bool Opponent { get; set; }

    /// <summary>
    /// Gets or sets the visible opponent conditions displayed alongside the name.
    /// </summary>
    [Parameter]
    public RenderFragment? Conditions { get; set; }

    /// <summary>
    /// Gets or sets the visible base stat total for the enlarged portrait.
    /// </summary>
    [Parameter]
    public int? BaseStatTotal { get; set; }

    /// <summary>
    /// Gets or sets the game directory for portraits and badges.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the visible portrait path.
    /// </summary>
    [Parameter]
    public string? SpritePath { get; set; }

    /// <summary>
    /// Gets or sets the portrait description.
    /// </summary>
    [Parameter]
    public string SpriteLabel { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the displayed name.
    /// </summary>
    [Parameter]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the identity heading.
    /// </summary>
    [Parameter]
    public string Kicker { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the visible level, when available.
    /// </summary>
    [Parameter]
    public int? Level { get; set; }

    /// <summary>
    /// Gets or sets the optional gender.
    /// </summary>
    [Parameter]
    public string? Gender { get; set; }

    /// <summary>
    /// Gets or sets the visible types.
    /// </summary>
    [Parameter]
    public IReadOnlyList<string> Types { get; set; } = [];

    /// <summary>
    /// Gets or sets run badge ownership, when known.
    /// </summary>
    [Parameter]
    public IReadOnlyList<bool>? Badges { get; set; }

    /// <summary>
    /// Gets or sets the current subject’s defense command.
    /// </summary>
    [Parameter]
    public EventCallback OpenDefense { get; set; }

    /// <summary>
    /// Gets or sets the selector region supplied by the side adapter.
    /// </summary>
    [Parameter]
    public RenderFragment? Selector { get; set; }

    /// <summary>
    /// Gets or sets the metadata region supplied by the side adapter.
    /// </summary>
    [Parameter]
    public RenderFragment? Metadata { get; set; }

    /// <summary>
    /// Gets or sets the facts region supplied by the side adapter.
    /// </summary>
    [Parameter]
    public RenderFragment? Facts { get; set; }

    /// <summary>
    /// Gets or sets the health region supplied by the side adapter.
    /// </summary>
    [Parameter]
    public RenderFragment? Health { get; set; }

    /// <summary>
    /// Gets or sets the actions region supplied by the side adapter.
    /// </summary>
    [Parameter]
    public RenderFragment? Actions { get; set; }

    /// <summary>
    /// Gets or sets the stats region supplied by the side adapter.
    /// </summary>
    [Parameter]
    public RenderFragment? Stats { get; set; }

    /// <summary>
    /// Gets or sets the moves region supplied by the side adapter.
    /// </summary>
    [Parameter]
    public RenderFragment? Moves { get; set; }
}
