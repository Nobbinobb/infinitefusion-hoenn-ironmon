# Exercise the native bonus-evolution callback and the species-changing field
# and battle effects with the same Pokémon objects held by the party.
module IronmonEvolutionPartyRuleTests
  def self.assert(condition, message)
    raise "Evolution party rules: #{message}" unless condition
  end

  def self.assert_nincada_obtainability
    # On G13 the seeded primary is Rhydon and the former bonus was Vibrava.
    seed = 439888492
    generator = Ironmon::NormalEvolutionGenerator.new(seed, Ironmon.evolution_catalog,
      Ironmon::BaseStatGenerator::SCHEMA_VERSION, "7c8f8b9b602bdcdb")
    rules = Ironmon::Configuration.new
    service = Ironmon::TrackerObtainabilityService.new(
      { "seed" => seed, "configuration" => rules.to_h }, true)
    service.instance_variable_set(:@configuration, rules)
    service.instance_variable_set(:@normal_generator, generator)
    service.instance_variable_get(:@resource_supply)[:POKEBALL] = 1
    service.send(:add_direct_source, :NINCADA, "Wild encounter", "Catch Nincada", {}, true)
    service.send(:close_normal_evolutions)
    service.instance_variable_set(:@fusion_mapping_complete, true)
    species = ["RHYDON:0", "VIBRAVA:0"]
    edges = ["NINCADA:0>RHYDON:0", "NINCADA:0>VIBRAVA:0"]
    lookup = service.snapshot(nil, species, edges)
    assert(lookup["obtainable_species_ids"] == [species.first], "only the primary result is obtainable from Nincada")
    assert(lookup["obtainable_evolution_edge_keys"] == [edges.first], "only the primary evolution has a graph edge")
    service.send(:add_direct_source, :VIBRAVA, "Wild encounter", "Catch Vibrava", {}, true)
    lookup = service.snapshot(nil, species, edges)
    assert(lookup["obtainable_species_ids"] == species, "an independent catch makes Vibrava obtainable")
    assert(lookup["obtainable_evolution_edge_keys"] == [edges.first], "an independent catch cannot restore the bonus edge")
  end

  def self.assert_species_forms
    meloetta = Pokemon.new(:B466H467, 25)
    relic_song = PokeBattle_Move_003.allocate
    relic_song.instance_variable_set(:@id, :RELICSONG)
    battler = PokeBattle_Battler.allocate
    battler.instance_variable_set(:@pokemon, meloetta)
    relic_song.pbEndOfMoveUsageEffect(battler, [], 1, [])
    assert(meloetta.species == :B466H467, "Relic Song preserves both Meloetta components")
    assert(!HiddenMoveHandlers.hasHandler(:RELICSONG) &&
      !HiddenMoveHandlers.triggerCanUseMove(:RELICSONG, meloetta, false) &&
      !HiddenMoveHandlers.triggerUseMove(:RELICSONG, meloetta), "field Relic Song is unavailable")
    oricorio = Pokemon.new(:ORICORIO_1, 25)
    assert(!changeOricorioForm(oricorio, 4) &&
      oricorio.species == :ORICORIO_1, "nectars and flowers cannot replace Oricorio")
    minior = Pokemon.new(:MINIOR_M, 25)
    battler.instance_variable_set(:@pokemon, minior)
    battler.instance_variable_set(:@ability_id, :SHIELDSDOWN)
    battler.instance_variable_set(:@totalhp, minior.totalhp)
    battler.checkHPRelatedFormChange(1)
    minior.ability = :SHIELDSDOWN
    minior.hp = 1
    assert(minior.species == :MINIOR_M, "Minior keeps its species at low HP in battle and in the field")
    ultra = Pokemon.new(:U_NECROZMA, 25)
    fused = Pokemon.new(:B1H470, 25)
    $Trainer.party = [ultra, fused]
    end_battle = Events.onEndBattle.instance_variable_get(:@callbacks).find do |callback|
      callback.source_location&.first.to_s.end_with?("007_Move_Effects_100-17F.rb")
    end
    end_battle.call(nil, [])
    assert($Trainer.party.map(&:species) == [:U_NECROZMA, :B1H470], "battle cleanup preserves both Ultra forms")
    fused.spriteform_head = 2
    assert(fused.spriteform_head == 2 && fused.species == :B1H470, "cosmetic variation stays available")
  end

  def self.assert_readiness
    runner = Pokemon.new(:PIKACHU, 15)
    preview = proc { |method, parameter| Ironmon.tracker_evolution_snapshot(method, parameter, runner) }
    assert(!preview.call(:Level, 16)["ready"] && preview.call(:Level, 15)["ready"], "level threshold is checked")
    assert(!preview.call(:Trade, nil).key?("ready"), "unverified methods stay neutral")
    assert(!Ironmon.tracker_evolution_snapshot(:Item, :THUNDERSTONE).key?("ready"), "lookup has no personal readiness")
    absent = preview.call(:Item, :THUNDERSTONE)
    assert(!absent["ready"] && !absent["item_in_bag"], "an absent stone cannot be used")
    $PokemonBag.pbStoreItem(:THUNDERSTONE)
    ready = preview.call(:Item, :THUNDERSTONE)
    assert(ready["ready"] && ready["item_in_bag"], "stone eligibility comes from the game bag")
    assert(preview.call(:ItemDay, :THUNDERSTONE)["ready"] == PBDayNight.isDay?, "time restriction is checked")
    runner.item = :EVERSTONE
    assert(!preview.call(:Level, 15)["ready"] && !preview.call(:Item, :THUNDERSTONE)["ready"], "Everstone overrides otherwise met requirements")
    runner.item = :THUNDERSTONE
    held = preview.call(:HoldItem, :THUNDERSTONE)
    assert(held["ready"] && !held.key?("item_in_bag"), "held items and carried stones stay distinct")
    assert(runner.hasItem?(:THUNDERSTONE) && $PokemonBag.pbQuantity(:THUNDERSTONE) == 1, "readiness spends nothing")
    assert(!Ironmon.pending_generated_evolution(runner) && !ready.key?("target_id") && !ready.key?("species_id"), "no generated target is chosen or disclosed")
    runner.item = nil
    before = Ironmon.tracker_evolutions(runner)
    runner.item = :EVERSTONE
    after = Ironmon.tracker_evolutions(runner)
    assert(before.any? { |entry| entry["ready"] } && after.none? { |entry| entry["ready"] }, "cached method definitions use fresh readiness")
  end

  def self.run
    saved = [$Trainer, $PokemonGlobal, $PokemonSystem, $PokemonBag, $PokemonTemp,
             $game_temp, $game_switches, $game_variables]
    $PokemonGlobal = PokemonGlobalMetadata.new
    $PokemonSystem = PokemonSystem.new
    $PokemonTemp = PokemonTemp.new
    $game_temp = Game_Temp.new
    $PokemonBag = PokemonBag.new
    $game_switches = Game_Switches.new
    $game_variables = Game_Variables.new
    $Trainer = Player.new("Evolution", :YOUNGSTER)
    $PokemonGlobal.ironmon_mode = true
    $PokemonBag.pbStoreItem(:POKEBALL, 2)
    [nil, Ironmon::Configuration::DOUBLES_FORMAT].each do |format|
      Ironmon.configuration = Ironmon::Configuration.new(:mixed, :mixed, :random_component, false, :mixed, format)
      nincada = Pokemon.new(:NINCADA, 25)
      members = [nincada]
      members << Pokemon.new(:EEVEE, 25) if format
      $Trainer.party = members.dup
      GameData::Evolution.get(:Shedinja).call_after_evolution(nincada, :SHEDINJA, 20, :NINJASK)
      assert($Trainer.party == members && $PokemonBag.pbQuantity(:POKEBALL) == 2, "one runner evolves without spending a ball")
    end
    assert_nincada_obtainability
    assert_species_forms
    $PokemonGlobal.ironmon_mode = false
    assert_readiness
    assert(HiddenMoveHandlers.hasHandler(:RELICSONG), "native field Relic Song remains available outside Ironmon")
    $Trainer.party.first.changeFormSpecies(:U_NECROZMA, :NECROZMA)
    assert($Trainer.party.first.species == :NECROZMA, "the native Ultra reversion still works outside Ironmon")
  ensure
    $Trainer, $PokemonGlobal, $PokemonSystem, $PokemonBag, $PokemonTemp,
      $game_temp, $game_switches, $game_variables = saved
  end
end

IronmonEvolutionPartyRuleTests.run
