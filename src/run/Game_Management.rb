#===============================================================================
# Tracker-owned Ironmon creation, title-menu loading and recoverable session gate
#===============================================================================
require "digest"

module Ironmon
  GAME_MANAGEMENT_PROTOCOL = 1
  TRACKER_HEARTBEAT_TIMEOUT = 8.0
  @game_starting = true
  class TrackerRequiredError < StandardError; end

  def self.game_session_id
    @game_session_id ||= "#{Process.pid}:#{Time.now.to_f}:#{rand(2_147_483_647)}"
  end

  def self.tracker_ready?
    return tracker_connection.session_ready?
  end

  def self.automatic_reset_enabled?
    return tracker_connection.automatic_reset?
  end

  def self.saved_ironmon?(data)
    global = data.is_a?(Hash) ? (data[:global_metadata] || data["global_metadata"]) : nil
    return global && global.ironmon_mode == true
  end

  def self.current_run_save?(data)
    return false unless saved_ironmon?(data)
    global = data[:global_metadata] || data["global_metadata"]
    return global.ironmon_run_format_version == RUN_FORMAT_VERSION
  end

  def self.validate_run_save_format!(data)
    raise GenerationProfileUnavailable, INCOMPATIBLE_RUN_MESSAGE unless current_run_save?(data)
  end

  def self.tracker_can_load_save?(data)
    return false unless tracker_ready?
    global = data[:global_metadata]
    config = global && global.ironmon_configuration
    return !config.is_a?(Configuration) || !config.doubles? || tracker_doubles_supported?
  end

  def self.game_menu_allows_load?(data)
    return true unless saved_ironmon?(data)
    begin
      validate_run_save_format!(data)
      profile_id = saved_run_generation_profile_id(data)
      generation_profile(profile_id) if profile_id
      return true if tracker_can_load_save?(data)
      message = _INTL("Connect a compatible Ironmon tracker before continuing this save.")
    rescue GenerationProfileUnavailable => error
      message = _INTL(error.message)
    end
    close_game_menu
    pbMessage(message)
    return false
  end

  def self.save_revision(slot)
    path = SaveData.get_full_path(slot)
    return "empty" if !File.file?(path)
    return Digest::SHA256.hexdigest(File.binread(path))
  end

  def self.tracker_save_preview(data, player, cached_art_only: false)
    preview = {}
    if data[:frame_count] && Graphics.frame_rate.to_i > 0
      preview["play_seconds"] = data[:frame_count].to_i / Graphics.frame_rate.to_i
    end
    return preview unless player
    preview["badge_flags"] = Array.new(TRACKER_GYM_BADGE_COUNT) { |index| !!player.badges[index] }
    lead = player.party.first
    if lead
      preview["lead_name"] = lead.name.to_s
      preview["lead_level"] = lead.level
      preview["lead_types"] = tracker_active_types(lead)
      # Saving must not roll a new sprite or start a download for the live party.
      if cached_art_only
        preview["lead_sprite_path"] = tracker_live_sprite_paths[tracker_sprite_cache_key(lead.pif_sprite)]
      else
        preview["lead_sprite_path"] = tracker_sprite_path(lead)
      end
    end
    return preview
  rescue StandardError
    # Optional art and legacy metadata must never change save eligibility.
    return preview
  end

  def self.game_management_state
    return @management_screen_state if @main_menu_open
    return @game_starting ? "starting" : "gameplay"
  end

  def self.game_management_snapshot
    snapshot = { "protocol_version" => GAME_MANAGEMENT_PROTOCOL,
      "state" => game_management_state,
      "menu_id" => @main_menu_open ? @main_menu_id : nil, "slots" => [] }
    return snapshot if !@main_menu_open
    @management_slot_snapshots ||= {}
    (SaveData::MANUAL_SLOTS + SaveData::AUTO_SLOTS).each do |slot|
      path = SaveData.get_full_path(slot)
      signature = File.file?(path) ? [File.size(path), File.mtime(path).to_f] : nil
      cached = @management_slot_snapshots[slot]
      if cached && cached[0] == signature
        snapshot["slots"] << cached[1]
        next
      end
      entry = game_save_slot(slot, signature && signature[1].to_i)
      snapshot["slots"] << entry
      @management_slot_snapshots[slot] = [signature, entry]
    end
    return snapshot
  end

  def self.game_save_slot(slot, modified_seconds, just_saved: nil)
    entry = { "slot" => slot, "manual" => SaveData::MANUAL_SLOTS.include?(slot),
      "revision" => save_revision(slot), "occupied" => !modified_seconds.nil?,
      "ironmon" => false, "loadable" => false }
    return entry unless entry["occupied"]
    begin
      data = just_saved || SaveData.read_from_file(SaveData.get_full_path(slot))
      entry["ironmon"] = !!saved_ironmon?(data)
      entry["loadable"] = !just_saved.nil? || SaveData.valid?(data)
      player = data[:player]
      entry["trainer"] = player ? player.name.to_s : ""
      entry["badges"] = player ? player.badge_count : 0
      if entry["ironmon"]
        global = data[:global_metadata]
        rules = global.ironmon_configuration || Configuration.new
        entry["loadable"] &&= current_run_save?(data) && rules.is_a?(Configuration) && rules.current?
        if entry["loadable"]
          entry.merge!(tracker_save_preview(data, player, cached_art_only: !just_saved.nil?))
          entry["modified_seconds"] = modified_seconds
          entry["rules"] = tracker_run_rules(rules) if global.ironmon_configuration
        end
        ledger = global.ironmon_run_ledger
        attempt = ledger.is_a?(Hash) ? ledger["current_attempt"] : nil
        entry["attempt_number"] = attempt["attempt_number"] if attempt.is_a?(Hash)
      end
      map = data[:map_factory]
      entry["location"] = map && map.map ? pbGetMapNameFromId(map.map.map_id) : ""
    rescue StandardError
      entry["loadable"] = false
    end
    return entry
  end

  def self.publish_save_preview(slot)
    return if @management_staging_slot || !$Trainer || !$PokemonGlobal || !$PokemonGlobal.ironmon_mode
    slot ||= $Trainer.save_slot
    return unless SaveData::MANUAL_SLOTS.include?(slot) && tracker_ready?
    # Hash only the committed slot. Reuse the values just written instead of
    # deserializing a second copy of the world or rescanning the other saves.
    modified = File.mtime(SaveData.get_full_path(slot)).to_i
    data = { :player => $Trainer, :global_metadata => $PokemonGlobal,
      :map_factory => $MapFactory, :frame_count => SpeedClock.playtime_frame_count }
    entry = game_save_slot(slot, modified, just_saved: data)
    tracker_connection.send_event("save_preview", entry) if entry["loadable"] && entry["revision"] != "empty"
  rescue StandardError => error
    echoln "Ironmon save preview unavailable: #{error.message}"
  end

  def self.open_game_menu(screen, state = "main_menu")
    @game_starting = false
    @load_screen = screen
    @management_slot_snapshots = {}
    @main_menu_id = "#{game_session_id}:#{rand(2_147_483_647)}"
    @main_menu_open = true
    @management_screen_state = state
  end

  def self.close_game_menu
    @main_menu_open = false
    @management_screen_state = nil
    @load_screen = nil
    @game_management_request = nil
  end

  def self.request_game_management(command, payload)
    raise "Return to the game's title screen or main menu first." if !@main_menu_open
    raise "A compatible tracker must be connected." if !tracker_ready?
    raise "A game action is already pending." if @game_management_request
    raise "The main menu has changed. Refresh and try again." if
      !payload.is_a?(Hash) || payload["menu_id"] != @main_menu_id
    slot = payload["slot"]
    allowed = command == "start_ironmon" ? SaveData::MANUAL_SLOTS :
      SaveData::MANUAL_SLOTS + SaveData::AUTO_SLOTS
    raise "Invalid save slot." if !allowed.include?(slot)
    raise "The save has changed. Refresh and try again." if
      payload["revision"] != save_revision(slot)
    if command == "start_ironmon"
      raise "Confirm overwriting this save first." if
        File.file?(SaveData.get_full_path(slot)) && payload["overwrite"] != true
      rules = payload["rules"]
      if rules.is_a?(Hash) && rules["run_format"] == Configuration::DOUBLES_FORMAT && !tracker_doubles_supported?
        raise "Experimental Doubles requires a tracker with two-runner support."
      end
      raise "Invalid Ironmon rules." if !rules.is_a?(Hash) ||
        (rules.keys - ["run_format"]).sort != ["starter_policy", "trainer_policy", "unfusion_setting", "wild_policy"] ||
        (rules.key?("run_format") && rules["run_format"] != Configuration::DOUBLES_FORMAT) ||
        !Configuration::POLICY_IDS.map(&:to_s).include?(rules["wild_policy"]) ||
        !Configuration::POLICY_IDS.map(&:to_s).include?(rules["trainer_policy"]) ||
        !Configuration::POLICY_IDS.map(&:to_s).include?(rules["starter_policy"]) ||
        !Configuration::UNFUSION_SETTING_IDS.map(&:to_s).include?(rules["unfusion_setting"])
    else
      data = SaveData.read_from_file(SaveData.get_full_path(slot))
      raise "This slot is not a valid Ironmon save." if
        !saved_ironmon?(data) || !SaveData.valid?(data)
      validate_run_save_format!(data)
    end
    @game_management_request = Marshal.load(Marshal.dump(payload.merge("command" => command)))
    return { "accepted" => true }
  end

  def self.dispatch_game_management
    return if !@main_menu_open || !@game_management_request
    return if !tracker_connection.output_drained?
    # The response has been flushed before unwinding the title-menu chooser.
    request = @game_management_request
    @game_management_request = nil
    throw :ironmon_game_management, request
  end

  def self.open_tracker_run(request, load_screen = PokemonLoadScreen.allocate)
    if request["command"] == "continue_ironmon"
      StartupPreparation.with_continue_progress { perform_game_management(request, load_screen) }
    else
      perform_game_management(request, load_screen)
    end
  rescue StandardError => error
    if request["command"] == "continue_ironmon"
      recover_tracker_continue
    else
      $scene = Scene_Intro.new
    end
    pbMessage(_INTL("Ironmon could not open this run: {1}", error.message))
  end

  def self.recover_tracker_continue
    # Game.load can install a map and announce a run before preparation fails.
    # Leave gameplay before the error dialog starts pumping frames.
    $scene = TrackerStandby.new
    @game_starting = true
    SaveData.mark_values_as_unloaded
    $Trainer = $PokemonGlobal = $game_map = $MapFactory = nil
    @tracker_player_pokemon = @tracker_player_json = nil
    reset_player_fusion_mapper_cache
    deactivate_run_generation_profile
    clear_tracker_controls
    # Replace any early run_started snapshot with the inactive menu state.
    begin
      tracker_connection.send_run_started
    rescue StandardError => error
      echoln "Ironmon could not refresh the tracker after a failed Continue: #{error.message}"
    end
  end

  def self.perform_game_management(request, load_screen = nil)
    raise "The tracker disconnected. Try again." if !tracker_ready?
    slot = request["slot"]
    raise "The save has changed. Try again." if request["revision"] != save_revision(slot)
    if request["command"] == "continue_ironmon"
      data = SaveData.read_from_file(SaveData.get_full_path(slot))
      raise "This is not a valid Ironmon save." if !saved_ironmon?(data) || !SaveData.valid?(data)
      validate_run_save_format!(data)
      SaveData.mark_values_as_unloaded
      Game.load(data)
      $game_switches[SWITCH_V5_1] = true
      raise "The game's load screen is unavailable." if !load_screen
      load_screen.ensureCorrectDifficulty
      load_screen.setGameMode
      initialize_alt_sprite_substitutions
      $PokemonGlobal.autogen_sprites_cache = {}
      preload_party(data[:player])
      return true
    end
    path = SaveData.get_full_path(slot)
    checkpoint = checkpoint_path_for_slot(slot)
    old_save = File.file?(path) ? File.binread(path) : nil
    old_checkpoint = File.file?(checkpoint) ? File.binread(checkpoint) : nil
    begin
      deactivate_run_generation_profile
      SaveData.mark_values_as_unloaded
      Game.start_new
      rules = request["rules"]
      self.configuration = Configuration.new(rules["wild_policy"], rules["trainer_policy"], rules["unfusion_setting"], false, rules["starter_policy"], rules["run_format"])
      $Trainer.save_slot = slot
      raise generation_error_message if !apply_preset(:new_run, nil, false)
      raise "The tracker disconnected. Try again." if !tracker_ready?
      raise "The new Ironmon game could not be saved." if !save_new_ironmon_slot(slot)
      File.delete(checkpoint) if File.file?(checkpoint)
      initialize_alt_sprite_substitutions
      start_tracker_run
      publish_save_preview(slot)
      return true
    rescue Exception
      restore_management_file(path, old_save)
      restore_management_file(checkpoint, old_checkpoint)
      $PokemonGlobal.ironmon_mode = false if $PokemonGlobal
      raise
    end
  end

  def self.save_new_ironmon_slot(slot)
    path = SaveData.get_full_path(slot)
    temporary = "#{path}.ironmon-new"
    Game.backup_savefile(path, slot)
    @management_staging_slot = slot
    @management_staging_path = temporary
    saved = Game.save(slot, false, safe: true)
    @management_staging_slot = nil
    @management_staging_path = nil
    return false if !saved
    data = SaveData.read_from_file(temporary)
    raise "The new Ironmon save did not validate." if !SaveData.valid?(data) || !saved_ironmon?(data)
    validate_run_save_format!(data)
    File.rename(temporary, path)
    return true
  ensure
    @management_staging_slot = nil
    @management_staging_path = nil
    File.delete(temporary) if temporary && File.file?(temporary)
  end

  def self.restore_management_file(path, bytes)
    if bytes
      temporary = "#{path}.ironmon-restore"
      File.binwrite(temporary, bytes)
      File.delete(path) if File.file?(path)
      File.rename(temporary, path)
    elsif File.file?(path)
      File.delete(path)
    end
  end

  def self.tracker_ready_for_current_format?
    return tracker_ready? && (!experimental_doubles? || tracker_doubles_supported?)
  end

  def self.wait_for_tracker_session
    return if !$scene.is_a?(Scene_Map) || !active? || tracker_ready_for_current_format? || checkpoint_reset_loading? || restoring_live_snapshot? ||
      @waiting_for_tracker || @management_load_screen || @reset_in_progress || @seed_import_in_progress
    tick_active_run_duration
    waiting = @waiting_for_tracker = true
    viewport = Viewport.new(0, 0, Graphics.width, Graphics.height)
    viewport.z = 999999
    sprite = Sprite.new(viewport)
    sprite.bitmap = Bitmap.new(Graphics.width, Graphics.height)
    message = experimental_doubles? ? "Connect a Doubles-compatible tracker to continue." : "Reconnect the tracker to continue this attempt."
    loop do
      draw_tracker_pause(sprite.bitmap, "Ironmon paused", message)
      until tracker_ready_for_current_format?
        Graphics.ironmon_runtime_hooks_original_update
        Input.update
        update_tracker_connection
      end
      break unless rival_fusion_reconnect_needed?
      draw_tracker_pause(sprite.bitmap, "Preparing fusion recipes")
      begin
        StartupPreparation.prepare_reconnected_rival_fusion
        break if tracker_ready_for_current_format?
      rescue StandardError => error
        if tracker_ready_for_current_format?
          echoln "Ironmon reconnect preparation: #{error.message}"
          draw_tracker_pause(sprite.bitmap, "Fusion recipes unavailable", "Press Confirm to retry, or reconnect the tracker.")
          loop do
            Graphics.ironmon_runtime_hooks_original_update
            Input.update
            update_tracker_connection
            break if !tracker_ready_for_current_format? || Input.trigger?(Input::USE)
          end
        end
      end
    end
    Input.update
  ensure
    if waiting
      sprite.bitmap.dispose if sprite && sprite.bitmap
      sprite.dispose if sprite
      viewport.dispose if viewport
      resume_run_duration
      @waiting_for_tracker = false
    end
  end

  def self.draw_tracker_pause(bitmap, heading, message = nil)
    bitmap.clear
    bitmap.fill_rect(0, 0, Graphics.width, Graphics.height, Color.new(9, 13, 18, 235))
    bitmap.font.size = 22
    bitmap.draw_text(0, Graphics.height / 2 - (message ? 50 : 20), Graphics.width, 40, heading, 1)
    return if !message
    bitmap.font.size = 16
    bitmap.draw_text(0, Graphics.height / 2, Graphics.width, 40, message, 1)
  end
