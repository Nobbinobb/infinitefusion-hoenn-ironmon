# Temporary input ownership never modifies $PokemonSystem or native key bindings.
module Ironmon
  TRACKER_CONTROL_LEASE_SECONDS = 1.0
  TRACKER_CONTROL_KEYS = {
    "up" => Input::UP, "down" => Input::DOWN,
    "left" => Input::LEFT, "right" => Input::RIGHT,
    "confirm" => Input::C, "cancel" => Input::B, "action" => Input::A,
    "interact" => Input::C, "menu" => Input::B, "battle_run" => Input::B,
    "battle_move_swap" => :ironmon_battle_move_swap,
    "speed" => Input::X, "auxiliary" => Input::Y, "ready" => Input::Z,
    "page_up" => Input::L, "page_down" => Input::R,
    "screenshot" => Input::F8, "reset" => Input::F7,
    "quick_item_left" => :ironmon_quick_item_left,
    "quick_item_right" => :ironmon_quick_item_right,
    "quick_item_up" => :ironmon_quick_item_up,
    "quick_item_down" => :ironmon_quick_item_down,
    "quick_item_use" => :ironmon_quick_item_use,
    "nickname_apply" => :ironmon_nickname_apply, "nickname_edit" => :ironmon_nickname_edit,
    "nickname_reroll" => :ironmon_nickname_reroll, "nickname_skip" => :ironmon_nickname_skip
  }.freeze
  NICKNAME_KEYS = { :apply => :RETURN, :edit => :E, :reroll => :R, :skip => :ESCAPE }.freeze
  NICKNAME_BUTTONS = { :apply => 0, :skip => 1, :edit => 2, :reroll => 3 }.freeze
  NICKNAME_DIRECTIONS = { Input::UP => 11, Input::DOWN => 12, Input::LEFT => 13, Input::RIGHT => 14 }.freeze
  NICKNAME_LABELS = {
    :keyboard => ["Enter", "Esc", "E", "R"], :xbox => ["A", "B", "X", "Y"],
    :playstation => ["Cross", "Circle", "Square", "Triangle"]
  }.freeze

  def self.nickname_controls_active?
    return !@nickname_control_context.nil?
  end

  def self.with_nickname_controls
    previous = @nickname_control_context
    @nickname_control_context = 0
    nickname_consume_controls!
    return yield
  ensure
    @nickname_control_context = previous
    @nickname_control_labels = nil
    reset_tracker_control_presses
    publish_nickname_control_context
  end

  # A delayed key from typing must never become an action in the next screen.
  def self.nickname_consume_controls!
    return if !nickname_controls_active?
    @nickname_control_serial = @nickname_control_serial.to_i % 2_147_483_647 + 1
    @nickname_control_context = @nickname_control_serial
    reset_tracker_control_presses
    publish_nickname_control_context
  end

  def self.publish_nickname_control_context
    connection = tracker_connection
    return unless connection.respond_to?(:send_event)
    connection.send_event("nickname_controls", { "context" => @nickname_control_context.to_i })
  end

  def self.nickname_control_device
    return @nickname_control_device || :keyboard
  end

  def self.nickname_control_labels
    return tracker_controls_active? ? @nickname_control_labels : nil
  end

  def self.nickname_keyboard_input!
    return if nickname_control_device == :keyboard
    @nickname_control_device = :keyboard
    @nickname_control_labels = nil
    reset_tracker_control_presses
  end

  def self.nickname_control_label(action)
    labels = nickname_control_labels
    if labels
      label = labels["nickname_#{action}"]
      return label if label.is_a?(String) && label.length.between?(1, 64)
    end
    return NICKNAME_LABELS[nickname_control_device][NICKNAME_BUTTONS.fetch(action)]
  end

  def self.nickname_control_triggered?(action, controller_only = false)
    return false if !nickname_controls_active?
    if tracker_controls_active?
      return false if controller_only && nickname_control_device == :keyboard
      return tracker_control_action_triggered?("nickname_#{action}")
    end
    if !controller_only && Input.triggerex?(NICKNAME_KEYS.fetch(action))
      nickname_keyboard_input!
      return true
    end
    return nickname_native_button?(NICKNAME_BUTTONS.fetch(action))
  end

  def self.nickname_direction_repeat?(direction)
    return false if !nickname_controls_active?
    if tracker_controls_active?
      return nickname_control_device != :keyboard &&
        tracker_control_action_triggered?(TRACKER_CONTROL_KEYS.key(direction), true)
    end
    return nickname_native_button?(NICKNAME_DIRECTIONS.fetch(direction), true)
  end

  def self.nickname_native_button?(button, repeat = false)
    return false unless defined?(Input::Controller) && Input::Controller.respond_to?(:triggerex?)
    return false unless Input::Controller.triggerex?(button) ||
      (repeat && Input::Controller.respond_to?(:repeatex?) && Input::Controller.repeatex?(button))
    @nickname_control_device = :xbox if nickname_control_device == :keyboard
    return true
  end

  def self.clear_tracker_controls
    @tracker_control_deadline = nil
    @tracker_control_managed = []
    @nickname_control_labels = nil
    reset_tracker_control_presses
  end

  def self.reset_tracker_control_presses
    @tracker_control_held = []
    @tracker_control_pending = []
    @tracker_control_frames = {}
    @tracker_control_released = []
  end

  def self.receive_tracker_controls(payload)
    if payload.is_a?(Hash) && payload["nickname_context"] != @nickname_control_context
      # Recover the current screen if the tracker reconnects during naming.
      publish_nickname_control_context if nickname_controls_active? && !payload["nickname_context"]
      return
    end
    if !payload.is_a?(Hash) || payload["enabled"] != true
      clear_tracker_controls
      return
    end
    managed = payload["managed"]
    pressed = payload["pressed"]
    return if !managed.is_a?(Array) || !pressed.is_a?(Array)
    return if managed.length > TRACKER_CONTROL_KEYS.length ||
      pressed.length > TRACKER_CONTROL_KEYS.length
    return if (managed + pressed).any? { |key| !TRACKER_CONTROL_KEYS.key?(key) }
    clear_tracker_controls if !tracker_controls_active?
    if nickname_controls_active?
      device = NICKNAME_LABELS.keys.find { |name| name.to_s == payload["nickname_device"] }
      return if !device
      reset_tracker_control_presses if nickname_control_device != device
      @nickname_control_device = device
      labels = payload["nickname_labels"]
      @nickname_control_labels = labels.is_a?(Hash) ? labels : nil
    end
    @tracker_control_managed = managed.uniq
    next_held = pressed.uniq & @tracker_control_managed
    @tracker_control_pending |= next_held - @tracker_control_held
    @tracker_control_held = next_held
    @tracker_control_deadline = tracker_uptime_seconds + TRACKER_CONTROL_LEASE_SECONDS
  end

  def self.tracker_controls_active?
    return false if defined?(Ironmon::Cosmetics) && Ironmon::Cosmetics.respond_to?(:wardrobe_open?) && Ironmon::Cosmetics.wardrobe_open?
    return @tracker_control_deadline &&
      tracker_uptime_seconds < @tracker_control_deadline
  end

  def self.tracker_control_managed?(key)
    return tracker_controls_active? &&
      @tracker_control_managed.include?(tracker_control_action(key))
  end

  def self.with_tracker_control_context(context)
    previous = @tracker_control_context
    @tracker_control_context = context
    return yield
  ensure
    @tracker_control_context = previous
  end

  def self.tracker_control_field_context?
    return false if @tracker_control_context != :field
    return false if $game_temp && ($game_temp.in_menu || $game_temp.in_battle ||
      $game_temp.message_window_showing)
    return false if $game_map && pbMapInterpreterRunning?
    return true
  end

  def self.tracker_control_action(key)
    if key == Input::B && battle_cancel_run_hotkey_active?
      return "battle_run"
    end
    if tracker_control_field_context?
      return "interact" if key == Input::C
      return "menu" if key == Input::B
    end
    # Resolve the engine's aliases only after selecting their input context.
    return "confirm" if key == Input::C
    return "cancel" if key == Input::B
    return TRACKER_CONTROL_KEYS.key(key)
  end

  def self.update_tracker_controls
    if !tracker_controls_active?
      clear_tracker_controls
      return
    end
    pressed = @tracker_control_held | @tracker_control_pending
    @tracker_control_pending = []
    previous = @tracker_control_frames
    @tracker_control_frames = {}
    pressed.each { |key| @tracker_control_frames[key] = previous.fetch(key, 0) + 1 }
    @tracker_control_released = previous.keys - pressed
  end

  def self.tracker_control_frames(key)
    return (@tracker_control_frames || {}).fetch(tracker_control_action(key), 0)
  end

  def self.tracker_control_released?(key)
    return (@tracker_control_released || []).include?(tracker_control_action(key))
  end

  def self.tracker_control_action_triggered?(action, repeat = false)
    return false if nickname_controls_active? &&
      !action.start_with?("nickname_") && !NICKNAME_DIRECTIONS.key?(TRACKER_CONTROL_KEYS[action])
    return false if action.start_with?("quick_item_") && !feature_enabled?("battle_quick_items")
    return false if action == "battle_run" && !feature_enabled?("quick_run")
    return false if !tracker_controls_active? ||
      !@tracker_control_managed.include?(action)
    return ResponsiveInput.quick_action_triggered?(action, repeat) if
      defined?(ResponsiveInput) && ResponsiveInput.accelerated?
    frames = (@tracker_control_frames || {}).fetch(action, 0)
    return frames == 1 || (repeat && frames >= 24 && frames % 6 == 0)
  end

  def self.tracker_control_direction(diagonal = false)
    horizontal = (Input.press?(Input::RIGHT) ? 1 : 0) -
      (Input.press?(Input::LEFT) ? 1 : 0)
    vertical = (Input.press?(Input::DOWN) ? 1 : 0) -
      (Input.press?(Input::UP) ? 1 : 0)
    return 0 if horizontal == 0 && vertical == 0
    return 5 + horizontal - 3 * vertical if diagonal
    return vertical > 0 ? 2 : 8 if vertical != 0
    return horizontal > 0 ? 6 : 4
  end
