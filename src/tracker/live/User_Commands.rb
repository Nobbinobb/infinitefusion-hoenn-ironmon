#===============================================================================
# Ironmon tracker battle-item commands and shared payload utilities
#===============================================================================

module Ironmon
  TRACKER_FIXED_HEALING = {
    :POTION => 20,
    :BERRYJUICE => 20,
    :SWEETHEART => 20,
    :SUPERPOTION => 50,
    :FRESHWATER => 50,
    :ENERGYPOWDER => 50,
    :SODAPOP => 60,
    :LEMONADE => 80,
    :MOOMOOMILK => 100,
    :ORANBERRY => 10,
    :HYPERPOTION => 200,
    :ENERGYROOT => 200
  }

  def self.begin_tracker_battle_command(
    battle, battler_index, first_action, interrupt_result,
    interruptible = true
  )
    return if battle != @tracker_battle
    @tracker_command_serial = (@tracker_command_serial || 0) + 1
    @tracker_battle_command = {
      "command_id" => @tracker_command_serial.to_s,
      "battler_index" => battler_index,
      "first_action" => first_action,
      "interrupt_result" => interrupt_result,
      "interrupt_depth" => interruptible ? 1 : 0
    }
    if experimental_doubles?
      actor = battle.battlers[battler_index]
      @tracker_battle_command["actor_id"] = doubles_member_id(actor.pokemon) if
        actor && battle.pbOwnedByPlayer?(battler_index)
    end
    @tracker_next_state_at = 0
  end

  def self.end_tracker_battle_command
    @tracker_battle_command = nil
    @tracker_next_state_at = 0
  end

  def self.tracker_item_command_identity
    command = @tracker_battle_command || {}
    return { "actor_id" => command["actor_id"], "command_id" => command["command_id"] }
  end

  def self.with_tracker_battle_item_interrupt
    return yield if !@tracker_battle_command
    @tracker_battle_command["interrupt_depth"] += 1
    return yield
  ensure
    if @tracker_battle_command
      @tracker_battle_command["interrupt_depth"] -= 1
    end
  end

  def self.without_tracker_battle_item_command
    previous = @tracker_battle_command
    @tracker_battle_command = nil
    return yield
  ensure
    @tracker_battle_command = previous
  end

  def self.request_tracker_battle_item(payload, battle_id)
    return tracker_battle_item_result(false, "No active battle is available.") if
      !@tracker_battle_id || battle_id.to_s != @tracker_battle_id.to_s
    return tracker_battle_item_result(false, "Choose an item while a battle action menu is open.") if
      !@tracker_battle_command ||
      @tracker_battle_command["interrupt_depth"] <= 0
    return tracker_battle_item_result(false, "Another tracker item is already selected.") if
      @tracker_pending_battle_item
    return tracker_battle_item_result(false, "The selected battle action has changed.") if
      payload && payload["command_id"] && payload["command_id"] != @tracker_battle_command["command_id"]
    item_id = (payload || {})["item_id"].to_s
    item = GameData::Item.try_get(item_id.to_sym)
    return tracker_battle_item_result(false, "That item is not available.") if
      !item || item.battle_use <= 0 || !$PokemonBag || $PokemonBag.pbQuantity(item.id) <= 0
    if experimental_doubles?
      command = @tracker_battle_command
      return tracker_battle_item_result(false, "The selected battle action has changed.") if
        !command["actor_id"] || payload["actor_id"] != command["actor_id"] ||
        payload["command_id"] != command["command_id"]
      if [1, 2, 3, 6, 7, 8].include?(item.battle_use)
        recipient = usable_party.find { |member| doubles_member_id(member) == payload["recipient_id"] }
        return tracker_battle_item_result(false, "The selected party member is no longer available.") if !recipient
      end
      if [4, 9].include?(item.battle_use)
        position = payload["target_position"]
        target = @tracker_enemy_battlers[position] if @tracker_enemy_battlers
        return tracker_battle_item_result(false, "The selected opponent has changed.") if
          !target || !target.pokemon || target.fainted? || tracker_enemy_id(target.pokemon) != payload["enemy_id"]
      end
    end
    move_index = (payload || {})["move_index"]
    if [2, 7].include?(item.battle_use)
      pokemon = recipient || @tracker_player_pokemon
      moves = pokemon ? pokemon.moves : []
      return tracker_battle_item_result(false, "Choose a move for that PP item.") if
        !move_index.is_a?(Integer) || move_index < 0 || move_index >= moves.length
      return tracker_battle_item_result(false, "The selected move has changed.") if
        payload["move_id"] && payload["move_id"] != moves[move_index].id.to_s
    else
      move_index = -1
    end
    target_position = (payload || {})["target_position"]
    if @tracker_battle && payload["command_id"]
      return tracker_battle_item_result(false, "That command is no longer available.") unless tracker_item_command_open?
      pokemon = recipient || @tracker_player_pokemon
      battler = @tracker_battle.battlers.find { |candidate| candidate && candidate.pokemon.equal?(pokemon) }
      advice = tracker_battle_item_advice(item, pokemon, battler)
      return tracker_battle_item_result(false, "That item would have no effect now.") if
        advice["unavailable"] || (advice["move_indices"] && !advice["move_indices"].include?(move_index))
      if advice["target_positions"]
        target_position ||= advice["target_positions"].first unless experimental_doubles?
        return tracker_battle_item_result(false, "That opponent is no longer available.") if
          !advice["target_positions"].include?(target_position)
      end
    end
    @tracker_pending_battle_item = {
      "item" => item.id,
      "move_index" => move_index,
      "target_position" => target_position
    }
    if experimental_doubles?
      ["actor_id", "recipient_id", "enemy_id"].each { |key| @tracker_pending_battle_item[key] = payload[key] }
    end
    return tracker_battle_item_result(true, "#{item.name} was selected for this turn.")
  end

  def self.tracker_battle_item_result(accepted, message)
    return { "accepted" => accepted, "message" => message }
  end

  def self.tracker_item_command_open?
    command = @tracker_battle_command
    return false unless command && command["interrupt_depth"] > 0 && !@tracker_pending_battle_item
    return false unless @tracker_battle && @tracker_battle.internalBattle
    index = command["battler_index"]
    actor = @tracker_battle.battlers[index]
    return !!(actor && !actor.fainted? && @tracker_battle.pbOwnedByPlayer?(index))
  end

  # Ask the native battle handlers without displaying messages, consuming a stack
  # or registering a choice. The same handlers run again when the action resolves.
  def self.tracker_battle_item_advice(item, pokemon, battler)
    battle = @tracker_battle
    actor = @tracker_battle_command["battler_index"]
    first = @tracker_battle_command["first_action"] || tracker_ball_replaces_choice?(battle, item, actor)
    unavailable = { "unavailable" => "no_effect" }
    if [4, 9].include?(item.battle_use)
      return { "unavailable" => "trainer" } if item.is_poke_ball? && battle.trainerBattle?
      positions = (@tracker_enemy_battlers || {}).filter_map do |position, opponent|
        next unless tracker_visible_enemy?(opponent)
        position if ItemHandlers.triggerCanUseInBattle(
          item.id, opponent.pokemon, opponent, -1, first, battle, battle.scene, false
        )
      end
      return positions.empty? ? { "unavailable" => "no_opponent" } : { "target_positions" => positions }
    end
    if [5, 10].include?(item.battle_use)
      battler = battle.battlers[actor]
      pokemon = battler.pokemon
    else
      return unavailable if !battler && [3, 8].include?(item.battle_use)
      return unavailable if !pokemon || (pokemon.hyper_mode && ![:JOYSCENT, :EXCITESCENT, :VIVIDSCENT].include?(item.id))
      return unavailable unless battle.pbCanUseItemOnPokemon?(item.id, pokemon, battler, battle.scene, false)
    end
    if [2, 7].include?(item.battle_use)
      indices = pokemon.moves.each_index.select do |index|
        ItemHandlers.triggerCanUseInBattle(item.id, pokemon, battler, index, first, battle, battle.scene, false)
      end
      return indices.empty? ? { "unavailable" => "full_pp" } : { "move_indices" => indices }
    end
    return {} if ItemHandlers.triggerCanUseInBattle(item.id, pokemon, battler, -1, first, battle, battle.scene, false)
    return { "unavailable" => "full_hp" } if tracker_item_healing(item.id, pokemon.totalhp) > 0 && pokemon.hp == pokemon.totalhp
    return unavailable
  end

  def self.tracker_ball_replaces_choice?(battle, item, actor)
    return experimental_doubles? && item.is_poke_ball? && actor == 2 &&
      battle.pbNumPositions(0, 0) == 2 && battle.pbOwnedByPlayer?(0) && battle.choices[0][0] != :None
  end

  def self.tracker_battle_item_interrupt?
    return !!(
      @tracker_battle_command && @tracker_pending_battle_item &&
      @tracker_battle_command["interrupt_depth"] > 0
    )
  end

  def self.tracker_battle_item_menu_active?
    return !!@tracker_battle_command
  end

  def self.tracker_battle_item_pending?
    return !!@tracker_pending_battle_item
  end

  def self.tracker_battle_item_interrupt_result
    return nil if !tracker_battle_item_interrupt?
    return @tracker_battle_command["interrupt_result"]
  end

  def self.consume_tracker_battle_item
    item = @tracker_pending_battle_item
    @tracker_pending_battle_item = nil
    return item
  end

  def self.tracker_item_healing(item, maximum_hp)
    return maximum_hp if [:MAXPOTION, :FULLRESTORE].include?(item)
    return maximum_hp / 4 if item == :SITRUSBERRY
    return 20 if item == :RAGECANDYBAR && !Settings::RAGE_CANDY_BAR_CURES_STATUS_PROBLEMS
    return TRACKER_FIXED_HEALING[item] || 0
  end

  def self.tracker_sprite_path(pokemon, preferred_sprite = nil)
    pif_sprite = preferred_sprite || pokemon.pif_sprite
    if !pif_sprite
      loader = BattleSpriteLoader.new
      pif_sprite = loader.get_pif_sprite_from_species(pokemon.species)
    end
    path = BattleSpriteLoader.new.check_for_local_sprite(pif_sprite)
    return path ? path.tr("\\", "/") : nil
  rescue Exception
    return nil
  end

  def self.tracker_game_version
    return Settings::GAME_VERSION_NUMBER if defined?(Settings::GAME_VERSION_NUMBER)
    return "unknown"
  end

  def self.tracker_timestamp
    return Time.now.utc.strftime("%Y-%m-%dT%H:%M:%S.%LZ")
  end
end
