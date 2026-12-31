#===============================================================================
# Ironmon map-scene integration
#===============================================================================

class Scene_Map
  attr_writer :checkpoint_reveal_frames

  alias ironmon_original_spriteset spriteset
  def spriteset
    return nil if !@spritesets
    return ironmon_original_spriteset
  end

  alias ironmon_original_create_spritesets createSpritesets
  def createSpritesets
    Ironmon.pause_tracker_obtainability_for_map
    Ironmon.patch_woods_adaptive_machine_reward($game_map.map_id, $game_map) if $game_map
    ironmon_original_create_spritesets
    Ironmon.refresh_pending_static_events
  end

  def consume_checkpoint_reveal_frames
    reveal = @checkpoint_reveal_frames
    @checkpoint_reveal_frames = nil
    return reveal
  end

  alias ironmon_original_update update
  def update
    return if !$scene.equal?(self)
    return if Ironmon.finish_queued_early_game_loss_reset
    return if Ironmon.show_pending_reset_notice
    return if Ironmon.handle_seed_import
    return if Ironmon.handle_reset_hotkey
    if Ironmon.failed_run_locked? && pbMapInterpreterRunning?
      return ironmon_original_update
    end
    return if Ironmon.handle_failed_run_state
    if Ironmon.active?
      Ironmon.enforce_party_limit
      return if Ironmon.experimental_doubles? && Ironmon.resume_doubles_transitions
      pending = Ironmon.pivot_state.pending_pivot
      if pending
        Ironmon.resolve_pending_pivot(pending[:acquisition_id])
        return
      end
      return if !pbMapInterpreterRunning? && Ironmon.resume_adaptive_machine_offer
    end
    result = ironmon_original_update
    if Ironmon.active?
      starter_map = $scene.equal?(self) && $game_map && $game_map.map_id == Ironmon::STARTER_ENCOUNTER_MAP_ID &&
        $Trainer && $Trainer.party.empty? && !pbMapInterpreterRunning? && !Ironmon::SpeedTransitions.active?
      preparing_partners = starter_map && Ironmon::CombatPartners.advance_opening_preparation(
        $PokemonGlobal.ironmon_seed, Ironmon.active_generation_profile_id
      )
      if !preparing_partners && !Ironmon.tracker_obtainability_game_work_pending? && Ironmon.player_fusion_preparation_safe?
        Ironmon.advance_player_fusion_pairing
        if starter_map
          Ironmon.advance_opening_reset_preparation
        elsif $scene.equal?(self)
          Ironmon.advance_idle_reset_recipes
        end
      end
    end
    Ironmon.mark_tracker_obtainability_map_ready(self)
    Ironmon::Cosmetics.check_milestones if defined?(Ironmon::Cosmetics)
    Ironmon::Cosmetics.show_notice if defined?(Ironmon::Cosmetics)
    return result
  end
end

class Game_Player
  alias ironmon_failure_original_update_command_new update_command_new
  def update_command_new
    return if Ironmon.failed_run_locked?
    return ironmon_failure_original_update_command_new
  end

  alias ironmon_failure_original_update_event_triggering update_event_triggering
  def update_event_triggering
    return if Ironmon.failed_run_locked?
    return ironmon_failure_original_update_event_triggering
  end
end
