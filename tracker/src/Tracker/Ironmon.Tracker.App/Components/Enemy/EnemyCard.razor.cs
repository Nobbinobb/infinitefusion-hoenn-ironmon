using Ironmon.Tracker.App.Components.Common.Moves;
using Ironmon.Tracker.App.Components.Player;
using Microsoft.AspNetCore.Components;
using System.Globalization;

namespace Ironmon.Tracker.App.Components.Enemy;

/// <summary>
/// Renders and coordinates the selected opposing-Pokemon tracker card.
/// </summary>
public partial class EnemyCard : IDisposable
{
    private const string _unknownHealth = "— / —";
    private const string _unknownHealthKey = "Enemy.Card.EnemyHpUnknown";
    private bool _abilitiesOpen;
    private bool _defenseOpen;
    private string? _defensePokemonId;
    private string? _dialogBattleId;

    /// <summary>
    /// Gets or initializes tracker-owned run knowledge.
    /// </summary>
    [Inject]
    private TrackerKnowledgeStore Knowledge { get; set; } = null!;

    /// <summary>
    /// Gets or sets the active opposing Pokemon.
    /// </summary>
    [Parameter]
    public IReadOnlyList<EnemyPokemonSnapshot> Enemies { get; set; } = [];

    /// <summary>
    /// Gets or sets the live team with its current battle positions.
    /// </summary>
    [Parameter]
    public PlayerRosterSnapshot? Roster { get; set; }

    /// <summary>
    /// Gets the conscious, player-owned runners currently on the field.
    /// </summary>
    private IReadOnlyList<PlayerPokemonSnapshot> ActiveMembers => Roster is null
        ? []
        : [.. PlayerRosterSelector.MembersInScreenOrder(Roster).Where(member => member.Position.HasValue && member.CurrentHp > 0)];

    /// <summary>
    /// Gets the move comparisons in field order for the current snapshot.
    /// </summary>
    private IReadOnlyList<MoveMatchupTarget> MoveTargets { get; set; } = [];

    /// <summary>
    /// Gets the lone active runner's typing or the selected player's fallback types.
    /// </summary>
    private IReadOnlyList<string>? TargetTypes => MoveTargets.Count == 1 ? MoveTargets[0].Types : PlayerTypes;

    /// <summary>
    /// Gets the lone active runner's evasion or the selected player's fallback stage.
    /// </summary>
    private int TargetEvasionStage => MoveTargets.Count == 1 ? MoveTargets[0].Evasion : PlayerEvasionStage;

    /// <summary>
    /// Gets or sets the active battle identifier.
    /// </summary>
    [Parameter]
    public string? BattleId { get; set; }

    /// <summary>
    /// Gets or sets the current save's individual gym badge flags.
    /// </summary>
    [Parameter]
    public IReadOnlyList<bool>? Badges { get; set; }

    /// <summary>
    /// Gets or sets the selected opposing Pokemon identifier.
    /// </summary>
    [Parameter]
    public string? SelectedEnemyId { get; set; }

    /// <summary>
    /// Gets or sets the callback raised when the selected opposing Pokemon changes.
    /// </summary>
    [Parameter]
    public EventCallback<string?> SelectedEnemyIdChanged { get; set; }

    /// <summary>
    /// Gets or sets visible player types used for move effectiveness.
    /// </summary>
    [Parameter]
    public IReadOnlyList<string>? PlayerTypes { get; set; }

    /// <summary>
    /// Gets or sets the player's current evasion stage.
    /// </summary>
    [Parameter]
    public int PlayerEvasionStage { get; set; }

    /// <summary>
    /// Gets or sets the connected game installation directory.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets the selected enemy or first active enemy as a fallback.
    /// </summary>
    private EnemyPokemonSnapshot? SelectedEnemy { get; set; }

    /// <summary>
    /// Gets the public whole HP percentage or the empty health reading.
    /// </summary>
    private string HealthReading => SelectedEnemy?.HpPercent is int percent ? $"{percent}%" : _unknownHealth;

    /// <summary>
    /// Gets the accessible health label, including the unknown state.
    /// </summary>
    private string HealthLabel => SelectedEnemy?.HpPercent is null ? Text[_unknownHealthKey].Value : HealthReading;

    /// <summary>
    /// Gets the native ninety-four-step bar width as a percentage when supplied.
    /// </summary>
    private double? HealthFill => SelectedEnemy?.HpSteps * 100d / 94;

    /// <summary>
    /// Removes the remembered-knowledge subscription when the card is disposed.
    /// </summary>
    public void Dispose()
        => Knowledge.Changed -= HandleKnowledgeChanged;

