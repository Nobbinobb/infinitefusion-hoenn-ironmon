module IronmonBattleStatusLabelTests
  def self.assert(condition, message)
    raise "Battle status label validation failed: #{message}" if !condition
  end

  def self.check_icon(screenshot, box, sheet, status)
    origin_x = box.instance_variable_get(:@hpBar).x
    origin_y = (GameData::Status.get(status).id_number - 1) * 16
    count = 0
    16.times do |y|
      sheet.width.times do |x|
        expected = sheet.get_pixel(x, origin_y + y)
        next if expected.alpha != 255
        drawn = screenshot.get_pixel(origin_x + x, box.y + 60 + y)
        assert([drawn.red, drawn.green, drawn.blue, drawn.alpha] ==
          [expected.red, expected.green, expected.blue, expected.alpha],
          "the #{status} label is fully drawn for position #{box.battler.index}")
        count += 1
      end
    end
    assert(count > 0, "the status asset contains visible pixels")
  end

  def self.check_rows(side_size, sheet)
    original_trainer = $Trainer
    allies = Array.new(side_size) { Pokemon.new(:OMASTAR, 20, nil, false) }
    foes = Array.new(side_size) { Pokemon.new(:PHANPY, 20, nil, false) }
    $Trainer = Player.new("Status acceptance", :POKEMONTRAINER_Red)
    $Trainer.party = allies
    scene = PokeBattle_Scene.new
    battle = PokeBattle_Battle.new(scene, allies, foes, $Trainer, nil)
    battle.sideSizes.replace([side_size, side_size])
    battle.backdrop = "field"
    viewport = Viewport.new(0, 0, Graphics.width, Graphics.height)
    scene.instance_variable_set(:@viewport, viewport)
    scene.instance_variable_set(:@battle, battle)
    scene.instance_variable_set(:@sprites, {})
    scene.pbCreateBackdropSprites
    ally = allies.first
    ally.exp += (ally.growth_rate.minimum_exp_for_level(ally.level + 1) - ally.exp) / 2

    boxes = []
    allies.zip(foes).flatten.each_with_index do |pokemon, index|
      status = index.even? ? :PARALYSIS : :BURN
      pokemon.status = status
      battler = PokeBattle_Battler.new(battle, index)
      battle.positions[index] = PokeBattle_ActivePosition.new
      battle.battlers[index] = battler
      battler.pbInitialize(pokemon, index / 2)
      box = PokemonDataBox.new(battler, side_size, viewport)
      boxes << box
      box.updatePositions(0)
      box.visible = true
    end

    if side_size == 1
      player_box = boxes.first
      hp_bar = player_box.instance_variable_get(:@hpBar)
      hp_numbers = player_box.instance_variable_get(:@hpNumbers)
      exp_bar = player_box.instance_variable_get(:@expBar)
      assert(hp_numbers.x >= hp_bar.x + sheet.width && hp_numbers.y + 2 == player_box.y + 60,
        "HP numbers share the status line with space beside the badge")
      assert(exp_bar.y == player_box.y + 80 && exp_bar.src_rect.width > 0,
        "the visible EXP fill is below the badge and HP numbers")
      track = player_box.bitmap.get_pixel(exp_bar.x - player_box.x + 1, 78)
      old_track = player_box.bitmap.get_pixel(exp_bar.x - player_box.x + sheet.width, 64)
      assert(track.alpha > 0 && old_track.alpha == 0, "the EXP track moves with its fill")
    end

    Graphics.update
    screenshot = Graphics.snap_to_bitmap
    boxes.each { |box| check_icon(screenshot, box, sheet, box.battler.status) }
    screenshot.save_to_png(File.join($ironmon_speed_up_acceptance_output, "battle-status-#{side_size}.png"))
    screenshot.dispose

    boxes.each_with_index { |box, index| box.y += index < 2 ? 2 : -2 }
    Graphics.update
    screenshot = Graphics.snap_to_bitmap
    boxes.each { |box| check_icon(screenshot, box, sheet, box.battler.status) }
  ensure
    screenshot.dispose if screenshot && !screenshot.disposed?
    boxes&.each(&:dispose)
    scene.pbDisposeSprites if scene&.sprites
    viewport.dispose if viewport && !viewport.disposed?
    $Trainer = original_trainer
  end

  def self.run
    sheet = AnimatedBitmap.new("Graphics/Pictures/Battle/icon_statuses")
    [1, 2, 3].each { |side_size| check_rows(side_size, sheet.bitmap) }
  ensure
    sheet.dispose if sheet
  end
end

IronmonBattleStatusLabelTests.run
