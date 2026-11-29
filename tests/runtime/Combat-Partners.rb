module IronmonCombatPartnerTests
  def self.assert(value, message)
    raise "Combat partner test: #{message}" unless value
  end

  def self.possible?(rows, cap, soft)
    return true if rows.empty?
    first = rows.first
    rows.drop(1).each_with_index do |other, index|
      next if (first[1] - other[1]).abs > cap
      next unless soft ? first[2] != other[2] : (first[2] & other[2]).zero?
      rest = rows.drop(1)
      rest.delete_at(index)
      return true if possible?(rest, cap, soft)
    end
    false
  end

  def self.run
    test_reset_pool_validation
    test_reset_preparation
    test_opening_menu_slices
    test_resumable_matching
    test_ordered_contractions
    test_indexed_neighbors
    test_encounter_disclosure
    test_archived_trainer_partner
    matcher = Ironmon::CombatPartnerMatcher
    rows = [[1, 330, 1], [2, 330, 3]]
    solution = matcher.new(rows, 42)
    assert(solution.generate == {1 => 2, 2 => 1} && solution.shared_types_allowed &&
      solution.gap == 40, "the shared-type tier restarts at forty and permits mono/dual")
    solution = matcher.new([[1, 200, 1], [2, 311, 3]], 42)
    assert(solution.generate[1] == 2 && solution.gap == 111, "fallback reaches the full BST spread")
    [rows.take(1), [[1, 300, 3], [2, 300, 3]]].each do |impossible|
      begin
        matcher.new(impossible, 1).generate
        raise "Impossible or odd partner pool was accepted."
      rescue Ironmon::CombatPartnerGenerationError
      end
    end
    random = Random.new(9173)
    90.times do |trial|
      count = 2 * (2 + random.rand(4))
      small = Array.new(count) { |i| [i + 1, 220 + random.rand(120), [1, 2, 3, 4, 5, 6][random.rand(6)]] }
      spread = small.map { |row| row[1] }.max - small.map { |row| row[1] }.min
      tiers = [[false, 70], [true, spread]].flat_map do |soft, maximum|
        cap = 40
        result = [[cap, soft]]
        while cap < maximum
          cap = [cap + 10, maximum].min
          result << [cap, soft]
        end
        result
      end
      expected = tiers.find { |cap, soft| possible?(small, cap, soft) }
      result = matcher.new(small, trial)
      begin
        map = result.generate
        assert(expected && [result.gap, result.shared_types_allowed] == expected, "tier disagrees with exhaustive search on #{trial}")
        assert(map.keys.sort == small.map(&:first) && map.all? { |a, b| a != b && map[b] == a }, "reciprocity")
        assert(map == matcher.new(small.reverse, trial).generate, "source enumeration ordering")
      rescue Ironmon::CombatPartnerGenerationError
        assert(expected.nil?, "rejected a feasible assignment on #{trial}")
      end
    end
  end

  def self.test_ordered_contractions
    edges = [[1, 5, 9, 3, 2], [0, 5, 2], [9, 8, 3, 1, 7, 0], [6, 2, 0], [6],
             [1, 0, 6], [3, 7, 4, 5], [6, 8, 2], [2, 7], [2, 0]]
    partners = [5, 2, 1, 6, nil, 0, 3, nil, nil, nil]
    neighbors = proc { |vertex, _forest, &visit| edges.fetch(vertex).each(&visit) }
    completed = Ironmon::CombatPartnerAugmenter.new(partners, neighbors, nil).complete
    assert(completed && partners == [9, 5, 3, 2, 6, 1, 4, 8, 7, 0],
      "contracted blossoms retain the version 1 partner choice when several perfect matchings are possible")
  end

  def self.test_indexed_neighbors
    rows = Array.new(130) { |i| [i, 200 + i, [1, 2, 4, 3, 5, 6][i % 6]] }
    matcher = Ironmon::CombatPartnerMatcher.new(rows, 19)
    matcher.instance_variable_set(:@gap, 40)
    matcher.send(:bounds)
    members = [1, 2, 6, 30, 31, 32, 40, 59, 63, 64, 65, 73, 95, 96, 129]
    words = Hash.new(0)
    members.each { |i| words[i / 32] |= 1 << (i % 32) }
    forest = Object.new
    forest.define_singleton_method(:contracted_word) { |_vertex, word| words[word] }
    [false, true].each do |soft|
      matcher.instance_variable_set(:@shared_types_allowed, soft)
      rows.each_index do |i|
        expected = matcher.to_enum(:each_neighbor, i).reject { |j| members.include?(j) }
        actual = matcher.to_enum(:each_augmenting_neighbor, i, forest).to_a
        assert(actual == expected, "indexed neighbor order at #{i} matches the version 1 edges across word and BST boundaries")
      end
    end
  end

  def self.test_reset_pool_validation
    partners = Ironmon::CombatPartners
    original = partners.method(:generation_inputs)
    validated = partners.instance_variable_get(:@validated_profiles)
    partners.instance_variable_set(:@validated_profiles, nil)
    masks = []
    partners.define_singleton_method(:generation_inputs) do |_seed, _checkpoint|
      normal = masks.map { |mask| [0, 0, mask] }
      [nil, nil, [], [], {}, normal, []]
    end
    [[1, 1, 3, 3], [1, 1, 1, 3], [1, 2, 3], [], [3, 5, 6, 3, 5, 6]].each_with_index do |sample, i|
      masks.replace(sample)
      profile = "reset-test-#{i}"
      begin
        partners.validate_reset_pool(42, profile)
      rescue Ironmon::CombatPartnerGenerationError
        # A rejected pool must never authorize deferring generation.
      end
      rows = sample.each_with_index.map { |mask, index| [index, 300, mask] }
      assert(!!partners.validated_pool?(42, profile) == possible?(rows, 0, true),
        "reset validation agrees with exhaustive reciprocal matching for #{sample.inspect}")
    end
  ensure
    partners.define_singleton_method(:generation_inputs, original)
    partners.instance_variable_set(:@validated_profiles, validated)
  end

  def self.test_reset_preparation
    partners = Ironmon::CombatPartners
    generate = partners.method(:generate)
    read = partners.method(:read_cache)
    write = partners.method(:write_cache)
    tables = partners.instance_variable_get(:@tables)
    validated = partners.instance_variable_get(:@validated_profiles)
    opening = partners.instance_variable_get(:@opening_preparation)
    partners.instance_variable_set(:@tables, {})
    partners.instance_variable_set(:@validated_profiles, {})
    partners.instance_variable_set(:@opening_preparation, nil)
    draw = partners.method(:random_reset_seed)
    context = Ironmon.method(:with_generation_profile)
    clock = Ironmon.method(:tracker_uptime_seconds)
    now, completed = 0.0, []
    Ironmon.define_singleton_method(:tracker_uptime_seconds) { now }
    profile = "a" * 64
    Ironmon.define_singleton_method(:with_generation_profile) do |requested, &prepare|
      raise "Reset used a different generation profile" unless requested == profile
      prepare.call
    end
    next_seeds = [43, 44, 45, 46]
    partners.define_singleton_method(:random_reset_seed) { |_previous| next_seeds.shift }
    four_band_key = Digest::SHA256.digest([partners::RULES_VERSION, 43, profile].join("|"))
    cache = { four_band_key => [0, 0, 0] }
    partners.define_singleton_method(:read_cache) { |signature| cache[signature] }
    partners.define_singleton_method(:write_cache) { |signature, mapping| cache[signature] = mapping }
    partners.define_singleton_method(:generate) do |seed, checkpoint|
      8.times do |step|
        now += 0.001
        completed << [seed, step]
        checkpoint.call
      end
      [0, 2, 1]
    end
    partners.prepare_reset(42, profile)
    partners.prepare_reset(42, profile)
    assert(partners.prepared_reset_seed(42, profile) == 43, "the rescue and rival share the next reset reservation")
    assert(!partners.prepared_reset_seed(50, profile) && !partners.prepared_reset_seed(42, "other"), "preparation is scoped to the old seed and destination profile")
    assert(completed.empty?, "reserving a seed does no work on the calling frame")
    assert(!partners.validated_pool?(43, profile), "an unverified pool must still validate during the reset transaction")
    partners.advance_reset_preparation
    partial = completed.length
    assert(partial.between?(1, 7), "the first idle slice yields with the job partly complete")
    100.times { partners.advance_reset_preparation }
    assert(completed.length == partial, "fast game updates cannot multiply the real-time budget")
    progress = 0
    mapping = partners.table(43, profile, partners::RULES_VERSION, proc { progress += 1 })
    assert(mapping == [0, 2, 1] && progress > 0, "reset resumes partial work while pumping its loading screen")
    assert(partners.validated_pool?(43, profile) && !partners.validated_pool?(44, profile) && !partners.validated_pool?(43, "other"),
      "only the seed, profile and rules with a completed matching qualify for deferred reset preparation")
    assert(completed == (0...8).map { |index| [43, index] }, "reset consumes every work unit exactly once")
    partners.discard_reset_preparation
    assert(!partners.prepared_reset_seed(42, profile), "the committed reset releases its reservation")
    partners.prepare_reset(42, profile)
    assert(partners.prepared_reset_seed(42, profile) == 44, "reloading the original seed allows a fresh reset")
    8.times { now += 0.1; partners.advance_reset_preparation }
    partners.discard_unfinished_reset_preparation
    assert(partners.table(44, profile, partners::RULES_VERSION, nil) == [0, 2, 1] && completed.length == 16,
      "a fully warmed next seed also reuses its table")
    partners.prepare_reset(44, profile)
    partners.advance_reset_preparation
    partners.discard_unfinished_reset_preparation
    now += 0.1
    count = completed.length
    partners.advance_reset_preparation
    assert(partners.prepared_reset_seed(44, profile) == 45 && completed.length == count,
      "a rival victory releases unfinished work while preserving the future reset seed")
    partners.prepare_reset(44, profile)
    now += 0.1
    partners.advance_reset_preparation
    count = completed.length
    partners.commit_opening_preparation(45, profile)
    partners.discard_reset_preparation
    assert(completed.length == count && partners.opening_preparation?(45, profile) &&
      !partners.prepared_reset_seed(44, profile), "committing an opening loss transfers partial work without draining it")
    assert(!partners.advance_opening_preparation(45, "other") && !partners.advance_opening_preparation(44, profile),
      "a different run or profile cannot advance the committed job")
    partners.prepare_reset(45, profile)
    6.times { now += 0.1; partners.advance_opening_preparation(45, profile) }
    assert(!partners.opening_preparation?(45, profile) && partners.prepared_reset_seed(45, profile) == 46,
      "the active table completes independently of the next reset reservation")
    assert(partners.table(45, profile, partners::RULES_VERSION, nil) == [0, 2, 1] &&
      completed.drop(count).length < 8, "interactive frames finish the partially prepared table without restarting its generator")
    partners.commit_opening_preparation(77, profile)
    partners.advance_opening_preparation(77, profile, true)
    assert(!partners.opening_preparation?(77, profile) &&
      completed.count { |seed, _| seed == 77 } == 8, "an immediate loss without speculative work prepares the committed seed")
    writes = 0
    partners.define_singleton_method(:write_cache) { |_signature, _mapping| writes += 1 }
    partners.commit_opening_preparation(78, profile)
    lookup = partners.table(78, profile, partners::RULES_VERSION, proc {
      partners.advance_opening_preparation(78, profile, true)
    })
    assert(lookup == [0, 2, 1] && writes == 1 && completed.count { |seed, _| seed == 78 } == 8,
      "map, starter and diagnostic lookup share one generator and one cache publication across a yield")
  ensure
    partners.discard_reset_preparation
    partners.instance_variable_set(:@tables, tables)
    partners.instance_variable_set(:@validated_profiles, validated)
    partners.instance_variable_set(:@opening_preparation, opening)
    partners.define_singleton_method(:generate, generate)
    partners.define_singleton_method(:read_cache, read)
    partners.define_singleton_method(:write_cache, write)
    partners.define_singleton_method(:random_reset_seed, draw)
    Ironmon.define_singleton_method(:with_generation_profile, context)
    Ironmon.define_singleton_method(:tracker_uptime_seconds, clock)
  end

  def self.test_opening_menu_slices
    advance = Ironmon.method(:advance_opening_reset_preparation)
    state = [:@tracker_starter_selection, :@tracker_battle_command, :@opening_battle_presentation]
    old = state.map { |key| Ironmon.instance_variable_get(key) }
    state.each { |key| Ironmon.instance_variable_set(key, nil) }
    calls = 0
    Ironmon.define_singleton_method(:advance_opening_reset_preparation) { calls += 1 }
    Ironmon.instance_variable_set(:@tracker_starter_selection, { :accepting => true })
    Ironmon.advance_opening_menu_reset_preparation
    assert(calls == 1, "a controllable starter menu can warm the next seed")
    Ironmon.instance_variable_set(:@tracker_starter_selection, nil)
    Ironmon.with_opening_battle_presentation(true) do
      20.times { Ironmon.advance_opening_menu_reset_preparation }
      assert(calls == 1, "the encounter transition and send-out frames do no reset work")
      Ironmon.instance_variable_set(:@tracker_battle_command, {})
      Ironmon.advance_opening_menu_reset_preparation
      assert(calls == 2, "the opening battle command menu resumes preparation")
      Ironmon::SpeedTransitions.with_visual_speed { Ironmon.advance_opening_menu_reset_preparation }
      assert(calls == 2, "a visual transition suppresses even a still-visible command menu")
    end
    Ironmon.advance_opening_menu_reset_preparation
    assert(calls == 2, "later battles do no speculative reset work")
  ensure
    Ironmon.define_singleton_method(:advance_opening_reset_preparation, advance)
    state.each_with_index { |key, i| Ironmon.instance_variable_set(key, old[i]) }
  end

  def self.test_resumable_matching
    rows = Array.new(2048) { |i| [i + 1, 300 + i / 1024, 1 << (i % 4)] }
    expected = Ironmon::CombatPartnerMatcher.new(rows, 42).generate
    steps = 0
    job = Fiber.new { Ironmon::CombatPartnerMatcher.new(rows, 42, proc { steps += 1; Fiber.yield }).generate }
    generated = job.resume
    generated = job.resume while job.alive?
    assert(steps > 20 && generated == expected, "yielding inside both large sorts preserves the seeded partner table")
  end

  def self.test_archived_trainer_partner
    original_global = $PokemonGlobal
    original_profile = Ironmon.instance_variable_get(:@current_generation_profile)
    original_rosters = Ironmon.instance_variable_get(:@run_fusion_rosters)
    original_tables = Ironmon::CombatPartners.instance_variable_get(:@tables)
    $PokemonGlobal = PokemonGlobalMetadata.new
    $PokemonGlobal.ironmon_seed = 17
    # The smoke host has compiled game species but no generated Ironmon catalogues.
    Ironmon.instance_variable_set(:@current_generation_profile, { "profile_id" => "a" * 64 }) unless original_profile
    profile = Ironmon.current_generation_profile_id
    recipe = { "seed" => 42, "generation_profile_id" => profile }
    anchor, partner, active_only = [:B159H21, :B235H3, :B1H4].map { |id| Ironmon::CombatPartners.number(id) }
    Ironmon.instance_variable_set(:@run_fusion_rosters, {
      [profile, 17] => [active_only], [profile, 42] => [anchor, partner]
    })
    Ironmon::CombatPartners.instance_variable_set(:@tables, {
      [Ironmon::CombatPartners::RULES_VERSION, 42, profile] => { anchor => partner, partner => anchor }
    })
    assert(Ironmon.tracker_area_trainer_partner(:B159H21, recipe) == :B235H3,
      "a fused trainer keeps its archived partner while a different seed is loaded")
    assert(Ironmon.tracker_area_trainer_partner(:B1H4, recipe).nil?,
      "the loaded seed cannot add a trainer partner to an ineligible archived fusion")
  ensure
    $PokemonGlobal = original_global
    Ironmon.instance_variable_set(:@current_generation_profile, original_profile)
    Ironmon.instance_variable_set(:@run_fusion_rosters, original_rosters)
    Ironmon::CombatPartners.instance_variable_set(:@tables, original_tables)
  end

  def self.test_encounter_disclosure
    config = Ironmon::Configuration
    recipe = { "configuration" => { "schema_version" => config::DOUBLES_SCHEMA_VERSION, "run_format" => config::DOUBLES_FORMAT } }
    identities = ["PIKACHU:0", nil, "PIKACHU:0"]
    original = Ironmon.method(:tracker_lookup_combat_partner)
    connection = Ironmon.method(:tracker_connection)
    original_global = $PokemonGlobal
    $PokemonGlobal = PokemonGlobalMetadata.new
    $PokemonGlobal.ironmon_run_id = "area-catch"
    recipe.merge!("active_run" => true, "run_id" => "area-catch")
    access = []
    policy = Object.new
    policy.define_singleton_method(:diagnostic_capabilities?) { |*requested| (requested - access).empty? }
    Ironmon.define_singleton_method(:tracker_connection) { policy }
    Ironmon.define_singleton_method(:tracker_lookup_combat_partner) { |species, _recipe| { "species_name" => species.name } }
    assert(Ironmon.tracker_area_catch_partners(identities, recipe, true, false).empty?, "world encounter access alone conceals partners")
    access << "pokemon.all_active" << "pokemon.overview"
    assert(Ironmon.tracker_area_catch_partners(identities, recipe, false, false).empty?, "a discovered encounter alone conceals its partner")
    assert(Ironmon.tracker_area_catch_partners(identities, recipe, true, false).keys == ["PIKACHU:0"], "a full-access page reveals its disclosed species")
    access.clear
    assert(Ironmon.tracker_area_catch_partners(identities, recipe, true, true).keys == ["PIKACHU:0"], "an archived page reconstructs partners")
    assert(Ironmon.tracker_area_catch_partners(identities, recipe, false, false).empty?, "previewing a partner never records a catch")
    Ironmon.pivot_state.record_caught_pair(:PIKACHU, :EEVEE)
    both = Ironmon.tracker_area_catch_partners(["PIKACHU:0", "EEVEE:0", "CHINGLING:0"], recipe, false, false)
    assert(both.transform_values { |partner| partner["species_id"] } == { "PIKACHU:0" => "EEVEE:0", "EEVEE:0" => "PIKACHU:0" },
      "ordinary lookup reveals both directions of a retained catch, and no independently discovered relationship")
    assert(Ironmon.tracker_area_catch_partners(identities, recipe.merge("run_id" => "other"), false, false).empty?, "a different active run has no capture evidence")
    Ironmon.reset_pivot_state
    assert(Ironmon.tracker_area_catch_partners(identities, recipe, false, false).empty?, "reset discards catch disclosures")
    assert(Ironmon.tracker_area_catch_partners(identities, {}, true, true).empty?, "legacy singles omit partners")
  ensure
    $PokemonGlobal = original_global
    Ironmon.define_singleton_method(:tracker_lookup_combat_partner, original)
    Ironmon.define_singleton_method(:tracker_connection, connection)
  end
end

IronmonCombatPartnerTests.run
