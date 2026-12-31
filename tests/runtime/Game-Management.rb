module IronmonGameManagementRuntimeTests
  OUTPUT_PATH = $ironmon_game_management_test_output_path.to_s

  def self.assert(condition, message)
    raise "Game-management runtime test failed: #{message}" if !condition
  end

  def self.rejects(message)
    begin
      yield
    rescue StandardError => error
      assert(error.message.include?(message), "expected #{message.inspect}, got #{error.message.inspect}")
      return
    end
    raise "Game-management runtime test expected rejection: #{message}"
  end

  def self.payload(slot, rules = true)
    value = { "menu_id" => Ironmon.instance_variable_get(:@main_menu_id),
      "slot" => slot, "revision" => Ironmon.save_revision(slot), "overwrite" => false }
    value["rules"] = { "wild_policy" => "normal_only", "trainer_policy" => "mixed",
      "starter_policy" => "custom_fusions_only",
      "unfusion_setting" => "player_choice" } if rules
    return value
  end

  def self.seed_import_payload(connection)
    recipe = Ironmon.tracker_seeded_run_export(Ironmon.ensure_tracker_run_id)
    payload = recipe.select { |key, _| Ironmon::SEED_IMPORT_PAYLOAD_KEYS.include?(key) }
    payload["token_id"] = "native-management-export"
    payload["compatibility_fingerprint"] = Ironmon.tracker_compatibility_fingerprint(recipe)
    json = Ironmon.tracker_json_generate(payload)
    return connection.send(:normalize_json, HTTPLite::JSON.parse(json))
  end

  def self.run
    raise "The game-management save fixture path is missing." if $ironmon_game_management_test_save_root.to_s.empty?
    test_saves = File.expand_path($ironmon_game_management_test_save_root.to_s)
    Dir.mkdir(test_saves) if !Dir.exist?(test_saves)
    SaveData.send(:remove_const, :SAVE_DIR)
    SaveData.const_set(:SAVE_DIR, test_saves)
    Game.initialize
    SaveData.initialize_bootup_values
    connection = Ironmon::TrackerConnection.new
    connection.instance_variable_set(:@state, :connected)
    connection.instance_variable_set(:@session_ready, false)
    connection.instance_variable_set(:@output_buffer, "")
    connection.define_singleton_method(:update) { }
    # Loading progress flushes independently of the regular update loop.
    # Keep the real loading/session logic and substitute only the absent peer I/O.
    connection.define_singleton_method(:flush_output) { @output_buffer.clear }
    connection.define_singleton_method(:read_input) { }
    Ironmon.instance_variable_set(:@tracker_connection, connection)
    boot = Ironmon.game_management_snapshot
    assert(boot["state"] == "starting" && boot["menu_id"].nil? && boot["slots"].empty?,
      "the first handshake cannot expose a slot before the title scene is ready")
    rejects("title screen") { Ironmon.request_game_management("start_ironmon", payload("File A")) }
    Ironmon.open_game_menu(nil)
    empty = Ironmon.game_management_snapshot
    assert(empty["slots"].map { |slot| slot["slot"] } == SaveData::MANUAL_SLOTS + SaveData::AUTO_SLOTS, "all eight lettered saves and both autosaves come from the actual game")
    assert(empty["slots"].all? { |slot| !slot["occupied"] }, "fixture starts with no saves")
    rejects("compatible tracker") { Ironmon.request_game_management("start_ironmon", payload("File A")) }
    handshake = { "schema_version" => 1, "type" => "event", "event" => "tracker_connected", "payload" => {
      "management_protocol_version" => 1, "session_id" => "wrong", "game_root" => File.expand_path(".") } }
    connection.send(:handle_message, handshake)
    assert(!Ironmon.tracker_ready?, "a foreign game session cannot authorize Ironmon")
    handshake["payload"]["session_id"] = Ironmon.game_session_id
    connection.send(:handle_message, handshake)
    assert(Ironmon.tracker_ready? && Ironmon.automatic_reset_enabled?, "negotiated matching tracker enables default automatic reset")
    malformed = payload("File A"); malformed["rules"]["wild_policy"] = "invalid"
    rejects("Invalid Ironmon rules") { Ironmon.request_game_management("start_ironmon", malformed) }
    rejects("Invalid save slot") { Ironmon.request_game_management("start_ironmon", payload("Auto 1")) }
    stale = payload("File A"); stale["menu_id"] = "old-menu"
    rejects("menu has changed") { Ironmon.request_game_management("start_ironmon", stale) }
    request = payload("File A")
    assert(Ironmon.request_game_management("start_ironmon", request)["accepted"], "new title action is accepted")
    rejects("already pending") { Ironmon.request_game_management("start_ironmon", request) }
    action = catch(:ironmon_game_management) { Ironmon.dispatch_game_management }
    Ironmon.close_game_menu
    assert(Ironmon.perform_game_management(action), "real new game, preset and save complete")
    path = SaveData.get_full_path("File A")
    saved = SaveData.read_from_file(path)
    assert(SaveData.valid?(saved) && Ironmon.saved_ironmon?(saved), "new slot is a valid native Ironmon save")
    assert(saved[:player].save_slot == "File A", "save slot is bound to the selected letter")
    assert(saved[:global_metadata].ironmon_configuration.wild_policy == :normal_only, "tracker rules persist in native save metadata")
    assert(saved[:global_metadata].ironmon_configuration.starter_policy == :custom_fusions_only, "tracker starter rules persist independently of wild rules")
    assert(select_game_mode == :IRONMON, "intro reuses tracker-created mode without the old configuration menu")
    test_save_previews(connection)
    singles_import = seed_import_payload(connection)
    original_seed = $PokemonGlobal.ironmon_seed
    original_rules = Ironmon.configuration_snapshot
    connection.send(:handle_message, { "schema_version" => 1, "type" => "request", "request_id" => "live-reset", "command" => "update_settings", "payload" => { "automatic_reset" => false } })
    assert(!Ironmon.automatic_reset_enabled? && original_rules == Ironmon.configuration_snapshot && original_seed == $PokemonGlobal.ironmon_seed, "live reset changes neither seed nor saved rules")
    copy = Marshal.load(Marshal.dump(saved)); copy[:global_metadata].ironmon_mode = false
    File.binwrite(SaveData.get_full_path("File B"), Marshal.dump(copy))
    File.binwrite(SaveData.get_full_path("Auto 1"), Marshal.dump(saved))
    Ironmon.open_game_menu(nil)
    slots = Ironmon.game_management_snapshot["slots"]
    assert(slots.select { |slot| slot["ironmon"] }.map { |slot| slot["slot"] } == ["File A", "Auto 1"], "continue distinguishes Ironmon autosaves from normal saves")
    legacy = Marshal.load(Marshal.dump(saved))
    legacy[:global_metadata].remove_instance_variable(:@ironmon_run_format_version)
    File.binwrite(SaveData.get_full_path("File G"), Marshal.dump(legacy))
    old_slot = Ironmon.game_management_snapshot["slots"].find { |slot| slot["slot"] == "File G" }
    assert(old_slot["occupied"] && old_slot["ironmon"] && !old_slot["loadable"], "a legacy slot stays occupied and cannot be continued")
    rejects("incompatible fusion generator") { Ironmon.request_game_management("continue_ironmon", payload("File G", false)) }
    rejects("Confirm overwriting") { Ironmon.request_game_management("start_ironmon", payload("File G")) }
    rejects("not a valid Ironmon") { Ironmon.request_game_management("continue_ironmon", payload("File B", false)) }
    rejects("Confirm overwriting") { Ironmon.request_game_management("start_ironmon", payload("File A")) }
    stale = payload("File A"); stale["overwrite"] = true
    File.binwrite(path, File.binread(path) + "changed")
    rejects("save has changed") { Ironmon.request_game_management("start_ironmon", stale) }
    File.binwrite(path, Marshal.dump(saved))
    checkpoint = Ironmon.checkpoint_path_for_slot("File A")
    File.binwrite(checkpoint, "original checkpoint")
    original_bytes = File.binread(path)
    overwrite = payload("File A"); overwrite["overwrite"] = true
    assert(Ironmon.request_game_management("start_ironmon", overwrite)["accepted"], "explicit overwrite is accepted")
    connection.instance_variable_set(:@output_buffer, "")
    action = catch(:ironmon_game_management) { Ironmon.dispatch_game_management }
    Ironmon.close_game_menu
    game_methods = Game.singleton_class
    game_methods.alias_method(:management_test_original_save, :save)
    game_methods.define_method(:save) do |slot, _auto = false, safe: false|
      File.binwrite(SaveData.get_full_path(slot), "partial failed save")
      false
    end
    rejects("could not be saved") { Ironmon.perform_game_management(action) }
    assert(save_previews(connection).empty?, "a failed overwrite does not publish the temporary file")
    game_methods.alias_method(:save, :management_test_original_save)
    game_methods.remove_method(:management_test_original_save)
    assert(File.binread(path) == original_bytes && File.binread(checkpoint) == "original checkpoint", "failed overwrite restores exact save and checkpoint bytes")
    Ironmon.open_game_menu(nil)
    replace_normal = payload("File B"); replace_normal["overwrite"] = true
    replace_normal["rules"]["run_format"] = Ironmon::Configuration::DOUBLES_FORMAT
    rejects("two-runner support") { Ironmon.request_game_management("start_ironmon", replace_normal) }
    handshake["payload"]["doubles_roster_version"] = 1
    connection.send(:handle_message, handshake)
    assert(Ironmon.request_game_management("start_ironmon", replace_normal)["accepted"], "confirmed normal save can be replaced")
    connection.instance_variable_set(:@output_buffer, "")
    action = catch(:ironmon_game_management) { Ironmon.dispatch_game_management }
    Ironmon.close_game_menu
    assert(Ironmon.perform_game_management(action), "staged save replaces occupied slot in the bundled Windows runtime")
    assert(Ironmon.saved_ironmon?(SaveData.read_from_file(SaveData.get_full_path("File B"))), "normal slot now contains new Ironmon run")
    paired_save = SaveData.read_from_file(SaveData.get_full_path("File B"))
    assert(paired_save[:global_metadata].ironmon_configuration.doubles?, "Doubles configuration survives native save serialization")
    mate = Ironmon.combat_partner_species(:PIKACHU)
    assert(Ironmon.combat_partner_species(mate) == :PIKACHU, "tracker-created run uses the pinned reciprocal table")
    paired_attempt = paired_save[:global_metadata].ironmon_run_id
    Ironmon.open_game_menu(nil)
    request = payload("File B", false)
    assert(Ironmon.request_game_management("continue_ironmon", request)["accepted"], "a capable peer can continue the native Doubles save")
    connection.instance_variable_set(:@output_buffer, "")
    action = catch(:ironmon_game_management) { Ironmon.dispatch_game_management }
    Ironmon.close_game_menu
    assert(Ironmon.perform_game_management(action, PokemonLoadScreen.allocate) && Ironmon.configuration.doubles? &&
      $PokemonGlobal.ironmon_run_id == paired_attempt && Ironmon.combat_partner_species(:PIKACHU) == mate,
      "native Doubles continue restores the original attempt and partner assignment")
    paired_import = seed_import_payload(connection)
    import_error = Ironmon.validate_seed_import_request(singles_import, paired_attempt)
    assert(import_error.nil?, "Singles export passes import preflight from a Doubles checkpoint: #{import_error}")
    assert(!saved[:global_metadata].ironmon_configuration.doubles?, "earlier Singles save retains its rules")
    assert(Dir.glob(File.join(SaveData::SAVE_DIR, "backups", "File B", "*.rxdata")).length > 0, "normal native save backup is retained")
    Ironmon.open_game_menu(nil)
    continue_request = payload("Auto 1", false)
    assert(Ironmon.request_game_management("continue_ironmon", continue_request)["accepted"], "tracker can continue an Ironmon autosave")
    connection.instance_variable_set(:@output_buffer, "")
    action = catch(:ironmon_game_management) { Ironmon.dispatch_game_management }
    Ironmon.close_game_menu
    assert(Ironmon.perform_game_management(action, PokemonLoadScreen.allocate) && !Ironmon.configuration.doubles? &&
      $PokemonGlobal.ironmon_seed == saved[:global_metadata].ironmon_seed, "native tracker continue switches from Doubles back to the saved Singles attempt")
    singles_fingerprint = Ironmon.tracker_compatibility_fingerprint
    assert(singles_fingerprint != paired_import["compatibility_fingerprint"], "Singles and Doubles exports identify different mechanics")
    import_error = Ironmon.validate_seed_import_request(paired_import, Ironmon.ensure_tracker_run_id)
    assert(import_error.nil?, "Doubles export passes import preflight from a Singles checkpoint: #{import_error}")
    wrong_format = paired_import.merge("compatibility_fingerprint" => singles_fingerprint)
    assert(Ironmon.validate_seed_import_request(wrong_format, Ironmon.ensure_tracker_run_id) == "Seeded-run installation compatibility does not match.",
      "a Singles fingerprint cannot authorize the Doubles recipe")
    connection.instance_variable_set(:@session_ready, false)
    rejects("Connect the Ironmon tracker") { Game.load(saved) }
    assert(!Ironmon.saved_ironmon?(copy), "normal playthrough remains outside the Ironmon gate")
    $PokemonGlobal = saved[:global_metadata]
    $Trainer = saved[:player]
    playing_scene = $scene
    $scene = Object.new
    Ironmon.wait_for_tracker_session
    assert(!Ironmon.instance_variable_get(:@waiting_for_tracker), "returning to the title remains available without a tracker")
    $scene = playing_scene
    ticks = 0
    connection.define_singleton_method(:update) do
      ticks += 1
      @session_ready = true if ticks == 3
    end
    before = $PokemonGlobal.ironmon_seed
    Ironmon.wait_for_tracker_session
    assert(ticks == 3 && $PokemonGlobal.ironmon_seed == before, "native graphics pause pumps reconnect without restarting or replacing the attempt")
    $PokemonGlobal.ironmon_mode = false
    Settings.send(:remove_const, :STARTUP_MESSAGES_HOENN)
    Settings.const_set(:STARTUP_MESSAGES_HOENN, "")
    System.define_singleton_method(:data_directory) { test_saves }
    load_screen = PokemonLoadScreen.new(PokemonLoad_Scene.new)
    [:updateHttpSettingsFile, :updateCustomDexFile, :checkEnableSpritesDownload,
      :copyKeybindings].each { |method| load_screen.define_singleton_method(method) { } }
    load_screen.define_singleton_method(:find_newer_available_version) { nil }
    issued = false
    connection.define_singleton_method(:update) do
      if !issued && Ironmon.instance_variable_get(:@main_menu_open)
        issued = true
        Ironmon.request_game_management("continue_ironmon", IronmonGameManagementRuntimeTests.payload("File A", false))
        @output_buffer = ""
      end
    end
    load_screen.pbStartLoadScreen
    assert(issued && $PokemonGlobal.ironmon_seed == saved[:global_metadata].ironmon_seed,
      "actual native title chooser unwinds into tracker continue and loads the selected save")
    assert(!Ironmon.instance_variable_get(:@main_menu_open) && !Ironmon.instance_variable_get(:@management_load_screen),
      "title menu ownership is revoked after tracker loading")
    test_manual_cutoff_menu(SaveData.read_from_file(path))
    transition = Scene_Intro.new
    transition.define_singleton_method(:disposeTitle) do
      IronmonGameManagementRuntimeTests.assert(!Ironmon.instance_variable_get(:@main_menu_open),
        "a normal title keypress revokes management before the title animation and startup dialogs")
      raise "native title transition reached"
    end
    Ironmon.open_game_menu(nil, "title_screen")
    rejects("native title transition reached") { transition.closeTitle }
    assert(Ironmon.game_management_snapshot["state"] == "gameplay" && Ironmon.game_management_snapshot["slots"].empty?,
      "startup dialogs never advertise title-screen run management")
    test_title_screen(connection, "start_ironmon", "File C")
    assert($Trainer.save_slot == "File C" && SaveData.valid?(SaveData.read_from_file(SaveData.get_full_path("File C"))),
      "the title screen starts and saves a new Ironmon run without the native chooser")
    test_title_screen(connection, "continue_ironmon", "File A")
    assert($Trainer.save_slot == "File A" && $PokemonGlobal.ironmon_seed == saved[:global_metadata].ironmon_seed,
      "the title screen continues the selected Ironmon save without the native chooser")
    test_tracker_standby(connection)
    assert($Trainer.save_slot == "File A" && $PokemonGlobal.ironmon_seed == saved[:global_metadata].ironmon_seed,
      "the managed title continues the verified save without constructing the animated title")
    original_attempt = Ironmon.ensure_tracker_run_id
    Ironmon.capture_checkpoint
    checkpoint = Ironmon.checkpoint_path
    valid_checkpoint = File.binread(checkpoint)
    begin
      File.binwrite(checkpoint, Marshal.dump(legacy))
      denied = Ironmon.request_tracker_seed_import(paired_import, original_attempt)
      assert(denied["status"] == "rejected" && denied["message"].include?("incompatible fusion generator"),
        "an old checkpoint cannot replace a current run through a new signed seed")
      assert(Ironmon.ensure_tracker_run_id == original_attempt && !Ironmon.instance_variable_get(:@tracker_seed_import_pending),
        "rejecting a checkpoint preserves the active attempt")
    ensure
      File.binwrite(checkpoint, valid_checkpoint)
    end
    queued = Ironmon.request_tracker_seed_import(paired_import, original_attempt)
    assert(queued["status"] == "accepted", "a real native checkpoint accepts the Doubles seed: #{queued['message']}")
    assert(Ironmon.start_seed_import && $scene.is_a?(IronmonCheckpointLoadScene), "the queued import stages the checkpoint scene")
    $scene.main
    notice = Ironmon.instance_variable_get(:@reset_notice)
    assert(notice == :seed_import_success && !Ironmon.instance_variable_get(:@reset_in_progress),
      "the native checkpoint scene commits the import and finishes the reset: #{notice.inspect}")
    assert(save_previews(connection).last&.fetch("revision") == Ironmon.save_revision("File A"),
      "the replacement attempt also updates the preview for the committed slot")
    imported = SaveData.read_from_file(SaveData.get_full_path("File A"))[:global_metadata]
    assert(imported.ironmon_configuration.doubles? && imported.ironmon_seed == paired_import["seed"] &&
      !imported.ironmon_run_id.to_s.empty? && imported.ironmon_run_id == Ironmon.ensure_tracker_run_id &&
      imported.ironmon_run_id != original_attempt && Ironmon.combat_partner_species(:PIKACHU) == mate,
      "replacing the Singles attempt writes the exported Doubles seed and reproduces its reciprocal partner")
    connection.send(:disconnect)
    assert(!Ironmon.tracker_ready?, "disconnect revokes session authorization")
    File.binwrite(OUTPUT_PATH, "PASS. Verified native slots, handshake and load gates, boot and standby, disconnected fallback, manual previews, menu and revision checks, Singles and Doubles, seed replacement, overwrite rollback, reconnect and direct title actions.\n")
  ensure
    Ironmon.close_game_menu
    $PokemonGlobal.ironmon_mode = false if $PokemonGlobal
  end

  def self.save_previews(connection)
    connection.instance_variable_get(:@output_buffer).lines.filter_map do |line|
      message = connection.send(:normalize_json, HTTPLite::JSON.parse(line))
      message["payload"] if message["event"] == "save_preview"
    end
  end

  def self.test_save_previews(connection)
    previews = save_previews(connection)
    assert(previews.length == 1 && previews.first["revision"] == Ironmon.save_revision("File A"),
      "creating a run publishes just the committed manual file")
    connection.send(:flush_output)
    assert(Game.save, "an implicit manual save reuses the active slot")
    updated = save_previews(connection)
    Ironmon.open_game_menu(nil)
    from_disk = Ironmon.game_management_snapshot["slots"].find { |entry| entry["slot"] == "File A" }
    Ironmon.close_game_menu
    assert(updated == [from_disk] && updated.first["revision"] != previews.first["revision"],
      "manual save preview matches the new revision and metadata read at the menu")
    connection.send(:flush_output)
    assert(Game.save("Auto 1", true) && save_previews(connection).empty?, "autosaves do not change manual previews")
    connection.instance_variable_set(:@session_ready, false)
    Ironmon.publish_save_preview("File A")
    assert(save_previews(connection).empty?, "unverified peers do not receive previews")
  ensure
    connection.instance_variable_set(:@session_ready, true)
    Ironmon.close_game_menu
  end

  def self.test_tracker_standby(connection)
    previous = ENV["IRONMON_TRACKER_LAUNCH"]
    ENV["IRONMON_TRACKER_LAUNCH"] = "1"
    connection.instance_variable_set(:@session_ready, false)
    original_clock = Ironmon.method(:tracker_uptime_seconds)
    stamp = original_clock.call
    Ironmon.define_singleton_method(:tracker_uptime_seconds) { stamp }
    connection.define_singleton_method(:update) { stamp += Ironmon::TRACKER_HEARTBEAT_TIMEOUT }
    $scene = Scene_Intro.new
    $scene.define_singleton_method(:playIntroCinematic) { throw :ordinary_title, true }
    reached_title = catch(:ordinary_title) { $scene.main; false }
    assert(reached_title && !Ironmon.instance_variable_get(:@main_menu_open),
      "absent tracker falls back to the ordinary title and releases management")
    Ironmon.define_singleton_method(:tracker_uptime_seconds, original_clock)
    connection.instance_variable_set(:@session_ready, true)
    ENV["IRONMON_TRACKER_LAUNCH"] = "1"
    test_title_screen(connection, "start_ironmon", "File H", managed: true)
    assert($Trainer.save_slot == "File H" && Ironmon.saved_ironmon?(SaveData.read_from_file(SaveData.get_full_path("File H"))),
      "the managed title starts a new run without opening the native chooser")
    $scene = Scene_Intro.new
    $scene.define_singleton_method(:playIntroCinematic) { throw :ordinary_title, true }
    assert(catch(:ordinary_title) { $scene.main; false }, "the next title visit uses the ordinary intro")
    test_continue_recovery(connection)
    assert(!ENV.key?("IRONMON_TRACKER_LAUNCH"), "tracker launch intent is consumed once")
  ensure
    ENV["IRONMON_TRACKER_LAUNCH"] = previous
    Ironmon.define_singleton_method(:tracker_uptime_seconds, original_clock) if original_clock
    connection.instance_variable_set(:@session_ready, true)
  end

  def self.test_continue_recovery(connection)
    slot = "File A"
    revision = Ironmon.save_revision(slot)
    menu_ids = []
    messages = []
    outcomes = []
    original_progress = connection.method(:send_startup_preparation_progress)
    connection.define_singleton_method(:send_startup_preparation_progress) do |event|
      outcomes << event["status"] unless event["status"] == "running"
      original_progress.call(event)
    end
    scripted_input = Module.new
    scripted_input.define_method(:trigger?) do |key|
      next key == Input::USE if caller_locations(1, 1).first.base_label == "pbMessageDisplay"
      super(key)
    end
    Input.singleton_class.prepend(scripted_input)
    trace = TracePoint.new(:call) do |call|
      messages << call.binding.local_variable_get(:message).dup if call.method_id == :pbMessageDisplay
    end
    warm = Ironmon::StartupPreparation.method(:warm_metadata)
    Ironmon::StartupPreparation.define_singleton_method(:warm_metadata) do |screen|
      raise "cache unavailable" if menu_ids.length == 2
      warm.call(screen)
    end
    Ironmon.define_singleton_method(:preload_party) do |player|
      raise "party unavailable" if menu_ids.length == 3
      super(player)
    end
    clock = Ironmon.method(:tracker_uptime_seconds)
    elapsed = 0
    Ironmon.define_singleton_method(:tracker_uptime_seconds) { clock.call + elapsed }
    connection.define_singleton_method(:update) do
      next unless Ironmon.game_management_state == "title_screen"
      unless @session_ready
        elapsed += Ironmon::TRACKER_HEARTBEAT_TIMEOUT
        @session_ready = true if elapsed > Ironmon::TRACKER_HEARTBEAT_TIMEOUT
        next
      end
      action = IronmonGameManagementRuntimeTests.payload(slot, false)
      next if menu_ids.last == action["menu_id"]
      if menu_ids.any?
        IronmonGameManagementRuntimeTests.rejects("menu has changed") do
          Ironmon.request_game_management("continue_ironmon", action.merge("menu_id" => menu_ids.last))
        end
      end
      menu_ids << action["menu_id"]
      Ironmon.request_game_management("continue_ironmon", action)
      Ironmon.instance_variable_get(:@game_management_request)["revision"] = "stale" if menu_ids.length == 1
      @output_buffer = ""
    end
    ENV["IRONMON_TRACKER_LAUNCH"] = "1"
    $scene = Scene_Intro.new
    $scene.define_singleton_method(:playIntroCinematic) { raise "Continue fell back to the normal intro" }
    ["save has changed", "cache unavailable", "party unavailable"].each_with_index do |message, index|
      trace.enable { $scene.main }
      assert(messages.length == index + 1 && messages.last.include?(message), "one in-game explanation for #{message}: #{messages.inspect}")
      assert($scene.is_a?(Ironmon::TrackerStandby) && !Ironmon.active?, "failed Continue returns to Ironmon without a partially active map")
      assert(!Ironmon::StartupPreparation.active? && outcomes == ["failed"] * (index + 1), "only one failure is published per attempt")
      assert(Ironmon.save_revision(slot) == revision, "recovery leaves the save unchanged")
    end
    connection.instance_variable_set(:@session_ready, false)
    $scene.main
    assert(elapsed > Ironmon::TRACKER_HEARTBEAT_TIMEOUT, "recovery waits for reconnect beyond the initial launch timeout")
    assert(menu_ids.uniq.length == 4 && outcomes == %w[failed failed failed complete], "each retry has a fresh menu and one final outcome")
    assert($scene.is_a?(Scene_Map) && $Trainer.save_slot == slot && Ironmon.active?, "retry loads the selected run")
  ensure
    Ironmon.define_singleton_method(:tracker_uptime_seconds, clock) if clock
    scripted_input.send(:remove_method, :trigger?) if scripted_input
    Ironmon::StartupPreparation.define_singleton_method(:warm_metadata, warm) if warm
    Ironmon.singleton_class.send(:remove_method, :preload_party) if Ironmon.singleton_methods(false).include?(:preload_party)
    connection.singleton_class.send(:remove_method, :send_startup_preparation_progress) if original_progress
    connection.define_singleton_method(:update) { }
  end

  def self.test_manual_cutoff_menu(saved)
    manifest = Marshal.load(Marshal.dump(Ironmon.current_generation_profile.fetch("manifest")))
    manifest.fetch("algorithms").find { |algorithm| algorithm["name"] == "player_fusion_reversal" }["version"] = 2
    profile_id = Ironmon::GenerationProfile.fingerprint(manifest)
    old_profile = File.join(SaveData::SAVE_DIR, "old-profile")
    Dir.mkdir(old_profile)
    File.binwrite(File.join(old_profile, "generation_profile.json"), Ironmon.tracker_json_generate({ "profile_id" => profile_id, "manifest" => manifest }))
    original_directory = Ironmon.method(:generation_profile_store_directory)
    Ironmon.define_singleton_method(:generation_profile_store_directory) { |id| id == profile_id ? old_profile : original_directory.call(id) }

    legacy = Marshal.load(Marshal.dump(saved))
    legacy[:global_metadata].remove_instance_variable(:@ironmon_run_format_version)
    pinned = Marshal.load(Marshal.dump(saved))
    pinned[:global_metadata].ironmon_run_ledger.fetch("current_attempt")["generation_profile_id"] = profile_id
    playable = Marshal.load(Marshal.dump(saved))
    playable[:player].save_slot = "File F"
    paths = %w[D E F].map { |letter| SaveData.get_full_path("File #{letter}") }
    backup_root = File.join(SaveData::SAVE_DIR, "backups")
    Dir.mkdir(backup_root) unless Dir.exist?(backup_root)
    backup_folder = File.join(backup_root, "File F")
    Dir.mkdir(backup_folder)
    paths << File.join(backup_folder, "File F_202601011200.rxdata")
    bytes = [legacy, pinned, playable, legacy].map { |data| Marshal.dump(data) }
    paths.zip(bytes) { |path, contents| File.binwrite(path, contents) }

    SaveData.mark_values_as_unloaded
    $scene = Scene_Intro.new
    scene = PokemonLoad_Scene.new
    screen = PokemonLoadScreen.new(scene)
    screen.instance_variable_set(:@selected_file, "File D")
    [:updateHttpSettingsFile, :updateCustomDexFile, :find_newer_available_version, :checkEnableSpritesDownload,
     :copyKeybindings, :check_for_spritepack_update].each { |method| screen.define_singleton_method(method) { nil } }
    screen.define_singleton_method(:optionsMenu) do |choices, _default|
      choices.index(_INTL("Load an older backup")) || 0
    end
    screen.define_singleton_method(:pbConfirmMessage) { |_text| true }
    steps = [["File D", :continue], ["File D", :next], ["File E", :continue], ["File E", :next], ["File F", :backup], ["File F", :continue]]
    scripted_input = Module.new
    scripted_input.define_method(:trigger?) do |key|
      caller_name = caller_locations(1, 1).first.base_label
      next key == Input::USE if caller_name == "pbMessageDisplay"
      next super(key) unless caller_name == "pbChoose"
      slot, action = steps.fetch(0)
      next false unless key == (action == :next ? Input::RIGHT : Input::USE)
      commands = scene.instance_variable_get(:@commands)
      IronmonGameManagementRuntimeTests.assert(commands.first == slot, "dismissal keeps the selected slot available")
      if action == :backup
        scene.instance_variable_get(:@sprites).fetch("cmdwindow").index = commands.index(_INTL("Savefile management"))
      else
        scene.instance_variable_get(:@sprites).fetch("cmdwindow").index = 0
      end
      steps.shift
      true
    end
    Input.singleton_class.prepend(scripted_input)
    messages = []
    trace = TracePoint.new(:call) do |call|
      messages << call.binding.local_variable_get(:message).dup if call.method_id == :pbMessageDisplay
    end
    trace.enable { screen.pbStartLoadScreen }
    assert(messages == [Ironmon::INCOMPATIBLE_RUN_MESSAGE] * 3, "each rejected slot or backup renders one in-game explanation")
    assert(steps.empty? && $scene.is_a?(Scene_Map) && $Trainer.save_slot == "File F", "a supported slot loads directly after dismissing the cutoff")
    assert(paths.map { |path| File.binread(path) } == bytes, "browsing rejected saves and backups preserves their bytes")
  ensure
    scripted_input.send(:remove_method, :trigger?) if scripted_input
    Ironmon.define_singleton_method(:generation_profile_store_directory, original_directory) if original_directory
  end

  def self.test_title_screen(connection, command, slot, managed: false)
    issued = false
    intro = Scene_Intro.new
    if managed
      intro.define_singleton_method(:playIntroCinematic) { raise "The tracked launch entered the stock intro." }
    else
      screen = Settings::HOENN ? HoennIntroScreen.new : GenOneStyle.new
      intro.instance_variable_set(:@screen, screen)
    end
    intro.define_singleton_method(:closeTitle) { raise "The native main menu must not open for a tracker title action." }
    $scene = intro
    connection.define_singleton_method(:update) do
      next if issued || Ironmon.instance_variable_get(:@management_screen_state) != "title_screen"
      issued = true
      snapshot = Ironmon.game_management_snapshot
      IronmonGameManagementRuntimeTests.assert(snapshot["state"] == "title_screen" && snapshot["slots"].length == SaveData::MANUAL_SLOTS.length + SaveData::AUTO_SLOTS.length,
        "the title screen exposes the actual save slots")
      Ironmon.request_game_management(command, IronmonGameManagementRuntimeTests.payload(slot, command == "start_ironmon"))
      @output_buffer = ""
    end
    managed ? intro.main : intro.update
    assert(issued && $scene.is_a?(Scene_Map), "the title loop dispatches the tracker request without a keypress")
    assert(!Ironmon.instance_variable_get(:@main_menu_open), "title-screen management is revoked after dispatch")
  ensure
    screen.dispose if screen && !screen.instance_variable_get(:@disposed)
  end
end

IronmonGameManagementRuntimeTests.run
