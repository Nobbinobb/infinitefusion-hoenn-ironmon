#===============================================================================
# Ironmon core
#===============================================================================

module Ironmon
  VERSION = "0.10.2"
  RUN_FORMAT_VERSION = 2
  RUN_HISTORY_FORMAT = 1
  INCOMPATIBLE_RUN_MESSAGE = "This Ironmon run uses an incompatible fusion generator. Start a new Ironmon save, or open the run with its original game and tracker.".freeze
  SUPPORTED_GAME_VERSION = "6.9.1".freeze
  SUPPORTED_HOENN_VERSION = "1.3.2".freeze
  RESET_KEY = Input::F7
  FULL_RANDOM_BST_RANGE = 999
  TRAINER_CUSTOM_SPRITES_SWITCH = 600

  @skip_next_mode_selection = false
  @reset_in_progress = false
  @static_refresh_pending = false
  @reset_save_slot = nil
  @reset_transaction = nil
  @reset_notice = nil
  @seed_to_avoid = nil

  def self.active?
    return false if !$PokemonGlobal
    is_active = $PokemonGlobal.ironmon_mode == true
    configuration if is_active
    return is_active
  end

  def self.mode_available?
    return true
  end

  def self.randomized_mode_available?
    return true if Settings::KANTO
    return !!($Trainer && $Trainer.new_game_plus_unlocked)
  end

  def self.compatible?
    return false if !defined?(Settings::HOENN) || !Settings::HOENN
    return false if !defined?(Settings::HOENN_VERSION_NUMBER) || !defined?(Settings::GAME_VERSION_NUMBER)
    return Settings::HOENN_VERSION_NUMBER == SUPPORTED_HOENN_VERSION &&
      Settings::GAME_VERSION_NUMBER == SUPPORTED_GAME_VERSION
  end

  def self.check_compatibility
    return true if compatible?
    game_version = if defined?(Settings::GAME_VERSION_NUMBER)
                     Settings::GAME_VERSION_NUMBER
                   else
                     "unknown"
                   end
    hoenn_version = defined?(Settings::HOENN_VERSION_NUMBER) ? Settings::HOENN_VERSION_NUMBER : "unknown"
    echoln "Ironmon #{VERSION} warning: unsupported game (Hoenn #{hoenn_version}, engine #{game_version}). Expected Hoenn #{SUPPORTED_HOENN_VERSION} with engine #{SUPPORTED_GAME_VERSION}."
    return false
  end

  def self.consume_mode_selection_skip
    return false if !@skip_next_mode_selection
    @skip_next_mode_selection = false
    return true
  end
end

class PokemonGlobalMetadata
  attr_accessor :ironmon_mode
  attr_accessor :ironmon_run_format_version
  attr_accessor :ironmon_seed
  attr_accessor :ironmon_checkpoint_id
  attr_accessor :ironmon_configuration
  attr_accessor :ironmon_generation_profile_id
  attr_accessor :ironmon_custom_fusion_pool_version
  attr_accessor :ironmon_custom_fusion_pool_size
  attr_accessor :ironmon_custom_fusion_pool_fingerprint
  attr_accessor :ironmon_species_generator_version
  attr_accessor :ironmon_ability_generator_version
  attr_accessor :ironmon_ability_pool_size
  attr_accessor :ironmon_ability_pool_fingerprint
  attr_accessor :ironmon_base_stat_generator_version
  attr_accessor :ironmon_base_stat_source_fingerprint
  attr_accessor :ironmon_evolution_generator_version
  attr_accessor :ironmon_evolution_rules_version
  attr_accessor :ironmon_evolution_source_fingerprint
  attr_accessor :ironmon_evolution_taxonomy_fingerprint
  attr_accessor :ironmon_evolution_method_fingerprint
  attr_accessor :ironmon_evolution_target_fingerprint
  attr_accessor :ironmon_evolution_base_stat_generator_version
  attr_accessor :ironmon_evolution_base_stat_source_fingerprint
  attr_accessor :ironmon_evolution_fusion_generator_version
  attr_accessor :ironmon_evolution_fusion_rules_version
  attr_accessor :ironmon_evolution_fusion_target_pool_version
  attr_accessor :ironmon_evolution_fusion_target_pool_size
  attr_accessor :ironmon_evolution_fusion_target_pool_fingerprint
  attr_accessor :ironmon_move_access_generator_version
  attr_accessor :ironmon_move_pool_size
  attr_accessor :ironmon_move_pool_fingerprint
  attr_accessor :ironmon_move_contextual_restriction_fingerprint
  attr_accessor :ironmon_move_source_fingerprint
  attr_accessor :ironmon_egg_move_source_fingerprint
  attr_accessor :ironmon_tm_roster_size
  attr_accessor :ironmon_tm_roster_fingerprint
  attr_accessor :ironmon_tm_source_fingerprint
  attr_accessor :ironmon_tr_roster_size
  attr_accessor :ironmon_tr_roster_fingerprint
  attr_accessor :ironmon_tr_source_fingerprint
  attr_accessor :ironmon_tutor_catalog_size
  attr_accessor :ironmon_tutor_catalog_fingerprint
  attr_accessor :ironmon_tutor_source_fingerprint
  attr_accessor :ironmon_fusion_tutor_regular_catalog_size
  attr_accessor :ironmon_fusion_tutor_legendary_catalog_size
  attr_accessor :ironmon_fusion_tutor_catalog_fingerprint
  attr_accessor :ironmon_fusion_tutor_source_fingerprint
  attr_accessor :ironmon_wild_species_map
  attr_accessor :ironmon_trainer_species_map
  attr_accessor :ironmon_gym_leader_teams
  attr_accessor :ironmon_story_trainer_parties
  attr_accessor :ironmon_pivot_state
  attr_accessor :ironmon_run_id
  attr_accessor :ironmon_tracker_sequence
  attr_accessor :ironmon_tracker_active_run_preparation_run_id
  attr_accessor :ironmon_run_result
  attr_accessor :ironmon_run_ledger
  attr_accessor :ironmon_item_generator_version
  attr_accessor :ironmon_item_pool_rules_version
  attr_accessor :ironmon_item_ground_pool_size
  attr_accessor :ironmon_item_ground_pool_fingerprint
  attr_accessor :ironmon_item_tm_pool_size
  attr_accessor :ironmon_item_tm_pool_fingerprint
  attr_accessor :ironmon_item_result_ban_fingerprint
  attr_accessor :ironmon_item_shop_policy_version
  attr_accessor :ironmon_first_rival_heal_applied
  attr_accessor :ironmon_starter_item_reward_applied
  attr_accessor :ironmon_starter_species
  attr_accessor :ironmon_rival_lab_decision
end

class Pokemon
  attr_accessor :ironmon_fusion_origin
  attr_accessor :ironmon_transformation_right
  attr_accessor :ironmon_party_exclusion
end

Ironmon.check_compatibility
