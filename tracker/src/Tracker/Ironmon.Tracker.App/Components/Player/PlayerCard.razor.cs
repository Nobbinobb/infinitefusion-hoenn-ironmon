using Ironmon.Tracker.App.Components.Common.Moves;
using Ironmon.Tracker.App.Components.Common.Stats;
using Microsoft.AspNetCore.Components;
using System.Globalization;

namespace Ironmon.Tracker.App.Components.Player;

/// <summary>
/// Renders the complete active-player tracker card.
/// </summary>
public partial class PlayerCard
{
    private const string _activeFusionResourceKey = "Player.Card.ActiveFusion";
    private const string _activePokemonResourceKey = "Player.Card.ActivePokemon";
    private const string _transformedFusionResourceKey = "Player.Card.TransformedFusion";
    private const string _transformedResourceKey = "Player.Card.Transformed";
    private const string _hpStat = "HP";
    private const string _spaStat = "SPA";
    private const string _spdStat = "SPD";
    private const string _atkStat = "ATK";
    private const string _defStat = "DEF";
    private const string _speStat = "SPE";
    private const string _bstStat = "BST";
    private const string _unknownStat = "—";
    private bool _itemsOpen;
    private bool _natureOpen;
    private bool _heldItemOpen;
    private bool _evolutionsOpen;
    private IReadOnlyList<EvolutionSnapshot> _requirements = [];
    private AbilitySnapshot? _selectedAbility;
    private bool _defenseOpen;
    private (string? Member, string? Pokemon) _displayedIdentity;

    /// <summary>
    /// Gets or sets the active player Pokemon.
    /// </summary>
    [Parameter]
    public PlayerPokemonSnapshot? Player { get; set; }

    /// <summary>
    /// Gets or sets the contextual Doubles action for inspecting Adaptive Machine sets.
    /// </summary>
    [Parameter]
    public EventCallback AdaptiveMachineSetsRequested { get; set; }

    /// <summary>
    /// Gets or sets the connected game installation directory.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets or sets the current save's individual gym badge flags.
    /// </summary>
    [Parameter]
    public IReadOnlyList<bool>? Badges { get; set; }

    /// <summary>
    /// Gets or sets visible opposing types used for move effectiveness.
    /// </summary>
    [Parameter]
    public IReadOnlyList<string>? TargetTypes { get; set; }

    /// <summary>
    /// Gets or sets the selected target's current evasion stage.
    /// </summary>
    [Parameter]
    public int TargetEvasionStage { get; set; }

    /// <summary>
    /// Gets or sets whether the game currently has an active battle.
    /// </summary>
    [Parameter]
    public bool InBattle { get; set; }

    /// <summary>
    /// Gets or sets the active battle identifier.
    /// </summary>
    [Parameter]
    public string? BattleId { get; set; }

    /// <summary>
    /// Gets or sets the selected opposing battler position for targeted items.
    /// </summary>
    [Parameter]
    public int? TargetPosition { get; set; }

    /// <summary>
    /// Gets the current Doubles command and members.
    /// </summary>
    [Parameter]
    public PlayerRosterSnapshot? Roster { get; set; }

    /// <summary>
    /// Gets or sets the callback that switches the displayed Doubles runner.
    /// </summary>
    [Parameter]
    public EventCallback<string?> SelectedMemberIdChanged { get; set; }

    /// <summary>
    /// Gets the visible opponents available for targeted item use.
    /// </summary>
    [Parameter]
    public IReadOnlyList<EnemyPokemonSnapshot> Enemies { get; set; } = [];

    /// <summary>
    /// Gets or sets the battle position under the native target cursor, when it is open.
    /// </summary>
    [Parameter]
    public int? HighlightedPosition { get; set; }

    /// <summary>
    /// Gets the living ally if a second runner is active.
    /// </summary>
    private MoveMatchupTarget? Ally
    {
        get
        {
            var ally = Roster?.Members.FirstOrDefault(member => member.Position.HasValue && member.MemberId != Player?.MemberId && member.CurrentHp > 0);
            return ally?.Position is int position
                ? new(position, ally.SpeciesName, ally.SpritePath, ally.Types) { Evasion = ally.StatStages.Evasion }
                : null;
        }
    }

