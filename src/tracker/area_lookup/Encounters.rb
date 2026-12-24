#===============================================================================
# Ironmon tracker area encounter reconstruction
#===============================================================================

module Ironmon
  AREA_ENCOUNTER_ENVIRONMENT_ORDER = {
    "grass" => 0, "cave" => 1, "water" => 2,
    "fishing" => 3, "special" => 4
  }.freeze

  AREA_ENCOUNTER_CONDITION_ORDER = {
    "" => 0, "Morning" => 1, "Day" => 2, "Afternoon" => 3,
    "Evening" => 4, "Night" => 5, "Rain" => 6, "Sunny" => 7,
    "Wind" => 8, "Fog" => 9, "Storm" => 10, "Snow" => 11
  }.freeze

  def self.tracker_area_encounter_environment(encounter_type)
    return encounter_environment(encounter_type).to_s
  end

  def self.tracker_area_encounter_condition(encounter_type)
    value = encounter_type.to_s
    prefix = case tracker_area_encounter_environment(value)
             when "grass" then value.start_with?("Land") ? "Land" : value
             when "cave" then "Cave"
             when "water" then "Water"
             else ""
             end
    return prefix.empty? ? value : value.sub(/\A#{prefix}/, "")
  end

  def self.tracker_area_encounter_sort_key(entry)
    environment = tracker_area_encounter_environment(entry["encounter_type"])
    condition = tracker_area_encounter_condition(entry["encounter_type"])
    return [
      AREA_ENCOUNTER_ENVIRONMENT_ORDER.fetch(environment, 99),
      AREA_ENCOUNTER_CONDITION_ORDER.fetch(condition, 50),
      entry["encounter_type"], -entry["probability_percent"],
      entry["slot"]
    ]
  end

  def self.tracker_area_encounter_mode(recipe)
    if recipe["data_mode"] == "remix" && defined?(GameData::EncounterModern)
      return GameData::EncounterModern
    end
    return GameData::Encounter
  end

  def self.tracker_area_encounter_catalog(recipe, work_checkpoint = nil)
    mode = tracker_area_encounter_mode(recipe)
    @tracker_area_encounter_catalogs ||= {}
    return @tracker_area_encounter_catalogs[mode.name] if
      @tracker_area_encounter_catalogs[mode.name]
    catalog = Hash.new { |hash, key| hash[key] = [] }
    encounter_data = []
    mode.each { |data| encounter_data << data }
    if mode != GameData::Encounter
      GameData::Encounter.each do |data|
        encounter_data << data if !mode.get(data.map, data.version)
      end
    end
    encounter_data.each do |data|
      data.types.each do |encounter_type, entries|
        next if !tracker_area_encounter_table_available?(data.map, encounter_type)
        total = entries.inject(0) { |sum, entry| sum + entry[0].to_i }
        entries.each_with_index do |entry, slot|
          work_checkpoint.call if work_checkpoint
          probability = total > 0 ? entry[0].to_f * 100.0 / total : 0.0
          catalog[data.map] << {
            "entry_id" => "encounter:#{data.map}:#{data.version}:#{encounter_type}:#{slot + 1}",
            "map_id" => data.map,
            "version" => data.version,
            "encounter_type" => encounter_type.to_s,
            "slot" => slot + 1,
            "context_slot" => slot,
            "weight" => entry[0].to_i,
            "source_species" => entry[1],
            "minimum_level" => entry[2].to_i,
            "maximum_level" => (entry[3] || entry[2]).to_i,
            "probability_percent" => probability.round(2),
            "mode_name" => mode.name
          }
        end
      end
    end
    @tracker_area_encounter_catalogs[mode.name] = catalog
    return catalog
  end

  def self.tracker_area_encounter_metadata(area, recipe, work_checkpoint = nil)
    catalog = tracker_area_encounter_catalog(recipe, work_checkpoint)
    return area["map_ids"].flat_map { |map_id| catalog[map_id] }.
      sort_by { |entry| tracker_area_encounter_sort_key(entry) }
  end

  def self.tracker_area_species_generator(recipe, side)
    return species_generator(side) if tracker_loaded_recipe?(recipe)
    configuration_value = Configuration.from(recipe["configuration"])
    policy = side == :wild ? configuration_value.wild_policy :
      configuration_value.trainer_policy
    return SpeciesGenerator.new(
      recipe["seed"], side, policy, normal_species_pool,
      mapping_fusion_pool(policy, recipe["seed"]), {}, recipe["species_generator_version"]
    )
  end

  def self.tracker_area_encounter_entries(area, recipe, discoveries,
                                          full_details, offset = 0,
                                          limit = nil)
    metadata = tracker_area_encounter_metadata(area, recipe)
    metadata = metadata.slice(offset, limit) || [] if limit
    return tracker_area_encounter_payloads(
      metadata, recipe, discoveries, full_details
    )
  end

  def self.tracker_area_encounter_payloads(metadata, recipe, discoveries,
                                           full_details)
    generator = nil
    return metadata.map do |entry|
      encountered = discoveries.key?(entry["entry_id"])
      revealed = full_details || encountered
      minimum, maximum = wild_slot_battle_level_bounds(entry, recipe["generation_profile_id"])
      result = {
        "entry_id" => entry["entry_id"],
        "map_id" => entry["map_id"],
        "version" => entry["version"],
        "encounter_type" => entry["encounter_type"],
        "environment" => tracker_area_encounter_environment(
          entry["encounter_type"]
        ),
        "slot" => entry["slot"],
        "probability_percent" => entry["probability_percent"],
        "minimum_level" => minimum,
        "maximum_level" => maximum,
        "encountered" => encountered,
        "details_revealed" => revealed,
        "independent_fusion" => false
      }
      if revealed
        generator ||= tracker_area_species_generator(recipe, :wild)
        mapped = generator.map(
          entry["source_species"],
          [:table, entry["mode_name"], entry["map_id"], entry["version"],
           entry["encounter_type"].to_sym, entry["context_slot"]]
        )
        species = GameData::Species.get(mapped)
        result["species_id"] = "#{species.id}:0"
        result["species_name"] = species.name
        result["sprite_path"] = tracker_lookup_sprite_path(species)
        result["independent_fusion"] = species.id_number > NB_POKEMON
      end
      result
    end
  end

  def self.tracker_area_catch_partners(species_ids, recipe, full_details, archived)
    return {} unless doubles_recipe?(recipe)
    unrestricted = full_details && (archived || tracker_connection.diagnostic_capabilities?("pokemon.all_active", "pokemon.overview"))
    caught = tracker_loaded_recipe?(recipe) && !archived ? pivot_state.caught_partners : {}
    return {} if !unrestricted && caught.empty?
    partners = {}
    species_ids.compact.uniq.each do |identity|
      species = GameData::Species.get(identity.split(":", 2).first.to_sym)
      partner = if unrestricted
                  tracker_lookup_combat_partner(species, recipe)
                elsif caught[species.id]
                  tracker_lookup_relation(GameData::Species.get(caught.fetch(species.id)), "Combat partner")
                end
      partners[identity] = partner if partner
    end
    return partners
  end

  def self.tracker_area_encounter_level_sources(slots, descriptors)
    sources = slots.to_h { |slot| [slot["entry_id"], [slot]] }
    descriptors.each do |descriptor|
      first, second, origin = descriptor.values_at("first", "second", "origin")
      sources[tracker_area_encounter_fusion_entry_id(first, second, origin)] = [first["metadata"], second["metadata"]]
    end
    return sources
  end

  def self.tracker_area_encounter_battle_levels(row, sources, profile_id = nil)
    first, second = sources
    levels = wild_slot_battle_levels(first, profile_id)
    return levels unless second && row["origin"].start_with?("overworld")
    others = wild_slot_battle_levels(second, profile_id)
    averages = levels.product(others).map { |left, right| (left + right) / 2 }.uniq.sort
    return averages if early_grass_pair?(first, second, profile_id)
    return averages.map { |level| scaled_level(level) }.uniq
  end

  def self.tracker_area_encounter_battle_details(rows, sources, recipe, full_details, archived, observed_ability_ids = nil)
    disclosed = rows.select { |row| row["details_revealed"] && row["species_id"] }
    partners = tracker_area_catch_partners(disclosed.map { |row| row["species_id"] }, recipe, full_details, archived)
    sets = {}
    if !disclosed.empty?
      if recipe["ability_generator_version"] == AbilityGenerator::SCHEMA_VERSION
        generator = tracker_loaded_recipe?(recipe) && ability_randomization_active? ? ability_generator :
          AbilityGenerator.new(recipe["seed"], allowed_ability_pool, ability_pool_fingerprint)
      end
      reveal_abilities = archived || tracker_connection.diagnostic_capabilities?("pokemon.all_active", "pokemon.abilities")
      observations = observed_ability_ids.is_a?(Hash) ? observed_ability_ids : {}
      battle_set = lambda do |identity, levels, partner|
        generated = tracker_area_encounter_battle_set(identity, levels, recipe, generator, partner)
        next generated if reveal_abilities
        observed = observations[identity]
        allowed = generated["abilities"].select { |ability| observed.is_a?(Array) && observed.include?(ability["id"]) }
        generated.merge(
          "abilities" => allowed,
          "hidden_ability_ids" => generated["hidden_ability_ids"] & allowed.map { |ability| ability["id"] },
          "unrevealed_ability_count" => generated["abilities"].size - allowed.size
        )
      end
      disclosed.each do |row|
        species_id = row["species_id"]
        levels = tracker_area_encounter_battle_levels(
          row, sources.fetch(row["entry_id"]), recipe["generation_profile_id"]
        )
        members = { "wild" => battle_set.call(species_id, levels, false) }
        partner = partners[species_id]
        members["partner"] = battle_set.call(partner["species_id"], levels, true) if partner
        sets[row["entry_id"]] = members
      end
    end
    return { "catch_partners" => partners, "encounter_battle_sets" => sets }
  end

  def self.tracker_area_encounter_battle_set(identity, levels, recipe, ability_generator, partner)
    key = [:area_battle_set, recipe["generation_profile_id"], recipe["seed"],
           recipe["ability_generator_version"], recipe["move_access_generator_version"],
           recipe["move_source_fingerprint"], identity, levels, partner]
    cached = tracker_lookup_cache[key]
    return cached if cached
    species = GameData::Species.get(identity.split(":", 2).first.to_sym)
    slots = if ability_generator && fusion_ability_species?(species)
              ability_generator.fusion_slots_for(species)
            elsif ability_generator && normal_ability_species?(species)
              ability_generator.slots_for(species)
            else
              { :normal => original_normal_abilities(species), :hidden => original_hidden_abilities(species) }
            end
    normal = slots[:normal].first(2).compact.uniq
    hidden = partner ? [] : slots[:hidden].compact.uniq - normal
    learnset = if recipe["move_access_generator_version"] == MoveAccessGenerator::SCHEMA_VERSION
                 generator = tracker_loaded_recipe?(recipe) && move_access_randomization_active? ?
                   move_access_generator : tracker_move_access_generator(recipe)
                 generated_level_up_moves_for(species, generator)
               else
                 original_level_up_moves_for(species)
               end
    result = tracker_area_encounter_moves(learnset, levels).merge(
      "abilities" => (normal + hidden).map { |id| tracker_ability_snapshot(GameData::Ability.get(id)) },
      "hidden_ability_ids" => hidden.map(&:to_s)
    )
    return tracker_store_bounded(tracker_lookup_cache, key, result, 256)
  end

  def self.tracker_area_encounter_moves(learnset, levels)
    possible = {}
    sets = {}
    levels.each do |level|
      slots = tracker_area_encounter_move_slots(learnset, level)
      slots.each { |move, source| possible[move] ||= source }
      ids = slots.keys
      set = sets[ids] ||= { "levels" => [], "move_ids" => ids.map(&:to_s) }
      set["levels"] << level
    end
    moves = possible.map do |move, (learned, order)|
      tracker_move_access_entry(move, "level_up", order, nil, learned)
    end.compact
    return { "moves" => moves, "move_sets" => sets.values }
  end

  def self.tracker_area_encounter_move_slots(learnset, level)
    # reset_moves retains the last four distinct moves in native learnset order.
    latest = {}
    (learnset.length - 1).downto(0) do |order|
      learned, move = learnset[order]
      next if learned > level || latest.key?(move)
      latest[move] = [learned, order]
      break if latest.size == Pokemon::MAX_MOVES
    end
    return latest.to_a.reverse.to_h
  end

  def self.tracker_area_encounter_fusion_key(value)
    parts = value.to_s.split(":")
    return nil if parts.length != 9 || parts[0] != "encounter_fusion"
    origin = parts[2]
    return nil if !["standard_same", "standard_cross",
                    "overworld_same", "overworld_cross"].include?(origin)
    return {
      "entry_id" => value.to_s,
      "map_id" => parts[1].to_i,
      "origin" => origin,
      "first_version" => parts[3].to_i,
      "first_type" => parts[4],
      "first_slot" => parts[5].to_i,
      "second_version" => parts[6].to_i,
      "second_type" => parts[7],
      "second_slot" => parts[8].to_i
    }
  end

  def self.tracker_area_encounter_fusion_source(metadata, map_id, version,
                                                 encounter_type, slot)
    return metadata.find do |entry|
      entry["map_id"] == map_id && entry["version"] == version &&
        entry["encounter_type"] == encounter_type && entry["slot"] == slot
    end
  end

  def self.tracker_area_mapped_encounter_species(entry, generator)
    return generator.map(
      entry["source_species"],
      [:table, entry["mode_name"], entry["map_id"], entry["version"],
       entry["encounter_type"].to_sym, entry["context_slot"]]
    )
  end

  def self.tracker_area_encounter_fusion_chance(origin)
    return WILD_FUSION_STANDARD_SAME_CHANCE if origin == "standard_same"
    return WILD_FUSION_STANDARD_CROSS_CHANCE if origin == "standard_cross"
    return WILD_FUSION_OVERWORLD_CHANCE
  end

  def self.tracker_area_normal_encounter_sources(metadata, recipe, work_checkpoint = nil)
    return [] if metadata.empty?
    generator = tracker_area_species_generator(recipe, :wild)
    return metadata.map do |entry|
      work_checkpoint.call if work_checkpoint
      number = generator.map_number(
        entry["source_species"],
        [:table, entry["mode_name"], entry["map_id"], entry["version"],
         entry["encounter_type"].to_sym, entry["context_slot"]]
      )
      next if number <= 0 || number > NB_POKEMON
      species = GameData::Species.get(number).id
      { "metadata" => entry, "species" => species }
    end.compact
  end

  def self.tracker_area_derived_fusion_material_pair_codes(metadata, recipe, work_checkpoint = nil)
    sources = tracker_area_normal_encounter_sources(metadata, recipe, work_checkpoint)
    return [] if sources.empty?
    species_by_map = Hash.new { |hash, key| hash[key] = {} }
    sources.each do |source|
      entry = source["metadata"]
      next unless overworld_encounter_environment?(entry["encounter_type"])
      number = GameData::Species.get(source["species"]).id_number
      species_by_map[entry["map_id"]][number] = true
    end
    # Run-wide obtainability includes both encounter modes. Overworld spawns can
    # meet across eligible tables on a map, including two spawns from one slot.
    pair_codes = {}
    species_by_map.each_value do |numbers|
      numbers.keys.sort.repeated_combination(2) do |first, second|
        work_checkpoint.call if work_checkpoint
        pair_codes[(first << 10) | second] = true
      end
    end
    return pair_codes.keys.sort
  end

  def self.tracker_area_same_encounter_table?(first, second)
    first = first["metadata"]
    second = second["metadata"]
    return first["map_id"] == second["map_id"] &&
      first["version"] == second["version"] &&
      first["encounter_type"] == second["encounter_type"]
  end

  def self.tracker_area_encounter_fusion_origins(first, second, cross,
                                                  overworld = nil, environment = nil)
    first_entry = first["metadata"]
    second_entry = second["metadata"]
    return [] if first_entry["map_id"] != second_entry["map_id"] ||
      cross == tracker_area_same_encounter_table?(first, second)
    first_type = first_entry["encounter_type"]
    return [] if environment && tracker_area_encounter_environment(first_type) != environment
    return [] unless overworld_encounter_environment?(first_type) &&
      (!cross || overworld_encounter_environment?(second_entry["encounter_type"]))

    origins = []
    if overworld != true && first["species"] != second["species"] &&
       first_entry["version"] == second_entry["version"]
      origins << (cross ? "standard_cross" : "standard_same")
    end
    origins << (cross ? "overworld_cross" : "overworld_same") if overworld != false
    return origins
  end

  def self.tracker_area_encounter_fusion_count(sources, cross,
                                               environment = nil,
                                               overworld = nil)
    count = 0
    sources.each do |first|
      sources.each do |second|
        count += tracker_area_encounter_fusion_origins(
          first, second, cross, overworld, environment
        ).length
      end
    end
    return count
  end

  def self.tracker_area_encounter_total(metadata, recipe)
    sources = tracker_area_normal_encounter_sources(metadata, recipe)
    overworld = recipe["overworld_encounters"]
    return metadata.length +
      tracker_area_encounter_fusion_count(sources, false, nil, overworld) +
      tracker_area_encounter_fusion_count(sources, true, nil, overworld)
  end

  def self.tracker_area_encounter_fusion_descriptors(sources, cross, offset,
                                                     limit,
                                                     environment = nil,
                                                     overworld = nil)
    skipped = 0
    descriptors = []
    sources.each do |first|
      sources.each do |second|
        tracker_area_encounter_fusion_origins(
          first, second, cross, overworld, environment
        ).each do |origin|
          if skipped < offset
            skipped += 1
            next
          end
          descriptors << {
            "first" => first, "second" => second, "origin" => origin
          }
          return descriptors if descriptors.length >= limit
        end
      end
    end
    return descriptors
  end

  def self.tracker_area_encounter_fusion_entry_id(first, second, origin)
    first = first["metadata"]
    second = second["metadata"]
    return [
      "encounter_fusion", first["map_id"], origin,
      first["version"], first["encounter_type"], first["slot"],
      second["version"], second["encounter_type"], second["slot"]
    ].join(":")
  end

  def self.tracker_area_encounter_fusion_materials(descriptors)
    return descriptors.map do |descriptor|
      first = GameData::Species.get(descriptor["first"]["species"]).id_number
      second = GameData::Species.get(descriptor["second"]["species"]).id_number
      descriptor["origin"].start_with?("overworld") ?
        [second, first] : [first, second]
    end
  end

  def self.tracker_area_encounter_fusion_entries(descriptors, recipe,
                                                 discoveries, native = nil,
                                                 full_details = true)
    return [] if descriptors.empty?
    revealed = tracker_area_revealed_fusion_descriptors(
      descriptors, discoveries, full_details
    )
    results = []
    if !revealed.empty?
      pairs = tracker_area_encounter_fusion_materials(revealed)
      work = tracker_area_fusion_work(recipe)
      results = native ? work.native_results_for(pairs, native) :
        work.results_for(pairs)
      return nil if !results
    end
    result_index = 0
    return descriptors.map do |descriptor|
      row = tracker_area_encounter_fusion_metadata(
        descriptor, discoveries, recipe["generation_profile_id"]
      )
      row["details_revealed"] = tracker_area_encounter_fusion_revealed?(
        descriptor, discoveries, full_details
      )
      if row["details_revealed"]
        row.merge!(results[result_index])
        result_index += 1
      end
      row
    end
  end

  def self.tracker_area_encounter_fusion_revealed?(descriptor, discoveries,
                                                    full_details)
    return true if full_details
    first = descriptor["first"]
    second = descriptor["second"]
    key = tracker_area_encounter_fusion_entry_id(
      first, second, descriptor["origin"]
    )
    return discoveries.key?(key) ||
      (discoveries.key?(first["metadata"]["entry_id"]) &&
       discoveries.key?(second["metadata"]["entry_id"]))
  end

  def self.tracker_area_revealed_fusion_descriptors(descriptors, discoveries,
                                                    full_details)
    return descriptors.select do |descriptor|
      tracker_area_encounter_fusion_revealed?(
        descriptor, discoveries, full_details
      )
    end
  end

  def self.tracker_area_encounter_fusion_metadata(descriptor, discoveries, profile_id = nil)
    first_source = descriptor["first"]
    second_source = descriptor["second"]
    first = first_source["metadata"]
    second = second_source["metadata"]
    origin = descriptor["origin"]
    key = tracker_area_encounter_fusion_entry_id(
      first_source, second_source, origin
    )
    cross = origin.end_with?("cross")
    minimum, maximum = wild_slot_battle_level_bounds(first, profile_id)
    if origin.start_with?("overworld")
      other_min, other_max = wild_slot_battle_level_bounds(second, profile_id)
      minimum = (minimum + other_min) / 2
      maximum = (maximum + other_max) / 2
      if !early_grass_pair?(first, second, profile_id)
        minimum, maximum = scaled_level(minimum), scaled_level(maximum)
      end
    end
      {
        "entry_id" => key,
        "origin" => origin,
        "environment" => tracker_area_encounter_environment(
          first["encounter_type"]
        ),
        "cross_environment" => cross,
        "encountered" => discoveries.key?(key),
        "first_encounter_type" => first["encounter_type"],
        "first_slot" => first["slot"],
        "second_encounter_type" => second["encounter_type"],
        "second_slot" => second["slot"],
        "fusion_chance_percent" => tracker_area_encounter_fusion_chance(
          origin
        ),
        "minimum_level" => minimum,
        "maximum_level" => maximum
      }
  end

  def self.tracker_area_encounter_environment_index(metadata, overworld = nil)
    environments = AREA_ENCOUNTER_ENVIRONMENT_ORDER.keys.select do |environment|
      metadata.any? do |entry|
        tracker_area_encounter_environment(entry["encounter_type"]) ==
          environment
      end
    end.map do |environment|
      count = metadata.count { |entry| tracker_area_encounter_environment(entry["encounter_type"]) == environment }
      { "key" => environment, "slot_count" => count }
    end
    tables_by_map = Hash.new { |hash, key| hash[key] = [] }
    metadata.each do |entry|
      next if !overworld_encounter_environment?(entry["encounter_type"])
      group = overworld == false ? [entry["map_id"], entry["version"]] : entry["map_id"]
      tables_by_map[group] << [
        entry["version"], entry["encounter_type"]
      ]
    end
    has_cross_tables = tables_by_map.values.any? do |tables|
      tables.uniq.length > 1
    end
    environments << { "key" => "cross", "slot_count" => 0 } if has_cross_tables
    return environments
  end
end
