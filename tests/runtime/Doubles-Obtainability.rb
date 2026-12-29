# The search badges, detail page and graph query this service for the same run.
module IronmonDoublesObtainabilityChecks
  def self.test_response_framing
    connection = Ironmon::TrackerConnection.new
    request = { "request_id" => "lookup-fixture", "run_id" => "fixture", "payload" => {} }
    frames_for = proc do |payload|
      connection.instance_variable_set(:@output_buffer, "")
      connection.send(:queue_obtainability_response, request, payload)
      connection.instance_variable_get(:@output_buffer).each_line.map do |line|
        raise "Lookup frame exceeds the transport limit" if line.chomp.bytesize > Ironmon::TRACKER_MAXIMUM_MESSAGE_BYTES
        connection.send(:normalize_json, HTTPLite::JSON.parse(line))
      end
    end
    work = { "pairs" => [Random.new(912).bytes(800_000)].pack("m0"), "phase" => "Pokémon" }
    legacy = frames_for.call(work)
    raise "Legacy tracker received incompatible lookup data" unless legacy.size == 1 && legacy[0].dig("error", "code") == "response_too_large"
    request["payload"]["lookup_response_encoding"] = 1
    small = { "complete" => false }
    raise "Small lookup response changed" unless frames_for.call(small).first["payload"] == small
    fields = { "seed" => 8_900_000_000_000_001, "job_id" => "Pokémon",
               "entries" => Array.new(100) { |i| { "path_length" => i + 1 } }, "empty" => [] }
    checkpoints = 0
    prepared = Ironmon::PreparedTrackerJsonObject.new(fields) { checkpoints += 1 }
    raise "Large proof list did not yield during encoding" unless checkpoints > fields.size + 1
    expected = Ironmon.tracker_json_generate({ "fusion_closure_work" => fields })
    2.times do
      actual = Ironmon.tracker_json_generate({ "fusion_closure_work" => prepared })
      raise "Prepared job changed the tracker wire format" unless actual.b == expected.b
    end
    frames = frames_for.call(work)
    raise "Expected multiple lookup frames" unless frames.size > 1
    json = Ironmon.tracker_json_generate(work)
    compressed = "".b
    frames.each_with_index do |frame, index|
      part = frame.fetch("payload").fetch("lookup_response_part")
      raise "Incorrect lookup correlation" unless frame["success"] && frame["request_id"] == request["request_id"] && frame["run_id"] == request["run_id"]
      raise "Incorrect lookup part metadata" unless part["version"] == 1 && part["index"] == index && part["count"] == frames.size && part["uncompressed_bytes"] == json.bytesize
      compressed << part.fetch("data").unpack1("m0")
    end
    raise "Lookup transfer lost data" unless Zlib::Inflate.inflate(compressed) == json.b
  end

  def self.test_request_framing
    connection = Ironmon::TrackerConnection.new
    route = { "schema_version" => 1, "type" => "request", "command" => "pokemon_obtainability",
              "request_id" => "upload", "run_id" => "archive", "battle_id" => "rival" }
    payload = { "edges" => "+" * Ironmon::TRACKER_MAXIMUM_MESSAGE_BYTES, "name" => "Pokémon" }
    json = Ironmon.tracker_json_generate(payload)
    size = Ironmon::LOOKUP_REQUEST_PART_BYTES
    count = (json.bytesize + size - 1) / size
    frames = count.times.map do |index|
      part = { "version" => 1, "index" => index, "count" => count, "uncompressed_bytes" => json.bytesize,
               "data" => [json.byteslice(index * size, size)].pack("m0") }
      route.merge("payload" => { "lookup_request_part" => part })
    end
    calls = []
    original = Ironmon.method(:tracker_obtainability)
    Ironmon.define_singleton_method(:tracker_obtainability) do |actual, run|
      calls << [actual, run]
      { "complete" => true }
    end
    rejects = proc do |frame|
      connection.send(:handle_message, frame)
      error = connection.send(:normalize_json, HTTPLite::JSON.parse(connection.instance_variable_get(:@output_buffer)))
      raise "Invalid upload did not return a correlated error" unless error["request_id"] == frame["request_id"] &&
        error["run_id"] == frame["run_id"] && error.dig("error", "code") == "invalid_query"
      connection.instance_variable_set(:@output_buffer, "")
      raise "Invalid upload reached lookup" unless calls.empty?
    end
    rejects.call(frames.last)
    connection.send(:handle_message, frames.first)
    rejects.call(frames[1].merge("run_id" => "different"))
    connection.send(:handle_message, frames.first)
    rejects.call(frames.first)
    bad = frames.first.dig("payload", "lookup_request_part").merge("uncompressed_bytes" => Ironmon::LOOKUP_REQUEST_MAXIMUM_BYTES + 1)
    rejects.call(route.merge("payload" => { "lookup_request_part" => bad }))
    connection.send(:handle_message, frames.first.merge("request_id" => "cancelled-navigation"))
    frames.each_with_index do |frame, index|
      connection.send(:handle_message, frame)
      raise "Partial upload reached lookup" if index + 1 < count && !calls.empty?
    end
    raise "Completed upload changed data, route or dispatch count" unless calls == [[payload, "archive"]]
    reply = connection.send(:normalize_json, HTTPLite::JSON.parse(connection.instance_variable_get(:@output_buffer)))
    raise "Restored lookup did not reply normally" unless reply["success"] && reply["request_id"] == "upload"

    received = []
    connection.define_singleton_method(:handle_message) { |message| received << message }
    line = '{"name":"Pokémon"}'.b
    maximum = Ironmon::TRACKER_MAXIMUM_MESSAGE_BYTES
    connection.instance_variable_set(:@input_buffer, line.ljust(maximum) + "\n" + line + "\n")
    connection.send(:process_input_lines)
    raise "Valid adjacent maximum-sized frame was rejected" unless received.size == 2 && received.first == received.last
    connection.instance_variable_set(:@input_buffer, line.ljust(maximum + 1))
    begin
      connection.send(:process_input_lines)
      raise "Oversized partial frame was accepted"
    rescue RuntimeError => error
      raise unless error.message.include?("framing limit")
    end
  ensure
    Ironmon.define_singleton_method(:tracker_obtainability, original) if original
  end

  def self.test_pivot_orientation(rules)
    [{}, { "active_run" => true }].each do |metadata|
      recipe = { "seed" => 42, "configuration" => rules.to_h }.merge(metadata)
      service = Ironmon::TrackerObtainabilityService.new(recipe, true)
      service.instance_variable_set(:@configuration, rules)
      service.send(:add_direct_source, :PIKACHU, "Starter", "Choose Pikachu", { :starter => "Pikachu" }, false)
      service.send(:add_direct_source, :CHARMANDER, "Wild encounter", "Catch Charmander", {}, true)
      service.instance_variable_set(:@material_pairs_prepared, true)
      raise "A retained runner and a new catch could not fuse" unless service.prove_player_fusion_pair(:PIKACHU, :CHARMANDER, :B25H4)
      reverse = service.prove_player_fusion_pair(:CHARMANDER, :PIKACHU, :B4H25)
      raise "Material witness used the wrong pivot orientation" if reverse
    end
  end

  def self.test_singles_incoming_head(rules)
    service = Ironmon::TrackerObtainabilityService.new({ "configuration" => rules.to_h }, true)
    service.instance_variable_set(:@configuration, rules)
    service.instance_variable_set(:@material_pairs_prepared, true)
    service.send(:add_direct_source, :IVYSAUR, "Gift", "Take Ivysaur", {}, false, "one-gift")
    retained = service.send(:clone_plan, service.send(:best_plan, :IVYSAUR))
    retained[:source_uses] = {}
    retained[:reason] = "Evolution"
    service.send(:add_plan, :PIDGEY, retained)
    raise "A retained-only head made a singles pivot possible" if service.prove_player_fusion_pair(:IVYSAUR, :PIDGEY, :B1H40)
    raise "The same gift paid for both materials" if service.prove_player_fusion_pair(:IVYSAUR, :IVYSAUR, :B2H2)
    raise "A held evolution could not serve as body" unless service.prove_player_fusion_pair(:PIDGEY, :IVYSAUR, :B16H2)
    service.send(:add_direct_source, :PIDGEY, "Wild encounter", "Catch Pidgey", {}, true)
    raise "A later catch was hidden by an existing retention proof" unless service.prove_player_fusion_pair(:IVYSAUR, :PIDGEY, :B1H40)
  end

  def self.test_spent_unfusion(rules)
    recipe = { "seed" => 42, "configuration" => rules.to_h, "active_run" => true }
    service = Ironmon::TrackerObtainabilityService.new(recipe, true)
    service.instance_variable_set(:@configuration, rules)
    service.instance_variable_set(:@material_pairs_prepared, true)
    mapper = Object.new
    def mapper.canonical_material_ids(_); [25, 25]; end
    service.instance_variable_set(:@caught_material_mapper, mapper)
    generator = Object.new
    def generator.branches_for(species)
      target = { :PIKACHU => :RAICHU, :EEVEE => :JOLTEON }[species.id]
      return [] unless target
      [{ :target_id => target, :effective_methods => [{ :method => :Item, :parameter => :THUNDERSTONE }] }]
    end
    service.instance_variable_set(:@normal_generator, generator)
    service.instance_variable_get(:@resource_supply)[:THUNDERSTONE] = 1
    service.send(:add_direct_source, :CHARMANDER, "Gift", "Take Charmander", {}, false, "one-event")
    caught = { :items => {}, :constraints => {}, :source_uses => {}, :path_length => 1 }
    service.send(:apply_caught_fusion_transformation, :B1H2, caught)
    service.send(:close_normal_evolutions)
    kept = [:PIKACHU, :RAICHU]
    kept += [:EEVEE, :VAPOREON, :JOLTEON, :FLAREON] if rules.doubles?
    kept.each do |species|
      raise "Lost ownership through unfusion for #{species}" unless service.send(:best_plan, species)
      raise "A spent body passed material preparation for #{species}" if service.send(:compatible_pivot?, species, :CHARMANDER)
      raise "A spent body appeared in the lookup for #{species}" if service.prove_player_fusion_pair(species, :CHARMANDER, :B25H4)
    end
    raise "Unfusion mark finalized too early" unless service.passive_identity_status(:PIKACHU) == "calculating"
    service.instance_variable_set(:@fusion_mapping_complete, true)
    service.instance_variable_set(:@tracker_fusion_origins, "")
    raise "Spent path missing on search" unless service.passive_identity_status(:PIKACHU) == "unfusion_only"
    raise "Evolution lost the spent action" unless service.passive_identity_status(:RAICHU) == "unfusion_only"
    raise "Spent path missing on details" unless service.target_snapshot(GameData::Species.get(:PIKACHU))["status"] == "unfusion_only"
    marks = service.snapshot(nil, ["PIKACHU:0", "CHARMANDER:0"])
    raise "Spent path missing in graph" unless marks["unfusion_only_species_ids"] == ["PIKACHU:0"]
    raise "Amber should still be obtainable" unless marks["obtainable_species_ids"].include?("PIKACHU:0")
    service.send(:add_direct_source, :PIKACHU, "Gift", "Take Pikachu instead", {}, false, "one-event")
    service.send(:close_normal_evolutions)
    raise "A fresh route should win" unless service.passive_identity_status(:PIKACHU) == "obtainable"
    raise "A fresh evolution route should win" unless service.passive_identity_status(:RAICHU) == "obtainable"
    bodies = service.instance_variable_get(:@fusion_body_plans)
    kept.each do |species|
      plan = bodies.fetch(species).first
      raise "A fresh route lost its one-time source" unless plan[:source_uses] == { "one-event" => 1 }
      if [:RAICHU, :VAPOREON, :JOLTEON, :FLAREON].include?(species)
        raise "A fresh evolution route lost its stone" unless plan[:items] == { :THUNDERSTONE => 1 }
      end
      raise "A spent route bypassed a shared gift for #{species}" if service.prove_player_fusion_pair(species, :CHARMANDER, :B25H4)
    end
    service.send(:add_direct_source, :CHARMANDER, "Wild encounter", "Catch Charmander", {}, true)
    kept.each do |species|
      raise "An independent body route was lost for #{species}" unless service.prove_player_fusion_pair(species, :CHARMANDER, :B25H4)
    end
    limit = Ironmon::TrackerObtainabilityService::MAX_PLANS_PER_SPECIES
    limit.times do |index|
      service.send(:add_direct_source, :PIKACHU, "Gift", "Another gift", {}, false, "extra-gift-#{index}")
    end
    service.send(:close_normal_evolutions)
    raise "The ownership proof cap discarded distinct body routes" unless bodies.fetch(:RAICHU).size == limit + 1
  end

  def self.test_derived_catch_paths(rules)
    service = Ironmon::TrackerObtainabilityService.new({ "seed" => 42, "configuration" => rules.to_h }, true)
    service.instance_variable_set(:@configuration, rules)
    mapper = Object.new
    def mapper.canonical_material_ids(_); [25, 26]; end
    service.instance_variable_set(:@caught_material_mapper, mapper)
    fused = GameData::Species.get(:B25H4)
    name = Ironmon.tracker_species_display_name(fused)
    lookup = Ironmon.method(:tracker_search_species_name)
    begin
      Ironmon.define_singleton_method(:tracker_search_species_name) { |id| raise "Resolved #{id} before a path was requested" }
      service.send(:apply_derived_caught_fusion_transformation, fused.id_number)
    ensure
      Ironmon.define_singleton_method(:tracker_search_species_name, lookup)
    end
    service.instance_variable_set(:@fusion_mapping_complete, true)
    catch_step = "Catch the derived wild fusion #{name}"
    catch_result = service.target_snapshot(fused)
    raise "Lost the named wild fusion catch" unless catch_result["path"] == [catch_step] && catch_result["reason"] == "Derived wild fusion"
    component = service.target_snapshot(GameData::Species.get(:PIKACHU))
    unfusion = [catch_step, "Unfuse the caught fusion and keep Pikachu"]
    raise "Lost the canonical unfusion witness" unless component["path"] == unfusion && component["reason"] == "Caught-fusion random-component unfusion"
    return unless rules.doubles?
    fusion_partner = service.target_snapshot(GameData::Species.get(:B1H2))
    raise "Lost the fusion partner path" unless fusion_partner["reason"] == "Partner of #{name}." &&
      fusion_partner["path"] == [catch_step, "Acquire #{name} to receive its partner."]
    normal_partner = service.target_snapshot(GameData::Species.get(:EEVEE))
    raise "Lost the unfused component's partner path" unless normal_partner["reason"] == "Partner of Pikachu." &&
      normal_partner["path"] == unfusion + ["Acquire Pikachu to receive its partner."]
  end

  def self.run
    test_response_framing
    test_request_framing
    pairs = { :PIKACHU => :EEVEE, :EEVEE => :PIKACHU,
              :RAICHU => :VAPOREON, :VAPOREON => :RAICHU,
              :JOLTEON => :FLAREON, :FLAREON => :JOLTEON,
              :CHARMANDER => :SQUIRTLE, :SQUIRTLE => :CHARMANDER,
              :B25H4 => :B1H2, :B4H25 => :B2H1 }
    original = Ironmon.method(:combat_partner_species)
    Ironmon.define_singleton_method(:combat_partner_species) { |species, *| pairs.fetch(species) }
    config = Ironmon::Configuration
    [nil, config::DOUBLES_FORMAT].each do |format|
      [:random_component, :player_choice].each do |unfusion|
        test_spent_unfusion(config.new(:mixed, :mixed, unfusion, false, :mixed, format))
      end
    end
    [config.new, config.new(:mixed, :mixed, :random_component, false, :mixed, config::DOUBLES_FORMAT)].each do |rules|
      test_pivot_orientation(rules)
      test_derived_catch_paths(rules)
      service = Ironmon::TrackerObtainabilityService.new({ "seed" => 42, "configuration" => rules.to_h }, true)
      service.instance_variable_set(:@configuration, rules)
      service.send(:add_direct_source, :PIKACHU, "Wild encounter", "Catch Pikachu", {}, true)
      service.instance_variable_set(:@fusion_mapping_complete, true)
      eevee = service.target_snapshot(GameData::Species.get(:EEVEE))
      if rules.doubles?
        raise "Missing partner in detail" unless eevee["status"] == "obtainable" && eevee["path"].first == "Catch Pikachu"
        raise "Missing partner in search" unless service.passive_identity_status(:EEVEE) == "obtainable"
        incoming = service.send(:tracker_incoming_normal_proof_snapshot).map { |entry| entry["species_id"] }
        raise "Granted partner counted as caught material" unless incoming == [GameData::Species.get(:PIKACHU).id_number]
        raise "Unreachable pair bootstrapped itself" unless service.passive_identity_status(:VAPOREON) == "unobtainable"
        eevee_number = GameData::Species.get(:EEVEE).id_number
        rows = service.send(:tracker_proof_rows, service.instance_variable_get(:@plans), service.send(:independent_normal_evolutions))
        raise "Missing seeded partner-only provenance" unless rows.find { |row| row["species_id"] == eevee_number }["partner_only"]
        count = ((NB_POKEMON * (NB_POKEMON + 1)) >> 5) + 1
        words = Array.new(count, 0)
        words[eevee_number >> 5] |= (1 << (eevee_number & 31))
        summary = { "obtainable_count" => 2, "obtainable_fusion_words" => Array.new(count, 0),
                    "packed_executable_evolution_edges" => "", "partner_only_words" => words }
        service.send(:apply_tracker_closure_summary, summary)
        raise "Missing exclusive partner reason" unless service.target_snapshot(GameData::Species.get(:EEVEE))["reason"].include?("Pikachu")
        raise "The directly caught member was marked partner-only" if service.partner_only_identity?(:PIKACHU)
        raise "Lost partner-only membership in the bounded graph query" unless service.snapshot(nil, ["EEVEE:0", "PIKACHU:0"])["partner_only_species_ids"] == ["EEVEE:0"]
        source = service.send(:best_plan, :PIKACHU)
        evolved = service.send(:clone_plan, source)
        evolved[:items][:THUNDERSTONE] = 1
        evolved[:path] = service.send(:path_step, source[:path], nil, "Evolve Pikachu")
        service.send(:add_plan, :RAICHU, evolved)
        target = service.target_snapshot(GameData::Species.get(:VAPOREON))
        raise "Evolution lost its partner witness" unless target["path"].include?("Evolve Pikachu") &&
          target["required_items"]["THUNDERSTONE"] == 1
        service.send(:add_direct_source, :CHARMANDER, "Wild encounter", "Catch Charmander", {}, true)
        service.instance_variable_get(:@non_partner_species).delete(:RAICHU)
        service.instance_variable_set(:@normal_evolution_options, {
          :EEVEE => { :PIKACHU => [nil], :RAICHU => [:THUNDERSTONE] },
          :RAICHU => { :PIKACHU => [nil], :CHARMANDER => [:THUNDERSTONE] }
        })
        service.instance_variable_get(:@resource_supply)[:THUNDERSTONE] = 1
        raise "A partner cycle or two uses of one stone counted as first acquisition" if service.send(:independent_normal_evolutions)[:EEVEE]
        service.instance_variable_get(:@resource_supply)[:THUNDERSTONE] = 2
        raise "An independently affordable evolution was hidden" unless service.send(:independent_normal_evolutions)[:EEVEE]
        service.send(:add_direct_source, :EEVEE, "Later source", "Catch Eevee", {}, true)
        rows = service.send(:tracker_proof_rows, service.instance_variable_get(:@plans), service.send(:independent_normal_evolutions))
        raise "A dominated but directly caught source was ignored" if rows.find { |row| row["species_id"] == eevee_number }["partner_only"]
        begin
          service.send(:apply_tracker_closure_summary, summary.reject { |key, _| key == "partner_only_words" })
          raise "Doubles closure omitted partner-only membership"
        rescue Ironmon::TrackerLookupError => error
          raise unless error.code == "invalid_query" && service.partner_only_identity?(:EEVEE)
        end
      else
        test_singles_incoming_head(rules)
        raise "Singles acquired a Doubles-only partner" unless eevee["status"] == "unobtainable"
      end
    end
  ensure
    Ironmon.define_singleton_method(:combat_partner_species, original) if original
  end
end

IronmonDoublesObtainabilityChecks.run
