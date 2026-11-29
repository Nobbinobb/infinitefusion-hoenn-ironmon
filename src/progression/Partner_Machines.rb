# A PM is stored by move ID inside this attempt. It never enters the item registry.
class PokemonGlobalMetadata
  attr_accessor :ironmon_partner_machines
end

module Ironmon
  def self.reset_partner_machines
    $PokemonGlobal.ironmon_partner_machines = { :stock => {}, :receipts => {} }
  end

  def self.partner_machine_state
    state = $PokemonGlobal.ironmon_partner_machines || reset_partner_machines
    settle_partner_machine_lesson(state) if state[:lesson] && !@teaching_partner_machine
    return state
  end

  def self.award_partner_machines(retiring, transition_id)
    return [] unless experimental_doubles?
    raise ArgumentError, "Missing Partner Machine grant identity" if transition_id.to_s.empty?
    state = partner_machine_state
    return [] if state[:receipts][transition_id]
    stock = state[:stock].dup
    grants = []
    retiring.moves.each do |slot|
      move = GameData::Move.try_get(slot.id)
      next unless move && !MoveAccessGenerator::EXCLUDED_MOVES.include?(move.id)
      stock[move.id] = stock.fetch(move.id, 0) + 1
      grants << move.id
    end
    $PokemonGlobal.ironmon_partner_machines = state.merge(
      :stock => stock, :receipts => state[:receipts].merge(transition_id => true)
    )
    return grants
  end

  def self.announce_partner_machines(donor, grants)
    return if !grants || grants.empty?
    labels = grants.tally.map do |id, count|
      move = GameData::Move.get(id)
      label = _INTL("{1} {2}", partner_machine_name(move), move.name)
      count > 1 ? _INTL("{1} ×{2}", label, count) : label
    end
    pbMessage(_INTL("{1} left you {2}!", donor.name, labels.join(", ")))
  end

  def self.partner_machine_compatible?(species, move, seed, profile)
    allowed = MoveAccessGenerator::EXACT_SPECIES_MOVE_RULES[move.id]
    if allowed
      return false unless allowed.include?(move_access_base_species(species))
    else
      return false unless safe_global_move?(move)
    end
    odds = [species.type1, species.type2].include?(move.type) ? 75 : 50
    key = ["ironmon/partner-machine/#{Configuration::SCHEMA_3_PARTNER_MACHINE_RULES}", profile, seed, species.id, species.form.to_i, move.id].join("|")
    return Digest::SHA256.digest(key).unpack("N")[0] % 100 < odds
  end

  def self.partner_machine_status(pokemon, move)
    return :unable if pokemon.egg? || pokemon.shadowPokemon? || party_excluded_pokemon?(pokemon)
    return :learned if pokemon.hasMove?(move.id)
    return :able if partner_machine_compatible?(pokemon.species_data, move,
      $PokemonGlobal.ironmon_seed, pinned_generation_profile_id)
    return :unable
  end

  def self.use_partner_machine(pokemon, move_id, &update)
    return false if $game_temp && $game_temp.in_battle
    return false unless experimental_doubles? && usable_party.include?(pokemon)
    return false if @teaching_partner_machine
    state = partner_machine_state
    return false unless state[:stock].fetch(move_id, 0) > 0
    move = GameData::Move.get(move_id)
    return false unless partner_machine_status(pokemon, move) == :able
    # The native prompt can yield to a save both before and after replacing a move.
    # Marshal retains the recipient's identity with the party in either snapshot.
    lesson = state[:lesson] = [pokemon, move.id]
    @teaching_partner_machine = true
    begin
      return GameplayCollection.with_context("learning_source" => "partner_machine") do
        pbLearnMove(pokemon, move.id, false, true, &update)
      end
    ensure
      @teaching_partner_machine = false
      current = $PokemonGlobal && $PokemonGlobal.ironmon_partner_machines
      settle_partner_machine_lesson(current) if current && current[:lesson].equal?(lesson)
    end
  end

  def self.settle_partner_machine_lesson(state)
    lesson = state && state[:lesson]
    return unless lesson
    pokemon, move_id = lesson
    if pokemon.hasMove?(move_id)
      pokemon.add_first_move(move_id)
      stock = state[:stock]
      remaining = stock.fetch(move_id) - 1
      if remaining.zero?
        stock.delete(move_id)
      else
        stock[move_id] = remaining
      end
    end
    state.delete(:lesson)
  end

  def self.partner_machine_name(move)
    return sprintf("PM%02d", move.id_number)
  end

  def self.choose_partner_machine_recipient(move)
    party = usable_party
    return false if party.empty?
    learned = false
    pbFadeOutIn do
      labels = { :able => _INTL("ABLE"), :unable => _INTL("NOT ABLE"), :learned => _INTL("LEARNED") }
      screen = PokemonPartyScreen.new(PokemonParty_Scene.new, party)
      screen.pbStartScene(_INTL("Teach {1} to which Pokémon?", move.name), false,
        party.map { |pokemon| labels.fetch(partner_machine_status(pokemon, move)) })
      begin
        loop do
          choice = screen.pbChoosePokemon
          break if choice < 0
          pokemon = party.fetch(choice)
          case partner_machine_status(pokemon, move)
          when :learned
            screen.pbDisplay(_INTL("{1} already knows {2}.", pokemon.name, move.name))
          when :unable
            screen.pbDisplay(_INTL("{1} can't learn {2}.", pokemon.name, move.name))
          else
            learned = use_partner_machine(pokemon, move.id) { screen.pbUpdate }
            break if learned
          end
        end
      ensure
        screen.pbEndScene
      end
    end
    return learned
  end
