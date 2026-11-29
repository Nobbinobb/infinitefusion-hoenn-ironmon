module IronmonAreaEncounterBattleSetsTests
  def self.run(recipe)
    species = GameData::Species.get(:BULBASAUR)
    learned = Ironmon.generated_level_up_moves_for(species)
    threshold = (2..30).find do |level|
      learned.any? { |at, _| at > level && at <= Ironmon.scaled_level(level) }
    end
    raise "The level fixture does not cross a learned move" unless threshold
    source = { "minimum_level" => threshold, "maximum_level" => threshold, "encounter_type" => "Land" }
    row = { "species_id" => "BULBASAUR:0", "entry_id" => "slot", "details_revealed" => true }
    normal_recipe = recipe.merge("overworld_encounters" => false)
    visible_recipe = recipe.merge("overworld_encounters" => true)
    resets = []
    trace = TracePoint.new(:call) do |event|
      resets << [event.self, event.self.level] if event.method_id == :reset_moves && event.defined_class == Pokemon
    end
    wild = trace.enable { pbGenerateWildPokemon(:BULBASAUR, threshold) }
    raise "Wild level was not scaled" unless wild.level == Ironmon.scaled_level(threshold)
    raise "Wild moves must be set once at battle level" unless resets.select { |pokemon, _| pokemon.equal?(wild) }.map(&:last) == [wild.level]
    native = Pokemon.new(wild.species, wild.level)
    raise "Wild moves differ from its battle-level learnset" unless wild.moves.map(&:id) == native.moves.map(&:id)
    wild.moves.first.pp -= 1
    [normal_recipe, visible_recipe].each_with_index do |mode, i|
      if i == 1
        wild = Marshal.load(Marshal.dump(wild))
        before = wild.moves.dup
        Events.onWildPokemonCreate.trigger(nil, wild)
        raise "Overworld battle entry replaced the saved moves or PP" unless before.zip(wild.moves).all? { |a, b| a.equal?(b) } &&
          wild.moves.first.pp == native.moves.first.pp - 1
      end
      preview = Ironmon.tracker_area_encounter_battle_details([row], { "slot" => [source] }, mode, true, true)
      set = preview.fetch("encounter_battle_sets").fetch("slot").fetch("wild")
      check_starting_sets(set, [[wild.level, wild.moves.map { |m| m.id.to_s }]])
      slots = Ironmon.ability_generator.slots_for(species)
      abilities = (slots[:normal] + slots[:hidden]).compact.uniq.map(&:to_s)
      raise "Archived abilities differ from generated slots" unless set.fetch("abilities").map { |a| a["id"] } == abilities
      [[], abilities.first(1), abilities].each do |seen|
        live = Ironmon.tracker_area_encounter_battle_details([row], { "slot" => [source] }, mode, false, false, { row["species_id"] => seen })
        restricted = live.fetch("encounter_battle_sets").fetch("slot").fetch("wild")
        raise "Unobserved ability leaked or slot count changed" unless restricted.fetch("abilities").map { |a| a["id"] } == seen &&
          restricted.fetch("unrevealed_ability_count") == abilities.size - seen.size &&
          restricted.fetch("hidden_ability_ids") == (set.fetch("hidden_ability_ids") & seen)
      end
    end
    catch_level = Ironmon.scaled_level(threshold)
    partner = Pokemon.new(:EEVEE, catch_level)
    partner_levels = Ironmon.tracker_area_encounter_battle_levels(row, [source])
    preview = Ironmon.tracker_area_encounter_battle_set("EEVEE:0", partner_levels, recipe, Ironmon.ability_generator, true)
    check_starting_sets(preview, [[partner.level, partner.moves.map { |m| m.id.to_s }]])
    raise "Catch partner exposes a hidden slot" unless preview.fetch("hidden_ability_ids").empty? && preview.fetch("abilities").map { |a| a["id"] } == Ironmon.ability_generator.slots_for(partner.species_data)[:normal].compact.uniq.map(&:to_s)
    first = { "metadata" => source.merge("map_id" => 5, "version" => 0, "slot" => 1) }
    second = { "metadata" => first["metadata"].merge("slot" => 2, "minimum_level" => threshold + 2, "maximum_level" => threshold + 2) }
    descriptor = { "first" => first, "second" => second, "origin" => "overworld_same" }
    metadata = Ironmon.tracker_area_encounter_fusion_metadata(descriptor, {})
    pre_scale = (Ironmon.scaled_level(threshold) + Ironmon.scaled_level(threshold + 2)) / 2
    fusion = Pokemon.new(:B1H4, pre_scale)
    Events.onWildPokemonCreate.trigger(nil, fusion)
    levels = Ironmon.tracker_area_encounter_battle_levels(metadata, [first["metadata"], second["metadata"]])
    set = Ironmon.tracker_area_encounter_battle_set("B1H4:0", levels, recipe, Ironmon.ability_generator, false)
    raise "Overworld fusion level differs from battle" unless metadata["minimum_level"] == fusion.level && levels == [fusion.level]
    raise "Overworld fusion did not receive its final-level moves" unless fusion.moves.map(&:id) == Pokemon.new(fusion.species, fusion.level).moves.map(&:id)
    check_starting_sets(set, [[fusion.level, fusion.moves.map { |m| m.id.to_s }]])
    check_level_range(row, source, recipe)
    archive = Ironmon::AbilityGenerator.new(recipe["seed"] + 54321, Ironmon.allowed_ability_pool, Ironmon.ability_pool_fingerprint)
    archive.define_singleton_method(:slots_for) do |_component|
      { :normal => [:RKSSYSTEM], :hidden => [] }
    end
    replacement = archive.fusion_fallback(fusion.species_data.id.to_s, :normal, 0)
    raise "Archive fusion ability replacement used the active run seed" unless archive.fusion_slots_for(fusion.species_data)[:normal].first == replacement
    check_retained_catch_partner(recipe)
  end

  def self.check_retained_catch_partner(recipe)
    original_global, original_trainer = $PokemonGlobal, $Trainer
    original_cache = Ironmon.tracker_lookup_cache
    $PokemonGlobal = Marshal.load(Marshal.dump(original_global))
    $Trainer = Player.new("Catch test", original_trainer.trainer_type)
    $PokemonGlobal.ironmon_run_id = "catch-partner-lookup"
    $PokemonGlobal.ironmon_configuration = Ironmon::Configuration.new(
      :normal_only, :normal_only, :random_component, false, :normal_only, Ironmon::Configuration::DOUBLES_FORMAT
    )
    Ironmon.reset_pivot_state
    recipe = recipe.merge("configuration" => Ironmon.configuration_snapshot, "run_id" => $PokemonGlobal.ironmon_run_id)
    anchor = Ironmon.combat_partner_species(:CHINGLING)
    caught = pbGenerateWildPokemon(anchor, 3)
    row = { "entry_id" => "catch", "species_id" => "#{anchor}:0", "details_revealed" => true }
    sources = { "catch" => [{ "minimum_level" => 3, "maximum_level" => 3 }] }
    details = lambda do |archived|
      Ironmon.tracker_area_encounter_battle_details([row], sources, recipe.merge("active_run" => !archived), archived, archived)
    end
    raise "Discovering a wild species disclosed its partner" if details.call(false).fetch("encounter_battle_sets").fetch("catch").key?("partner")
    raise "Could not retain the wild catch" unless Ironmon.intercept_acquisition(caught, :wild_catch, proc { [:take, nil] }) == true
    retained, companion = Ironmon.usable_party
    moves = companion.moves.map { |move| move.id.to_s }
    raise "Wrong catch partner or battle level" unless retained.personalID == caught.personalID && retained.level == 4 &&
      companion.species == :CHINGLING && companion.level == retained.level
    raise "Catch partner requires its own four final-level moves" unless moves.size == 4 &&
      moves == Pokemon.new(:CHINGLING, 4).moves.map { |m| m.id.to_s } && moves != Pokemon.new(:CHINGLING, 3).moves.map { |m| m.id.to_s }
    [false, true].each do |archived|
      if archived
        $PokemonGlobal.ironmon_seed += 1
        $PokemonGlobal.ironmon_run_id = "other-catch-run"
        Ironmon.instance_variable_set(:@tracker_lookup_cache, {})
      end
      page = details.call(archived)
      raise "Lookup shows the wrong catch partner" unless page.fetch("catch_partners").fetch(row["species_id"])["species_id"] == "CHINGLING:0"
      check_starting_sets(page.fetch("encounter_battle_sets").fetch("catch").fetch("partner"), [[companion.level, moves]])
    end
  ensure
    $PokemonGlobal, $Trainer = original_global, original_trainer
    Ironmon.instance_variable_set(:@tracker_lookup_cache, original_cache)
  end

  def self.check_starting_sets(set, expected)
    groups = set.fetch("move_sets")
    actual = groups.flat_map { |g| g.fetch("levels").map { |l| [l, g.fetch("move_ids")] } }
    raise "Preview differs from the actual level and move slots" unless actual.sort == expected.uniq.sort
    ids = groups.map { |g| g.fetch("move_ids") }
    raise "Duplicate moveset or more than four moves" unless ids.uniq == ids && ids.all? { |list| list.size <= Pokemon::MAX_MOVES }
    definitions = set.fetch("moves").map { |m| m.fetch("id") }
    raise "Move definitions do not match encounter slots" unless ids.flatten.uniq.sort == definitions.sort
  end

  def self.check_level_range(row, source, recipe)
    range = 2..20
    source = source.merge("minimum_level" => range.first, "maximum_level" => range.last)
    expected, partners = [], []
    range.each do |level|
      wild = pbGenerateWildPokemon(:BULBASAUR, level)
      at_battle_level = Pokemon.new(wild.species, wild.level).moves.map { |m| m.id.to_s }
      raise "Standard encounter initialized moves at the wrong level" unless wild.moves.map { |m| m.id.to_s } == at_battle_level
      Events.onWildPokemonCreate.trigger(nil, wild)
      raise "Overworld encounter initialized moves at the wrong level" unless wild.moves.map { |m| m.id.to_s } == at_battle_level
      expected << [wild.level, at_battle_level]
      partner = Pokemon.new(:EEVEE, wild.level)
      partners << [partner.level, partner.moves.map { |m| m.id.to_s }]
    end
    raise "Fixture must replace a fourth move across levels" unless expected.flat_map(&:last).uniq.size > Pokemon::MAX_MOVES
    [false, true, nil].each do |mode|
      preview = Ironmon.tracker_area_encounter_battle_details(
        [row], { row.fetch("entry_id") => [source] }, recipe.merge("overworld_encounters" => mode), true, true
      )
      check_starting_sets(preview.fetch("encounter_battle_sets").fetch(row.fetch("entry_id")).fetch("wild"), expected)
    end
    levels = Ironmon.tracker_area_encounter_battle_levels(row, [source])
    check_starting_sets(Ironmon.tracker_area_encounter_battle_set("EEVEE:0", levels, recipe, Ironmon.ability_generator, true), partners)
    capped = source.merge("minimum_level" => 66, "maximum_level" => 69)
    levels = Ironmon.tracker_area_encounter_battle_levels(row, [capped])
    capped_set = Ironmon.tracker_area_encounter_moves([[1, :TACKLE], [100, :GROWL]], levels)
    check_starting_sets(capped_set, [[99, ["TACKLE"]], [100, ["TACKLE", "GROWL"]]])
  end
end
