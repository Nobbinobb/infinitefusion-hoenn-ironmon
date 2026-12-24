#===============================================================================
# Run-local encounter controls. The game records sightings even while disconnected.
#===============================================================================

class PokemonGlobalMetadata
  attr_accessor :ironmon_encounter_controls
end

module Ironmon
  class EncounterControls
    HOURS = { "morning" => 5, "midday" => 10, "afternoon" => 14,
              "evening" => 17, "night" => 20 }.freeze
    WEATHER = { "clear" => :None, "rain" => :Rain, "sunny" => :Sunny,
                "wind" => :Wind, "fog" => :Fog, "storm" => :Storm, "snow" => :Snow }.freeze
    SAME = [10, 20, 30, 40, 50].freeze
    MIXED = [5, 10, 20, 30, 40].freeze
    PERMISSIONS = %w[ban boost time weather same mixed].freeze
    attr_reader :run_id, :seen, :changes, :time, :weather, :same, :mixed, :revision

    def initialize(run_id)
      @run_id = run_id
      @seen = {}
      @changes = {}
      @revision = 0
      @same = SAME.first
      @mixed = MIXED.first
    end

    def restrict(permissions)
      prior = [@time, @weather, @same, @mixed, @changes.size]
      @time = nil unless permissions.include?("time")
      @weather = nil unless permissions.include?("weather")
      @same = SAME.first unless permissions.include?("same")
      @mixed = MIXED.first unless permissions.include?("mixed")
      @changes.delete_if { |_key, action| !permissions.include?(action) }
      @revision += 1 if prior != [@time, @weather, @same, @mixed, @changes.size]
    end

    def configure(action, value)
      value = nil if value == "auto"
      case action
      when "time"
        reject! if value && !HOURS.key?(value)
        @time = value
      when "weather"
        reject! if value && !WEATHER.key?(value)
        @weather = value
      when "same"
        reject! unless SAME.include?(value)
        @same = value
      when "mixed"
        reject! unless MIXED.include?(value)
        @mixed = value
      else
        reject!
      end
      @revision += 1
    end

    def reject!
      raise TrackerLookupError.new("encounter_unavailable", "This encounter change is unavailable. Refresh the list and try again.")
    end

    # A group is one complete table or one first slot's complete partner roll.
    def change(action, key, group, targets, pair)
      reject! unless @seen[key] && targets.include?(key) && %w[boost ban].include?(action)
      replacement = @changes[key] == action ? nil : action
      if replacement == "ban" && !pair
        reject! unless (group - targets).any? { |id| @changes[id] != "ban" }
      end
      group.each { |id| @changes.delete(id) if @changes[id] == "boost" } if replacement == "boost"
      targets.each do |id|
        replacement ? @changes[id] = replacement : @changes.delete(id)
      end
      @revision += 1
    end

    def reset(keys)
      keys.each { |key| @changes.delete(key) }
      @revision += 1
    end

    def eligible(entries)
      available = entries.reject { |row| @changes[yield(row)] == "ban" }
      favored = available.select { |row| @changes[yield(row)] == "boost" }
      return favored if !favored.empty? && rand(3) != 0
      return available
    end

    def partner_tables(tables, first, origin)
      favored = nil
      eligible = tables.filter_map do |name, entries|
        remaining = entries.reject do |entry|
          action = @changes[pair_key(first, entry.area_entry_id, origin)]
          favored = [name, [entry]] if action == "boost"
          action == "ban"
        end
        [name, remaining] unless remaining.empty?
      end
      return [favored] if favored && rand(3) != 0
      return eligible
    end

    def pair_key(first, second, origin)
      _, map_id, source = first.split(":", 3)
      return ["encounter_fusion", map_id, origin, source, second.split(":", 3).last].join(":")
    end

    # Each table has an equal share of a mixed roll, irrespective of total weight.
    def distribution(tables)
      allowed = tables.map do |table|
        table.select { |key, weight| weight > 0 && @changes[key] != "ban" }
      end.reject(&:empty?)
      regular = {}
      allowed.each do |table|
        total = table.values.sum.to_f * allowed.length
        table.each { |key, weight| regular[key] = weight / total }
      end
      favored = regular.select { |key, _weight| @changes[key] == "boost" }
      unless favored.empty?
        share = favored.values.sum
        regular.each do |key, weight|
          regular[key] = (weight + 2.0 * favored.fetch(key, 0) / share) / 3.0
        end
      end
      return regular
    end
  end

  def self.encounter_controls(create = false)
    return nil if !$PokemonGlobal || !$PokemonGlobal.ironmon_mode || $PokemonGlobal.ironmon_run_result
    run_id = $PokemonGlobal.ironmon_run_id
    return nil if !run_id || run_id.empty?
    controls = $PokemonGlobal.ironmon_encounter_controls
    return controls if controls && controls.run_id == run_id
    return nil unless create
    return $PokemonGlobal.ironmon_encounter_controls = EncounterControls.new(run_id)
  end

  def self.encounter_permissions
    return [] unless tracker_connection.respond_to?(:encounter_permissions)
    return tracker_connection.encounter_permissions
  end

  def self.enabled_encounter_controls
    controls = encounter_controls
    return nil if !controls || encounter_permissions.empty?
    return controls
  end

  def self.record_encounter_sightings(keys)
    controls = encounter_controls(true)
    return unless controls
    keys.compact.each { |key| controls.seen[key] = true }
  end

  def self.restrict_encounter_controls
    controls = encounter_controls
    return unless controls
    prior = [controls.time, controls.weather]
    controls.restrict(encounter_permissions)
    refresh_encounter_conditions if prior != [controls.time, controls.weather]
  end

  def self.refresh_encounter_conditions
    return unless $game_map && $game_weather && $game_screen
    metadata = GameData::MapMetadata.try_get($game_map.map_id)
    update_overworld_weather($game_map.map_id) if metadata && metadata.outdoor_map
  end
