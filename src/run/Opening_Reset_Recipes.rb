module Ironmon
  class OpeningResetRecipes
    SLICE_SECONDS = 0.003
    SLICE_INTERVAL_SECONDS = 0.03

    attr_reader :seed

    def initialize(run_id, previous_seed, profile)
      @run_id, @profile = run_id, profile
      random = Random.new
      @seed = random.rand(2_147_483_647)
      @seed = random.rand(2_147_483_647) while @seed == previous_seed
      start
    end

    def matches?(run_id, profile)
      return @run_id == run_id && @profile == profile
    end

    def pending?
      return @fiber.alive?
    end

    def ready?
      return !!@roster
    end

    def advance_when_due
      now = StartupPreparation.now
      return if !@fiber.alive? || (@next_slice && now < @next_slice)
      @next_slice = now + SLICE_INTERVAL_SECONDS
      advance
    end

    def finish
      return if @roster
      start if @failure
      screen = StartupPreparation::Screen.new
      screen.open
      while @fiber.alive?
        advance
        StartupPreparation.pump_connection if screen.progress(nil)
      end
      raise @failure if @failure
    ensure
      screen.close if screen
    end

    def cancel
      @mapper&.cancel_recipe_request
    end

    private

    def start
      @failure = nil
      @fiber = Fiber.new do
        checkpoint = proc { Fiber.yield if StartupPreparation.now >= @deadline }
        Ironmon.run_fusion_roster(@seed, checkpoint) { |mapper| @mapper = mapper }
      end
    end

    def advance
      @deadline = StartupPreparation.now + SLICE_SECONDS
      @roster = Ironmon.with_generation_profile(@profile) { @fiber.resume }
      @mapper = nil if @roster
    rescue StandardError => error
      @failure = error
    end
  end

  def self.opening_reset_recipes(ready_only: false)
    return if experimental_doubles? || configuration.wild_policy == Configuration::POLICY_NORMAL_ONLY
    attempt = current_run_attempt
    return if !attempt
    profile = current_generation_profile_id
    run_id = attempt["run_id"]
    if @opening_reset_recipes&.matches?(run_id, profile)
      return if ready_only && !@opening_reset_recipes.ready?
      return @opening_reset_recipes
    end
    return if ready_only
    discard_opening_reset_recipes
    @opening_reset_recipes = OpeningResetRecipes.new(run_id, attempt["seed"], profile)
  end

  def self.discard_opening_reset_recipes
    @opening_reset_recipes&.cancel
    @opening_reset_recipes = nil
  end

  def self.advance_idle_reset_recipes
    return if @opening_reset_recipes && !@opening_reset_recipes.pending?
    return if experimental_doubles? || !tracker_active_run_preparation_ready?
    return if !tracker_obtainability_background_safe? || SpeedTransitions.active?
    advance_opening_reset_preparation
  end
end
