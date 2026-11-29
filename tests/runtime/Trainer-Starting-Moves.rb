module IronmonTrainerStartingMovesTests
  StoryTeam = Struct.new(:trainerType, :trainerName, :currentTeam)

  def self.run(recipe)
    random_trainers = $game_switches[SWITCH_RANDOM_TRAINERS]
    first_rival = $game_switches[SWITCH_FIRST_RIVAL_BATTLE]
    $game_switches[SWITCH_RANDOM_TRAINERS] = true
    $game_switches[SWITCH_FIRST_RIVAL_BATTLE] = false
    check_scripted_trainer
    check_catalog_trainer(recipe)
    check_scaled_doubles_partner(recipe)
  ensure
    $game_switches[SWITCH_RANDOM_TRAINERS] = random_trainers
    $game_switches[SWITCH_FIRST_RIVAL_BATTLE] = first_rival
  end

  def self.check_scripted_trainer
    source = Ironmon.mark_persistent_trainer_species(Pokemon.new(:CHINGLING, 3))
    original = source.moves.map(&:id)
    expected = Pokemon.new(source.species, 4).moves.map(&:id)
    raise "Chingling must learn a new move at level four" if original == expected

    team = StoryTeam.new(:YOUNGSTER, "Scaling", [source])
    preview = Ironmon.tracker_preview_story_party(team).fetch(0)
    trainer = NPCTrainer.new(team.trainerName, team.trainerType)
    trainer.party = Ironmon.trainer_battle_party(team.currentTeam,
      [:custom, team.trainerType, team.trainerName])
    Events.onTrainerPartyLoad.trigger(nil, trainer)
    pokemon = trainer.party.fetch(0)
    raise "Scripted trainer used the pre-scaling set" unless pokemon.level == 4 && pokemon.moves.map(&:id) == expected
    raise "Story lookup disagrees with the trainer" unless preview.values_at("level", "move_ids") == [4, expected.map(&:to_s)]
    raise "Preview or battle changed the persistent team" unless source.level == 3 && source.moves.map(&:id) == original
  end

  def self.check_catalog_trainer(recipe)
    data = GameData::Trainer.get(:BUGCATCHER, "Rick")
    slot = data.pokemon.index { |member| member[:species].to_s.include?("/") }
    raise "Rick must have an authored fusion alias" unless slot
    trainer = pbLoadTrainer(*data.id)
    Events.onTrainerPartyLoad.trigger(nil, trainer)
    actual = trainer.party.fetch(slot)
    [true, false].each do |active|
      context = recipe.merge("active_run" => active, "run_id" => $PokemonGlobal.ironmon_run_id)
      generator = Ironmon.tracker_area_species_generator(context, :trainer)
      row = Ironmon.tracker_area_trainer_party(data, context, generator).fetch(slot)
      moves = Ironmon.tracker_area_trainer_moves(row["species"], row["level"], data.pokemon[slot], context)
      expected = [actual.species, actual.level, actual.moves.map { |move| move.id.to_s }]
      raise "Trainer lookup disagrees with battle (active=#{active})" unless [row["species"].id, row["level"], moves.map { |move| move["id"] }] == expected
    end
  end

  def self.check_scaled_doubles_partner(recipe)
    previous_configuration = $PokemonGlobal.ironmon_configuration
    previous_party = $Trainer.party
    $PokemonGlobal.ironmon_configuration = Ironmon::Configuration.new(
      :normal_only, :normal_only, :random_component, false, :normal_only, Ironmon::Configuration::DOUBLES_FORMAT
    )
    $Trainer.party = [Pokemon.new(:MAGIKARP, 5), Pokemon.new(:EEVEE, 5)]
    entry = Ironmon.tracker_area_catalog.flat_map { |area| area["trainers"] }.
      find { |trainer| trainer["battle_kind"] == "rival" && trainer["story_stage"] == 1 }
    anchor = Ironmon.combat_partner_species(:CHINGLING)
    source = Ironmon.mark_persistent_trainer_species(Pokemon.new(anchor, 3))
    team = StoryTeam.new(entry["trainer_type"].to_sym, entry["trainer_name"], [source])
    preview = Ironmon.tracker_preview_story_party(team)
    trainer = NPCTrainer.new(team.trainerName, team.trainerType)
    trainer.party = Ironmon.trainer_battle_party(team.currentTeam, [:custom, team.trainerType, team.trainerName])
    Events.onTrainerPartyLoad.trigger(nil, trainer)
    battle = Ironmon.with_doubles_battle(:trainer) do
      PokeBattle_Battle.new(nil, $Trainer.party, trainer.party, [$Trainer], [trainer])
    end

    partner = battle.pbParty(1).fetch(1)
    moves = partner.moves.map(&:id)
    expected = Pokemon.new(:CHINGLING, 4).moves.map(&:id)
    raise "The doubles partner needs its own four level-4 moves" unless partner.species == :CHINGLING &&
      partner.level == 4 && moves == expected && moves.length == 4 && moves != Pokemon.new(:CHINGLING, 3).moves.map(&:id)
    context = recipe.merge("configuration" => Ironmon.configuration_snapshot,
      "story_trainer_previews" => { entry["entry_id"] => preview })
    [false, true].each do |archived|
      row = Ironmon.tracker_area_story_trainer_entry(entry, context, {}, true, archived, false, true).fetch("party").fetch(1)
      raise "Doubles trainer lookup disagrees with battle (archived=#{archived})" unless
        row.values_at("species_id", "level") == ["CHINGLING:0", 4] && row.fetch("moves").map { |move| move["id"] } == moves.map(&:to_s)
    end
  ensure
    $Trainer.party = previous_party
    $PokemonGlobal.ironmon_configuration = previous_configuration
  end
end
