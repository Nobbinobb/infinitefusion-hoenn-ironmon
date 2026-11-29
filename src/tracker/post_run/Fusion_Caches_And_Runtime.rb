#===============================================================================
# Ironmon completed-run fusion lookup, caches, and runtime integration
#===============================================================================

module Ironmon
  def self.tracker_lookup_fusion_bases(species, recipe = nil,
                                       obtainability = false)
    return [] if !species.is_a?(GameData::FusedSpecies)
    return [
      tracker_lookup_relation(
        species.body_pokemon, "Body component", recipe, obtainability
      ),
      tracker_lookup_relation(
        species.head_pokemon, "Head component", recipe, obtainability
      )
    ]
  end

  def self.tracker_lookup_combat_partner(species, recipe, obtainability = false)
    return nil unless doubles_recipe?(recipe)
    return nil unless normal_species_pool.include?(species.id) || run_fusion_roster(recipe["seed"]).include?(species.id_number)
    partner = combat_partner_species(species.id, recipe["seed"], recipe["generation_profile_id"], Configuration::SCHEMA_3_COMBAT_PARTNER_RULES)
    return tracker_lookup_relation(GameData::Species.get(partner), "Combat partner", recipe, obtainability)
  end

  def self.tracker_lookup_reverse_fusion(species, recipe,
                                         obtainability = false, assigned_id = nil)
    return nil if !species.is_a?(GameData::FusedSpecies)
    roster = run_fusion_roster(recipe["seed"])
    return nil unless roster.include?(species.id_number)
    if assigned_id.nil?
      mapper = tracker_post_run_fusion_mapper(recipe)
      reverse = GameData::Species.get(mapper.paired_species(species.id))
    else
      reverse = assigned_id.is_a?(Integer) && assigned_id > NB_POKEMON &&
        assigned_id < Settings::ZAPMOLCUNO_NB ? GameData::Species.try_get(assigned_id) : nil
      if !reverse || !roster.include?(reverse.id_number)
        raise TrackerLookupError.new(
          "invalid_reverse_fusion", "The prepared reverse fusion is not available in this run."
        )
      end
    end
    return tracker_lookup_relation(
      reverse, "Ironmon reverse", recipe, obtainability
    )
  end

  def self.tracker_lookup_fusion_materials(
    species, mapper, offset, limit, recipe = nil, obtainability = false
  )
    return { "matches" => [], "total" => 0 } if
      !species.is_a?(GameData::FusedSpecies)
    pairs = mapper.material_pairs_for(species.id)
    return tracker_format_fusion_material_pairs(
      pairs.slice(offset, limit) || [], pairs.length, recipe, obtainability
    )
  end

  def self.tracker_lookup_fusion_material_assignments(
    assignments, total, recipe = nil, obtainability = false
  )
    pairs = assignments.map do |assignment|
      [assignment["body_id"].to_i, assignment["head_id"].to_i]
    end
    return tracker_format_fusion_material_pairs(
      pairs, total, recipe, obtainability
    )
  end

  def self.tracker_format_fusion_material_pairs(
    pairs, total, recipe = nil, obtainability = false
  )
    matches = pairs.map do |body_id, head_id|
      body = GameData::Species.get(body_id)
      head = GameData::Species.get(head_id)
      {
        "body" => tracker_lookup_relation(
          body, "Body material", recipe, obtainability
        ),
        "head" => tracker_lookup_relation(
          head, "Head material", recipe, obtainability
        )
      }
    end
    return { "matches" => matches, "total" => total }
  end

  def self.tracker_post_run_fusion_mapper(recipe)
    return player_fusion_mapper if tracker_loaded_recipe?(recipe)
    cache_key = [
      recipe["run_id"], recipe["seed"], recipe["generation_profile_id"],
      recipe["player_fusion_generator_version"],
      recipe["base_stat_source_fingerprint"], recipe["fusion_pool_fingerprint"]
    ]
    tracker_fusion_mappers[cache_key] ||= PlayerFusionMapper.new(
      recipe["seed"], custom_fusion_pool, {}, {},
      base_stat_generator_for(
        recipe["seed"], recipe["base_stat_source_fingerprint"]
      ),
      recipe["player_fusion_generator_version"]
    )
    return tracker_fusion_mappers[cache_key]
  end

  def self.tracker_obtainability_fusion_mapper(recipe, work_checkpoint = nil)
    stat_generator = if tracker_loaded_recipe?(recipe)
                       base_stat_generator
                     else
                       base_stat_generator_for(
                         recipe["seed"], recipe["base_stat_source_fingerprint"]
                       )
                     end
    return PlayerFusionMapper.new(
      recipe["seed"], custom_fusion_pool, {}, {},
      stat_generator,
      recipe["player_fusion_generator_version"], work_checkpoint
    )
  end

  def self.tracker_lookup_normal_species(species_id)
    species_key = species_id.to_s.split(":", 2)[0]
    species = GameData::Species.try_get(species_key.to_sym)
    if !species || species.id_number <= 0 || species.id_number > NB_POKEMON ||
       !normal_species_pool.include?(species.id)
      raise TrackerLookupError.new("pokemon_not_found", "The selected fusion material is not available in this run.")
    end
    return species
  end

  def self.tracker_lookup_relation(species, label, recipe = nil,
                                   obtainability = false)
    result = {
      "species_id" => "#{species.id}:0",
      "species_name" => tracker_species_display_name(species),
      "sprite_path" => tracker_lookup_sprite_path(species),
      "label" => label
    }
    if recipe && obtainability
      result.merge!(tracker_obtainability_mark(species.id, recipe))
    end
    return result
  end

  def self.tracker_lookup_sprite_path(species)
    cache_key = [active_generation_profile_id, species.id]
    cached = tracker_sprite_paths[cache_key]
    return cached if tracker_sprite_paths.key?(cache_key)
    loader = BattleSpriteLoader.new
    pif_sprite = loader.get_pif_sprite_from_species(species.id)
    tracker_sprite_paths[cache_key] = tracker_resolved_sprite_path(pif_sprite)
    return tracker_sprite_paths[cache_key]
  rescue Exception
    tracker_sprite_paths[cache_key] = nil if species && cache_key
    return nil
  end
  def self.tracker_search_indexes
    @tracker_search_indexes ||= {}
  end

  def self.tracker_search_result_cache
    @tracker_search_result_cache ||= {}
  end

  def self.tracker_lookup_cache
    @tracker_lookup_cache ||= {}
  end

  def self.tracker_fusion_mappers
    @tracker_fusion_mappers ||= {}
  end

  def self.tracker_sprite_paths
    @tracker_sprite_paths ||= {}
  end

  def self.tracker_store_bounded(cache, key, value, limit)
    cache.delete(key)
    cache.delete(cache.keys.first) if cache.length >= limit
    cache[key] = value
  end

  def self.reset_tracker_post_run_cache
    @tracker_search_indexes = nil
    @tracker_search_result_cache = nil
    @tracker_search_fusion_name_parts = nil
    @tracker_name_catalogs = nil
    @tracker_lookup_cache = nil
    @tracker_wild_occurrence_work = nil
    @tracker_wild_occurrence_sources = nil
    @tracker_normal_wild_occurrence_indexes = nil
    @tracker_fusion_mappers = nil
    @tracker_area_fusion_work = nil
    @tracker_area_native_page_tokens = nil
    @tracker_sprite_paths = nil
    @tracker_evolution_generators = nil
    @tracker_fusion_evolution_generators = nil
    @tracker_trainer_location_index = nil
    @tracker_trainer_occurrence_indexes = nil
    @tracker_obtainability_services = nil
    @tracker_obtainability_ready_scene = nil
  end
end

Events.onEndBattle += proc do |_sender, event|
  decision = event[0]
  context = Ironmon.doubles_battle_context
  if [2, 5].include?(decision) && !(context && context[:survived_exhibition]) &&
     !Ironmon.tracker_auto_revive_enabled?
    Ironmon.complete_run(:lost)
  end
end

alias ironmon_tracker_original_hall_of_fame_entry pbHallOfFameEntry
def pbHallOfFameEntry
  Ironmon.complete_run(:won)
  return ironmon_tracker_original_hall_of_fame_entry
end
