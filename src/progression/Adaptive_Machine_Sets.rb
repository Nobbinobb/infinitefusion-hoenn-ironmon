module Ironmon
  AM_SET_LABELS = ("A".."E").to_a.freeze
  AM_MOVES_PER_SET = 4
  AM_WOODS_MAP = 30
  AM_WOODS_EVENT = 1
  AM_WOODS_ITEM_SLOT = "map:#{AM_WOODS_MAP}|event:#{AM_WOODS_EVENT}".freeze
  AM_WOODS_AUTHORED_ITEM = :GREATBALL
  AM_WOODS_AUTHORED_GIFT = "pbReceiveItem(:GREATBALL)".freeze
  AM_WOODS_ITEM_SCRIPT = "Ironmon.receive_woods_adaptive_machine_item".freeze
  AM_WOODS_SCRIPT = "Ironmon.run_woods_adaptive_machine_offer"

  def self.adaptive_machine_random(scope)
    key = ["ironmon/adaptive-machine-sets/v1", $PokemonGlobal.ironmon_seed, pinned_generation_profile_id, scope].join("|")
    return Random.new(Digest::SHA256.digest(key).unpack1("Q>"))
  end

  def self.adaptive_machine_sets_state
    return nil unless experimental_doubles? && $PokemonGlobal.ironmon_seed
    state = partner_machine_state
    return state if state[:starting_sets]
    count = AM_SET_LABELS.length * AM_MOVES_PER_SET
    moves = allowed_level_up_move_pool.sample(count, :random => adaptive_machine_random("start"))
    raise "The Adaptive Machine pool has fewer than #{count} eligible moves." if moves.length != count
    starting = moves.each_slice(AM_MOVES_PER_SET).to_a
    $PokemonGlobal.ironmon_partner_machines = state.merge(
      :starting_sets => starting, :sets => starting.dup, :replacements => [],
      :pending_offers => [], :woods_reward => nil
    )
  end

  def self.adaptive_machine_area
    return $game_map ? pbGetMapNameFromId($game_map.map_id) : nil
  end

  def self.stage_adaptive_machine_offer(donor, transition_id)
    state = adaptive_machine_sets_state
    return false if !state || state[:woods_reward]
    offers = state.fetch(:pending_offers)
    return false if offers.any? { |offer| offer[:id] == transition_id }
    moves = donor.moves.filter_map do |slot|
      id = slot&.id
      id if id && id != :NONE && registered_move?(id)
    end
    return false if moves.empty?
    offer = { :id => transition_id, :donor => donor.name, :area => adaptive_machine_area,
      :moves => moves, :donor_move_count => moves.length }
    $PokemonGlobal.ironmon_partner_machines = state.merge(:pending_offers => offers + [offer])
    return true
  end

  def self.resume_adaptive_machine_offer
    return false if @adaptive_machine_offer_in_progress || !experimental_doubles? ||
      failed_run_locked? || ($game_temp && $game_temp.in_battle)
    state = adaptive_machine_sets_state
    return false if !state || state[:woods_reward]
    offer = state[:pending_offers].first
    return false if !offer
    @adaptive_machine_offer_in_progress = true
    begin
      prompt = offer[:moves].length == 1 ? _INTL("Replace a set with {1}'s move?", offer[:donor]) :
        _INTL("Replace a set with {1}'s moves?", offer[:donor])
      if pbConfirmMessage(prompt)
        choose_adaptive_machine_set(:replace, _INTL("Which set should be replaced?"), offer) do |index|
          replace_adaptive_machine_set(offer, index)
        end
      end
      current = adaptive_machine_sets_state
      $PokemonGlobal.ironmon_partner_machines = current.merge(
        :pending_offers => current[:pending_offers].reject { |pending| pending[:id] == offer[:id] }
      )
      return true
    ensure
      @adaptive_machine_offer_in_progress = false
    end
  end

  def self.replace_adaptive_machine_set(offer, index)
    state = adaptive_machine_sets_state
    return false if !state || state[:woods_reward]
    sets = state[:sets].dup
    event = { :set_index => index, :donor => offer[:donor], :area => offer[:area],
      :previous_moves => sets.fetch(index), :moves => offer[:moves] }
    sets[index] = offer[:moves]
    $PokemonGlobal.ironmon_partner_machines = state.merge(
      :sets => sets,
      :replacements => state[:replacements] + [event],
      :pending_offers => state[:pending_offers].reject { |pending| pending[:id] == offer[:id] }
    )
    return true
  end

  def self.choose_adaptive_machine_set(kind, message, offer = nil)
    return false if @adaptive_machine_choice
    commands = AM_SET_LABELS.map { |label| _INTL("Set {1}", label) }
    commands << _INTL("Cancel") if kind == :replace
    @adaptive_machine_choice_sequence = @adaptive_machine_choice_sequence.to_i + 1
    @adaptive_machine_choice = {
      :id => @adaptive_machine_choice_sequence.to_s, :kind => kind, :offer => offer,
      :cursor => 0, :commands => commands
    }
    begin
      publish_adaptive_machine_sets
      index = pbMessage(message, commands, kind == :replace ? commands.length : 0)
      return false unless index.is_a?(Integer) && index.between?(0, AM_SET_LABELS.length - 1)
      return yield index
    ensure
      @adaptive_machine_choice = nil
      publish_adaptive_machine_sets
    end
  end

  def self.adaptive_machine_choice_for(commands)
    return @adaptive_machine_choice if @adaptive_machine_choice &&
      @adaptive_machine_choice[:commands].equal?(commands)
    return nil
  end

  def self.request_adaptive_machine_selection(payload, run_id)
    choice = @adaptive_machine_choice
    index = payload["set_index"] if payload.is_a?(Hash)
    accepted = experimental_doubles? && choice && run_id == ensure_tracker_run_id &&
      payload.is_a?(Hash) && payload["choice_id"] == choice[:id] &&
      index.is_a?(Integer) && index.between?(0, AM_SET_LABELS.length - 1)
    choice[:requested_cursor] = index if accepted
    return { "accepted" => !!accepted }
  end

  def self.update_adaptive_machine_cursor(choice, cursor)
    return unless @adaptive_machine_choice.equal?(choice)
    return if cursor == choice[:cursor]
    choice[:cursor] = cursor
    publish_adaptive_machine_sets
  end

  def self.publish_adaptive_machine_sets
    snapshot = tracker_adaptive_machine_sets
    tracker_connection.send_event("adaptive_machine_sets_changed", snapshot) if snapshot
  end

  def self.tracker_adaptive_machine_catalog(ids)
    return ids.flatten.uniq.to_h do |id|
      [id.to_s, tracker_move_access_entry(id, "partner_machine", 0, "Adaptive Machine")]
    end
  end

  def self.tracker_adaptive_machine_sets
    state = adaptive_machine_sets_state
    return nil if !state
    sets = state[:sets]
    choice = @adaptive_machine_choice
    offer = choice && choice[:offer]
    snapshot = {
      "sets" => sets, "moves" => tracker_adaptive_machine_catalog(sets + [offer ? offer[:moves] : []]),
      "reward_claimed" => !!state[:woods_reward]
    }
    if choice
      snapshot["choice"] = {
        "id" => choice[:id], "kind" => choice[:kind].to_s, "set_index" => choice[:cursor],
        "donor" => offer && offer[:donor], "offered_moves" => offer ? offer[:moves] : [],
        "donor_move_count" => offer && offer[:donor_move_count]
      }
    end
    return snapshot
  end

  def self.tracker_archived_adaptive_machine_sets
    return nil unless experimental_doubles?
    state = $PokemonGlobal.ironmon_partner_machines
    return nil if !state || !state[:starting_sets]
    initial = state[:starting_sets]
    final = state[:sets]
    replacements = state[:replacements]
    reward = state[:woods_reward]
    ids = initial + final + replacements.flat_map { |entry| [entry[:previous_moves], entry[:moves]] }
    ids << reward[:moves] if reward
    return {
      "starting_sets" => initial, "final_sets" => final, "replacements" => replacements,
      "reward" => reward, "moves" => tracker_adaptive_machine_catalog(ids)
    }
  end

  def self.claim_woods_adaptive_machine_set(index)
    state = adaptive_machine_sets_state
    return false if !state || state[:woods_reward]
    moves = state[:sets].fetch(index)
    stock = state[:stock].dup
    moves.each { |move| stock[move] = stock.fetch(move, 0) + 1 }
    $PokemonGlobal.ironmon_partner_machines = state.merge(
      :stock => stock, :pending_offers => [],
      :woods_reward => { :set_index => index, :area => adaptive_machine_area, :moves => moves }
    )
    return true
  end

  def self.run_woods_adaptive_machine_offer
    return false unless $game_map&.map_id == AM_WOODS_MAP && !failed_run_locked?
    state = adaptive_machine_sets_state
    return false if !state || state[:woods_reward] || @adaptive_machine_choice
    pbMessage(_INTL("Oh, right! Those papers are for a new project at Devon."))
    pbMessage(_INTL("We're testing Adaptive Machines to help Pokémon learn a wider range of moves."))
    pbMessage(_INTL("They're still prototypes, but an AM might work where a TM won't."))
    pbMessage(_INTL("Each can teach its move once. Why don't you take a set and try them out?"))
    received = choose_adaptive_machine_set(:reward, _INTL("Which set would you like?")) do |index|
      claim_woods_adaptive_machine_set(index)
    end
    if received
      count = adaptive_machine_sets_state[:woods_reward][:moves].length
      pbMessage(count == 1 ? _INTL("You received one Adaptive Machine!") :
        _INTL("You received {1} Adaptive Machines!", count))
    end
    return received
  end

  def self.receive_woods_adaptive_machine_item
    item = AM_WOODS_AUTHORED_ITEM
    if experimental_doubles? && item_randomization_active?
      item = resolve_ground_reward(item, AM_WOODS_ITEM_SLOT)
    end
    return pbReceiveItem(item, 1, "", nil, false)
  end

  def self.randomized_woods_adaptive_machine_gift?(item_id, slot_id, recipe)
    return item_id == AM_WOODS_AUTHORED_ITEM && slot_id == AM_WOODS_ITEM_SLOT &&
      doubles_recipe?(recipe) && (recipe["active_run"] || recipe["adaptive_machine_sets"])
  end

  def self.patch_woods_adaptive_machine_reward(map_id, map)
    return false unless map_id == AM_WOODS_MAP && experimental_doubles?
    event = map.events[AM_WOODS_EVENT]
    event = event.instance_variable_get(:@event) if event.is_a?(Game_Event)
    page = event&.pages&.find do |entry|
      entry.list.any? { |command| command.code == 355 && command.parameters[0] == AM_WOODS_AUTHORED_GIFT }
    end
    return false unless page
    commands = page.list
    return false if commands.any? { |command| command.code == 355 && command.parameters[0] == AM_WOODS_SCRIPT }
    index = commands.index { |command| command.code == 355 && command.parameters[0] == AM_WOODS_AUTHORED_GIFT }
    offer = commands[0...index].reverse.find do |command|
      [101, 401].include?(command.code) && command.parameters[0].to_s.include?("Great Ball")
    end
    offer.parameters[0] = _INTL("I know! Please take this as my thanks!") if offer
    commands[index].parameters[0] = AM_WOODS_ITEM_SCRIPT
    commands.insert(index + 1, RPG::EventCommand.new(355, commands[index].indent, [AM_WOODS_SCRIPT]))
    return true
  end
end

module IronmonAdaptiveMachineCommandWindow
  def initialize(commands, *args)
    super
    @ironmon_adaptive_machine_choice = Ironmon.adaptive_machine_choice_for(commands)
  end

  def update
    choice = @ironmon_adaptive_machine_choice
    requested = choice && choice.delete(:requested_cursor)
    self.index = requested unless requested.nil?
    result = super
    Ironmon.update_adaptive_machine_cursor(choice, index) if choice
    return result
  end
end

Window_CommandPokemonEx.prepend(IronmonAdaptiveMachineCommandWindow)
Events.onMapCreate += proc { |_sender, event| Ironmon.patch_woods_adaptive_machine_reward(event[0], event[1]) }
