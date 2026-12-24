#===============================================================================
# Authoritative odds and edits for the visible encounter rows.
#===============================================================================

module Ironmon
  class EncounterControlPage
    def initialize(controls, permissions, metadata, generator, overworld)
      @controls = controls
      @permissions = permissions
      @overworld = overworld
      @slots = metadata.to_h { |entry| [entry["entry_id"], entry] }
      @tables = metadata.group_by { |entry| [entry["map_id"], entry["version"], entry["encounter_type"]] }
      @species = {}
      @generator = generator
      @partners = {}
      @rows = {}
    end

    def species(entry)
      key = entry["entry_id"]
      @species[key] ||= @generator.map_number(
        entry["source_species"], [:table, entry["mode_name"], entry["map_id"],
          entry["version"], entry["encounter_type"].to_sym, entry["context_slot"]]
      )
    end

    def first_table(entry)
      return @tables.fetch([entry["map_id"], entry["version"], entry["encounter_type"]])
    end

    def partner_tables(first, mixed)
      cache_key = [first["entry_id"], mixed]
      return @partners[cache_key] if @partners.key?(cache_key)
      origin = mixed ? "standard_cross" : "standard_same"
      tables = []
      if species(first).between?(1, NB_POKEMON) && Ironmon.overworld_encounter_environment?(first["encounter_type"])
        @tables.each do |(map, version, type), entries|
          next if map != first["map_id"] || version != first["version"]
          next if (type != first["encounter_type"]) != mixed
          next unless Ironmon.overworld_encounter_environment?(type)
          weights = {}
          entries.each do |entry|
            next if !species(entry).between?(1, NB_POKEMON) || species(first) == species(entry)
            key = @controls.pair_key(first["entry_id"], entry["entry_id"], origin)
            weights[key] = entry["weight"]
          end
          tables << weights unless weights.empty?
        end
      end
      return @partners[cache_key] = tables
    end

    def resolve(key)
      if (first = @slots[key])
        table = first_table(first).select { |entry| entry["weight"] > 0 }
        group = table.map { |entry| entry["entry_id"] }
        targets = table.select { |entry| species(entry) == species(first) }.map { |entry| entry["entry_id"] }
        return [first, group, targets, nil]
      end
      pair = Ironmon.tracker_area_encounter_fusion_key(key)
      @controls.reject! unless pair
      return nil if @overworld && pair["origin"].start_with?("overworld")
      @controls.reject! if @overworld || !pair["origin"].start_with?("standard")
      first = @slots[["encounter", pair["map_id"], pair["first_version"], pair["first_type"], pair["first_slot"]].join(":")]
      @controls.reject! unless first
      mixed = pair["origin"] == "standard_cross"
      group = partner_tables(first, mixed).flat_map(&:keys)
      @controls.reject! unless group.include?(key)
      return [first, group, [key], mixed]
    end

    def apply(payload)
      keys = payload["entries"]
      @controls.reject! unless keys.is_a?(Array) && keys.size <= 50 && keys.all? { |key| key.is_a?(String) }
      keys.uniq.each do |key|
        resolved = resolve(key)
        @rows[key] = resolved if resolved
      end
      action = payload["action"]
      return unless action
      @controls.reject! unless @controls.revision == payload["revision"]
      if action == "reset"
        @controls.reject! if (@permissions & %w[boost ban]).empty?
        @controls.reset(@rows.values.flat_map { |row| row[1] }.uniq)
        return
      end
      @controls.reject! unless @permissions.include?(action)
      if %w[boost ban].include?(action)
        key = payload["entry_id"]
        @controls.reject! unless @rows.key?(key)
        first, group, targets, mixed = @rows.fetch(key)
        @controls.reject! if !mixed.nil? && @controls.changes[first["entry_id"]] == "ban"
        @controls.change(action, key, group, targets, !mixed.nil?)
      else
        value = %w[same mixed].include?(action) ? payload["rate"] : payload["condition"]
        @controls.reject! if value.nil?
        @controls.configure(action, value)
        if %w[time weather].include?(action)
          Ironmon.refresh_encounter_conditions
          @condition_offset = condition_offset(action)
        end
      end
    end

    # Follow the same method and time fallbacks as the wild encounter selector.
    # This offset is sent only for a picker action so browsing never fights a lock.
    def condition_offset(action)
      entry = @slots[@rows.keys.first]
      return nil unless entry
      environment = Ironmon.tracker_area_encounter_environment(entry["encounter_type"])
      base = { "grass" => "Land", "water" => "Water", "cave" => "Cave" }[environment]
      return nil unless base
      slots = @slots.values.select { |row| Ironmon.tracker_area_encounter_environment(row["encounter_type"]) == environment }
      time = pbGetTimeNow
      candidates = []
      if action == "weather" && @controls.weather
        weather = EncounterControls::WEATHER.fetch(@controls.weather)
        candidates << weather.to_s unless weather == :None || sunshine_paused?
      end
      if PBDayNight.isDay?(time)
        candidates << "Morning" if PBDayNight.isMorning?(time)
        candidates << "Afternoon" if PBDayNight.isAfternoon?(time)
        candidates << "Evening" if PBDayNight.isEvening?(time)
        candidates << "Day"
      else
        candidates << "Night"
      end
      (candidates << "").each do |suffix|
        index = slots.index { |row| row["encounter_type"] == base + suffix }
        return index if index
      end
      return nil
    end

    def sunshine_paused?
      return @controls.weather == "sunny" && (PBDayNight.isEvening? || PBDayNight.isNight?)
    end

    def odds(key, first, group, targets, mixed)
      weights = first_table(first).to_h { |slot| [slot["entry_id"], slot["weight"]] }
      draw = @controls.distribution([weights]).fetch(first["entry_id"], 0.0)
      base_banned = !mixed.nil? && draw.zero?
      can_edit = @controls.seen[key] && !base_banned && targets.include?(key)
      protected_slot = mixed.nil? && (group - targets).none? { |id| @controls.changes[id] != "ban" }
      result = {
        "draw" => (draw * 100).round(5),
        "chance" => (draw * 100).round(5),
        "base_banned" => base_banned,
        "banned" => @controls.changes[key] == "ban",
        "boosted" => @controls.changes[key] == "boost",
        "can_edit" => !!can_edit,
        "protected_slot" => !!can_edit && protected_slot,
        "modified" => group.any? { |id| @controls.changes.key?(id) }
      }
      unless mixed.nil?
        same = @controls.distribution(partner_tables(first, false))
        other = @controls.distribution(partner_tables(first, true))
        share = (mixed ? other : same).fetch(key, 0.0)
        result["partner"] = (share * 100).round(5)
        result["chance"] = (draw * share * (mixed ? @controls.mixed : @controls.same)).round(5)
        result["same"] = same.empty? || base_banned ? 0 : @controls.same
        result["mixed"] = other.empty? || base_banned ? 0 : @controls.mixed
      end
      return result
    end

    def snapshot
      return {
        "revision" => @controls.revision,
        "time" => @controls.time,
        "weather" => @controls.weather,
        "sunshine_paused" => sunshine_paused?,
        "condition_offset" => @condition_offset,
        "same" => @controls.same,
        "mixed" => @controls.mixed,
        "permissions" => @permissions,
        "rows" => @rows.to_h { |key, row| [key, odds(key, *row)] }
      }
    end
  end

  def self.tracker_encounter_controls(payload, run_id)
    if !$PokemonGlobal || run_id != $PokemonGlobal.ironmon_run_id || !payload.is_a?(Hash) || payload.key?("recipe") ||
       current_run_attempt&.fetch("result", nil) != "active" || tracker_lookup_transition_pending?
      raise TrackerLookupError.new("run_unavailable", "This run is no longer available.")
    end
    controls = encounter_controls(true)
    unless controls && tracker_connection.feature_enabled?("encounter_controls")
      raise TrackerLookupError.new("encounter_unavailable", "Encounter controls are unavailable.")
    end
    permissions = encounter_permissions
    recipe, _archived = tracker_area_lookup_context(payload, run_id)
    if recipe["overworld_encounters"]
      permissions = permissions - %w[same mixed]
    end
    area = tracker_area_catalog.find { |item| item["area_id"] == payload["area_id"] }
    controls.reject! unless area
    metadata = tracker_area_encounter_metadata(area, recipe)
    page = EncounterControlPage.new(controls, permissions, metadata,
      tracker_area_species_generator(recipe, :wild), recipe["overworld_encounters"])
    page.apply(payload)
    return page.snapshot
  rescue TrackerLookupError
    raise
  rescue StandardError
    raise TrackerLookupError.new("encounter_unavailable", "The current encounter table is unavailable.")
  end
end