    /// <summary>
    /// Gets all visible opposing targets in field order.
    /// </summary>
    private IReadOnlyList<MoveMatchupTarget> Opponents =>
        [.. Enemies.Select(enemy => new MoveMatchupTarget(enemy.Position, enemy.SpeciesName, enemy.SpritePath, enemy.Types) { Evasion = enemy.StatStages.Evasion })];

    /// <summary>
    /// Gets only the highlighted ally or the opponent columns for the compact list.
    /// </summary>
    private IReadOnlyList<MoveMatchupTarget> MoveTargets =>
        Ally is { } ally && ally.Position == HighlightedPosition ? [ally] : Opponents;

    /// <summary>
    /// Gets the full comparison independently of the current cursor.
    /// </summary>
    private IReadOnlyList<MoveMatchupTarget> DetailTargets =>
        Enemies.Count > 0 && Ally is { } ally ? [.. Opponents, ally] : Opponents;

    /// <summary>
    /// Returns to the card when the selected individual changes.
    /// </summary>
    protected override void OnParametersSet()
    {
        var identity = (Player?.MemberId, Player?.PokemonId);
        if (_displayedIdentity != identity)
        {
            _defenseOpen = false;
            _selectedAbility = null;
            _itemsOpen = false;
            CloseSupplement();
        }

        _displayedIdentity = identity;
        _requirements = EvolutionRequirements.OrderForDisplay(Player?.Evolutions ?? []);
        if (_requirements.Count < 2)
            _evolutionsOpen = false;
    }

    /// <summary>
    /// Opens the selected Pokemon's live defense overview.
    /// </summary>
    private void OpenDefense()
    {
        _selectedAbility = null;
        _itemsOpen = false;
        _defenseOpen = true;
    }

    /// <summary>
    /// Returns from the defense overview to the Pokemon card.
    /// </summary>
    private void CloseDefense()
        => _defenseOpen = false;

    /// <summary>
    /// Gets the visible player name or waiting label.
    /// </summary>
    /// <returns>The card heading.</returns>
    private string GetName()
        => Player?.Nickname ?? Text["Player.Card.WaitingForPlayer"];

