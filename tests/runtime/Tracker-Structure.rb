module IronmonTrackerStructureRuntimeTests
  OUTPUT_PATH = $ironmon_tracker_structure_test_output_path.to_s

  def self.assert(condition, message)
    raise "Tracker structure test failed: #{message}" if !condition
  end

  def self.assert_source(callable, expected_file, description)
    location = callable.source_location
    assert(location, "#{description} exposes its source location")
    assert(
      File.basename(location[0]) == expected_file,
      "#{description} is defined by #{expected_file}"
    )
  end

  def self.material_pair_at_offset(material_ids, requested_offset)
    offset = 0
    material_ids.each_with_index do |first, first_index|
      (first_index...material_ids.length).each do |second_index|
        return [first, material_ids[second_index]] if offset == requested_offset
        offset += 1
      end
    end
    raise "Tracker structure test failed: direct fusion offset is outside the material set"
  end

  def self.closure_result(service, snapshot, direct_fusions)
    maximum_fusion_number = (NB_POKEMON * NB_POKEMON) + NB_POKEMON
    return {
      "job_id" => snapshot["fusion_closure_work"]["job_id"],
      "incoming_head_checked" => !snapshot["fusion_closure_work"]["direct_encounter_only"],
      "fusion_body_checked" => !snapshot["fusion_closure_work"]["direct_encounter_only"],
      "obtainable_fusion_words" =>
        Array.new((maximum_fusion_number >> 5) + 1, 0),
      "direct_encounter_fusion_ids" => direct_fusions,
      "packed_executable_evolution_edges" => "",
      "obtainable_count" => service.instance_variable_get(
        :@plans
      ).count { |_identity, plans| !plans.empty? }
    }
  end

  def self.validate_resumable_obtainability_sources(recipe)
    service = Ironmon::TrackerObtainabilityService.new(recipe, true)
    service.send(:prepare_generators)
    def service.cooperative_checkpoint
      Fiber.yield
    end
    table = ["GameData::Encounter", 1, 0, :Land,
             Array.new(40) { [10, :BULBASAUR, 2, 3] }]
    fusion_constructions = 0
    trace = TracePoint.new(:call) do |event|
      fusion_constructions += 1 if
        event.defined_class == GameData::FusedSpecies &&
        event.method_id == :initialize
    end
    trace.enable
    worker = Fiber.new { service.send(:process_encounter_table, table) }
    worker.resume
    assert(
      worker.alive? && service.instance_variable_get(:@plans).empty?,
      "encounter preparation returns a frame before mapping the whole table"
    )
    worker.resume while worker.alive?
    service.singleton_class.send(:remove_method, :cooperative_checkpoint)
    service.send(:apply_caught_fusion_transformations)
    proofs = service.send(:tracker_base_proof_snapshot)
    trace.disable
    assert(
      fusion_constructions == 0 && !proofs.empty? &&
        !service.instance_variable_get(:@direct_caught_fusions).empty?,
      "encounter proofs and caught-fusion expansion use compact identities " +
        "without constructing complete fusion species"
    )
    uninterrupted = Ironmon::TrackerObtainabilityService.new(recipe, true)
    uninterrupted.send(:prepare_generators)
    uninterrupted.send(:process_encounter_table, table)
    uninterrupted.send(:apply_caught_fusion_transformations)
    assert(
      proofs == uninterrupted.send(:tracker_base_proof_snapshot),
      "resuming an encounter table preserves every proof and unfusion constraint"
    )
  ensure
    trace.disable if trace
  end

  def self.validate_resumable_tracker_results(recipe)
    service = Ironmon::TrackerObtainabilityService.new(recipe, true)
    service.instance_variable_set(:@configuration, Ironmon::Configuration.from(recipe["configuration"]))
    service.instance_variable_set(:@phase, :player_fusions)
    service.instance_variable_set(:@material_pairs_prepared, true)
    service.instance_variable_set(:@fusion_closure_job_id, "resumable-result")
    service.instance_variable_set(:@derived_caught_fusions_expanded, true)
    service.instance_variable_set(:@derived_caught_fusion_numbers, [])
    maximum = (NB_POKEMON * NB_POKEMON) + NB_POKEMON
    result = {
      "job_id" => "resumable-result", "direct_encounter_fusion_ids" => [],
      "incoming_head_checked" => true,
      "fusion_body_checked" => true,
      "obtainable_fusion_words" => Array.new((maximum >> 5) + 1, 0),
      "packed_executable_evolution_edges" => ["\x01" * 100_000].pack("m0"),
      "obtainable_count" => 0
    }
    service.queue_fusion_closure_result(result)
    assert(
      !service.complete? && service.scheduled_advance_allowed? &&
        service.snapshot["fusion_closure_work"].nil? &&
        service.instance_variable_get(:@tracker_executable_evolution_edges).nil?,
      "tracker replies queue decoding without publishing partial results or " +
        "requesting the same native job again"
    )
    def service.cooperative_checkpoint
      Fiber.yield
    end
    service.advance_for_milliseconds(6.0)
    assert(!service.complete?, "a large native result yields before completing")
    service.advance_for_milliseconds(6.0) until service.complete?
    assert(
      service.instance_variable_get(:@tracker_executable_evolution_edges) ==
        (1..100_000).to_a && !service.scheduled_advance_allowed?,
      "resumable base64 and delta decoding preserves every edge and stops " +
        "scheduling work on completion"
    )
    service.singleton_class.send(:remove_method, :cooperative_checkpoint)
    service.queue_fusion_closure_result(result.merge(
      "packed_executable_evolution_edges" => "!"
    ))
    error = begin
      service.advance_for_milliseconds(6.0)
      nil
    rescue Ironmon::TrackerLookupError => failure
      failure
    end
    assert(
      error && service.instance_variable_get(:@phase) == :failed &&
        !service.scheduled_advance_allowed?,
      "a malformed deferred result fails once instead of retrying every frame"
    )

    numbers = [[1, 2], [3, 4], [5, 6], [7, 8]].map do |body, head|
      (body * NB_POKEMON) + head
    end
    mapper = Ironmon::PlayerFusionMapper.new(
      recipe["seed"], numbers, {}, {},
      Ironmon.base_stat_generator_for(recipe["seed"], recipe["base_stat_source_fingerprint"])
    )
    imported = nil
    worker = Fiber.new do
      imported = mapper.import_prepared_pairing(
        [numbers.pack("V*")].pack("m0"), proc { Fiber.yield }
      )
    end
    worker.resume
    assert(
      worker.alive? && !mapper.pairing_prepared?,
      "native pairing validation yields before installing any assignment"
    )
    worker.resume while worker.alive?
    assert(
      imported && !mapper.pairing_prepared? &&
        mapper.instance_variable_get(:@paired_result_ids) == {
          numbers[0] => numbers[1], numbers[1] => numbers[0],
          numbers[2] => numbers[3], numbers[3] => numbers[2]
        },
      "native reverse hints retain orientation while the physical recipe table is still pending"
    )
    waiting = Ironmon::TrackerObtainabilityService.new(recipe, true)
    waiting.instance_variable_set(:@phase, :complete)
    assignment = { "version" => -1 }
    waiting.queue_player_fusion_pairing(assignment)
    waiting.queue_player_fusion_pairing({ "version" => -2 })
    assert(
      !waiting.complete? && waiting.scheduled_advance_allowed? &&
        waiting.instance_variable_get(:@pending_player_fusion_pairing).equal?(assignment),
      "pending gameplay pairing keeps completed services runnable and " +
        "duplicate polling preserves the in-flight import"
    )
    waiting.advance_for_milliseconds(6.0)
    assert(
      waiting.complete? && !waiting.player_fusion_pairing_pending? &&
        !waiting.scheduled_advance_allowed?,
      "rejected pairing data releases the pending import without installing it"
    )
  end

  def self.validate_resumable_predecessor_index
    original = Ironmon.fusion_predecessor_index
    document = original.instance_variable_get(:@document)
    catalog = Ironmon.evolution_catalog
    pool = Ironmon.custom_fusion_pool
    info = Ironmon.custom_fusion_pool_info
    validated = nil
    worker = Fiber.new do
      validated = Ironmon::FusionPredecessorIndex.new(
        document, catalog, pool, info, proc { Fiber.yield }
      )
    end
    worker.resume
    assert(worker.alive? && !validated, "full-pool index validation yields before publishing")
    worker.resume while worker.alive?
    fallback = Ironmon::FusionPredecessorIndex.new(document, catalog, pool.dup, info)
    assert(
      validated.packed_pool_membership.b == original.packed_pool_membership.b &&
        fallback.packed_pool_membership.b == original.packed_pool_membership.b &&
        Ironmon.custom_fusion_pool_service.packed_pool_membership.b ==
          original.packed_pool_membership.b,
      "numeric pool reuse and uncached validation produce identical membership"
    )
    restored = Marshal.load(Marshal.dump(document))
    restored["packed_pool_membership"] =
      restored["packed_pool_membership"].dup.force_encoding(Encoding::UTF_8)
    restored_index = Ironmon::FusionPredecessorIndex.new(restored, catalog, pool, info)
    assert(
      restored_index.packed_pool_membership.b == original.packed_pool_membership.b,
      "restored binary membership remains valid when Marshal retains a UTF-8 label"
    )
    profile_id = Ironmon.current_generation_profile_id
    Ironmon.with_generation_profile(profile_id) do
      component = Ironmon::CustomFusionComponent.decode(File.binread(
        Ironmon.generation_profile_component_path("custom_fusion_pool", profile_id)
      ))
      assert(
        Ironmon.custom_fusion_pool_service.packed_pool_membership.b == component["bitset"].b,
        "retained pinned-pool membership matches the validated profile component"
      )
    end
    malformed = begin
      Ironmon::FusionPredecessorIndex.new(
        document.merge("packed_pool_membership" => ""), catalog, pool, info
      )
      nil
    rescue Ironmon::FusionPredecessorIndexError => error
      error
    end
    assert(malformed, "numeric pool reuse still rejects mismatched membership")
  end

  def self.validate_grouped_derived_encounter_pairs(recipe)
    Ironmon.tracker_area_catalog.each do |area|
      metadata = Ironmon.tracker_area_encounter_metadata(area, recipe)
      sources = Ironmon.tracker_area_normal_encounter_sources(metadata, recipe)
      expected = {}
      sources.each do |first|
        sources.each do |second|
          cross = !Ironmon.tracker_area_same_encounter_table?(first, second)
          next if Ironmon.tracker_area_encounter_fusion_origins(
            first, second, cross
          ).empty?
          first_number = GameData::Species.get(first["species"]).id_number
          second_number = GameData::Species.get(second["species"]).id_number
          lower, higher = [first_number, second_number].sort
          expected[(lower << 10) | higher] = true
        end
      end
      actual = Ironmon.tracker_area_derived_fusion_material_pair_codes(
        metadata, recipe
      )
      missing = expected.keys - actual
      extra = actual - expected.keys
      assert(
        actual == expected.keys.sort,
        "grouped derived encounter pairs match ordered slot scanning for " +
          area["name"].to_s + " (missing #{missing.first(5).inspect}, " +
          "extra #{extra.first(5).inspect})"
      )
    end
  end

  def self.validate_derived_caught_fusion_obtainability(recipe, policy)
    configuration = Ironmon::Configuration.new(
      policy, :normal_only, :random_component
    )
    configured_recipe = recipe.merge("configuration" => configuration.to_h)
    validate_grouped_derived_encounter_pairs(configured_recipe)
    service = Ironmon::TrackerObtainabilityService.new(configured_recipe)
    initial = service.snapshot
    work = initial["fusion_closure_work"]
    packed_pool = work["packed_custom_fusion_pool"].to_s.unpack("m0")[0]
    pool_bits = packed_pool.each_byte.inject(0) do |sum, byte|
      sum + byte.to_s(2).count("1")
    end
    assert(
      !initial["complete"] && !initial["background_complete"] &&
        initial["total_pairs"] > 0 && initial["processed_pairs"] == 0 &&
        initial["obtainable_count"] > 0 &&
        initial["unresolved_source_count"] == 0 &&
        initial["unresolved_resource_count"] == 0 && work.is_a?(Hash) &&
        !work["direct_pair_offsets"].empty? &&
        work["direct_encounter_only"] == true &&
        work["reversible_fusion_ids"].is_a?(Array) &&
        packed_pool.bytesize == ((NB_POKEMON * NB_POKEMON) + 7) / 8 &&
        pool_bits == Ironmon.custom_fusion_pool_info[:size] &&
        work["source_catalog_fingerprint"] ==
          Ironmon.tracker_obtainability_source_catalog["fingerprint"],
      "#{policy} obtainability classifies sources, derived wild pairs, " +
        "and pinned-profile fusion-index membership"
    )
    mapper = Ironmon::PlayerFusionMapper.new(
      recipe["seed"], Ironmon.custom_fusion_pool_numbers, {}, {},
      Ironmon.base_stat_generator_for(
        recipe["seed"], recipe["base_stat_source_fingerprint"]
      ),
      recipe["player_fusion_generator_version"]
    )
    plans = service.instance_variable_get(:@plans)
    direct_fusions = nil
    missing_components = nil
    work["direct_pair_offsets"].each do |offset|
      first, second = material_pair_at_offset(
        service.instance_variable_get(:@material_ids), offset
      ).map { |identity| GameData::Species.get(identity).id_number }
      mapped = [mapper.species_number(first, second)]
      mapped << mapper.species_number(second, first) if first != second
      mapped.uniq.each do |number|
        components = mapper.canonical_material_ids(number).uniq.map { |id| GameData::Species.get(id) }
        missing = components.reject do |part|
          plans.key?(part.id) && !plans[part.id].empty?
        end
        next if missing.empty?
        direct_fusions = mapped.uniq.sort
        missing_components = missing
        break
      end
      break if direct_fusions
    end
    assert(
      direct_fusions && !missing_components.empty?,
      "#{policy} fixture contains a derived fusion with a new unfusion component"
    )
    legacy_result = closure_result(service, initial, direct_fusions)
    legacy_result.delete("direct_encounter_fusion_ids")
    legacy_error = begin
      service.apply_fusion_closure_result(legacy_result)
      nil
    rescue Ironmon::TrackerLookupError => error
      error
    end
    assert(
      legacy_error && legacy_error.code == "obtainability_incomplete" &&
        service.snapshot["phase"] == "player_fusions",
      "#{policy} legacy tracker result stops background retries without " +
        "mutating the pending closure"
    )
    first_job_id = work["job_id"]
    assert(
      !service.apply_fusion_closure_result(
        closure_result(service, initial, direct_fusions)
      ) && service.snapshot["phase"] ==
        "derived_caught_fusion_transformations",
      "#{policy} closure feeds derived catches back into game-owned transformations"
    )
    deadline = Ironmon.tracker_uptime_seconds + 30.0
    while service.snapshot["phase"] != "player_fusions"
      service.advance_for_milliseconds(250.0)
      raise "Tracker structure test failed: derived fusion expansion timed out" if
        Ironmon.tracker_uptime_seconds >= deadline
    end
    assert(
      missing_components.all? do |part|
        plans.key?(part.id) && !plans[part.id].empty?
      end,
      "#{policy} derived caught fusion makes its unfusion components obtainable"
    )
    final = service.snapshot
    final_work = final["fusion_closure_work"]
    assert(
      final_work["job_id"] != first_job_id &&
        final_work["direct_encounter_only"] == false,
      "#{policy} expanded material set receives one distinct full closure job"
    )
    assert(
      !work.key?("combat_incoming_proofs") && final_work["combat_incoming_proofs"].is_a?(Array),
      "only the full closure carries the incoming acquisitions"
    )
    assert(
      !work.key?("fusion_body_proofs") && final_work["fusion_body_proofs"].is_a?(Array),
      "only the full closure carries the available body transformations"
    )
    unchecked = closure_result(service, final, direct_fusions).reject { |key| key == "incoming_head_checked" }
    unchecked_error = begin
      service.apply_fusion_closure_result(unchecked)
      nil
    rescue Ironmon::TrackerLookupError => error
      error
    end
    assert(
      unchecked_error && unchecked_error.code == "obtainability_incomplete" && !service.complete?,
      "an earlier tracker cannot publish a singles roster without checking incoming heads"
    )
    old_body_result = closure_result(service, final, direct_fusions).reject { |key| key == "fusion_body_checked" }
    old_body_error = begin
      service.apply_fusion_closure_result(old_body_result)
      nil
    rescue Ironmon::TrackerLookupError => error
      error
    end
    assert(
      old_body_error && old_body_error.code == "obtainability_incomplete" && !service.complete?,
      "an earlier tracker cannot publish a roster without checking the retained transformation action"
    )
    assert(
      service.apply_fusion_closure_result(
        closure_result(service, final, direct_fusions)
      ) && service.complete?,
      "#{policy} obtainability completes after the expanded final closure"
    )
    return service
  end

  def self.validate_starter_selection_rules
    previous_selection = Ironmon.instance_variable_get(:@tracker_starter_selection)
    previous_connection = Ironmon.instance_variable_get(:@tracker_connection)
    previous_global = $PokemonGlobal
    $PokemonGlobal = PokemonGlobalMetadata.new
    connection = Object.new
    def connection.send_event(*args); end
    def connection.connected?; false; end
    Ironmon.instance_variable_set(:@tracker_connection, connection)
    species = Struct.new(:id, :name).new(:CYNDAQUIL, "Cyndaquil")
    candidate = Struct.new(:baseStats, :species_data, :form, :pif_sprite) do
      def species; species_data.id; end
    end
    selection = {
      :selection_id => "starter-test", :auto_select => false, :ceiling => 350,
      :pokemon => [309, 314, 500].map { |total| candidate.new({ :HP => total }, species, 0) },
      :sprites => [nil, nil, nil], :revealed => [false, false, false],
      :favorites => [false, true, false], :random_pick_index => 0, :accepting => true
    }
    validate_starter_random_pick(selection[:pokemon], connection)
    Ironmon.instance_variable_set(:@tracker_starter_selection, selection)
    run_id = Ironmon.ensure_tracker_run_id
    request = { "selection_id" => "starter-test", "index" => 0 }
    hidden = Ironmon.tracker_starter_selection_snapshot["choices"]
    assert(hidden.all? { |choice| choice.keys.sort == ["index", "revealed"] },
           "hidden starters expose no identity, BST, favorite or eligibility")
    assert(!Ironmon.request_tracker_starter(request, run_id)["accepted"],
           "hidden starters cannot be selected from the tracker")
    selection[:revealed] = [true, true, true]
    assert(Ironmon.tracker_starter_selectable?(0) && Ironmon.tracker_starter_selectable?(1),
           "manual selection permits every revealed starter below the ceiling")
    assert(!Ironmon.tracker_starter_allowed?(2), "the manual game path also rejects an over-ceiling starter")
    selection[:ceiling] = 600
    assert(Ironmon.tracker_starter_selectable?(2), "manual selection allows an unrelated eligible starter")
    selection[:auto_select] = true
    assert(!Ironmon.tracker_starter_allowed?(2), "automatic rules reject unrelated starters even below the ceiling")
    assert(Ironmon.tracker_starter_selectable?(0) && Ironmon.tracker_starter_selectable?(1),
           "automatic choice permits random pick and favorite")
    selection[:favorites][2] = true
    assert(Ironmon.tracker_starter_selectable?(2), "all qualifying favorites remain selectable")
    selection[:ceiling] = 350
    assert(!Ironmon.tracker_starter_selectable?(2), "favorites cannot bypass the ceiling")
    assert(!Ironmon.request_tracker_starter(request, "old-run")["accepted"], "stale run requests are rejected")
    assert(!Ironmon.request_tracker_starter(request.merge("selection_id" => "old-scene"), run_id)["accepted"],
           "a reopened scene rejects an old confirmation")
    [-1, 3, "0", nil].each do |index|
      assert(!Ironmon.request_tracker_starter(request.merge("index" => index), run_id)["accepted"],
             "malformed or out-of-range starter indices are rejected")
    end
    selection[:accepting] = false
    assert(!Ironmon.request_tracker_starter(request, run_id)["accepted"], "automatic animation and game confirmations block requests")
    selection[:accepting] = true
    assert(Ironmon.request_tracker_starter(request, run_id)["accepted"], "a current eligible request is accepted")
    assert(!Ironmon.request_tracker_starter(request, run_id)["accepted"], "duplicate selection requests cannot race")
    assert(Ironmon.take_tracker_starter_choice == 0 && Ironmon.take_tracker_starter_choice.nil?, "the game consumes a tracker choice only once")
    assert(!Ironmon.tracker_starter_selectable?(1), "consuming the request does not reopen selection")
    validate_starter_manual_scene(selection)
  ensure
    Ironmon.instance_variable_set(:@tracker_starter_selection, previous_selection)
    Ironmon.instance_variable_set(:@tracker_connection, previous_connection)
    $PokemonGlobal = previous_global
  end

  def self.validate_starter_random_pick(pokemon, connection)
    singleton = class << Ironmon; self; end
    original_active = Ironmon.method(:active?)
    original_sprites = Ironmon.method(:tracker_select_starter_sprites)
    original_sequence = Ironmon.instance_variable_get(:@tracker_starter_selection_sequence)
    singleton.send(:define_method, :active?) { true }
    singleton.send(:define_method, :tracker_select_starter_sprites) { |choices| Array.new(choices.length) }
    def connection.auto_select_starter?; return @test_auto_select; end
    def connection.maximum_starter_base_stat_total; return @test_ceiling; end
    def connection.favorite_species_ids; return []; end
    seed = (1..100).find do |value|
      $PokemonGlobal.ironmon_seed = value
      Ironmon.tracker_starter_random_pick(pokemon.length) == 2
    end
    assert(seed, "the regression seed picks the over-ceiling slot without filtering")
    [false, true].each do |auto_select|
      connection.instance_variable_set(:@test_auto_select, auto_select)
      [[nil, [2]], [314, [0, 1]], [309, [0]], [308, [nil]]].each do |ceiling, allowed|
        connection.instance_variable_set(:@test_ceiling, ceiling)
        Ironmon.begin_tracker_starter_selection(pokemon)
        snapshot = Ironmon.tracker_starter_selection_snapshot
        assert(snapshot && allowed.include?(snapshot["random_pick_index"]),
               "Random Pick respects the inclusive ceiling in mode #{auto_select} with ceiling #{ceiling.inspect}")
        pick = snapshot["random_pick_index"]
        Ironmon.begin_tracker_starter_selection(pokemon)
        assert(Ironmon.tracker_starter_random_pick_index == pick, "reopening the bag preserves the deterministic eligible pick")
        if !auto_select
          assert(snapshot["choices"].all? { |choice| choice.keys.sort == ["index", "revealed"] },
                 "filtering the manual random pick does not reveal starter identities")
        end
      end
    end
  ensure
    singleton.send(:define_method, :active?, original_active) if original_active
    singleton.send(:define_method, :tracker_select_starter_sprites, original_sprites) if original_sprites
    Ironmon.instance_variable_set(:@tracker_starter_selection_sequence, original_sequence)
  end

  def self.validate_starter_manual_scene(selection)
    input_singleton = class << Input; self; end
    graphics_singleton = class << Graphics; self; end
    original_trigger = Input.method(:trigger?)
    original_input_update = Input.method(:update)
    original_trigger = original_trigger.super_method while
      original_trigger && original_trigger.owner != input_singleton
    original_input_update = original_input_update.super_method while
      original_input_update && original_input_update.owner != input_singleton
    assert(original_trigger && original_input_update,
           "scripted starter input preserves the native singleton implementations")
    original_graphics_update = Graphics.method(:update)
    frame = 0
    keys = [Input::RIGHT, Input::USE, Input::LEFT, Input::USE]
    input_singleton.send(:define_method, :trigger?) { |key| keys[frame] == key }
    input_singleton.send(:define_method, :update) do
      frame += 1
      raise "Starter selection did not complete its scripted input" if frame > 5
    end
    graphics_singleton.send(:define_method, :update) {}
    selection[:auto_select] = false
    selection[:revealed] = [false, false, false]
    selection[:accepting] = false
    scene = StartersSelectionScene.allocate
    scene.instance_variable_set(:@starter_pokemon, selection[:pokemon])
    loader = Object.new
    def loader.registerSpriteSubstitution(sprite); end
    scene.instance_variable_set(:@spritesLoader, loader)
    def scene.initializeGraphics; end
    def scene.disposeGraphics; @test_disposed = true; end
    def scene.updateStarterSelectionGraphics
      @pif_sprite = :starter_test_sprite
      Ironmon.reveal_tracker_starter(@index)
    end
    def scene.pbSet(variable, value); @test_chosen_index = value; end
    def scene.pbMessage(message)
      @test_blocked = true
      raise "Tracker input remained active during the warning" if Ironmon.tracker_starter_selectable?(1)
    end
    def scene.pbConfirmMessage(message)
      raise "Tracker input remained active during confirmation" if Ironmon.tracker_starter_selectable?(1)
      return true
    end
    chosen = scene.ironmon_tracker_manual_select_starter
    assert(scene.instance_variable_get(:@test_blocked), "the game refuses the over-ceiling starter before confirmation")
    assert(chosen.equal?(selection[:pokemon][1]), "manual input can then select an eligible starter")
    assert(scene.instance_variable_get(:@test_chosen_index) == 1 && scene.instance_variable_get(:@test_disposed),
           "manual completion records the selected slot and disposes its presentation")
    assert(chosen.pif_sprite == :starter_test_sprite, "the selected candidate keeps its displayed sprite")
    selection[:accepting] = true
    request = { "selection_id" => selection[:selection_id], "index" => 1 }
    assert(Ironmon.request_tracker_starter(request, Ironmon.ensure_tracker_run_id)["accepted"], "a revealed tracker choice can be queued")
    assert(scene.ironmon_tracker_manual_select_starter.equal?(chosen), "the game consumes the queued tracker choice through the same completion path")
  ensure
    input_singleton.send(:define_method, :trigger?, original_trigger) if original_trigger
    input_singleton.send(:define_method, :update, original_input_update) if original_input_update
    graphics_singleton.send(:define_method, :update, original_graphics_update) if original_graphics_update
  end

  def self.validate_sprite_components
    Ironmon.ensure_tracker_sprite_cache_folder
    original_cache_folder = Ironmon::TRACKER_SPRITE_CACHE_FOLDER
    fixture_folder = "Data/ironmon-component-test-#{Process.pid}"
    assert(!Dir.exist?(fixture_folder), "component fixtures own a fresh cache directory")
    fixture = "#{fixture_folder}/fusion.png"
    metadata = "#{fixture_folder}/components-" +
      Digest::SHA256.hexdigest(fixture.tr("A-Z", "a-z")) + ".json"
    previous_contexts = Ironmon.instance_variable_get(:@tracker_sprite_component_contexts)
    component_paths = []
    begin
      Ironmon.send(:remove_const, :TRACKER_SPRITE_CACHE_FOLDER)
      Ironmon.const_set(:TRACKER_SPRITE_CACHE_FOLDER, fixture_folder)
      Ironmon.instance_variable_set(:@tracker_sprite_component_contexts, {})
      Ironmon.ensure_tracker_sprite_cache_folder
      bitmap = Bitmap.new(2, 2)
      bitmap.set_pixel(1, 1, Color.new(30, 60, 90, 255))
      bitmap.save_to_png(fixture)
      [94, 6].each do |number|
        component_paths << Ironmon.tracker_materialized_sprite_path(
          PIFSprite.new(:BASE, number, nil, "")
        )
        bitmap.save_to_png(component_paths.last)
      end
      sprite = PIFSprite.new(:CUSTOM, 94, 6, "")
      sprite.local_path = fixture
      assert(
        Ironmon.tracker_resolved_sprite_path(sprite) == fixture,
        "component export retains the exact displayed local sprite"
      )
      assert(File.file?(metadata), "component export creates offline presentation metadata")
      document = Ironmon.generation_profile_stringify_keys(JSON.parse(File.binread(metadata)))
      assert(
        document["schema_version"] == 1 && document["sprite_path"] == fixture &&
          document["head"]["name"] == GameData::Species.get(94).name &&
          document["body"]["name"] == GameData::Species.get(6).name,
        "component names follow actual visual PIF IDs rather than recipe material IDs"
      )
      ["head", "body"].each do |part|
        assert(
          Ironmon.tracker_cached_sprite_usable?(document[part]["sprite_path"]),
          "component export provides an enlargeable #{part} base sprite"
        )
      end
      initial_time = File.mtime(metadata)
      Ironmon.tracker_store_sprite_components(sprite, fixture)
      assert(File.mtime(metadata) == initial_time, "unchanged exports reuse the presentation cache")
      Ironmon.instance_variable_set(:@tracker_sprite_component_contexts, {})
      File.binwrite(metadata, "stale")
      Ironmon.tracker_store_sprite_components(sprite, fixture)
      assert(
        Ironmon.generation_profile_stringify_keys(JSON.parse(File.binread(metadata))) == document,
        "a fresh export replaces stale metadata atomically on Windows"
      )
      assert(
        !Dir.glob(metadata + ".*.tmp").any?,
        "component exports leave no temporary sidecar files"
      )
    ensure
      Ironmon.send(:remove_const, :TRACKER_SPRITE_CACHE_FOLDER)
      Ironmon.const_set(:TRACKER_SPRITE_CACHE_FOLDER, original_cache_folder)
      Ironmon.instance_variable_set(:@tracker_sprite_component_contexts, previous_contexts)
      bitmap.dispose if bitmap && !bitmap.disposed?
      File.delete(fixture) if File.file?(fixture)
      File.delete(metadata) if File.file?(metadata)
      component_paths.each { |path| File.delete(path) if File.file?(path) }
      Dir.rmdir(fixture_folder) if
        Dir.exist?(fixture_folder) && Dir.children(fixture_folder).empty?
    end
  end

  def self.run
    validate_starter_selection_rules
    transport_update = Ironmon::TrackerConnection.instance_method(:update)
    assert_source(
      transport_update,
      "033_Startup_Transport.rb",
      "startup loading transport quarantine"
    )
    assert_source(
      transport_update.super_method,
      "030_Collection_12_Transport.rb",
      "durable collection transport integration"
    )
    assert_source(
      transport_update.super_method.super_method,
      "018_Tracker_Connection.rb",
      "tracker transport"
    )
    assert_source(
      Ironmon::TrackerConnection.instance_method(:handle_request),
      "018_Tracker_Connection_Requests.rb",
      "tracker request routing"
    )
    assert_source(
      Ironmon.method(:tracker_information_diagnostic_capabilities),
      "018_Tracker_Connection_Requests.rb",
      "tracker diagnostic information policy"
    )
    assert(
      Ironmon.tracker_information_diagnostic_capability("abilities") ==
        "pokemon.abilities",
      "tracker diagnostic information policy maps ability inspection"
    )
    assert(
      Ironmon.tracker_information_diagnostic_capabilities("evolutions") ==
        ["evolution.results", "evolution.candidates"],
      "tracker diagnostic information policy maps evolution inspection"
    )
    assert(
      Ironmon::TrackerConnection.private_instance_methods.include?(
        :handle_request
      ),
      "tracker request routing remains private"
    )
    transport_server = TCPServer.new(Ironmon::TRACKER_HOST, 0)
    transport_client = TCPSocket.new(
      Ironmon::TRACKER_HOST, transport_server.addr[1]
    )
    transport_peer = transport_server.accept
    begin
      transport_connection = Ironmon::TrackerConnection.new
      transport_connection.instance_variable_set(:@socket, transport_client)
      transport_output = "x" * (Ironmon::TRACKER_OUTPUT_WRITE_BYTES + 1)
      transport_connection.instance_variable_set(
        :@output_buffer, transport_output
      )
      offered_output_bytes = nil
      transport_client.define_singleton_method(:write_nonblock) do |output, exception: true|
        offered_output_bytes = output.bytesize
        :wait_writable
      end
      transport_connection.send(:flush_output)
      assert(
        offered_output_bytes == Ironmon::TRACKER_OUTPUT_WRITE_BYTES &&
          transport_connection.instance_variable_get(:@output_buffer) ==
            transport_output,
        "tracker transport never blocks the game thread on a full socket"
      )
      transport_client.define_singleton_method(:write_nonblock) do |output, exception: true|
        output.bytesize / 2
      end
      transport_connection.send(:flush_output)
      assert(
        transport_connection.instance_variable_get(:@output_buffer).bytesize ==
          transport_output.bytesize - Ironmon::TRACKER_OUTPUT_WRITE_BYTES / 2,
        "tracker transport preserves output after a partial nonblocking write"
      )
    ensure
      transport_client.close
      transport_peer.close
      transport_server.close
    end
    assert_source(
      Ironmon.method(:start_tracker_run),
      "018_Tracker_Lifecycle.rb",
      "tracker lifecycle"
    )
    assert_source(
      Ironmon.method(:tracker_current_state),
      "018_Tracker_Snapshots.rb",
      "tracker snapshots"
    )
    assert_source(
      Ironmon.method(:tracker_active_fusion_assignment_recipe),
      "018_Tracker_Snapshots.rb",
      "tracker early fusion evolution recipe"
    )
    assert_source(
      Ironmon.method(:begin_tracker_battle_command),
      "018_Tracker_User_Commands.rb",
      "tracker user commands"
    )
    assert_source(
      Ironmon.method(:tracker_resolved_sprite_path),
      "023_Sprite_Performance_Fixes.rb",
      "tracker sprite materialization"
    )
    validate_sprite_components
    blank_tracker_bitmap = AnimatedBitmap.from_bitmap(Bitmap.new(2, 2))
    begin
      assert(
        !Ironmon.tracker_sprite_bitmap_visible?(blank_tracker_bitmap),
        "tracker sprite validation rejects fully transparent images"
      )
      blank_tracker_bitmap.bitmap.set_pixel(1, 1, Color.new(1, 2, 3, 255))
      assert(
        Ironmon.tracker_sprite_bitmap_visible?(blank_tracker_bitmap),
        "tracker sprite validation accepts images with visible pixels"
      )
    ensure
      blank_tracker_bitmap.dispose
    end
    blank_base_extractor = Object.new
    blank_base_extractor.instance_variable_set(:@variants, [])
    def blank_base_extractor.load_sprite(pif_sprite)
      @variants << pif_sprite.alt_letter
      bitmap = Bitmap.new(2, 2)
      bitmap.set_pixel(1, 1, Color.new(1, 2, 3, 255)) if
        pif_sprite.alt_letter.to_s.empty?
      return AnimatedBitmap.from_bitmap(bitmap)
    end
    def blank_base_extractor.variants
      return @variants
    end
    blank_base_loader = Object.new
    blank_base_loader.instance_variable_set(:@extractor, blank_base_extractor)
    def blank_base_loader.get_sprite_extractor_instance(_type)
      return @extractor
    end
    base_fallback_sprite = Ironmon.load_tracker_sprite_bitmap(
      blank_base_loader, PIFSprite.new(:BASE, 303, nil, "s")
    )
    begin
      assert(
        Ironmon.tracker_sprite_bitmap_visible?(base_fallback_sprite) &&
          blank_base_extractor.variants == ["s", ""],
        "tracker sprites replace a blank base variant with its main sprite"
      )
    ensure
      base_fallback_sprite.dispose if base_fallback_sprite
    end
    original_live_game_temp = $game_temp
    original_live_pokemon_temp = $PokemonTemp
    begin
      $game_temp = Game_Temp.new
      $PokemonTemp = PokemonTemp.new
      live_pokemon = Pokemon.new(:B1H2, 5)
      live_pokemon.pif_sprite = nil
      first_live_sprite = Ironmon.tracker_live_pif_sprite(live_pokemon)
      second_live_sprite = Ironmon.tracker_live_pif_sprite(live_pokemon)
      assert(
        first_live_sprite && first_live_sprite.equal?(second_live_sprite) &&
          live_pokemon.pif_sprite.equal?(first_live_sprite),
        "tracker snapshots retain one sprite variant after a live fusion"
      )
      stale_live_sprite = PIFSprite.new(:BASE, 1, nil, "")
      live_pokemon.pif_sprite = stale_live_sprite
      repaired_live_sprite = Ironmon.tracker_live_pif_sprite(live_pokemon)
      assert(
        !repaired_live_sprite.equal?(stale_live_sprite) &&
          repaired_live_sprite.species == live_pokemon.species_data.species &&
          live_pokemon.pif_sprite.equal?(repaired_live_sprite),
        "tracker snapshots replace a sprite left stale by a species change"
      )
    ensure
      $game_temp = original_live_game_temp
      $PokemonTemp = original_live_pokemon_temp
    end
    assert_source(
      Ironmon.method(:with_tracker_starter_sprite),
      "023_Tracker_Starter_Selection.rb",
      "stable tracker starter sprite selection"
    )
    starter_sprite = PIFSprite.new(:CUSTOM, 1, 2, "a")
    starter_sprite_key = [1, 2]
    original_pokemon_system = $PokemonSystem
    $PokemonSystem = PokemonSystem.new if !$PokemonSystem
    $PokemonSystem.alt_sprite_substitutions ||= {}
    substitutions = $PokemonSystem.alt_sprite_substitutions
    previous_selection_present = Ironmon.instance_variable_defined?(
      :@tracker_starter_selection
    )
    previous_selection = Ironmon.instance_variable_get(
      :@tracker_starter_selection
    )
    previous_substitution_present = substitutions.key?(starter_sprite_key)
    previous_substitution = substitutions[starter_sprite_key]
    begin
      Ironmon.instance_variable_set(
        :@tracker_starter_selection,
        { :sprites => [starter_sprite] }
      )
      yielded_sprite = Ironmon.with_tracker_starter_sprite(0) do
        substitutions[starter_sprite_key]
      end
      assert(
        yielded_sprite.equal?(starter_sprite),
        "starter graphics reuse the tracker-selected sprite variant"
      )
      assert(
        substitutions.key?(starter_sprite_key) ==
          previous_substitution_present &&
          substitutions[starter_sprite_key].equal?(previous_substitution),
        "temporary starter sprite substitution restores prior game state"
      )
    ensure
      if previous_selection_present
        Ironmon.instance_variable_set(
          :@tracker_starter_selection, previous_selection
        )
      else
        Ironmon.remove_instance_variable(:@tracker_starter_selection) if
          Ironmon.instance_variable_defined?(:@tracker_starter_selection)
      end
      if previous_substitution_present
        substitutions[starter_sprite_key] = previous_substitution
      else
        substitutions.delete(starter_sprite_key)
      end
      $PokemonSystem = original_pokemon_system
    end
    manual_sprite = PIFSprite.new(:AUTOGEN, 1, 1, "")
    manual_sprite.local_path = Settings::DEFAULT_SPRITE_PATH
    manual_sprite_path = Ironmon.tracker_resolved_sprite_path(manual_sprite)
    assert(
      manual_sprite_path && File.file?(manual_sprite_path),
      "tracker sprites preserve an existing game-local individual image"
    )
    materialized_sprite = PIFSprite.new(:AUTOGEN, 1, 2, "")
    materialized_sprite.local_path =
      "Graphics/CustomBattlers/local_sprites/indexed/missing.png"
    test_sprite_cache_path = Ironmon.tracker_materialized_sprite_path(
      materialized_sprite
    )
    File.delete(test_sprite_cache_path) if File.file?(test_sprite_cache_path)
    begin
      Ironmon.ensure_tracker_sprite_cache_folder
      blank_cache_bitmap = Bitmap.new(2, 2)
      blank_cache_bitmap.save_to_png(test_sprite_cache_path)
      blank_cache_bitmap.dispose
      assert(
        !Ironmon.tracker_cached_sprite_usable?(test_sprite_cache_path),
        "tracker sprite validation rejects a transparent cached image"
      )
      materialized_sprite_path = Ironmon.tracker_resolved_sprite_path(
        materialized_sprite
      )
      assert(
        materialized_sprite_path == test_sprite_cache_path &&
          File.file?(materialized_sprite_path) &&
          Ironmon.tracker_cached_sprite_usable?(materialized_sprite_path),
        "tracker sprites replace a transparent cache through the game loader"
      )
    ensure
      File.delete(test_sprite_cache_path) if File.file?(test_sprite_cache_path)
      cache_folder = Ironmon::TRACKER_SPRITE_CACHE_FOLDER
      Dir.rmdir(cache_folder) if
        Dir.exist?(cache_folder) && Dir.children(cache_folder).empty?
    end
    assert_source(
      IronmonTrackerBattleHooks.instance_method(:pbStartBattle),
      "018_Tracker_Z_Runtime_Integration.rb",
      "tracker engine integration"
    )
    assert_source(
      IronmonTrackerBattleSceneItemHooks.instance_method(:pbChooseTarget),
      "018_Tracker_Z_Runtime_Integration.rb",
      "tracker battle target integration"
    )
    previous_battle_id = Ironmon.instance_variable_get(:@tracker_battle_id)
    previous_target = Ironmon.instance_variable_get(
      :@tracker_selected_target_position
    )
    previous_target_active = Ironmon.instance_variable_get(
      :@tracker_player_target_selection_active
    )
    begin
      Ironmon.instance_variable_set(:@tracker_battle_id, nil)
      Ironmon.begin_tracker_player_target_selection
      Ironmon.tracker_player_target_changed(3)
      assert(
        Ironmon.instance_variable_get(:@tracker_selected_target_position) == 3,
        "tracker target selection follows an opposing battler position"
      )
      Ironmon.tracker_player_target_changed(2)
      assert(
        Ironmon.instance_variable_get(:@tracker_selected_target_position).nil?,
        "tracker target selection ignores the player's side"
      )
      Ironmon.end_tracker_player_target_selection
      assert(
        !Ironmon.instance_variable_get(:@tracker_player_target_selection_active),
        "tracker target selection clears after the native menu closes"
      )
    ensure
      Ironmon.instance_variable_set(:@tracker_battle_id, previous_battle_id)
      Ironmon.instance_variable_set(
        :@tracker_selected_target_position, previous_target
      )
      Ironmon.instance_variable_set(
        :@tracker_player_target_selection_active, previous_target_active
      )
    end
    assert_source(
      Ironmon.method(:tracker_area_catalog),
      "010_Tracker_Area_Lookup.rb",
      "tracker area catalog"
    )
    source_catalog = Ironmon.tracker_obtainability_source_catalog
    assert(
      source_catalog["schema_version"] == 1 &&
        !source_catalog["fingerprint"].to_s.empty? &&
        !source_catalog["sources"].empty? &&
        !source_catalog["resources"].empty?,
      "the generated semantic obtainability source catalog is loadable"
    )
    assert_source(
      Ironmon.method(:tracker_area_lookup_summary),
      "010_Tracker_Area_Lookup_1_Requests.rb",
      "tracker area requests"
    )
    assert_source(
      Ironmon.method(:tracker_area_encounter_entries),
      "010_Tracker_Area_Lookup_2_Encounters.rb",
      "tracker area encounters"
    )
    assert_source(
      Ironmon.method(:tracker_area_trainer_entries),
      "010_Tracker_Area_Lookup_3_Trainers.rb",
      "tracker area trainers"
    )
    assert_source(
      Ironmon.method(:tracker_area_item_entries),
      "010_Tracker_Area_Lookup_4_Items.rb",
      "tracker area items"
    )
    assert_source(
      Ironmon.method(:complete_tracker_run),
      "019_Tracker_Post_Run.rb",
      "completed-run recipes"
    )
    assert_source(
      Ironmon.method(:tracker_validate_completed_recipe),
      "019_Tracker_Post_Run_1_Requests.rb",
      "completed-run request validation"
    )
    assert_source(
      Ironmon.method(:tracker_lookup_move_access),
      "019_Tracker_Post_Run_2_Pokemon_Lookup.rb",
      "completed-run Pokemon reconstruction"
    )
    assert_source(
      Ironmon.method(:tracker_evolution_candidates_for),
      "019_Tracker_Post_Run_3_Evolution_Lookup.rb",
      "completed-run evolution reconstruction"
    )
    assert_source(
      Ironmon.method(:tracker_fusion_evolution_targets_for_assignments),
      "019_Tracker_Post_Run_3_Evolution_Lookup.rb",
      "native fusion evolution target formatting"
    )
    assert_source(
      Ironmon.method(:tracker_fusion_evolution_candidates_for_assignments),
      "019_Tracker_Post_Run_3_Evolution_Lookup.rb",
      "native fusion evolution candidate formatting"
    )
    assert_source(
      Ironmon.method(:tracker_lookup_evolution_predecessor_page),
      "019_Tracker_Post_Run_3_Evolution_Lookup.rb",
      "paged completed-run evolution predecessors"
    )
    assert_source(
      Ironmon.method(:tracker_lookup_wild_occurrences),
      "019_Tracker_Post_Run_4_Occurrence_Lookup.rb",
      "completed-run occurrence lookup"
    )
    assert_source(
      Ironmon.method(:tracker_obtainability),
      "019_Tracker_Post_Run_5_Obtainability.rb",
      "incremental completed-run obtainability"
    )
    assert(
      Ironmon::TrackerObtainabilityService::BACKGROUND_MILLISECONDS == 6.0 &&
        Ironmon::TrackerObtainabilityService::FOREGROUND_MILLISECONDS >
          Ironmon::TrackerObtainabilityService::BACKGROUND_MILLISECONDS,
      "obtainability preserves its background frame budget and faster foreground mode"
    )
    bounded_material_pairs = Ironmon::TrackerObtainabilityService.allocate
    plans = {}
    1.upto([NB_POKEMON, 250].min) do |species_number|
      identity = GameData::Species.get(species_number).id
      plans[identity] = [{
        :items => {}, :constraints => {}, :source_uses => {},
        :path_length => 0
      }]
    end
    bounded_material_pairs.instance_variable_set(:@phase, :transformation_evolutions)
    bounded_material_pairs.instance_variable_set(:@plans, plans)
    bounded_material_pairs.instance_variable_set(:@incoming_normal_plans, plans)
    bounded_material_pairs.instance_variable_set(:@fusion_body_plans, plans)
    bounded_material_pairs.instance_variable_set(:@normal_evolution_queue, [])
    bounded_material_pairs.instance_variable_set(:@normal_evolution_work, nil)
    bounded_material_pairs.instance_variable_set(:@queued_normal_evolutions, {})
    bounded_material_pairs.instance_variable_set(:@material_pairs_prepared, false)
    bounded_material_pairs.instance_variable_set(:@direct_fusion_material_pairs, {})
    bounded_material_pairs.instance_variable_set(:@resource_supply, Hash.new(0))
    bounded_material_pairs.instance_variable_set(:@work_fiber, nil)
    bounded_material_pairs.instance_variable_set(:@work_deadline, nil)
    bounded_material_pairs.advance_for_milliseconds(0.1)
    assert(
      bounded_material_pairs.instance_variable_get(:@work_fiber).alive? &&
        !bounded_material_pairs.instance_variable_get(:@material_pairs_prepared),
      "the late material-pair scan yields before exceeding its frame slice"
    )
    assert_source(
      Ironmon.method(:update_tracker_obtainability),
      "019_Tracker_Post_Run_5_Obtainability.rb",
      "obtainability cooperative scheduler"
    )
    assert_source(
      Ironmon.method(:tracker_obtainability_runtime_ready?),
      "019_Tracker_Post_Run_5_Obtainability.rb",
      "obtainability startup gate"
    )
    original_game_player = $game_player
    moving_player = Object.new
    def moving_player.moving?
      return true
    end
    begin
      $game_player = moving_player
      assert(
        !Ironmon.player_fusion_preparation_safe?,
        "global fusion preparation yields every frame in which the player is moving"
      )
    ensure
      $game_player = original_game_player
    end
    map_update = Scene_Map.instance_method(:update)
    assert_source(
      map_update,
      "027_Tracker_Controls.rb",
      "map updates establish the field control context"
    )
    assert_source(
      map_update.super_method,
      "006_Scene_Hooks.rb",
      "map updates own the obtainability startup-ready signal"
    )
    ready_scene = Object.new
    Ironmon.mark_tracker_obtainability_map_ready(ready_scene)
    assert(
      Ironmon.instance_variable_get(
        :@tracker_obtainability_ready_scene
      ).equal?(ready_scene),
      "obtainability can be armed only for the map scene that finished updating"
    )
    Ironmon.pause_tracker_obtainability_for_map
    assert(
      Ironmon.instance_variable_get(
        :@tracker_obtainability_ready_scene
      ).nil?,
      "spriteset creation pauses obtainability until the new map has updated"
    )
    original_obtainability_services = Ironmon.instance_variable_get(
      :@tracker_obtainability_services
    )
    blocked_foreground_service = Object.new
    blocked_foreground_service.instance_variable_set(:@advance_calls, 0)
    def blocked_foreground_service.foreground_requested?
      return true
    end
    def blocked_foreground_service.foreground_deadline
      return 1.0
    end
    def blocked_foreground_service.advance_for_milliseconds(_milliseconds)
      @advance_calls += 1
    end
    Ironmon.instance_variable_set(
      :@tracker_obtainability_services,
      { "blocked-startup" => blocked_foreground_service }
    )
    Ironmon.update_tracker_obtainability
    assert(
      blocked_foreground_service.instance_variable_get(:@advance_calls) == 0,
      "foreground obtainability cannot consume startup frames before map readiness"
    )
    Ironmon.instance_variable_set(
      :@tracker_obtainability_services, original_obtainability_services
    )
    acquisition_adapters =
      Ironmon::TrackerObtainabilityService::SCRIPTED_ACQUISITION_METHODS +
      Ironmon::TrackerObtainabilityService::DEFERRED_ACQUISITION_METHODS
    assert(
      acquisition_adapters.uniq.length == acquisition_adapters.length,
      "obtainability acquisition adapters have unique ownership"
    )
    obtainability = Ironmon::TrackerObtainabilityService.allocate
    assert(
      obtainability.send(
        :decode_tracker_executable_edges, "AYEBqgE="
      ) == [1, 130, 300],
      "obtainability decodes the tracker's compact delta-varint edge index"
    )
    obtainability.instance_variable_set(
      :@plans, Hash.new { |hash, key| hash[key] = [] }
    )
    obtainability.instance_variable_set(:@fusion_body_plans, {})
    obtainability.instance_variable_set(:@fusion_evolution_queue, [])
    obtainability.instance_variable_set(:@queued_fusion_evolutions, {})
    expensive_plan = {
      :items => { :MOONSTONE => 2 },
      :constraints => { :starter => 0 },
      :source_uses => { "starter:0" => 1 },
      :reason => "expensive",
      :path => ["expensive"]
    }
    cheap_plan = {
      :items => { :MOONSTONE => 1 },
      :constraints => { :starter => 0 },
      :source_uses => { "starter:0" => 1 },
      :reason => "cheap",
      :path => ["cheap"]
    }
    assert(
      obtainability.send(:add_plan, :BULBASAUR, expensive_plan),
      "obtainability accepts an initial witness plan"
    )
    assert(
      obtainability.send(:add_plan, :BULBASAUR, cheap_plan),
      "obtainability accepts a resource-cheaper witness plan"
    )
    assert(
      obtainability.instance_variable_get(:@plans)[:BULBASAUR] == [cheap_plan],
      "obtainability removes resource-dominated witness plans"
    )
    assert(
      !obtainability.send(
        :compatible_constraints?, { :starter => 0 }, { :starter => 1 }
      ),
      "obtainability cannot combine mutually exclusive starter choices"
    )
    obtainability.instance_variable_set(:@resource_supply, { :MOONSTONE => 1 })
    assert(
      obtainability.send(
        :within_supply?,
        obtainability.send(
          :merge_counts, { :MOONSTONE => 1 }, { :MOONSTONE => 1 }
        )
      ) == false,
      "obtainability enforces cumulative evolution-item quantities"
    )
    original_game_temp = $game_temp
    $game_temp = Game_Temp.new
    Game.load_sprites_list_caches
    Ironmon.reset_custom_fusion_pool_cache
    evolution_metadata = Ironmon.evolution_metadata_values
    obtainability_recipe = {
      "run_id" => "runtime-obtainability",
      "seed" => 1_187_411_801,
      "configuration" => Ironmon::Configuration.new.to_h,
      "data_mode" => "classic",
      "species_generator_version" => Ironmon::SpeciesGenerator::SCHEMA_VERSION,
      "base_stat_source_fingerprint" => Ironmon.base_stat_source_fingerprint,
      "player_fusion_generator_version" =>
        Ironmon::PlayerFusionMapper::SCHEMA_VERSION,
      "evolution_generator_version" =>
        evolution_metadata[:ironmon_evolution_generator_version],
      "evolution_rules_version" =>
        evolution_metadata[:ironmon_evolution_rules_version],
      "evolution_source_fingerprint" =>
        evolution_metadata[:ironmon_evolution_source_fingerprint],
      "evolution_taxonomy_fingerprint" =>
        evolution_metadata[:ironmon_evolution_taxonomy_fingerprint],
      "evolution_method_fingerprint" =>
        evolution_metadata[:ironmon_evolution_method_fingerprint],
      "evolution_target_fingerprint" =>
        evolution_metadata[:ironmon_evolution_target_fingerprint],
      "evolution_base_stat_generator_version" =>
        evolution_metadata[:ironmon_evolution_base_stat_generator_version],
      "evolution_base_stat_source_fingerprint" =>
        evolution_metadata[:ironmon_evolution_base_stat_source_fingerprint],
      "fusion_evolution_generator_version" =>
        evolution_metadata[:ironmon_evolution_fusion_generator_version],
      "fusion_evolution_rules_version" =>
        evolution_metadata[:ironmon_evolution_fusion_rules_version],
      "fusion_evolution_target_pool_version" =>
        evolution_metadata[:ironmon_evolution_fusion_target_pool_version],
      "fusion_evolution_target_pool_size" =>
        evolution_metadata[:ironmon_evolution_fusion_target_pool_size],
      "fusion_evolution_target_pool_fingerprint" =>
        evolution_metadata[:ironmon_evolution_fusion_target_pool_fingerprint],
      "item_generator" => {
        "rules_version" => Ironmon::ItemSlotGenerator::POOL_RULES_VERSION
      },
      "item_mappings" => {},
      "tm_mappings" => {}
    }
    deferred_obtainability = Ironmon::TrackerObtainabilityService.new(
      obtainability_recipe, true
    )
    validate_resumable_obtainability_sources(obtainability_recipe)
    validate_resumable_tracker_results(obtainability_recipe)
    validate_resumable_predecessor_index
    assert(
      deferred_obtainability.instance_variable_get(:@configuration).nil? &&
        deferred_obtainability.snapshot["phase"] == "prepare_generators",
      "startup requests defer obtainability configuration and generator setup"
    )
    deferred_obtainability.instance_variable_set(:@phase, :authored_sources)
    background_terminal_snapshot = deferred_obtainability.snapshot
    assert(
      background_terminal_snapshot["background_complete"] == false &&
        background_terminal_snapshot["complete"] == false,
      "authored source adapters remain inside bounded background calculation"
    )
    failed_obtainability = Ironmon::TrackerObtainabilityService.new(
      obtainability_recipe, true
    )
    failed_obtainability.instance_variable_set(:@phase, :failed)
    failed_obtainability.instance_variable_set(
      :@failure_message, "Deliberate obtainability adapter failure."
    )
    failure = begin
      failed_obtainability.snapshot
      nil
    rescue Ironmon::TrackerLookupError => error
      error
    end
    assert(
      failure && failure.code == "obtainability_incomplete",
      "an unclassified acquisition adapter fails explicitly instead of " +
        "leaving Pokemon permanently calculating"
    )
    first_archive_recipe = obtainability_recipe.merge(
      "run_id" => "tracker-structure-archive-a"
    )
    second_archive_recipe = obtainability_recipe.merge(
      "run_id" => "tracker-structure-archive-b"
    )
    first_archive_service =
      Ironmon.tracker_obtainability_service(first_archive_recipe)
    second_archive_service =
      Ironmon.tracker_obtainability_service(second_archive_recipe)
    assert(
      !first_archive_service.equal?(second_archive_service) &&
        Ironmon.tracker_obtainability_services[first_archive_recipe["run_id"]]
          .equal?(first_archive_service) &&
        Ironmon.tracker_obtainability_services[second_archive_recipe["run_id"]]
          .equal?(second_archive_service),
      "archived obtainability services are isolated by completed-run identity"
    )
    Ironmon.tracker_obtainability_services.delete(first_archive_recipe["run_id"])
    Ironmon.tracker_obtainability_services.delete(second_archive_recipe["run_id"])
    validate_derived_caught_fusion_obtainability(
      obtainability_recipe, :normal_only
    )
    integrated_obtainability = validate_derived_caught_fusion_obtainability(
      obtainability_recipe, :mixed
    )
    lazy_evolution_entry = integrated_obtainability.instance_variable_get(
      :@plans
    ).find do |_identity, plans|
      plans.any? do |plan|
        witness = plan[:bulk_witness]
        witness && witness[0] == :evolution
      end
    end
    lazy_evolution_plan = lazy_evolution_entry[1].find do |plan|
      witness = plan[:bulk_witness]
      witness && witness[0] == :evolution
    end if lazy_evolution_entry
    lazy_evolution_path = integrated_obtainability.send(
      :materialize_plan_path, lazy_evolution_plan
    ) if lazy_evolution_plan
    assert(
      lazy_evolution_path &&
        lazy_evolution_path.any? { |step| step.start_with?("Evolve into ") },
      "deferred evolution witnesses materialize a readable proof path on demand"
    )
    fusion_literal = integrated_obtainability.send(
      :literal_species, "fusionOf(:MAGCARGO,:GRAVELER)"
    )
    assert(
      fusion_literal == GameData::Species.get(
        fusionOf(:MAGCARGO, :GRAVELER)
      ).id,
      "authored fusionOf acquisition expressions preserve their Head/Body " +
        "orientation"
    )
    fossil_page = load_data("Data/Map048.rxdata").events[87].pages[1]
    fossil_scripts = integrated_obtainability.send(
      :script_chunks, fossil_page.list
    ).map { |_index, script| script }
    assert(
      fossil_scripts.any? { |script| script.include?("pbAddToParty") } &&
        fossil_scripts.any? { |script| script.include?("pbAddPokemon") },
      "authored acquisition calls embedded in event conditions are parsed"
    )
    passive_target = Ironmon.custom_fusion_pool.find do |identity|
      plans = integrated_obtainability.instance_variable_get(:@plans)
      !plans.key?(identity) || plans[identity].empty?
    end
    passive_snapshot = integrated_obtainability.passive_target_snapshot(
      passive_target
    )
    assert(
      passive_snapshot["status"] == "unobtainable" &&
        integrated_obtainability.snapshot["phase"] == "complete" &&
        integrated_obtainability.snapshot["background_complete"],
      "completed run-wide closure answers a passive Pokemon-card status " +
        "without queuing target-specific work"
    )
    obtainability_services = Ironmon.tracker_obtainability_services
    previous_integrated_service = obtainability_services[
      obtainability_recipe["run_id"]
    ]
    obtainability_services[obtainability_recipe["run_id"]] =
      integrated_obtainability
    Ironmon.instance_variable_set(:@tracker_search_indexes, nil)
    Ironmon.instance_variable_set(:@tracker_search_result_cache, nil)
    cold_search_started = System.uptime
    cold_search_response = Ironmon.tracker_pokemon_search_for_recipe(
      {
        "query" => "beevee",
        "offset" => 0,
        "limit" => 20,
        "normal_only" => false
      },
      obtainability_recipe
    )
    cold_search_seconds =
      (System.uptime - cold_search_started).to_f / 1_000_000.0
    @cold_fusion_search_milliseconds = (cold_search_seconds * 1_000).round
    assert(
      cold_search_seconds < 5.0,
      "a cold full-pool Pokemon search completes without blocking tracker " +
        "transport: #{cold_search_seconds.round(3)} seconds"
    )
    cold_search_matches = cold_search_response["matches"]
    cold_search_matches_valid = cold_search_matches.all? do |match|
      match["species_name"].downcase.include?("beevee") &&
        !match["obtainability_status"].to_s.empty?
    end
    assert(
      cold_search_response["total"].to_i > 0 &&
        !cold_search_matches.empty? &&
        cold_search_matches.length <= 20 &&
        cold_search_matches_valid,
      "the exact cold beevee search returns annotated, paged fusion rows"
    )
    search_species = GameData::Species.get(Ironmon.normal_species_pool.first)
    search_response = Ironmon.tracker_pokemon_search_for_recipe(
      {
        "query" => search_species.name,
        "offset" => 0,
        "limit" => 50
      },
      obtainability_recipe
    )
    search_match = search_response["matches"].find do |match|
      match["species_id"] == "#{search_species.id}:0"
    end
    expected_search_status = integrated_obtainability.passive_target_snapshot(
      search_species
    )["status"]
    assert(
      search_match &&
        search_match["obtainability_status"] == expected_search_status,
      "Pokemon search attaches the shared request-scoped obtainability state"
    )
    hidden_search_response = Ironmon.tracker_pokemon_search_for_recipe(
      {
        "query" => search_species.name,
        "offset" => 0,
        "limit" => 50
      },
      obtainability_recipe,
      { :obtainability => false }
    )
    hidden_search_omits_status =
      hidden_search_response["matches"].all? do |match|
        !match.key?("obtainability_status")
      end
    assert(
      hidden_search_omits_status,
      "Pokemon search omits passive obtainability outside its authorized " +
        "information domain"
    )
    relation_snapshot = Ironmon.tracker_lookup_relation(
      search_species, "Test relation", obtainability_recipe, true
    )
    assert(
      relation_snapshot["obtainability_status"] == expected_search_status,
      "reusable Pokemon relation cards receive the same passive status"
    )
    unresolved_sources = integrated_obtainability.instance_variable_get(
      :@unresolved_sources
    )
    direct_caught_fusions = integrated_obtainability.instance_variable_get(
      :@direct_caught_fusions
    )
    caught_fusion_identity = direct_caught_fusions.keys.first
    caught_mapper = Ironmon.tracker_post_run_fusion_mapper(obtainability_recipe)
    caught_components = Array(caught_mapper.canonical_material_ids(caught_fusion_identity)).map { |id| GameData::Species.get(id).id }
    component_plans = integrated_obtainability.instance_variable_get(:@plans)
    assert(
      !caught_components.empty? && unresolved_sources.empty? &&
        caught_components.all? do |identity|
          component_plans[identity].any? do |plan|
            plan[:reason] == "Caught-fusion random-component unfusion"
          end
        end,
      "random-component unfusion records both acquisition-order outcomes as " +
        "exclusive proof alternatives"
    )
    incoming = integrated_obtainability.instance_variable_get(:@incoming_normal_plans)
    first_material, second_material = incoming.keys.select do |identity|
      incoming[identity].any? { |plan| plan[:source_uses].empty? && plan[:constraints].empty? }
    end.first(2)
    assert(second_material, "two repeatable acquisitions exist for the recipe preview")
    mapping_probe = Ironmon.tracker_obtainability_fusion_mapper(
      obtainability_recipe
    )
    mapped_results = mapping_probe.species_pair(first_material, second_material)
    mapped_result = GameData::Species.get(mapped_results[0])
    first_material_id = GameData::Species.get(first_material).id_number
    second_material_id = GameData::Species.get(second_material).id_number
    material_page = Ironmon.tracker_fusion_material_search_for_recipe(
      {
        "species_id" => "#{mapped_result.id}:0",
        "offset" => 0,
        "limit" => 10,
        "material_assignments" => [
          {
            "body_id" => first_material_id,
            "head_id" => second_material_id
          }
        ],
        "material_assignment_total" => 1
      },
      obtainability_recipe,
      false
    )
    assert(
      material_page["total"] == 1 && material_page["matches"].length == 1,
      "tracker-generated fusion-material pages bypass the game-wide reverse " +
        "index"
    )
    missing_material_page_error = nil
    missing_material_page_started = System.uptime
    begin
      Ironmon.tracker_fusion_material_search_for_recipe(
        {
          "species_id" => "#{mapped_result.id}:0",
          "offset" => 0,
          "limit" => 10
        },
        obtainability_recipe,
        false
      )
    rescue Ironmon::TrackerLookupError => error
      missing_material_page_error = error
    end
    missing_material_page_seconds =
      (System.uptime - missing_material_page_started).to_f / 1_000_000.0
    assert(
      missing_material_page_error &&
        missing_material_page_error.code ==
          "fusion_material_assignments_required" &&
        missing_material_page_seconds < 1.0,
      "a missing tracker material page fails immediately instead of building " +
        "the reverse index on the game thread"
    )
    pair_proven = integrated_obtainability.prove_player_fusion_pair(
      first_material, second_material, mapped_result
    )
    assert(
      pair_proven &&
        integrated_obtainability.passive_target_snapshot(mapped_result)[
          "status"
        ] == "obtainable" &&
        integrated_obtainability.snapshot["processed_pairs"] ==
          integrated_obtainability.snapshot["total_pairs"],
      "a displayed craft result is proven from only its selected material " +
        "pair without advancing the global pair scan"
    )
    obtainable_plan_count = integrated_obtainability.instance_variable_get(
      :@plans
    ).count { |_identity, plans| !plans.empty? }
    assert(
      integrated_obtainability.snapshot["obtainable_count"] ==
        obtainable_plan_count,
      "obtainability maintains its progress count without rescanning every " +
        "species for each tracker snapshot"
    )
    dead_fiber = Fiber.new {}
    dead_fiber.resume
    integrated_obtainability.instance_variable_set(:@work_fiber, dead_fiber)
    integrated_obtainability.advance_for_milliseconds(1.0)
    replacement_fiber = integrated_obtainability.instance_variable_get(
      :@work_fiber
    )
    assert(
      replacement_fiber.nil? || !replacement_fiber.equal?(dead_fiber),
      "obtainability replaces a terminated cooperative worker instead of " +
        "remaining permanently calculating"
    )
    possible_evolution_edges = integrated_obtainability.instance_variable_get(
      :@possible_evolution_edge_numbers
    ).keys
    possible_edge_source = GameData::Species.get(
      possible_evolution_edges.first >> 20
    )
    possible_edge_target = GameData::Species.get(
      possible_evolution_edges.first & ((1 << 20) - 1)
    )
    graph_target = Ironmon.tracker_lookup_evolution_targets(
      possible_edge_source, obtainability_recipe
    ).values.flatten.find do |target|
      target["species_id"] == "#{possible_edge_target.id}:0"
    end
    graph_edge_key = graph_target ?
      "#{possible_edge_source.id}:0>#{graph_target["species_id"]}" : ""
    integrated_obtainability.instance_variable_set(:@phase, :complete)
    integrated_obtainability.snapshot(
      nil, [], [graph_edge_key, "unproven:0>edge:0"]
    )
    100.times do
      break if integrated_obtainability.complete?
      integrated_obtainability.send(:advance_work_unit)
    end
    complete_edge_snapshot = integrated_obtainability.snapshot(
      nil, [], [graph_edge_key, "unproven:0>edge:0"]
    )
    assert(
      !possible_evolution_edges.empty? &&
        graph_target && complete_edge_snapshot["complete"] &&
        graph_target.key?("obtainability_status") &&
        complete_edge_snapshot["obtainable_evolution_edge_keys"] == [
          graph_edge_key
        ],
      "completed obtainability preserves real graph-formatted executable " +
        "routes (internal=#{possible_evolution_edges.first.inspect}, " +
        "graph=#{graph_edge_key.inspect}, target=#{graph_target.inspect}, " +
        "returned=#{complete_edge_snapshot["obtainable_evolution_edge_keys"].inspect})"
    )
    repeated_edge_snapshot = integrated_obtainability.snapshot(
      nil, [], [graph_edge_key]
    )
    assert(
      repeated_edge_snapshot["obtainable_evolution_edge_keys"] == [
        graph_edge_key
      ] && integrated_obtainability.snapshot["phase"] == "complete",
      "repeated graph polls read the immutable closure without registering " +
        "request-specific work"
    )
    if previous_integrated_service
      obtainability_services[obtainability_recipe["run_id"]] =
        previous_integrated_service
    else
      obtainability_services.delete(obtainability_recipe["run_id"])
    end
    assert_source(
      Ironmon.method(:reset_tracker_post_run_cache),
      "019_Tracker_Post_Run_6_Fusion_Caches_And_Runtime.rb",
      "completed-run fusion and cache utilities"
    )
    assert_source(
      Ironmon.method(:tracker_debug_inspect_pokemon),
      "020_Tracker_Debug.rb",
      "diagnostic current-Pokemon inspection"
    )
    assert_source(
      Ironmon.method(:tracker_debug_pokemon_search),
      "020_Tracker_Debug_1_Requests.rb",
      "diagnostic lookup requests"
    )
    assert_source(
      Ironmon.method(:tracker_debug_evolution_predecessor_search),
      "020_Tracker_Debug_1_Requests.rb",
      "diagnostic evolution predecessor requests"
    )
    assert_source(
      Ironmon.method(:tracker_debug_obtainability),
      "020_Tracker_Debug_1_Requests.rb",
      "diagnostic active-run obtainability"
    )
    assert(
      Ironmon::TRACKER_OBTAINABILITY_DIAGNOSTIC_CAPABILITIES.all? do |capability|
        Ironmon::TRACKER_DIAGNOSTIC_CAPABILITIES.include?(capability)
      end,
      "active-run obtainability uses only negotiated diagnostic capabilities"
    )
    original_global = $PokemonGlobal
    begin
      $PokemonGlobal = PokemonGlobalMetadata.new
      $PokemonGlobal.ironmon_mode = true
      $PokemonGlobal.ironmon_seed = obtainability_recipe["seed"]
      $PokemonGlobal.ironmon_run_id = "runtime-active-obtainability"
      $PokemonGlobal.ironmon_generation_profile_id =
        Ironmon.current_generation_profile_id
      active_recipe = Ironmon.tracker_debug_active_recipe
      original_fusion_mapper = Ironmon.method(:tracker_post_run_fusion_mapper)
      begin
        Ironmon.define_singleton_method(:tracker_post_run_fusion_mapper) do |_recipe|
          raise "A normal Pokemon overview must not finish fusion preparation"
        end
        normal_overview = Ironmon.tracker_pokemon_lookup_for_recipe(
          { "species_id" => "CHARMELEON:0", "section" => "overview" },
          active_recipe,
          { :overview => true, :obtainability => false, :wild => false, :trainer => false }
        )
        assert(
          normal_overview["overview"]["reverse_fusion"].nil? &&
            normal_overview["overview"]["fusion_bases"].empty?,
          "normal Pokemon overviews return without touching the global fusion mapper"
        )
        original_occurrence_search = Ironmon.method(:tracker_occurrence_search_for_recipe)
        begin
          Ironmon.define_singleton_method(:tracker_occurrence_search_for_recipe) do |*_arguments|
            raise "Deferred overviews must not search trainer or wild locations"
          end
          deferred_overview = Ironmon.tracker_pokemon_lookup_for_recipe(
            { "species_id" => "CHARMELEON:0", "section" => "overview", "defer_occurrences" => true },
            active_recipe,
            { :overview => true, :obtainability => false, :wild => true, :trainer => true }
          )
          assert(
            deferred_overview["overview"]["trainer_occurrences"]["pending"] == true &&
              deferred_overview["overview"]["wild_occurrences"]["pending"] == true,
            "overview location lists defer all occurrence work"
          )
          fusion = GameData::Species.get(Ironmon.custom_fusion_pool.first)
          assigned_reverse = GameData::Species.get(Ironmon.custom_fusion_pool.last)
          reverse = Ironmon.tracker_lookup_reverse_fusion(
            fusion, active_recipe, false, assigned_reverse.id_number
          )
          assert(
            reverse["species_id"] == "#{assigned_reverse.id}:0",
            "prepared reverse lookups do not initialize the Ruby fusion mapper"
          )
          rejected_reverse = false
          begin
            Ironmon.tracker_lookup_reverse_fusion(fusion, active_recipe, false, 1)
          rescue Ironmon::TrackerLookupError => error
            rejected_reverse = error.code == "invalid_reverse_fusion"
          end
          assert(rejected_reverse, "prepared reverse lookup rejects a normal species assignment")
        ensure
          Ironmon.define_singleton_method(:tracker_occurrence_search_for_recipe, original_occurrence_search)
        end
      ensure
        Ironmon.define_singleton_method(:tracker_post_run_fusion_mapper, original_fusion_mapper)
      end
      assert(
        active_recipe["active_run"] == true &&
          Ironmon.tracker_loaded_recipe?(active_recipe) &&
          active_recipe["generation_profile_id"] ==
            Ironmon.current_generation_profile_id,
        "diagnostic obtainability identifies the loaded run and profile"
      )
      assert(
        Ironmon.tracker_normal_evolution_generator(active_recipe).equal?(
          Ironmon.evolution_generator
        ) &&
          Ironmon.tracker_fusion_evolution_generator(active_recipe).equal?(
            Ironmon.fusion_evolution_generator
        ),
        "diagnostic obtainability reuses the loaded evolution generators"
      )
      active_services = Ironmon.tracker_obtainability_services
      previous_active_service = active_services[active_recipe["run_id"]]
      active_services[active_recipe["run_id"]] = integrated_obtainability
      live_connection = Ironmon.tracker_connection
      previous_debug = $DEBUG
      previous_debug_requested = live_connection.instance_variable_get(
        :@debug_requested
      )
      previous_output_buffer = live_connection.instance_variable_get(
        :@output_buffer
      )
      begin
        $DEBUG = true
        live_connection.instance_variable_set(:@debug_requested, true)
        live_connection.instance_variable_set(:@output_buffer, "")
        Ironmon.instance_variable_set(:@tracker_search_indexes, nil)
        Ironmon.instance_variable_set(:@tracker_search_result_cache, nil)
        live_search_started = System.uptime
        live_connection.send(
          :handle_request,
          {
            "schema_version" => Ironmon::TRACKER_SCHEMA_VERSION,
            "type" => "request",
            "command" => "debug_pokemon_search",
            "request_id" => "runtime-live-beevee-search",
            "run_id" => active_recipe["run_id"],
            "payload" => {
              "query" => "beevee",
              "offset" => 0,
              "limit" => 20,
              "normal_only" => false
            }
          }
        )
        live_search_seconds =
          (System.uptime - live_search_started).to_f / 1_000_000.0
        serialized_response = live_connection.instance_variable_get(
          :@output_buffer
        )
        assert(
          live_search_seconds < 5.0 &&
            serialized_response.include?("\"success\":true") &&
            serialized_response.include?("Beevee") &&
            serialized_response.include?("\"obtainability_status\":"),
          "the live debug request route builds, annotates, and serializes the " +
            "exact Beevee search without blocking"
        )
      ensure
        $DEBUG = previous_debug
        live_connection.instance_variable_set(
          :@debug_requested, previous_debug_requested
        )
        live_connection.instance_variable_set(
          :@output_buffer, previous_output_buffer
        )
        Ironmon.finish_tracker_debug_search_trace
        File.delete(Ironmon::TRACKER_DEBUG_SEARCH_TRACE_PATH) if
          File.file?(Ironmon::TRACKER_DEBUG_SEARCH_TRACE_PATH)
        if previous_active_service
          active_services[active_recipe["run_id"]] = previous_active_service
        else
          active_services.delete(active_recipe["run_id"])
        end
      end
      Ironmon.mark_tracker_obtainability_map_ready(Object.new)
      Ironmon.reset_tracker_post_run_cache
      assert(
        Ironmon.instance_variable_get(
          :@tracker_obtainability_ready_scene
        ).nil?,
        "run transitions clear the obtainability map-ready signal"
      )
      active_obtainability = Ironmon.tracker_obtainability_for_recipe(
        { "foreground" => true }, active_recipe
      )
      active_service = Ironmon.tracker_obtainability_services[
        active_recipe["run_id"]
      ]
      assert(
        active_obtainability["processed_pairs"] == 0 &&
          active_obtainability["obtainable_species_ids"].empty? &&
          active_obtainability["obtainable_evolution_edge_keys"].empty?,
        "diagnostic obtainability accepts an omitted optional species without returning the full catalog"
      )
      assert(
        active_service.foreground_requested? &&
          active_service.background_requested? &&
          active_service.game_work_priority_requested?,
        "diagnostic obtainability requests renew foreground and background " +
          "calculation priority"
      )
      assert(
        Ironmon.tracker_obtainability_game_work_pending?,
        "active game-side obtainability work pauses global fusion pairing"
      )
      active_service.instance_variable_set(:@phase, :player_fusions)
      assert(
        !active_service.foreground_requested? &&
          !active_service.background_requested? &&
          !active_service.scheduled_advance_allowed? &&
          active_service.background_advance_allowed? &&
          active_service.game_work_priority_requested?,
        "tracker mapping waits without burning a game-thread work slice"
      )
      assert(
        Ironmon.tracker_obtainability_game_work_pending?,
        "tracker-side fusion closure retains priority over global fusion pairing"
      )
      active_service.instance_variable_set(:@foreground_until, 0.0)
      active_service.instance_variable_set(:@background_until, 0.0)
      active_service.instance_variable_set(
        :@player_fusion_until,
        Ironmon.tracker_uptime_seconds +
          Ironmon::TrackerObtainabilityService::PLAYER_FUSION_LEASE_SECONDS
      )
      assert(
        Ironmon.tracker_obtainability_game_work_pending?,
        "an in-flight tracker closure keeps global fusion pairing paused after " +
          "the request lease expires"
      )
      active_service.instance_variable_set(:@player_fusion_until, 0.0)
      assert(
        !Ironmon.tracker_obtainability_game_work_pending?,
        "expired tracker closure work lets global fusion pairing resume"
      )
      waiting_started = Process.clock_gettime(Process::CLOCK_MONOTONIC)
      active_service.advance_for_milliseconds(
        Ironmon::TrackerObtainabilityService::FOREGROUND_MILLISECONDS
      )
      waiting_elapsed = Process.clock_gettime(Process::CLOCK_MONOTONIC) -
        waiting_started
      assert(
        waiting_elapsed < 0.05,
        "tracker mapping returns immediately instead of consuming its foreground budget"
      )
      active_service.instance_variable_set(:@phase, :prepare_generators)
      active_service.send(:advance_work_unit)
      assert(
        !active_service.instance_variable_defined?(:@fusion_mapper),
        "obtainability defers seeded fusion mapping entirely to the parallel " +
          "tracker closure"
      )
      assert(
        !active_service.instance_variable_defined?(:@fusion_generator),
        "tracker-owned closure does not retain an obsolete Ruby fusion-evolution generator"
      )
    ensure
      $PokemonGlobal = original_global
    end
    assert_source(
      Ironmon.method(:tracker_validate_debug_context),
      "020_Tracker_Debug_2_Context_And_Authorization.rb",
      "diagnostic authorization"
    )
    assert_source(
      Ironmon.method(:tracker_debug_resolve_pokemon),
      "020_Tracker_Debug_3_Pokemon_Snapshots.rb",
      "diagnostic Pokemon snapshots"
    )
    $game_temp = original_game_temp
    File.binwrite(
      OUTPUT_PATH,
      "tracker structure tests passed\n" +
        "cold_fusion_search_milliseconds=" +
        @cold_fusion_search_milliseconds.to_i.to_s + "\n"
    )
  rescue Exception => exception
    File.binwrite(
      OUTPUT_PATH,
      "#{exception.class}: #{exception.message}\n#{exception.backtrace.join("\n")}\n"
    )
    raise
  end
end

IronmonTrackerStructureRuntimeTests.run
