using Microsoft.AspNetCore.Components;
using System.Globalization;

namespace Ironmon.Tracker.App.Components.Enemy;

/// <summary>
/// Shows trainer party conditions or wild catch chances in the opposing card's footer.
/// </summary>
public partial class EnemyBattleFooter
{
    private const int PartyCapacity = 6;
    private const string HealthyKey = "Enemy.Party.Healthy";
    private const string DamagedKey = "Enemy.Party.Damaged";
    private const string DefeatedKey = "Enemy.Party.Defeated";
    private const string EmptyKey = "Enemy.Party.Empty";
    private const string PercentFormat = "0.#'%'";
    private const string UnknownChance = "—";

    /// <summary>
    /// Gets or sets the visible party indicators in native trainer order, if supplied.
    /// </summary>
    [Parameter]
    public IReadOnlyList<IReadOnlyList<TrainerPartyCondition>>? TrainerParties { get; set; }

    /// <summary>
    /// Gets or sets the active opposing Pokémon in screen order.
    /// </summary>
    [Parameter]
    public IReadOnlyList<EnemyPokemonSnapshot> Enemies { get; set; } = [];

    /// <summary>
    /// Gets or sets the selected wild Pokémon's battle identifier.
    /// </summary>
    [Parameter]
    public string? SelectedEnemyId { get; set; }

    /// <summary>
    /// Gets or sets the game directory for the Poké Ball sprite.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Maps a visible party condition to its localized tooltip key.
    /// </summary>
    /// <param name="condition">The occupied slot's condition, or null for an unused slot.</param>
    /// <returns>The resource key for this slot.</returns>
    private static string GetConditionKey(TrainerPartyCondition? condition)
    {
        return condition switch
        {
            TrainerPartyCondition.Healthy => HealthyKey,
            TrainerPartyCondition.Damaged => DamagedKey,
            TrainerPartyCondition.Defeated => DefeatedKey,
            _ => EmptyKey
        };
    }

    /// <summary>
    /// Formats the ordinary Poké Ball capture chance.
    /// </summary>
    /// <param name="chance">The percentage supplied by the game, if available.</param>
    /// <returns>The localized percentage with up to one decimal place, or a placeholder.</returns>
    private static string FormatCatchChance(double? chance)
        => chance?.ToString(PercentFormat, CultureInfo.CurrentCulture) ?? UnknownChance;
}
