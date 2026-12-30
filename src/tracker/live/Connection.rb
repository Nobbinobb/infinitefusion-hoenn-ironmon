#===============================================================================
# Ironmon tracker connection
#===============================================================================

require "socket"
require "zlib"

module Ironmon
  TRACKER_FEATURE_NAMES = %w[
    achievement_popups repel_counter speed_indicator battle_quick_items
    quick_run favorite_clause enforce_bst_limit encounter_ban
    encounter_controls encounter_time encounter_weather encounter_boost
    encounter_same encounter_mixed
  ].freeze
  TRACKER_OPT_IN_FEATURES = %w[encounter_controls encounter_time encounter_weather
                                encounter_boost encounter_same encounter_mixed].freeze

  def self.feature_enabled?(name)
    connection = tracker_connection
    return !connection.respond_to?(:feature_enabled?) || connection.feature_enabled?(name)
  end

  TRACKER_HOST = "127.0.0.1"
  TRACKER_PORT = 38_521
  TRACKER_SCHEMA_VERSION = 1
  TRACKER_RECONNECT_SECONDS = 2.0
  TRACKER_UPTIME_UNITS_PER_SECOND = 1_000_000.0
  TRACKER_MAXIMUM_MESSAGE_BYTES = 1_048_576
  LOOKUP_REQUEST_ENCODING_VERSION = 1
  LOOKUP_REQUEST_PART_BYTES = 96 * 1024
  LOOKUP_REQUEST_MAXIMUM_BYTES = 16 * 1024 * 1024
  LOOKUP_RESPONSE_ENCODING_VERSION = 1
  LOOKUP_RESPONSE_PART_BYTES = 256 * 1024
  LOOKUP_RESPONSE_MAXIMUM_BYTES = 16 * 1024 * 1024
  TRACKER_OUTPUT_WRITE_BYTES = 65_536
  TRACKER_INPUT_READ_BYTES = 16_384
  TRACKER_INPUT_UPDATE_BYTES = 128 * 1024
  TRACKER_MAXIMUM_DEFERRED_LOOKUP_REQUESTS = 16
  TRACKER_JSON_STRING_ESCAPES = {
    "\b" => "\\b", "\t" => "\\t", "\n" => "\\n", "\f" => "\\f", "\r" => "\\r",
    '"' => '\\"', "\\" => "\\\\"
  }.freeze
  TRACKER_JSON_ESCAPE_PATTERN = /["\\\x00-\x1f]/
  TRACKER_DIAGNOSTIC_CAPABILITIES = [
    "development.auto_revive",
    "development.change_ability",
    "development.change_moves",
    "development.evolution",
    "development.full_heal",
    "development.give_item",
    "development.level",
    "development.swap_pokemon",
    "evolution.candidates",
    "evolution.generator_details",
    "evolution.results",
    "fusion.material_pairs",
    "fusion.preview_results",
    "pokemon.abilities",
    "pokemon.all_active",
    "pokemon.base_stats",
    "pokemon.current_enemies",
    "pokemon.current_player",
    "pokemon.move_access",
    "pokemon.overview",
    "run.configuration",
    "run.generator_manifests",
    "run.seed",
    "world.items",
    "world.trainer_parties",
    "world.wild_encounters"
  ]
  def self.tracker_uptime_seconds
    return System.uptime.to_f / TRACKER_UPTIME_UNITS_PER_SECOND
  end

  def self.tracker_json_generate(value)
    case value
    when Hash
      return value.encoded_json if value.is_a?(PreparedTrackerJsonObject)
      entries = value.map do |key, child|
        "#{tracker_json_string(key)}:#{tracker_json_generate(child)}"
      end
      return "{#{entries.join(",")}}"
    when Array
      return "[#{value.map { |child| tracker_json_generate(child) }.join(",")}]"
    when String, Symbol
      return tracker_json_string(value)
    when TrueClass, FalseClass
      return value.to_s
    when NilClass
      return "null"
    when Numeric
      return value.to_s
    end
    raise "Unsupported tracker JSON value #{value.class}."
  end

  def self.tracker_json_string(value)
    text = value.to_s
    text = text.dup.force_encoding(Encoding::UTF_8) if text.encoding == Encoding::ASCII_8BIT
    native_utf8 = text.encoding == Encoding::UTF_8
    ascii_bytes = text.encoding.ascii_compatible? && text.ascii_only?
    escaped = if native_utf8 || ascii_bytes
                text.gsub(TRACKER_JSON_ESCAPE_PATTERN) do |character|
                  TRACKER_JSON_STRING_ESCAPES[character] || sprintf("\\u%04x", character.ord)
                end.force_encoding(Encoding::UTF_8)
              else
                text.each_codepoint.map do |codepoint|
                  case codepoint
                  when 0x08 then "\\b"
                  when 0x09 then "\\t"
                  when 0x0A then "\\n"
                  when 0x0C then "\\f"
                  when 0x0D then "\\r"
                  when 0x22 then '\\"'
                  when 0x5C then "\\\\"
                  else
                    codepoint < 0x20 ? sprintf("\\u%04x", codepoint) : codepoint.chr(Encoding::UTF_8)
                  end
                end.join
              end
    return "\"#{escaped}\""
  end

  # Fusion jobs are immutable once offered to the tracker. Encode their long
  # proof lists during preparation so sending or retrying one fits in a frame.
  class PreparedTrackerJsonObject < Hash
    attr_reader :encoded_json

    def initialize(fields)
      super()
      replace(fields)
      entries = map do |key, value|
        yield
        if value.is_a?(Array)
          chunks = value.each_slice(8).map do |rows|
            yield
            rows.map { |row| Ironmon.tracker_json_generate(row) }.join(",")
          end
          encoded = "[#{chunks.join(",")}]"
        else
          encoded = Ironmon.tracker_json_generate(value)
        end
        "#{Ironmon.tracker_json_string(key)}:#{encoded}"
      end
      @encoded_json = "{#{entries.join(",")}}".freeze
      freeze
    end
  end

  class TrackerConnection
    def initialize
      @socket = nil
      @connect_thread = nil
      @pending_socket = nil
      @connect_error = nil
      @session_ready = false
      @state = :disconnected
      @next_attempt_at = 0.0
      @input_buffer = "".b
      @output_buffer = ""
      @last_error = nil
      @last_error_at = 0.0
      @debug_requested = false
      @diagnostic_capabilities = []
      @simple_move_power_supported = false
      @defense_damage_profile_version = 0
      Ironmon.disable_tracker_auto_revive if
        Ironmon.respond_to?(:disable_tracker_auto_revive)
      @auto_select_starter = true
      @maximum_starter_base_stat_total = nil
      @favorite_species_ids = []
      @pending_area_discoveries = {}
      @area_discovery_sequence = 0
    end

    def update
      if @state == :disconnected
        begin_connect if Ironmon.tracker_uptime_seconds >= @next_attempt_at
      elsif @state == :connecting
        finish_connect
      elsif @state == :connected
        resend_area_discoveries
        flush_output
        read_input
        resume_deferred_lookup_request
        if connected? && Ironmon.tracker_uptime_seconds - (@last_heartbeat || 0) > TRACKER_HEARTBEAT_TIMEOUT
          disconnect
          return
        end
        flush_output
      end
    rescue Exception => e
      disconnect(e)
    end

    def send_run_started
      return if @state != :connected
      queue_message(event_message("run_started", Ironmon.tracker_current_state))
    end

    def send_event(event_name, payload, run_id = nil, sequence = nil)
      return if @state != :connected
      queue_message(event_message(event_name, payload, run_id, sequence))
    end

    def session_ready?
      return connected? && @session_ready == true
    end

    def wardrobe_supported?
      return session_ready? && @wardrobe_protocol_version == 1
    end

    def wardrobe_achievement_rewards_supported?
      return session_ready? && @wardrobe_achievement_rewards_version == 1
    end

    def rival_fusion_worker_supported?
      return session_ready? && @rival_fusion_worker_version == 1
    end

    def output_drained?
      return @output_buffer.empty?
    end

    def automatic_reset?
      return @automatic_reset != false
    end

    def connected?
      return @state == :connected
    end

    def simple_move_power_supported?
      return connected? && @simple_move_power_supported == true
    end

    def defense_damage_profiles_supported?
      return connected? && @session_ready &&
        @defense_damage_profile_version == DEFENSE_DAMAGE_PROFILE_VERSION
    end

    def doubles_supported?
      return connected? && @session_ready && @doubles_roster_version == 1
    end

    def send_area_discovery(area_id, category, entry_keys)
      return false if !connected?
      keys = entry_keys.map { |key| key.to_s }.reject { |key| key.empty? }.uniq
      return false if area_id.to_s.empty? || keys.empty?
      @area_discovery_sequence += 1
      package_id = "#{Ironmon.ensure_tracker_run_id}:area:#{@area_discovery_sequence}"
      payload = {
        "package_id" => package_id,
        "area_id" => area_id.to_s,
        "category" => category.to_s,
        "entry_keys" => keys
      }
      @pending_area_discoveries[package_id] = {
        "payload" => payload,
        "next_send_at" => 0.0
      }
      send_pending_area_discovery(package_id)
      return true
    end

    def reset_area_discoveries
      @pending_area_discoveries = {}
      @area_discovery_sequence = 0
    end

    def auto_select_starter?
      return @auto_select_starter == true
    end

    def feature_enabled?(name)
      return @features[name] if @features && @features.key?(name)
      return !TRACKER_OPT_IN_FEATURES.include?(name)
    end

    def encounter_permissions
      return @encounter_permissions || []
    end

    def feature_settings
      return TRACKER_FEATURE_NAMES.each_with_object({}) do |name, settings|
        settings[name] = feature_enabled?(name)
      end
    end

    def apply_feature_settings(settings)
      return if !settings.is_a?(Hash)
      @features = TRACKER_FEATURE_NAMES.each_with_object({}) do |name, result|
        result[name] = TRACKER_OPT_IN_FEATURES.include?(name) ?
          settings[name] == true : settings[name] != false
      end
      @encounter_permissions = EncounterControls::PERMISSIONS.select do |permission|
        @features["encounter_controls"] && @features["encounter_#{permission}"]
      end
      Ironmon.restrict_encounter_controls if equal?(Ironmon.tracker_connection)
    end

    def favorite_species_ids
      return [] if !feature_enabled?("favorite_clause")
      return @favorite_species_ids || []
    end

    def maximum_starter_base_stat_total
      return nil if !feature_enabled?("enforce_bst_limit")
      return @maximum_starter_base_stat_total
    end

    def diagnostic_capability?(capability)
      return true if debug_authorized?
      return @diagnostic_capabilities.include?(capability.to_s)
    end

    def diagnostic_capabilities?(*capabilities)
      return capabilities.all? { |capability| diagnostic_capability?(capability) }
    end

    def any_diagnostic_capability?(*capabilities)
      return capabilities.any? { |capability| diagnostic_capability?(capability) }
    end

    private

    def begin_connect
      @pending_socket = nil
      @connect_error = nil
      @connect_thread = Thread.new do
        begin
          @pending_socket = TCPSocket.new(TRACKER_HOST, TRACKER_PORT)
        rescue Exception => e
          @connect_error = e
        end
      end
      @state = :connecting
    end

    def finish_connect
      return if @connect_thread.alive?
      @connect_thread.join
      if @connect_error
        disconnect(@connect_error)
        return
      end
      @socket = @pending_socket
      if !@socket
        disconnect(RuntimeError.new("Ironmon tracker connection did not return a socket."))
        return
      end
      connection_established
    end

    def connection_established
      @session_ready = false
      @last_heartbeat = Ironmon.tracker_uptime_seconds
      @state = :connected
      @input_buffer = "".b
      @output_buffer = ""
      @last_error = nil
      @connect_thread = nil
      @pending_socket = nil
      @connect_error = nil
      queue_message(game_handshake_message)
    end

    def game_handshake_message
      run_id = Ironmon.ensure_tracker_run_id
      payload = {
        "wardrobe_protocol_version" => 1,
        "wardrobe_achievement_rewards_version" => 1,
        "management_protocol_version" => GAME_MANAGEMENT_PROTOCOL,
        "run_history_format" => RUN_HISTORY_FORMAT,
        "lookup_request_encoding" => LOOKUP_REQUEST_ENCODING_VERSION,
        "session_id" => Ironmon.game_session_id,
        "game_version" => Ironmon.tracker_game_version,
        "ironmon_version" => Ironmon::VERSION,
        "ironmon_active" => Ironmon.active?,
        "control_overrides_supported" => true,
        "simple_move_power_catalogue_fingerprint" => Ironmon.tracker_move_power_catalog_fingerprint,
        "defense_damage_profile_version" => DEFENSE_DAMAGE_PROFILE_VERSION,
        "doubles_roster_version" => 1,
        "nickname_protocol_version" => 1,
        "battle_move_swap_supported" => true,
        "trainer_location_index_version" => 1,
        "gameplay_fusion_pairing_version" => 1,
        "gameplay_base_stat_version" => 1,
        "pokemon_name_catalog_supported" => RUBY_VERSION == "3.1.0" &&
          RUBY_PLATFORM == "x64-mingw32" &&
          File.file?("x64-msvcrt-ruby310.dll"),
        "debug_available" => ($DEBUG == true),
        "supported_diagnostic_capabilities" => TRACKER_DIAGNOSTIC_CAPABILITIES,
        "game_root" => File.expand_path("."),
        "run_id" => run_id,
        "battle_id" => Ironmon.tracker_battle_id
      }
      return event_message("game_connected", payload)
    end

    def event_message(event_name, payload, run_id = nil, sequence = nil)
      return {
        "schema_version" => TRACKER_SCHEMA_VERSION,
        "type" => "event",
        "event" => event_name,
        "run_id" => run_id || Ironmon.ensure_tracker_run_id,
        "battle_id" => Ironmon.tracker_battle_id,
        "sequence" => sequence || Ironmon.next_tracker_sequence,
        "sent_at" => Ironmon.tracker_timestamp,
        "payload" => payload
      }
    end

    def queue_obtainability_response(request, payload)
      response = success_response(request["request_id"], payload, request["run_id"])
      encoding = request["payload"].is_a?(Hash) && request["payload"]["lookup_response_encoding"]
      return queue_message(response) unless encoding == LOOKUP_RESPONSE_ENCODING_VERSION
      raw = Ironmon.tracker_json_generate(payload)
      header = Ironmon.tracker_json_generate(response.reject { |key, _| key == "payload" }).chop + ',"payload":'
      total_bytes = header.bytesize + raw.bytesize + 1
      if total_bytes <= TRACKER_MAXIMUM_MESSAGE_BYTES
        @output_buffer << header << raw << "}\n"
        return true
      end
      if raw.bytesize <= LOOKUP_RESPONSE_MAXIMUM_BYTES
        compressed = Zlib::Deflate.deflate(raw, Zlib::BEST_SPEED)
        if compressed.bytesize <= LOOKUP_RESPONSE_MAXIMUM_BYTES
          parts = (compressed.bytesize + LOOKUP_RESPONSE_PART_BYTES - 1) / LOOKUP_RESPONSE_PART_BYTES
          frames = []
          parts.times do |index|
            chunk = compressed.byteslice(index * LOOKUP_RESPONSE_PART_BYTES, LOOKUP_RESPONSE_PART_BYTES)
            part = { "lookup_response_part" => {
              "version" => LOOKUP_RESPONSE_ENCODING_VERSION, "index" => index, "count" => parts,
              "uncompressed_bytes" => raw.bytesize, "data" => [chunk].pack("m0")
            } }
            frame = header + Ironmon.tracker_json_generate(part) + "}"
            break if frame.bytesize > TRACKER_MAXIMUM_MESSAGE_BYTES
            frames << frame
          end
          if frames.length == parts
            frames.each { |frame| @output_buffer << frame << "\n" }
            return true
          end
        end
      end
      return queue_message(oversized_response(response, total_bytes))
    end

    def oversized_response(message, bytes)
      return error_response(message["request_id"], "response_too_large",
        "The tracker response required #{bytes} bytes and was not sent.", message["run_id"])
    end

    def queue_message(message)
      serialized = Ironmon.tracker_json_generate(message)
      if serialized.bytesize > TRACKER_MAXIMUM_MESSAGE_BYTES
        if message["type"] == "response" && message["request_id"]
          message = oversized_response(message, serialized.bytesize)
          serialized = Ironmon.tracker_json_generate(message)
        else
          echoln "Ironmon tracker skipped oversized #{message["type"]} message."
          return false
        end
      end
      @output_buffer << serialized << "\n"
      return true
    end

    def flush_output
      return if @output_buffer.empty?
      return if !IO.select(nil, [@socket], nil, 0)
      output = @output_buffer.byteslice(0, TRACKER_OUTPUT_WRITE_BYTES)
      written = @socket.write_nonblock(output, exception: false)
      return if written == :wait_writable
      @output_buffer = @output_buffer.byteslice(written, @output_buffer.bytesize) || ""
    rescue IO::WaitWritable
      return
    rescue Errno::ECONNRESET, Errno::ECONNABORTED, Errno::EPIPE, IOError
      disconnect
    end

    def read_input
      remaining = TRACKER_INPUT_UPDATE_BYTES
      while remaining > 0 && connected?
        return if !IO.select([@socket], nil, nil, 0)
        data = @socket.recv([TRACKER_INPUT_READ_BYTES, remaining].min)
        if data.empty?
          disconnect
          return
        end
        remaining -= data.bytesize
        @input_buffer << data
        process_input_lines
      end
    rescue Errno::ECONNRESET, Errno::ECONNABORTED, IOError
      disconnect
    end

    def process_input_lines
      while (newline = @input_buffer.index("\n"))
        raise "Ironmon tracker input exceeded the framing limit." if newline > TRACKER_MAXIMUM_MESSAGE_BYTES
        line = @input_buffer.slice!(0, newline + 1).strip
        next if line.empty?
        handle_message(normalize_json(HTTPLite::JSON.parse(line)))
      end
      if @input_buffer.bytesize > TRACKER_MAXIMUM_MESSAGE_BYTES
        raise "Ironmon tracker input exceeded the framing limit."
      end
    end

    def normalize_json(value)
      if value.is_a?(Hash)
        normalized = {}
        value.each do |key, child|
          normalized[key.to_s] = normalize_json(child)
        end
        return normalized
      end
      return value.map { |child| normalize_json(child) } if value.is_a?(Array)
      return value.to_i if value.is_a?(Float) && value.finite? && value == value.to_i
      return value
    end

    def disconnect(error = nil)
      @nickname_settings = nil
      @nickname_requests = {}
      @deferred_lookup_requests = []
      Ironmon.clear_tracker_controls if Ironmon.respond_to?(:clear_tracker_controls)
      was_connected = @state == :connected
      begin
        @connect_thread.kill if @connect_thread && @connect_thread.alive?
        @socket.close if @socket && !@socket.closed?
        @pending_socket.close if @pending_socket && !@pending_socket.closed?
      rescue Exception
      end
      @socket = nil
      @connect_thread = nil
      @pending_socket = nil
      @connect_error = nil
      @session_ready = false
      @state = :disconnected
      @input_buffer = "".b
      @lookup_request_transfer = nil
      @output_buffer = ""
      @debug_requested = false
      @diagnostic_capabilities = []
      @simple_move_power_supported = false
      @defense_damage_profile_version = 0
      @next_attempt_at = Ironmon.tracker_uptime_seconds +
        TRACKER_RECONNECT_SECONDS
      log_error(error) if error
      echoln "Ironmon tracker disconnected." if was_connected && !error
    end

    def log_error(error)
      message = "#{error.class}: #{error.message}"
      now = Ironmon.tracker_uptime_seconds
      return if message == @last_error && now - @last_error_at < 30.0
      @last_error = message
      @last_error_at = now
      echoln "Ironmon tracker connection error: #{message}"
    end
  end
end
