module Ironmon
  module Nicknames
    def self.context(member, slot)
      data = member.species_data
      context = {
        "slot" => slot, "species" => member.speciesName, "form" => member.form,
        "level" => member.level, "types" => Ironmon.tracker_active_types(member),
        "fusion" => member.isFusion? || member.isTripleFusion?,
        "gender" => Ironmon.tracker_gender(member), "nature" => member.nature&.name,
        "shiny" => !!member.shiny?, "height" => data.height, "weight" => data.weight,
        "egg_groups" => Array(data.egg_groups).map(&:to_s), "category" => data.category
      }
      # The current recipe is known only for a fusion the player actually made.
      if member.isFusion? && member.ironmon_fusion_origin == Ironmon::FUSION_ORIGIN_PLAYER_CREATED &&
          member.original_body && member.original_head
        context["components"] = [member.original_body.speciesName, member.original_head.speciesName]
      end
      context
    end

    class Session
      Draft = Struct.new(:raw, :value, :prior, :remember, :request) do
        def saved
          !prior.nil? && prior == value
        end
      end
      attr_reader :members, :drafts, :view, :targets, :editor, :index, :message, :attempt, :settings

      def initialize(members, connection, settings)
        @members = members
        @connection = connection
        @settings = settings
        @slots = (1..members.length).to_a
        @drafts = members.map { Draft.new(nil, "", nil, false, nil) }
        @view = :ask
        @manual = false
        @message = nil
      end

      def start
        return unavailable(_INTL("Provider offline")) unless online?
        request(@slots) if @settings["automatic_request"]
      end

      def online?
        live = @connection.nickname_settings
        live && live["online"] && live["generation"] == @settings["generation"]
      end

      def pair?
        @members.length == 2
      end

      def reroll?
        !@manual && online?
      end

      def can_choose_slot?
        pair? && @settings["individual_rerolls"]
      end

      def problem(i, text = @drafts[i].value)
        Editor.problem(text, @members[i].speciesName)
      end

      def invalid_slots
        @slots.select { |slot| problem(slot - 1) }
      end

      def pending_edit
        current = @drafts[@index]
        @drafts.find { |d| !d.equal?(current) && d.remember && d.raw == current.raw }&.value
      end

      def remaining
        return nil unless @deadline
        [(@deadline - now).ceil, 0].max
      end

      def update
        if @view == :waiting
          return retry_request("timeout") if now >= @deadline
          result = @connection.nickname_result(@request)
          return receive(result) if result
          return unavailable(_INTL("Connection lost")) unless online?
        elsif @view == :review && @deadline && now >= @deadline
          close("timeout")
        end
      end

      def handle(key)
        case @view
        when :ask
          request(@slots) if key == :apply
          manual_entry(nil, true) if key == :edit
          close("skipped") if key == :skip
        when :waiting
          if @reroll
            cancel_request if key == :skip
          elsif key == :edit
            manual_entry(nil, true)
          elsif key == :skip
            close("skipped")
          end
        when :review
          handle_review(key)
        when :edit_target, :roll_target
          choose_target(key)
        when :editor
          @editor.choose if key == :apply
          @editor.erase if key == :edit
          confirm_edit if key == :reroll
          review if key == :skip
        when :remember
          commit_edit(true) if key == :apply
          commit_edit(false) if key == :edit
          @view = :editor if key == :skip
        end
      end

      def close(status = "cancelled")
        return if @view == :closed
        @view = :closed
        finish_attempt(status)
        finish_drafts(@slots, status)
      end

      private

      def now
        Process.clock_gettime(Process::CLOCK_MONOTONIC)
      end

      def request(slots, reroll = false)
        @targets = slots
        @reroll = reroll
        @attempt = 0
        @message = nil
        @context ||= @members.each_with_index.map { |member, i| Nicknames.context(member, i + 1) }
        start_attempt
      end

      def start_attempt
        return unavailable(_INTL("Provider offline")) unless online?
        @attempt += 1
        @view = :waiting
        @deadline = now + @settings.fetch("response_seconds")
        @request = @connection.request_nicknames(@context, @targets)
        unavailable(_INTL("Provider offline")) unless @request
      end

      def finish_attempt(status)
        return unless @request
        id = @request
        @request = nil
        @connection.finish_nicknames(id, status)
      end

      def finish_drafts(slots, status)
        slots.group_by { |slot| @drafts[slot - 1].request }.each do |id, group|
          next unless id
          edits = group.map do |slot|
            draft = @drafts[slot - 1]
            draft.request = nil
            row = { "slot" => slot }
            if status == "applied"
              row["value"] = draft.value
              row["remember"] = draft.remember
            end
            row
          end
          @connection.finish_nicknames(id, status, edits)
        end
      end

      def retry_request(status)
        finish_attempt(status)
        @message = status == "timeout" ? _INTL("No response") : _INTL("Invalid reply")
        return start_attempt if @attempt < @settings.fetch("attempts")
        unavailable(@message)
      end

      def receive(result)
        case result["status"]
        when "pass" then return unavailable(_INTL("No suggestion"))
        when "timeout" then return retry_request("timeout")
        when "invalid" then return retry_request("rejected")
        when "suggested"
          names = result["names"]
        else
          return unavailable(_INTL("Connection lost"))
        end
        return retry_request("rejected") unless names.is_a?(Array) && names.size == @targets.size
        proposed = @drafts.dup
        @targets.each do |slot|
          row = names.find { |n| n["slot"] == slot }
          return retry_request("rejected") unless row && row["raw"].is_a?(String) && row["value"].is_a?(String)
          value = row["value"]
          return retry_request("rejected") if value.length > 128 || value.strip.empty?
          return retry_request("rejected") if @settings["reject_invalid"] && problem(slot - 1, value)
          prior = row["saved"] ? value : row["prior"]
          proposed[slot - 1] = Draft.new(row["raw"], value, prior, false, @request)
        end
        finish_drafts(@targets, "rerolled")
        @drafts = proposed
        @request = nil
        @message = @drafts.any?(&:saved) ? _INTL("Saved replacement used") : nil
        return apply if !@reroll && @settings["automatic_apply"] && invalid_slots.empty?
        review
        seconds = @settings.fetch("review_seconds")
        @deadline = now + seconds if !@reroll && seconds > 0
      end

      def cancel_request
        finish_attempt("cancelled")
        review
      end

      def unavailable(reason)
        finish_attempt("cancelled")
        if @reroll
          @message = _INTL("{1} - draft kept", reason)
          review
        elsif @settings["skip_if_unavailable"]
          close("skipped")
        else
          manual_entry(reason, false)
        end
      end

      def manual_entry(reason, edit_now)
        finish_attempt("cancelled")
        @manual = true
        @message = reason
        review
        begin_edit(0) if edit_now
      end

      def review
        @view = :review
        @editor = @deadline = nil
      end

      def handle_review(key)
        case key
        when :apply
          apply if invalid_slots.empty?
        when :edit
          pair? ? pick(:edit_target) : begin_edit(0)
        when :reroll
          return unless reroll?
          can_choose_slot? ? pick(:roll_target) : request(@slots, true)
        when :skip
          close("skipped")
        end
      end

      def pick(view)
        @paused = @deadline && @deadline - now
        @deadline = nil
        @view = view
      end

      def choose_target(key)
        if key == :skip
          review
          @deadline = now + @paused if @paused
          return
        end
        return request(@slots, true) if key == :reroll && @view == :roll_target
        return unless [:apply, :edit].include?(key)
        i = key == :apply ? 0 : 1
        @view == :edit_target ? begin_edit(i) : request([i + 1], true)
      end

      def begin_edit(i)
        @view = :editor
        @index = i
        @deadline = nil
        @editor = Editor.new(@drafts[i].value)
      end

      def confirm_edit
        value = @editor.text
        return if problem(@index, value)
        draft = @drafts[@index]
        return review if draft.value == value
        learn = draft.raw && draft.raw != value && draft.prior != value && @settings["memory"] != "never"
        if learn && (@settings["memory"] == "ask" || draft.prior || pending_edit)
          @view = :remember
          return
        end
        commit_edit(!!(learn && @settings["memory"] == "invalid_only" && problem(@index, draft.raw)))
      end

      def commit_edit(remember)
        draft = @drafts[@index]
        @drafts.each { |d| d.remember = false if remember && d.raw == draft.raw }
        draft.value = @editor.text
        draft.remember = remember
        @message = remember ? _INTL("Apply to save this edit") : (@manual ? _INTL("Manual entry") : nil)
        return begin_edit(1 - @index) if @manual && pair? && @drafts[1 - @index].value.empty?
        review
      end

      def apply
        originals = @members.map(&:name)
        begin
          @members.each_with_index { |member, i| member.name = @drafts[i].value }
        rescue StandardError
          @members.each_with_index { |member, i| member.name = originals[i] }
          raise
        end
        close("applied")
      end
    end
  end
end
