module IronmonPartnerMachineChecks
  def self.check_machine_pocket(move, other_move)
    pocket = PokemonBagScreen::POCKET_TM
    bag = PokemonBag.new
    bag.lastpocket = pocket
    bag.pockets[pocket].push([:TM01, 1], [:HM01, 1])
    state = Ironmon.partner_machine_state
    state[:stock] = {move.id => 2, other_move.id => 1}
    saved = Marshal.dump(bag.pockets)
    item_count = GameData::Item.keys.length
    view = Ironmon::PartnerMachineBag.new(bag)
    native, machines = view.pockets[pocket].partition { |item, _| item.is_a?(Symbol) }
    raise "Ordinary TM/HM rows changed" unless native == bag.pockets[pocket]
    raise "Expected one row per stocked PM" unless machines.map { |item, qty| [item.move, qty] } ==
      [move, other_move].sort_by(&:id_number).map { |entry| [entry.id, state[:stock][entry.id]] }
    item = machines.first.first
    raise "Native Bag cannot resolve PM display" unless GameData::Item.get(item).equal?(item) &&
      PokemonMartAdapter.new.getDisplayName(item).include?(GameData::Move.get(item.move).name)
    view.setChoice(pocket, 3)
    raise "Extended TM pocket cursor lost" unless view.getChoice(pocket) == 3
    raise "PMs leaked into inventory or item registry" unless Marshal.dump(bag.pockets) == saved &&
      GameData::Item.keys.size == item_count && !GameData::Item.keys.include?(item)
    raise "Machine filter choices differ from the stocked machine kinds" unless view.filter_kinds == [:tm, :hm, :am]
    view.filter_machines(:am)
    raise "PM filter included ordinary inventory" unless view.pockets[pocket] == machines
    view.filter_machines(:hm)
    raise "HM filter lost its native row" unless view.pockets[pocket] == [[:HM01, 1]]
    view.filter_machines(nil)
    view.sort_pocket_alphabetically
    view.refresh
    names = view.pockets[pocket].map { |row| GameData::Move.get(GameData::Item.get(row.first).move).real_name }
    raise "PM alphabetical sort did not include native machines" unless names == names.sort
    [:sort_pocket_by_move_type, :sort_pocket_by_tm_number].each do |method|
      view.public_send(method)
      view.refresh
      raise "PM sort moved a row into native storage" unless bag.pockets[pocket].all? { |row| row.first.is_a?(Symbol) }
    end
    view.filter_machines(:am)
    state[:stock].clear
    view.refresh
    raise "Last PM left an empty filter or stale row" unless view.pockets[pocket] == bag.pockets[pocket] &&
      view.getChoice(pocket) == 2 && view.machine_filter.nil? && view.filter_kinds.empty?
  end

  def self.check_sets(move)
    seed = $PokemonGlobal.ironmon_seed
    initial = Ironmon.adaptive_machine_sets_state[:starting_sets]
    raise "Expected five disjoint groups of four eligible moves" unless
      initial.map(&:length) == [4, 4, 4, 4, 4] && initial.flatten.uniq.length == 20 &&
      initial.flatten.all? { |id| Ironmon.safe_global_move?(GameData::Move.get(id)) }
    Ironmon.reset_partner_machines
    raise "Recreating the same seed changed its sets" unless Ironmon.adaptive_machine_sets_state[:sets] == initial
    $PokemonGlobal.ironmon_seed = seed + 1
    Ironmon.reset_partner_machines
    raise "Different seeds produced the same sets" if Ironmon.adaptive_machine_sets_state[:sets] == initial
    $PokemonGlobal.ironmon_seed = seed
    Ironmon.reset_partner_machines
    donor_moves = [:GROWL, move.id, :TACKLE]
    donor = Struct.new(:name, :moves).new("Donor", donor_moves.map { |id| Pokemon::Move.new(id) })
    raise "No offer was staged for a three-move pivot" unless Ironmon.stage_adaptive_machine_offer(donor, "acquisition/1")
    $PokemonGlobal.ironmon_partner_machines = Marshal.load(Marshal.dump(Ironmon.partner_machine_state))
    raise "Reload allowed a duplicate pivot offer" if Ironmon.stage_adaptive_machine_offer(donor, "acquisition/1")
    offer = Ironmon.adaptive_machine_sets_state[:pending_offers].first
    raise "Offer changed the donor's three moves or their slot order" unless
      offer[:moves] == donor_moves && offer[:donor_move_count] == 3
    raise "A pivot granted a machine before the Woods" unless Ironmon.partner_machine_state[:stock].empty?
    check_native_set_cursor(offer)
    raise "Set selection did not consume the offer" unless Ironmon.adaptive_machine_sets_state[:pending_offers].empty?
    raise "Set selection didn't save the donor's three moves" unless Ironmon.tracker_adaptive_machine_sets["sets"][1] == donor_moves
    raise "Set start was mutated by a replacement" unless Ironmon.adaptive_machine_sets_state[:starting_sets] == initial
    donor.moves = [Pokemon::Move.new(move.id)]
    Ironmon.stage_adaptive_machine_offer(donor, "acquisition/2")
    second = Ironmon.adaptive_machine_sets_state[:pending_offers].first
    raise "One-move offer added moves" unless second[:moves] == [move.id]
    Ironmon.replace_adaptive_machine_set(second, 0)
    Ironmon.stage_adaptive_machine_offer(donor, "acquisition/3")
    pending = Ironmon.adaptive_machine_sets_state[:pending_offers]
    raise "AM Sets closed before the Woods reward" if Ironmon.tracker_adaptive_machine_sets["reward_claimed"]
    raise "Woods claim failed" unless Ironmon.claim_woods_adaptive_machine_set(1)
    raise "Woods awarded the wrong moves" unless Ironmon.partner_machine_state[:stock] == offer[:moves].tally
    raise "Woods let the player claim twice" if Ironmon.claim_woods_adaptive_machine_set(1)
    raise "Woods claim retained a queued offer" unless Ironmon.adaptive_machine_sets_state[:pending_offers].empty?
    $PokemonGlobal.ironmon_partner_machines = Marshal.load(Marshal.dump(Ironmon.partner_machine_state.merge(:pending_offers => pending)))
    raise "Tracker lost the Woods claim after reload" unless Ironmon.tracker_adaptive_machine_sets["reward_claimed"]
    raise "A post-Woods pivot queued an AM swap" if Ironmon.stage_adaptive_machine_offer(donor, "acquisition/4")
    raise "An older save resumed an AM swap after claiming the reward" if Ironmon.resume_adaptive_machine_offer
    raise "An offer replaced an AM set after the claim" if Ironmon.replace_adaptive_machine_set(second, 1)
    archive = Ironmon.tracker_archived_adaptive_machine_sets
    raise "Archive lost the original set or an applied swap" unless archive["starting_sets"] == initial &&
      archive["replacements"].map { |entry| entry[:previous_moves] } == [initial[1], initial[0]] &&
      archive["final_sets"][0] == second[:moves] && archive["final_sets"][1] == offer[:moves]
    raise "Later pivots changed the awarded set" unless archive["reward"][:moves] == offer[:moves]
    Ironmon.reset_partner_machines
    raise "A fresh run kept its old Woods claim" if Ironmon.tracker_adaptive_machine_sets["reward_claimed"]
    raise "A fresh run could not stage an AM offer" unless Ironmon.stage_adaptive_machine_offer(donor, "acquisition/1")
  end

  def self.check_native_set_cursor(offer)
    singleton = Ironmon.singleton_class
    singleton.define_method(:pbMessage) do |_prompt, options, cancel|
      raise "Command menu lost the optional cancel choice" unless options.length == 6 && cancel == 6
      window = Window_CommandPokemonEx.new(options)
      begin
        choice = tracker_adaptive_machine_sets["choice"]
        result = request_adaptive_machine_selection({ "choice_id" => choice["id"], "set_index" => 1 }, ensure_tracker_run_id)
        raise "The game rejected the current menu selection" unless result["accepted"]
        window.update
        raise "Tracker selection did not reach the native cursor" unless window.index == 1
        window.index = 3
        window.update
        raise "Native navigation was not reflected in the tracker" unless tracker_adaptive_machine_sets["choice"]["set_index"] == 3
        raise "A stale menu could move the native cursor" if request_adaptive_machine_selection(
          { "choice_id" => "stale", "set_index" => 0 }, ensure_tracker_run_id
        )["accepted"]
        window.index = 1
      ensure
        window.dispose
      end
    end
    Ironmon.choose_adaptive_machine_set(:replace, "Choose", offer) { |slot| Ironmon.replace_adaptive_machine_set(offer, slot) }
    raise "Finished selection remained open in the tracker" if Ironmon.tracker_adaptive_machine_sets["choice"]
  ensure
    singleton.remove_method(:pbMessage)
  end

  def self.check_woods_map(singles, doubles)
    original_map = $game_map
    $PokemonGlobal.ironmon_configuration = singles
    map = load_data("Data/Map030.rxdata")
    raise "Singles received an AM story patch" if Ironmon.patch_woods_adaptive_machine_reward(30, map)
    $PokemonGlobal.ironmon_configuration = doubles
    commands = map.events[1].pages.flat_map(&:list)
    raise "Woods handoff was not patched" unless Ironmon.patch_woods_adaptive_machine_reward(30, map)
    index = commands.index { |command| command.parameters[0] == Ironmon::AM_WOODS_ITEM_SCRIPT }
    updated = map.events[1].pages.flat_map(&:list)
    raise "AM dialogue must follow the item grant before the Rustboro warning" unless index &&
      updated[index + 1].parameters[0] == Ironmon::AM_WOODS_SCRIPT &&
      updated[(index + 2)..-1].any? { |command| command.parameters[0].to_s.include?("Rustboro") }
    raise "Woods event was patched twice" if Ironmon.patch_woods_adaptive_machine_reward(30, map)
    singleton = Ironmon.singleton_class
    singleton.alias_method(:am_test_original_item_randomization, :item_randomization_active?)
    singleton.alias_method(:am_test_original_ground_reward, :resolve_ground_reward)
    singleton.define_method(:item_randomization_active?) { true }
    singleton.define_method(:resolve_ground_reward) do |item, slot|
      raise "Wrong source for the ordinary item reward" unless item == :GREATBALL && slot == "map:30|event:1"
      :POTION
    end
    singleton.define_method(:pbReceiveItem) do |item, quantity, _label, _music, randomize|
      raise "The native item handoff did not receive the randomized item" unless item == :POTION && quantity == 1 && !randomize
      true
    end
    raise "The randomized item handoff failed" unless Ironmon.receive_woods_adaptive_machine_item
    $game_map = Struct.new(:map_id).new(30)
    Ironmon.reset_partner_machines
    expected_moves = [:GROWL, :THUNDERWAVE, :TACKLE]
    donor = Struct.new(:name, :moves).new("Donor", expected_moves.map { |id| Pokemon::Move.new(id) })
    Ironmon.stage_adaptive_machine_offer(donor, "acquisition/woods")
    offer = Ironmon.adaptive_machine_sets_state[:pending_offers].first
    Ironmon.replace_adaptive_machine_set(offer, 2)
    lines = []
    singleton.define_method(:pbMessage) do |message, choices = nil, cancel = nil|
      lines << message
      if choices
        raise "Woods reward did not require a set" unless choices.length == 5 && cancel == 0
        2
      end
    end
    raise "The Woods story did not award the selected set" unless Ironmon.run_woods_adaptive_machine_offer &&
      Ironmon.partner_machine_state[:stock] == expected_moves.tally && lines.last == "You received 3 Adaptive Machines!"
    raise "The Woods story repeated its award" if Ironmon.run_woods_adaptive_machine_offer
  ensure
    if singleton && singleton.method_defined?(:am_test_original_item_randomization)
      singleton.remove_method(:pbMessage) if singleton.instance_methods(false).include?(:pbMessage)
      singleton.remove_method(:pbReceiveItem)
      singleton.alias_method(:item_randomization_active?, :am_test_original_item_randomization)
      singleton.alias_method(:resolve_ground_reward, :am_test_original_ground_reward)
      singleton.remove_method(:am_test_original_item_randomization, :am_test_original_ground_reward)
    end
    $game_map = original_map
  end

  def self.run
    singles = Ironmon::Configuration.new
    config = Ironmon::Configuration
    doubles = config.new(:mixed, :mixed, :random_component, false, :mixed, config::DOUBLES_FORMAT)
    raise "Singles wire format changed" if singles.to_h.key?(:run_format) || singles.schema_version != 2
    legacy = singles.to_h.merge(:schema_version => 1)
    legacy.delete(:starter_policy)
    [doubles.to_h, singles.to_h, legacy].each do |rules|
      raise "Configuration changed on reload" unless config.from(rules).to_h == rules
      wire = rules.map { |key, value| [key.to_s, value.is_a?(Symbol) ? value.to_s : value] }.to_h
      raise "Seed rejected valid rules" if Ironmon.validate_seed_import_configuration(wire)
    end
    species = GameData::Species.get(:PIKACHU)
    move = GameData::Move.get(:THUNDERWAVE)
    first_move = GameData::Move.each { |entry| break entry if entry.id_number == 1 }
    [first_move, move].each do |machine_move|
      expected = sprintf("AM%02d", machine_move.id_number)
      raise "Bag PM number differs from its move ID" unless Ironmon.partner_machine_name(machine_move) == expected
      row = Ironmon.tracker_move_access_entry(machine_move.id, "partner_machine", 0, "Adaptive Machine")
      raise "Lookup PM number differs from the Bag" unless row["item_name"] == expected && row["item_id"].nil?
    end
    raise "Excluded move eligible" if Ironmon.partner_machine_compatible?(species, GameData::Move.get(:STRUGGLE), 20, "test")
    raise "Dark Void available to Pikachu" if Ironmon.partner_machine_compatible?(species, GameData::Move.get(:DARKVOID), 20, "test")
    results = (0...120).map { |seed| Ironmon.partner_machine_compatible?(species, move, seed, "test") }
    raise "Same-type PM v1 vectors changed" unless results.first(8) == [false, true, true, true, false, true, false, true]
    off_type = GameData::Move.get(:TACKLE)
    raise "Off-type PM v1 vectors changed" unless (0...8).map { |seed| Ironmon.partner_machine_compatible?(species, off_type, seed, "test") } ==
      [true, true, true, false, true, false, true, true]
    forward = GameData::Species.get(:B1H4)
    reverse = GameData::Species.get(:B4H1)
    orientations_differ = (0...32).any? do |seed|
      Ironmon.partner_machine_compatible?(forward, move, seed, "test") !=
        Ironmon.partner_machine_compatible?(reverse, move, seed, "test")
    end
    raise "Fusion orientation ignored for PM access" unless orientations_differ
    raise "Missing seeded variance" unless results.include?(true) && results.include?(false)
    raise "Allowance changed after reload" unless results == (0...120).map { |seed| Ironmon.partner_machine_compatible?(species, move, seed, "test") }

    old_global, old_trainer, old_system = $PokemonGlobal, $Trainer, $PokemonSystem
    singleton = Ironmon.singleton_class
    begin
      $PokemonGlobal = PokemonGlobalMetadata.allocate
      $PokemonGlobal.ironmon_mode = true
      $PokemonGlobal.ironmon_configuration = doubles
      $PokemonGlobal.ironmon_seed = results.index(true)
      $PokemonSystem = PokemonSystem.new
      target = Pokemon.new(species.id, 1)
      target.moves = [Pokemon::Move.new(:TACKLE)]
      $Trainer = Struct.new(:party, :name).new([target], "AM Test")
      singleton.alias_method(:ironmon_test_actual_profile, :pinned_generation_profile_id)
      singleton.define_method(:pinned_generation_profile_id) { "test" }
      original_learn = Ironmon.method(:pbLearnMove)
      singleton.define_method(:pbLearnMove) { |*args| false }
      Ironmon.reset_partner_machines
      check_machine_pocket(move, off_type)
      check_sets(move)
      check_woods_map(singles, doubles)
      Ironmon.partner_machine_state[:stock] = {move.id => 1}
      raise "Cancelled teaching spent charge" if Ironmon.use_partner_machine(target, move.id)
      raise "Cancelled teaching changed quantity" unless Ironmon.partner_machine_state[:stock][move.id] == 1
      singleton.define_method(:pbLearnMove) do |pkmn, id, known, machine|
        raise "Wrong PM target or native teaching channel" unless pkmn == target && id == move.id && machine && !known
        pkmn.learn_move(id)
        true
      end
      raise "PM did not teach" unless Ironmon.use_partner_machine(target, move.id)
      raise "PM inventory or relearn list wrong" unless Ironmon.partner_machine_state[:stock].empty? && target.first_moves.include?(move.id)
      Ironmon.partner_machine_state[:stock] = {move.id => 1}
      target.forget_move(move.id)
      Ironmon.partner_machine_state[:lesson] = [target, move.id]
      raise "An interrupted choice spent its charge" unless Ironmon.partner_machine_state[:stock].fetch(move.id) == 1
      target.learn_move(move.id)
      Ironmon.partner_machine_state[:lesson] = [target, move.id]
      $PokemonGlobal.ironmon_partner_machines = Marshal.load(Marshal.dump($PokemonGlobal.ironmon_partner_machines))
      raise "Learned move was charged twice or lost on reload" unless Ironmon.partner_machine_state[:stock].empty? &&
        Ironmon.partner_machine_state[:lesson].nil?
      $PokemonGlobal.ironmon_configuration = singles
      raise "Singles exposed AM sets" if Ironmon.adaptive_machine_sets_state ||
        Ironmon.tracker_adaptive_machine_sets || Ironmon.tracker_archived_adaptive_machine_sets
    ensure
      singleton.remove_method(:pbLearnMove) if original_learn && singleton.instance_methods(false).include?(:pbLearnMove)
      if singleton.method_defined?(:ironmon_test_actual_profile)
        singleton.alias_method(:pinned_generation_profile_id, :ironmon_test_actual_profile)
        singleton.remove_method(:ironmon_test_actual_profile)
      end
      $PokemonGlobal, $Trainer, $PokemonSystem = old_global, old_trainer, old_system
    end
  end
end

IronmonPartnerMachineChecks.run
