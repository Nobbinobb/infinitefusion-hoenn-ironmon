module IronmonRunTransitionRuntimeTests
  OUTPUT_PATH = $ironmon_run_transition_test_output_path.to_s

  def self.assert(condition, message)
    raise "Run-transition runtime test failed: #{message}" if !condition
  end

  def self.ledger_fixture
    ledger = Ironmon.default_run_ledger
    ledger["next_attempt_number"] = 5
    ledger["attempts_started"] = 4
    ledger["attempts_lost"] = 1
    ledger["attempts_won"] = 1
    ledger["attempts_abandoned"] = 1
    ledger["current_attempt"] = {
      "attempt_number" => 4,
      "run_id" => "run-four",
      "seed" => 44,
      "result" => "active",
      "active_seconds" => 12.5,
      "statistics" => nil
    }
    return ledger
  end

  def self.test_ledger_completion_staging
    ledger = ledger_fixture
    recipe = {
      "run_id" => "run-four",
      "result" => "abandoned",
      "statistics" => {
        "result" => "active",
        "active_seconds" => 0.0,
        "attempts_lost" => 0,
        "attempts_won" => 0,
        "attempts_abandoned" => 0
      }
    }
    staged = Ironmon.stage_run_ledger_completion(
      ledger, :abandoned, recipe
    )
    assert(
      ledger["current_attempt"]["result"] == "active",
      "completion staging does not mutate the live ledger"
    )
    assert(
      staged["current_attempt"]["result"] == "abandoned" &&
        staged["attempts_abandoned"] == 2,
      "completion staging archives and counts the attempt once"
    )
    statistics = staged["last_completed_recipe"]["statistics"]
    assert(
      statistics["result"] == "abandoned" &&
        statistics["active_seconds"] == 12.5 &&
        statistics["attempts_abandoned"] == 2,
      "the staged recipe reflects the committed ledger"
    )
  end

  def self.test_active_attempt_does_not_recover_completed_recipe
    with_active_run_runtime do
      ledger = ledger_fixture
      completed_recipe = {
        "run_id" => "run-three", "result" => "lost",
        "schema_version" => Ironmon::RUN_FORMAT_VERSION,
        "player_fusion_generator" => { "version" => Ironmon::GenerationProfile::PLAYER_FUSION_VERSION }
      }
      ledger["last_completed_recipe"] = completed_recipe
      $PokemonGlobal.ironmon_run_ledger = ledger
      assert(
        Ironmon.tracker_recoverable_completed_run_recipe.nil?,
        "an active attempt does not masquerade as the prior completed run"
      )
      ledger["current_attempt"] = nil
      assert(
        Ironmon.tracker_recoverable_completed_run_recipe == completed_recipe,
        "a completed recipe remains recoverable when no attempt is active"
      )
    end
  end

  def self.test_active_run_preparation_boundary
    with_active_run_runtime do
      $PokemonGlobal.ironmon_run_ledger = ledger_fixture
      $PokemonGlobal.ironmon_tracker_active_run_preparation_run_id = nil
      assert(
        !Ironmon.tracker_active_run_preparation_ready?,
        "an unset run marker cannot inherit stale story progression"
      )
      assert(
        Ironmon.tracker_active_fusion_assignment_recipe.nil?,
        "fusion assignment preparation is absent before the rival victory"
      )
      $PokemonGlobal.ironmon_tracker_active_run_preparation_run_id = "run-four"
      assert(
        Ironmon.tracker_active_run_preparation_ready?,
        "background preparation becomes ready after the first rival victory"
      )
      $PokemonGlobal.ironmon_seed = 44
      profile_id = Ironmon.current_generation_profile_id
      $PokemonGlobal.ironmon_run_ledger["current_attempt"]["generation_profile_id"] = profile_id
      $PokemonGlobal.ironmon_generation_profile_id = profile_id
      Ironmon.evolution_metadata_values.each do |key, value|
        setter = "#{key}="
        $PokemonGlobal.send(setter, value) if $PokemonGlobal.respond_to?(setter)
      end
      $PokemonGlobal.ironmon_base_stat_generator_version =
        Ironmon::BaseStatGenerator::SCHEMA_VERSION
      original_index = Ironmon.method(:fusion_predecessor_index)
      begin
        Ironmon.define_singleton_method(:fusion_predecessor_index) do |*_arguments|
          raise "The rival notification must not build the predecessor index"
        end
        assignments = Ironmon.tracker_active_fusion_assignment_recipe
        assert(
          assignments && assignments["packed_custom_fusion_pool"] ==
            [Ironmon.custom_fusion_pool_service.packed_pool_membership].pack("m0"),
          "the first-rival recipe reuses exact starter-pool membership " +
            "without constructing a full predecessor index"
        )
      ensure
        Ironmon.define_singleton_method(:fusion_predecessor_index, original_index)
      end
      $PokemonGlobal.ironmon_tracker_active_run_preparation_run_id = "old-run"
      assert(
        !Ironmon.tracker_active_run_preparation_ready?,
        "a new attempt cannot inherit another run's preparation marker"
      )
      $PokemonGlobal.ironmon_tracker_active_run_preparation_run_id = "run-four"
      $PokemonGlobal.ironmon_run_ledger = Ironmon.default_run_ledger
      Ironmon.begin_run_attempt(123)
      assert(
        !Ironmon.tracker_active_run_preparation_ready?,
        "beginning an attempt clears preparation inherited from the prior run"
      )
    end
  end

  def self.with_active_run_runtime
    original_global = $PokemonGlobal
    original_switches = $game_switches
    original_profile_id = Ironmon.run_generation_profile_id
    $PokemonGlobal = PokemonGlobalMetadata.new
    $PokemonGlobal.ironmon_mode = true
    $PokemonGlobal.ironmon_run_format_version = Ironmon::RUN_FORMAT_VERSION
    $PokemonGlobal.ironmon_configuration = Ironmon::Configuration.new
    $game_switches = []
    return yield
  ensure
    Ironmon.deactivate_run_generation_profile
    $PokemonGlobal = original_global
    $game_switches = original_switches
    Ironmon.activate_run_generation_profile(original_profile_id) if
      original_profile_id
  end

  def self.with_lookup_preparation_runtime
    with_active_run_runtime do
      original_connection = Ironmon.method(:tracker_connection)
      original_state = Ironmon.method(:tracker_current_state)
      original_work_due = Ironmon.method(:tracker_obtainability_work_due?)
      original_scene = $scene
      variables = [:tracker_obtainability_services, :tracker_obtainability_last_work_at, :tracker_battle_id,
                   :tracker_obtainability_ready_scene, :reset_in_progress,
                   :tracker_seed_import_pending, :main_menu_open,
                   :management_screen_state, :game_management_request,
                   :tracker_area_fusion_work, :tracker_wild_occurrence_work]
      originals = {}
      variables.each do |name|
        originals[name] = Ironmon.instance_variable_get("@#{name}")
        Ironmon.instance_variable_set("@#{name}", nil)
      end
      $PokemonGlobal.ironmon_run_ledger = ledger_fixture
      $PokemonGlobal.ironmon_seed = 44
      $PokemonGlobal.ironmon_run_id = "run-four"
      $PokemonGlobal.ironmon_species_generator_version = Ironmon::SpeciesGenerator::SCHEMA_VERSION
      $PokemonGlobal.ironmon_generation_profile_id =
        Ironmon.current_generation_profile_id
      $PokemonGlobal.ironmon_run_ledger["current_attempt"]["generation_profile_id"] =
        $PokemonGlobal.ironmon_generation_profile_id
      Ironmon.evolution_metadata_values.each do |key, value|
        setter = "#{key}="
        $PokemonGlobal.send(setter, value) if $PokemonGlobal.respond_to?(setter)
      end
      $PokemonGlobal.ironmon_base_stat_generator_version =
        Ironmon::BaseStatGenerator::SCHEMA_VERSION
      events = []
      connection = Object.new
      connection.define_singleton_method(:connected?) { true }
      connection.define_singleton_method(:send_event) do |*arguments|
        events << arguments
      end
      Ironmon.define_singleton_method(:tracker_connection) { connection }
      Ironmon.define_singleton_method(:tracker_current_state) do
        {
          "active_run_preparation_ready" => tracker_active_run_preparation_ready?,
          "fusion_assignments" => tracker_active_fusion_assignment_recipe
        }
      end
      Ironmon.define_singleton_method(:tracker_obtainability_work_due?) { true }
      $scene = Scene_Map.allocate
      yield events
    ensure
      Ironmon.define_singleton_method(:tracker_connection, original_connection)
      Ironmon.define_singleton_method(:tracker_current_state, original_state)
      Ironmon.define_singleton_method(:tracker_obtainability_work_due?, original_work_due)
      originals.each do |name, value|
        Ironmon.instance_variable_set("@#{name}", value)
      end
      $scene = original_scene
    end
  end

  def self.test_manual_lookup_before_rival
    with_lookup_preparation_runtime do |events|
      Ironmon.tracker_run_lookup_preparation({}, "run-four")
      assert(!Ironmon.tracker_active_run_preparation_ready? && events.empty?,
        "background polling cannot opt in before the first rival victory")
      begin
        Ironmon.tracker_run_lookup_preparation({ "foreground" => true }, "old-run")
        raise "A stale manual calculation request was accepted"
      rescue Ironmon::TrackerLookupError
      end
      assert(!Ironmon.tracker_active_run_preparation_ready? && events.empty?,
        "a stale manual request cannot arm the current run")
      response = Ironmon.tracker_run_lookup_preparation(
        { "foreground" => true }, "run-four"
      )
      assert(Ironmon.tracker_active_run_preparation_ready?,
        "manual preparation opts in before the first rival victory")
      assert(events.length == 1 &&
        events[0][0] == "active_run_preparation_ready" &&
        events[0][1]["fusion_assignments"],
        "manual preparation supplies the native worker's deterministic recipe")
      assert(!response["background_complete"],
        "opting in does not falsely report unfinished work as complete")
      Ironmon.tracker_run_lookup_preparation({ "foreground" => true }, "run-four")
      assert(events.length == 1,
        "repeated manual polls do not restart native recipe preparation")
    end
  end

  def self.test_manual_lookup_during_opening_battle
    with_lookup_preparation_runtime do
      service = Ironmon.tracker_obtainability_service(
        Ironmon.tracker_debug_active_recipe
      )
      budgets = []
      service.define_singleton_method(:advance_for_milliseconds) do |milliseconds|
        budgets << milliseconds
      end
      service.request_foreground
      Ironmon.update_tracker_obtainability
      assert(budgets.empty?, "manual preparation still waits through map startup")
      Ironmon.instance_variable_set(:@tracker_battle_id, "opening-battle")
      Ironmon.update_tracker_obtainability
      assert(budgets == [Ironmon::TrackerObtainabilityService::LIVE_FOREGROUND_MILLISECONDS],
        "explicit calculation advances within a frame slice in the opening battle")
      [:reset_in_progress, :tracker_seed_import_pending].each do |name|
        Ironmon.instance_variable_set("@#{name}", true)
        Ironmon.update_tracker_obtainability
        Ironmon.instance_variable_set("@#{name}", nil)
      end
      assert(budgets.length == 1, "battle work still pauses for reset and import")
      service.instance_variable_set(:@foreground_until, 0.0)
      service.request_background
      Ironmon.update_tracker_obtainability
      assert(budgets.length == 1, "background calculation remains paused in battles")
      Ironmon.instance_variable_set(:@tracker_battle_id, nil)
      Ironmon.mark_tracker_obtainability_map_ready($scene)
      service.request_foreground
      Ironmon.update_tracker_obtainability
      assert(budgets.last == Ironmon::TrackerObtainabilityService::LIVE_FOREGROUND_MILLISECONDS,
        "safe map frames keep explicit preparation within a responsive live slice")
    end
  end

  def self.test_archive_lookup_at_title
    with_lookup_preparation_runtime do
      original_globals = [$PokemonGlobal, $Trainer, $game_map, $game_player, $PokemonSystem]
      begin
        active_recipe = Ironmon.tracker_debug_active_recipe
        recipe = active_recipe.merge("active_run" => false, "result" => "lost", "run_id" => "archive-title-run")
        active_service = Ironmon.tracker_obtainability_service(active_recipe)
        service = Ironmon.tracker_obtainability_service(recipe)
        budgets = []
        active_service.define_singleton_method(:advance_for_milliseconds) { |_milliseconds| raise "Active-run work ran at the title screen" }
        service.define_singleton_method(:advance_for_milliseconds) { |milliseconds| budgets << milliseconds }
        service.request_background
        active_service.request_foreground
        $PokemonGlobal, $Trainer, $game_map, $game_player, $PokemonSystem = nil, nil, nil, nil, nil
        $scene = Scene_Intro.allocate
        Ironmon.update_tracker_obtainability
        assert(budgets.empty?, "archive work waits until the title menu is ready")
        Ironmon.instance_variable_set(:@main_menu_open, true)
        Ironmon.instance_variable_set(:@management_screen_state, "title_screen")
        Ironmon.update_tracker_obtainability
        assert(budgets == [Ironmon::TrackerObtainabilityService::BACKGROUND_MILLISECONDS],
          "an archived background lease advances at the title screen without a loaded save")
        Ironmon.instance_variable_set(:@management_screen_state, "main_menu")
        service.request_foreground
        Ironmon.update_tracker_obtainability
        assert(budgets.length == 2 && budgets.last == Ironmon::TrackerObtainabilityService::LIVE_FOREGROUND_MILLISECONDS,
          "archive foreground work also advances within a small slice in the load menu")

        area_calls = []
        archived_area = Ironmon::TrackerAreaFusionWork.new(recipe)
        active_area = Ironmon::TrackerAreaFusionWork.new(active_recipe)
        archived_occurrence = Ironmon::TrackerWildOccurrenceWork.new(nil, recipe, nil)
        active_occurrence = Ironmon::TrackerWildOccurrenceWork.new(nil, active_recipe, nil)
        [["area", archived_area], ["occurrence", archived_occurrence]].each do |label, work|
          work.define_singleton_method(:advance) { area_calls << label }
        end
        [active_area, active_occurrence].each do |work|
          work.define_singleton_method(:advance) { raise "Active area work ran at the title screen" }
        end
        Ironmon.instance_variable_set(:@tracker_area_fusion_work, { "active" => active_area, "archived" => archived_area })
        Ironmon.instance_variable_set(:@tracker_wild_occurrence_work, { "active" => active_occurrence, "archived" => archived_occurrence })
        Ironmon.update_tracker_area_fusions
        assert(area_calls == ["area", "occurrence"], "archived area and Pokemon-location workers advance without a loaded map")

        [:reset_in_progress, :tracker_seed_import_pending, :game_management_request].each do |name|
          Ironmon.instance_variable_set("@#{name}", true)
          Ironmon.update_tracker_obtainability
          Ironmon.update_tracker_area_fusions
          Ironmon.instance_variable_set("@#{name}", nil)
        end
        Ironmon.instance_variable_set(:@main_menu_open, false)
        Ironmon.update_tracker_obtainability
        Ironmon.update_tracker_area_fusions
        assert(budgets.length == 2 && area_calls.length == 2,
          "archive work pauses during reset, import, menu commands and the transition into gameplay")
        Ironmon.instance_variable_set(:@main_menu_open, true)
        connection = Ironmon.tracker_connection
        connection.define_singleton_method(:connected?) { false }
        Ironmon.update_tracker_obtainability
        Ironmon.update_tracker_area_fusions
        assert(budgets.length == 2 && area_calls.length == 2, "disconnected title-screen workers remain paused")
        connection.define_singleton_method(:connected?) { true }
        service.instance_variable_set(:@foreground_until, 0.0)
        service.instance_variable_set(:@background_until, 0.0)
        Ironmon.update_tracker_obtainability
        assert(budgets.length == 2, "stopping archive polling lets the title-screen lease expire")

        service.singleton_class.send(:remove_method, :advance_for_milliseconds)
        deadline = Ironmon.tracker_uptime_seconds + 15.0
        while !service.instance_variable_get(:@species_generator) && Ironmon.tracker_uptime_seconds < deadline
          service.request_background
          Ironmon.update_tracker_obtainability
        end
        assert(service.instance_variable_get(:@species_generator),
          "the archived encounter generator completes its recipe-backed roster at the title screen without live game globals")
        assert(Thread.new { true }.join(1.0), "archive preparation leaves the game's journal and tracker threads runnable")
        completed_active = Ironmon.tracker_obtainability_service(active_recipe.merge("active_run" => false, "result" => "lost"))
        assert(completed_active.equal?(active_service) && completed_active.archived?,
          "a completed run reuses its existing calculation when it later opens in Archive at the title screen")
        completed_budgets = []
        completed_active.define_singleton_method(:advance_for_milliseconds) { |milliseconds| completed_budgets << milliseconds }
        completed_active.request_foreground
        Ironmon.update_tracker_obtainability
        assert(completed_budgets == [Ironmon::TrackerObtainabilityService::LIVE_FOREGROUND_MILLISECONDS],
          "the reused completed-run service advances at the title screen")
      ensure
        $PokemonGlobal, $Trainer, $game_map, $game_player, $PokemonSystem = original_globals
      end
    end
  end

  def self.with_reset_stubs(generation_result, save_result)
    ironmon_singleton = class << Ironmon; self; end
    game_singleton = class << Game; self; end
    methods = [
      :apply_preset, :generation_error_message,
      :restore_live_save_snapshot, :tracker_connection, :start_tracker_run
    ]
    methods.each do |method|
      ironmon_singleton.send(
        :alias_method, "run_transition_original_#{method}", method
      )
    end
    game_singleton.send(
      :alias_method, :run_transition_original_save, :save
    )
    original_trainer = $Trainer
    original_transaction = Ironmon.instance_variable_get(:@reset_transaction)
    original_in_progress = Ironmon.instance_variable_get(:@reset_in_progress)
    original_save_slot = Ironmon.instance_variable_get(:@reset_save_slot)
    original_notice = Ironmon.instance_variable_get(:@reset_notice)
    events = []
    arguments = []
    trainer = Object.new
    class << trainer
      attr_accessor :save_slot
    end
    trainer.save_slot = "File A"
    $Trainer = trainer
    connection = Object.new
    connection.define_singleton_method(:send_event) do |*event_arguments|
      events << [:publish, event_arguments]
    end
    ironmon_singleton.send(:define_method, :apply_preset) do |*method_arguments|
      events << :generate
      arguments << method_arguments
      generation_result
    end
    ironmon_singleton.send(:define_method, :generation_error_message) do
      "injected generation failure"
    end
    ironmon_singleton.send(:define_method, :restore_live_save_snapshot) do |data|
      events << [:restore, data]
      nil
    end
    ironmon_singleton.send(:define_method, :tracker_connection) { connection }
    ironmon_singleton.send(:define_method, :start_tracker_run) do
      events << :start_tracker
    end
    game_singleton.send(:define_method, :save) do |*method_arguments|
      events << [:save, method_arguments]
      save_result
    end
    result = yield(events, arguments)
    return result
  ensure
    methods.each do |method|
      original = "run_transition_original_#{method}"
      ironmon_singleton.send(:alias_method, method, original)
      ironmon_singleton.send(:remove_method, original)
    end
    game_singleton.send(
      :alias_method, :save, :run_transition_original_save
    )
    game_singleton.send(:remove_method, :run_transition_original_save)
    $Trainer = original_trainer
    Ironmon.instance_variable_set(:@reset_transaction, original_transaction)
    Ironmon.instance_variable_set(:@reset_in_progress, original_in_progress)
    Ironmon.instance_variable_set(:@reset_save_slot, original_save_slot)
    Ironmon.instance_variable_set(:@reset_notice, original_notice)
  end

  def self.reset_transaction(automatic = false, save_slot = "File B")
    return {
      "rollback_data" => { :marker => :live_attempt },
      "completed_recipe" => { "run_id" => "old-run" },
      "source_run_id" => "old-run",
      "source_sequence" => 9,
      "save_slot" => save_slot,
      "automatic" => automatic,
      "seed_to_avoid" => nil
    }
  end

  def self.prepare_reset(transaction)
    Ironmon.instance_variable_set(:@reset_transaction, transaction)
    Ironmon.instance_variable_set(:@reset_in_progress, true)
    Ironmon.instance_variable_set(:@reset_save_slot, transaction["save_slot"])
    Ironmon.instance_variable_set(:@reset_notice, nil)
  end

  def self.test_generation_failure_rollback
    with_reset_stubs(false, true) do |events, arguments|
      transaction = reset_transaction
      prepare_reset(transaction)
      result = Ironmon.finish_pending_reset
      assert(!result, "generation failure rejects the reset")
      assert(
        arguments == [[:f7_reset, nil, false]],
        "reset generation defers tracker startup until commit"
      )
      assert(
        events == [:generate, [:restore, transaction["rollback_data"]]],
        "generation failure restores the live attempt without publishing"
      )
      notice = Ironmon.instance_variable_get(:@reset_notice)
      assert(
        notice[:type] == :reset_failed &&
          notice[:message] == "injected generation failure",
        "generation failure retains its actionable error"
      )
    end
  end

  def self.test_save_failure_rollback
    with_reset_stubs(true, false) do |events, _arguments|
      transaction = reset_transaction
      prepare_reset(transaction)
      result = Ironmon.finish_pending_reset
      assert(!result, "save failure rejects the reset")
      assert(
        events == [
          :generate, [:save, ["File B"]],
          [:restore, transaction["rollback_data"]]
        ],
        "save failure restores the live attempt without publishing"
      )
    end
  end

  def self.test_successful_reset_commit_order
    with_reset_stubs(true, true) do |events, _arguments|
      prepare_reset(reset_transaction)
      result = Ironmon.finish_pending_reset
      assert(result, "successful reset commits")
      assert(
        events == [
          :generate, [:save, ["File B"]],
          [:publish, [
            "run_completed", {
              "recipe" => { "run_id" => "old-run" },
              "request_archive_selection" => true
            }, "old-run", 10
          ]],
          :start_tracker
        ],
        "completion publication and tracker startup follow the successful save"
      )
      assert(
        Ironmon.instance_variable_get(:@reset_notice) == :success,
        "manual reset reports success after commit"
      )
      assert(
        !Ironmon.instance_variable_get(:@reset_in_progress) &&
          !Ironmon.instance_variable_get(:@reset_transaction),
        "committed reset clears its transaction state"
      )
    end
  end

  def self.test_automatic_reset_does_not_republish_loss
    with_reset_stubs(true, true) do |events, _arguments|
      transaction = reset_transaction(true, nil)
      transaction["completed_recipe"] = nil
      prepare_reset(transaction)
      assert(Ironmon.checkpoint_reveal_frames == 0, "a later automatic reset reveals the starter map directly")
      result = Ironmon.finish_pending_reset
      assert(result, "automatic reset commits")
      assert(
        events == [:generate, :start_tracker],
        "automatic reset does not republish its already completed loss"
      )
      assert(
        Ironmon.instance_variable_get(:@reset_notice) == :automatic_success,
        "automatic reset remains silent after success"
      )
    end
  end

  def self.test_later_reset_recipe_selection
    previous = Ironmon.instance_variable_get(:@opening_reset_recipes)
    original = Ironmon.method(:run_fusion_roster)
    Ironmon.instance_variable_set(:@opening_reset_recipes, nil)
    Ironmon.define_singleton_method(:run_fusion_roster) { |_seed, _checkpoint| Object.new }
    with_active_run_runtime do
      $PokemonGlobal.ironmon_run_ledger = ledger_fixture
      assert(!Ironmon.opening_reset_recipes(ready_only: true), "a later reset does not start speculative work")
      job = Ironmon.opening_reset_recipes
      assert(job.pending? && !Ironmon.opening_reset_recipes(ready_only: true),
        "a late loss cannot block on an unfinished opening job")
      job.advance_when_due
      attempt = Ironmon.current_run_attempt
      attempt["result"] = "lost"
      assert(Ironmon.opening_reset_recipes(ready_only: true).equal?(job) && job.seed != attempt["seed"],
        "a completed loss can use its prepared replacement seed")
      attempt["run_id"] = "new-run"
      assert(!Ironmon.opening_reset_recipes(ready_only: true), "another run cannot reuse the replacement seed")
      attempt["run_id"] = "run-four"
      job.instance_variable_set(:@profile, "stale")
      assert(!Ironmon.opening_reset_recipes(ready_only: true), "a profile change invalidates prepared recipes")
    end
  ensure
    Ironmon.define_singleton_method(:run_fusion_roster, original)
    Ironmon.instance_variable_set(:@opening_reset_recipes, previous)
  end

  def self.test_opening_reset_reuses_prepared_recipe_seed
    previous_seed = Ironmon.instance_variable_get(:@seed_to_avoid)
    Ironmon.instance_variable_set(:@seed_to_avoid, 44)
    with_reset_stubs(true, true) do |events, arguments|
      recipes = Object.new
      recipes.define_singleton_method(:seed) { 55 }
      recipes.define_singleton_method(:finish) { events << :prepare_recipes }
      transaction = reset_transaction(true, nil)
      transaction["completed_recipe"] = nil
      transaction["opening_recipes"] = recipes
      prepare_reset(transaction)
      assert(Ironmon.finish_pending_reset, "the opening reset commits with its reserved seed")
      assert(arguments == [[:f7_reset, 55, false]] &&
        events == [:prepare_recipes, :generate, :start_tracker],
        "the replacement attempt uses the same seed as the ready recipes")
    end
  ensure
    Ironmon.instance_variable_set(:@seed_to_avoid, previous_seed)
  end

  def self.test_replaced_map_preserves_reset_error_for_ready_scene
    original_scene = $scene
    original_notice = Ironmon.instance_variable_get(:@reset_notice)
    discarded_scene = Scene_Map.new
    $scene = Scene_Map.new
    notice = { :type => :reset_failed, :message => "injected recipe failure" }
    Ironmon.instance_variable_set(:@reset_notice, notice)
    discarded_scene.update
    assert(Ironmon.instance_variable_get(:@reset_notice).equal?(notice),
      "a disposed map cannot display a notice on a replacement map before its spritesets exist")
  ensure
    $scene = original_scene
    Ironmon.instance_variable_set(:@reset_notice, original_notice)
  end

  def self.test_lost_attempt_keeps_pinned_generation_profile
    with_active_run_runtime do
      profile = Ironmon.current_generation_profile_id
      ledger = ledger_fixture
      ledger["current_attempt"].merge!("result" => "lost", "generation_profile_id" => profile)
      $PokemonGlobal.ironmon_run_ledger = ledger
      restored = Ironmon.prepare_generation_profile_load({ :global_metadata => $PokemonGlobal })
      Ironmon.finish_generation_profile_load(restored)
      assert(restored == profile && Ironmon.generation_profile_context?(profile),
        "the restored loss keeps the pinned profile for encounter and evolution validation")
    end
  end

  def self.test_live_snapshot_restore_uses_normal_load
    save_data_singleton = class << SaveData; self; end
    game_singleton = class << Game; self; end
    save_data_singleton.send(
      :alias_method, :run_transition_original_mark_values_as_unloaded,
      :mark_values_as_unloaded
    )
    game_singleton.send(
      :alias_method, :run_transition_original_load, :load
    )
    calls = []
    save_data_singleton.send(:define_method, :mark_values_as_unloaded) do
      calls << :unload
    end
    game_singleton.send(:define_method, :load) do |save_data|
      calls << [:load, save_data, Ironmon.checkpoint_reset_loading?]
      true
    end
    snapshot = { :marker => :live_attempt }
    result = Ironmon.restore_live_save_snapshot(snapshot)
    assert(!result, "live snapshot restoration succeeds without an error")
    assert(
      calls == [:unload, [:load, snapshot, false]],
      "rollback uses the normal load hooks so generators are restored"
    )
  ensure
    save_data_singleton.send(
      :alias_method, :mark_values_as_unloaded,
      :run_transition_original_mark_values_as_unloaded
    )
    save_data_singleton.send(
      :remove_method, :run_transition_original_mark_values_as_unloaded
    )
    game_singleton.send(
      :alias_method, :load, :run_transition_original_load
    )
    game_singleton.send(:remove_method, :run_transition_original_load)
  end

  def self.test_checkpoint_load_failure_is_caught
    ironmon_singleton = class << Ironmon; self; end
    save_data_singleton = class << SaveData; self; end
    ironmon_singleton.send(
      :alias_method, :run_transition_original_checkpoint_load,
      :with_checkpoint_reset_load
    )
    ironmon_singleton.send(
      :alias_method, :run_transition_original_fail_pending_reset,
      :fail_pending_reset
    )
    save_data_singleton.send(
      :alias_method, :run_transition_original_scene_unload,
      :mark_values_as_unloaded
    )
    failure = nil
    ironmon_singleton.send(:define_method, :with_checkpoint_reset_load) do
      raise "injected checkpoint load failure"
    end
    ironmon_singleton.send(:define_method, :fail_pending_reset) do |error|
      failure = error.message
      false
    end
    save_data_singleton.send(:define_method, :mark_values_as_unloaded) { nil }
    IronmonCheckpointLoadScene.new({}, {}, {}).main
    assert(
      failure == "injected checkpoint load failure",
      "checkpoint load failures enter the transaction rollback path"
    )
  ensure
    ironmon_singleton.send(
      :alias_method, :with_checkpoint_reset_load,
      :run_transition_original_checkpoint_load
    )
    ironmon_singleton.send(
      :remove_method, :run_transition_original_checkpoint_load
    )
    ironmon_singleton.send(
      :alias_method, :fail_pending_reset,
      :run_transition_original_fail_pending_reset
    )
    ironmon_singleton.send(
      :remove_method, :run_transition_original_fail_pending_reset
    )
    save_data_singleton.send(
      :alias_method, :mark_values_as_unloaded,
      :run_transition_original_scene_unload
    )
    save_data_singleton.send(
      :remove_method, :run_transition_original_scene_unload
    )
  end

  def self.run
    test_ledger_completion_staging
    test_active_attempt_does_not_recover_completed_recipe
    test_active_run_preparation_boundary
    test_manual_lookup_before_rival
    test_manual_lookup_during_opening_battle
    test_archive_lookup_at_title
    test_generation_failure_rollback
    test_save_failure_rollback
    test_successful_reset_commit_order
    test_automatic_reset_does_not_republish_loss
    test_later_reset_recipe_selection
    test_opening_reset_reuses_prepared_recipe_seed
    test_replaced_map_preserves_reset_error_for_ready_scene
    test_lost_attempt_keeps_pinned_generation_profile
    test_live_snapshot_restore_uses_normal_load
    test_checkpoint_load_failure_is_caught
    File.binwrite(OUTPUT_PATH, "run-transition runtime tests passed\n")
  rescue Exception => exception
    File.binwrite(
      OUTPUT_PATH,
      "#{exception.class}: #{exception.message}\n#{exception.backtrace.join("\n")}\n"
    )
    raise
  end
end

IronmonRunTransitionRuntimeTests.run