    /// <summary>
    /// Gets whether the species name adds information beyond the visible nickname.
    /// </summary>
    /// <returns>Whether to show the species as secondary identity metadata.</returns>
    private bool HasDistinctNickname()
        => Player is not null && !string.Equals(Player.Nickname, Player.SpeciesName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the active, transformed, and fusion-aware card heading.
    /// </summary>
    /// <returns>The localized card heading.</returns>
    private string GetCardKicker()
    {
        if (Player?.Transformed == true)
            return Text[Player.Fusion ? _transformedFusionResourceKey : _transformedResourceKey];

        return Text[Player?.Fusion == true ? _activeFusionResourceKey : _activePokemonResourceKey];
    }

    /// <summary>
    /// Gets the current and maximum HP display.
    /// </summary>
    /// <returns>The HP text.</returns>
    private string GetHpText()
        => Player is null ? "-- / --" : $"{Player.CurrentHp} / {Player.MaximumHp}";

    /// <summary>
    /// Gets the accessible HP-bar label.
    /// </summary>
    /// <returns>The HP label.</returns>
    private string GetHpLabel()
        => Player is null ? Text["Player.Card.HpUnknown"] : Text["Player.Card.HpCurrentOfMaximum", Player.CurrentHp, Player.MaximumHp];

    /// <summary>
    /// Gets the healing inventory count and percentage.
    /// </summary>
    /// <returns>The healing summary.</returns>
    private string GetHealingText()
        => Player is null ? "-- · --%" : $"{Player.Healing.ItemCount} · {Player.Healing.Percentage:0.#}%";

    /// <summary>
    /// Gets the nature's increased and decreased stat abbreviations.
    /// </summary>
    /// <returns>The nature adjustment tooltip, or an empty string without a player.</returns>
    private string GetNatureTooltip()
    {
        if (Player is null)
            return string.Empty;

        if (Player.Transformed)
            return string.Empty;

        NatureAdjustmentsSnapshot adjustments = Player.NatureAdjustments;
        (string Name, StatAdjustment Adjustment)[] stats =
        [
            ("ATK", adjustments.Attack),
            ("DEF", adjustments.Defense),
            ("SPA", adjustments.SpecialAttack),
            ("SPD", adjustments.SpecialDefense),
            ("SPE", adjustments.Speed)
        ];

        List<string> description = [];
        string? increased = stats.FirstOrDefault(stat => stat.Adjustment == StatAdjustment.Increased).Name;
        string? decreased = stats.FirstOrDefault(stat => stat.Adjustment == StatAdjustment.Decreased).Name;
        if (increased is not null)
            description.Add($"+{increased}");

        if (decreased is not null)
            description.Add($"−{decreased}");

        return description.Count == 0 ? Text["Player.Card.NatureNoStatChange"] : string.Join(" / ", description);
    }

    /// <summary>
    /// Gets the persistent moves that PP-restoring items actually target.
    /// </summary>
    /// <returns>The PP-item move targets.</returns>
    private IReadOnlyList<PlayerMoveSnapshot> GetPpItemMoves()
    {
        if (Player is null)
            return [];

        return Player.StoredMoves.Count > 0 ? Player.StoredMoves : Player.Moves;
    }

    /// <summary>
    /// Opens full information for the player's known ability.
    /// </summary>
    /// <param name="ability">The selected ability.</param>
    private void SelectAbility(AbilitySnapshot ability)
        => _selectedAbility = ability;

    /// <summary>
    /// Closes the selected ability information.
    /// </summary>
    private void CloseAbility()
        => _selectedAbility = null;

    /// <summary>
    /// Opens the complete battle-item inventory.
    /// </summary>
    private void OpenItems()
        => _itemsOpen = true;

    /// <summary>
    /// Closes the complete battle-item inventory.
    /// </summary>
    private void CloseItems()
        => _itemsOpen = false;

    /// <summary>
    /// Opens the nature explanation.
    /// </summary>
    private void OpenNature()
        => _natureOpen = true;

    /// <summary>
    /// Opens the held-item description.
    /// </summary>
    private void OpenHeldItem()
        => _heldItemOpen = true;

    /// <summary>
    /// Opens all known evolution requirements.
    /// </summary>
    private void OpenEvolutions()
        => _evolutionsOpen = true;

    /// <summary>
    /// Closes the supplementary identity dialog.
    /// </summary>
    private void CloseSupplement()
        => _natureOpen = _heldItemOpen = _evolutionsOpen = false;

    /// <summary>
    /// Builds the approved stat order without attributing copied stats to the original nature.
    /// </summary>
    /// <returns>The seven visible stats in player-card display order.</returns>
    private IReadOnlyList<TrackerStatValue> GetStatValues()
    {
        NatureAdjustmentsSnapshot nature = Player?.Transformed == false ? Player.NatureAdjustments : new();
        return [new(_hpStat, FormatStat(Player?.MaximumHp)), new(_spaStat, FormatStat(Player?.SpecialAttack), nature.SpecialAttack),
            new(_spdStat, FormatStat(Player?.SpecialDefense), nature.SpecialDefense), new(_atkStat, FormatStat(Player?.Attack), nature.Attack),
            new(_defStat, FormatStat(Player?.Defense), nature.Defense), new(_speStat, FormatStat(Player?.Speed), nature.Speed),
            new(_bstStat, FormatStat(Player?.BaseStatTotal))];
    }

    /// <summary>
    /// Formats one known stat or its waiting placeholder.
    /// </summary>
    /// <param name="value">The known stat value, or null while waiting for a player.</param>
    /// <returns>The invariant stat text or unknown placeholder.</returns>
    private static string FormatStat(int? value)
        => value?.ToString(CultureInfo.InvariantCulture) ?? _unknownStat;
}