end

module IronmonPartnerMachineLoad
  def load(data)
    result = super
    stock = $PokemonGlobal && $PokemonGlobal.ironmon_partner_machines
    Ironmon.settle_partner_machine_lesson(stock) if stock && stock[:lesson]
    return result
  end
end

Game.singleton_class.prepend(IronmonPartnerMachineLoad)

module Ironmon
  # Native item windows accept an item object directly. Its identity only exists
  # in this Bag screen, so even a future registered item named PM01 stays separate.
  class PartnerMachineItem < GameData::Item
    def initialize(move)
      super(:move => move.id, :field_use => 3, :pocket => PokemonBagScreen::POCKET_TM)
      @machine_name = Ironmon.partner_machine_name(move)
    end

    def id; self; end
    def name; @machine_name; end
    def to_s; name; end
    def description; GameData::Move.get(move).description; end
    def ==(other); other.is_a?(PartnerMachineItem) && move == other.move; end
  end

  # Only the field Bag gets this view. The saved pockets, shops, item pickers
  # and battle Bag continue to contain registered inventory alone.
  class PartnerMachineBag
    TM_POCKET = PokemonBagScreen::POCKET_TM
    MACHINE_SORTS = [:sort_pocket_alphabetically, :sort_pocket_by_tm_number, :sort_pocket_by_move_type].freeze
    attr_reader :inventory, :pockets, :machine_filter, :filter_kinds

    def initialize(inventory)
      @inventory = inventory
      @machine_choice = inventory.getChoice(TM_POCKET)
      refresh
    end

    [:lastpocket, :lastpocket=, :pbQuantity, :pbDeleteItem, :pbStoreItem,
     :pbIsRegistered?, :pbRegisterItem, :pbUnregisterItem, :sort_pocket_by_quantity].each do |method|
      define_method(method) { |*args| @inventory.public_send(method, *args) }
    end

    def getChoice(pocket)
      return @inventory.getChoice(pocket) unless pocket == TM_POCKET
      return [@machine_choice, @pockets[pocket].size].min
    end

    def setChoice(pocket, index)
      @machine_choice = index if pocket == TM_POCKET
      @inventory.setChoice(pocket, index)
    end

    def filter_machines(kind)
      @machine_filter = kind
      update_visible_machines
      @pockets[TM_POCKET] = @visible_machines
    end

    MACHINE_SORTS.each do |method|
      define_method(method) do
        if lastpocket == TM_POCKET
          Ironmon.partner_machine_state[:bag_sort] = [method, @inventory.instance_variable_get(:@descending_sort)]
        end
        @inventory.public_send(method)
      end
    end

    def refresh
      @pockets = @inventory.pockets.dup
      native_rows = @pockets[TM_POCKET]
      state = Ironmon.partner_machine_state
      stock = state[:stock]
      sort = state[:bag_sort]
      if native_rows != @native_rows || stock != @stock || sort != @sort
        @native_rows = native_rows.map(&:dup)
        @stock = stock.dup
        @sort = sort
        moves = stock.keys.map { |id| GameData::Move.get(id) }.sort_by(&:id_number)
        @machine_rows = native_rows + moves.map { |move| [PartnerMachineItem.new(move), stock.fetch(move.id)] }
        if sort && MACHINE_SORTS.include?(sort.first)
          # Reuse the same ordering and direction as the native TM/HM rows.
          preview = @inventory.dup
          preview.pockets = @pockets.dup
          preview.pockets[TM_POCKET] = @machine_rows
          preview.lastpocket = TM_POCKET
          preview.instance_variable_set(:@descending_sort, sort.last)
          preview.public_send(sort.first)
          @machine_rows = preview.pockets[TM_POCKET]
        end
        update_visible_machines
      end
      @pockets[TM_POCKET] = @visible_machines
    end

    private

    def update_visible_machines
      groups = @machine_rows.group_by do |item, _quantity|
        next :pm if item.is_a?(PartnerMachineItem)
        machine = GameData::Item.get(item)
        next :tm if machine.is_TM?
        next :hm if machine.is_HM?
        next :tr if machine.is_TR?
      end
      @filter_kinds = @stock.empty? ? [] : [:tm, :hm, :tr, :pm].select { |kind| groups.key?(kind) }
      @machine_filter = nil unless @filter_kinds.include?(@machine_filter)
      @visible_machines = @machine_filter ? groups.fetch(@machine_filter) : @machine_rows
    end
  end
