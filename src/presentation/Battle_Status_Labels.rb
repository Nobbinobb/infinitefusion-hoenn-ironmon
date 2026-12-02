module IronmonBattleStatusLabels
  STATUS_IMAGE = "Graphics/Pictures/Battle/icon_statuses".freeze
  HP_BAR_X = 12
  STATUS_Y = 60
  STATUS_BOTTOM = STATUS_Y + PokemonDataBox::STATUS_ICON_HEIGHT
  HP_NUMBERS_Y = 58
  ORIGINAL_EXP_BAR_Y = 64
  EXP_BAR_Y = 80
  EXP_TRACK_BORDER = 2
  PLAYER_SINGLE_HEIGHT = EXP_BAR_Y + 8 + EXP_TRACK_BORDER
  DATA_BOX_ROW_HEIGHT = 68
  FOE_TOP_MARGIN = 2
  BATTLE_MENU_HEIGHT = 96
  PLAYER_BOTTOM_MARGIN = 4

  def initializeDataBoxGraphic(side_size)
    super
    row = @battler.index / 2
    if @battler.index.even?
      height = @showExp ? PLAYER_SINGLE_HEIGHT : STATUS_BOTTOM
      bottom = Graphics.height - BATTLE_MENU_HEIGHT - PLAYER_BOTTOM_MARGIN
      @spriteY = bottom - height - (side_size - 1 - row) * DATA_BOX_ROW_HEIGHT
    else
      @spriteY = FOE_TOP_MARGIN + row * DATA_BOX_ROW_HEIGHT
    end
  end

  def initializeOtherGraphics(viewport)
    super
    height = @showExp ? PLAYER_SINGLE_HEIGHT : STATUS_BOTTOM
    return if @contents.height >= height

    previous_contents = @contents
    @contents = BitmapWrapper.new(previous_contents.width, height)
    self.bitmap = @contents
    pbSetSystemFont(self.bitmap)
    previous_contents.dispose
  end

  def y=(value)
    super
    return unless @showExp

    @hpNumbers.y = value + HP_NUMBERS_Y
    @expBar.y = value + EXP_BAR_Y
  end

  private

  def pbDrawImagePositions(bitmap, positions)
    move_exp_track(bitmap) if @showExp
    status = positions.find { |image| image[0] == STATUS_IMAGE }
    if status
      status[1] = @spriteBaseX + HP_BAR_X
      status[2] = STATUS_Y
    end
    super
  end

  def move_exp_track(bitmap)
    x = @spriteBaseX + 24 - EXP_TRACK_BORDER
    source_y = ORIGINAL_EXP_BAR_Y - EXP_TRACK_BORDER
    width = @expBarBitmap.width + 2 * EXP_TRACK_BORDER
    height = @expBarBitmap.height + 2 * EXP_TRACK_BORDER
    # The track is baked into the background while the blue fill is a separate sprite.
    bitmap.clear_rect(x, source_y, width, height)
    bitmap.blt(x, EXP_BAR_Y - EXP_TRACK_BORDER, @databoxBitmap.bitmap,
      Rect.new(x, source_y, width, height))
  end
end

PokemonDataBox.prepend(IronmonBattleStatusLabels)
