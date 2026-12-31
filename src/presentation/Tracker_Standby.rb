module Ironmon
  class TrackerStandby
    # A failed Continue returns here through the engine's scene loop. Retrying
    # never recurses into a title scene or reuses the accepted request.
    def main
      request = wait_for_request(recovering: true)
      if request
        Ironmon.open_tracker_run(request)
      else
        $scene = Scene_Intro.new
      end
      Graphics.freeze
    end

    def wait_for_request(recovering: false)
      @viewport = Viewport.new(0, 0, Graphics.width, Graphics.height)
      @viewport.z = 99998
      @canvas = BitmapSprite.new(Graphics.width, Graphics.height, @viewport)
      draw(Ironmon.tracker_ready?)
      Graphics.transition(0)
      Input.update
      Ironmon.open_game_menu(nil, "title_screen")
      return catch(:ironmon_game_management) do
        loop do
          # The regular graphics hook pumps the handshake and dispatches only
          # after the game has flushed its command acknowledgement.
          Graphics.update
          Input.update
          connected = Ironmon.tracker_ready?
          draw(connected) if connected != @connected
          next if connected
          break if Input.trigger?(Input::BACK)
          break if !recovering && Ironmon.tracker_uptime_seconds - @disconnected_at >= TRACKER_HEARTBEAT_TIMEOUT
        end
        nil
      end
    ensure
      Ironmon.close_game_menu
      @canvas.dispose if @canvas
      @viewport.dispose if @viewport
      Ironmon.clear_tracker_controls
      StartupPreparation.drain_input
    end

    private

    def draw(connected)
      @connected = connected
      @disconnected_at = Ironmon.tracker_uptime_seconds unless connected
      bitmap = @canvas.bitmap
      width = bitmap.width
      middle = bitmap.height / 2
      bitmap.height.times do |row|
        light = 1.0 - row.to_f / bitmap.height
        bitmap.fill_rect(0, row, width, 1, Color.new(8 + 9 * light, 16 + 24 * light, 28 + 29 * light))
      end
      accent = connected ? Color.new(103, 226, 198) : Color.new(255, 201, 111)
      draw_link(bitmap, width / 2, middle - 54, accent)
      OverlayStyle.set_font(bitmap, 34)
      bitmap.font.bold = true
      bitmap.draw_text(0, middle - 21, width, 44, "Ironmon", 1)
      OverlayStyle.set_font(bitmap, 19)
      bitmap.font.color = Color.new(209, 225, 238)
      message = connected ? _INTL("Choose Continue or New run in the tracker.") : _INTL("Connecting to the tracker…")
      bitmap.draw_text(8, middle + 28, width - 16, 32, message, 1)
      return if connected
      bitmap.font.size = 16
      bitmap.font.color = accent
      bitmap.draw_text(8, bitmap.height - 52, width - 16, 30, _INTL("Press Back to open the Infinite Fusion title screen."), 1)
    end

    def draw_link(bitmap, x, y, accent)
      [-39, 7].each do |offset|
        left = x + offset
        OverlayStyle.fill_rounded_rect(bitmap, left, y - 14, 32, 24, 4, accent)
        bitmap.fill_rect(left + 3, y - 11, 26, 18, Color.new(15, 33, 48))
        bitmap.fill_rect(left + 14, y + 10, 4, 4, accent)
        bitmap.fill_rect(left + 8, y + 14, 16, 2, accent)
      end
      bitmap.fill_rect(x - 7, y - 3, 14, 2, accent) if @connected
    end
  end
end
