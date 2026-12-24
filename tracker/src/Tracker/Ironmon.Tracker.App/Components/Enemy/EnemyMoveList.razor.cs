using Ironmon.Tracker.App.Components.Common.Moves;
using Microsoft.AspNetCore.Components;
using System.Globalization;

namespace Ironmon.Tracker.App.Components.Enemy;

/// <summary>
/// Renders remembered moves applicable to one selected opposing Pokemon.
/// </summary>
public partial class EnemyMoveList
{
    private ObservedMoveSnapshot? _selectedMove;

    /// <summary>
    /// Gets or initializes tracker-owned run knowledge.
    /// </summary>
    [Inject]
    private TrackerKnowledgeStore Knowledge { get; set; } = null!;

    /// <summary>
    /// Gets or sets the selected opposing Pokemon.
    /// </summary>
    [Parameter]
    public EnemyPokemonSnapshot? Enemy { get; set; }

    /// <summary>
    /// Gets or sets the active battle identifier.
    /// </summary>
    [Parameter]
    public string? BattleId { get; set; }

    /// <summary>
    /// Gets or sets legally visible player types used for effectiveness.
    /// </summary>
    [Parameter]
    public IReadOnlyList<string>? PlayerTypes { get; set; }

    /// <summary>
    /// Gets or sets the player's current evasion stage.
    /// </summary>
    [Parameter]
    public int PlayerEvasionStage { get; set; }

    /// <summary>
    /// Gets or sets the visible active targets in battlefield order.
    /// </summary>
    [Parameter]
    public IReadOnlyList<MoveMatchupTarget> Targets { get; set; } = [];

    /// <summary>
    /// Gets or sets the game root used to resolve target portraits.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets the common source for the known move count and displayed rows.
    /// </summary>
    private IReadOnlyList<ObservedMoveSnapshot> VisibleMoves { get; set; } = [];

    /// <summary>
    /// Refreshes the observed moves after a selection, battle or knowledge update.
    /// </summary>
    protected override void OnParametersSet()
        => VisibleMoves = GetMoves();

    /// <summary>
    /// Gets remembered moves applicable to the selected enemy's visible level.
    /// </summary>
    /// <returns>The selected enemy's remembered moves.</returns>
    private IReadOnlyList<ObservedMoveSnapshot> GetMoves()
        => Enemy is null ? [] : Knowledge.GetDisplayedMoves(Enemy.SpeciesId, Enemy.Level, BattleId, Enemy.EnemyId, Enemy.Position, Enemy.PartyIndex);

    /// <summary>
    /// Formats observed enemy PP without implying unknown starting PP usage.
    /// </summary>
    /// <param name="move">The remembered move.</param>
    /// <returns>The observed PP text.</returns>
    private static string FormatObservedPp(ObservedMoveSnapshot move)
        => move.PpAfterUse is null ? $"-- / {move.TotalPp}" : $"{move.PpAfterUse} / {move.TotalPp}";

    /// <summary>
    /// Formats observed remaining PP for the compact move row.
    /// </summary>
    /// <param name="move">The remembered move.</param>
    /// <returns>The observed remaining PP, or a placeholder when unknown.</returns>
    private static string FormatObservedCurrentPp(ObservedMoveSnapshot move)
        => move.PpAfterUse?.ToString(CultureInfo.InvariantCulture) ?? "--";

    /// <summary>
    /// Opens full information for one remembered move.
    /// </summary>
    /// <param name="move">The selected move.</param>
    private void SelectMove(ObservedMoveSnapshot move)
        => _selectedMove = move;

    /// <summary>
    /// Closes the selected move information.
    /// </summary>
    private void CloseMove()
        => _selectedMove = null;
}