end

module IronmonTrackerControlInputHooks
  def update
    Ironmon.update_tracker_controls
    return super
  end

  def press?(key)
    return false if Ironmon.nickname_controls_active?
    return Ironmon.tracker_control_frames(key) > 0 if Ironmon.tracker_control_managed?(key)
    return super
  end

  def trigger?(key)
    return false if Ironmon.nickname_controls_active?
    return Ironmon.tracker_control_frames(key) == 1 if Ironmon.tracker_control_managed?(key)
    return super
  end

  def repeat?(key)
    return false if Ironmon.nickname_controls_active?
    if Ironmon.tracker_control_managed?(key)
      frames = Ironmon.tracker_control_frames(key)
      return frames == 1 || (frames >= 24 && frames % 6 == 0)
    end
    return super
  end

  def release?(key)
    return false if Ironmon.nickname_controls_active?
    return Ironmon.tracker_control_released?(key) if
      Ironmon.tracker_control_managed?(key)
    return super
  end

  def time?(key)
    return 0 if Ironmon.nickname_controls_active?
    return Ironmon.tracker_control_frames(key) * 1000.0 / Graphics.frame_rate if
      Ironmon.tracker_control_managed?(key)
    return super
  end

  def dir4
    return 0 if Ironmon.nickname_controls_active?
    return Ironmon.tracker_control_direction if Ironmon.tracker_controls_active?
    return super
  end

  def dir8
    return 0 if Ironmon.nickname_controls_active?
    return Ironmon.tracker_control_direction(true) if Ironmon.tracker_controls_active?
    return super
  end
end

Input.singleton_class.prepend(IronmonTrackerControlInputHooks)

module IronmonTrackerControlMapHooks
  def update
    return Ironmon.with_tracker_control_context(:field) { super }
  end

  def call_menu
    return Ironmon.with_tracker_control_context(:menu) { super }
  end
end

module IronmonTrackerControlPlayerHooks
  def update_event_triggering
    return Ironmon.with_tracker_control_context(:field) { super }
  end
end

Scene_Map.prepend(IronmonTrackerControlMapHooks)
Game_Player.prepend(IronmonTrackerControlPlayerHooks)
