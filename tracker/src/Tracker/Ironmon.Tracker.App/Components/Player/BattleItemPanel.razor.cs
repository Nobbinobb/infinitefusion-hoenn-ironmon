using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Components.Player;

/// <summary>
/// Displays categorized battle items and sends battle-action selections to the game.
/// </summary>
public partial class BattleItemPanel
{
    private static readonly BattleItemCategory[] _categories = Enum.GetValues<BattleItemCategory>();
    private readonly ElementReference[] _tabs = new ElementReference[_categories.Length];
    private BattleItemCategory _category;
    private string? _recipientKey;
    private string? _itemId;
    private (int Index, string Id)? _move;
    private (int Position, string Id)? _foe;
    private (string? Battle, string? Actor, string? Command, bool Open) _window;
    private (string Stack, string? Target, int? Slot)? _firstClick;
    private bool _busy;
    private string? _status;

    /// <summary>
    /// Gets or initializes the connected-game request client.
    /// </summary>
    [Inject]
    private TrackerRequestClient Requests { get; set; } = null!;

    /// <summary>
    /// Gets or sets the displayed runner who initially receives items.
    /// </summary>
    [Parameter, EditorRequired]
    public PlayerPokemonSnapshot Player { get; set; } = null!;

    /// <summary>
    /// Gets or sets the active Pokemon's moves for PP-item targeting.
    /// </summary>
    [Parameter]
    public IReadOnlyList<PlayerMoveSnapshot> Moves { get; set; } = [];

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
    /// Gets or sets the selected opposing battler position.
    /// </summary>
    [Parameter]
    public int? TargetPosition { get; set; }

    /// <summary>
    /// Gets the current Doubles command window.
    /// </summary>
    [Parameter]
    public PlayerRosterSnapshot? Roster { get; set; }

    /// <summary>
    /// Gets or sets the installation directory for item and Pokémon artwork.
    /// </summary>
    [Parameter]
    public string? GameRoot { get; set; }

    /// <summary>
    /// Gets the visible opponents available for targeted item use.
    /// </summary>
    [Parameter]
    public IReadOnlyList<EnemyPokemonSnapshot> Enemies { get; set; } = [];

    /// <summary>
    /// Gets or sets the callback raised when the panel should close.
    /// </summary>
    [Parameter]
    public EventCallback Closed { get; set; }

    /// <summary>
    /// Gets the available recipients in battle screen order.
    /// </summary>
    private IEnumerable<PlayerPokemonSnapshot> Members
        => Roster is { Members.Count: > 0 } ? PlayerRosterSelector.MembersInScreenOrder(Roster) : [Player];

    /// <summary>
    /// Gets the user-selected recipient independently of the acting runner.
    /// </summary>
    internal PlayerPokemonSnapshot Recipient => Members.FirstOrDefault(member => MemberKey(member) == _recipientKey) ?? Player;

    /// <summary>
    /// Gets the original party moves whose PP the game can restore.
    /// </summary>
    internal IReadOnlyList<PlayerMoveSnapshot> PartyMoves
        => Recipient == Player ? Moves : Recipient.StoredMoves.Count > 0 ? Recipient.StoredMoves : Recipient.Moves;

    /// <summary>
    /// Gets the carried stacks in the current category with the selected member's advice.
    /// </summary>
    private IEnumerable<BattleItemSnapshot> Items => Recipient.Healing.Items.Where(item => item.Quantity > 0 && item.Category == _category);

    /// <summary>
    /// Gets the selected stack from the newest snapshot.
    /// </summary>
    internal BattleItemSnapshot? SelectedItem => Items.FirstOrDefault(item => item.Id == _itemId);

    /// <summary>
    /// Gets the current action token for Singles or Doubles.
    /// </summary>
    private string? CommandId => Roster?.CommandId ?? Recipient.Healing.CommandId;

    /// <summary>
    /// Gets whether the active command is interruptible and matches the supplied inventory.
    /// </summary>
    private bool CanAct => InBattle && BattleId is not null && Recipient.Healing.CommandOpen != false
        && (Roster is null || Roster.ActorId is not null && Roster.CommandId is not null)
        && (Recipient.Healing.CommandOpen is null || CommandId is not null && Recipient.Healing.CommandId == CommandId);

