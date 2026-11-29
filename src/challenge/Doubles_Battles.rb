module Ironmon
  def self.doubles_battle_context
    return @doubles_battle_context
  end

  def self.with_doubles_battle(kind)
    return yield unless experimental_doubles?
    previous = @doubles_battle_context
    selected = usable_party.dup
    original = $PokemonGlobal.pokemonSelectionOriginalParty
    original = original && original.reject { |member| party_excluded_pokemon?(member) }
    restricted = original && original.length == 2 && selected.length == 1 && original.include?(selected.first)
    members = restricted ? original : selected
    context = { :kind => kind, :members => members,
      :starting_levels => members.map(&:level), :restricted_party => !!restricted }
    @doubles_battle_context = context
    begin
      result = yield
      decision = context[:capture_decision]
      finish_doubles_battle(context, decision) if decision && finish_doubles_captures
      return result
    ensure
      @doubles_battle_context = previous
    end
  end

  def self.finish_doubles_battle(context, decision)
    complete_first_alpha_battle(context[:alpha_battle], decision) if context[:alpha_battle]
    context[:finished] = true
    Kernel.tryAutosave if context[:autosave]
  end

  def self.share_doubles_hp(members)
    return nil unless members.length == 2 && members.count(&:fainted?) == 1
    survivor = members.find(&:able?)
    recipient = members.find(&:fainted?)
    return nil if !survivor || !recipient
    transfer = [[survivor.hp / 2, 1].max, recipient.totalhp].min
    old_hp = survivor.hp
    # The native setter also checks forms and clamps the value. The regular
    # no-revive option stays locked for every other operation.
    previous = $PokemonSystem.instance_variable_get(:@no_reviving)
    begin
      $PokemonSystem.instance_variable_set(:@no_reviving, false)
      recipient.hp = transfer
      survivor.hp = [old_hp - transfer, 1].max
    ensure
      $PokemonSystem.instance_variable_set(:@no_reviving, previous)
    end
    GameplayCollection::Ownership.record_doubles_recovery(survivor, recipient, survivor.hp, recipient.hp, old_hp == 1)
    return [survivor, recipient, old_hp, transfer]
  end

  def self.queue_doubles_capture(pokemon)
    context = doubles_battle_context
    return false if !context || context[:lost]
    return queue_doubles_acquisition(pokemon, :wild_catch)
  end

  def self.queue_doubles_acquisition(pokemon, source)
    queue = pivot_state.doubles_capture_queue
    unless queue.any? { |entry| entry[:pokemon].equal?(pokemon) }
      queue << { :id => reserve_acquisition_id, :pokemon => pokemon, :source => source }
    end
    return true
  end

  def self.finish_doubles_captures
    state = pivot_state
    queue = state.doubles_capture_queue
    until queue.empty?
      entry = queue.first
      unless state.completed?(entry[:id])
        if state.pending?
          return false if state.pending_pivot[:acquisition_id] != entry[:id]
          resolve_pending_pivot(entry[:id])
        else
          return false unless intercept_acquisition(entry[:pokemon], entry[:source], nil, entry[:id])
        end
      end
      queue.shift
    end
    return true
  end

  def self.check_doubles_battle_evolutions(context)
    return if context[:evolutions_checked] || context[:lost]
    context[:evolutions_checked] = true
    context[:members].each_with_index do |pokemon, slot|
      next unless usable_party.include?(pokemon)
      was_fainted = context.fetch(:terminal_fainted) { context[:members].map(&:fainted?) }[slot]
      next if was_fainted && !Settings::CHECK_EVOLUTION_FOR_FAINTED_POKEMON
      next if pokemon.level == context[:starting_levels][slot] || pokemon.evolve_from_party
      source = pokemon.species
      target = pokemon.check_evolution_on_level_up
      next unless target
      scene = PokemonEvolutionScene.new
      scene.pbStartScreen(pokemon, target)
      begin
        scene.pbEvolution
      ensure
        scene.pbEndScreen
      end
      break if pokemon.species != source
    end
  end

  def self.restore_doubles_exhibition_party
    selected = $Trainer.party
    return unless PokemonSelection.restore
    # Native end-of-battle callbacks index shadow gauges and prior levels by
    # physical party position. The selected entrant may originally be slot 2.
    gauges = $PokemonTemp.heart_gauges
    levels = $PokemonTemp.evolutionLevels
    $PokemonTemp.heart_gauges = $Trainer.party.map { |pkmn|
      index = selected.index(pkmn)
      index && gauges[index]
    } if gauges
    $PokemonTemp.evolutionLevels = $Trainer.party.map { |pkmn|
      index = selected.index(pkmn)
      index ? levels[index] : pkmn.level
    } if levels
  end
