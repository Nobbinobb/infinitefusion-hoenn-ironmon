# Exercise the real tracker framing and request lifecycle on a disposable loopback socket.
module IronmonNicknameTransportTests
  def self.assert(condition, message)
    raise "Nickname transport failed: #{message}" unless condition
  end

  def self.send_event(event, payload, run = nil)
    message = { "schema_version" => Ironmon::TRACKER_SCHEMA_VERSION, "type" => "event",
      "event" => event, "run_id" => run, "payload" => payload }
    @peer.write(Ironmon.tracker_json_generate(message).gsub("É", "\\u00C9") + "\n")
    assert(IO.select([@client], nil, nil, 1.0), "delivery of #{event}")
    @connection.send(:read_input)
  end

  def self.read_event(event)
    @connection.send(:flush_output)
    assert(IO.select([@peer], nil, nil, 1.0), "receipt of #{event}")
    frame = @connection.send(:normalize_json, HTTPLite::JSON.parse(@peer.gets))
    assert(frame["type"] == "event" && frame["event"] == event, "expected #{event}")
    assert(frame["run_id"] == @run, "run identifier for #{event}")
    frame.fetch("payload")
  end

  def self.test_handshake
    @connection.send(:connection_established)
    hello = read_event("game_connected")
    assert(hello["nickname_protocol_version"] == 1, "game offers naming")
    @session = hello.fetch("session_id")
    @settings = { "enabled" => true, "online" => true, "session_id" => @session,
      "generation" => 1, "provider" => "Breakfast Club", "memory" => "invalid_only" }
    send_event("tracker_connected", { "management_protocol_version" => Ironmon::GAME_MANAGEMENT_PROTOCOL,
      "session_id" => @session, "game_root" => File.expand_path("."),
      "toggle_speed" => Ironmon::ToggleSpeed.configuration, "nickname_settings" => @settings })
    assert(@connection.nickname_settings == @settings, "initial provider settings")
    send_event("nickname_settings", @settings.merge("session_id" => "foreign", "enabled" => false))
    assert(@connection.nickname_settings == @settings, "foreign settings ignored")
  end

  def self.test_pair
    @members = [{ "slot" => 1, "species" => "Pikachu" }, { "slot" => 2, "species" => "Eevee" }]
    id = @connection.request_nicknames(@members, [1, 2])
    request = read_event("nickname_requested")
    assert(request == { "id" => id, "generation" => 1, "session_id" => @session,
      "members" => @members, "targets" => [1, 2] }, "one complete pair request")
    answer = { "id" => id, "generation" => 1, "session_id" => @session, "status" => "suggested",
      "names" => [{ "slot" => 1, "raw" => "Éclair!", "value" => "Éclair", "saved" => true },
                  { "slot" => 2, "raw" => "Jam", "value" => "Jam", "saved" => false }] }
    send_event("nickname_result", answer, "previous")
    send_event("nickname_result", answer.merge("generation" => 2), @run)
    send_event("nickname_result", answer.merge("session_id" => "foreign"), @run)
    assert(!@connection.nickname_result(id), "stale responses ignored")
    send_event("nickname_result", answer, @run)
    send_event("nickname_result", answer.merge("status" => "pass"), @run)
    assert(@connection.nickname_result(id) == answer, "first valid result including Unicode retained")
    second = @connection.request_nicknames(@members, [2])
    reroll = read_event("nickname_requested")
    assert(reroll["targets"] == [2] && reroll["members"] == @members && second != id, "reroll context")
    @connection.finish_nicknames(id, "rerolled", [{ "slot" => 2 }])
    assert(read_event("nickname_completed")["edits"] == [{ "slot" => 2 }], "settle only second slot")
    @connection.finish_nicknames(id, "skipped", [{ "slot" => 2 }])
    edit = [{ "slot" => 1, "value" => "Muffin", "remember" => true }]
    @connection.finish_nicknames(id, "applied", edit)
    assert(read_event("nickname_completed") == { "session_id" => @session, "id" => id,
      "outcome" => "applied", "edits" => edit }, "only remaining slot settles")
    @connection.finish_nicknames(second, "cancelled")
    assert(read_event("nickname_completed")["id"] == second, "cancel pending request")
    send_event("nickname_result", answer.merge("id" => second), @run)
    assert(@connection.nickname_result(second)["status"] == "unavailable", "late result ignored")
  end

  def self.test_availability
    send_event("nickname_settings", @settings.merge("online" => false))
    assert(!@connection.request_nicknames(@members, [1]), "no request while offline")
    send_event("nickname_settings", @settings)
    id = @connection.request_nicknames(@members.first(1), [1])
    assert(read_event("nickname_requested")["members"].size == 1, "single member")
    send_event("nickname_settings", @settings.merge("generation" => 2))
    assert(@connection.nickname_result(id)["status"] == "unavailable", "rekey invalidates pending result")
    send_event("nickname_settings", @settings.merge("enabled" => false))
    assert(!@connection.nickname_settings, "disabled provider restores normal naming")
    send_event("nickname_settings", @settings)
    @connection.send(:disconnect)
    assert(!@connection.nickname_settings && !@connection.request_nicknames(@members, [1]), "disconnect clears settings")
  end

  def self.run
    previous = $PokemonGlobal
    $PokemonGlobal = PokemonGlobalMetadata.new
    $PokemonGlobal.ironmon_mode = true
    $PokemonGlobal.ironmon_run_id = @run = "nickname-transport"
    server = TCPServer.new(Ironmon::TRACKER_HOST, 0)
    @client = TCPSocket.new(Ironmon::TRACKER_HOST, server.addr[1])
    @peer = server.accept
    @connection = Ironmon::TrackerConnection.new
    @connection.instance_variable_set(:@socket, @client)
    test_handshake
    test_pair
    test_availability
  ensure
    [@peer, @client, server].each { |socket| socket.close if socket && !socket.closed? }
    $PokemonGlobal = previous
  end
end

IronmonNicknameTransportTests.run