end

module IronmonGameTitleScreen
  def main
    return super unless ENV.delete("IRONMON_TRACKER_LAUNCH") == "1"
    updateCreditsFile unless File.exist?(Settings::CREDITS_FILE_PATH)
    request = Ironmon::TrackerStandby.new.wait_for_request
    return super unless request
    Ironmon.open_tracker_run(request)
    Graphics.freeze
  end

  def closeTitle
    Ironmon.close_game_menu
    super
  end

  def closeTitleDelete
    Ironmon.close_game_menu
    super
  end

  def update
    Ironmon.open_game_menu(nil, "title_screen")
    request = catch(:ironmon_game_management) { super; nil }
    return if !request
    Ironmon.close_game_menu
    pbBGMStop(1.0)
    disposeTitle
    Ironmon.open_tracker_run(request)
  ensure
    Ironmon.close_game_menu
  end
end

module IronmonGameMenuScreen
  def load_specific_backup(file_path)
    data = super
    return data if Ironmon.game_menu_allows_load?(data)
  end

  def pbStartLoadScreen
    request = catch(:ironmon_game_management) { super; nil }
    return if !request
    Ironmon.close_game_menu
    @scene.pbEndScene
    Ironmon.open_tracker_run(request, self)
  rescue Ironmon::TrackerRequiredError => error
    pbMessage(error.message)
    $scene = Scene_Intro.new
    return
  ensure
    Ironmon.close_game_menu
  end
