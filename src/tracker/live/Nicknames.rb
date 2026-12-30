#===============================================================================
# Nonblocking nickname requests on the existing tracker connection
#===============================================================================

module Ironmon
  class TrackerConnection
    def nickname_settings
      return @nickname_settings if session_ready?
      return nil
    end

    def request_nicknames(members, targets)
      settings = nickname_settings
      return nil unless settings && settings["online"]
      @nickname_sequence = @nickname_sequence.to_i + 1
      id = @nickname_sequence.to_s
      payload = {
        "session_id" => Ironmon.game_session_id, "id" => id,
        "generation" => settings["generation"],
        "members" => members, "targets" => targets
      }
      event = event_message("nickname_requested", payload)
      return nil unless queue_message(event)
      @nickname_requests[id] = {
        :run_id => event["run_id"], :generation => settings["generation"],
        :slots => targets.dup, :reply => nil
      }
      return id
    end

    # Graphics.update services the connection. Polling does not read the socket.
    def nickname_result(id)
      request = @nickname_requests && @nickname_requests[id]
      settings = nickname_settings
      return { "status" => "unavailable" } unless request && settings &&
        request[:generation] == settings["generation"] &&
        request[:run_id] == Ironmon.ensure_tracker_run_id
      return request[:reply]
    end

    def finish_nicknames(id, status, edits = [])
      request = @nickname_requests && @nickname_requests[id]
      return unless request && session_ready?
      slots = edits.map { |edit| edit["slot"] }
      return unless (slots - request[:slots]).empty?
      request[:slots] -= slots
      @nickname_requests.delete(id) if edits.empty? || request[:slots].empty?
      send_event("nickname_completed", {
        "session_id" => Ironmon.game_session_id, "id" => id,
        "outcome" => status, "edits" => edits
      }, request[:run_id])
    end

    private

    def receive_nickname_settings(payload)
      return unless session_ready? && payload.is_a?(Hash) &&
        payload["session_id"] == Ironmon.game_session_id
      @nickname_settings = payload["enabled"] == true ? payload.freeze : nil
    end

    def receive_nickname_result(message)
      payload = message["payload"]
      return unless session_ready? && payload.is_a?(Hash) &&
        payload["session_id"] == Ironmon.game_session_id
      request = @nickname_requests[payload["id"]]
      return unless request && !request[:reply] &&
        request[:run_id] == message["run_id"] &&
        request[:generation] == payload["generation"]
      request[:reply] = payload
    end
  end
end
