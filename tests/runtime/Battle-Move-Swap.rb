module IronmonBattleMoveSwapTests
  def self.run
    # Use different PP and PP Up counts so a swap of IDs alone cannot pass.
    native_moves = [:TACKLE, :GROWL, :QUICKATTACK].map { |id| Pokemon::Move.new(id) }
    native_moves[0].ppup = 2
    native_moves[0].pp = 3
    party = Struct.new(:moves).new(native_moves.dup)
    battle = PokeBattle_Battle.allocate
    battle.choices = [[:UseItem, :ETHER, 1, 0], [], [], [:UseItem, :ETHER, 1, 0]]
    battle.define_singleton_method(:pbOwnedByPlayer?) { |index| index.even? }
    battler = PokeBattle_Battler.allocate
    battler.instance_variable_set(:@pokemon, party)
    battler.instance_variable_set(:@effects, [])
    battler.pokemonIndex = 1
    original = native_moves.map { |move| PokeBattle_Move.from_pokemon_move(battle, move) }
    battler.moves = original.dup
    Ironmon.swap_battle_moves(battle, battler, 0, 2)
    raise "Battle move objects lost" unless battler.moves == original.reverse
    raise "Party moves failed to follow" unless party.moves == native_moves.reverse
    raise "Move PP lost" unless battler.moves[2].pp == 3 && party.moves[2].ppup == 2
    raise "Queued Ether lost its target" unless battle.choices[0][3] == 2 && battle.choices[3][3] == 0
    battler.effects[PBEffects::Transform] = true
    Ironmon.swap_battle_moves(battle, battler, 0, 2)
    raise "Transformed moves failed to reorder" unless battler.moves == original
    raise "Transformed order escaped into the party" unless party.moves == native_moves.reverse && battle.choices[0][3] == 2
  end
end

IronmonBattleMoveSwapTests.run
