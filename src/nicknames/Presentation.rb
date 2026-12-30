# encoding: UTF-8
module Ironmon
  module Nicknames
    class Presentation
      WIDTH = 512
      HEIGHT = 384
      ASSETS = "Data/Ironmon/graphics/Nicknames".freeze
      ICONS = %w[A X Y B Cross Square Triangle Circle].freeze
      WHITE = Color.new(248, 251, 255)
      MINT = Color.new(148, 236, 220)
      MUTED = Color.new(189, 210, 235)
      DISABLED = Color.new(114, 139, 173)
      RED = Color.new(255, 166, 157)
      INK = Color.new(11, 22, 46)
      PANEL = Color.new(24, 39, 72)
      EDGE = Color.new(75, 102, 145)
      TONES = [Color.new(255, 220, 147), Color.new(206, 191, 255)].freeze

      attr_reader :bitmap

      def initialize(session, viewport)
        @session = session
        @viewport = viewport
        @assets = {}
        @icons = []
        @bitmap = Bitmap.new(WIDTH, HEIGHT)
        @sprite = Sprite.new(viewport)
        @sprite.bitmap = @bitmap
        @sprite.zoom_x = Graphics.width.to_f / WIDTH
        @sprite.zoom_y = Graphics.height.to_f / HEIGHT
        @session.members.each do |member|
          icon = PokemonIconSprite.new(member, viewport)
          icon.visible = false
          @icons << icon
        end
        @bitmap.font.bold = false
        @bitmap.font.italic = false
      rescue StandardError
        dispose
        raise
      end

      def dispose
        @sprite&.dispose
        @bitmap&.dispose
        @icons.each(&:dispose)
        @assets.each_value(&:dispose)
      end

      def render(device)
        @device = device
        @view = @session.view
        overlay = [:editor, :remember].include?(@view)
        background = overlay ? "scape" : (@session.pair? ? "duo" : "solo")
        image = asset(background)
        @bitmap.blt(0, 0, image, image.rect)
        if @view == :editor
          draw_editor
        elsif @view == :remember
          draw_memory
        else
          draw_heading
          @session.members.each_index { |i| draw_member(i) }
        end
        draw_actions
      end

      private

      def asset(name)
        @assets[name] ||= Bitmap.new(File.join(ASSETS, name + ".png"))
      end

      def text(x, y, width, height, value, size, color = WHITE, align = 1, small = false)
        font = @bitmap.font
        font.name = small ? "Power Green Small" : "Power Green"
        font.size = size
        value = value.to_s
        while font.size > 18 && @bitmap.text_size(value).width > width
          font.size -= 1
        end
        if @bitmap.text_size(value).width > width
          value = value[0...-1] while !value.empty? && @bitmap.text_size(value + "...").width > width
          value += "..."
        end
        if color != INK
          font.color = INK
          @bitmap.mkxp_draw_text(x + 2, y + 2, width, height, value, align)
        end
        font.color = color
        @bitmap.mkxp_draw_text(x, y, width, height, value, align)
      end

      def panel(x, y, w, h, border = EDGE, fill = PANEL)
        @bitmap.fill_rect(x + 3, y, w - 6, h, border)
        @bitmap.fill_rect(x + 1, y + 1, w - 2, h - 2, border)
        @bitmap.fill_rect(x, y + 3, w, h - 6, border)
        @bitmap.fill_rect(x + 3, y + 1, w - 6, h - 2, fill)
        @bitmap.fill_rect(x + 2, y + 2, w - 4, h - 4, fill)
        @bitmap.fill_rect(x + 1, y + 3, w - 2, h - 6, fill)
      end

      def heading(prompt, detail, warning = false)
        text(14, 11, 484, 35, prompt, 40)
        text(16, 46, 480, 24, detail, 27, warning ? RED : MINT, 1, true)
        half = (@bitmap.text_size(detail).width / 2) + 15
        return if half > 177
        [-1, 1].each do |sign|
          x = 256 + half * sign
          @bitmap.fill_rect(sign < 0 ? x - 56 : x + 5, 58, 51, 1, EDGE)
          (-3..3).each { |k| @bitmap.fill_rect(x - 3 + k.abs, 58 + k, 7 - k.abs * 2, 1, MINT) }
        end
      end

      def draw_heading
        pair = @session.pair?
        provider = @session.settings["provider"].to_s
        provider = _INTL("Nickname provider") if provider.empty?
        case @view
        when :ask
          heading(pair ? _INTL("Give both Pokémon nicknames?") : _INTL("Give this Pokémon a nickname?"),
            _INTL("Request from {1}?", provider))
        when :waiting
          title = @session.targets.size == 2 ? _INTL("Requesting nicknames...") :
            _INTL("Naming {1}...", @session.members[@session.targets.first - 1].speciesName)
          detail = @session.message || provider
          heading(title, "#{detail} · #{@session.attempt}/#{@session.settings["attempts"]} · #{@session.remaining}s")
        when :edit_target
          heading(_INTL("Which nickname will you edit?"), _INTL("Choose a Pokémon"))
        when :roll_target
          heading(_INTL("Which names should change?"), _INTL("Reroll one or both"))
        when :review
          invalid = @session.invalid_slots
          title = pair ? _INTL("Use these nicknames?") : _INTL("Use this nickname?")
          detail = @session.message || _INTL("From {1}", provider)
          if !invalid.empty?
            i = invalid.first - 1
            if !@session.drafts[i].raw
              title = invalid.length == 2 ? _INTL("Enter both nicknames") : _INTL("Name {1}", @session.members[i].speciesName)
              detail = @session.message || _INTL("Manual entry")
            else
              title = invalid.length == 2 ? _INTL("Both names need a fix") : _INTL("Fix {1}'s nickname", @session.members[i].speciesName)
              detail = @session.problem(i)
            end
          end
          detail = "#{detail} · #{@session.remaining}s" if @session.remaining
          heading(title, detail, !invalid.empty?)
        end
      end

      def draw_icon(i, x, y, size)
        source = @icons[i].bitmap
        side = [source.height, source.width].min
        @bitmap.stretch_blt(Rect.new(x, y, size, size), source, Rect.new(0, 0, side, side))
      end

      def draw_member(i)
        member = @session.members[i]
        draft = @session.drafts[i]
        center = @session.pair? ? 132 + 248 * i : 256
        draw_icon(i, center - 80, 145, 160)
        width = @session.pair? ? 182 : 230
        x = center - width / 2
        waiting = @view == :waiting && @session.targets.include?(i + 1)
        error = !waiting && draft.raw && @session.problem(i)
        tone = error ? RED : TONES[i]
        text(x, 94, width - 63, 24, member.speciesName, 27, tone, 0, true)
        if [:edit_target, :roll_target].include?(@view)
          key_label(x + width - 50, 93, 50, control(i.zero? ? :apply : :edit))
        else
          label = _INTL("Lv.{1}", member.level)
          label = _INTL("Saved") if draft.saved
          label = _INTL("Edited") if draft.raw && !draft.saved && draft.raw != draft.value
          label = draft.value.size > Editor::LIMIT ? "#{draft.value.size}/#{Editor::LIMIT}" : _INTL("Invalid") if error
          text(x + width - 62, 94, 62, 24, label, 27, tone, 2, true)
        end
        if waiting || draft.value.empty?
          label = @view == :ask ? _INTL("No nickname") : _INTL("Enter a name")
          text(x, 117, width, 40, waiting ? _INTL("Waiting...") : label, 26, MUTED, 0, true)
        else
          if draft.value.size <= 8
            @bitmap.stretch_blt(Rect.new(x + width - 23, 126, 23, 23), asset("icons"), Rect.new(224, 0, 28, 28))
            width -= 30
          end
          text(x, 115, width, 42, draft.value, 46, error ? RED : WHITE, 0)
        end
      end

      def draw_memory
        draft = @session.drafts[@session.index]
        heading(draft.prior ? _INTL("Update the saved edit?") : _INTL("Remember this edit?"),
          _INTL("For {1}", @session.settings["provider"]))
        rows = [[_INTL("Suggestion"), draft.raw]]
        if @session.pending_edit
          rows << [_INTL("Pending edit"), @session.pending_edit]
        elsif draft.prior
          rows << [_INTL("Saved name"), draft.prior]
        end
        rows << [_INTL("Use instead"), @session.editor.text]
        top = 170 - rows.length * 25
        panel(44, top, 424, rows.length * 50 + 68)
        rows.each_with_index do |(label, name), i|
          y = top + 12 + i * 50
          @bitmap.fill_rect(64, y, 384, 1, EDGE) if i > 0
          text(64, y, 114, 50, label, 23, MUTED, 0, true)
          text(178, y, 270, 50, name, 30, i == rows.length - 1 ? MINT : WHITE, 2)
        end
        text(60, top + rows.length * 50 + 20, 392, 29, _INTL("Saved only when you apply."), 22, MUTED, 1, true)
      end

      def draw_editor
        i = @session.index
        edit = @session.editor
        draft = @session.drafts[i]
        error = @session.problem(i, edit.text)
        heading(_INTL("Edit {1}'s nickname", @session.members[i].speciesName),
          draft.raw ? _INTL("Original · {1}", draft.raw) : _INTL("Manual entry"))
        keyboard = @device == :keyboard
        y = keyboard ? 103 : 80
        panel(21, y, 470, 52, error ? RED : MINT)
        draw_icon(i, 25, y - 5, 53)
        panel(85, y + 5, 332, 42, EDGE, INK)
        draw_entry(edit, y)
        text(419, y, 68, 52, "#{edit.text.size}/#{Editor::LIMIT}", 22, error ? RED : MUTED, 1, true)
        info = error || (keyboard ? _INTL("Type a nickname") : _INTL("Choose a letter or type on your keyboard"))
        @bitmap.fill_rect(0, y + 53, WIDTH, 26, Color.new(10, 21, 47))
        text(20, y + 53, 472, 26, info, 21, error ? RED : WHITE, 1, true)
        if keyboard
          draw_icon(i, 184, 164, 144)
        else
          draw_keys(edit)
        end
      end

      def draw_entry(edit, y)
        font = @bitmap.font
        font.name = "Power Green"
        font.size = 32
        font.size -= 1 while font.size > 21 && @bitmap.text_size(edit.text).width > 312
        start = 0
        start += 1 while start < edit.cursor && @bitmap.text_size(edit.text[start...edit.cursor]).width > 306
        shown = edit.text[start..-1]
        shown = shown[0...-1] while !shown.empty? && @bitmap.text_size(shown).width > 312
        if edit.selected
          @bitmap.fill_rect(91, y + 8, @bitmap.text_size(shown).width + 4, 36, EDGE)
        else
          offset = @bitmap.text_size(edit.text[start...edit.cursor]).width
          @bitmap.fill_rect(93 + offset, y + 10, 2, 32, MINT)
        end
        text(93, y + 4, 316, 44, shown, font.size, WHITE, 0)
      end

      def draw_keys(edit)
        panel(21, 162, 470, 159)
        keys = edit.keys
        height = 146 / keys.size
        keys.each_with_index do |row, r|
          y = 169 + r * height
          width = 457 / (r == keys.size - 1 ? 4 : 10)
          row.each_with_index do |key, c|
            x = 256 - (width * row.size / 2) + c * width
            selected = edit.row == r && edit.column == c
            panel(x + 2, y, width - 4, height - 3, selected ? WHITE : EDGE, selected ? MINT : Color.new(37, 61, 97))
            text(x + 2, y, width - 4, height - 4, key, 25, selected ? INK : WHITE)
          end
        end
      end

      def control(key)
        Ironmon.nickname_control_label(key)
      end

      def actions
        pair = @session.pair?
        skip = pair ? _INTL("Skip both") : _INTL("Skip")
        case @view
        when :ask
          { :apply => _INTL("Request"), :edit => _INTL("Enter manually"), :skip => skip }
        when :waiting
          return { :skip => _INTL("Cancel reroll") } if @session.drafts.any?(&:raw)
          { :edit => _INTL("Enter manually"), :skip => skip }
        when :review
          labels = { :apply => pair ? _INTL("Apply both") : _INTL("Apply"), :edit => _INTL("Edit") }
          labels[:reroll] = pair && !@session.can_choose_slot? ? _INTL("Reroll both") : _INTL("Reroll") if @session.reroll?
          labels.merge(:skip => skip)
        when :edit_target, :roll_target
          labels = { :apply => @session.members[0].speciesName, :edit => @session.members[1].speciesName }
          labels[:reroll] = _INTL("Both") if @view == :roll_target
          labels.merge(:skip => _INTL("Back"))
        when :remember
          action = @session.drafts[@session.index].prior ? _INTL("Update") : _INTL("Remember")
          { :apply => action, :edit => _INTL("Just once"), :skip => _INTL("Back") }
        when :editor
          { :apply => _INTL("Type"), :edit => _INTL("Erase"), :reroll => _INTL("Done"), :skip => _INTL("Cancel") }
        end
      end

      def key_label(x, y, width, key, disabled = false)
        index = ICONS.index(key) unless @device == :keyboard
        if index
          @bitmap.blt(x + (width - 28) / 2, y, asset("icons"), Rect.new(index * 28, 0, 28, 28), disabled ? 110 : 255)
        else
          panel(x, y + 1, width, 26, EDGE, INK)
          text(x + 2, y + 1, width - 4, 25, key, 20, disabled ? DISABLED : MINT, 1, true)
        end
      end

      def draw_actions
        items = actions.map { |key, label| [control(key), label, key] }
        if @view == :editor && @device == :keyboard
          items = [["Enter", _INTL("Done"), :reroll], ["Backspace", _INTL("Erase"), :edit],
                   ["Esc", _INTL("Cancel"), :skip]]
        end
        @bitmap.font.name = "Power Green"
        @bitmap.font.size = 27
        widths = items.map { |_, label, _| @bitmap.text_size(label).width + 3 }
        key_widths = items.map do |key, _, _|
          @device != :keyboard && ICONS.include?(key) ? 28 : (key.size * 8 + 14).clamp(28, 84)
        end
        room = WIDTH - 24 - key_widths.sum - items.size * 8
        scale = [1.0, room.to_f / widths.sum].min
        widths.map! { |width| (width * scale).floor }
        gap = (WIDTH - widths.sum - key_widths.sum - 6 * items.size).to_f / items.size
        x = gap / 2
        items.each_with_index do |(key, label, action), i|
          disabled = (@view == :review && action == :apply && !@session.invalid_slots.empty?) ||
            (@view == :editor && action == :reroll && @session.problem(@session.index, @session.editor.text))
          key_label(x.round, 344, key_widths[i], key, disabled)
          text(x.round + key_widths[i] + 6, 342, widths[i], 32, label, 27, disabled ? DISABLED : WHITE, 0)
          x += key_widths[i] + 6 + widths[i] + gap
        end
      end
    end
  end
end
