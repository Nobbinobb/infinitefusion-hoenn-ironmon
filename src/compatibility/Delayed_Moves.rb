module Ironmon
  module DelayedMoves
    MOVE_LOCKS = {
      PBEffects::TwoTurnAttack => nil,
      PBEffects::HyperBeam => 0,
      PBEffects::Rollout => 0,
      PBEffects::Outrage => 0,
      PBEffects::Uproar => 0,
      PBEffects::Bide => 0
    }.freeze

    def pbUseMoveSimple(move_id, target = -1, move_index = -1, special_usage = true)
      return super if !@battle.futureSight || !special_usage || !usingMultiTurnAttack?
      return super if GameData::Move.get(move_id).function_code != "111"

      # The pending hit is independent of the battler's current locked move.
      attacker = pokemon
      locked_move = @currentMove
      locks = MOVE_LOCKS.keys.to_h { |effect| [effect, @effects[effect]] }
      MOVE_LOCKS.each { |effect, value| @effects[effect] = value }
      return super
    ensure
      if locks && pokemon.equal?(attacker) && !fainted?
        locks.each { |effect, value| @effects[effect] = value }
        @currentMove = locked_move
      end
    end
  end
end

PokeBattle_Battler.prepend(Ironmon::DelayedMoves)
