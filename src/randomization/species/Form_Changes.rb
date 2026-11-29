# Species IDs identify independently generated Pokémon, including forms.
# Native form numbers and sprite-only changes keep their usual behavior.
module Ironmon
  module PokemonSpeciesForms
    def changeFormSpecies(old_form, new_form)
      return if Ironmon.active?
      super
    end
  end

  module BattlerSpeciesForms
    def changeFormSpecies(old_form, new_form, animation = "UltraBurst2")
      return if Ironmon.active?
      super
    end

    def checkHPRelatedFormChange(new_hp)
      return if Ironmon.active?
      super
    end
  end

  module RelicSongBattleForm
    def pbEndOfMoveUsageEffect(user, targets, hits, switched_battlers)
      return if @id == :RELICSONG && Ironmon.active?
      super
    end
  end

  module RelicSongFieldMove
    def hasHandler(move)
      return false if move == :RELICSONG && Ironmon.active?
      super
    end

    def triggerCanUseMove(move, pokemon, show_message)
      return false if move == :RELICSONG && Ironmon.active?
      super
    end

    def triggerUseMove(move, pokemon)
      return false if move == :RELICSONG && Ironmon.active?
      super
    end
  end
end

Pokemon.prepend(Ironmon::PokemonSpeciesForms)
PokeBattle_Battler.prepend(Ironmon::BattlerSpeciesForms)
PokeBattle_Move_003.prepend(Ironmon::RelicSongBattleForm)
HiddenMoveHandlers.singleton_class.prepend(Ironmon::RelicSongFieldMove)

alias ironmon_original_change_oricorio_form changeOricorioForm
def changeOricorioForm(pokemon, form = nil)
  return false if Ironmon.active?
  return ironmon_original_change_oricorio_form(pokemon, form)
end
