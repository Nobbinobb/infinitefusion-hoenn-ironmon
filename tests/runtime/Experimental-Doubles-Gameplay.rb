# Uses the bundled engine's Pokémon, party, Bag, Pokédex and battle objects.
# A small fixed partner table keeps the battle and transition tests independent
# of the separately tested full seed generator.
module IronmonDoublesGameplayTests
  PARTNERS = { :PIKACHU => :EEVEE, :EEVEE => :PIKACHU,
    :RAICHU => :VAPOREON, :VAPOREON => :RAICHU,
    :BULBASAUR => :CHARMANDER, :CHARMANDER => :BULBASAUR,
    :DRATINI => :CLEFAIRY, :CLEFAIRY => :DRATINI,
    :B1H4 => :B25H133, :B25H133 => :B1H4, :B4H1 => :B133H25, :B133H25 => :B4H1 }.freeze

  class EvolutionAnimationStub
    class << self
      attr_accessor :answers, :seen
    end

    def pbStartScreen(pokemon, species)
      @pokemon, @newspecies = pokemon, species
      self.class.seen << pokemon
    end

    def pbEvolution(*)
      if self.class.answers.shift
        pbEvolutionSuccess
      else
        @pokemon.evolve_from_party = true
      end
    end

    def pbEvolutionSuccess(*)
      @pokemon.species = @newspecies
      @pokemon.calc_stats
    end

    def pbEndScreen
    end

    prepend IronmonDoublesEvolutionScene
  end

  def self.assert(value, message)
    raise "Experimental Doubles gameplay: #{message}" unless value
  end

  def self.with_evolution_notices
    @notices = []
    notices = @notices
    Ironmon.define_singleton_method(:pbMessage) { |message| notices << message }
    yield
  ensure
    Ironmon.singleton_class.remove_method(:pbMessage)
  end

  def self.acquire(pokemon, action, slot = 0)
    pending = Ironmon.pivot_state.begin_pivot(Ironmon.reserve_acquisition_id, {
      :source => :wild_catch, :candidate => pokemon,
      :original_pair_ids => Ironmon.usable_party.map { |entry| Ironmon.doubles_member_id(entry) } })
    Ironmon.resolve_pending_pivot(pending[:acquisition_id], proc { |choices|
      assert(choices.include?(action), "requested action is legal")
      [action, slot]
    })
  end

  def self.test_roster
    acquire(Pokemon.new(:PIKACHU, 50), :take, nil)
    first, second = Ironmon.usable_party
    assert([first.species, second.species] == [:PIKACHU, :EEVEE], "first catch establishes the canonical pair")
    known = Ironmon.pivot_state
    revision = known.caught_partners_revision
    assert(revision && known.caught_partners == { :PIKACHU => :EEVEE, :EEVEE => :PIKACHU }, "first catch records both directions")
    prior_save = Marshal.load(Marshal.dump(known))
    prior_save.remove_instance_variable(:@caught_partners)
    prior_save.remove_instance_variable(:@caught_partners_revision)
    assert(prior_save.caught_partners.empty? && !prior_save.caught_partners_revision, "acquisition lane IDs alone do not prove a wild catch")
    prior_save.remove_instance_variable(:@caught_partners)
    first.instance_variable_set(:@ironmon_collection_capture_outcome, "capture")
    assert(prior_save.caught_partners == known.caught_partners, "a retained capture receipt and original companion can restore older save evidence")
    first.remove_instance_variable(:@ironmon_collection_capture_outcome)
    assert([first, second].map { |pkmn| Ironmon.doubles_member_lane(pkmn) } == [0, 1], "initial lanes")
    ids = [first, second].map { |pkmn| Ironmon.doubles_member_id(pkmn) }
    assert(ids.uniq.length == 2 && !ids.include?(nil), "stable individual identities")
    choices = Ironmon.doubles_pivot_options([first, second], Pokemon.new(:BULBASAUR, 10))
    assert(choices == [:swap, :fuse, :fuse_partner], "one blind fusion per eligible runner")
    first.moves = [Pokemon::Move.new(:TACKLE)]
    second.moves = [Pokemon::Move.new(:GROWL)]
    first.item = :POTION
    second.item = :ANTIDOTE
    acquire(Pokemon.new(:BULBASAUR, 45), :swap, 1)
    assert(known.caught_partners[:CHARMANDER] == :BULBASAUR && known.caught_partners[:PIKACHU] == :EEVEE &&
      known.caught_partners_revision != revision, "a second-slot pivot remembers both the departing and incoming pair")
    second_revision = known.caught_partners_revision
    assert(Ironmon.usable_party.map(&:species) == [:CHARMANDER, :BULBASAUR], "the caught Pokemon occupies the selected second slot")
    machines = Ironmon.adaptive_machine_sets_state
    offer = machines[:pending_offers].last
    assert(machines[:stock].empty? && offer[:donor] == first.name && offer[:moves].first == :TACKLE,
      "only the unselected first runner supplies the AM replacement offer")
    assert($PokemonBag.pbQuantity(:POTION) == 1 && $PokemonBag.pbQuantity(:ANTIDOTE) == 1, "both outgoing held items return")
    acquire(Pokemon.new(:PIKACHU, 50), :swap)
    assert(known.caught_partners_revision == second_revision, "a repeated catch leaves the disclosure revision unchanged")
    $Trainer.party.reverse!
    first, second = Ironmon.usable_party
    second.level = 52
    first.level = 54
    first.calc_stats
    first.hp = 17
    first.status = :POISON
    first.item = :POTION
    first.moves = [Pokemon::Move.new(:TACKLE)]
    machines_before_evolution = Ironmon.adaptive_machine_sets_state
    pending = Ironmon.prepare_doubles_evolution(second, :RAICHU)
    assert(!pending[:companion], "companion generation waits for the evolved species to settle")
    second.species = :RAICHU
    second.calc_stats
    assert(Ironmon.finish_doubles_evolution(pending), "successful evolution commits")
    mate, evolved = Ironmon.usable_party
    assert(mate.level == 54, "outgoing higher level is preserved")
    assert(mate.species == :VAPOREON && evolved.equal?(second), "second-slot evolution replaces only its teammate")
    assert(mate.item_id == :POTION && mate.status == :POISON &&
      mate.hp == Ironmon.scaled_transformation_hp(17, first.totalhp, mate.totalhp), "held item and damaged status survive replacement")
    assert(Ironmon.doubles_member_lane(mate) == 1 && Ironmon.doubles_member_lane(evolved) == 0, "lanes survive menu reorder")
    assert(!Ironmon.finish_doubles_evolution(pending) && Ironmon.adaptive_machine_sets_state.equal?(machines_before_evolution),
      "evolution neither issues AMs nor stages a pivot offer")
    assert(@notices.empty?, "evolution does not prompt for an AM replacement")
    replacement = Pokemon.new(:BULBASAUR, 10)
    Ironmon.replace_doubles_debug_member(mate, replacement)
    assert(Ironmon.usable_party == [replacement, evolved] && Ironmon.doubles_pair_debug_override?, "individual debug override leaves teammate")
    Ironmon.replace_doubles_debug_member(replacement, Pokemon.new(:PIKACHU, 60), true)
    assert(Ironmon.usable_party.map(&:species) == [:PIKACHU, :EEVEE] && Ironmon.usable_party.last.level == 60 &&
      !Ironmon.doubles_pair_debug_override?, "debug reconciliation, evolving member higher")
    round_trip = Marshal.load(Marshal.dump(Ironmon.usable_party))
    assert(round_trip.map { |pkmn| Ironmon.doubles_member_lane(pkmn) } == [1, 0], "saved lanes survive reload")
  end

  def self.test_tracker
    variables = [:@tracker_battle, :@tracker_battle_id, :@tracker_battle_command,
                 :@tracker_pending_battle_item, :@tracker_enemy_battlers, :@tracker_member_summary_caches]
    saved = variables.map { |name| Ironmon.instance_variable_get(name) }
    Ironmon.instance_variable_set(:@tracker_battle, nil)
    Ironmon.instance_variable_set(:@tracker_battle_id, nil)
    Ironmon.instance_variable_set(:@tracker_battle_command, nil)
    Ironmon.instance_variable_set(:@tracker_pending_battle_item, nil)
    first, second = Ironmon.usable_party
    actor, recipient = [first, second].map { |pokemon| Ironmon.doubles_member_id(pokemon) }
    members = Ironmon.tracker_player_roster["members"]
    assert(members.map { |row| row["member_id"] } == [actor, recipient], "recovery exposes both retained IDs in native order")
    assert(members.map { |row| row["species_id"] } == [first, second].map { |pkmn| Ironmon.tracker_species_id(pkmn) },
      "each tracker member has its own species and data")
    assert(Ironmon.tracker_debug_resolve_pokemon({ "target" => "player", "member_id" => recipient }).equal?(second),
      "diagnostics resolve the other individual")
    assert(Ironmon::GameplayCollection.owned_actor_ref(second)["usable_runner"], "the second runner owns its resource outcomes")
    Ironmon.instance_variable_set(:@tracker_battle_id, "target-test")
    Ironmon.instance_variable_set(:@tracker_enemy_battlers, {})
    Ironmon.instance_variable_set(:@tracker_battle_command, {
      "interrupt_depth" => 1, "actor_id" => actor, "command_id" => "action-3" })
    payload = { "actor_id" => actor, "recipient_id" => recipient, "command_id" => "action-3", "item_id" => "POTION" }
    $PokemonBag.pbStoreItem(:POTION)
    $PokemonBag.pbStoreItem(:ETHER)
    $PokemonBag.pbStoreItem(:POKEBALL)
    assert(!Ironmon.request_tracker_battle_item(payload.merge("actor_id" => recipient), "target-test")["accepted"], "reject other actor")
    assert(!Ironmon.request_tracker_battle_item(payload.merge("command_id" => "action-2"), "target-test")["accepted"], "reject stale menu")
    assert(!Ironmon.request_tracker_battle_item(payload.merge("recipient_id" => "departed"), "target-test")["accepted"], "reject stale recipient")
    assert(!Ironmon.request_tracker_battle_item(payload.merge("item_id" => "ETHER", "move_index" => 10), "target-test")["accepted"], "reject stale move")
    assert(!Ironmon.request_tracker_battle_item(payload.merge("item_id" => "POKEBALL", "target_position" => 1, "enemy_id" => "departed"), "target-test")["accepted"],
      "reject empty target position")
    assert(Ironmon.request_tracker_battle_item(payload, "target-test")["accepted"], "select the teammate as the item recipient")
    selection = Ironmon.consume_tracker_battle_item
    assert(selection["actor_id"] == actor && selection["recipient_id"] == recipient, "queued action keeps source and recipient")
  ensure
    variables.each_with_index { |name, index| Ironmon.instance_variable_set(name, saved[index]) } if saved
  end

  def self.test_hp
    donor, recipient = Ironmon.usable_party
    $PokemonSystem.no_reviving = true
    [51, 2, 1].each do |hp|
      donor.hp = hp
      recipient.hp = 0
      Ironmon.share_doubles_hp([recipient, donor])
      assert(donor.hp == [hp - hp / 2, 1].max && recipient.hp == [hp / 2, 1].max, "post-battle HP split at #{hp}")
      assert($PokemonSystem.no_reviving, "native revive policy restored")
      assert(!Ironmon.share_doubles_hp([donor, recipient]), "two survivors do not share HP again")
    end
    large = Pokemon.new(:BLISSEY, 100)
    small = Pokemon.new(:SHEDINJA, 10)
    small.hp = 0
    before = large.hp
    Ironmon.share_doubles_hp([large, small])
    assert(small.hp == small.totalhp && large.hp == before - small.hp, "recipient cap leaves surplus with donor")
  end

  def self.test_evolution_order
    factory = PokemonEvolutionScene.singleton_class
    factory.alias_method(:doubles_test_original_new, :new)
    factory.define_method(:new) { EvolutionAnimationStub.new }
    [[true], [false, true], [false, false]].each do |answers|
      acquire(Pokemon.new(:PIKACHU, 20), :swap)
      first, second = Ironmon.usable_party
      first.define_singleton_method(:check_evolution_on_level_up) { :RAICHU }
      second.define_singleton_method(:check_evolution_on_level_up) { :VAPOREON }
      context = { :members => [first, second], :starting_levels => [19, 19] }
      EvolutionAnimationStub.answers = answers.dup
      EvolutionAnimationStub.seen = []
      Ironmon.check_doubles_battle_evolutions(context)
      assert(EvolutionAnimationStub.seen == [first, second].take(answers.length), "original slot order and cancellation #{answers}")
      assert(Ironmon.usable_party.map(&:species) == (answers.any? ? [:RAICHU, :VAPOREON] : [:PIKACHU, :EEVEE]), "evolution pair reconciliation #{answers}")
      assert(!answers.all? { |value| !value } || first.evolve_from_party && second.evolve_from_party, "both cancellations preserve native party-menu evolution")
      unchanged = Ironmon.usable_party
      EvolutionAnimationStub.seen = []
      Ironmon.check_doubles_battle_evolutions({ :members => unchanged, :starting_levels => unchanged.map(&:level) })
      assert(EvolutionAnimationStub.seen.empty?, "no retroactive evolution in next fight without a level gain")
    end
  ensure
    if factory && factory.method_defined?(:doubles_test_original_new)
      factory.alias_method(:new, :doubles_test_original_new)
      factory.remove_method(:doubles_test_original_new)
    end
  end

  def self.test_evolved_growth_curve
    [false, true].each do |interrupt_registration|
      acquire(Pokemon.new(:DRATINI, 31), :swap)
      evolving, retiring = Ironmon.usable_party
      retiring.level = 20
      retiring.calc_stats
      retiring.hp = 7
      retiring.status = :POISON
      retiring.item = :ANTIDOTE
      retiring.moves = [Pokemon::Move.new(:TACKLE)]
      old_max_hp = retiring.totalhp
      pending = Ironmon.prepare_doubles_evolution(evolving, :PIKACHU)
      before = Marshal.load(Marshal.dump(Ironmon.adaptive_machine_sets_state))
      assert(evolving.level == 31 && evolving.growth_rate.id == :Slow, "original Dratini uses the slow curve")
      evolving.species = :PIKACHU
      assert(evolving.level == 33 && evolving.growth_rate.id == :Medium, "same EXP settles at level 33 on Pikachu's curve")
      if interrupt_registration
        register = Ironmon.method(:register_doubles_companion)
        begin
          Ironmon.define_singleton_method(:register_doubles_companion) { |partner| throw :interrupted, partner.personalID }
          staged_id = catch(:interrupted) { Ironmon.finish_doubles_evolution(pending) }
        ensure
          Ironmon.define_singleton_method(:register_doubles_companion, register)
        end
      end
      $Trainer, $PokemonGlobal, $PokemonBag = Marshal.load(Marshal.dump([$Trainer, $PokemonGlobal, $PokemonBag]))
      assert(Ironmon.resume_doubles_transitions, "reload finishes the native species transition")
      evolved, mate = Ironmon.usable_party
      expected = Pokemon.new(:EEVEE, 33)
      assert(mate.level == evolved.level && mate.moves.map(&:id) == expected.moves.map(&:id) && mate.hasMove?(:BATONPASS),
        "companion learns the actual settled level's complete native moveset")
      assert(mate.hp == Ironmon.scaled_transformation_hp(7, old_max_hp, mate.totalhp) &&
        mate.status == :POISON && mate.item_id == :ANTIDOTE, "HP and status scale to the final level and the held item transfers")
      assert(!interrupt_registration || mate.personalID == staged_id, "retry keeps the generated partner's identity")
      assert(!Ironmon.resume_doubles_transitions && Ironmon.adaptive_machine_sets_state == before,
        "resuming the settled evolution keeps AM sets and stock intact")
    end
  end

  def self.test_fusion_transitions
    singleton = Ironmon.singleton_class
    methods = [:player_fusion_species, :record_player_fusion_discovery, :paired_custom_fusion_species, :player_fusion_mapper]
    methods.each { |name| singleton.alias_method(:"doubles_test_original_#{name}", name) }
    oriented = []
    singleton.define_method(:player_fusion_species) { |_body, _head| :B1H4 }
    singleton.define_method(:record_player_fusion_discovery) { |body, head, _result| oriented << [body.species, head.species] }
    singleton.define_method(:paired_custom_fusion_species) { |_species| :B4H1 }
    mapper = Object.new
    mapper.define_singleton_method(:canonical_material_ids) do |id|
      raise "Unexpected caught fusion #{id}" unless id == GameData::Species.get(:B1H4).id_number
      [25, 133]
    end
    singleton.define_method(:player_fusion_mapper) { mapper }
    [:fuse, :fuse_partner].each_with_index do |action, slot|
      acquire(Pokemon.new(:PIKACHU, 30), :swap)
      original = Ironmon.usable_party
      owned = original[slot]
      owned.name = "Toast"
      owned.moves = [Pokemon::Move.new(:GROWL)]
      original[1-slot].moves = [Pokemon::Move.new(:TACKLE), Pokemon::Move.new(:STRUGGLE)]
      stock = Ironmon.partner_machine_state[:stock].dup
      candidate = slot.zero? ? :DRATINI : :BULBASAUR
      acquire(Pokemon.new(candidate, 30), action, slot)
      result = Ironmon.usable_party[slot]
      assert(!result.nicknamed? && result.name == result.speciesName && result.original_body.name == "Toast",
        "fusion starts with its species name and preserves the original material")
      context = Ironmon::Nicknames.context(result, slot + 1)
      assert(context["fusion"] && context["components"] == [owned.speciesName, result.original_head.speciesName],
        "nickname context contains only the player's known fusion ingredients")
      partner = Ironmon::Nicknames.context(Ironmon.usable_party[1 - slot], 2 - slot)
      assert(partner["fusion"] && !partner.key?("components"), "unrevealed fusion components stay private")
      assert(result.species == :B1H4 && Ironmon.usable_party[1 - slot].species == :B25H133,
        "owned material slot retained in #{action}")
      assert(Ironmon.pivot_state.caught_partners[:B1H4] == :B25H133, "a fusion pivot records the resulting partnership")
      assert(!Ironmon.pivot_state.caught_partners.key?(:DRATINI), "catching a material and fusing it never reveals its unused partner")
      assert(Ironmon.doubles_member_id(result) == Ironmon.doubles_member_id(owned), "fused individual keeps material lineage")
      order = [owned.species, candidate]
      assert(oriented.last == order && result.original_body.species == owned.species && result.original_head.species == candidate,
        "same fusion orientation and discovery as the single-run pivot for #{action}")
      machines = Ironmon.adaptive_machine_sets_state
      offer = machines[:pending_offers].last
      assert(machines[:stock] == stock && offer[:moves] == [:TACKLE, :STRUGGLE],
        "the unselected runner's exact moves are offered on fusion")
    end
    [:swap, :swap_and_reverse, :swap_and_unfuse].each do |action|
      catch = Ironmon.mark_caught_fusion(Pokemon.new(:B1H4, 30))
      catch.hp = 7
      acquire(catch, action, 1)
      mate, retained = Ironmon.usable_party
      if action == :swap_and_unfuse
        assert([:PIKACHU, :EEVEE].include?(retained.species),
          "unfusion keeps an actual recipe material even when both display components differ")
      end
      assert(PARTNERS.fetch(retained.species) == mate.species, "partner follows retained transformed species for #{action}")
      assert([retained, mate].none? { |pkmn| pkmn.ironmon_transformation_right == Ironmon::TRANSFORMATION_RIGHT_CAUGHT_PIVOT },
        "one-time caught-fusion rights close after #{action}")
    end
    incoming = Pokemon.new(:BULBASAUR, 30)
    $Trainer.party = Marshal.load(Marshal.dump(Ironmon.usable_party))
    mate, retained = Ironmon.usable_party
    assert([mate, retained].all? { |member| Ironmon.unfusion_action_spent?(member) },
      "both runners retain their unfusion markers on reload")
    assert(Ironmon.doubles_pivot_options([mate, retained], incoming) == [:swap],
      "neither slot may fuse after the team unfuses, including after reload")
    target = mate.species == :PIKACHU ? :RAICHU : :VAPOREON
    pending = Ironmon.prepare_doubles_evolution(mate, target)
    mate.species = target
    with_evolution_notices { assert(Ironmon.finish_doubles_evolution(pending), "the old partner can evolve") }
    assert(Ironmon.doubles_pivot_options(Ironmon.usable_party, incoming) == [:swap],
      "evolving the partner preserves the spent action after the original unfusion result leaves")
    acquire(Pokemon.new(:PIKACHU, 30), :swap, 1)
    fresh_pair = Ironmon.usable_party
    assert(Ironmon.doubles_pivot_options(fresh_pair, incoming) == [:swap, :fuse, :fuse_partner],
      "a fresh pair can fuse from either slot")
  ensure
    methods.to_a.each do |name|
      backup = :"doubles_test_original_#{name}"
      next unless singleton.method_defined?(backup)
      singleton.alias_method(name, backup)
      singleton.remove_method(backup)
    end
  end

  def self.test_battle
    primary = Pokemon.new(:PIKACHU, 17)
    owner = NPCTrainer.new("Opponent", :YOUNGSTER)
    owner.party = [primary]
    Ironmon.with_doubles_battle(:trainer) do
      battle = PokeBattle_Battle.new(nil, $Trainer.party, owner.party, $Trainer, owner)
      pbPrepareBattle(battle)
      battle.pbEnsureParticipants
      assert(battle.pbParty(1).map(&:species) == [:PIKACHU, :EEVEE] && battle.pbParty(1).last.level == primary.level,
        "a lone final trainer opponent gets its equal-level partner")
      assert(battle.pbSideSize(0) == 2 && battle.pbSideSize(1) == 2 && owner.party == [primary], "2v2 keeps the original story trainer untouched")
    end
    owner.party << Pokemon.new(:RAICHU, 16)
    Ironmon.with_doubles_battle(:trainer) do
      battle = PokeBattle_Battle.new(nil, $Trainer.party, owner.party, $Trainer, owner)
      assert(battle.pbParty(1).equal?(owner.party) && battle.opponent.first.equal?(owner), "multi-member opponent stays unchanged")
    end
    rivals = [:RIVAL2, :LEADER_Wattson].map { |type| NPCTrainer.new("Story", type) }
    rivals.each do |trainer|
      trainer.party = [primary]
      Ironmon.with_doubles_battle(:trainer) do
        battle = PokeBattle_Battle.new(nil, $Trainer.party, trainer.party, $Trainer, trainer)
        assert(battle.opponent.length == 1 && battle.opponent.first.trainer_type == trainer.trainer_type &&
          battle.pbParty(1).size == 2 && trainer.party == [primary], "story owner and repeatable roster for #{trainer.trainer_type}")
      end
    end
    Ironmon.with_doubles_battle(:trainer) do
      battle = PokeBattle_Battle.new(nil, $Trainer.party, [primary, primary.clone], $Trainer, rivals)
      battle.party2starts = [0, 1]
      pbPrepareBattle(battle)
      battle.pbEnsureParticipants
      assert(battle.opponent == rivals && battle.pbParty(1).length == 2 && battle.pbSideSize(1) == 2, "two opposing owners keep their one-member teams")
    end
    Ironmon.with_doubles_battle(:wild) do
      assert(Ironmon.queue_doubles_capture(primary) && Ironmon.queue_doubles_capture(primary) &&
        Ironmon.pivot_state.doubles_capture_queue.length == 1, "capture queue deduplicates repeated storage callbacks")
    end
    guest = NPCTrainer.new("Guest", :YOUNGSTER)
    guest.party = [Pokemon.new(:BULBASAUR, 10)]
    Ironmon.with_doubles_battle(:trainer) do
      battle = PokeBattle_Battle.new(nil, $Trainer.party + guest.party, owner.party, [$Trainer, guest], owner)
      battle.party1starts = [0, 2]
      $Trainer.party.each { |pkmn| pkmn.hp = 0 }
      battle.pbJudge
      assert(battle.decision == 2 && guest.party.first.able?, "both owned members fainting loses even with an able guest")
    end
    assert(!Ironmon.doubles_battle_context, "battle context released between fights")
  end

  def self.test_capture_menu
    pair = [:POLIWRATH, :LYCANROC_D].map { |species| Pokemon.new(species, 22) }
    candidate = Pokemon.new(:TANGELA, 10)
    actions = Ironmon.doubles_pivot_options(pair, candidate)
    prompts = []
    replies = [0, -1, 0, 1, 2, 0]
    singleton = Ironmon.singleton_class
    previous = singleton.instance_method(:pbMessage) if singleton.instance_methods(false).include?(:pbMessage)
    singleton.define_method(:pbMessage) do |_prompt, labels, _cancel|
      prompts << labels
      replies.shift
    end
    assert(Ironmon.choose_doubles_pivot(pair, candidate, actions) == [:swap, 1], "Back returns from the slot selector before committing a swap")
    assert(prompts == [["Swap", "Fuse with Poliwrath", "Fuse with Lycanroc"], pair.map(&:name)] * 2,
      "the catch menu shows one fusion per runner and names both swap targets")
    assert(Ironmon.choose_doubles_pivot(pair, candidate, actions) == [:fuse_partner, 1] && prompts.size == 5,
      "choosing a fusion partner needs one decision")
    assert(Ironmon.choose_doubles_pivot([], candidate, [:take]) == [:take, nil], "a first acquisition needs no displaced runner")
  ensure
    singleton.remove_method(:pbMessage) if singleton
    singleton.define_method(:pbMessage, previous) if previous
  end

  def self.test_capture_after_battle_return
    host = Object.new
    host.define_singleton_method(:ironmon_failure_original_after_battle) { |*_args| }
    queue = Ironmon.pivot_state.doubles_capture_queue
    trace = []
    singleton = Ironmon.singleton_class
    finish = Ironmon.method(:finish_doubles_captures)
    singleton.define_method(:finish_doubles_captures) { trace << :menu; true }
    result = Ironmon.with_doubles_battle(:wild) do
      Ironmon.doubles_battle_context[:settled] = true
      queue << { :id => "presentation" }
      host.send(:pbAfterBattle, 4, false)
      trace << :map_visible
      4
    end
    assert(result == 4 && trace == [:map_visible, :menu], "the captured pair is offered after the native battle fade returns")
  ensure
    singleton.define_method(:finish_doubles_captures, finish) if finish
    queue.delete_if { |entry| entry[:id] == "presentation" } if queue
  end

  def self.test_wild_battlers
    rules = $PokemonTemp.battleRules.dup
    pair = Ironmon.usable_party
    foes = [:PIKACHU, :EEVEE, :BULBASAUR].map { |species| Pokemon.new(species, 5) }
    target = GameData::Target.get(:NearFoe)
    [nil, "1v2", "1v3"].each_with_index do |format, i|
      setBattleRule(format) if format
      wilds = foes.first(i + 1).map(&:clone)
      Ironmon.with_doubles_battle(:wild) do
        battle = PokeBattle_Battle.new(nil, $Trainer.party, wilds, $Trainer, nil)
        pbPrepareBattle(battle)
        battle.pbEnsureParticipants
        battle.pbSetUpSides
        assert(battle.sideSizes == [2, wilds.size], "both runners enter against the generated wild party")
        runners, opponents = battle.battlers.compact.partition(&:pbOwnedByPlayer?)
        assert(runners.map(&:pokemon) == pair && opponents.map(&:pokemon) == wilds, "native send-outs preserve all individual Pokémon")
        assert(runners.all? { |runner| opponents.any? { |foe| battle.pbMoveCanTarget?(runner.index, foe.index, target) } } &&
          opponents.all? { |foe| runners.any? { |runner| battle.pbMoveCanTarget?(foe.index, runner.index, target) } },
          "all participants have a reachable enemy")
        assert(runners.none? { |runner| battle.pbCanChooseNonActive?(runner.index) }, "neither deployed runner is a switch-in")
        assert(ItemHandlers.triggerCanUseInBattle(:POKEBALL, wilds.first, opponents.first, nil, true, battle, nil, false),
          "having both runners deployed permits targeting a wild Pokémon with a ball")
        test_tracker_departures(*opponents) if opponents.length == 3
      end
    end
    guest = NPCTrainer.new("Guest", :YOUNGSTER)
    guest.party = [Pokemon.new(:CHARMANDER, 5)]
    Ironmon.with_doubles_battle(:wild) do
      battle = PokeBattle_Battle.new(nil, pair + guest.party, foes.first(2), [$Trainer, guest], nil)
      battle.party1starts = [0, pair.length]
      pbPrepareBattle(battle)
      battle.pbEnsureParticipants
      battle.pbSetUpSides
      assert(battle.sideSizes == [3, 2] && battle.battlers.values_at(0, 2, 4).map(&:pokemon) == pair + guest.party &&
        !battle.battlers[4].pbOwnedByPlayer?, "an existing NPC ally has its own slot beside both runners")
    end
    previous_party = $Trainer.party
    $Trainer.party = [pair.first.clone, pair.last]
    $Trainer.party.first.hp = 0
    Ironmon.with_doubles_battle(:wild) do
      battle = PokeBattle_Battle.new(nil, $Trainer.party, foes, $Trainer, nil)
      pbPrepareBattle(battle)
      battle.pbEnsureParticipants
      battle.pbSetUpSides
      assert(battle.sideSizes == [1, 3] && battle.battlers[0].pokemon.equal?(pair.last),
        "one able runner takes the field without reducing a wild group")
    end
  ensure
    $Trainer.party = previous_party if previous_party
    $PokemonTemp.battleRules.replace(rules)
  end

  def self.test_tracker_trainer_parties
    fields = [:@tracker_connection, :@tracker_battle, :@tracker_battle_id, :@tracker_enemy_battlers,
      :@tracker_trainer_parties, :@tracker_next_enemy_state_at]
    saved = fields.map { |field| Ironmon.instance_variable_get(field) }
    trainers = Array.new(2) { NPCTrainer.new("Opponent", :YOUNGSTER) }
    opponents = [:EEVEE, :PIKACHU, :RAICHU, :BULBASAUR].map { |id| Pokemon.new(id, 12) }
    opponents[1].hp -= 1
    opponents[2].status = :POISON
    opponents[3].hp = 0
    events = []
    connection = Object.new
    connection.define_singleton_method(:send_event) { |name, payload| events << [name, payload] }
    battle = PokeBattle_Battle.new(nil, $Trainer.party, opponents, $Trainer, trainers)
    battle.party2starts = [0, 2]
    values = [connection, battle, "trainer-test", {}, nil, nil]
    fields.zip(values) { |field, value| Ironmon.instance_variable_set(field, value) }
    assert(Ironmon.tracker_battle_snapshot["trainer_parties"] == [%w[healthy damaged], %w[damaged defeated]],
      "recovery groups HP loss, status and fainting by trainer without revealing hidden members")
    Ironmon.update_tracker_enemies
    Ironmon.instance_variable_set(:@tracker_next_enemy_state_at, nil)
    Ironmon.update_tracker_enemies
    assert(events.length == 1, "unchanged opposing party conditions are suppressed")
    opponents[2].hp = 0
    opponents[1].hp = opponents[1].totalhp
    Ironmon.instance_variable_set(:@tracker_next_enemy_state_at, nil)
    Ironmon.update_tracker_enemies
    assert(events.length == 2 && events.last.first == "trainer_parties_changed" &&
      events.last.last["trainer_parties"] == [%w[healthy healthy], %w[defeated defeated]],
      "healing and fainting update party indicators even with no active battler")
    wild = PokeBattle_Battle.new(nil, $Trainer.party, opponents.first(2), $Trainer, nil)
    Ironmon.instance_variable_set(:@tracker_battle, wild)
    assert(!Ironmon.tracker_battle_snapshot.key?("trainer_parties"), "wild battles omit trainer party indicators")
  ensure
    fields.zip(saved) { |field, value| Ironmon.instance_variable_set(field, value) }
  end

  def self.test_tracker_departures(fainted, caught, switching)
    fields = [:@tracker_connection, :@tracker_battle_id, :@tracker_enemy_battlers, :@tracker_enemy_pokemon_ids,
      :@tracker_enemy_json, :@tracker_enemy_move_signatures, :@tracker_enemy_abilities, :@tracker_next_enemy_state_at]
    saved = fields.map { |field| Ironmon.instance_variable_get(field) }
    events = []
    connection = Object.new
    connection.define_singleton_method(:send_event) { |name, payload| events << [name, payload] }
    opponents = [fainted, caught, switching]
    ids = opponents.to_h { |battler| [battler.index, Ironmon.tracker_enemy_id(battler.pokemon)] }
    values = [connection, "departure-test", opponents.to_h { |battler| [battler.index, battler] },
      ids.dup, {}, {}, {}, nil]
    fields.zip(values) { |field, value| Ironmon.instance_variable_set(field, value) }
    previous_hp = fainted.hp
    fainted.hp = 0
    caught.pbReset
    switching.pbInitialize(Pokemon.new(switching.pokemon.species, 5), switching.pokemonIndex)
    assert(Ironmon.tracker_enemy_snapshots.empty?, "a reconnect omits fainted, caught and not-yet-announced replacement opponents")
    Ironmon.update_tracker_enemies
    expected = ids.map { |position, id| ["enemy_left_field", {"position" => position, "enemy_id" => id}] }
    assert(events == expected && Ironmon.tracker_enemy_snapshots.empty?, "vacated native slots notify the tracker with their original identities")
  ensure
    fainted.hp = previous_hp if previous_hp
    fields.zip(saved) { |field, value| Ironmon.instance_variable_set(field, value) }
  end

  def self.test_tracker_weight_move_power
    fields = [:@tracker_battle, :@tracker_battle_command, :@tracker_selected_target_position,
      :@tracker_enemy_pokemon_ids, :@tracker_move_power_catalog]
    saved = fields.map { |field| Ironmon.instance_variable_get(field) }
    previous_party = $Trainer.party
    heavy_slam_user = Pokemon.new(:SNORLAX, 50)
    heavy = Pokemon.new(:LAPRAS, 50)
    heavy.item = :FLOATSTONE
    heavy.ability = :LIGHTMETAL
    light = Pokemon.new(:PIKACHU, 50)
    $Trainer.party = [heavy_slam_user, Pokemon.new(:EEVEE, 50)]
    catalog = [:HEAVYSLAM, :HEATCRASH, :LOWKICK, :GRASSKNOT].to_h { |id| [id.to_s, { "mode" => "calculated" }] }

    Ironmon.with_doubles_battle(:wild) do
      battle = PokeBattle_Battle.new(nil, $Trainer.party, [heavy, light], $Trainer, nil)
      pbPrepareBattle(battle)
      battle.pbEnsureParticipants
      battle.pbSetUpSides
      user, heavy_target, light_target = battle.battlers.values_at(0, 1, 3)
      ids = [heavy_target, light_target].to_h { |target| [target.index, Ironmon.tracker_enemy_id(target.pokemon)] }
      fields.zip([battle, { "battler_index" => user.index }, nil, ids, catalog]) do |field, value|
        Ironmon.instance_variable_set(field, value)
      end
      power = lambda do |id, battler = user|
        Ironmon.tracker_move_snapshot(Pokemon::Move.new(id), battler, heavy_slam_user)
          .fetch("power_presentation").fetch("display")
      end

      assert(catalog.keys.all? { |id| power.call(id.to_sym) == "???" },
        "weight-based moves show unknown power before a Doubles target is selected")
      assert(power.call(:HEAVYSLAM, nil) == "???", "no active target produces an unknown preview")
      Ironmon.instance_variable_set(:@tracker_selected_target_position, heavy_target.index)
      assert([:HEAVYSLAM, :HEATCRASH].all? { |id| power.call(id) == "60" },
        "highlighting the heavier foe shows its relative-weight power")
      assert([:LOWKICK, :GRASSKNOT].all? { |id| power.call(id) == "120" },
        "moves based on the target's weight show a single native power")
      native_move = PokeBattle_Move.from_pokemon_move(battle, Pokemon::Move.new(:HEAVYSLAM))
      assert(native_move.pbBaseDamage(1, user, heavy_target) != 60, "the preview excludes hidden opponent weight modifiers")
      heavy_target.effects[PBEffects::WeightChange] = -1000
      assert(power.call(:HEAVYSLAM) == "80", "an announced weight change affects the preview")
      user.item = :FLOATSTONE
      assert(power.call(:HEAVYSLAM) == "40", "the player's known held item affects the preview")
      ids.delete(heavy_target.index)
      assert(power.call(:HEAVYSLAM) == "???", "a highlighted but unannounced opponent has no weight preview")
      Ironmon.instance_variable_set(:@tracker_selected_target_position, nil)
      assert(power.call(:HEAVYSLAM) == "???", "clearing the target restores unknown power in Doubles")
      heavy_target.hp = 0
      assert(power.call(:HEAVYSLAM) == "120", "the sole remaining opponent is an unambiguous target")
    end
  ensure
    $Trainer.party = previous_party
    fields.zip(saved) { |field, value| Ironmon.instance_variable_set(field, value) }
  end

  def self.test_settlement_and_capture_replay
    acquire(Pokemon.new(:PIKACHU, 40), :swap)
    donor, recipient = Ironmon.usable_party
    donor.hp = 21
    recipient.hp = 0
    scene = Object.new
    scene.define_singleton_method(:pbDisplayMessage) { |_message, *_args| }
    scene.define_singleton_method(:pbEndBattle) { |_decision| }
    Ironmon.with_doubles_battle(:wild) do
      battle = PokeBattle_Battle.new(scene, $Trainer.party, [Pokemon.new(:EEVEE, 5)], $Trainer, nil)
      battle.decision = 3
      assert(battle.pbEndOfBattle == 3 && donor.hp == 11 && recipient.hp == 10, "native flee settlement revives original individual before capture storage")
      assert(Ironmon.doubles_battle_context[:terminal_fainted] == [false, true], "terminal faint evidence retained across recovery")
    end
    Ironmon.pivot_state.doubles_capture_queue.clear
    Ironmon.adaptive_machine_sets_state[:pending_offers].clear
    captures = [:BULBASAUR, :PIKACHU].map { |species| Pokemon.new(species, 8) }
    Ironmon.with_doubles_battle(:wild) { captures.each { |pokemon| Ironmon.queue_doubles_capture(pokemon) } }
    receipts = Ironmon.pivot_state.doubles_capture_queue.map { |entry| entry[:id] }
    state = Ironmon.pivot_state
    state.begin_pivot(receipts[0], { :source => :wild_catch, :candidate => captures[0], :chosen_pair_action => :swap, :chosen_pair_slot => 0,
      :original_pair_ids => Ironmon.usable_party.map { |member| Ironmon.doubles_member_id(member) } })
    $Trainer, $PokemonGlobal, $PokemonBag = Marshal.load(Marshal.dump([$Trainer, $PokemonGlobal, $PokemonBag]))
    selector = Ironmon.method(:choose_doubles_pivot)
    Ironmon.define_singleton_method(:choose_doubles_pivot) { |_pair, _candidate, _choices| [:swap, 0] }
    backup = :doubles_capture_test_message
    Object.alias_method(backup, :pbMessage)
      notices = []
      Object.define_method(:pbMessage) { |message, *_args| notices << message }
      naming = []
      swap_prompts = []
      entered = []
      prompts = Object.instance_method(:pbConfirmMessage)
      entry = Object.instance_method(:pbEnterPokemonName)
      Object.define_method(:pbConfirmMessage) do |question|
        if question.start_with?("Replace a set")
          swap_prompts << question
          false
        else
          naming << question
          true
        end
      end
      Object.define_method(:pbEnterPokemonName) do |_label, _min, _max, _initial, member|
        entered << member
        $PokemonSystem.prompt_nicknames = false if entered.length == 2
        "Runner #{entered.length}"
      end
      $PokemonSystem.prompt_nicknames = true
    assert(Ironmon.finish_doubles_captures && Ironmon.usable_party.map(&:species) == [:PIKACHU, :EEVEE], "multiple capture decisions replay in native order after reload")
      assert(naming.length == 1 && entered.map(&:species) == [:BULBASAUR, :CHARMANDER] &&
        entered.map(&:name) == ["Runner 1", "Runner 2"] && Ironmon.usable_party.none?(&:nicknamed?),
        "a committed pivot names each retained runner in order and immediately respects turning prompts off")
      assert(swap_prompts.length == 2 && Ironmon.adaptive_machine_sets_state[:pending_offers].empty?,
        "each successful pivot offers one AM swap even when nickname prompts are disabled")
    assert(receipts.all? { |id| Ironmon.pivot_state.completed?(id) } && Ironmon.pivot_state.doubles_capture_queue.empty?, "each individual capture receipt completes once")
    assert(Ironmon.finish_doubles_captures, "duplicate drain is a no-op")
  ensure
      Object.define_method(:pbConfirmMessage, prompts) if prompts
      Object.define_method(:pbEnterPokemonName, entry) if entry
    Ironmon.define_singleton_method(:choose_doubles_pivot, selector) if selector
    if backup && Object.private_method_defined?(backup)
      Object.alias_method(:pbMessage, backup)
      Object.remove_method(backup)
      Object.send(:private, :pbMessage)
    end
  end

  def self.test_swap_am_retry
    acquire(Pokemon.new(:PIKACHU, 25), :swap)
    first, second = Ironmon.usable_party
    first.moves = [Pokemon::Move.new(:EMBER)]
    second.moves = [Pokemon::Move.new(:GROWL)]
    first.item = :POTION
    stock = Ironmon.partner_machine_state[:stock].dup
    offers = Ironmon.adaptive_machine_sets_state[:pending_offers].length
    quantity = $PokemonBag.pbQuantity(:POTION)
    $PokemonGlobal.pokemonSelectionOriginalParty = [second, first]
    state = Ironmon.pivot_state
    receipt = Ironmon.reserve_acquisition_id
    state.begin_pivot(receipt, { :source => :wild_catch, :candidate => Pokemon.new(:DRATINI, 10),
      :original_pair_ids => Ironmon.usable_party.map { |member| Ironmon.doubles_member_id(member) } })
    state.define_singleton_method(:complete_pivot) { |_id| raise "injected failed pivot" }
    begin
      Ironmon.resolve_pending_pivot(receipt, proc { [:swap, 1] })
      raise "Expected the staged pivot to fail"
    rescue Ironmon::PivotTransactionError => error
      raise unless error.message == "injected failed pivot"
    ensure
      state.singleton_class.remove_method(:complete_pivot)
    end
    assert(Ironmon.usable_party == [first, second] && $PokemonGlobal.pokemonSelectionOriginalParty == [second, first] &&
      $PokemonBag.pbQuantity(:POTION) == quantity && Ironmon.partner_machine_state[:stock] == stock &&
      Ironmon.adaptive_machine_sets_state[:pending_offers].length == offers && !state.caught_partners.key?(:DRATINI),
      "failed pivot rolls back both parties, held items and the AM offer")
    $Trainer, $PokemonGlobal, $PokemonBag = Marshal.load(Marshal.dump([$Trainer, $PokemonGlobal, $PokemonBag]))
    Ironmon.resolve_pending_pivot(receipt, proc { raise "prompt repeated on retry" })
    companion, caught = Ironmon.usable_party
    pending = Ironmon.adaptive_machine_sets_state[:pending_offers]
    assert(caught.species == :DRATINI && companion.species == :CLEFAIRY && Ironmon.pivot_state.caught_partners[:DRATINI] == :CLEFAIRY &&
      $PokemonGlobal.pokemonSelectionOriginalParty == [caught, companion] && $PokemonBag.pbQuantity(:POTION) == quantity + 1 &&
      Ironmon.partner_machine_state[:stock] == stock && pending.length == offers + 1 &&
      pending.last[:moves] == [:EMBER] && Ironmon.pivot_state.completed?(receipt),
      "reload commits the selected second slot and stages the outgoing runner's AM offer exactly once")
  ensure
    $PokemonGlobal.pokemonSelectionOriginalParty = nil
  end

  def self.test_opening
    $Trainer.party.clear
    previous_state = Ironmon.pivot_state
    Ironmon.reset_pivot_state
    starter = Ironmon.mark_starter_pokemon(Pokemon.new(:PIKACHU, 5))
    assert(Ironmon.intercept_acquisition(starter, :starter), "opening rescue establishes pair automatically")
    pair = Ironmon.usable_party
    assert(Ironmon.pivot_state.caught_partners.empty?, "starter acquisition never grants catch disclosure")
    assert(Ironmon.intercept_acquisition(starter, :starter) && Ironmon.usable_party == pair,
      "lab return of the original starter preserves both actual individuals")
    test_rescue_battlers(pair)
    pair.each { |member| member.hp = 1 }
    assert(Ironmon.heal_after_first_rival_victory(true, true) && pair.all? { |member| member.hp == member.totalhp }, "first actual rival reward heals both members")
    map = load_data("Data/Map005.rxdata")
    commands = map.events.values.flat_map { |event| event.pages.flat_map(&:list) }
    deletions = commands.select { |command| [355,655].include?(command.code) && command.parameters[0] == "$Trainer.party.delete_at(0)" }
    assert(!deletions.empty?, "actual Route 101 rescue removal exists")
    Ironmon.patch_doubles_starter_return(Ironmon::STARTER_ENCOUNTER_MAP_ID, map)
    assert(deletions.all? { |command| command.parameters[0].end_with?("unless Ironmon.experimental_doubles?") }, "both owned members survive the authored rescue removal")
  ensure
    $PokemonGlobal.ironmon_pivot_state = previous_state
  end

  def self.test_rescue_battlers(pair)
    previous_map = $game_map
    $game_map = Struct.new(:map_id).new(Ironmon::STARTER_ENCOUNTER_MAP_ID)
    host = Object.new
    host.define_singleton_method(:pbNewBattleScene) { nil }
    host.define_singleton_method(:pbPrepareBattle) do |battle|
      super(battle)
      battle.pbEnsureParticipants
      throw :rescue_battlers, [battle.pbSideSize(0), battle.pbSideSize(1), battle.pbParty(0), battle.pbParty(1)]
    end
    rules = $PokemonTemp.battleRules.dup
    [true, false].each do |rescue_battle|
      $PokemonTemp.battleRules.replace(rules.reject { |key, _| key == "size" })
      sides = catch(:rescue_battlers) do
        Ironmon.with_opening_battle_presentation(rescue_battle) do
          host.send(:pbWildBattleCore, :BULBASAUR, 2)
        end
      end
      assert(sides.first(2) == [2, 1] && sides[2] == pair, "rescue and ordinary wild encounters both send out the owned pair")
      assert(sides[3].map(&:species) == [:BULBASAUR] && sides[3].first.level == 2, "the wild encounter keeps the single opponent it generated")
    end
  ensure
    $PokemonTemp.battleRules.replace(rules) if rules
    $game_map = previous_map
  end

  def self.test_restricted_exhibition
    acquire(Pokemon.new(:PIKACHU, 35), :swap)
    reserve, entrant = Ironmon.usable_party
    $PokemonGlobal.pokemonSelectionOriginalParty = $Trainer.party
    $Trainer.party = [entrant]
    $PokemonTemp.battleRules.delete("size")
    scene = Object.new
    scene.define_singleton_method(:pbDisplayMessage) { |_message, *_args| }
    scene.define_singleton_method(:pbEndBattle) { |_decision| }
    owner = NPCTrainer.new("Exhibition", :YOUNGSTER)
    owner.party = [Pokemon.new(:BULBASAUR, 35)]
    Ironmon.with_doubles_battle(:trainer) do
      Events.onStartBattle.trigger(nil)
      context = Ironmon.doubles_battle_context
      assert(context[:restricted_party] && context[:members] == [reserve, entrant], "eligible second-slot entrant and original reserve remain distinct")
      battle = PokeBattle_Battle.new(scene, $Trainer.party, owner.party, $Trainer, owner)
      pbPrepareBattle(battle)
      battle.pbEnsureParticipants
      assert(battle.pbSideSize(0) == 1 && battle.pbSideSize(1) == 1 && battle.pbParty(1) == owner.party, "type-restricted single-entry exhibition keeps its authored side sizes")
      reserve.hp = 23
      entrant.hp = 0
      battle.pbJudge
      battle.define_singleton_method(:pbDisplayPaused) { |_message| }
      battle.define_singleton_method(:pbLoseMoney) {}
      assert(battle.pbEndOfBattle == 2 && !context[:lost] && context[:survived_exhibition],
        "a defeated exhibition entrant loses the contest while the attempt survives")
      assert([entrant.hp, reserve.hp] == [11, 12], "full original team shares HP after an exhibition loss")
      system, player = $game_system, $game_player
      $game_system, $game_player = Object.new, Object.new
      $game_system.define_singleton_method(:bgm_unpause) {}
      $game_system.define_singleton_method(:bgs_unpause) {}
      $game_player.define_singleton_method(:straighten) {}
      begin
        pbAfterBattle(2, false)
      ensure
        $game_system, $game_player = system, player
      end
      assert($Trainer.party == [reserve, entrant] && !$PokemonGlobal.pokemonSelectionOriginalParty,
        "post-battle evolution and story regain the actual original pair")
    end
  end

  def self.run
    saved = [$Trainer, $PokemonGlobal, $PokemonSystem, $PokemonBag, $PokemonTemp, $game_switches, $game_variables]
    $PokemonSystem = PokemonSystem.new
    $PokemonSystem.prompt_nicknames = false
    $PokemonGlobal = PokemonGlobalMetadata.new
    $PokemonGlobal.ironmon_seed = 22
    $PokemonGlobal.ironmon_generation_profile_id = "a" * 64
    $PokemonTemp = PokemonTemp.new
    $PokemonBag = PokemonBag.new
    $game_switches = Game_Switches.new
    $game_variables = Game_Variables.new
    $Trainer = Player.new("Doubles", :YOUNGSTER)
    $PokemonTemp.battleRules.merge!("defaultWeather" => :None, "environment" => :None, "backdrop" => "Field")
    singleton = Ironmon.singleton_class
    singleton.alias_method(:doubles_game_test_original_mode, :experimental_doubles?)
    singleton.alias_method(:doubles_game_test_original_partner, :combat_partner_species)
    singleton.define_method(:experimental_doubles?) { true }
    singleton.define_method(:combat_partner_species) { |species| IronmonDoublesGameplayTests::PARTNERS.fetch(species) }
    with_evolution_notices { test_roster }
    test_tracker
    test_hp
    with_evolution_notices { test_evolution_order }
    test_fusion_transitions
    test_capture_menu
    test_capture_after_battle_return
    test_wild_battlers
    test_tracker_trainer_parties
    test_tracker_weight_move_power
    test_battle
    test_settlement_and_capture_replay
    test_swap_am_retry
    test_opening
    test_restricted_exhibition
    with_evolution_notices { test_evolved_growth_curve }
  ensure
    if singleton && singleton.method_defined?(:doubles_game_test_original_mode)
      singleton.alias_method(:experimental_doubles?, :doubles_game_test_original_mode)
      singleton.alias_method(:combat_partner_species, :doubles_game_test_original_partner)
      singleton.remove_method(:doubles_game_test_original_mode, :doubles_game_test_original_partner)
    end
    $Trainer, $PokemonGlobal, $PokemonSystem, $PokemonBag, $PokemonTemp, $game_switches, $game_variables = saved
  end
end

IronmonDoublesGameplayTests.run
