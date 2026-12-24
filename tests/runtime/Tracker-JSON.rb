module IronmonTrackerJsonRuntimeTests
  def self.run
    text = "Pok\u00e9mon Breeder \u2640 \u{1F600}"
    expected = '"' + text + '"'
    raise "UTF-8 tracker text changed" if Ironmon.tracker_json_string(text) != expected
    binary = text.dup.force_encoding(Encoding::ASCII_8BIT)
    raise "Binary UTF-8 tracker text was double encoded" if Ironmon.tracker_json_string(binary) != expected
    raise "Tracker text input was modified" if binary.encoding != Encoding::ASCII_8BIT
    raise "Tracker JSON quote escaping changed" if Ironmon.tracker_json_string('"').bytes != [34, 92, 34, 34]
    raise "Tracker JSON newline escaping changed" if Ironmon.tracker_json_string("\n").bytes != [34, 92, 110, 34]
    connection = Ironmon::TrackerConnection.new
    controls = (1..31).to_a.pack("U*") + "\"\\/ \u2028\u2029 Pokémon ニドラン ♀ 🦊"
    encoded_controls = Ironmon.tracker_json_generate({ "controls" => controls })
    round_trip = connection.send(:normalize_json, HTTPLite::JSON.parse(encoded_controls))
    raise "JSON control characters or Unicode did not round-trip" if round_trip["controls"] != controls
    raise "JSON NUL escaping changed" if Ironmon.tracker_json_string("\0").bytes != [34, 92, 117, 48, 48, 48, 48, 34]
    invalid_ascii = "\xff".b.force_encoding(Encoding::US_ASCII)
    raise "Legacy US-ASCII byte conversion changed" if Ironmon.tracker_json_string(invalid_ascii).bytes != [34, 195, 191, 34]
    decoded = connection.send(:normalize_json, HTTPLite::JSON.parse('{"hat":null,"dye":137,"name":"null : test","values":[true,false,1.5]}'))
    raise "Null accessory was not decoded" if !decoded.has_key?("hat") || !decoded["hat"].nil?
    raise "Integral wardrobe dye was not normalized" if !decoded["dye"].is_a?(Integer) || decoded["dye"] != 137
    raise "JSON strings or primitive values changed" if decoded["name"] != "null : test" || decoded["values"] != [true, false, 1.5]
    bar = Struct.new(:hp, :totalhp)
    { 0 => [0, 0], 1 => [1, 1], 250 => [25, 24], 251 => [26, 24],
      500 => [50, 47], 501 => [51, 47], 999 => [99, 94], 1000 => [100, 94] }.each do |hp, reading|
      result = Ironmon.tracker_visible_health(bar.new(hp, 1000))
      raise "Unexpected public health display" unless result == { "hp_percent" => reading[0], "hp_steps" => reading[1] }
    end
    raise "Invalid battle bar was displayed" unless Ironmon.tracker_visible_health(bar.new(0, 0)).empty?
    recipe = { "run_id" => "lookup-json" }
    permissions = { :overview => true, :obtainability => false, :wild => false, :trainer => false }
    materials = Ironmon.tracker_pokemon_search_for_recipe(
      { "query" => "", "normal_only" => true, "limit" => 7 }, recipe, permissions
    )
    raise "Empty material search is incomplete" unless materials["total"] == Ironmon.normal_species_pool.length
    first = materials["matches"].first
    raise "Material types missing" if first["types"].empty?
    lookup = { "species_id" => first["species_id"], "section" => "overview" }
    visible = Ironmon.tracker_pokemon_lookup_for_recipe(lookup, recipe, permissions)
    hidden = Ironmon.tracker_pokemon_lookup_for_recipe(lookup, recipe, permissions.merge(:overview => false))
    facts = visible["overview"]["facts"]
    raise "Missing species facts" unless facts["height"] > 0 && facts["egg_groups"].is_a?(Array)
    raise "Overview escaped its grant" if hidden["overview"].key?("facts")
    puts "Tracker JSON text regressions passed"
  end
end

IronmonTrackerJsonRuntimeTests.run