end

module IronmonGameMenuChooser
  def pbChoose(commands, continue_idx)
    screen = Ironmon.instance_variable_get(:@management_load_screen)
    Ironmon.open_game_menu(screen)
    loop do
      command = super
      data = screen ? screen.instance_variable_get(:@save_data) : nil
      return command if command != continue_idx || Ironmon.game_menu_allows_load?(data)
      Ironmon.open_game_menu(screen)
    end
  ensure
    Ironmon.close_game_menu
  end
end

module IronmonGameMenuOwner
  def pbStartLoadScreen
    Ironmon.instance_variable_set(:@management_load_screen, self)
    super
  ensure
    Ironmon.instance_variable_set(:@management_load_screen, nil)
  end
end

module IronmonGameLoadGate
  def load(data)
    Ironmon.validate_run_save_format!(data) if Ironmon.saved_ironmon?(data)
    if Ironmon.saved_ironmon?(data) && !Ironmon.checkpoint_reset_loading? && !Ironmon.restoring_live_snapshot? && !Ironmon.tracker_can_load_save?(data)
      raise Ironmon::TrackerRequiredError, "Connect the Ironmon tracker before loading this save." unless Ironmon.tracker_ready?
      raise Ironmon::TrackerRequiredError, "Experimental Doubles requires a tracker with two-runner support."
    end
    super
  end
end

module IronmonStagedSavePath
  def get_full_path(slot)
    if slot == Ironmon.instance_variable_get(:@management_staging_slot)
      path = Ironmon.instance_variable_get(:@management_staging_path)
      return path if path
    end
    super
  end
end

PokemonLoadScreen.prepend(IronmonGameMenuScreen)
Scene_Intro.prepend(IronmonGameTitleScreen)
PokemonLoadScreen.prepend(IronmonGameMenuOwner)
PokemonLoad_Scene.prepend(IronmonGameMenuChooser)
Game.singleton_class.prepend(IronmonGameLoadGate)
SaveData.singleton_class.prepend(IronmonStagedSavePath)
Ironmon.register_game_save_hook(:save_preview, nil, proc do |slot, auto, _safe, result, _previous|
  Ironmon.publish_save_preview(slot) if result && !auto
end)
