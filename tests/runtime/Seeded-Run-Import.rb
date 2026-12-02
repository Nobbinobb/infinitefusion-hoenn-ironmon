module IronmonSeededRunImportRuntimeTests
  OUTPUT_PATH = $ironmon_seeded_run_import_test_output_path.to_s
  # The pinned replay vector is refreshed from the packaged Hoenn data when the generator changes.
  WORLD_SNAPSHOT_DIGEST = "48f47e30791e573bf906327ca1acc25000d337bcf09092a88b5a33ccff757803"

  def self.assert(condition, message)
    raise "Seeded-run import runtime test failed: #{message}" if !condition
  end

  def self.compatibility_fixture
    return {
      "seed" => 123_456_789,
      "generation_profile_id" =>
        "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
      "game_version" => "6.7.2",
      "ironmon_version" => "0.7.6",
      "configuration" => {
        "schema_version" => 1,
        "wild_policy" => "mixed",
        "trainer_policy" => "custom_only",
        "unfusion_setting" => "random_component"
      },
      "data_mode" => "classic",
      "species_generator" => {
        "version" => 1,
        "pool_fingerprint" => "species-a"
      },
      "ability_generator" => {
        "version" => 1,
        "pool_size" => 310,
        "pool_fingerprint" => "abilities-a"
      },
      "base_stat_generator" => {
        "version" => 1,
        "source_fingerprint" => "stats-a"
      },
      "evolution_generator" => {
        "version" => 1,
        "rules_version" => 1,
        "source_fingerprint" => "evolutions-a",
        "taxonomy_fingerprint" => "taxonomy-a",
        "method_fingerprint" => "methods-a",
        "target_fingerprint" => "targets-a",
        "base_stat_generator" => {
          "version" => 1,
          "source_fingerprint" => "stats-a"
        },
        "fusion" => {
          "version" => 1,
          "rules_version" => 1,
          "target_pool" => {
            "version" => 1,
            "size" => 174_348,
            "fingerprint" => "fusions-a"
          }
        }
      },
      "move_access_generator" => {
        "version" => 1,
        "pool_fingerprint" => "moves-a",
        "contextual_restriction_fingerprint" => "move-rules-a",
        "level_up_source_fingerprint" => "level-up-a",
        "egg_source_fingerprint" => "egg-a",
        "tm" => {
          "roster_fingerprint" => "tm-roster-a",
          "source_fingerprint" => "tm-source-a"
        },
        "tr" => {
          "roster_fingerprint" => "tr-roster-a",
          "source_fingerprint" => "tr-source-a"
        },
        "tutor" => {
          "catalog_fingerprint" => "tutor-catalog-a",
          "source_fingerprint" => "tutor-source-a"
        },
        "fusion_tutor" => {
          "catalog_fingerprint" => "fusion-tutor-catalog-a",
          "source_fingerprint" => "fusion-tutor-source-a"
        }
      },
      "player_fusion_generator" => {
        "version" => 1,
        "pool_size" => 174_348,
        "pool_fingerprint" => "fusions-a"
      },
      "item_generator" => {
        "version" => 1,
        "rules_version" => 1,
        "ground_pool_size" => 580,
        "ground_total_weight" => 5_253,
        "ground_pool_fingerprint" => "items-a",
        "tm_pool_size" => 124,
        "tm_pool_fingerprint" => "tm-items-a",
        "result_bans" => ["DNAREVERSER", "DNASPLICERS"],
        "result_ban_fingerprint" => "item-bans-a",
        "shop_policy_version" => 1
      }
    }
  end

  def self.with_transaction_stubs(generation_result)
    singleton = class << Ironmon; self; end
    methods = [
      :apply_preset, :rollback_seed_import, :send_seed_import_status,
      :start_tracker_run, :tracker_connection, :configuration=
    ]
    methods.each do |method|
      singleton.send(:alias_method, "seed_import_test_original_#{method}", method)
    end
    Ironmon.instance_variable_set(:@seed_import_test_generation_result, generation_result)
    Ironmon.instance_variable_set(:@seed_import_test_statuses, [])
    Ironmon.instance_variable_set(:@seed_import_test_events, [])
    Ironmon.instance_variable_set(:@seed_import_test_rollback, nil)
    Ironmon.instance_variable_set(:@seed_import_test_started, false)
    singleton.send(:define_method, :apply_preset) do |*arguments|
      @seed_import_test_generation_result
    end
    singleton.send(:define_method, :rollback_seed_import) do |save_data|
      @seed_import_test_rollback = save_data
      nil
    end
    singleton.send(:define_method, :send_seed_import_status) do |*arguments|
      @seed_import_test_statuses << arguments
    end
    singleton.send(:define_method, :start_tracker_run) do
      @seed_import_test_started = true
    end
    singleton.send(:define_method, :configuration=) { |value| value }
    connection = Object.new
    connection.define_singleton_method(:send_event) do |*arguments|
      Ironmon.instance_variable_get(:@seed_import_test_events) << arguments
    end
    singleton.send(:define_method, :tracker_connection) { connection }
    return yield
  ensure
    methods.each do |method|
      original = "seed_import_test_original_#{method}"
      singleton.send(:alias_method, method, original)
      singleton.send(:remove_method, original)
    end
  end

  def self.transaction_fixture
    return {
      "token_id" => "seed-token-42",
      "seed" => 42,
      "configuration" => {
        "schema_version" => Ironmon::Configuration::SCHEMA_VERSION,
        "starter_policy" => "mixed",
        "wild_policy" => "mixed",
        "trainer_policy" => "normal_only",
        "unfusion_setting" => "player_choice",
        "automatic_reset" => false
      },
      "compatibility_fingerprint" => "a" * 64,
      "rollback_data" => { :marker => :live_attempt },
      "completed_recipe" => { "run_id" => "run-source" },
      "source_run_id" => "run-source",
      "source_sequence" => 17,
      "save_slot" => nil
    }
  end

  def self.custom_fusion_pool_fixture
    pool = (1..20).flat_map do |body|
      (1..20).map { |head| "B#{body}H#{head}".to_sym }
    end.freeze
    service = Object.new
    service.define_singleton_method(:pool) { pool }
    service.define_singleton_method(:info) do
      {
        :schema_version => 1,
        :size => pool.length,
        :fingerprint => Ironmon.species_pool_fingerprint(pool),
        :source_entries => pool.length,
        :rejected_entries => 0
      }
    end
    return service
  end

  def self.test_transaction(generation_result)
    with_transaction_stubs(generation_result) do
      transaction = transaction_fixture
      Ironmon.instance_variable_set(:@seed_import_transaction, transaction)
      Ironmon.instance_variable_set(:@seed_import_in_progress, true)
      Ironmon.instance_variable_set(:@reset_in_progress, true)
      result = Ironmon.finish_seed_import
      statuses = Ironmon.instance_variable_get(:@seed_import_test_statuses)
      if generation_result
        assert(result, "successful generation commits")
        assert(
          Ironmon.instance_variable_get(:@seed_import_test_started),
          "successful generation starts the tracker run"
        )
        assert(statuses.last[1] == "started", "success reports started")
        assert(
          !Ironmon.instance_variable_get(:@seed_import_test_rollback),
          "success does not roll back"
        )
        event = Ironmon.instance_variable_get(:@seed_import_test_events).last
        assert(
          event[0] == "run_completed" && event[2] == "run-source" &&
            event[3] == 18,
          "source completion keeps the old run sequence"
        )
      else
        assert(!result, "failed generation does not commit")
        assert(
          Ironmon.instance_variable_get(:@seed_import_test_rollback) ==
            transaction["rollback_data"],
          "failed generation restores the live snapshot"
        )
        assert(statuses.last[1] == "failed", "failure reports failed")
      end
      assert(
        !Ironmon.instance_variable_get(:@seed_import_in_progress) &&
          !Ironmon.instance_variable_get(:@reset_in_progress),
        "transaction flags clear exactly once"
      )
    end
  end

  def self.test_strict_request_shapes
    assert(
      Ironmon.validate_seed_import_request({ :token_id => "symbol" }, nil) ==
        "Seeded-run import payload has unsupported fields.",
      "non-string request keys are rejected without sorting errors"
    )
    configuration = transaction_fixture["configuration"].merge(
      :extension => true
    )
    assert(
      Ironmon.validate_seed_import_configuration(configuration) ==
        "Seeded-run configuration has unsupported fields.",
      "non-string configuration keys are rejected without sorting errors"
    )
    assert(
      (("a" * 64) + "\n") !~ Ironmon::SEED_IMPORT_FINGERPRINT_PATTERN,
      "a fingerprint with trailing data is rejected"
    )
  end

  def self.test_explicit_export
    previous_global = $PokemonGlobal
    $PokemonGlobal = PokemonGlobalMetadata.new
    $PokemonGlobal.ironmon_run_format_version = Ironmon::RUN_FORMAT_VERSION
    singleton = class << Ironmon; self; end
    methods = [
      :active?, :current_run_attempt, :ensure_tracker_run_id,
      :tracker_run_reproduction_recipe
    ]
    methods.each do |method|
      singleton.send(:alias_method, "seed_export_test_original_#{method}", method)
    end
    recipe = compatibility_fixture
    singleton.send(:define_method, :active?) { true }
    singleton.send(:define_method, :current_run_attempt) do
      { "result" => "active" }
    end
    singleton.send(:define_method, :ensure_tracker_run_id) { "run-export" }
    singleton.send(:define_method, :tracker_run_reproduction_recipe) { recipe }
    Ironmon.instance_variable_set(:@reset_in_progress, false)
    Ironmon.instance_variable_set(:@tracker_reset_requested, false)
    Ironmon.instance_variable_set(:@tracker_seed_import_pending, nil)
    exported = Ironmon.tracker_seeded_run_export("run-export")
    assert(exported == recipe, "explicit export returns only reproduction inputs")
    begin
      Ironmon.tracker_seeded_run_export("run-stale")
      assert(false, "stale export should fail")
    rescue Ironmon::TrackerLookupError => error
      assert(error.code == "seed_export_stale", "stale export is rejected")
    end
  ensure
    $PokemonGlobal = previous_global
    methods.each do |method|
      original = "seed_export_test_original_#{method}"
      singleton.send(:alias_method, method, original)
      singleton.send(:remove_method, original)
    end
  end

  def self.generated_world_snapshot(seed, reverse)
    original_global = $PokemonGlobal
    original_switches = $game_switches
    original_variables = $game_variables
    original_pool_service = Ironmon.instance_variable_get(
      :@custom_fusion_pool_service
    )
    original_profile_pool_services = Ironmon.instance_variable_get(
      :@profile_custom_fusion_pool_services
    )
    begin
      Ironmon.deactivate_run_generation_profile
      $PokemonGlobal = PokemonGlobalMetadata.new
      $PokemonGlobal.ironmon_run_format_version = Ironmon::RUN_FORMAT_VERSION
      $game_switches = []
      $game_variables = []
      pool_service = Ironmon::ProfileCustomFusionPool.new(
        Ironmon.generation_profile_component_path("custom_fusion_pool")
      )
      Ironmon.instance_variable_set(
        :@custom_fusion_pool_service, Ironmon::CustomFusionPool.new({})
      )
      Ironmon.instance_variable_set(
        :@profile_custom_fusion_pool_services,
        { Ironmon.current_generation_profile_id => pool_service }
      )
      Ironmon.configuration = transaction_fixture["configuration"]
      generated_preset = Ironmon.apply_preset(:seed_import, seed, false)
      generation_error = Ironmon.instance_variable_get(
        :@seed_import_error_message
      ) || Ironmon.generation_error_message
      assert(
        generated_preset,
        "the imported preset generates successfully: #{generation_error}"
      )
      # Preset creation may finish the assignment immediately if a seeded species is needed.
      Ironmon.finish_player_fusion_preparation if Ironmon.instance_variable_get(:@player_fusion_preparation_fiber)
      assert(Ironmon.player_fusion_mapper.pairing_prepared?, "the recipe table is ready before lookup")

      species = [:BULBASAUR, :CHARMANDER, :SQUIRTLE].map do |id|
        GameData::Species.get(id)
      end
      ordered_species = reverse ? species.reverse : species
      contexts = {
        :BULBASAUR => [:starter, 0],
        :CHARMANDER => [:table, "runtime", 1],
        :SQUIRTLE => [:pbs, "runtime", 2]
      }
      generated = {}
      ordered_species.each do |source|
        generated[source.id] = {
          :wild => Ironmon.species_generator(:wild).map(
            source.id, contexts[source.id]
          ),
          :trainer => Ironmon.species_generator(:trainer).map(
            source.id, contexts[source.id]
          ),
          :abilities => Ironmon.ability_generator.slots_for(source),
          :base_stats => Ironmon.base_stat_generator.stats_for(source),
          :moves => Ironmon.move_access_generator.moves_for(source),
          :egg_moves => Ironmon.move_access_generator.egg_moves_for(source),
          :tm_moves => Ironmon.move_access_generator.tm_moves_for(source),
          :tutor_moves => Ironmon.move_access_generator.tutor_moves_for(source),
          :evolutions => Ironmon.evolution_generator.branches_for(source)
        }
      end

      fusion_species = Ironmon.custom_fusion_pool.first(2).map do |id|
        GameData::Species.get(id)
      end
      ordered_fusions = reverse ? fusion_species.reverse : fusion_species
      fusion_evolutions = {}
      ordered_fusions.each do |source|
        fusion_evolutions[source.id] =
          Ironmon.fusion_evolution_generator.branches_for(source)
      end

      pairs = [
        [:BULBASAUR, :CHARMANDER],
        [:SQUIRTLE, :BULBASAUR]
      ]
      ordered_pairs = reverse ? pairs.reverse : pairs
      player_fusions = {}
      ordered_pairs.each do |body, head|
        player_fusions[[body, head]] =
          Ironmon.player_fusion_mapper.species(body, head)
      end

      item_slots = ["map:1|event:2", "map:9|event:4"]
      ordered_items = reverse ? item_slots.reverse : item_slots
      ground_items = {}
      tm_gifts = {}
      ordered_items.each do |slot|
        ground_items[slot] = Ironmon.item_slot_generator.ground_item(slot)
        tm_gifts[slot] = Ironmon.item_slot_generator.tm_gift(slot)
      end

      return {
        :recipe => Ironmon.tracker_run_reproduction_recipe,
        :species => species.to_h { |source| [source.id, generated[source.id]] },
        :fusion_evolutions => fusion_species.to_h do |source|
          [source.id, fusion_evolutions[source.id]]
        end,
        :player_fusions => pairs.to_h do |pair|
          [pair, player_fusions[pair]]
        end,
        :ground_items => item_slots.to_h do |slot|
          [slot, ground_items[slot]]
        end,
        :tm_gifts => item_slots.to_h do |slot|
          [slot, tm_gifts[slot]]
        end,
        :gym_additions => (0..2).map do |slot|
          Ironmon.boss_trainer_source_species_for(
            seed, :LEADER_Roxanne, "Roxanne", slot
          )
        end,
        :progression => (0..1).map do |pool_index|
          Ironmon.progression_random_value(:runtime_replay, pool_index)
        end
      }
    ensure
      Ironmon.deactivate_run_generation_profile
      Ironmon.suspend_ability_randomization
      Ironmon.suspend_base_stat_randomization
      Ironmon.suspend_evolution_randomization
      Ironmon.suspend_move_access_randomization
      Ironmon.suspend_item_randomization
      Ironmon.reset_species_generator_cache
      Ironmon.reset_player_fusion_mapper_cache
      Ironmon.instance_variable_set(
        :@custom_fusion_pool_service, original_pool_service
      )
      Ironmon.instance_variable_set(
        :@profile_custom_fusion_pool_services,
        original_profile_pool_services
      )
      $PokemonGlobal = original_global
      $game_switches = original_switches
      $game_variables = original_variables
    end
  end

  def self.test_repeated_import_determinism
    seed = 987_654_321
    forward = generated_world_snapshot(seed, false)
    reverse = generated_world_snapshot(seed, true)
    assert(
      forward == reverse,
      "two imports reproduce every seeded generator across lookup order"
    )
    second_seed = generated_world_snapshot(seed + 1, false)
    assert(
      forward.reject { |key, _value| key == :recipe } !=
        second_seed.reject { |key, _value| key == :recipe },
      "a different imported seed changes the generated world"
    )
    baseline_snapshot = Marshal.load(Marshal.dump(forward))
    baseline_snapshot[:recipe] = baseline_snapshot[:recipe].reject do |key, _value|
      key == "ironmon_version"
    end
    assert(
      baseline_snapshot[:recipe]["generation_profile_id"] ==
        Ironmon.current_generation_profile_id,
      "the exported recipe identifies the actual current generation profile"
    )
    assert(baseline_snapshot[:recipe]["player_fusion_generator"]["version"] == 3, "the seed pins the current material allocator")
    digest = Digest::SHA256.hexdigest(Ironmon::GenerationProfile.canonical_json(baseline_snapshot))
    assert(digest == WORLD_SNAPSHOT_DIGEST, "the packaged deterministic world reproduces its golden baseline: #{digest}")
  end

  def self.test_player_fusion_profile_versions
    profile = Ironmon.current_generation_profile
    manifest = profile.fetch("manifest")
    version = Ironmon::GenerationProfile::PLAYER_FUSION_VERSION
    assert(Ironmon.player_fusion_generator_version == version, "new runs use the current material allocator")
    [1, 2, version + 1].each do |rejected_version|
      incompatible = Marshal.load(Marshal.dump(manifest))
      incompatible["algorithms"].find { |entry| entry["name"] == "player_fusion_reversal" }["version"] = rejected_version
      begin
        Ironmon.validate_generation_profile_components(incompatible, profile["root"], "incompatible fixture")
        assert(false, "profiles with fusion algorithm #{rejected_version} cannot be replayed")
      rescue Ironmon::GenerationProfileUnavailable => error
        assert(error.message == Ironmon::INCOMPATIBLE_RUN_MESSAGE, "an incompatible fusion profile reports the cut")
      end
    end
  end

  def self.reverse_family_fixture(seed, pool)
    Ironmon::PlayerFusionMapper.new(seed, pool, {}, {}, Ironmon.base_stat_generator)
  end

  def self.test_isolated_player_fusion_pool
    mapper = reverse_family_fixture(
      1_271_448_503, [NB_POKEMON + 2, NB_POKEMON + 3]
    )
    ordering_attempts = 0
    ordering = mapper.method(:strength_ordered_fusion_ids)
    mapper.define_singleton_method(:strength_ordered_fusion_ids) do |attempt|
      ordering_attempts += 1
      ordering.call(attempt)
    end
    mapper.define_singleton_method(:repair_strength_pair) do |*arguments|
      raise "a component-isolated pool must fail before exhaustive repairs"
    end
    failure = nil
    2.times do
      begin
        mapper.send(:ensure_fusion_pool)
      rescue Ironmon::PlayerFusionMappingError => error
        assert(
          error.message.include?("has no disjoint reverse partner"),
          "the reverse allocator rejects a structurally isolated pool"
        )
        assert(error.equal?(failure), "isolated pool failure is cached") if failure
        failure = error
      else
        assert(false, "an isolated pool cannot produce reverse pairs")
      end
      assert(
        ordering_attempts <= 1 && !mapper.pairing_prepared?,
        "an impossible pool never restarts or publishes a partial roster"
      )
    end
  end

  def self.test_adaptive_player_fusion_steps
    pool = [
      NB_POKEMON + 2, NB_POKEMON + 3,
      4 * NB_POKEMON + 5, 4 * NB_POKEMON + 6
    ]
    strengths = pool.zip([100, 100, 207, 207]).to_h
    results = []
    2.times do
      mapper = reverse_family_fixture(42, pool)
      mapper.define_singleton_method(:target_bst) { |id| strengths.fetch(id) }
      mapper.define_singleton_method(:target_type_mask) { |_id| 1 }
      mapper.define_singleton_method(:maximum_fusion_range_width) { 92 }
      attempted_limits = []
      build = mapper.method(:build_fusion_pairs_for_limit)
      mapper.define_singleton_method(:build_fusion_pairs_for_limit) do |limit|
        attempted_limits << limit
        build.call(limit)
      end
      assert(
        mapper.pairing_bst_limit.nil? && mapper.pairing_relaxation_steps == 0,
        "an unprepared adaptive mapper has no published strength limit"
      )
      mapper.send(:ensure_fusion_pool)
      assert(
        attempted_limits == [107] && mapper.pairing_bst_limit == 107 && mapper.pairing_relaxation_steps == 3,
        "adaptive pairing skips the three impossible widths and uses the original 107 BST limit"
      )
      pairs = mapper.instance_variable_get(:@fusion_pairs)
      partners = mapper.instance_variable_get(:@paired_result_ids)
      assert(pairs.flatten.sort == pool.sort, "adaptive retry covers the complete roster")
      assert(
        pairs.all? { |first, second| !mapper.send(:shares_component?, first, second) },
        "adaptive retries never relax the shared-component prohibition"
      )
      pairs.each do |first, second|
        assert(
          partners.fetch(first) == second && partners.fetch(second) == first,
          "adaptive pairs reverse in both directions"
        )
      end
      results << pairs
    end
    assert(results[0] == results[1], "adaptive retries reproduce identical ordered pairs")

    capped = reverse_family_fixture(42, pool)
    capped_strengths = pool.zip([100, 100, 204, 204]).to_h
    capped.define_singleton_method(:target_bst) { |id| capped_strengths.fetch(id) }
    capped.define_singleton_method(:target_type_mask) { |_id| 1 }
    capped.define_singleton_method(:maximum_fusion_range_width) { 92 }
    capped.send(:ensure_fusion_pool)
    assert(
      capped.pairing_bst_limit == 104 && capped.pairing_relaxation_steps == 3,
      "the final adaptive increment stops at the full target BST span"
    )
  end

  def self.test_player_fusion_repair_chain_order
    components = [[5, 2], [1, 8], [4, 4], [6, 3], [7, 9], [7, 1]]
    pool = components.map { |body, head| body * NB_POKEMON + head }
    strengths = pool.zip([121, 109, 115, 106, 103, 112]).to_h
    types = pool.zip([5, 5, 3, 12, 20, 18]).to_h
    mapper = reverse_family_fixture(405_525_706, pool)
    mapper.define_singleton_method(:target_bst) { |id| strengths.fetch(id) }
    mapper.define_singleton_method(:target_type_mask) { |id| types.fetch(id) }
    mapper.define_singleton_method(:maximum_fusion_range_width) { 6 }
    mapper.send(:ensure_fusion_pool)
    assert(
      mapper.instance_variable_get(:@fusion_pairs) == [
        [pool[5], pool[3]], [pool[4], pool[1]], [pool[2], pool[0]]
      ] && mapper.pairing_bst_limit == 6,
      "the reverse allocator repairs two earlier pairs in historical breadth-first order"
    )
  end

  def self.test_adaptive_player_fusion_full_span_failure
    pool = [
      NB_POKEMON + 2, 3 * NB_POKEMON + 4,
      3 * NB_POKEMON + 5, 3 * NB_POKEMON + 6
    ]
    strengths = pool.zip([100, 100, 100, 204]).to_h
    mapper = reverse_family_fixture(42, pool)
    mapper.define_singleton_method(:target_bst) { |id| strengths.fetch(id) }
    mapper.define_singleton_method(:target_type_mask) { |_id| 1 }
    mapper.define_singleton_method(:maximum_fusion_range_width) { 92 }
    ordering_attempts = 0
    ordering = mapper.method(:strength_ordered_fusion_ids)
    mapper.define_singleton_method(:strength_ordered_fusion_ids) do |attempt|
      ordering_attempts += 1
      ordering.call(attempt)
    end
    failure = nil
    completed_attempts = nil
    2.times do
      begin
        mapper.send(:ensure_fusion_pool)
        assert(false, "a star-shaped disjointness graph cannot form complete pairs")
      rescue Ironmon::PlayerFusionMappingError => error
        assert(!failure || failure.equal?(error), "full-span failure is cached")
        failure = error
      end
      assert(
        mapper.pairing_bst_limit == 104 && mapper.pairing_relaxation_steps == 3 &&
          !mapper.pairing_prepared?,
        "adaptive retries stop at the full BST span without publishing partial pairs"
      )
      assert(
        !completed_attempts || completed_attempts == ordering_attempts,
        "repeated requests do not restart a failed full-span search"
      )
      completed_attempts = ordering_attempts
    end
  end

  def self.test_player_fusion_reverse_materials
    mapper = Ironmon.player_fusion_mapper
    mudkip = GameData::Species.get(:MUDKIP).id_number
    mewtwo = GameData::Species.get(:MEWTWO).id_number
    forward, reverse = mapper.species_pair(mudkip, mewtwo)
    assert(mapper.paired_species(forward) == reverse && mapper.paired_species(reverse) == forward,
      "switching the two materials gives the reciprocal result")
    [[forward, mudkip, mewtwo], [reverse, mewtwo, mudkip]].each do |result, body, head|
      recipes = mapper.material_pairs_for(result)
      assert(recipes.include?([body, head]), "reverse lookup returns the physical materials in order")
      canonical = mapper.canonical_material_ids(result)
      assert(recipes.include?(canonical) && mapper.species(*canonical) == result,
        "unfusion returns a real recipe that reproduces this result")
    end
    recipe_ids = mapper.recipe_species_ids
    assert(recipe_ids.uniq.length == recipe_ids.length, "each playable fusion occurs once in the catalogue")
    unavailable = (Ironmon.custom_fusion_pool_numbers - recipe_ids).first
    assert(unavailable && !mapper.recipe_backed?(unavailable) && !mapper.canonical_material_ids(unavailable),
      "unassigned display components cannot supply a fictitious physical recipe")
    assert(mapper.material_pairs_for(unavailable).empty?, "reverse lookup agrees for the unassigned fusion")
  end

  def self.test_recipe_backed_gameplay_paths
    original_rules = Ironmon.configuration
    fusion_only = Ironmon::Configuration::POLICY_CUSTOM_FUSIONS_ONLY
    Ironmon.configuration = Ironmon::Configuration.new(fusion_only, fusion_only, :random_component, false, fusion_only)
    Ironmon.reset_species_generator_cache
    seed = $PokemonGlobal.ironmon_seed
    mapper = Ironmon.player_fusion_mapper
    terminal = Ironmon.fully_evolved_normal_species_index
    terminal_fusion = proc do |id|
      body, head = (id - 1).divmod(NB_POKEMON)
      terminal.key?(body) && terminal.key?(head + 1)
    end
    missing = (Ironmon.custom_fusion_pool_numbers - mapper.recipe_species_ids).find(&terminal_fusion)
    backed = mapper.recipe_species_ids.find(&terminal_fusion)
    assert(missing && backed, "the real sprite catalogue contains terminal fusions both with and without material recipes")
    generators = [Ironmon.starter_species_generator, Ironmon.species_generator(:wild), Ironmon.species_generator(:trainer)]
    generators.each do |generator|
      [false, true].each do |fully_evolved|
        context = [:recipe_eligibility, fully_evolved]
        key = generator.send(:mapping_key, 1, context, fully_evolved)
        mapped = generator.instance_variable_get(:@mapping)
        mapped[key] = missing
        assert(mapper.recipe_backed?(generator.map_id(1, context, fully_evolved)),
          "a recipe-less saved selection is replaced with a playable fusion")
        mapped[key] = backed
        assert(generator.map_id(1, context, fully_evolved) == backed, "a recipe-backed fusion remains selectable")
        mapped.delete(key)
      end
    end
    targets = Ironmon.fusion_evolution_generator.send(:target_pools).fetch(:terminal).map { |entry| entry[:id] }
    assert(!targets.include?(Ironmon.fusion_species_identity(missing)) && targets.include?(Ironmon.fusion_species_identity(backed)),
      "terminal fusion evolution destinations enforce the same recipe eligibility")
    profile = Ironmon.active_generation_profile_id
    partner = Ironmon.combat_partner_species(backed, seed, profile)
    assert(mapper.recipe_backed?(partner) && Ironmon.combat_partner_species(partner, seed, profile) == Ironmon.fusion_species_identity(backed),
      "the backed fusion receives a reciprocal recipe-backed combat partner")
    begin
      Ironmon.combat_partner_species(missing, seed, profile)
      assert(false, "a recipe-less fusion cannot enter the partner table")
    rescue Ironmon::CombatPartnerGenerationError => error
      assert(error.message.include?("outside the pinned combat partner pools"), "only unavailable partner identities are rejected")
    end
    verify_scripted_acquisition_rejection(missing)
    @eligibility_sample = "seed=#{seed} excluded=#{missing} eligible=#{backed}"
  ensure
    Ironmon.configuration = original_rules
    Ironmon.reset_species_generator_cache
  end

  def self.verify_scripted_acquisition_rejection(missing)
    party = $Trainer.party.dup
    message = Ironmon.method(:pbMessage)
    confirmation = Ironmon.method(:pbConfirmMessageSerious)
    notices = []
    Ironmon.define_singleton_method(:pbMessage) { |text| notices << text }
    Ironmon.define_singleton_method(:pbConfirmMessageSerious) { |_message| true }
    [nil, Ironmon::Configuration::DOUBLES_FORMAT].each do |format|
      Ironmon.configuration = Ironmon::Configuration.new(:mixed, :mixed, :random_component, false, :mixed, format)
      [:gift_or_static, :trade, :egg_hatch].each do |source|
        pokemon = Pokemon.new(missing, 5)
        if source == :gift_or_static
          owned_before = $Trainer.pokedex.owned?(pokemon.species)
          result = pbAddToPartySilent(pokemon)
          assert(!result, "a recipe-less scripted gift reports failure to the event")
          assert(!owned_before && !$Trainer.pokedex.owned?(pokemon.species), "a rejected scripted gift does not register Pokédex ownership")
        else
          $Trainer.party << pokemon
          result = Ironmon.resolve_party_acquisition(pokemon, source)
          assert(result == :excluded, "the rejected trade or hatch returns its acquisition result")
        end
        assert(pokemon.ironmon_party_exclusion == :outside_recipe_pool && $Trainer.party == party && !Ironmon.pivot_state.pending?,
          "a scripted #{source} of an unassigned fusion cannot enter the roster or start a pivot")
      end
    end
    assert(notices.length == 6, "each rejected scripted acquisition explains its missing recipe")
  ensure
    Ironmon.singleton_class.send(:remove_method, :pbMessage) if notices
    Ironmon.define_singleton_method(:pbMessage, message) if message && message.owner == Ironmon.singleton_class
    Ironmon.singleton_class.send(:remove_method, :pbConfirmMessageSerious) if notices
    Ironmon.define_singleton_method(:pbConfirmMessageSerious, confirmation) if confirmation && confirmation.owner == Ironmon.singleton_class
  end

  def self.test_preset_failure_rollback
    singleton = class << Ironmon; self; end
    original_global = $PokemonGlobal
    original_switches = $game_switches
    original_variables = $game_variables
    original_pool_service = Ironmon.instance_variable_get(
      :@custom_fusion_pool_service
    )
    singleton.send(
      :alias_method, :preset_test_original_prepare_base_stat_randomization,
      :prepare_base_stat_randomization
    )
    begin
      $PokemonGlobal = PokemonGlobalMetadata.new
      $PokemonGlobal.ironmon_mode = false
      $PokemonGlobal.ironmon_seed = 246_810
      $game_switches = []
      $game_variables = []
      $game_switches[15] = true
      $game_variables[16] = "preserved"
      pool_service = custom_fusion_pool_fixture
      Ironmon.instance_variable_set(
        :@custom_fusion_pool_service, pool_service
      )
      Ironmon.configuration = transaction_fixture["configuration"]
      transaction_global = $PokemonGlobal
      transaction_switches = $game_switches
      transaction_variables = $game_variables
      global_before = {}
      $PokemonGlobal.instance_variables.each do |name|
        next if !name.to_s.start_with?("@ironmon_")
        global_before[name] = Marshal.dump(
          $PokemonGlobal.instance_variable_get(name)
        )
      end
      switches_before = Marshal.dump($game_switches)
      variables_before = Marshal.dump($game_variables)
      singleton.send(:define_method, :prepare_base_stat_randomization) do
        @base_stat_randomization_error_message =
          "injected base-stat preparation failure"
        @preset_test_leaked_state = true
        false
      end

      result = Ironmon.apply_preset(:new_run, 135_791, false)
      assert(!result, "preset preparation failure is reported")
      assert(
        $PokemonGlobal.equal?(transaction_global) &&
          $game_switches.equal?(transaction_switches) &&
          $game_variables.equal?(transaction_variables),
        "preset failure preserves restored object identities"
      )
      global_after = {}
      $PokemonGlobal.instance_variables.each do |name|
        next if !name.to_s.start_with?("@ironmon_")
        global_after[name] = Marshal.dump(
          $PokemonGlobal.instance_variable_get(name)
        )
      end
      changed_global_fields = (global_before.keys + global_after.keys).uniq.select do |name|
        global_before[name] != global_after[name]
      end
      assert(
        changed_global_fields.empty?,
        "preset failure restores persistent global state: " +
          changed_global_fields.inspect
      )
      assert(
        Marshal.dump($game_switches) == switches_before,
        "preset failure restores game switches"
      )
      expected_variables = Marshal.load(variables_before)
      assert(
        $game_variables == expected_variables &&
          $game_variables[16].encoding == expected_variables[16].encoding,
        "preset failure restores game variables and their string encoding"
      )
      assert(
        !Ironmon.instance_variable_defined?(:@preset_test_leaked_state),
        "preset failure removes transient runtime state"
      )
      assert(
        Ironmon.generation_error_message ==
          "injected base-stat preparation failure",
        "preset failure retains its actionable error"
      )
    ensure
      singleton.send(
        :alias_method, :prepare_base_stat_randomization,
        :preset_test_original_prepare_base_stat_randomization
      )
      singleton.send(
        :remove_method, :preset_test_original_prepare_base_stat_randomization
      )
      Ironmon.suspend_ability_randomization
      Ironmon.suspend_base_stat_randomization
      Ironmon.suspend_evolution_randomization
      Ironmon.suspend_move_access_randomization
      Ironmon.suspend_item_randomization
      Ironmon.reset_species_generator_cache
      Ironmon.reset_player_fusion_mapper_cache
      Ironmon.instance_variable_set(
        :@custom_fusion_pool_service, original_pool_service
      )
      $PokemonGlobal = original_global
      $game_switches = original_switches
      $game_variables = original_variables
    end
  end

  def self.run
    fingerprint = Ironmon.tracker_compatibility_fingerprint(
      compatibility_fixture
    )
    assert(
      fingerprint ==
        "c7260fe773407fb1764218e81494c95301d56d3ce0aa8b0c85fd2faddcf25b6d",
      "bundled runtime matches the tracker compatibility golden vector: " +
        fingerprint.to_s
    )
    ledger = {
      "current_attempt" => { "result" => "active", "attempt_number" => 4 },
      "attempts_abandoned" => 2,
      "last_completed_attempt" => nil,
      "last_completed_recipe" => nil
    }
    staged = Ironmon.stage_seed_import_ledger(ledger, { "result" => "abandoned" })
    assert(ledger["current_attempt"]["result"] == "active", "ledger staging is nonmutating")
    assert(staged["current_attempt"]["result"] == "abandoned", "staged attempt is abandoned")
    assert(staged["attempts_abandoned"] == 3, "staged abandonment is counted once")
    test_explicit_export
    test_strict_request_shapes
    test_transaction(true)
    test_transaction(false)
    test_preset_failure_rollback
    test_repeated_import_determinism
    test_player_fusion_profile_versions
    test_isolated_player_fusion_pool
    test_adaptive_player_fusion_steps
    test_player_fusion_repair_chain_order
    test_adaptive_player_fusion_full_span_failure
    test_player_fusion_reverse_materials
    test_recipe_backed_gameplay_paths
    File.binwrite(OUTPUT_PATH, "seeded-run import runtime tests passed\n#{@eligibility_sample}\n")
  rescue Exception => exception
    File.binwrite(
      OUTPUT_PATH,
      "#{exception.class}: #{exception.message}\n#{exception.backtrace.join("\n")}\n"
    )
    raise
  end
end

IronmonSeededRunImportRuntimeTests.run
