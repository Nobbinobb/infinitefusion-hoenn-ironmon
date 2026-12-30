# Exercises the real engine's input, Pokémon, nickname views and asynchronous state transitions.
module IronmonNicknameTests
  class Connection
    attr_reader :nickname_settings, :requests, :completed

    def initialize(settings)
      @nickname_settings = {
        "provider" => "Breakfast Club", "online" => true, "generation" => 1,
        "automatic_request" => true, "individual_rerolls" => true, "memory" => "ask",
        "attempts" => 2, "response_seconds" => 5, "review_seconds" => 0
      }.merge(settings)
      @requests = []
      @completed = []
      @results = {}
    end

    def request_nicknames(context, targets)
      @requests << [context, targets]
      @requests.size.to_s
    end

    def suggest(*names)
      values = @requests.last.last.zip(names).map do |slot, name|
        { "slot" => slot, "value" => name, "raw" => name, "saved" => false }
      end
      @results[@requests.size.to_s] = { "status" => "suggested", "names" => values }
    end

    def nickname_result(id)
      @results.delete(id)
    end

    def finish_nicknames(id, status, edits = [])
      @completed << [id, status, edits]
    end
  end

  def self.assert(value, message)
    raise "Nickname test failed: #{message}" unless value
  end

  def self.start(count = 2, settings = {})
    @members = [:PIKACHU, :EEVEE].first(count).map { |species| Pokemon.new(species, 12) }
    @connection = Connection.new(settings)
    @session = Ironmon::Nicknames::Session.new(@members, @connection, @connection.nickname_settings)
    @session.start
  end

  def self.reply(*names)
    @connection.suggest(*names)
    @session.update
  end

  def self.press(*actions)
    actions.each { |action| @session.handle(action) }
  end

  def self.test_doubles
    start
    context, targets = @connection.requests.first
    assert(targets == [1, 2] && context.map { |r| r["slot"] } == targets, "one paired request")
    assert(context.none? { |r| r.key?("moves") || r.key?("ability") || r.key?("components") }, "limited context")
    reply("Toast", "Jam")
    press(:edit, :apply)
    @session.editor.insert("Maple")
    press(:reroll)
    assert(@session.view == :remember && @members.none?(&:nicknamed?), "correction is provisional")
    press(:apply, :reroll, :edit)
    assert(@connection.requests.last == [context, [2]], "single reroll still includes pair context")
    reply("Syrup")
    assert(@session.drafts.map(&:value) == ["Maple", "Syrup"], "unaffected draft kept")
    press(:apply)
    assert(@members.map(&:name) == ["Maple", "Syrup"], "atomic application")
    assert(@connection.completed.map { |r| r[1] } == %w[rerolled applied applied], "per-request settlement")
    assert(@connection.completed[1][2] == [{"slot"=>1, "value"=>"Maple", "remember"=>true}], "exact stored correction")
    start(2, "individual_rerolls" => false)
    reply("Toast", "Jam")
    press(:reroll)
    assert(@session.view == :waiting && @connection.requests.last[1] == [1, 2], "pair reroll only")
    @connection.nickname_settings["online"] = false
    @session.update
    assert(@session.view == :review && @session.drafts.map(&:value) == ["Toast", "Jam"], "lost reroll keeps drafts")
    press(:skip)
    assert(@members.none?(&:nicknamed?), "skip leaves both untouched")
  end

  def self.test_decisions
    start(1, "automatic_request" => false, "automatic_apply" => true)
    assert(@session.view == :ask && @connection.requests.empty?, "request needs permission")
    press(:apply)
    reply("Toast")
    assert(@members.first.name == "Toast" && @session.view == :closed, "automatic application")
    start(2, "reject_invalid" => true, "skip_if_unavailable" => true)
    reply("Toast", "Jam#")
    assert(@connection.requests.length == 2, "invalid response retries")
    reply("Toast", "CaptainThunderPaws")
    assert(@session.view == :closed && @members.none?(&:nicknamed?), "retry limit skips both")
    start(1, "memory" => "invalid_only", "automatic_apply" => true)
    reply("A#")
    press(:apply)
    assert(@session.view == :review, "cannot auto-apply or confirm invalid data")
    press(:edit)
    @session.editor.insert("Éclair")
    press(:reroll, :apply)
    assert(@members.first.name == "Éclair" && @connection.completed.last[2].first["remember"], "invalid correction learned")
    start(2, "online" => false)
    press(:edit, :apply)
    @session.editor.insert("Manual")
    press(:reroll, :skip, :apply)
    assert(@session.view == :review && @members.none?(&:nicknamed?), "no partial manual application")
    start(1, "review_seconds" => 1)
    reply("Jam")
    @session.instance_variable_set(:@deadline, 0)
    @session.update
    assert(@session.view == :closed && !@members.first.nicknamed?, "review expiry")
    start(1, "attempts" => 1)
    @connection.suggest("Too late")
    @session.instance_variable_set(:@deadline, 0)
    @session.update
    assert(@session.view == :review && @connection.completed.first[1] == "timeout", "timeout to manual")
    assert(@session.drafts.first.value.empty?, "queued reply past the deadline ignored")
    start
    press(:edit)
    reply("Late", "Reply")
    assert(@session.view == :editor && @session.drafts.all? { |d| d.value.empty? }, "late reply ignored")
  end

  def self.test_edit_conflicts
    start(1, "memory" => "invalid_only", "use_replacements" => false)
    reply("Bad#")
    @session.drafts[0].prior = "Saved"
    press(:edit)
    @session.editor.insert("Maple")
    press(:reroll)
    assert(@session.view == :remember, "paused replacements still require confirmation before overwrite")
    press(:edit, :apply)
    assert(!@connection.completed.last[2].first["remember"], "just once protects saved edits")
    start(2, "memory" => "invalid_only")
    reply("Bad#", "Bad#")
    press(:edit, :apply)
    @session.editor.insert("Maple")
    press(:reroll, :edit, :edit)
    @session.editor.insert("Syrup")
    press(:reroll)
    assert(@session.view == :remember && @session.pending_edit == "Maple", "pending change is shown before replacement")
    press(:apply, :apply)
    assert(@connection.completed.last[2].map { |r| r["remember"] } == [false, true], "one rule per original")
  end

  def self.test_typing
    editor = Ironmon::Nicknames::Editor.new("Toast")
    editor.insert("aBxYeR")
    editor.move_cursor(-1)
    editor.erase
    editor.insert("é")
    assert(editor.text == "aBxYéR", "printable shortcuts insert literal text and cursor can edit")
    editor.navigate(0, -1)
    editor.choose
    editor.navigate(0, 1)
    editor.navigate(-1, 0)
    editor.choose
    assert(editor.text == "aBxYéqR", "controller and keyboard share the same caret")
    assert(!Ironmon::Nicknames::Editor.problem("W" * 16, "Eevee"), "maximum length")
    ["", " ", " Bob", "W" * 17, "bad#", "Eevee"].each do |name|
      assert(Ironmon::Nicknames::Editor.problem(name, "Eevee"), "invalid input #{name}")
    end
  end

  def self.frame(scene, device, actions, text = "", key = nil, context = nil)
    @typed = text
    @key = key
    Ironmon.receive_tracker_controls({
      "enabled" => true, "managed" => Ironmon::TRACKER_CONTROL_KEYS.keys, "pressed" => actions,
      "nickname_device" => device, "nickname_context" => context || Ironmon.instance_variable_get(:@nickname_control_context)
    })
    Input.update
    scene.advance
    # mkxp applies SDL text input changes on its event thread.
    deadline = Process.clock_gettime(Process::CLOCK_MONOTONIC) + 1
    until Input.text_input == (@session.view == :editor)
      break if Process.clock_gettime(Process::CLOCK_MONOTONIC) >= deadline
      Graphics.ironmon_runtime_hooks_original_update
      sleep(0.001)
    end
  end

  def self.test_editor_input
    start(1, "memory" => "never")
    reply("Toast")
    scene = Ironmon::Nicknames::Scene.new(@session)
    originals = [:raw_key_states, :gets, :triggerex?, :repeatex?].to_h { |key| [key, Input.method(key)] }
    keys = Input.raw_key_states.map { false }
    Input.define_singleton_method(:raw_key_states) { keys }
    test = self
    Input.define_singleton_method(:gets) { test.instance_variable_get(:@typed) }
    Input.define_singleton_method(:triggerex?) { |key| key == test.instance_variable_get(:@key) }
    Input.define_singleton_method(:repeatex?) { |_key| false }
    Ironmon.with_nickname_controls do
      keys[8] = true
      frame(scene, "keyboard", ["nickname_edit"], "e")
      assert(@session.view == :editor && Input.text_input, "editor enables native keyboard input")
      frame(scene, "keyboard", ["nickname_edit"], "e")
      assert(@session.editor.text == "Toast", "held opening shortcut cannot overwrite selection")
      keys[8] = false
      frame(scene, "keyboard", ["nickname_reroll"], "eRaBX")
      assert(@session.editor.text == "eRaBX", "printable actions only type")
      frame(scene, "playstation", ["nickname_apply"])
      assert(@session.editor.text == "eRaBXQ", "PlayStation can continue typing")
      frame(scene, "xbox", ["nickname_edit"])
      assert(@session.editor.text == "eRaBX", "Xbox can erase the last character")
      editor_context = Ironmon.instance_variable_get(:@nickname_control_context)
      frame(scene, "keyboard", ["nickname_apply"], "y", :RETURN)
      assert(!Input.text_input && @session.drafts.first.value == "eRaBXy", "Enter keeps the last character")
      frame(scene, "keyboard", ["nickname_apply"], "", nil, editor_context)
      assert(@session.view == :review && !@members.first.nicknamed?, "delayed Enter cannot apply")
      frame(scene, "keyboard", ["nickname_edit"])
      frame(scene, "keyboard", [], "Discard")
      frame(scene, "keyboard", ["nickname_skip"], "", :ESCAPE)
      assert(@session.view == :review && !Input.text_input, "Escape cancels just the active edit")
      frame(scene, "keyboard", ["nickname_apply"])
      assert(@session.view == :closed && @members.first.name == "eRaBXy", "separate Apply keeps the confirmed draft")
    end
  ensure
    Input.text_input = false
    originals&.each { |key, method| Input.define_singleton_method(key, method) }
    Ironmon.clear_tracker_controls
  end

  def self.test_prompt
    old_connection = Ironmon.instance_variable_get(:@tracker_connection)
    old_hooks = Ironmon.instance_variable_get(:@graphics_update_hooks)
    old_party = $Trainer.party
    old_prompt = $PokemonSystem.prompt_nicknames
    $Trainer.party = [:PIKACHU, :EEVEE].map { |species| Pokemon.new(species, 12) }
    connection = Connection.new("after_starter" => true, "after_pivot" => false)
    Ironmon.instance_variable_set(:@tracker_connection, connection)
    assert(!Ironmon::Nicknames.prompt($Trainer.party, :pivot), "disabled event retains the native flow")
    $PokemonSystem.prompt_nicknames = false
    Ironmon.prompt_runner_nicknames(:starter)
    assert(connection.requests.empty?, "master switch prevents automatic requests")
    $PokemonSystem.prompt_nicknames = true
    frames = 0
    # Keep Graphics.update and Input.update running, replacing only the external callbacks.
    Ironmon.instance_variable_set(:@graphics_update_hooks, [])
    Ironmon.register_graphics_update_hook(:test_naming, proc do
      frames += 1
      raise "Nickname scene did not close" if frames > 5
      connection.suggest("Toast", "Jam") if frames == 1
      Ironmon.receive_tracker_controls({
        "enabled" => true, "managed" => Ironmon::TRACKER_CONTROL_KEYS.keys, "pressed" => ["nickname_apply"],
        "nickname_context" => Ironmon.instance_variable_get(:@nickname_control_context), "nickname_device" => "xbox"
      })
    end)
    assert(Ironmon::Nicknames.prompt($Trainer.party, :starter), "native scene handled starter")
    assert(frames == 2 && $Trainer.party.map(&:name) == ["Toast", "Jam"], "a reply consumes its own frame before apply")
    assert(!Ironmon.nickname_controls_active? && connection.completed.length == 1, "scene releases controls and settles once")
  ensure
    Ironmon.instance_variable_set(:@tracker_connection, old_connection)
    Ironmon.instance_variable_set(:@graphics_update_hooks, old_hooks)
    Ironmon.clear_tracker_controls
    $Trainer.party = old_party
    $PokemonSystem.prompt_nicknames = old_prompt
  end

  def self.render
    # The disposable smoke host omits the large graphics tree. Only use these two native icons.
    path = "Graphics/Pokemon/Icons"
    game = [ENV["IRONMON_TEST_GAME_ROOT"], File.expand_path("../..", $ironmon_source_root)].compact.find do |root|
      %w[PIKACHU EEVEE].all? { |name| File.file?(File.join(root, path, "#{name}.png")) }
    end
    return unless game
    assets = Ironmon::Nicknames::Presentation::ASSETS
    ["Graphics/Pokemon", path, "Data/Ironmon", "Data/Ironmon/graphics", assets].each do |dir|
      Dir.mkdir(dir) unless Dir.exist?(dir)
    end
    %w[solo duo scape icons].each do |name|
      file = File.expand_path("../resources/nicknames/#{name}.png", $ironmon_source_root)
      File.binwrite("#{assets}/#{name}.png", File.binread(file))
    end
    %w[PIKACHU EEVEE].each do |name|
      file = "#{path}/#{name}.png"
      File.binwrite(file, File.binread(File.join(game, file))) unless File.file?(file)
    end
    test_prompt
    viewport = Viewport.new(0, 0, Graphics.width, Graphics.height)
    [1, 2].each do |count|
      start(count)
      reply(*%w[Toast Jam].first(count))
      display = Ironmon::Nicknames::Presentation.new(@session, viewport)
      begin
        [:xbox, :playstation, :keyboard].each do |device|
          Ironmon.instance_variable_set(:@nickname_control_device, device)
          display.render(device)
          display.bitmap.save_to_png(File.join($ironmon_smoke_output_root, "nickname-#{count}-#{device}.png"))
        end
        press(:edit)
        press(:edit) if count == 2
        [:keyboard, :xbox].each do |device|
          Ironmon.instance_variable_set(:@nickname_control_device, device)
          display.render(device)
          display.bitmap.save_to_png(File.join($ironmon_smoke_output_root, "typing-#{count}-#{device}.png"))
        end
        @session.editor.insert("Maple")
        press(:reroll)
        display.render(:xbox)
        display.bitmap.save_to_png(File.join($ironmon_smoke_output_root, "remember-#{count}.png"))
        press(:edit, :reroll)
        if count == 2
          display.render(:xbox)
          display.bitmap.save_to_png(File.join($ironmon_smoke_output_root, "reroll-target.png"))
          press(:apply)
        end
        display.render(:xbox)
        display.bitmap.save_to_png(File.join($ironmon_smoke_output_root, "waiting-#{count}.png"))
        reply("CaptainThunderPaws")
        display.render(:xbox)
        display.bitmap.save_to_png(File.join($ironmon_smoke_output_root, "invalid-#{count}.png"))
      ensure
        display.dispose
        @session.close
      end
    end
  ensure
    viewport&.dispose
  end

  def self.run
    prior = [$PokemonSystem, $PokemonGlobal, $Trainer, $PokemonTemp, $game_switches, $game_variables]
    device = Ironmon.instance_variable_get(:@nickname_control_device)
    $PokemonSystem = PokemonSystem.new
    $PokemonGlobal = PokemonGlobalMetadata.new
    $PokemonTemp = PokemonTemp.new
    $game_switches = Game_Switches.new
    $game_variables = Game_Variables.new
    $Trainer = Player.new("Names", :YOUNGSTER)
    test_typing
    test_doubles
    test_decisions
    test_edit_conflicts
    test_editor_input
    render
  ensure
    $PokemonSystem, $PokemonGlobal, $Trainer, $PokemonTemp, $game_switches, $game_variables = prior
    Ironmon.instance_variable_set(:@nickname_control_device, device)
  end
end

IronmonNicknameTests.run