end

module IronmonPartnerMachineBagScreen
  def pbStartScreen
    return super unless Ironmon.experimental_doubles? && !($game_temp && $game_temp.in_battle)
    inventory = @bag
    begin
      @bag = Ironmon::PartnerMachineBag.new(inventory)
      super
    ensure
      @bag = inventory
    end
  end

  private

  def pbUseItem(bag, item, scene = nil)
    return super unless bag.is_a?(Ironmon::PartnerMachineBag)
    return super(bag.inventory, item, scene) unless item.is_a?(Ironmon::PartnerMachineItem)
    return Ironmon.choose_partner_machine_recipient(GameData::Move.get(item.move)) ? 1 : 0
  end
end

module IronmonPartnerMachineBagWindow
  def drawItem(index, count, rect)
    return super unless @bag.is_a?(Ironmon::PartnerMachineBag) && @pocket == PokemonBagScreen::POCKET_TM
    item, quantity = @bag.pockets[@pocket][index]
    return super unless item.is_a?(Ironmon::PartnerMachineItem)
    base, shadow = isDarkMode ? [@shadowColor, @baseColor] : [@baseColor, @shadowColor]
    quantity_text = _INTL("x{1}", quantity)
    right = rect.x + rect.width - 16
    x = rect.x + 16
    y = rect.y + 20
    quantity_x = right - contents.text_size(quantity_text).width
    pbDrawShadowText(contents, x, y, quantity_x - x - 6, -1, @adapter.getDisplayName(item), base, shadow)
    pbDrawShadowText(contents, quantity_x, y, -1, -1, quantity_text, base, shadow)
  end
end

module IronmonPartnerMachineBagScene
  def pbRefresh
    if @bag.is_a?(Ironmon::PartnerMachineBag)
      @bag.refresh
      list = @sprites["itemlist"]
      list.index = [list.index, list.itemCount - 1].min
    end
    super
  end

  def pbRefreshIndexChanged
    super
    return unless @bag.is_a?(Ironmon::PartnerMachineBag) && @bag.lastpocket == PokemonBagScreen::POCKET_TM &&
      !@bag.filter_kinds.empty?
    overlay = @sprites["overlay"].bitmap
    overlay.clear_rect(0, 176, 186, 36)
    label = @bag.machine_filter ? _INTL("{1} only", @bag.machine_filter.to_s.upcase) : _INTL("Machines")
    base, shadow = PokemonBag_Scene::POCKETNAMEBASECOLOR, PokemonBag_Scene::POCKETNAMESHADOWCOLOR
    base, shadow = shadow, base if isDarkMode
    pbDrawTextPositions(overlay, [[label, 94, 176, 2, base, shadow]])
  end

  def pbShowCommands(helptext, commands, index = 0)
    sort = _INTL("Sort bag")
    return super unless @bag.is_a?(Ironmon::PartnerMachineBag) && @bag.lastpocket == PokemonBagScreen::POCKET_TM &&
      !@bag.filter_kinds.empty? && commands.include?(sort)
    choices = commands.dup
    if $DEBUG && @sprites["itemlist"].item.is_a?(Ironmon::PartnerMachineItem)
      # Toss and Mystery Gift operate on registered items.
      choices -= [_INTL("Toss"), _INTL("Debug")]
    end
    filter = _INTL("Filter machines")
    choices.insert(choices.index(sort) + 1, filter)
    choice = super(helptext, choices, index)
    return -1 if choice < 0
    return commands.index(choices[choice]) unless choices[choice] == filter
    kinds = [nil] + @bag.filter_kinds
    labels = kinds.map { |kind| kind ? kind.to_s.upcase : _INTL("All machines") }
    selected = super(_INTL("Show which machines?"), labels + [_INTL("Cancel")], kinds.index(@bag.machine_filter))
    if selected >= 0 && selected < kinds.length
      @bag.filter_machines(kinds[selected])
      @sprites["itemlist"].index = 0
      @bag.setChoice(PokemonBagScreen::POCKET_TM, 0)
      pbRefresh
    end
    return -1
  end
end

PokemonBagScreen.prepend(IronmonPartnerMachineBagScreen)
Window_PokemonBag.prepend(IronmonPartnerMachineBagWindow)
PokemonBag_Scene.prepend(IronmonPartnerMachineBagScene)
