using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Components.Player;

/// <summary>
/// Presents the recipient, current command and named item confirmation.
/// </summary>
public partial class BattleItemPanel
{
    private const string _trainer = "trainer";
    private const string _fullHp = "full_hp";
    private const string _fullPp = "full_pp";
    private const string _noOpponent = "no_opponent";
    private const string _arrowLeft = "ArrowLeft";
    private const string _arrowRight = "ArrowRight";
    private const string _home = "Home";
    private const string _end = "End";
    private const string _pressed = "true";
    private const string _released = "false";
    private const string _previewFormat = "--recovery:{0:0.##}%";

    /// <summary>
    /// Gets the nominal stage boost of a standard X item under the bundled generation-five rules.
    /// </summary>
    /// <param name="item">The visible inventory stack.</param>
    /// <returns>The item strength before battle modifiers, or null for other effects.</returns>
    private static int? StatBoost(BattleItemSnapshot item)
    {
        if (item.Category != BattleItemCategory.CombatStat || item.Unavailable is not null || item.Id.Length == 0)
            return null;

        bool numbered = item.Id[^1] is '2' or '3' or '6';
        string name = numbered ? item.Id[..^1] : item.Id;
        if (name is not ("XATTACK" or "XDEFENSE" or "XDEFEND" or "XSPATK" or "XSPECIAL" or "XSPDEF" or "XSPEED" or "XACCURACY"))
            return null;

        return numbered ? item.Id[^1] - '0' : 1;
    }

    /// <summary>
    /// Gets whether the selected item uses an enemy target.
    /// </summary>
    private bool IsThrow => SelectedItem is { PokeBall: true } or { RequiresOpponent: true };

    /// <summary>
    /// Gets the actor's current turn or the browsing state.
    /// </summary>
    private string TurnLabel => !InBattle ? Text["Player.Items.Field"] : !CanAct ? Text["Player.Items.Between"]
        : Text["Player.Items.Turn", MemberName(Roster?.Members.FirstOrDefault(member => member.MemberId == Roster.ActorId) ?? Player)];

    /// <summary>
    /// Gets an actionable notice, prioritizing failed requests over general hints.
    /// </summary>
    private string? Notice => _status ?? (!InBattle ? Text["Player.Items.Browse"].Value
        : !CanAct ? Text["Player.Items.Wait"].Value
        : SelectedItem?.Unavailable == _trainer ? Text["Player.Items.Trainer"].Value
        : IsThrow && Roster is not null ? Text["Player.Items.WholeTurn"].Value : null);

    /// <summary>
    /// Gets the confirmation action, unavailable reason or next required choice.
    /// </summary>
    private string ConfirmLabel
    {
        get
        {
            if (_busy)
                return Text["Player.Items.Sending"];

            if (SelectedItem is not { } item)
                return Text["Player.Items.NoItems"];

            if (!CanAct || item.Unavailable == _trainer)
                return Text["Player.Items.Unavailable"];

            if (item.Unavailable is not null)
                return Reason(item);

            if (IsThrow)
                return SelectedOpponent is { } foe ? Text["Player.Items.Throw", item.Name, foe.SpeciesName] : Text["Player.Items.SelectFoe"];

            if (item.RequiresMove && SelectedMove is null)
                return Text["Player.Items.SelectMove"];

            return Text["Player.Items.Confirm", item.Name, SelectedMove?.Name ?? MemberName(Recipient)];
        }
    }

    /// <summary>
    /// Formats a runner with disambiguation when needed.
    /// </summary>
    /// <param name="member">The owned Pokémon.</param>
    /// <returns>The displayed name.</returns>
    private string MemberName(PlayerPokemonSnapshot member)
        => Roster is null ? member.Nickname : RosterMemberLabel.Format(Roster, member, Text);

