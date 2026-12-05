module IronmonEarlyBalanceRuntimeTest
  def self.run
    active_profile = Ironmon.method(:active_generation_profile_id)
    area_catalog = Ironmon.method(:tracker_area_catalog_document)
    Ironmon.define_singleton_method(:active_generation_profile_id) { "early-balance-fixture" }
    Ironmon.define_singleton_method(:tracker_area_catalog_document) do |profile_id|
      profile_id == "early-balance-fixture" ? { "early_game_balance" => 1 } : {}
    end
    test_levels
  ensure
    Ironmon.define_singleton_method(:active_generation_profile_id, active_profile)
    Ironmon.define_singleton_method(:tracker_area_catalog_document, area_catalog)
  end

  def self.test_levels
    route_101 = {
      "map_id" => 5, "encounter_type" => "LandMorning",
      "minimum_level" => 2, "maximum_level" => 3
    }
    route_104 = {
      "map_id" => 12, "encounter_type" => "LandRain",
      "minimum_level" => 4, "maximum_level" => 5
    }
    raise "Route 101 grass should start at level 5" unless
      Ironmon.wild_slot_battle_levels(route_101) == [5]
    raise "The older profile should still produce levels 3 and 4" unless
      Ironmon.wild_slot_battle_levels(route_101, "old-profile-fixture") == [3, 4]
    raise "Route 104 grass should roll across all three levels" unless
      Ironmon.wild_slot_battle_levels(route_104) == [6, 7, 8]
    raise "Fishing should use normal level scaling" unless
      Ironmon.wild_slot_battle_levels(route_104.merge("encounter_type" => "OldRod")) == [6, 8]
    raise "A visible early grass fusion should average final levels" unless
      Ironmon.tracker_area_encounter_battle_levels(
        { "origin" => "overworld_same" }, [route_104, route_104]
      ) == [6, 7, 8]

    allen = GameData::Trainer.get(:YOUNGSTER, "Allen", 0)
    raise "Allen should battle at levels 4 and 6" unless
      allen.pokemon.map { |member| Ironmon.trainer_slot_battle_level(member[:level], allen, 10) } == [4, 6]
    raise "The same PBS trainer outside Route 102 should use normal scaling" unless
      Ironmon.trainer_slot_battle_level(5, allen, 19) == 8
    Ironmon.with_opening_rival_level do
      raise "The opening rival should battle at level 6" unless
        Ironmon.trainer_scaled_level(5) == 6
      raise "The rival bonus should be isolated from wild level scaling" unless
        Ironmon.scaled_level(5) == 8
    end
    raise "The rival level scope should be cleared" unless Ironmon.trainer_scaled_level(5) == 8
  end
end

IronmonEarlyBalanceRuntimeTest.run
