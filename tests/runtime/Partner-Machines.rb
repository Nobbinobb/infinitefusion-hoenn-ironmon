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
    raise "Machine filter choices differ from the stocked machine kinds" unless view.filter_kinds == [:tm, :hm, :pm]
    view.filter_machines(:pm)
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
    view.filter_machines(:pm)
    state[:stock].clear
    view.refresh
    raise "Last PM left an empty filter or stale row" unless view.pockets[pocket] == bag.pockets[pocket] &&
      view.getChoice(pocket) == 2 && view.machine_filter.nil? && view.filter_kinds.empty?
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
      expected = sprintf("PM%02d", machine_move.id_number)
      raise "Bag PM number differs from its move ID" unless Ironmon.partner_machine_name(machine_move) == expected
      row = Ironmon.tracker_move_access_entry(machine_move.id, "partner_machine", 0, "Partner Machine")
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

    old_global, old_trainer = $PokemonGlobal, $Trainer
    singleton = Ironmon.singleton_class
    begin
      $PokemonGlobal = PokemonGlobalMetadata.allocate
      $PokemonGlobal.ironmon_mode = true
      $PokemonGlobal.ironmon_configuration = doubles
      $PokemonGlobal.ironmon_seed = results.index(true)
      donor = Struct.new(:moves).new([move])
      target = Pokemon.new(species.id, 1)
      target.moves = [Pokemon::Move.new(:TACKLE)]
      $Trainer = Struct.new(:party).new([target])
      singleton.alias_method(:ironmon_test_actual_profile, :pinned_generation_profile_id)
      singleton.define_method(:pinned_generation_profile_id) { "test" }
      original_learn = Ironmon.method(:pbLearnMove)
      singleton.define_method(:pbLearnMove) { |*args| false }
      Ironmon.reset_partner_machines
      check_machine_pocket(move, off_type)
      Ironmon.award_partner_machines(donor, "evolution/1")
      $PokemonGlobal.ironmon_partner_machines = Marshal.load(Marshal.dump(Ironmon.partner_machine_state))
      Ironmon.award_partner_machines(donor, "evolution/1")
      raise "Duplicate grant on retry" unless Ironmon.partner_machine_state[:stock] == {move.id => 1}
      raise "Cancelled teaching spent charge" if Ironmon.use_partner_machine(target, move.id)
      raise "Cancelled teaching changed quantity" unless Ironmon.partner_machine_state[:stock][move.id] == 1
      singleton.define_method(:pbLearnMove) do |pkmn, id, known, machine|
        raise "Wrong PM target or native teaching channel" unless pkmn == target && id == move.id && machine && !known
        pkmn.learn_move(id)
        true
      end
      raise "PM did not teach" unless Ironmon.use_partner_machine(target, move.id)
      raise "PM inventory or relearn list wrong" unless Ironmon.partner_machine_state[:stock].empty? && target.first_moves.include?(move.id)
      Ironmon.award_partner_machines(donor, "evolution/2")
      target.forget_move(move.id)
      Ironmon.partner_machine_state[:lesson] = [target, move.id]
      raise "An interrupted choice spent its charge" unless Ironmon.partner_machine_state[:stock].fetch(move.id) == 1
      target.learn_move(move.id)
      Ironmon.partner_machine_state[:lesson] = [target, move.id]
      $PokemonGlobal.ironmon_partner_machines = Marshal.load(Marshal.dump($PokemonGlobal.ironmon_partner_machines))
      raise "Learned move was charged twice or lost on reload" unless Ironmon.partner_machine_state[:stock].empty? &&
        Ironmon.partner_machine_state[:lesson].nil?
      $PokemonGlobal.ironmon_configuration = singles
      Ironmon.award_partner_machines(donor, "evolution/3")
      raise "Singles granted PMs" unless Ironmon.partner_machine_state[:stock].empty?
    ensure
      singleton.remove_method(:pbLearnMove) if original_learn && singleton.instance_methods(false).include?(:pbLearnMove)
      if singleton.method_defined?(:ironmon_test_actual_profile)
        singleton.alias_method(:pinned_generation_profile_id, :ironmon_test_actual_profile)
        singleton.remove_method(:ironmon_test_actual_profile)
      end
      $PokemonGlobal, $Trainer = old_global, old_trainer
    end
  end
end

IronmonPartnerMachineChecks.run
