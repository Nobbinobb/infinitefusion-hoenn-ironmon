#===============================================================================
# Persistent Ironmon configuration
#===============================================================================

module Ironmon
  class Configuration
    SCHEMA_VERSION = 2
    LEGACY_SCHEMA_VERSION = 1
    DOUBLES_SCHEMA_VERSION = 3
    # Schema 3 always replays these rules, including after a newer generator ships.
    SCHEMA_3_COMBAT_PARTNER_RULES = 1
    SCHEMA_3_PARTNER_MACHINE_RULES = 1
    DOUBLES_FORMAT = "experimental_doubles".freeze
    SUPPORTED_SCHEMAS = [LEGACY_SCHEMA_VERSION, SCHEMA_VERSION, DOUBLES_SCHEMA_VERSION].freeze

    POLICY_MIXED = :mixed
    POLICY_CUSTOM_FUSIONS_ONLY = :custom_fusions_only
    POLICY_NORMAL_ONLY = :normal_only
    POLICY_IDS = [
      POLICY_MIXED,
      POLICY_CUSTOM_FUSIONS_ONLY,
      POLICY_NORMAL_ONLY
    ].freeze

    DEFAULT_WILD_POLICY = POLICY_MIXED
    DEFAULT_TRAINER_POLICY = POLICY_MIXED
    DEFAULT_STARTER_POLICY = POLICY_MIXED

    UNFUSION_RANDOM_COMPONENT = :random_component
    UNFUSION_PLAYER_CHOICE = :player_choice
    UNFUSION_SETTING_IDS = [
      UNFUSION_RANDOM_COMPONENT,
      UNFUSION_PLAYER_CHOICE
    ].freeze
    DEFAULT_UNFUSION_SETTING = UNFUSION_RANDOM_COMPONENT
    DEFAULT_AUTOMATIC_RESET = false

    attr_reader :schema_version
    attr_reader :wild_policy
    attr_reader :trainer_policy
    attr_reader :unfusion_setting
    attr_reader :automatic_reset

    def initialize(wild_policy = DEFAULT_WILD_POLICY,
                   trainer_policy = DEFAULT_TRAINER_POLICY,
                   unfusion_setting = DEFAULT_UNFUSION_SETTING,
                   automatic_reset = DEFAULT_AUTOMATIC_RESET,
                   starter_policy = DEFAULT_STARTER_POLICY,
                   run_format = nil)
      raise ArgumentError, "Unknown run format" unless [nil, DOUBLES_FORMAT].include?(run_format)
      @schema_version = run_format == DOUBLES_FORMAT ? DOUBLES_SCHEMA_VERSION : SCHEMA_VERSION
      self.wild_policy = wild_policy
      self.trainer_policy = trainer_policy
      self.starter_policy = starter_policy
      self.unfusion_setting = unfusion_setting
      self.automatic_reset = automatic_reset
    end

    def wild_policy=(policy)
      @wild_policy = normalize_policy(policy, DEFAULT_WILD_POLICY)
    end

    def trainer_policy=(policy)
      @trainer_policy = normalize_policy(policy, DEFAULT_TRAINER_POLICY)
    end

    def starter_policy
      return @starter_policy || @wild_policy
    end

    def starter_policy=(policy)
      @starter_policy = normalize_policy(policy, DEFAULT_STARTER_POLICY)
    end

    def unfusion_setting=(setting)
      @unfusion_setting = normalize_value(
        setting,
        UNFUSION_SETTING_IDS,
        DEFAULT_UNFUSION_SETTING
      )
    end

    def automatic_reset=(value)
      @automatic_reset = value == true
    end

    def doubles?
      return @schema_version == DOUBLES_SCHEMA_VERSION
    end

    def current?
      return false if !SUPPORTED_SCHEMAS.include?(@schema_version)
      return false if !POLICY_IDS.include?(@wild_policy)
      return false if !POLICY_IDS.include?(@trainer_policy)
      return false if @schema_version >= SCHEMA_VERSION && !POLICY_IDS.include?(@starter_policy)
      return false if !UNFUSION_SETTING_IDS.include?(@unfusion_setting)
      return false if ![true, false].include?(@automatic_reset)
      return true
    end

    def to_h
      result = {
        :schema_version => @schema_version,
        :wild_policy => @wild_policy,
        :trainer_policy => @trainer_policy,
        :unfusion_setting => @unfusion_setting,
        :automatic_reset => @automatic_reset
      }
      result[:starter_policy] = starter_policy if @schema_version >= SCHEMA_VERSION
      result[:run_format] = DOUBLES_FORMAT if doubles?
      return result
    end

    def self.from(value)
      return value if value.is_a?(self) && value.current?
      if value.is_a?(self)
        raise ArgumentError, "the saved Ironmon configuration is incompatible"
      end
      if value.is_a?(Hash)
        wild_policy = value[:wild_policy] || value["wild_policy"]
        trainer_policy = value[:trainer_policy] || value["trainer_policy"]
        starter_policy = value[:starter_policy] || value["starter_policy"] || wild_policy
        schema_version = value[:schema_version] || value["schema_version"] || SCHEMA_VERSION
        if !SUPPORTED_SCHEMAS.include?(schema_version)
          raise ArgumentError, "the saved Ironmon configuration is incompatible"
        end
        unfusion_setting = value[:unfusion_setting] ||
                           value["unfusion_setting"]
        automatic_reset = if value.key?(:automatic_reset)
                            value[:automatic_reset]
                          else
                            value["automatic_reset"]
                          end
        format = value[:run_format] || value["run_format"]
        if (schema_version == DOUBLES_SCHEMA_VERSION && format != DOUBLES_FORMAT) ||
           (schema_version != DOUBLES_SCHEMA_VERSION && format)
          raise ArgumentError, "the saved Ironmon run format is incompatible"
        end
        result = new(wild_policy, trainer_policy, unfusion_setting,
                     automatic_reset, starter_policy, format)
        result.instance_variable_set(:@schema_version, schema_version)
        return result
      end
      return new
    end

    private

    def normalize_policy(policy, default_policy)
      return normalize_value(policy, POLICY_IDS, default_policy)
    end

    def normalize_value(value, allowed_values, default_value)
      allowed_values.each do |allowed_value|
        return allowed_value if value == allowed_value ||
                                value == allowed_value.to_s
      end
      return default_value
    end
  end

  def self.configuration
    return Configuration.new if !$PokemonGlobal
    stored = $PokemonGlobal.ironmon_configuration
    return Configuration.new if stored.nil?
    return stored if stored.is_a?(Configuration) && stored.current?
    raise ArgumentError, "the saved Ironmon configuration is incompatible"
  end

  def self.configuration=(value)
    return if !$PokemonGlobal
    $PokemonGlobal.ironmon_configuration = Configuration.from(value)
  end

  def self.experimental_doubles?
    return active? && configuration.doubles?
  end

  def self.doubles_recipe?(recipe)
    rules = recipe && recipe["configuration"]
    return rules.doubles? if rules.is_a?(Configuration)
    return false unless rules.is_a?(Hash)
    return (rules["schema_version"] || rules[:schema_version]) == Configuration::DOUBLES_SCHEMA_VERSION &&
      (rules["run_format"] || rules[:run_format]) == Configuration::DOUBLES_FORMAT
  end

  def self.configuration_snapshot
    return configuration.to_h
  end

  def self.remember_current_seed_for_reset
    @seed_to_avoid = if $PokemonGlobal
                       $PokemonGlobal.ironmon_seed
                     else
                       nil
                     end
  end

  def self.generate_run_seed
    seed = CombatPartners.prepared_reset_seed(@seed_to_avoid, current_generation_profile_id) if @seed_to_avoid && experimental_doubles?
    seed ||= rand(2_147_483_647)
    seed = rand(2_147_483_647) while seed == @seed_to_avoid
    @seed_to_avoid = nil
    return seed
  end
end
