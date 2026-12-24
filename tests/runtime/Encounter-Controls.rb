module IronmonEncounterControlTests
  def self.assert(condition, message)
    raise "Encounter controls failed: #{message}" unless condition
  end

  def self.reject
    yield
    raise "Encounter controls unexpectedly accepted an invalid change."
  rescue Ironmon::TrackerLookupError => error
    assert(!error.message.include?("Land"), "rejection omits hidden identities")
  end

  def self.test_transport_and_draw(metadata, generator)
    original = [$PokemonGlobal, $Trainer, $game_map, $game_switches, $game_weather, $game_screen, $PokemonSystem, Ironmon.tracker_connection]
    $PokemonGlobal = PokemonGlobalMetadata.new
    $PokemonGlobal.ironmon_mode = true
    $PokemonGlobal.ironmon_seed = 1
    $PokemonGlobal.ironmon_run_id = "encounter-test"
    $PokemonGlobal.ironmon_configuration = Ironmon::Configuration.new(:normal_only, :normal_only)
    $PokemonGlobal.ironmon_species_generator_version = Ironmon::SpeciesGenerator::SCHEMA_VERSION
    $PokemonGlobal.encounter_version = 0
    $game_switches = Game_Switches.new
    $game_map = Struct.new(:map_id).new(10)
    $Trainer = Struct.new(:first_pokemon).new(nil)
    $PokemonSystem = PokemonSystem.new
    $PokemonSystem.overworld_encounters = false
    $game_weather = $game_screen = nil
    ledger = Ironmon.default_run_ledger
    ledger["current_attempt"] = { "attempt_number" => 1, "run_id" => "encounter-test", "seed" => 1,
      "result" => "active", "active_seconds" => 0.0 }
    $PokemonGlobal.ironmon_run_ledger = ledger
    sources = %i[tracker_area_catalog tracker_area_lookup_context tracker_area_encounter_metadata tracker_area_species_generator].to_h do |name|
      [name, Ironmon.method(name)]
    end
    area = { "area_id" => "area:17" }
    Ironmon.define_singleton_method(:tracker_area_catalog) { [area] }
    Ironmon.define_singleton_method(:tracker_area_lookup_context) { |_, _| [{ "overworld_encounters" => false }, false] }
    Ironmon.define_singleton_method(:tracker_area_encounter_metadata) { |_, _| metadata }
    Ironmon.define_singleton_method(:tracker_area_species_generator) { |_, _| generator }
    connection = Ironmon::TrackerConnection.new
    Ironmon.instance_variable_set(:@tracker_connection, connection)
    messages = []
    connection.define_singleton_method(:queue_message) { |message| messages << message }
    settings = { "encounter_controls" => true, "encounter_time" => true, "encounter_same" => true }
    connection.apply_feature_settings(settings)
    row = metadata.first
    key = row["entry_id"]
    payload = { "area_id" => area["area_id"], "entries" => [key] }
    send_request = lambda do |extra|
      connection.send(:handle_request, { "request_id" => "edit", "run_id" => "encounter-test",
        "command" => "encounter_controls", "payload" => payload.merge(extra) })
      messages.last
    end
    read = send_request.call({})
    assert(read["success"] && !read["payload"]["rows"][key]["can_edit"], "live inspection requires a sighting: #{read.inspect}")
    assert(!send_request.call({ "entry_id" => key, "action" => "ban", "revision" => 0 })["success"], "unseen row rejected")
    assert(!send_request.call({ "entry_id" => key, "action" => "boost", "revision" => 0 })["success"], "disabled edit rejected")
    assert(!send_request.call({ "recipe" => {} })["success"], "archive cannot be edited")
    Ironmon.record_encounter_sightings([key])
    assert(send_request.call({})["payload"]["rows"][key]["can_edit"], "sighting permits row action")
    night = send_request.call({ "action" => "time", "condition" => "night", "revision" => 0 })
    assert(night["success"] && night["payload"]["condition_offset"] == 0, "night falls back to the base method")
    assert(pbGetTimeNow.hour == 20, "night boundary")
    midday = send_request.call({ "action" => "time", "condition" => "midday", "revision" => 1 })
    assert(midday["payload"]["condition_offset"] == 3 && !send_request.call({})["payload"]["condition_offset"], "daytime page follows a lock only once")
    assert(send_request.call({ "action" => "same", "rate" => 40, "revision" => 2 })["payload"]["same"] == 40, "absolute rate acknowledged")
    controls = Ironmon.encounter_controls
    entries = [Ironmon::AreaEncounterEntry.new([40, :BULBASAUR, 5, 5], "encounter:10:0:Land:1"),
               Ironmon::AreaEncounterEntry.new([60, :SQUIRTLE, 8, 8], "encounter:10:0:Land:2")]
    ids = entries.map(&:area_entry_id)
    Ironmon.record_encounter_sightings(ids)
    controls.change("ban", ids.first, ids, [ids.first], false)
    tables = { :Land => entries }
    encounters = PokemonEncounters.allocate
    encounters.instance_variable_set(:@encounter_tables, tables)
    10.times do
      result = encounters.choose_wild_pokemon(:Land)
      assert(result == [:SQUIRTLE, 8] && tables[:Land].equal?(entries), "engine uses the permitted row and restores its table")
    end
    connection.apply_feature_settings({})
    assert(controls.changes.empty? && controls.time.nil? && controls.same == 10, "master releases active edits")
    $PokemonGlobal.ironmon_run_id = "another-run"
    assert(!send_request.call({})["success"] && Ironmon.encounter_controls(true).seen.empty?, "new run invalidates commands and sightings")
  ensure
    $PokemonGlobal, $Trainer, $game_map, $game_switches, $game_weather, $game_screen, $PokemonSystem, connection = original
    Ironmon.instance_variable_set(:@tracker_connection, connection)
    sources&.each { |name, method| Ironmon.define_singleton_method(name, method) }
  end

  def self.run
    controls = Ironmon::EncounterControls.new("test-run")
    generator = Object.new
    generator.define_singleton_method(:map_number) { |number, context| number }
    metadata = []
    { "Land" => [[1, 30], [2, 30], [3, 40]], "Water" => [[2, 20], [3, 80]],
      "LandDay" => [[3, 100]], "Cave" => [[4, 50], [4, 50]], "OldRod" => [[5, 100]] }.each do |method, entries|
      entries.each_with_index do |(species, weight), index|
        metadata << { "entry_id" => "encounter:17:0:#{method}:#{index + 1}",
          "map_id" => 17, "version" => 0, "encounter_type" => method, "slot" => index + 1,
          "source_species" => species, "context_slot" => index, "weight" => weight }
      end
    end
    first, second, third, water, _, _, cave = metadata.map { |row| row["entry_id"] }
    pair = controls.pair_key(first, second, :standard_same)
    reverse = controls.pair_key(second, first, :standard_same)
    other = controls.pair_key(first, third, :standard_same)
    mixed = controls.pair_key(first, water, :standard_cross)
    assert(pair == "encounter_fusion:17:standard_same:0:Land:1:0:Land:2", "ordered key")
    page = lambda do |entries, action = nil, key = nil|
      view = Ironmon::EncounterControlPage.new(controls, Ironmon::EncounterControls::PERMISSIONS, metadata, generator, false)
      view.apply({ "action" => action, "entry_id" => key, "entries" => entries, "revision" => controls.revision })
      view.snapshot.fetch("rows")
    end
    reject { page.call([first], "ban", first) }
    [first, second, third, cave, pair, reverse, other, mixed].each { |key| controls.seen[key] = true }
    reject { page.call([cave], "ban", cave) }
    page.call([second], "ban", second)
    assert(page.call([first])[first]["draw"].round(2) == 42.86, "off-page entries contribute")
    assert(page.call([first], "boost", first)[first]["draw"].round(2) == 80.95, "boost uses two thirds")
    page.call([second], "boost", second)
    assert(controls.changes == { second => "boost" }, "boost transfers and replaces a ban")
    page.call([first], "ban", first)
    assert(page.call([pair])[pair]["base_banned"] && page.call([reverse])[reverse]["partner"] > 0, "base ban is directional")
    reject { page.call([pair], "boost", pair) }
    page.call([first], "reset")
    assert(page.call([mixed])[mixed]["partner"] == 6.66667, "one of Water, LandDay and Cave then a 20 percent slot")
    page.call([pair], "ban", pair)
    assert(page.call([other])[other]["chance"] == 3.0, "partner redistribution")
    controls.configure("same", 30)
    controls.configure("mixed", 20)
    reject { controls.configure("same", 40.1) }
    row = page.call([other], "ban", other)[other]
    assert(row["same"] == 0 && row["mixed"] == 20 && row["chance"] == 0, "empty branch leaves eighty percent single")
    assert(page.call([reverse])[reverse]["same"] == 30, "reverse not banned")
    page.call([mixed], "boost", mixed)
    page.call([pair], "reset")
    assert(controls.changes == { mixed => "boost" } && controls.mixed == 20, "local reset preserves other groups and rates")
    controls.configure("time", "night")
    controls.configure("weather", "rain")
    controls.restrict(%w[mixed weather])
    assert(!controls.time && controls.weather == "rain" && controls.changes.empty? && controls.same == 10 && controls.mixed == 20, "permission removal")
    controls.restrict([])
    assert(controls.mixed == 5 && !controls.weather && controls.seen[first], "master clears effects and retains sightings")
    overworld = Ironmon::EncounterControlPage.new(controls, ["ban"], metadata, generator, true)
    reject { overworld.apply({ "entries" => [pair] }) }
    reject { overworld.apply({ "entries" => [first], "action" => "ban", "entry_id" => first, "revision" => -1 }) }
    test_transport_and_draw(metadata, generator)
  end
end

IronmonEncounterControlTests.run
