source_root = ENV.fetch("IRONMON_SMOKE_SOURCE_ROOT").tr("\\", "/")
output_root = ENV.fetch("IRONMON_SMOKE_OUTPUT_ROOT").tr("\\", "/")
$ironmon_story_lookup_output = output_root
begin
  module System
    def self.data_directory
      return File.join($ironmon_story_lookup_output, "userdata")
    end
  end
  Dir.mkdir(System.data_directory) if !Dir.exist?(System.data_directory)
  load File.join(source_root, "tools/generation/Script-Loader.rb")
  IronmonScriptLoader.load_directory("Data/Scripts", [/\A(?:997|998|999)/])
  IronmonScriptLoader.load_manifest(File.join(source_root, "src"), File.join(source_root, "src/load_order.json"), false)
  Ironmon.send(:remove_const, :TRACKER_PORT)
  Ironmon.const_set(:TRACKER_PORT, 0)
  Game.initialize
  SaveData.initialize_bootup_values
  SaveData.load_new_game_values
  Game.load_custom_sprites_list_cache
  initialize_alt_sprite_substitutions
  Ironmon.activate_run_generation_profile(Ironmon.current_generation_profile_id)
  load File.join(source_root, "tests/runtime/Story-Trainers.rb")
  IronmonStoryTrainerRuntimeTests.test_live_fusion_lookup(output_root)
  $ironmon_area_progress_test_output_path = File.join(output_root, "area-progress.txt")
  load File.join(source_root, "tests/runtime/Area-Progress.rb")
  $PokemonGlobal.ironmon_mode = true
  $PokemonGlobal.ironmon_seed = 912
  $PokemonGlobal.ironmon_configuration = Ironmon::Configuration.new(:normal_only, :normal_only)
  $PokemonGlobal.ironmon_species_generator_version = Ironmon::SpeciesGenerator::SCHEMA_VERSION
  raise Ironmon.ability_randomization_error_message unless Ironmon.prepare_ability_randomization
  raise Ironmon.move_access_randomization_error_message unless Ironmon.prepare_move_access_randomization
  $game_map ||= Game_Map.new
  $game_map.setup(5)
  load File.join(source_root, "tests/runtime/Area-Encounter-Battle-Sets.rb")
  recipe = {
    "seed" => $PokemonGlobal.ironmon_seed, "generation_profile_id" => Ironmon.current_generation_profile_id,
    "configuration" => Ironmon.configuration_snapshot, "species_generator_version" => $PokemonGlobal.ironmon_species_generator_version,
    "ability_generator_version" => $PokemonGlobal.ironmon_ability_generator_version,
    "move_access_generator_version" => $PokemonGlobal.ironmon_move_access_generator_version,
    "move_source_fingerprint" => $PokemonGlobal.ironmon_move_source_fingerprint
  }
  IronmonAreaEncounterBattleSetsTests.run(recipe)
  load File.join(source_root, "tests/runtime/Trainer-Starting-Moves.rb")
  IronmonTrainerStartingMovesTests.run(recipe)
  File.binwrite(File.join(output_root, "result.txt"), "Passed story trainer live/archive lookup and area-progress regressions.\n")
  exit!(0)
rescue Exception => error
  File.binwrite(File.join(output_root, "result.txt"), "#{error.class}: #{error.message}\n#{error.backtrace.join("\n")}")
  exit!(1)
end
