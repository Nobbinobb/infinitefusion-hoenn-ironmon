#===============================================================================
# Final pivot integration for story and party edge cases
#===============================================================================

module Ironmon
  def self.resolve_party_acquisition(pokemon, source, action_selector = nil)
    return false if !pokemon || !$Trainer || !$Trainer.party
    original_party = $Trainer.party.dup
    $Trainer.party.delete(pokemon)
    pokemon.ironmon_party_exclusion = nil
    result = intercept_acquisition(pokemon, source, action_selector)
    return result if result
    if !pivot_state.pending?
      pokemon.ironmon_party_exclusion = source
      $Trainer.party = original_party
    end
    return false
  end
end

alias ironmon_integration_original_hatch pbHatch
def pbHatch(pokemon)
  result = ironmon_integration_original_hatch(pokemon)
  if Ironmon.active?
    Ironmon.resolve_party_acquisition(pokemon, :egg_hatch)
  end
  return result
end

alias ironmon_integration_original_daycare_deposit pbDayCareDeposit
def pbDayCareDeposit(index)
  if Ironmon.active?
    pbMessage(_INTL("Ironmon does not allow Pokemon to be stored in Day Care."))
    return false
  end
  return ironmon_integration_original_daycare_deposit(index)
end