end

module IronmonDoublesBattleHooks
  def initialize(scene, p1, p2, player, opponent)
    context = Ironmon.doubles_battle_context
    return super unless context && Array(player).first.equal?($Trainer)
    owners = Array(opponent)
    if context[:kind] == :trainer && !context[:restricted_party] && owners.length == 1
      able = p2.select { |pokemon| pokemon && pokemon.able? }
      if able.length == 1 && Ironmon.doubles_species_supported?(able.first.species) &&
         !$PokemonTemp.battleRules["birdboss"]
        primary = able.first
        owner = owners.first.dup
        companion = Ironmon.doubles_companion(primary.species, primary.level, owner)
        p2 = p2 + [companion]
        owner.party = p2
        opponent = [owner]
      end
    end
    own_count = $Trainer.party.length
    eligible = p1.first(own_count).reject { |member| Ironmon.party_excluded_pokemon?(member) }
    @ironmon_doubles_excluded_count = own_count - eligible.length
    p1 = eligible + p1.drop(own_count)
    super(scene, p1, p2, player, opponent)
    context[:battle] = self
  end

  def party1starts=(starts)
    count = @ironmon_doubles_excluded_count.to_i
    return super if count.zero?
    super(starts.map { |index| index.zero? ? index : index - count })
  end

  def pbAllFainted?(index = 0)
    context = Ironmon.doubles_battle_context
    return true if index.even? && context && context[:battle].equal?(self) &&
      context[:members].length == 2 && context[:members].all?(&:fainted?)
    return super
  end

  def pbEndOfBattle(*args)
    context = Ironmon.doubles_battle_context
    if context && context[:battle].equal?(self) && !context[:settled]
      context[:settled] = true
      context[:terminal_fainted] = context[:members].map(&:fainted?)
      context[:lost] = [2, 5].include?(@decision)
      if context[:lost] && context[:restricted_party] && context[:members].any?(&:able?)
        context[:survived_exhibition] = true
        context[:lost] = false
      end
      if [1, 3, 4].include?(@decision) || context[:survived_exhibition]
        recovered = Ironmon.share_doubles_hp(context[:members])
        if recovered
          donor, recipient, _, amount = recovered
          pbDisplay(_INTL("{1} shared its strength. {2} recovered {3} HP!", donor.name, recipient.name, amount))
        end
      end
    end
    return super
  end
end
PokeBattle_Battle.prepend(IronmonDoublesBattleHooks)

alias ironmon_doubles_prepare_battle pbPrepareBattle
def pbPrepareBattle(battle)
  result = ironmon_doubles_prepare_battle(battle)
  context = Ironmon.doubles_battle_context
  return result unless context && context[:battle].equal?(battle)
  if battle.wildBattle?
    unless $PokemonTemp.battleRules["birdboss"]
      # A participating NPC takes a third slot so both owned runners can enter.
      player_slots = battle.player.length == 2 ? 3 : 2
      battle.setBattleMode("#{player_slots}v#{battle.pbParty(1).length}")
    end
  elsif context[:restricted_party]
    battle.canLose = true
  elsif Array(battle.opponent).length.between?(1, 2) && !$PokemonTemp.battleRules["birdboss"]
    battle.setBattleMode("double")
  end
  return result
end

alias ironmon_doubles_evolution_check pbEvolutionCheck
def pbEvolutionCheck(levels, scene = nil)
  context = Ironmon.doubles_battle_context
  return ironmon_doubles_evolution_check(levels, scene) unless context && context[:settled]
  return Ironmon.check_doubles_battle_evolutions(context)
end

class << Kernel
  alias ironmon_doubles_try_autosave tryAutosave
  def tryAutosave
    context = Ironmon.doubles_battle_context
    if context && context[:settled] && !context[:finished]
      context[:autosave] = true
      return
    end
    return ironmon_doubles_try_autosave
  end
end
