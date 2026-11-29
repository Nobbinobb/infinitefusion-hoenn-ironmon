module IronmonRunFormatCutoffTests
  def self.expect_rejection
    yield
    raise "A pre-cut Ironmon run passed the load gate."
  rescue Ironmon::GenerationProfileUnavailable => error
    raise unless error.message == Ironmon::INCOMPATIBLE_RUN_MESSAGE
  end

  def self.check_save_gates
    original = $PokemonGlobal
    global = PokemonGlobalMetadata.new
    data = { :global_metadata => global }
    raise if Ironmon.saved_ironmon?(data)
    global.ironmon_mode = true
    global.ironmon_run_ledger = Ironmon.default_run_ledger
    expect_rejection { Game.load(data) }
    expect_rejection { Ironmon.with_checkpoint_reset_load { Ironmon.prepare_generation_profile_load(data) } }
    global.ironmon_run_format_version = Ironmon::RUN_FORMAT_VERSION
    Ironmon.validate_run_save_format!(data)
    Ironmon.with_checkpoint_reset_load { Ironmon.prepare_generation_profile_load(data) }
    current_recipe = { "schema_version" => Ironmon::RUN_FORMAT_VERSION,
      "player_fusion_generator" => { "version" => Ironmon::GenerationProfile::PLAYER_FUSION_VERSION },
      "run_id" => "cutoff-test", "result" => "lost" }
    $PokemonGlobal = global
    global.ironmon_run_ledger["last_completed_recipe"] = current_recipe
    raise unless Ironmon.tracker_recoverable_completed_run_recipe == current_recipe
    [current_recipe.merge("schema_version" => 1),
      current_recipe.merge("player_fusion_generator" => { "version" => 2 })].each do |legacy_recipe|
      global.ironmon_run_ledger["last_completed_recipe"] = legacy_recipe
      raise if Ironmon.tracker_recoverable_completed_run_recipe
      begin
        Ironmon.tracker_validate_completed_recipe(legacy_recipe, "cutoff-test")
        raise "An old recipe was accepted for deterministic lookup."
      rescue Ironmon::TrackerLookupError => error
        raise unless error.code == "invalid_recipe"
      end
    end
  ensure
    $PokemonGlobal = original
  end

  def self.check_journal
    directory = File.join(System.data_directory, "cutoff-journal", Ironmon::GameplayCollection.uuid)
    journal = Ironmon::GameplayCollection::Journal.new(directory)
    journal.instance_variable_get(:@state).delete("run_history_format")
    journal.instance_variable_get(:@current).delete("run_history_format")
    journal.bind_runtime_context("attempt_bindings", { "old" => "old-attempt" })
    journal.append({ "payload" => {} })
    journal.close
    journal = Ironmon::GameplayCollection::Journal.new(directory)
    raise if journal.runtime_context("attempt_bindings")
    batch = Ironmon::GameplayCollection.decode(journal.next_batch.fetch("json"))
    raise unless batch.fetch("run_history_format") == 0
    raise if batch.fetch("stream_id") == journal.stream_id
    raise unless journal.instance_variable_get(:@current)["run_history_format"] == Ironmon::RUN_HISTORY_FORMAT
  ensure
    journal.close if journal
  end
end

IronmonRunFormatCutoffTests.check_save_gates
IronmonRunFormatCutoffTests.check_journal
