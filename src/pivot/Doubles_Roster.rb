module Ironmon
  def self.doubles_species_supported?(species, seed = nil)
    number = CombatPartners.number(species)
    return false unless number && number.positive?
    return number <= NB_POKEMON || run_fusion_roster(seed).include?(number)
  end

  def self.doubles_member_id(pokemon)
    return pokemon && pokemon.instance_variable_get(:@ironmon_doubles_member_id)
  end

  def self.doubles_member_lane(pokemon)
    return pokemon && pokemon.instance_variable_get(:@ironmon_doubles_lane)
  end

  def self.doubles_companion(species, level, owner, member_id = nil)
    target = combat_partner_species(species)
    raise PivotTransactionError, "No combat partner is available for #{species}." if !target
    pokemon = Pokemon.new(target, level, owner)
    if member_id
      pokemon.instance_variable_set(:@ironmon_doubles_member_id, member_id)
      pokemon.ironmon_transformation_right = TRANSFORMATION_RIGHT_NONE if pokemon.isFusion?
    end
    return pokemon
  end

  def self.register_doubles_companion(pokemon)
    $Trainer.pokedex.register(pokemon)
    $Trainer.pokedex.set_owned(pokemon.species)
    pokemon.record_first_moves
  end

  def self.doubles_pair_debug_override?
    return experimental_doubles? && usable_party.any? do |member|
      member.instance_variable_get(:@ironmon_doubles_debug_override)
    end
  end

  def self.replace_doubles_debug_member(old, replacement, reconcile = false)
    pair = usable_party
    unless experimental_doubles? && pair.length == 2 && pair.include?(old) && replacement.is_a?(Pokemon) && !replacement.egg?
      raise PivotTransactionError, "The selected team member has changed."
    end
    id = "debug/#{reserve_acquisition_id}"
    partner = pair.find { |member| !member.equal?(old) }
    companion = if reconcile
                  build_evolution_companion(replacement, partner, "#{id}/partner")
                else
                  partner
                end
    replacement.instance_variable_set(:@ironmon_doubles_member_id, "#{id}/primary")
    replacement.instance_variable_set(:@ironmon_doubles_lane, doubles_member_lane(old))
    replacement.instance_variable_set(:@ironmon_doubles_debug_override, !reconcile)
    $Trainer.party[$Trainer.party.index(old)] = replacement
    $Trainer.party[$Trainer.party.index(partner)] = companion
    register_doubles_companion(companion) if reconcile
    GameplayCollection::Ownership.poll(reconcile ? "partner_replacement" : "debug_swap", false, true)
    return true
  end

  def self.build_evolution_companion(evolved, outgoing, id)
    level = [evolved.level, outgoing.level].max
    partner = doubles_companion(evolved.species, level, $Trainer, id)
    partner.ironmon_transformation_right = TRANSFORMATION_RIGHT_UNFUSED if unfusion_action_spent?(evolved)
    partner.instance_variable_set(:@ironmon_doubles_lane, doubles_member_lane(outgoing))
    partner.item = outgoing.item
    partner.hp = scaled_transformation_hp(outgoing.hp, outgoing.totalhp, partner.totalhp)
    if partner.hp > 0
      partner.status = outgoing.status
      partner.statusCount = outgoing.statusCount
    end
    return partner
  end

  def self.doubles_pivot_options(pair, candidate)
    options = pivot_actions(pair.first, candidate).reject { |action| action == :fuse }
    pair.each_with_index do |member, index|
      options << (index.zero? ? :fuse : :fuse_partner) if pivot_actions(member, candidate).include?(:fuse)
    end
    return options
  end

  def self.resolve_doubles_pivot(pending, action_selector = nil)
    pair = usable_party
    if pair.map { |member| doubles_member_id(member) } != pending[:original_pair_ids]
      raise PivotTransactionError, "The team changed during the pending acquisition."
    end
    candidate = pending[:candidate]
    choices = doubles_pivot_options(pair, candidate)
    action, slot = pending.values_at(:chosen_pair_action, :chosen_pair_slot)
    unless action
      action, slot = action_selector ? action_selector.call(choices.dup) : choose_doubles_pivot(pair, candidate, choices)
    end
    unless choices.include?(action) && (pair.empty? ? slot.nil? : slot.is_a?(Integer) && slot.between?(0, pair.length - 1)) &&
        (action != :fuse || slot == 0) && (action != :fuse_partner || slot == 1)
      raise PivotTransactionError, "The pending pivot action or team member is invalid."
    end
    pending[:chosen_pair_action] ||= action
    pending[:chosen_pair_slot] = slot
    selected = slot && pair.fetch(slot)
    action = :fuse if action == :fuse_partner
    pending[:fusion_material] = selected if action == :fuse
    result = pending[:retained_pokemon] ||= build_pivot_result(action, selected, candidate, !action_selector, pending[:acquisition_id])
    commit_pending_result(pending[:acquisition_id], result, action)
    if !action_selector
      pbMessage(_INTL("Your team is now {1} and {2}.", usable_party[0].name, usable_party[1].name))
      announce_partner_machines(pair[1 - slot], pending[:awarded_partner_machines]) if pair.length == 2
      prompt_runner_nicknames
    end
    return true
  end

  def self.prepare_doubles_pivot_pair(pending, result, acquisition_id)
    original = usable_party
    if original.map { |member| doubles_member_id(member) } != pending[:original_pair_ids]
      raise PivotTransactionError, "The original team is no longer available."
    end
    material = pending[:fusion_material]
    member_id = material ? doubles_member_id(material) : "acquisition/#{acquisition_id}/primary"
    result.instance_variable_set(:@ironmon_doubles_member_id, member_id)
    result.instance_variable_set(:@ironmon_doubles_debug_override, false)
    companion = pending[:new_companion] ||= doubles_companion(result.species, result.level,
      $Trainer, "acquisition/#{acquisition_id}/partner")
    companion.ironmon_transformation_right = TRANSFORMATION_RIGHT_UNFUSED if unfusion_action_spent?(result)
    pair = pending[:chosen_pair_slot] == 1 ? [companion, result] : [result, companion]
    pair.each_with_index do |member, slot|
      lane = doubles_member_lane(original[slot]) || slot
      member.instance_variable_set(:@ironmon_doubles_lane, lane)
    end
    return pair
  end

  def self.prepare_doubles_evolution(pokemon, target_species)
    pair = usable_party
    return nil unless pair.length == 2 && pair.include?(pokemon)
    state = pivot_state
    pending = state.pending_pair_evolution
    if pending
      return pending if pending[:evolving].equal?(pokemon) && pending[:target] == target_species
      raise PivotTransactionError, "Another team evolution is pending."
    end
    outgoing = pair.find { |member| !member.equal?(pokemon) }
    id = "evolution/#{reserve_acquisition_id}"
    state.pending_pair_evolution = { :id => id, :evolving => pokemon, :target => target_species,
      :outgoing => outgoing }
    return state.pending_pair_evolution
  end

  def self.finish_doubles_evolution(pending)
    return false unless pending && pending[:evolving].species == pending[:target]
    state = pivot_state
    return false unless state.pending_pair_evolution.equal?(pending)
    old = pending[:outgoing]
    index = $Trainer.party.index(old)
    staged = pending[:companion]
    return false unless index || (staged && $Trainer.party.include?(staged))
    replacement = pending[:companion] ||= build_evolution_companion(
      pending[:evolving], old, "#{pending[:id]}/partner")
    register_doubles_companion(replacement)
    pending[:awarded_partner_machines] ||= award_partner_machines(old, pending[:id])
    if index
      $Trainer.party[index] = replacement
      saved_team = $PokemonGlobal.pokemonSelectionOriginalParty
      saved_index = saved_team && saved_team.index(old)
      saved_team[saved_index] = replacement if saved_index
    end
    pending[:evolving].instance_variable_set(:@ironmon_doubles_debug_override, false)
    state.pending_pair_evolution = nil
    GameplayCollection::Ownership.poll("partner_replacement", false, true)
    announce_partner_machines(old, pending[:awarded_partner_machines])
    return true
  end

  def self.resume_doubles_transitions
    return false if @doubles_evolution_in_progress || doubles_battle_context
    state = pivot_state
    pending = state.pending_pair_evolution
    if pending
      if pending[:evolving].species == pending[:target]
        finish_doubles_evolution(pending)
      else
        scene = PokemonEvolutionScene.new
        scene.pbStartScreen(pending[:evolving], pending[:target])
        begin
          scene.pbEvolution(false)
        ensure
          scene.pbEndScreen
        end
      end
      return true
    end
    return false if state.doubles_capture_queue.empty?
    return finish_doubles_captures
  end

  def self.with_doubles_evolution_scene
    previous = @doubles_evolution_in_progress
    @doubles_evolution_in_progress = true
    return yield
  ensure
    @doubles_evolution_in_progress = previous
  end
end

module IronmonDoublesEvolutionScene
  def pbEvolution(cancancel = true, reversing = false)
    if !reversing && Ironmon.experimental_doubles? && Ironmon.usable_party.include?(@pokemon) &&
       !Ironmon.doubles_species_supported?(@newspecies)
      pbMessage(_INTL("This evolution has no partner in this run's species pool."))
      return false
    end
    return super
  end

  def pbEvolutionSuccess(reversing = false)
    return super unless !reversing && Ironmon.experimental_doubles?
    target = GameData::Species.get(@newspecies).id
    pending = Ironmon.prepare_doubles_evolution(@pokemon, target)
    return super if !pending
    begin
      return Ironmon.with_doubles_evolution_scene do
        result = super
        Ironmon.finish_doubles_evolution(pending)
        Ironmon.finish_doubles_captures unless Ironmon.doubles_battle_context
        result
      end
    ensure
      if @pokemon.species != target && Ironmon.pivot_state.pending_pair_evolution.equal?(pending)
        Ironmon.pivot_state.pending_pair_evolution = nil
      end
    end
  end
end

PokemonEvolutionScene.prepend(IronmonDoublesEvolutionScene)