    /// <summary>
    /// Describes a native reason code without attempting to reimplement battle restrictions.
    /// </summary>
    /// <param name="item">The unavailable stack.</param>
    /// <returns>The short explanation.</returns>
    private string Reason(BattleItemSnapshot item)
    {
        return item.Unavailable switch
        {
            _fullHp => Text["Player.Items.FullHp"],
            _fullPp => Text["Player.Items.FullPp"],
            _trainer => Text["Player.Items.WildOnly"],
            _noOpponent => Text["Player.Items.NoTarget"],
            _ => Text["Player.Items.NoEffect"]
        };
    }

    /// <summary>
    /// Obtains the confirmed effective HP gain for the selected recipient only.
    /// </summary>
    /// <param name="member">The runner in the recipient list.</param>
    /// <returns>The projected increase in HP, or zero when no heal is selected.</returns>
    private int RecoveryPreview(PlayerPokemonSnapshot member)
        => CanAct && member == Recipient ? SelectedItem?.RecoveryHp ?? 0 : 0;

    /// <summary>
    /// Calculates the endpoint shown beside the current HP.
    /// </summary>
    /// <param name="member">The runner in the recipient list.</param>
    /// <returns>The projected HP, or null when the displayed value would stay unchanged.</returns>
    private int? ProjectedHp(PlayerPokemonSnapshot member)
    {
        int preview = RecoveryPreview(member);
        return preview > 0 ? member.CurrentHp + preview : null;
    }

    /// <summary>
    /// Calculates the striped portion of the recipient health bar.
    /// </summary>
    /// <param name="member">The target runner.</param>
    /// <returns>A percentage expressed as a CSS custom property.</returns>
    private string PreviewStyle(PlayerPokemonSnapshot member)
        => string.Format(CultureInfo.InvariantCulture, _previewFormat, 100d * RecoveryPreview(member) / Math.Max(1, member.MaximumHp));

    /// <summary>
    /// Formats an ARIA pressed state.
    /// </summary>
    /// <param name="selected">Whether the control is selected.</param>
    /// <returns>The explicit ARIA value.</returns>
    private static string Pressed(bool selected)
        => selected ? _pressed : _released;

    /// <summary>
    /// Moves keyboard focus and the selected category together.
    /// </summary>
    /// <param name="e">The originating key event.</param>
    /// <param name="category">The focused category.</param>
    /// <returns>A task representing the focus transfer.</returns>
    private async Task NavigateTabs(KeyboardEventArgs e, BattleItemCategory category)
    {
        int count = _categories.Length;
        int next = e.Key switch
        {
            _home => 0,
            _end => count - 1,
            _arrowLeft => ((int)category + count - 1) % count,
            _arrowRight => ((int)category + 1) % count,
            _ => -1
        };

        if (next < 0 || _busy)
            return;

        SelectCategory(_categories[next]);
        await _tabs[next].FocusAsync(preventScroll: true);
    }

    /// <summary>
    /// Gets the total item quantity in one category.
    /// </summary>
    /// <param name="category">The category to total.</param>
    /// <returns>The total carried quantity.</returns>
    private int GetItemCount(BattleItemCategory category)
        => Recipient.Healing.Items.Where(item => item.Category == category && item.Quantity > 0).Sum(item => item.Quantity);

    /// <summary>
    /// Gets the localized name for one item category.
    /// </summary>
    /// <param name="category">The category to name.</param>
    /// <returns>The localized category name.</returns>
    private string GetCategoryName(BattleItemCategory category)
    {
        return category switch
        {
            BattleItemCategory.Healing => Text["Player.Items.Healing"],
            BattleItemCategory.PpRestore => Text["Player.Items.PpRestore"],
            BattleItemCategory.Status => Text["Player.Items.Status"],
            BattleItemCategory.CombatStat => Text["Player.Items.CombatStat"],
            BattleItemCategory.Other => Text["Player.Items.Other"],
            _ => throw new ArgumentOutOfRangeException(nameof(category), category, null)
        };
    }
}
