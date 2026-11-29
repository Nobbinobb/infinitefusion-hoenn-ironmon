module Ironmon
  def self.battle_move_swap_pressed?
    if tracker_control_managed?(:ironmon_battle_move_swap)
      return tracker_control_action_triggered?("battle_move_swap")
    end
    return Input.triggerex?(:R) ||
      (defined?(Input::Controller) && Input::Controller.respond_to?(:triggerex?) &&
       Input::Controller.triggerex?(4)) # SDL controller Back/Select.
  end

  def self.swap_battle_moves(battle, battler, source, destination)
    return if source == destination
    moves = battler.moves
    moves[source], moves[destination] = moves[destination], moves[source]
    return if battler.effects[PBEffects::Transform]
    party_moves = battler.pokemon.moves
    party_moves[source], party_moves[destination] = party_moves[destination], party_moves[source]
    # A partner may already have selected an Ether for this Pokémon this turn.
    battle.choices.each_with_index do |choice, user|
      next unless choice && choice[0] == :UseItem && [source, destination].include?(choice[3])
      next unless choice[2] == battler.pokemonIndex && battle.pbOwnedByPlayer?(user)
      choice[3] = (choice[3] == source) ? destination : source
    end
  end
end

module IronmonBattleMoveSwapDisplay
  attr_reader :ironmon_swap_source

  def ironmon_swap_source=(source)
    return if source == @ironmon_swap_source
    @ironmon_swap_source = source
    refresh
    refreshButtonNames
  end

  def refreshButtonNames
    super
    return if @ironmon_swap_source.nil?
    unless FightMenuDisplay::USE_GRAPHICS
      commands = @cmdWindow.commands.dup
      commands[@ironmon_swap_source] = "> " + commands[@ironmon_swap_source]
      @cmdWindow.commands = commands
      return
    end
    # Keep the marked move visible while the native cursor follows the destination.
    button = @buttons[@ironmon_swap_source]
    bitmap = @pokemon_name_overlay.bitmap
    left = button.x - self.x + 5
    top = button.y - self.y + 4
    width = button.src_rect.width - 10
    height = button.src_rect.height - 8
    color = Color.new(255, 239, 128)
    [left, left + width - 9].each do |x|
      bitmap.fill_rect(x, top, 9, 2, color)
      bitmap.fill_rect(x, top + height - 2, 9, 2, color)
    end
    [left, left + width - 2].each do |x|
      bitmap.fill_rect(x, top, 2, 7, color)
      bitmap.fill_rect(x, top + height - 7, 2, 7, color)
    end
  end
end

module IronmonBattleMoveSwapScene
  def pbFightMenu(idxBattler, megaEvoPossible = false)
    return super unless Ironmon.active? && @battle.internalBattle && @battle.pbOwnedByPlayer?(idxBattler)
    window = @sprites.fetch("fightWindow")
    @ironmon_swap_window = window
    super do |choice|
      if window.ironmon_swap_source.nil?
        yield choice
      else
        if choice >= 0
          Ironmon.swap_battle_moves(@battle, window.battler, window.ironmon_swap_source, choice)
        end
        window.ironmon_swap_source = nil if choice >= -1
        false
      end
    end
  ensure
    if window
      window.ironmon_swap_source = nil
      @ironmon_swap_window = nil
    end
  end

  def pbUpdate(cw = nil)
    result = super
    if cw && cw.equal?(@ironmon_swap_window) && cw.ironmon_swap_source.nil? &&
       cw.battler.moves.length > 1 && Ironmon.battle_move_swap_pressed?
      cw.ironmon_swap_source = cw.index
      pbPlayDecisionSE
    end
    return result
  end
end

FightMenuDisplay.prepend(IronmonBattleMoveSwapDisplay)
PokeBattle_Scene.prepend(IronmonBattleMoveSwapScene)
