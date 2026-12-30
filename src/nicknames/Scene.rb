module Ironmon
  module Nicknames
    def self.prompt(members, event)
      connection = Ironmon.tracker_connection
      return false unless connection.respond_to?(:nickname_settings)
      settings = connection.nickname_settings
      return false unless settings && settings[event == :starter ? "after_starter" : "after_pivot"]
      return false unless members.size.between?(1, 2)
      session = Session.new(members, connection, settings)
      session.start
      return true if session.view == :closed
      Ironmon.with_nickname_controls do
        Scene.new(session).run
        Input.update
      end
      true
    rescue StandardError => error
      echoln "Ironmon nickname selection failed: #{error.class}: #{error.message}"
      session && session.view == :closed
    ensure
      session&.close
    end

    class Scene
      ACTIONS = [:apply, :edit, :reroll, :skip].freeze
      DIRECTIONS = { Input::LEFT => [-1, 0], Input::RIGHT => [1, 0],
                     Input::UP => [0, -1], Input::DOWN => [0, 1] }.freeze

      def initialize(session)
        @session = session
      end

      def run
        viewport = Viewport.new(0, 0, Graphics.width, Graphics.height)
        viewport.z = 99999
        display = Presentation.new(@session, viewport)
        previous = nil
        until @session.view == :closed
          current = [@session.view, @session.remaining, @session.attempt, @session.index,
                     Ironmon.nickname_control_device, @session.reroll?, Ironmon.nickname_control_labels]
          if previous != current || @dirty
            display.render(current[4])
            @dirty = false
            previous = current
          end
          Graphics.update
          Input.update
          advance
        end
      ensure
        Input.text_input = false if @typing
        display&.dispose
        viewport&.dispose
      end

      def advance
        before = [@session.view, @session.index]
        @session.update
        # A reply arriving on the same frame as a shortcut owns that frame.
        if before.first == @session.view
          if @session.view == :editor
            @dirty = edit_input
          else
            action = ACTIONS.find { |key| Ironmon.nickname_control_triggered?(key) }
            @session.handle(action) if action
          end
        end
        return if before == [@session.view, @session.index]
        Ironmon.nickname_consume_controls!
        typing = @session.view == :editor
        if !!@typing != typing
          @typing = typing
          Input.text_input = typing
        end
        return unless typing
        Input.gets
        # SDL repeats the opening key as text even after its trigger has been consumed.
        # Leave modifier keys available so Shift can be held for the first letter.
        states = Input.raw_key_states
        @opening_keys = (4...224).select { |i| states[i] }
      end

      private

      def edit_input
        edit = @session.editor
        typed = Input.gets
        unless @opening_keys.empty?
          states = Input.raw_key_states
          @opening_keys.select! { |i| states[i] }
          return controller_input(edit) unless @opening_keys.empty?
        end
        if Input.triggerex?(:ESCAPE)
          @session.handle(:skip)
        else
          edit.insert(typed) unless typed.empty?
          if Input.triggerex?(:RETURN)
            @session.handle(:reroll)
          elsif Input.repeatex?(:BACKSPACE) || Input.triggerex?(:BACKSPACE)
            edit.erase
          elsif Input.repeatex?(:LEFT) || Input.triggerex?(:LEFT)
            edit.move_cursor(-1)
          elsif Input.repeatex?(:RIGHT) || Input.triggerex?(:RIGHT)
            edit.move_cursor(1)
          elsif typed.empty?
            return controller_input(edit)
          end
        end
        Ironmon.nickname_keyboard_input!
        true
      end

      def controller_input(edit)
        key = ACTIONS.find { |action| Ironmon.nickname_control_triggered?(action, true) }
        if key
          @session.handle(key)
          return true
        end
        direction = DIRECTIONS.find { |button, _| Ironmon.nickname_direction_repeat?(button) }
        return false unless direction
        edit.navigate(*direction.last)
        true
      end
    end
  end
end
