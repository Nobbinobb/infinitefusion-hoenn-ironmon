module IronmonPlayerFusionPacingTests
  def self.assert(condition, message)
    raise "Player-fusion pacing validation failed: #{message}" if !condition
  end

  def self.now
    return Process.clock_gettime(Process::CLOCK_MONOTONIC)
  end

  def self.with_runtime
    methods = [:player_fusion_preparation_uptime, :pivot_state, :player_fusion_generator_version]
    originals = methods.map { |name| [name, Ironmon.method(name)] }.to_h
    variables = [:player_fusion_mapper, :player_fusion_mapper_seed, :player_fusion_mapper_state_id,
      :player_fusion_mapper_version, :player_fusion_preparation_mapper, :player_fusion_preparation_seed,
      :player_fusion_preparation_state_id, :player_fusion_preparation_version,
      :player_fusion_preparation_fiber, :player_fusion_preparation_last_work_at]
    saved = variables.map { |name| [name, Ironmon.instance_variable_get("@#{name}")] }.to_h
    variables.each { |name| Ironmon.instance_variable_set("@#{name}", nil) }
    state = { :time => 100.0, :pivot => Ironmon::PivotState.new }
    Ironmon.define_singleton_method(:player_fusion_preparation_uptime) { state[:time] }
    Ironmon.define_singleton_method(:pivot_state) { state[:pivot] }
    Ironmon.define_singleton_method(:player_fusion_generator_version) { Ironmon::PlayerFusionMapper::SCHEMA_VERSION }
    yield state
  ensure
    originals.each { |name, callable| Ironmon.define_singleton_method(name, callable) } if originals
    saved.each { |name, value| Ironmon.instance_variable_set("@#{name}", value) } if saved
  end

  def self.install_test_fiber(state, duration = Ironmon::PLAYER_FUSION_PREPARATION_BUDGET_SECONDS)
    mapper = Object.new
    mapper.define_singleton_method(:preparation_stage) { :fusion_pool }
    mapper.define_singleton_method(:finish_cooperative_preparation) { self }
    mapper.define_singleton_method(:cancel_recipe_request) { state[:request_closed] = true }
    fiber = Fiber.new do
      20.times do
        state[:calls] = state.fetch(:calls, 0) + 1
        state[:time] += duration
        Fiber.yield
      end
    end
    Ironmon.instance_variable_set(:@player_fusion_preparation_mapper, mapper)
    Ironmon.instance_variable_set(:@player_fusion_preparation_fiber, fiber)
    Ironmon.instance_variable_set(:@player_fusion_preparation_seed, $PokemonGlobal ? $PokemonGlobal.ironmon_seed : 0)
    Ironmon.instance_variable_set(:@player_fusion_preparation_state_id, state[:pivot].object_id)
    Ironmon.instance_variable_set(:@player_fusion_preparation_version, Ironmon::PlayerFusionMapper::SCHEMA_VERSION)
    return mapper
  end

  def self.test_wall_clock_background
    with_runtime do |state|
      mapper = install_test_fiber(state)
      1_000.times { Ironmon.advance_player_fusion_pairing }
      assert(state[:calls] == 1, "a thousand accelerated logical updates share one background allowance")
      state[:time] += 0.016
      Ironmon.advance_player_fusion_pairing
      assert(state[:calls] == 1, "background work waits a full interval after finishing its slice")
      state[:time] += 0.001
      Ironmon.advance_player_fusion_pairing
      assert(state[:calls] == 2, "background work resumes at its next wall-clock opportunity")
      assert(Ironmon.player_fusion_mapper.equal?(mapper) && state[:calls] == 20 &&
        !Ironmon.instance_variable_get(:@player_fusion_preparation_fiber),
        "an explicit gameplay request completes and installs preparation immediately despite its background cooldown")
      assert(state[:pivot].fusion_mappings.empty? && state[:pivot].discovered_fusion_mappings.empty?,
        "background preparation does not create gameplay discoveries")
    end
    with_runtime do |state|
      install_test_fiber(state, 0.2)
      1_000.times { Ironmon.advance_player_fusion_pairing }
      assert(state[:calls] == 1, "an indivisible overrun cannot immediately repeat background work")
      state[:pivot] = Ironmon::PivotState.new
      state[:time] += 0.02
      Ironmon.advance_player_fusion_pairing
      assert(state[:calls] == 1 && state[:request_closed] && !Ironmon.instance_variable_get(:@player_fusion_preparation_fiber) &&
        !Ironmon.instance_variable_get(:@player_fusion_preparation_last_work_at),
        "a changed save context cancels stale work and clears its scheduler clock")
    end
  end

  def self.test_native_mapper
    started = now
    pool = Ironmon.custom_fusion_pool_numbers
    pool_ms = (now - started) * 1000
    seed = ENV.fetch("IRONMON_PLAYER_FUSION_SEED", "1187411801").to_i
    stat_generator = Ironmon::BaseStatGenerator.new(seed, Ironmon.base_stat_source_fingerprint)
    cold = Ironmon::PlayerFusionMapper.new(seed, pool, {}, {}, stat_generator,
      Ironmon::PlayerFusionMapper::SCHEMA_VERSION, proc { Fiber.yield })
    cold_fiber = Fiber.new { cold.prepare }
    started = now
    maximum = 0.0
    maximum_stage = nil
    stages = {}
    cold_resumes = 0
    while cold_fiber.alive?
      chunk_started = now
      cold_fiber.resume
      elapsed = now - chunk_started
      if elapsed > maximum
        maximum = elapsed
        maximum_stage = cold.preparation_stage.to_s
      end
      stages[cold.preparation_stage.to_s] = true
      cold_resumes += 1
      assert(now - started < 45, "the actual full-pool cold startup path completes every preparation phase")
    end
    cold_seconds = now - started
    install_started = now
    assert(cold.finish_cooperative_preparation.equal?(cold) && cold.pairing_prepared?,
      "the full cold mapper completes and installs its prepared result")
    install_ms = (now - install_started) * 1000
    table = cold.instance_variable_get(:@recipe_table)
    assert(table[:reverse].count { |id| id != 0 } == pool.length && !cold.recipe_species_ids.empty?,
      "the full reverse table covers the catalog and the playable roster has recipes")
    baseline = Ironmon::PlayerFusionMapper.new(seed, pool, {}, {}, stat_generator)
    baseline.prepare
    assert(baseline.recipe_species_ids == cold.recipe_species_ids &&
      baseline.species_pair(:BULBASAUR, :CHARMANDER) == cold.species_pair(:BULBASAUR, :CHARMANDER),
      "cooperative and foreground calculations give the same roster and oriented result")
    assert(maximum < 0.1, "no individual cold native pairing resume freezes gameplay (#{maximum}s, #{maximum_stage})")
    return { "seed" => seed, "identities" => pool.length, "pool_initialization_ms" => pool_ms,
      "cold_resumes" => cold_resumes,
      "cold_seconds" => cold_seconds, "maximum_resume_ms" => maximum * 1000,
      "installation_ms" => install_ms,
      "maximum_resume_stage" => maximum_stage, "stages" => stages.keys,
      "background_budget_ms" => Ironmon::PLAYER_FUSION_PREPARATION_BUDGET_SECONDS * 1000,
      "background_interval_ms" => Ironmon::PLAYER_FUSION_PREPARATION_INTERVAL_SECONDS * 1000 }
  end

  def self.test_paused_recipe_reader
    background = Ironmon::PlayerFusionMapper.allocate
    background.define_singleton_method(:read_recipe_bytes) do |length|
      Fiber.yield
      super(length)
    end
    pending = Fiber.new { background.send(:request_recipe_table, "unknown format") }
    pending.resume
    assert(pending.alive?, "a background request can pause before reading the reply")
    foreground = Ironmon::PlayerFusionMapper.allocate
    begin
      foreground.send(:request_recipe_table, "unknown format")
      raise "The tracker accepted invalid recipe data."
    rescue Ironmon::PlayerFusionMapper::RecipeCatalogueError
      # The foreground request received its own reply while the first was paused.
    end
  ensure
    background.cancel_recipe_request if background
  end

  def self.test_recipe_wait_frame_owner
    mapper = Ironmon::PlayerFusionMapper.allocate
    mapper.instance_variable_set(:@recipe_deadline, now + 5.0)
    foreground = Fiber.current
    rendered = []
    updates = TracePoint.new(:call, :c_call) do |event|
      rendered << Fiber.current if event.method_id == :update && event.self.equal?(Graphics)
    end
    work = Fiber.new { mapper.send(:wait_for_recipe_io) }
    updates.enable do
      work.resume
      assert(work.alive? && rendered.empty?, "an archive recipe wait returns to the outer frame without drawing")
      work.resume
      assert(!work.alive?, "the outer game loop can resume the archive recipe wait")
      mapper.send(:wait_for_recipe_io)
    end
    assert(!rendered.empty? && rendered.all? { |fiber| fiber.equal?(foreground) },
      "a foreground recipe wait still updates native graphics on the game frame")
  end

  def self.run
    test_wall_clock_background
    test_recipe_wait_frame_owner
    test_paused_recipe_reader
    order = Ironmon::BaseStatGenerator::STAT_ORDER
    body = order.zip([45, 49, 49, 65, 65, 45]).to_h
    head = order.zip([125, 99, 80, 89, 92, 80]).to_h
    [[98, 65, 58, 80, 82, 56], [98, 65, 55, 86, 86, 48], [98, 65, 56, 84, 85, 50]].each_with_index do |expected, index|
      generator = Ironmon::BaseStatGenerator.new(1_187_411_801, nil, index + 1)
      assert(generator.fuse(body, head, 3456) == order.zip(expected).to_h &&
        generator.fusion_bst(body, head, 3456) == expected.inject(0, :+),
        "formula #{index + 1} preserves the seeded stat vector and its total")
    end
    profile_id = ENV["IRONMON_PLAYER_FUSION_PROFILE"]
    result = profile_id ? Ironmon.with_generation_profile(profile_id) { test_native_mapper } : test_native_mapper
    result["generation_profile_id"] = profile_id if profile_id
    output = $ironmon_speed_up_acceptance_output.to_s
    File.binwrite(File.join(output, "player-fusion-pacing.json"), Ironmon.tracker_json_generate(result)) if !output.empty?
    puts "Player-fusion pacing: bounded background work, reset cancellation, foreground completion and native pairing passed"
    puts Ironmon.tracker_json_generate(result)
  end
end

IronmonPlayerFusionPacingTests.run
