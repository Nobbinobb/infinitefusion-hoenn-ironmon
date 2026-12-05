#===============================================================================
# Ironmon completed-run encounter and trainer occurrence lookup
#===============================================================================

module Ironmon
  class TrackerWildOccurrenceWork
    WORK_SECONDS = 0.004

    def initialize(target, recipe, materials)
      @recipe = recipe
      @results = nil
      @error = nil
      @fiber = Fiber.new do
        checkpoint = proc do
          Fiber.yield if Ironmon.tracker_uptime_seconds >= @deadline
        end
        @results = Ironmon.tracker_lookup_wild_occurrences(
          target, recipe, materials, checkpoint
        )
      end
    end

    def generation_profile_id
      return @recipe["generation_profile_id"].to_s
    end

    def archived?
      return Ironmon.tracker_archived_lookup_recipe?(@recipe)
    end

    def advance
      return if !@fiber || @error
      @deadline = Ironmon.tracker_uptime_seconds + WORK_SECONDS
      @fiber.resume
      @fiber = nil if !@fiber.alive?
    rescue StandardError => error
      @error = error
      @fiber = nil
      echoln "Ironmon wild location preparation failed: #{error.message}"
    end

    def results
      advance
      if @error
        raise TrackerLookupError.new(
          "wild_lookup_failed",
          "Unable to prepare encounter locations: #{@error.message}"
        )
      end
      return @results
    end
  end

  def self.tracker_occurrence_cache_key(recipe, species, kind)
    return [
      recipe["run_id"], recipe["seed"], recipe["active_run"],
      recipe["data_mode"], recipe["configuration"],
      recipe["species_generator_version"],
      recipe["player_fusion_generator_version"],
      recipe["base_stat_source_fingerprint"],
      recipe["generation_profile_id"],
      recipe["overworld_encounters"], species.id, kind
    ]
  end

  def self.tracker_wild_occurrence_work(key, target, recipe, encoded)
    @tracker_wild_occurrence_work ||= {}
    return @tracker_wild_occurrence_work[key] if
      @tracker_wild_occurrence_work.key?(key)
    work = TrackerWildOccurrenceWork.new(
      target, recipe, tracker_decode_occurrence_materials(encoded)
    )
    tracker_store_bounded(@tracker_wild_occurrence_work, key, work, 4)
    return work
  end

  def self.tracker_lookup_wild_occurrences(target, recipe, materials = nil,
                                           checkpoint = nil)
    return [] if !SpeciesGenerator::SLOT_SCHEMA_VERSIONS.include?(
      recipe["species_generator_version"]
    )
    occurrences = []
    sources = []
    mapped_sources = tracker_wild_occurrence_sources(recipe, checkpoint)
    if target.id_number <= NB_POKEMON
      mapped_sources = tracker_normal_wild_occurrence_index(mapped_sources)[target.id_number] || []
    end
    mapped_sources.each do |entry, mapped|
      checkpoint.call if checkpoint
      if mapped > 0 && mapped <= NB_POKEMON
        sources << { "metadata" => entry, "species" => GameData::Species.get(mapped).id }
      end
      next if mapped != target.id_number
      source = GameData::Species.get(entry["source_species"])
      minimum, maximum = wild_slot_battle_level_bounds(entry, recipe["generation_profile_id"])
      occurrences << {
        "entry_id" => entry["entry_id"],
        "map_id" => entry["map_id"],
        "route_name" => pbGetMapNameFromId(entry["map_id"]),
        "mode" => tracker_area_encounter_mode(recipe) == GameData::Encounter ? "Classic" : "Remix",
        "encounter_version" => entry["version"],
        "encounter_type" => entry["encounter_type"],
        "slot" => entry["slot"],
        "minimum_level" => minimum,
        "maximum_level" => maximum,
        "source_species_id" => "#{source.id}:0",
        "source_species_name" => source.name,
        "chance_percent" => entry["probability_percent"],
        "chance_is_conditional" => false
      }
    end
    if target.id_number > NB_POKEMON
      tracker_append_derived_wild_occurrences(
        occurrences, target, recipe, sources, materials, checkpoint
      )
    end
    return occurrences.sort_by do |entry|
      [entry["route_name"], entry["encounter_type"], entry["slot"],
       entry["entry_id"].to_s]
    end
  end

  def self.tracker_normal_wild_occurrence_index(sources)
    @tracker_normal_wild_occurrence_indexes ||= {}
    cached = @tracker_normal_wild_occurrence_indexes[sources.object_id]
    return cached[1] if cached && cached[0].equal?(sources)
    index = {}
    sources.each do |entry, mapped|
      next if mapped <= 0 || mapped > NB_POKEMON
      index[mapped] ||= []
      index[mapped] << [entry, mapped]
    end
    tracker_store_bounded(
      @tracker_normal_wild_occurrence_indexes,
      sources.object_id, [sources, index], 2
    )
    return index
  end

  def self.tracker_wild_occurrence_sources(recipe, checkpoint)
    @tracker_wild_occurrence_sources ||= {}
    key = [recipe["run_id"], recipe["seed"], recipe["active_run"],
           recipe["data_mode"], recipe["configuration"],
           recipe["species_generator_version"]]
    return @tracker_wild_occurrence_sources[key] if
      @tracker_wild_occurrence_sources.key?(key)
    generator = tracker_area_species_generator(recipe, :wild)
    entries = tracker_area_encounter_catalog(recipe).values.flatten(1)
    sources = entries.map do |entry|
      checkpoint.call if checkpoint
      mapped = generator.map_number(entry["source_species"], [
        :table, entry["mode_name"], entry["map_id"], entry["version"],
        entry["encounter_type"].to_sym, entry["context_slot"]
      ])
      [entry, mapped]
    end
    tracker_store_bounded(@tracker_wild_occurrence_sources, key, sources, 2)
    return sources
  end

  def self.tracker_decode_occurrence_materials(encoded)
    return nil if encoded.nil?
    expected = (NB_POKEMON * NB_POKEMON + 7) / 8
    if !encoded.is_a?(String) || encoded.length > ((expected + 2) / 3) * 4
      raise TrackerLookupError.new("invalid_query", "The fusion material membership is malformed.")
    end
    bytes = encoded.unpack("m0")[0]
    if bytes.bytesize != expected
      raise TrackerLookupError.new("invalid_query", "The fusion material membership has an invalid size.")
    end
    pairs = []
    bytes.each_byte.with_index do |value, index|
      next if value == 0
      8.times do |bit|
        next if (value & (1 << bit)) == 0
        position = index * 8 + bit
        next if position >= NB_POKEMON * NB_POKEMON
        pairs << [position / NB_POKEMON + 1, position % NB_POKEMON + 1]
      end
    end
    return pairs
  rescue ArgumentError
    raise TrackerLookupError.new("invalid_query", "The fusion material membership is malformed.")
  end

  def self.tracker_append_derived_wild_occurrences(occurrences, target, recipe,
                                                   sources, materials,
                                                   checkpoint)
    by_species = sources.group_by { |source| GameData::Species.get(source["species"]).id_number }
    if materials.nil?
      mapper = nil
      materials = []
      sources.group_by { |source| source["metadata"]["map_id"] }.each_value do |map_sources|
        ids = map_sources.map { |source| GameData::Species.get(source["species"]).id_number }.uniq
        ids.each do |body|
          ids.each do |head|
            checkpoint.call if checkpoint
            next if body == head && recipe["overworld_encounters"] == false
            mapper ||= tracker_obtainability_fusion_mapper(recipe, checkpoint)
            materials << [body, head] if mapper.species_number(body, head) == target.id_number
          end
        end
      end
      materials.uniq!
    end
    materials.each do |body, head|
      (by_species[body] || []).each do |body_source|
        (by_species[head] || []).each do |head_source|
          checkpoint.call if checkpoint
          [[body_source, head_source, false], [head_source, body_source, true]].each do |first, second, overworld|
            next if !recipe["overworld_encounters"].nil? && recipe["overworld_encounters"] != overworld
            cross = !tracker_area_same_encounter_table?(first, second)
            tracker_area_encounter_fusion_origins(first, second, cross, overworld).each do |origin|
              descriptor = { "first" => first, "second" => second, "origin" => origin }
              occurrences << tracker_derived_wild_occurrence(descriptor, recipe)
            end
          end
        end
      end
    end
  end

  def self.tracker_derived_wild_occurrence(descriptor, recipe)
    metadata = tracker_area_encounter_fusion_metadata(
      descriptor, {}, recipe["generation_profile_id"]
    )
    first = descriptor["first"]["metadata"]
    second = descriptor["second"]["metadata"]
    first_species = GameData::Species.get(descriptor["first"]["species"])
    second_species = GameData::Species.get(descriptor["second"]["species"])
    return {
      "entry_id" => metadata["entry_id"],
      "map_id" => first["map_id"],
      "route_name" => pbGetMapNameFromId(first["map_id"]),
      "mode" => tracker_area_encounter_mode(recipe) == GameData::Encounter ? "Classic" : "Remix",
      "encounter_version" => first["version"],
      "encounter_type" => first["encounter_type"],
      "slot" => first["slot"],
      "secondary_encounter_type" => second["encounter_type"],
      "secondary_encounter_version" => second["version"],
      "secondary_slot" => second["slot"],
      "minimum_level" => metadata["minimum_level"],
      "maximum_level" => metadata["maximum_level"],
      "source_species_id" => "#{first_species.id}:0",
      "source_species_name" => first_species.name,
      "secondary_source_species_id" => "#{second_species.id}:0",
      "secondary_source_species_name" => second_species.name,
      "origin" => metadata["origin"],
      "fusion_chance_percent" => metadata["fusion_chance_percent"],
      "cross_environment" => metadata["cross_environment"]
    }
  end

  def self.tracker_lookup_trainer_occurrences(target, recipe)
    return tracker_doubles_trainer_occurrences(target, recipe) if doubles_recipe?(recipe)
    occurrences = []
    entries = tracker_trainer_occurrence_index(recipe)[target.id_number] || []
    entries.each do |trainer, slot|
      pokemon = trainer.pokemon[slot]
      source = GameData::Species.get(pokemon[:species])
      trainer_type = GameData::TrainerType.try_get(trainer.trainer_type)
      occurrence = {
        "trainer_id" => tracker_lookup_trainer_id(trainer),
        "trainer_name" => trainer.name,
        "trainer_type" => trainer_type ? trainer_type.name :
          trainer.trainer_type.to_s,
        "slot" => slot + 1,
        "level" => scaled_level(pokemon[:level]),
        "source_species_id" => "#{source.id}:0",
        "source_species_name" => source.name
      }
      tracker_append_trainer_locations(occurrences, occurrence, trainer, recipe)
    end
    occurrences.uniq! do |entry|
      [entry["trainer_id"], entry["slot"], entry["source_species_id"],
       entry["map_id"]]
    end
    return occurrences.sort_by do |entry|
      [entry["trainer_type"], entry["trainer_name"], entry["slot"]]
    end
  end

  # The same event can name two trainer owners. Replay the final roster for
  # each real location, keeping those joint battles and story previews intact.
  def self.tracker_doubles_trainer_occurrences(target, recipe)
    cache_key = [recipe["run_id"], recipe["generation_profile_id"], recipe["seed"],
                 recipe["configuration"], recipe["data_mode"], recipe["active_run"],
                 recipe["story_trainer_parties"], recipe["story_trainer_previews"]]
    @tracker_doubles_occurrence_indexes ||= {}
    index = @tracker_doubles_occurrence_indexes[cache_key]
    if !index
      index = Hash.new { |hash, key| hash[key] = [] }
      trainers = tracker_area_trainer_index(recipe)
      located = {}
      generator = tracker_area_species_generator(recipe, :trainer)
      tracker_area_catalog.each do |area|
        area["trainers"].each do |entry|
          trainer = trainers[[entry["trainer_type"], entry["trainer_name"], entry["party_id"]]]
          located[trainer.id] = true if trainer
          if ["rival", "wally"].include?(entry["battle_kind"]) || (recipe["story_trainer_parties"] || {}).key?(entry["entry_id"])
            story = tracker_area_story_trainer_entry(entry, recipe, {}, true, !recipe["active_run"], false, false)
            members = story["party"].map do |row|
              [GameData::Species.get(row["species_id"].split(":").first.to_sym), row["level"], row["partner_of"]]
            end
          else
            members = tracker_area_trainer_party_for_entry(trainer, entry, recipe, generator).map do |row|
              [row["species"], row["level"], row["partner_of"]]
            end
          end
          trainer_type = GameData::TrainerType.try_get(entry["trainer_type"].to_sym)
          members.each_with_index do |(species, level, partner_of), slot|
            source = trainer && trainer.pokemon[slot]
            origin = GameData::Species.get(partner_of || (source && source[:species]) || species.id)
            index[species.id_number] << {
              "trainer_id" => entry["entry_id"], "trainer_name" => entry["trainer_name"],
              "trainer_type" => trainer_type ? trainer_type.name : entry["trainer_type"],
              "slot" => slot + 1, "level" => level, "map_id" => entry["map_id"],
              "route_name" => pbGetMapNameFromId(entry["map_id"]),
              "source_species_id" => "#{origin.id}:0", "source_species_name" => origin.name,
              "generated_partner" => !!partner_of
            }
          end
        end
      end
      # Unlocated PBS rows still support lookup. There is no battle-event
      # provenance for these rows to establish whether multiple owners fight.
      trainers.each_value do |trainer|
        next if located[trainer.id]
        trainer_type = GameData::TrainerType.try_get(trainer.trainer_type)
        tracker_area_trainer_party(trainer, recipe, generator).each_with_index do |row, slot|
          species = row["species"]
          source = trainer.pokemon[slot]
          origin = source ? GameData::Species.get(source[:species]) : species
          index[species.id_number] << {
            "trainer_id" => tracker_lookup_trainer_id(trainer), "trainer_name" => trainer.name,
            "trainer_type" => trainer_type ? trainer_type.name : trainer.trainer_type.to_s,
            "slot" => slot + 1, "level" => row["level"],
            "source_species_id" => "#{origin.id}:0", "source_species_name" => origin.name
          }
        end
      end
      tracker_store_bounded(@tracker_doubles_occurrence_indexes, cache_key, index, 2)
    end
    return index.fetch(target.id_number, []).sort_by { |entry| [entry["trainer_type"], entry["trainer_name"], entry["slot"]] }
  end

  def self.tracker_trainer_occurrence_index(recipe)
    @tracker_trainer_occurrence_indexes ||= {}
    key = [recipe["run_id"], recipe["seed"], recipe["active_run"],
           recipe["data_mode"], recipe["configuration"],
           recipe["species_generator_version"], recipe["generation_profile_id"]]
    cached = @tracker_trainer_occurrence_indexes[key]
    return cached if cached
    index = {}
    return index if !SpeciesGenerator::SLOT_SCHEMA_VERSIONS.include?(
      recipe["species_generator_version"]
    )
    configuration_value = Configuration.from(recipe["configuration"])
    generator = if tracker_loaded_recipe?(recipe)
                  species_generator(:trainer)
                 else
                  SpeciesGenerator.new(
                    recipe["seed"], :trainer,
                    configuration_value.trainer_policy,
                    normal_species_pool, mapping_fusion_pool(configuration_value.trainer_policy, recipe["seed"]), {},
                    recipe["species_generator_version"]
                  )
                end
    tracker_trainer_data_mode(recipe).list_all.each do |_trainer_id, trainer|
      trainer.pokemon.each_with_index do |pokemon, slot|
        source = GameData::Species.get(pokemon[:species]).id_number
        mapped = if source <= 0 || source >= Settings::ZAPMOLCUNO_NB
                   source
                 else
                   generator.map_number(source, [:pbs, trainer.id, slot])
                 end
        index[mapped] ||= []
        index[mapped] << [trainer, slot].freeze
      end
    end
    index.each_value { |entries| entries.freeze }
    tracker_store_bounded(@tracker_trainer_occurrence_indexes, key, index.freeze, 4)
    return index
  end

  def self.tracker_loaded_recipe?(recipe)
    return false if !$PokemonGlobal
    return recipe["active_run"] == true &&
      recipe["run_id"] == $PokemonGlobal.ironmon_run_id
  end

  def self.tracker_lookup_trainer_id(trainer)
    components = trainer.id.is_a?(Array) ? trainer.id : [trainer.id]
    return components.map { |component| component.to_s }.join(":")
  end

  def self.tracker_append_trainer_locations(occurrences, occurrence, trainer, recipe)
    locations = tracker_lookup_trainer_locations(trainer)
    if locations.empty?
      occurrences << occurrence
      return
    end
    locations.each do |location|
      level = trainer_slot_battle_level(
        trainer.pokemon.fetch(occurrence["slot"] - 1)[:level], trainer,
        location["map_id"], recipe["generation_profile_id"]
      )
      occurrences << occurrence.merge(location).merge("level" => level)
    end
  end

  def self.tracker_lookup_trainer_locations(trainer)
    components = trainer.id.is_a?(Array) ? trainer.id : [trainer.id]
    key = "#{components[0]}\0#{components[1]}"
    return tracker_trainer_location_index[key] || []
  end

  def self.tracker_import_trainer_location_index(assignment)
    return nil if assignment.nil?
    if !assignment.is_a?(Hash) || assignment["version"] != 1 ||
       !assignment["context_token"].is_a?(String) ||
       assignment["context_token"].empty? ||
       assignment["context_token"].length > 128 ||
       !assignment["game_root"].is_a?(String) ||
       File.expand_path(assignment["game_root"]) != File.expand_path(".")
      raise TrackerLookupError.new(
        "invalid_trainer_location_index", "The tracker trainer-location context is invalid."
      )
    end
    token = assignment["context_token"]
    return token if @tracker_trainer_location_index
    locations = assignment["locations"]
    return nil if locations.nil?
    if !locations.is_a?(Hash) || locations.length > 10_000
      raise TrackerLookupError.new(
        "invalid_trainer_location_index", "The tracker trainer-location entries are malformed."
      )
    end
    decoded_locations = {}
    locations.each do |encoded, maps|
      key = encoded.is_a?(String) && encoded.length <= 5464 ?
        encoded.unpack("m0")[0] : nil
      if !key || !key.ascii_only? || key.length > 4096 ||
         key.count("\0") != 1 || decoded_locations.key?(key) ||
         !maps.is_a?(Array) || maps.length > 999 ||
         maps.any? { |id| !id.is_a?(Integer) || id < 1 || id > 999 } ||
         maps.uniq.length != maps.length
        raise TrackerLookupError.new(
          "invalid_trainer_location_index", "The tracker trainer-location entries are malformed."
        )
      end
      decoded_locations[key] = maps
    end
    index = {}
    route_names = {}
    decoded_locations.each do |key, maps|
      maps.each do |map_id|
        route_name = route_names[map_id] ||= pbGetMapNameFromId(map_id)
        next if route_name.to_s.match?(/\Aquest_/i)
        index[key] ||= []
        index[key] << { "map_id" => map_id, "route_name" => route_name }
      end
    end
    @tracker_trainer_location_index = index
    return token
  rescue ArgumentError
    raise TrackerLookupError.new(
      "invalid_trainer_location_index", "The tracker trainer-location entries are malformed."
    )
  end

  def self.tracker_trainer_location_index
    return @tracker_trainer_location_index if @tracker_trainer_location_index
    index = {}
    pattern = /pbTrainerBattle\(\s*:([A-Za-z0-9_]+)\s*,\s*["']([^"']+)["']/
    Dir.glob(File.join("Data", "Map[0-9][0-9][0-9].rxdata")).each do |path|
      map_id = File.basename(path)[/\d+/].to_i
      File.open(path, "rb") do |file|
        file.read.scan(pattern).each do |trainer_type, trainer_name|
          route_name = pbGetMapNameFromId(map_id)
          next if route_name.to_s.match?(/\Aquest_/i)
          key = "#{trainer_type}\0#{trainer_name}"
          index[key] ||= {}
          index[key][map_id] = {
            "map_id" => map_id,
            "route_name" => route_name
          }
        end
      end
    end
    @tracker_trainer_location_index = {}
    index.each do |key, locations|
      @tracker_trainer_location_index[key] = locations.values
    end
    return @tracker_trainer_location_index
  rescue Exception => e
    echoln "Ironmon tracker could not index trainer locations: #{e.message}"
    @tracker_trainer_location_index = {}
    return @tracker_trainer_location_index
  end

  def self.tracker_data_mode
    return "remix" if $game_switches &&
      $game_switches[SWITCH_MODERN_MODE]
    return "expert" if $game_switches &&
      $game_switches[SWITCH_EXPERT_MODE]
    return "classic"
  end

  def self.tracker_trainer_data_mode(recipe)
    return GameData::TrainerModern if recipe["data_mode"] == "remix" &&
      defined?(GameData::TrainerModern)
    return GameData::TrainerExpert if recipe["data_mode"] == "expert" &&
      defined?(GameData::TrainerExpert)
    return GameData::Trainer
  end
end
