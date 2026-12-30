# encoding: UTF-8
module Ironmon
  module Nicknames
    class Editor
      LETTERS = "QWERTYUIOPASDFGHJKL'ZXCVBNM-.,".freeze
      ACCENTS = "ÀÁÂÄÃÆÈÉÊËÇÌÍÎÏÑÒÓÔÖÕÝÙÚÛÜ".freeze
      SYMBOLS = "1234567890.,!?-♂♀'".freeze
      ALPHABET = (LETTERS + ACCENTS + SYMBOLS + " ").then { |s| s + s.downcase }.freeze
      LIMIT = Pokemon::MAX_NAME_SIZE
      attr_reader :text, :cursor, :row, :column, :selected

      def self.problem(text, species)
        return _INTL("Enter a nickname") if text.strip.empty?
        return _INTL("Use at most {1} characters", LIMIT) if text.length > LIMIT
        return _INTL("Remove spaces at the ends") if text.strip != text
        return _INTL("Choose a different name") if text == species
        bad = text.each_char.find { |c| !ALPHABET.include?(c) }
        return _INTL("Replace the character {1}", bad) if bad
        nil
      end

      def initialize(text)
        @text = text.dup
        @cursor = text.length
        @selected = !text.empty?
        @lower = false
        @page = :letters
        @row = @column = 0
      end

      def insert(value)
        value = value.gsub(/[[:cntrl:]]/, "")
        return if value.empty?
        clear_selection
        # Keep overlong suggestions editable, but bound keyboard paste like a provider reply.
        value = value[0, 128 - @text.length]
        @text.insert(@cursor, value)
        @cursor += value.length
      end

      def erase
        return clear_selection if @selected
        return if @cursor.zero?
        @cursor -= 1
        @text.slice!(@cursor)
      end

      def move_cursor(delta)
        @cursor = @selected ? (delta < 0 ? 0 : @text.length) : (@cursor + delta).clamp(0, @text.length)
        @selected = false
      end

      def keys
        chars = { :letters => LETTERS, :accents => ACCENTS, :symbols => SYMBOLS }.fetch(@page)
        chars = chars.downcase if @lower
        rows = chars.chars.each_slice(10).to_a
        rows << [_INTL("Shift"), @page == :symbols ? "ABC" : "123",
                 @page == :accents ? "ABC" : "ÀÉ", _INTL("Space")]
        rows
      end

      def navigate(dx, dy)
        rows = keys
        old_width = rows[@row].length
        @row = (@row + dy) % rows.length
        width = rows[@row].length
        @column = ((@column + 0.5) * width / old_width).floor if dy != 0
        @column = (@column + dx) % width
      end

      def choose
        rows = keys
        return insert(rows[@row][@column]) if @row != rows.length - 1
        case @column
        when 0
          @lower = !@lower
          @page = :letters if @page == :symbols
        when 1
          @page = @page == :symbols ? :letters : :symbols
        when 2
          @page = @page == :accents ? :letters : :accents
        when 3
          insert(" ")
        end
        @row = keys.length - 1
      end

      private

      def clear_selection
        return unless @selected
        @text.clear
        @cursor = 0
        @selected = false
      end
    end
  end
end
