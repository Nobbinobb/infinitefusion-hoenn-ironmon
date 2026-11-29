#===============================================================================
# Ironmon completed-run battle boundaries
#===============================================================================

module Ironmon
  def self.with_defeat_start_over_suppressed(decision)
    previous = @defeat_start_over_suppressed
    failed = (doubles_battle_context || active?) && [2, 5].include?(decision)
    @defeat_start_over_suppressed = failed
    result = yield
    exhibition = doubles_battle_context && doubles_battle_context[:survived_exhibition]
    tracker_development_revive_player if failed && !exhibition && tracker_auto_revive_enabled?
    return result
  ensure
    @defeat_start_over_suppressed = previous
  end

  def self.defeat_start_over_suppressed?
    return @defeat_start_over_suppressed == true
  end
end

alias ironmon_failure_original_after_battle pbAfterBattle
def pbAfterBattle(decision, canLose)
  context = Ironmon.doubles_battle_context
  Ironmon.restore_doubles_exhibition_party if context && context[:restricted_party]
  result = Ironmon.with_defeat_start_over_suppressed(decision) do
    ironmon_failure_original_after_battle(decision, canLose)
  end
  Ironmon.discard_opening_battle_return(decision)
  if context && context[:settled]
    if context[:lost] || Ironmon.pivot_state.doubles_capture_queue.empty?
      Ironmon.finish_doubles_battle(context, decision)
    else
      # The battle's opaque transition viewport still covers the map during pbAfterBattle.
      context[:capture_decision] = decision
    end
  end
  return result
end

alias ironmon_failure_original_start_over pbStartOver
def pbStartOver(gameover = false)
  return if Ironmon.defeat_start_over_suppressed?
  return ironmon_failure_original_start_over(gameover)
end

alias ironmon_failure_original_wild_battle_core pbWildBattleCore
def pbWildBattleCore(*args)
  return Ironmon.blocked_battle_result if Ironmon.failed_run_locked?
  return Ironmon.with_statistics_battle_type(:wild) do
    Ironmon.with_doubles_battle(:wild) { ironmon_failure_original_wild_battle_core(*args) }
  end
end

alias ironmon_failure_original_trainer_battle_core pbTrainerBattleCore
def pbTrainerBattleCore(*args)
  return Ironmon.blocked_battle_result if Ironmon.failed_run_locked?
  return Ironmon.with_statistics_battle_type(:trainer) do
    Ironmon.with_doubles_battle(:trainer) do
      context = Ironmon.doubles_battle_context
      if context && !context[:restricted_party] && args.length <= 2
        setBattleRule("double") unless $PokemonTemp.battleRules["birdboss"]
      end
      ironmon_failure_original_trainer_battle_core(*args)
    end
  end
end