end

alias ironmon_unlocked_time pbGetTimeNow
def pbGetTimeNow
  now = ironmon_unlocked_time
  lock = Ironmon.enabled_encounter_controls&.time
  return now unless lock
  return Time.new(now.year, now.month, now.day, Ironmon::EncounterControls::HOURS.fetch(lock), 0, 0, now.utc_offset)
end

class GameWeather
  # The underlying weather simulation must continue using the natural forecast.
  alias ironmon_forecast_update update_weather
  def update_weather
    @ironmon_updating_weather = true
    return ironmon_forecast_update
  ensure
    @ironmon_updating_weather = false
  end

  def ironmon_locked_weather(map_id)
    return nil if !$game_map || map_id != $game_map.map_id
    lock = Ironmon.enabled_encounter_controls&.weather
    return nil unless lock
    metadata = GameData::MapMetadata.try_get(map_id)
    return nil unless metadata && metadata.outdoor_map
    local = @current_weather && @current_weather[map_id]
    return nil if local && [:HarshSun, :HeavyRain, :StrongWinds].include?(local[0])
    type = Ironmon::EncounterControls::WEATHER.fetch(lock)
    return get_updated_weather(type, type == :None ? 0 : 1, map_id)
  end

  alias ironmon_unlocked_weather_type get_map_weather_type
  def get_map_weather_type(map_id)
    return ironmon_unlocked_weather_type(map_id) if @ironmon_updating_weather
    lock = ironmon_locked_weather(map_id)
    return lock ? lock.first : ironmon_unlocked_weather_type(map_id)
  end

  alias ironmon_unlocked_weather_intensity get_map_weather_intensity
  def get_map_weather_intensity(map_id)
    return ironmon_unlocked_weather_intensity(map_id) if @ironmon_updating_weather
    lock = ironmon_locked_weather(map_id)
    return lock ? lock.last : ironmon_unlocked_weather_intensity(map_id)
  end
end

alias ironmon_local_weather update_overworld_weather
def update_overworld_weather(map_id)
  lock = $game_weather && $game_weather.ironmon_locked_weather(map_id)
  return ironmon_local_weather(map_id) unless lock
  set_weather_ambient_sounds(*lock)
  $game_screen.weather(*lock, 0)
end

class PokemonEncounters
  # Apply the draw after Hoenn chooses its weather table. Delegate level and
  # ability handling to the original engine, restoring all rows for partners.
  alias ironmon_unmodified_draw pokemonEssentials_PokemonEncounter_choose_wild_pokemon
  def pokemonEssentials_PokemonEncounter_choose_wild_pokemon(type, *arguments)
    controls = Ironmon.enabled_encounter_controls
    entries = @encounter_tables[type] if controls && !controls.changes.empty? && !isFusionForced?
    if entries && entries.any? { |entry| entry.respond_to?(:area_entry_id) && controls.changes.key?(entry.area_entry_id) }
      filtered = controls.eligible(entries) { |row| row.area_entry_id }
      if filtered.any? { |row| row[0] > 0 }
        begin
          @encounter_tables[type] = filtered
          return ironmon_unmodified_draw(type, *arguments)
        ensure
          @encounter_tables[type] = entries
        end
      end
    end
    return ironmon_unmodified_draw(type, *arguments)
  end
end
