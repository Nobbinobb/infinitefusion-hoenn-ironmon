module IronmonBattleItemAdviceTests
  def self.check(condition, message)
    raise "Battle item advice: #{message}" unless condition
  end

  def self.run
    saved = [$Trainer, $PokemonGlobal, $PokemonSystem, $PokemonBag, $PokemonTemp, $game_switches, $game_variables, $game_map]
    fields = [:@tracker_battle, :@tracker_battle_id, :@tracker_player_pokemon, :@tracker_enemy_battlers,
      :@tracker_enemy_pokemon_ids, :@tracker_battle_command, :@tracker_pending_battle_item,
      :@tracker_next_state_at, :@tracker_command_serial, :@tracker_inventory_display_cache]
    saved_fields = fields.map { |field| Ironmon.instance_variable_get(field) }
    $PokemonSystem = PokemonSystem.new
    $PokemonGlobal = PokemonGlobalMetadata.new
    $PokemonTemp = PokemonTemp.new
    $PokemonBag = PokemonBag.new
    $game_switches = Game_Switches.new
    $game_variables = Game_Variables.new
    $game_map = Struct.new(:map_id).new(Ironmon::STARTER_ENCOUNTER_MAP_ID)
    $Trainer = Player.new("Item", :YOUNGSTER)
    member = Pokemon.new(:PIKACHU, 30)
    member.moves = [Pokemon::Move.new(:GROWL), Pokemon::Move.new(:TACKLE)]
    foe = Pokemon.new(:EEVEE, 30)
    $Trainer.party = [member]
    battle = PokeBattle_Battle.new(nil, [member], [foe], $Trainer, nil)
    [member, foe].each_with_index do |pokemon, index|
      battler = PokeBattle_Battler.new(battle, index)
      battler.pbInitialize(pokemon, 0)
      battle.battlers[index] = battler
      battle.choices[index] = [:None, 0, nil, -1, 0]
    end
    Ironmon.instance_variable_set(:@tracker_battle, battle)
    Ironmon.instance_variable_set(:@tracker_battle_id, "item-test")
    Ironmon.instance_variable_set(:@tracker_player_pokemon, member)
    Ironmon.instance_variable_set(:@tracker_enemy_battlers, { 1 => battle.battlers[1] })
    Ironmon.instance_variable_set(:@tracker_enemy_pokemon_ids, { 1 => Ironmon.tracker_enemy_id(foe) })
    Ironmon.instance_variable_set(:@tracker_pending_battle_item, nil)
    [:POTION, :ANTIDOTE, :POKEBALL, :ETHER, :ELIXIR, :XATTACK].each { |item| $PokemonBag.pbStoreItem(item) }
    player = battle.battlers.first
    inventory = proc { Ironmon.tracker_healing_snapshot(member.totalhp, member, player) }
    items = proc { inventory.call["items"].to_h { |item| [item["id"], item] } }
    Ironmon.begin_tracker_battle_command(battle, 0, true, 1)
    token = inventory.call["command_id"]
    check(token && inventory.call["command_open"], "command identity in Singles")
    check(items.call["POTION"]["unavailable"] == "full_hp", "full HP blocks a heal")
    check(items.call["ANTIDOTE"]["unavailable"], "no status to heal")
    check(items.call["ETHER"]["unavailable"] == "full_pp", "no move needs PP")
    check(items.call["POKEBALL"]["target_positions"] == [1], "visible wild target")
    battle.define_singleton_method(:trainerBattle?) { true }
    check(items.call["POKEBALL"]["unavailable"] == "trainer", "trainer battle blocks capture")
    player.hp -= 8
    member.moves.last.pp -= 2
    member.status = :POISON
    player.stages[:ATTACK] = 6
    current = items.call
    check(current["POTION"]["recovery_hp"] == 8, "preview caps at missing HP")
    check(current["ETHER"]["move_indices"] == [1], "only depleted original moves selectable")
    check(!current["ELIXIR"]["requires_move"] && !current["ELIXIR"]["unavailable"], "Elixir covers all moves")
    check(!current["ANTIDOTE"]["unavailable"], "status changed")
    check(current["XATTACK"]["unavailable"], "attack is already at cap")
    request = { "item_id" => "ETHER", "command_id" => token, "move_index" => 1, "move_id" => "TACKLE" }
    action = proc { |payload| Ironmon.request_tracker_battle_item(payload, "item-test")["accepted"] }
    check(!action.call(request.merge("move_id" => "GROWL")), "reject reordered move")
    check(!action.call(request.merge("move_index" => 0, "move_id" => "GROWL")), "reject full PP")
    check(action.call(request) && !action.call(request), "queue only once")
    check(!inventory.call["command_open"] && $PokemonBag.pbQuantity(:ETHER) == 1, "no client-side consumption")
    check(battle.pbItemMenu(0, true) && battle.choices[0][0] == :UseItem, "native registration")
    check($PokemonBag.pbQuantity(:ETHER) == 0 && !items.call["ETHER"], "depleted stack disappears")
    Ironmon.end_tracker_battle_command
    check(!inventory.call["command_open"], "between turns")
    Ironmon.begin_tracker_battle_command(battle, 0, true, 1)
    check(!action.call({ "command_id" => token, "item_id" => "POTION" }), "reject stale command")
  ensure
    fields.each_with_index { |field, index| Ironmon.instance_variable_set(field, saved_fields[index]) }
    $Trainer, $PokemonGlobal, $PokemonSystem, $PokemonBag, $PokemonTemp, $game_switches, $game_variables, $game_map = saved
  end
end

IronmonBattleItemAdviceTests.run
