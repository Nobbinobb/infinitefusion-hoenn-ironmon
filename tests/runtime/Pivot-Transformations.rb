module IronmonPivotTransformationRuntimeTests
  OUTPUT_PATH = $ironmon_pivot_transformation_test_output_path.to_s

  def self.assert(condition, message)
    raise "Pivot transformation runtime test failed: #{message}" if !condition
  end

  def self.with_reversed_species(species)
    singleton = class << Ironmon; self; end
    singleton.send(
      :alias_method, :pivot_hp_test_original_paired_species,
      :paired_custom_fusion_species
    )
    singleton.send(:define_method, :paired_custom_fusion_species) do |_source|
      species
    end
    return yield
  ensure
    if singleton &&
       singleton.method_defined?(:pivot_hp_test_original_paired_species)
      singleton.send(
        :alias_method, :paired_custom_fusion_species,
        :pivot_hp_test_original_paired_species
      )
      singleton.send(:remove_method, :pivot_hp_test_original_paired_species)
    end
  end

  def self.caught_fusion_candidate
    candidate = Pokemon.new(:BLISSEY, 50)
    candidate.define_singleton_method(:isFusion?) { true }
    Ironmon.mark_caught_fusion(candidate)
    return candidate
  end

  def self.test_native_transformation_menus
    saved_global, saved_bag = $PokemonGlobal, $PokemonBag
    $PokemonGlobal = PokemonGlobalMetadata.new
    $PokemonBag = PokemonBag.new
    $PokemonBag.pbStoreItem(:DNASPLICERS)
    $PokemonBag.pbStoreItem(:DNAREVERSER)
    pokemon = Pokemon.new(:B1H4, 10)
    Ironmon.mark_player_created_fusion(pokemon)
    scene = Object.new
    scene.define_singleton_method(:pbDisplay) { |_message| }
    party = PokemonPartyScreen.new(scene, [pokemon])
    pc = PokemonStorageScreen.allocate
    pc.define_singleton_method(:pbDisplay) { |_message| }

    $PokemonGlobal.ironmon_mode = true
    assert(!party.send(:playerHasFusionItems), "the party hides native fusion commands in Ironmon")
    assert(!party.unfuseFromParty(pokemon, 0) && !party.fuseFromParty(pokemon, 0), "party item actions are blocked")
    assert(!pc.pbFuseFromPC([-1, 0], nil) && !pc.pbUnfuseFromPC([-1, 0]) && !pc.reverseFromPC([-1, 0]), "PC item actions are blocked")
    assert(!ItemHandlers.triggerUseOnPokemon(:DNASPLICERS, pokemon, scene) &&
      !ItemHandlers.triggerUseOnPokemon(:DNAREVERSER, pokemon, scene), "Bag item actions are blocked")
    assert(pokemon.species == :B1H4 && $PokemonBag.pbQuantity(:DNASPLICERS) == 1 &&
      $PokemonBag.pbQuantity(:DNAREVERSER) == 1, "blocked transformations preserve the Pokemon and items")

    $PokemonGlobal.ironmon_mode = false
    party.define_singleton_method(:pbMessage) { |*_args| 0 }
    assert(party.send(:playerHasFusionItems) && party.send(:selectSplicer) == :DNASPLICERS,
      "ordinary parties still offer their splicers")
  ensure
    $PokemonGlobal, $PokemonBag = saved_global, saved_bag
  end

  def self.test_reversal_preserves_remaining_hp_percentage
    candidate = caught_fusion_candidate
    candidate.hp = (candidate.totalhp * 0.37).round
    previous_hp = candidate.hp
    previous_total_hp = candidate.totalhp

    result = with_reversed_species(:DIGLETT) do
      Ironmon.build_reversed_caught_result(candidate)
    end
    expected_hp = (previous_hp.to_f * result.totalhp / previous_total_hp).round
    expected_hp = 1 if expected_hp < 1

    assert(result.totalhp < previous_total_hp,
           "the reversal fixture lowers maximum HP")
    assert(result.hp == expected_hp,
           "reversal preserves the caught Pokemon's remaining HP percentage")
  end

  def self.test_reversal_cannot_faint_a_living_catch
    candidate = caught_fusion_candidate
    candidate.hp = 1

    result = with_reversed_species(:DIGLETT) do
      Ironmon.build_reversed_caught_result(candidate)
    end

    assert(result.hp == 1,
           "a living one-HP catch remains at least one HP after reversal")
    assert(result.able?, "reversal cannot faint a living caught Pokemon")
  end

  def self.test_unfusion_spends_the_runner_action
    candidate = Pokemon.new(:B1H4, 20)
    candidate.original_body = Pokemon.new(:BULBASAUR, 20)
    retained = Ironmon.prepare_caught_unfusion_result(candidate, { :role => :body, :species_id => 1 })
    incoming = Pokemon.new(:PIDGEY, 10)
    assert(Ironmon.pivot_actions(retained, incoming) == [:swap], "unfusion removes the later Fuse choice")
    retained = Marshal.load(Marshal.dump(retained))
    retained.species = :IVYSAUR
    assert(Ironmon.pivot_actions(retained, incoming) == [:swap], "loading and evolving keep the action spent")
    begin
      Ironmon.build_blind_fusion_result(retained, incoming)
      raise "A spent fusion body reached the result builder"
    rescue Ironmon::PivotTransactionError
    end
    fresh = Pokemon.new(retained.species, retained.level)
    assert(Ironmon.pivot_actions(fresh, incoming).include?(:fuse), "a fresh copy of the same species can fuse")
  end

  def self.test_fusion_preparation_and_commit
    saved = [$Trainer, $PokemonGlobal, $PokemonSystem, $PokemonBag]
    $Trainer = Player.new("Pivot", :YOUNGSTER)
    $PokemonGlobal = PokemonGlobalMetadata.new
    $PokemonSystem = PokemonSystem.new
    $PokemonSystem.no_reviving = true
    $PokemonBag = PokemonBag.new
    original_mapper = Ironmon.method(:player_fusion_mapper)
    mapper = Object.new
    mapper.define_singleton_method(:species) { |_body, _head| :B50H50 }
    mapper.define_singleton_method(:discover) { |_body, _head, _result| true }
    Ironmon.define_singleton_method(:player_fusion_mapper) { mapper }

    body = Pokemon.new(:BLISSEY, 50)
    head = Pokemon.new(:PIKACHU, 50)
    $Trainer.party = [body]
    head.add_learned_move(:JUDGMENT)
    body_history = body.learned_moves.dup
    body_ability = [body.ability_id, body.ability_index]
    [[true, false], [false, true], [true, true], [false, false]].each do |body_shiny, head_shiny|
      body.shiny = body_shiny
      head.shiny = head_shiny
      body.hp = 1
      fusion = Ironmon.build_blind_fusion_result(body, head)
      assert(fusion.totalhp < body.totalhp && fusion.hp == 1, "a smaller fusion keeps a living runner at one HP")
      assert(fusion.shiny? == (body_shiny || head_shiny) && fusion.bodyShiny? == body_shiny &&
        fusion.headShiny? == head_shiny, "shininess follows either or both materials and preserves their sides")
    end

    body.hp = (body.totalhp * 0.37).round
    id = Ironmon.reserve_acquisition_id
    state = Ironmon.pivot_state
    state.begin_pivot(id, { :candidate => head, :current_personal_id => body.personalID })
    result = Ironmon.build_pivot_result(:fuse, body, head, false, id)
    assert(result.hp == (body.hp.to_f * result.totalhp / body.totalhp).round, "fusion carries the runner's HP percentage")
    assert(!body_history.include?(:JUDGMENT) && result.learned_moves.include?(:JUDGMENT), "the staged fusion inherits the head's move history")
    state.define_singleton_method(:complete_pivot) { |_id| raise "interrupted fusion" }
    begin
      Ironmon.commit_pending_result(id, result, :fuse)
      raise "an interrupted fusion was committed"
    rescue Ironmon::PivotTransactionError => error
      raise unless error.message == "interrupted fusion"
    ensure
      state.singleton_class.remove_method(:complete_pivot)
    end
    assert(state.pending? && $Trainer.party.first.equal?(body) && body.learned_moves == body_history &&
      [body.ability_id, body.ability_index] == body_ability && !$Trainer.pokedex.seen?(result.species) &&
      !$Trainer.pokedex.owned?(result.species), "an interrupted fusion grants nothing to the original runner or Pokedex")
    Ironmon.commit_pending_result(id, result, :fuse)
    assert($Trainer.party.first.equal?(result) && $Trainer.pokedex.seen?(result.species) &&
      $Trainer.pokedex.owned?(result.species), "a completed fusion registers the actual retained species")
  ensure
    Ironmon.define_singleton_method(:player_fusion_mapper, original_mapper) if original_mapper
    $Trainer, $PokemonGlobal, $PokemonSystem, $PokemonBag = saved
  end

  def self.run
    test_native_transformation_menus
    test_reversal_preserves_remaining_hp_percentage
    test_reversal_cannot_faint_a_living_catch
    test_unfusion_spends_the_runner_action
    test_fusion_preparation_and_commit
    File.binwrite(OUTPUT_PATH, "pivot transformation runtime tests passed\n")
  rescue Exception => exception
    File.binwrite(
      OUTPUT_PATH,
      "#{exception.class}: #{exception.message}\n#{exception.backtrace.join("\n")}\n"
    )
    raise
  end
end

IronmonPivotTransformationRuntimeTests.run
