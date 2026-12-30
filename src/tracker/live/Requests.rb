#===============================================================================
# Ironmon tracker request routing and diagnostic authorization
#===============================================================================

module Ironmon
  TRACKER_MAXIMUM_ERROR_MESSAGE_CHARACTERS = 2_000
  TRACKER_DISCOVERY_RETRY_SECONDS = 1.0
  TRACKER_MAXIMUM_DIAGNOSTIC_CAPABILITIES = 128
  TRACKER_MAXIMUM_DIAGNOSTIC_CAPABILITY_CHARACTERS = 128
  TRACKER_MULTIPART_LOOKUP_COMMANDS = %w[
    prepare_run_lookup debug_pokemon_obtainability pokemon_obtainability
  ].freeze
  TRACKER_LIVE_LOOKUP_COMMANDS = %w[
    prepare_run_lookup debug_pokemon_search debug_pokemon_lookup encounter_controls
    debug_pokemon_obtainability debug_evolution_candidate_search
    debug_evolution_predecessor_search debug_fusion_material_search
    debug_wild_occurrence_search debug_trainer_occurrence_search debug_fusion_preview
  ].freeze

  def self.tracker_information_diagnostic_capability(section)
    return "pokemon.abilities" if section.to_s == "abilities"
    return "pokemon.base_stats" if section.to_s == "stats"
    return "pokemon.move_access" if section.to_s == "moves"
    return "evolution.results" if section.to_s == "evolutions"
    return "pokemon.overview"
  end

  def self.tracker_information_diagnostic_capabilities(section)
    if section.to_s == "overview" || section.to_s.empty?
      return [
        "pokemon.overview", "world.wild_encounters",
        "world.trainer_parties", "fusion.material_pairs",
        "fusion.preview_results"
      ]
    end
    if section.to_s == "evolutions"
      return ["evolution.results", "evolution.candidates"]
    end
    return [tracker_information_diagnostic_capability(section)]
  end

  class TrackerConnection
    private

    def handle_message(message)
      validate_envelope(message)
      if message["type"] == "event" && message["event"] == "tracker_connected"
        payload = message["payload"] || {}
        Ironmon::ToggleSpeed.configure(payload["toggle_speed"] || Ironmon::ToggleSpeed.default_configuration)
        catalogue_fingerprint = Ironmon.tracker_move_power_catalog_fingerprint
        @simple_move_power_supported =
          payload["simple_move_power_supported"] == true &&
          !catalogue_fingerprint.nil? &&
          payload["simple_move_power_catalogue_fingerprint"] == catalogue_fingerprint
        @session_ready = payload["management_protocol_version"] == GAME_MANAGEMENT_PROTOCOL &&
          payload["session_id"] == Ironmon.game_session_id &&
          payload["game_root"] == File.expand_path(".")
        @rival_fusion_worker_version = @session_ready ? payload["rival_fusion_worker_version"] : 0
        @wardrobe_protocol_version = @session_ready ? payload["wardrobe_protocol_version"] : 0
        @wardrobe_achievement_rewards_version = @session_ready ? payload["wardrobe_achievement_rewards_version"] : 0
        @defense_damage_profile_version = @session_ready &&
          payload["defense_damage_profile_version"] == DEFENSE_DAMAGE_PROFILE_VERSION ?
          DEFENSE_DAMAGE_PROFILE_VERSION : 0
        @last_heartbeat = Ironmon.tracker_uptime_seconds
        @doubles_roster_version = @session_ready && payload["doubles_roster_version"] == 1 ? 1 : 0
        @nickname_requests = {}
        @nickname_settings = nil
        receive_nickname_settings(payload["nickname_settings"])
        @debug_requested = payload["debug_requested"] == true
        @diagnostic_capabilities = normalize_diagnostic_capabilities(
          payload["diagnostic_capabilities"]
        )
        Ironmon.disable_tracker_auto_revive if
          !diagnostic_capability?("development.auto_revive")
        apply_feature_settings(payload["features"])
        @automatic_reset = payload["automatic_reset"] != false
        @auto_select_starter = payload["auto_select_starter"] != false
        @maximum_starter_base_stat_total = Ironmon.valid_starter_bst_ceiling(
          payload["maximum_starter_base_stat_total"]
        )
        @favorite_species_ids = normalize_favorite_species_ids(
          payload["favorite_species_ids"]
        )
        Ironmon.refresh_tracker_starter_rules
        Ironmon.reset_tracker_obtainability_worker_failures
      elsif message["type"] == "event" && message["event"] == "tracker_heartbeat"
        @last_heartbeat = Ironmon.tracker_uptime_seconds if
          (message["payload"] || {})["session_id"] == Ironmon.game_session_id
      elsif message["type"] == "event" && message["event"] == "wardrobe_achievement_rewards"
        Ironmon::Cosmetics.receive_achievement_rewards(message["payload"], self) if wardrobe_achievement_rewards_supported?
      elsif message["type"] == "event" && message["event"] == "controls_state"
        Ironmon.receive_tracker_controls(message["payload"])
      elsif message["type"] == "event" && message["event"] == "nickname_settings"
        receive_nickname_settings(message["payload"])
      elsif message["type"] == "event" && message["event"] == "nickname_result"
        receive_nickname_result(message)
      elsif message["type"] == "event" && message["event"] == "rival_fusion_result"
        Ironmon.receive_tracker_rival_fusion(message)
      elsif message["type"] == "event" &&
            message["event"] == "diagnostic_access_changed"
        payload = message["payload"] || {}
        @diagnostic_capabilities = normalize_diagnostic_capabilities(
          payload["diagnostic_capabilities"]
        )
        Ironmon.disable_tracker_auto_revive if
          !diagnostic_capability?("development.auto_revive")
      elsif message["type"] == "event" &&
            message["event"] == "area_discovery_acknowledged"
        acknowledge_area_discovery(message)
      elsif message["type"] == "request"
        @lookup_request_transfer = nil unless message["payload"].is_a?(Hash) &&
          message["payload"].key?("lookup_request_part")
        handle_request(message)
      end
    end

    def acknowledge_area_discovery(message)
      payload = message["payload"] || {}
      package_id = payload["package_id"].to_s
      return if package_id.empty?
      pending = @pending_area_discoveries[package_id]
      return if !pending
      return if message["run_id"].to_s != Ironmon.ensure_tracker_run_id.to_s
      @pending_area_discoveries.delete(package_id)
    end

    def resend_area_discoveries
      now = Ironmon.tracker_uptime_seconds
      @pending_area_discoveries.keys.each do |package_id|
        pending = @pending_area_discoveries[package_id]
        next if !pending || now < pending["next_send_at"]
        send_pending_area_discovery(package_id)
      end
    end

    def send_pending_area_discovery(package_id)
      pending = @pending_area_discoveries[package_id]
      return false if !pending || !connected?
      queue_message(event_message("area_discovery", pending["payload"]))
      pending["next_send_at"] = Ironmon.tracker_uptime_seconds +
        TRACKER_DISCOVERY_RETRY_SECONDS
      return true
    end

    def validate_envelope(message)
      if message["schema_version"] != TRACKER_SCHEMA_VERSION
        raise "Unsupported tracker schema version."
      end
      if !["event", "request", "response"].include?(message["type"])
        raise "Invalid tracker message type."
      end
      raise "Tracker message payload is missing." if !message.key?("payload")
    end

    def handle_request(message)
      request_id = message["request_id"]
      raise "Tracker request_id is missing." if !request_id.is_a?(String) || request_id.empty?
      request_payload = message["payload"]
      if request_payload.is_a?(Hash) && request_payload.key?("lookup_request_part")
        request_payload = receive_lookup_request_part(message, request_payload["lookup_request_part"])
        return unless request_payload
        message = message.merge("payload" => request_payload)
      end
      request_recipe = request_payload["recipe"] if request_payload.is_a?(Hash)
      archived = request_recipe.is_a?(Hash)
      if archived && !Ironmon.current_tracker_recipe_format?(request_recipe)
        raise TrackerLookupError.new("invalid_recipe", INCOMPATIBLE_RUN_MESSAGE)
      end
      if (archived && Ironmon.tracker_lookup_transition_pending?) ||
         ((archived || TRACKER_LIVE_LOOKUP_COMMANDS.include?(message["command"])) &&
           Ironmon.tracker_lookup_animation_active?)
        @deferred_lookup_requests ||= []
        if @deferred_lookup_requests.length >= TRACKER_MAXIMUM_DEFERRED_LOOKUP_REQUESTS
          raise TrackerLookupError.new("lookup_busy", "Lookup is waiting for the game transition.")
        end
        @deferred_lookup_requests << message
        return
      end
      profile_id = request_recipe["generation_profile_id"].to_s if
        request_recipe.is_a?(Hash)
      if profile_id && GenerationProfile::SHA256_PATTERN.match?(profile_id) &&
         !Ironmon.generation_profile_context?(profile_id)
        return Ironmon.with_generation_profile(profile_id) do
          handle_request(message)
        end
      end
      if message["command"] == "wardrobe_state"
        queue_message(success_response(request_id, Ironmon::Cosmetics.wardrobe_snapshot))
      elsif message["command"] == "wardrobe_action" || message["command"] == "wardrobe_preview"
        payload = Ironmon::Cosmetics.wardrobe_request(message["payload"], message["command"] == "wardrobe_preview")
        queue_message(success_response(request_id, payload))
      elsif message["command"] == "current_state"
        queue_message(success_response(request_id, Ironmon.tracker_current_state))
      elsif message["command"] == "game_management"
        queue_message(success_response(request_id, Ironmon.game_management_snapshot))
      elsif ["start_ironmon", "continue_ironmon"].include?(message["command"])
        result = Ironmon.request_game_management(message["command"], message["payload"])
        queue_message(success_response(request_id, result))
      elsif message["command"] == "update_settings"
        payload = message["payload"] || {}
        Ironmon::ToggleSpeed.configure(payload["toggle_speed"]) if payload["toggle_speed"]
        apply_feature_settings(payload["features"])
        @automatic_reset = payload["automatic_reset"] != false
        @auto_select_starter = payload["auto_select_starter"] != false
        @maximum_starter_base_stat_total = Ironmon.valid_starter_bst_ceiling(
          payload["maximum_starter_base_stat_total"]
        )
        @favorite_species_ids = normalize_favorite_species_ids(
          payload["favorite_species_ids"]
        )
        Ironmon.refresh_tracker_starter_rules
        queue_message(success_response(
          request_id, {
            "features" => feature_settings,
            "automatic_reset" => @automatic_reset,
            "auto_select_starter" => @auto_select_starter,
            "maximum_starter_base_stat_total" =>
              @maximum_starter_base_stat_total,
            "favorite_species_ids" => @favorite_species_ids,
            "toggle_speed" => Ironmon::ToggleSpeed.configuration
          },
          message["run_id"]
        ))
      elsif message["command"] == "reset_run"
        accepted = Ironmon.request_tracker_reset
        queue_message(success_response(
          request_id, { "accepted" => accepted }, message["run_id"]
        ))
      elsif message["command"] == "export_seeded_run"
        payload = Ironmon.tracker_seeded_run_export(message["run_id"])
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "import_seeded_run"
        payload = Ironmon.request_tracker_seed_import(
          message["payload"], message["run_id"]
        )
        queue_message(success_response(request_id, payload, message["run_id"]))
        if payload["status"] == "accepted"
          send_event("seeded_run_import_status", {
            "token_id" => payload["token_id"],
            "status" => "queued",
            "message" => "Seeded run is waiting for a safe map boundary."
          }, message["run_id"])
        end
      elsif message["command"] == "select_starter"
        payload = Ironmon.request_tracker_starter(message["payload"], message["run_id"])
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "select_adaptive_machine_set"
        payload = Ironmon.request_adaptive_machine_selection(message["payload"], message["run_id"])
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "use_battle_item"
        payload = Ironmon.request_tracker_battle_item(
          message["payload"], message["battle_id"]
        )
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "favorite_pokemon_search"
        payload = message["payload"] || {}
        payload["normal_only"] = true
        payload = Ironmon.tracker_pokemon_search_for_recipe(
          payload, nil, { :obtainability => false }
        )
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "prepare_run_lookup"
        payload = Ironmon.tracker_run_lookup_preparation(
          message["payload"], message["run_id"]
        )
        queue_obtainability_response(message, payload)
      elsif message["command"] == "encounter_controls"
        payload = Ironmon.tracker_encounter_controls(message["payload"], message["run_id"])
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "area_lookup_summary"
        payload = Ironmon.tracker_area_lookup_summary(
          message["payload"], message["run_id"]
        )
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "area_lookup_detail"
        category = (message["payload"] || {})["category"].to_s
        payload = Ironmon.tracker_area_lookup_detail(
          message["payload"], message["run_id"],
          diagnostic_capability?(area_diagnostic_capability(category))
        )
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "pokemon_sprites"
        payload = Ironmon.tracker_pokemon_sprites(message["payload"])
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "pokemon_search"
        payload = Ironmon.tracker_pokemon_search(message["payload"], message["run_id"])
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "pokemon_lookup"
        payload = Ironmon.tracker_pokemon_lookup(message["payload"], message["run_id"])
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "pokemon_obtainability"
        payload = Ironmon.tracker_obtainability(
          message["payload"], message["run_id"]
        )
        queue_obtainability_response(message, payload)
      elsif message["command"] == "evolution_candidate_search"
        payload = Ironmon.tracker_evolution_candidate_search(
          message["payload"], message["run_id"]
        )
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "evolution_predecessor_search"
        payload = Ironmon.tracker_evolution_predecessor_search(
          message["payload"], message["run_id"]
        )
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "fusion_material_search"
        payload = Ironmon.tracker_fusion_material_search(
          message["payload"], message["run_id"]
        )
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "wild_occurrence_search"
        payload = Ironmon.tracker_wild_occurrence_search(
          message["payload"], message["run_id"]
        )
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "trainer_occurrence_search"
        payload = Ironmon.tracker_trainer_occurrence_search(
          message["payload"], message["run_id"]
        )
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "fusion_preview"
        payload = Ironmon.tracker_fusion_preview(message["payload"], message["run_id"])
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "debug_inspect_pokemon"
        inspection_payload = message["payload"] || {}
        require_diagnostic_capabilities([
          inspection_diagnostic_capability(inspection_payload)
        ])
        require_any_diagnostic_capability(
          Ironmon.tracker_information_diagnostic_capabilities(
            inspection_payload["section"]
          )
        )
        payload = Ironmon.tracker_debug_inspect_pokemon(message["payload"])
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "debug_run_diagnostics"
        require_any_diagnostic_capability([
          "run.configuration", "run.seed", "run.generator_manifests",
          "evolution.generator_details"
        ])
        payload = Ironmon.tracker_debug_run_diagnostics
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "debug_development_state"
        require_any_diagnostic_capability(
          Ironmon::TRACKER_DEVELOPMENT_CAPABILITIES
        )
        development_payload = message["payload"] || {}
        include_catalogs = development_payload["include_catalogs"] != false
        include_evolutions =
          development_payload["include_evolutions"] != false
        payload = Ironmon.tracker_development_state(
          include_catalogs, include_evolutions, development_payload
        )
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "debug_development_action"
        development_payload = message["payload"] || {}
        action = development_payload["action"].to_s
        capability = Ironmon::TRACKER_DEVELOPMENT_ACTION_CAPABILITIES[action]
        require_diagnostic_capabilities([capability].compact)
        if Ironmon.experimental_doubles? && message["run_id"].to_s != Ironmon.ensure_tracker_run_id.to_s
          raise Ironmon::TrackerDebugError.new("run_changed", "The active run has changed.")
        end
        payload = Ironmon.tracker_development_action(development_payload)
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "debug_pokemon_search"
        require_diagnostic_capabilities(["pokemon.all_active"])
        payload = Ironmon.tracker_debug_pokemon_search(message["payload"])
        Ironmon.tracker_debug_search_trace("queue_started")
        queue_message(success_response(request_id, payload, message["run_id"]))
        Ironmon.tracker_debug_search_trace("queue_ready")
        Ironmon.finish_tracker_debug_search_trace
      elsif message["command"] == "debug_pokemon_lookup"
        section = (message["payload"] || {})["section"].to_s
        require_diagnostic_capabilities([
          "pokemon.all_active",
          Ironmon.tracker_information_diagnostic_capability(section)
        ])
        payload = Ironmon.tracker_debug_pokemon_lookup(message["payload"])
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "debug_pokemon_obtainability"
        require_diagnostic_capabilities(
          Ironmon::TRACKER_OBTAINABILITY_DIAGNOSTIC_CAPABILITIES
        )
        payload = Ironmon.tracker_debug_obtainability(message["payload"])
        queue_obtainability_response(message, payload)
      elsif message["command"] == "debug_evolution_candidate_search"
        require_diagnostic_capabilities([
          pokemon_source_diagnostic_capability(message["payload"] || {}),
          "evolution.candidates"
        ])
        payload = Ironmon.tracker_debug_evolution_candidate_search(
          message["payload"]
        )
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "debug_evolution_predecessor_search"
        require_diagnostic_capabilities([
          pokemon_source_diagnostic_capability(message["payload"] || {}),
          "evolution.results"
        ])
        payload = Ironmon.tracker_debug_evolution_predecessor_search(
          message["payload"]
        )
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "debug_fusion_material_search"
        require_diagnostic_capabilities([
          pokemon_source_diagnostic_capability(message["payload"] || {}),
          "fusion.material_pairs"
        ])
        payload = Ironmon.tracker_debug_fusion_material_search(
          message["payload"]
        )
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "debug_wild_occurrence_search"
        require_diagnostic_capabilities([
          pokemon_source_diagnostic_capability(message["payload"] || {}),
          "world.wild_encounters"
        ])
        payload = Ironmon.tracker_debug_wild_occurrence_search(message["payload"])
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "debug_trainer_occurrence_search"
        require_diagnostic_capabilities([
          pokemon_source_diagnostic_capability(message["payload"] || {}),
          "world.trainer_parties"
        ])
        payload = Ironmon.tracker_debug_trainer_occurrence_search(message["payload"])
        queue_message(success_response(request_id, payload, message["run_id"]))
      elsif message["command"] == "debug_fusion_preview"
        require_diagnostic_capabilities(["fusion.preview_results"])
        payload = Ironmon.tracker_debug_fusion_preview(message["payload"])
        queue_message(success_response(request_id, payload, message["run_id"]))
      else
        queue_message(error_response(request_id, "unknown_command", "The game does not support this tracker command."))
      end
    rescue Ironmon::TrackerLookupError, Ironmon::TrackerDebugError => e
      queue_message(error_response(request_id, e.code, e.message, message["run_id"]))
    rescue Ironmon::GenerationProfileUnavailable => e
      queue_message(error_response(
        request_id, "generation_profile_unavailable", e.message,
        message["run_id"]
      ))
    rescue Exception => e
      queue_message(error_response(request_id, "lookup_failed", e.message, message["run_id"]))
    end

    def receive_lookup_request_part(message, part)
      unless TRACKER_MULTIPART_LOOKUP_COMMANDS.include?(message["command"]) &&
          part.is_a?(Hash) && part["version"] == LOOKUP_REQUEST_ENCODING_VERSION
        raise ArgumentError
      end
      total, index, count = part.values_at("uncompressed_bytes", "index", "count")
      unless total.is_a?(Integer) && total.between?(1, LOOKUP_REQUEST_MAXIMUM_BYTES) &&
          count == (total + LOOKUP_REQUEST_PART_BYTES - 1) / LOOKUP_REQUEST_PART_BYTES &&
          index.is_a?(Integer) && index.between?(0, count - 1)
        raise ArgumentError
      end
      identity = message.values_at("request_id", "command", "run_id", "battle_id")
      if index == 0 && (!@lookup_request_transfer || @lookup_request_transfer[:identity] != identity)
        @lookup_request_transfer = { identity: identity, total: total, index: 0, bytes: "".b }
      end
      transfer = @lookup_request_transfer
      unless transfer && transfer[:identity] == identity && transfer[:total] == total && transfer[:index] == index
        raise ArgumentError
      end
      length = [LOOKUP_REQUEST_PART_BYTES, total - index * LOOKUP_REQUEST_PART_BYTES].min
      data = part["data"]
      raise ArgumentError unless data.is_a?(String) && data.bytesize == ((length + 2) / 3) * 4
      decoded = data.unpack1("m0")
      raise ArgumentError unless decoded.bytesize == length
      transfer[:bytes] << decoded
      transfer[:index] += 1
      return nil if transfer[:index] < count

      @lookup_request_transfer = nil
      payload = normalize_json(HTTPLite::JSON.parse(transfer[:bytes].force_encoding(Encoding::UTF_8)))
      raise ArgumentError unless payload.is_a?(Hash) && !payload.key?("lookup_request_part")
      return payload
    rescue StandardError
      @lookup_request_transfer = nil
      raise TrackerLookupError.new("invalid_query", "The tracker lookup request parts were invalid.")
    end

    def resume_deferred_lookup_request
      return if !@deferred_lookup_requests || @deferred_lookup_requests.empty?
      return if Ironmon.tracker_lookup_animation_active? || Ironmon.tracker_lookup_transition_pending?
      message = @deferred_lookup_requests.shift
      if TRACKER_LIVE_LOOKUP_COMMANDS.include?(message["command"]) && message["run_id"] &&
         message["run_id"] != Ironmon.ensure_tracker_run_id
        queue_message(error_response(message["request_id"], "run_mismatch",
          "The active Ironmon run changed during the transition.", message["run_id"]))
        return
      end
      handle_request(message)
    end

    def normalize_favorite_species_ids(values)
      return [] if !values.is_a?(Array)
      identifiers = values.map { |value| value.to_s.split(":", 2)[0].upcase }
      return identifiers.reject { |value| value.empty? }.
        map { |value| "#{value}:0" }.uniq
    end

    def normalize_diagnostic_capabilities(values)
      return [] if !values.is_a?(Array)
      return [] if values.length > TRACKER_MAXIMUM_DIAGNOSTIC_CAPABILITIES
      normalized = []
      values.each do |value|
        return [] if !value.is_a?(String) || value.empty?
        return [] if value.length > TRACKER_MAXIMUM_DIAGNOSTIC_CAPABILITY_CHARACTERS
        return [] if !TRACKER_DIAGNOSTIC_CAPABILITIES.include?(value)
        return [] if normalized.include?(value)
        normalized << value
      end
      return normalized
    end

    def require_diagnostic_capabilities(capabilities)
      return true if diagnostic_capabilities?(*capabilities)
      raise Ironmon::TrackerDebugError.new(
        "debug_forbidden",
        "The tracker has not granted every required diagnostic capability."
      )
    end

    def require_any_diagnostic_capability(capabilities)
      return true if any_diagnostic_capability?(*capabilities)
      raise Ironmon::TrackerDebugError.new(
        "debug_forbidden",
        "The tracker has not granted access to any requested diagnostic section."
      )
    end

    def inspection_diagnostic_capability(payload)
      target = payload["target"].to_s
      return "pokemon.current_player" if target == "player"
      return "pokemon.current_enemies" if target == "enemy"
      raise Ironmon::TrackerDebugError.new(
        "invalid_target",
        "Only the represented current player or current enemy may be inspected."
      )
    end

    def pokemon_source_diagnostic_capability(payload)
      return "pokemon.all_active" if payload["target"].to_s.empty?
      return inspection_diagnostic_capability(payload)
    end

    def area_diagnostic_capability(category)
      return "world.trainer_parties" if category == "trainer"
      return "world.wild_encounters" if category == "encounter"
      return "world.items"
    end

    def debug_authorized?
      return $DEBUG == true && @debug_requested == true
    end

    def success_response(request_id, payload, run_id = nil)
      return {
        "schema_version" => TRACKER_SCHEMA_VERSION,
        "type" => "response",
        "request_id" => request_id,
        "run_id" => run_id || Ironmon.ensure_tracker_run_id,
        "battle_id" => Ironmon.tracker_battle_id,
        "sent_at" => Ironmon.tracker_timestamp,
        "success" => true,
        "payload" => payload
      }
    end

    def error_response(request_id, code, message, run_id = nil)
      error_message = message.to_s
      suffix = "... [truncated]"
      if error_message.length > TRACKER_MAXIMUM_ERROR_MESSAGE_CHARACTERS
        retained = TRACKER_MAXIMUM_ERROR_MESSAGE_CHARACTERS - suffix.length
        error_message = error_message[0, retained] + suffix
      end
      return {
        "schema_version" => TRACKER_SCHEMA_VERSION,
        "type" => "response",
        "request_id" => request_id,
        "run_id" => run_id || Ironmon.ensure_tracker_run_id,
        "battle_id" => Ironmon.tracker_battle_id,
        "sent_at" => Ironmon.tracker_timestamp,
        "success" => false,
        "error" => { "code" => code, "message" => error_message },
        "payload" => {}
      }
    end
  end
end