    /// <summary>
    /// Returns to the card when the selected individual changes.
    /// </summary>
    protected override void OnParametersSet()
    {
        SelectedEnemy = Enemies.FirstOrDefault(enemy => enemy.EnemyId == SelectedEnemyId) ?? Enemies.FirstOrDefault();
        MoveTargets = GetMoveTargets(ActiveMembers);
        string? pokemonId = SelectedEnemy?.EnemyId;
        if (_defensePokemonId != pokemonId || _dialogBattleId != BattleId)
        {
            _defenseOpen = false;
            _abilitiesOpen = false;
        }

        _defensePokemonId = pokemonId;
        _dialogBattleId = BattleId;
    }

    /// <summary>
    /// Subscribes the card to remembered-knowledge changes.
    /// </summary>
    protected override void OnInitialized()
        => Knowledge.Changed += HandleKnowledgeChanged;

    /// <summary>
    /// Opens the selected Pokemon's live defense overview.
    /// </summary>
    private void OpenDefense()
    {
        _abilitiesOpen = false;
        _defenseOpen = true;
    }

    /// <summary>
    /// Returns from the defense overview to the Pokemon card.
    /// </summary>
    private void CloseDefense()
        => _defenseOpen = false;

    /// <summary>
    /// Builds the move comparison columns when several owned runners are active.
    /// </summary>
    /// <param name="activeMembers">The conscious runners in battlefield order.</param>
    /// <returns>The field slots and visible typing used by the enemy's observed moves.</returns>
    private static IReadOnlyList<MoveMatchupTarget> GetMoveTargets(IReadOnlyList<PlayerPokemonSnapshot> activeMembers)
        => activeMembers.Count > 0
            ? [.. activeMembers.Select(member => new MoveMatchupTarget(member.Position!.Value, member.SpeciesName, member.SpritePath, member.Types) { Evasion = member.StatStages.Evasion })]
            : [];

    /// <summary>
    /// Converts the native opposing battler position to its visible slot.
    /// </summary>
    /// <param name="enemy">The opposing Pokémon.</param>
    /// <returns>The one-based number on the opponent's side.</returns>
    private static int EnemyNumber(EnemyPokemonSnapshot enemy)
        => enemy.Position / 2 + 1;

    /// <summary>
    /// Gets the visible enemy name or empty-state label.
    /// </summary>
    /// <returns>The card heading.</returns>
    private string GetName()
        => SelectedEnemy?.SpeciesName ?? Text["Enemy.Card.NoOpponent"];

    /// <summary>
    /// Gets remembered abilities for the selected enemy.
    /// </summary>
    /// <returns>The remembered abilities in display order.</returns>
    private IReadOnlyList<AbilitySnapshot> GetAbilities()
        => SelectedEnemy is null ? [] : Knowledge.GetAbilities(SelectedEnemy.SpeciesId);

    /// <summary>
    /// Gets the first remembered ability name.
    /// </summary>
    /// <returns>The ability name or placeholder.</returns>
    private string GetFirstAbilityName()
    {
        if (SelectedEnemy is null)
            return "—";

        var abilities = GetAbilities();
        return abilities.Count > 0 ? abilities[0].Name : Text["Enemy.Card.Unknown"];
    }

    /// <summary>
    /// Formats the current ordinary Poke Ball capture chance.
    /// </summary>
    /// <param name="catchChance">The percentage supplied by the game.</param>
    /// <returns>The localized percentage label.</returns>
    private static string FormatCatchChance(double catchChance)
        => $"{catchChance.ToString("0.0", CultureInfo.CurrentCulture)}%";

    /// <summary>
    /// Formats the highest level encountered for the selected enemy species and form.
    /// </summary>
    /// <returns>The highest-level label or placeholder.</returns>
    private string FormatHighestLevel()
    {
        if (SelectedEnemy is null)
            return "—";

        int highestLevel = Math.Max(SelectedEnemy.Level, Knowledge.GetHighestLevel(SelectedEnemy.SpeciesId));
        return Text["Enemy.Card.LevelValue", highestLevel];
    }

    /// <summary>
    /// Refreshes the card after remembered knowledge or annotations change.
    /// </summary>
    /// <param name="sender">The knowledge store raising the event.</param>
    /// <param name="args">The change event arguments.</param>
    private void HandleKnowledgeChanged(object? sender, EventArgs args)
        => _ = InvokeAsync(StateHasChanged);

    /// <summary>
    /// Opens descriptions of all remembered abilities for the selected species.
    /// </summary>
    private void OpenAbilities()
        => _abilitiesOpen = GetAbilities().Count > 0;

    /// <summary>
    /// Closes the selected ability information.
    /// </summary>
    private void CloseAbilities()
        => _abilitiesOpen = false;
}