    /// <summary>
    /// Gets the current PP target if the move has retained its identity, position and eligibility.
    /// </summary>
    private PlayerMoveSnapshot? SelectedMove
        => _move is { } target && SelectedItem is { RequiresMove: true } item
            && PartyMoves.ElementAtOrDefault(target.Index) is { } move && target.Id == move.Id && CanRestore(item, target.Index, move) ? move : null;

    /// <summary>
    /// Gets the current opponent only if both its position and identity still match.
    /// </summary>
    private EnemyPokemonSnapshot? SelectedOpponent
    {
        get
        {
            if (SelectedItem is not { } item || !IsThrow)
                return null;

            IEnumerable<EnemyPokemonSnapshot> eligible = Enemies.Where(foe => CanTarget(item, foe));
            return item.RequiresOpponent
                ? eligible.FirstOrDefault(foe => (foe.Position, foe.EnemyId) == _foe)
                : eligible.FirstOrDefault(foe => foe.Position == TargetPosition) ?? eligible.FirstOrDefault();
        }
    }

    /// <summary>
    /// Changes the recipient while retaining the acting runner and stack.
    /// </summary>
    /// <param name="key">The member identifier from the selection control.</param>
    internal void SelectRecipient(string? key)
    {
        if (_busy || key == _recipientKey)
            return;

        _recipientKey = key;
        _status = null;
        ResetTargets();
    }

    /// <summary>
    /// Changes the current category without registering an action.
    /// </summary>
    /// <param name="category">The selected item group.</param>
    internal void SelectCategory(BattleItemCategory category)
    {
        if (_busy)
            return;

        _category = category;
        _status = null;
        ChooseDefault();
    }

    /// <summary>
    /// Selects one stack and handles the same-row double-click shortcut.
    /// </summary>
    /// <param name="item">The clicked stack.</param>
    /// <param name="e">The browser click sequence.</param>
    /// <returns>A task representing selection or optional submission.</returns>
    internal Task PickItem(BattleItemSnapshot item, MouseEventArgs e)
    {
        if (_busy)
            return Task.CompletedTask;

        if (_itemId != item.Id)
            ResetTargets();

        _itemId = item.Id;
        return RegisterClick(e, item.Id, null, null);
    }

    /// <summary>
    /// Chooses a persistent party move.
    /// </summary>
    /// <param name="index">Its zero-based slot.</param>
    /// <param name="move">The selected original move.</param>
    /// <param name="e">The browser click sequence.</param>
    /// <returns>A task representing selection or optional submission.</returns>
    internal Task PickMove(int index, PlayerMoveSnapshot move, MouseEventArgs e)
    {
        if (_busy || SelectedItem is not { RequiresMove: true } item || !CanRestore(item, index, move))
            return Task.CompletedTask;

        _move = (index, move.Id);
        return RegisterClick(e, item.Id, move.Id, index);
    }

    /// <summary>
    /// Chooses one visible opponent for a targeted action.
    /// </summary>
    /// <param name="foe">The selected opponent.</param>
    /// <param name="e">The browser click sequence.</param>
    /// <returns>A task representing selection or optional submission.</returns>
    internal Task PickOpponent(EnemyPokemonSnapshot foe, MouseEventArgs e)
    {
        if (_busy || SelectedItem is not { RequiresOpponent: true } item || !CanTarget(item, foe))
            return Task.CompletedTask;

        _foe = (foe.Position, foe.EnemyId);
        return RegisterClick(e, item.Id, foe.EnemyId, foe.Position);
    }

    /// <summary>
    /// Builds an action from live game data only when every required choice is complete.
    /// </summary>
    /// <returns>The request, or null if any command, stack or target is unavailable.</returns>
    internal BattleItemUseRequestPayload? BuildRequest()
    {
        if (_busy || !CanAct || SelectedItem is not { Unavailable: null } item || item.RequiresMove && SelectedMove is null || IsThrow && SelectedOpponent is null)
            return null;

        return new BattleItemUseRequestPayload
        {
            ItemId = item.Id,
            MoveIndex = item.RequiresMove ? _move?.Index : null,
            MoveId = SelectedMove?.Id,
            TargetPosition = SelectedOpponent?.Position ?? TargetPosition,
            RecipientId = Recipient.MemberId,
            ActorId = Roster?.ActorId,
            CommandId = CommandId,
            EnemyId = SelectedOpponent?.EnemyId
        };
    }

