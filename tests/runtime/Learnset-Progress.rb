module IronmonLearnsetProgressTests
  def self.check(pokemon, reached, total, next_level)
    snapshot = Ironmon.tracker_player_snapshot(pokemon, nil)
    actual = snapshot.fetch("learnset_progress")
    expected = { "learned_moves" => reached, "maximum_moves" => total,
                 "next_move_level" => next_level }
    raise "Expected #{expected.inspect}, got #{actual.inspect}" unless actual == expected
    return snapshot
  end

  def self.test_offers
    pokemon = Pokemon.new(:BULBASAUR, 5, nil, false)
    # A runner can arrive with a full moveset and no history for this species.
    pokemon.moves.replace([:TACKLE, :GROWL, :LEECHSEED, :VINEWHIP].map { |id| Pokemon::Move.new(id) })
    schedule = [[1, :SCRATCH], [1, :BITE], [1, :EMBER], [1, :WATERGUN],
                [6, :QUICKATTACK], [6, :TAILWHIP], [7, :THUNDERBOLT], [7, :BITE]]
    pokemon.define_singleton_method(:getMoveList) { schedule }
    check(pokemon, 4, 7, 6)

    # Exercise the game's move-learning code with only the UI answers scripted.
    answers = [false, true, false, true, true]
    battle = PokeBattle_Battle.allocate
    battle.define_singleton_method(:pbParty) { |_side| [pokemon] }
    battle.define_singleton_method(:pbFindBattler) { |_index| nil }
    battle.define_singleton_method(:pbDisplayPaused) { |_message| }
    battle.define_singleton_method(:pbDisplay) { |_message| }
    battle.define_singleton_method(:pbDisplayConfirm) do |_message|
      raise "Unexpected prompt" if answers.empty?
      answers.shift
    end
    scene = Object.new
    scene.define_singleton_method(:pbForgetMove) { |_pokemon, _move| 0 }
    battle.instance_variable_set(:@scene, scene)
    pokemon.level = 6
    battle.pbLearnMove(0, :QUICKATTACK)
    battle.pbLearnMove(0, :TAILWHIP)
    raise "Declined moves entered history" unless pokemon.learned_moves.empty?
    snapshot = check(pokemon, 6, 7, 7)
    raise "Declined moves were revealed" unless snapshot.fetch("level_up_moves").empty?

    pokemon.level = 7
    battle.pbLearnMove(0, :THUNDERBOLT)
    raise "Move was not learned" unless pokemon.learned_moves.include?(:THUNDERBOLT)
    check(pokemon, 7, 7, nil)
    # Switching learnsets at the same level must recompute the fraction.
    schedule.replace([[1, :BITE], [10, :THUNDERBOLT]])
    check(pokemon, 1, 2, 10)
  end

  def self.test_generated_learnsets
    $PokemonGlobal.ironmon_mode = true
    $PokemonGlobal.ironmon_seed = 123456
    Ironmon.instance_variable_set(:@move_access_randomization_ready, true)
    [:BULBASAUR, :B1H4].each do |species|
      pokemon = Pokemon.new(species, 5, nil, false)
      schedule = pokemon.getMoveList
      total = schedule.map(&:last).uniq.length
      levels = schedule.map(&:first).uniq.sort
      raise "Expected starting and later offers" unless levels.first <= 5 && levels.last > 5
      [5, levels.find { |level| level > 5 }, levels.last].each do |level|
        pokemon.level = level
        reached = schedule.select { |entry| entry.first <= level }.map(&:last).uniq
        check(pokemon, reached.length, total, levels.find { |next_level| next_level > level })
      end
    end
  end

  def self.run
    previous_global = $PokemonGlobal
    previous = {}
    [:@move_access_randomization_ready, :@move_access_generator, :@move_access_generator_seed].each do |name|
      previous[name] = Ironmon.instance_variable_get(name)
    end
    $PokemonGlobal = PokemonGlobalMetadata.new
    test_offers
    test_generated_learnsets
  ensure
    $PokemonGlobal = previous_global
    previous.each { |name, value| Ironmon.instance_variable_set(name, value) }
  end
end

IronmonLearnsetProgressTests.run
