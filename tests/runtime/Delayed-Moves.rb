module IronmonDelayedMoveRuntimeTests
  class Scene < PokeBattle_DebugSceneNoLogging
    def pbHitAndHPLossAnimation(*); end
  end

  def self.check(move, lock, duration, current_move = nil)
    attacker = Pokemon.new(:KABUTO, 15, nil, false)
    defender = Pokemon.new(:BLASTOISE, 50, nil, false)
    scene = Scene.new
    battle = PokeBattle_Battle.new(scene, [defender], [attacker], nil, nil)
    battle.internalBattle = false
    battle.expGain = false
    battle.define_singleton_method(:pbOwnedByPlayer?) { |index| index.even? }
    random = Random.new(19811)
    battle.define_singleton_method(:pbRandom) { |maximum| random.rand(maximum) }
    [defender, attacker].each_with_index do |pokemon, index|
      battler = PokeBattle_Battler.new(battle, index)
      battler.pbInitialize(pokemon, 0)
      battler.define_singleton_method(:checkChallengesAfterTurn) { nil }
      battle.positions[index] = PokeBattle_ActivePosition.new
      battle.battlers[index] = battler
      battle.successStates[index] = PokeBattle_SuccessState.new
      battle.choices[index] = [:None, 0, nil, -1, 0]
    end
    battle.pbCalculatePriority(true)
    scene.pbStartBattle(battle)

    user = battle.battlers[1]
    target = battle.battlers[0]
    user.effects[lock] = duration
    user.currentMove = current_move
    position = battle.positions[0]
    position.effects[PBEffects::FutureSightCounter] = 1
    position.effects[PBEffects::FutureSightMove] = move
    position.effects[PBEffects::FutureSightUserIndex] = 1
    position.effects[PBEffects::FutureSightUserPartyIndex] = 0

    hp = target.hp
    battle.pbEORUseFutureSight(position, 0)
    raise "#{move} did not hit during a move lock" unless target.hp < hp
    raise "#{move} changed an active move lock" unless user.effects[lock] == duration && user.currentMove == current_move
    raise "#{move} remained queued after impact" unless position.effects[PBEffects::FutureSightCounter] == 0
  end
end

IronmonDelayedMoveRuntimeTests.check(:DOOMDESIRE, PBEffects::HyperBeam, 1)
IronmonDelayedMoveRuntimeTests.check(:FUTURESIGHT, PBEffects::TwoTurnAttack, :ICEBURN, :ICEBURN)