    /// <summary>
    /// Queues a native game action once and preserves the preview on rejection.
    /// </summary>
    /// <returns>A task representing request delivery and optional dismissal.</returns>
    internal async Task UseItem()
    {
        if (BuildRequest() is not { } request)
            return;

        _busy = true;
        _status = null;
        _firstClick = null;
        try
        {
            BattleItemUseResponsePayload response = await Requests.UseBattleItemAsync(request, BattleId!);
            if (response.Accepted)
            {
                await Close();
                return;
            }

            _status = response.Message;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or TrackerProtocolException or TimeoutException or OperationCanceledException)
        {
            _status = Text["Player.Items.RequestFailed"];
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>
    /// Keeps selections by identity across live snapshots and invalidates incomplete double-clicks.
    /// </summary>
    protected override void OnParametersSet()
    {
        if (_recipientKey is null || !Members.Any(member => MemberKey(member) == _recipientKey))
            SelectRecipient(MemberKey(Player));

        var window = (BattleId, Roster?.ActorId, CommandId, CanAct);
        if (_window != window || SelectedItem is null)
        {
            _window = window;
            ResetTargets();
        }

        if (SelectedItem is null)
            ChooseDefault();

        if (SelectedMove is null)
            _move = null;
        if (SelectedOpponent is null)
            _foe = null;
    }

    /// <summary>
    /// Closes the dialog without changing the bag or action.
    /// </summary>
    /// <returns>A task representing dismissal.</returns>
    private Task Close()
        => Closed.InvokeAsync();

    /// <summary>
    /// Identifies a runner even when Singles has no roster labels.
    /// </summary>
    /// <param name="member">The owned Pokémon.</param>
    /// <returns>The stable roster or Pokémon identity.</returns>
    private static string MemberKey(PlayerPokemonSnapshot member)
        => member.MemberId ?? member.PokemonId;

    /// <summary>
    /// Selects the first useful stack for preview, falling back to the first carried stack.
    /// </summary>
    private void ChooseDefault()
    {
        _itemId = (Items.FirstOrDefault(item => item.Unavailable is null) ?? Items.FirstOrDefault())?.Id;
        ResetTargets();
    }

    /// <summary>
    /// Clears choices dependent on the previous stack, recipient or action window.
    /// </summary>
    private void ResetTargets()
    {
        _move = null;
        _foe = null;
        _firstClick = null;
    }

    /// <summary>
    /// Checks effective PP targets against the current game advice.
    /// </summary>
    /// <param name="item">The selected PP stack.</param>
    /// <param name="index">The zero-based move slot.</param>
    /// <param name="move">The stored move.</param>
    /// <returns>Whether this move can receive PP.</returns>
    private static bool CanRestore(BattleItemSnapshot item, int index, PlayerMoveSnapshot move)
        => item.Unavailable is null && move.CurrentPp < move.TotalPp && item.MoveIndices?.Contains(index) != false;

    /// <summary>
    /// Checks the native target list without inferring hidden enemy information.
    /// </summary>
    /// <param name="item">The selected stack.</param>
    /// <param name="foe">The visible enemy.</param>
    /// <returns>Whether the game permits this position.</returns>
    private static bool CanTarget(BattleItemSnapshot item, EnemyPokemonSnapshot foe)
        => item.Unavailable is null && item.TargetPositions?.Contains(foe.Position) != false;

    /// <summary>
    /// Uses the browser's click count and row identity to reject adjacent or repeated clicks.
    /// </summary>
    /// <param name="e">The click sequence.</param>
    /// <param name="item">The current stack identity.</param>
    /// <param name="target">The optional move or opponent identity.</param>
    /// <param name="slot">The optional move or battle slot.</param>
    /// <returns>A task representing any required submission.</returns>
    private Task RegisterClick(MouseEventArgs e, string item, string? target, int? slot)
    {
        _status = null;
        var row = (item, target, slot);
        bool submit = e.Button == 0 && e.Detail == 2 && _firstClick == row;
        _firstClick = e.Button == 0 && e.Detail == 1 ? row : null;
        return submit ? UseItem() : Task.CompletedTask;
    }
}
