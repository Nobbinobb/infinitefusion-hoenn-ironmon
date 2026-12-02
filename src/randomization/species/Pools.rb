#===============================================================================
# Ironmon species pools and generator construction
#===============================================================================

module Ironmon
  def self.normal_species_pool
    if !@normal_species_pool
      pool = []
      (1..NB_POKEMON).each do |species_id|
        species = GameData::Species.try_get(species_id)
        pool << species.id if species && species.id_number == species_id
      end
      if pool.empty?
        raise SpeciesGenerationError, "the normal species pool is empty"
      end
      @normal_species_pool = pool.freeze
    end
    return @normal_species_pool
  end

  def self.fully_evolved_normal_species_pool
    if !@fully_evolved_normal_species_pool
      terminal_roles = [:final, :standalone]
      pool = evolution_catalog.normal_target_catalog.select do |entry|
        terminal_roles.include?(entry[:role])
      end.map { |entry| entry[:id] }
      if pool.empty?
        raise SpeciesGenerationError,
              "the fully evolved normal species pool is empty"
      end
      @fully_evolved_normal_species_pool = pool.freeze
    end
    return @fully_evolved_normal_species_pool
  end

  def self.fully_evolved_normal_species_index
    if !@fully_evolved_normal_species_index
      @fully_evolved_normal_species_index =
        fully_evolved_normal_species_pool.each_with_object({}) do |species, index|
          index[GameData::Species.get(species).id_number] = true
        end.freeze
    end
    return @fully_evolved_normal_species_index
  end

  # The sprite catalogue defines candidates for the generator. Playable pools
  # contain only results reachable by at least one ordered material recipe.
  class RunFusionRoster
    attr_reader :numbers

    def initialize(mapper)
      @numbers = mapper.recipe_species_ids
    end

    def include?(number)
      @numbers.bsearch { |id| id >= number } == number
    end

    def species
      @species ||= @numbers.map { |id| Ironmon.fusion_species_identity(id) }.freeze
    end

    def fully_evolved
      terminal = Ironmon.fully_evolved_normal_species_index
      @fully_evolved ||= @numbers.select do |id|
        body, head = (id - 1).divmod(NB_POKEMON)
        terminal.key?(body) && terminal.key?(head + 1)
      end.freeze
    end
  end

  def self.run_fusion_roster(seed = nil, work_checkpoint = nil)
    seed ||= $PokemonGlobal ? $PokemonGlobal.ironmon_seed : 0
    key = [active_generation_profile_id, seed]
    @run_fusion_rosters ||= {}
    return @run_fusion_rosters[key] if @run_fusion_rosters.key?(key)
    mapper = PlayerFusionMapper.new(seed, custom_fusion_pool_numbers, {}, {},
      BaseStatGenerator.new(seed, base_stat_source_fingerprint, base_stat_formula_version),
      player_fusion_generator_version, work_checkpoint)
    yield mapper if block_given?
    roster = RunFusionRoster.new(mapper)
    @run_fusion_rosters.shift while @run_fusion_rosters.length >= 2
    @run_fusion_rosters[key] = roster
  end

  def self.mapping_fusion_pool(policy, seed)
    return [] if policy == Configuration::POLICY_NORMAL_ONLY
    run_fusion_roster(seed).numbers
  end

  def self.fully_evolved_custom_fusion_pool(seed = nil)
    run_fusion_roster(seed).fully_evolved
  end

  def self.stored_species_mapping(kind)
    return {} if !$PokemonGlobal
    if kind == :wild
      mapping = $PokemonGlobal.ironmon_wild_species_map
      if !mapping.is_a?(Hash)
        mapping = {}
        $PokemonGlobal.ironmon_wild_species_map = mapping
      end
      return mapping
    end
    mapping = $PokemonGlobal.ironmon_trainer_species_map
    if !mapping.is_a?(Hash)
      mapping = {}
      $PokemonGlobal.ironmon_trainer_species_map = mapping
    end
    return mapping
  end

  def self.species_generator(kind)
    configuration_value = configuration
    policy = kind == :wild ? configuration_value.wild_policy :
      configuration_value.trainer_policy
    variable = kind == :wild ? :@wild_species_generator :
      :@trainer_species_generator
    generator = instance_variable_get(variable)
    if !generator
      schema_version = if $PokemonGlobal &&
                          SpeciesGenerator::SLOT_SCHEMA_VERSIONS.include?(
                            $PokemonGlobal.ironmon_species_generator_version
                          )
                         $PokemonGlobal.ironmon_species_generator_version
                       else
                         SpeciesGenerator::SCHEMA_VERSION
                       end
      generator = SpeciesGenerator.new(
        $PokemonGlobal ? $PokemonGlobal.ironmon_seed : 0,
        kind,
        policy,
        normal_species_pool,
        mapping_fusion_pool(policy, $PokemonGlobal ? $PokemonGlobal.ironmon_seed : 0),
        stored_species_mapping(kind),
        schema_version
      )
      instance_variable_set(variable, generator)
    end
    return generator
  end
end
