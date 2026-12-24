module IronmonSpriteArtistCreditTests
  def self.assert(condition, message)
    raise "Sprite artist credit validation failed: #{message}" if !condition
  end

  def self.sprite(color)
    bitmap = Bitmap.new(2, 2)
    bitmap.set_pixel(1, 1, color) if color
    return AnimatedBitmap.from_bitmap(bitmap)
  end

  def self.test_materialization(pif_sprite)
    custom_available = true
    custom = Object.new
    custom.define_singleton_method(:load_sprite) do |_sprite|
      IronmonSpriteArtistCreditTests.sprite(custom_available ? Color.new(20, 40, 60) : nil)
    end
    generated = Object.new
    generated.define_singleton_method(:load_sprite) do |_sprite|
      IronmonSpriteArtistCreditTests.sprite(Color.new(30, 60, 90))
    end
    loader = Object.new
    loader.define_singleton_method(:get_sprite_extractor_instance) do |type|
      type == :CUSTOM ? custom : generated
    end
    actual_custom = false
    sprite = Ironmon.load_tracker_sprite_bitmap(loader, pif_sprite) { actual_custom = true }
    assert(actual_custom && Ironmon.tracker_sprite_bitmap_visible?(sprite), "a visible custom tile provides credit provenance")
    sprite.dispose
    custom_available = false
    actual_custom = false
    sprite = Ironmon.load_tracker_sprite_bitmap(loader, pif_sprite) { actual_custom = true }
    assert(!actual_custom && Ironmon.tracker_sprite_bitmap_visible?(sprite), "a blank tile falls back without credit provenance")
  ensure
    sprite.dispose if sprite && !sprite.disposed?
  end

  def self.test_recorded_art(pif_sprite, directory)
    path = File.join(directory, "custom-94-6-a.png")
    proof = path + Ironmon::TRACKER_SPRITE_CREDIT_SUFFIX
    artwork = sprite(Color.new(20, 40, 60))
    artwork.bitmap.save_to_png(path)
    extractor = CustomSpriteExtracter.instance
    original = extractor.method(:load_sprite)
    extractor.define_singleton_method(:load_sprite) do |_sprite, download_allowed|
      raise "Cached credit recovery attempted a download" if download_allowed
      IronmonSpriteArtistCreditTests.sprite(Color.new(30, 60, 90))
    end
    Ironmon.tracker_restore_cached_sprite_credit(pif_sprite, path)
    assert(!File.exist?(proof), "different cached pixels never receive the custom credit")

    extractor.define_singleton_method(:load_sprite) do |_sprite, _download_allowed|
      IronmonSpriteArtistCreditTests.sprite(Color.new(20, 40, 60))
    end
    Ironmon.tracker_restore_cached_sprite_credit(pif_sprite, path)
    assert(File.file?(proof) && File.binread(proof) == Digest::SHA256.hexdigest(File.binread(path)),
      "a matching cache receives a digest of the displayed PNG")
    Ironmon.tracker_record_sprite_credit(path, false)
    assert(File.binread(proof) == "generated", "generated replacement clears any custom credit")
  ensure
    artwork.dispose if artwork
    extractor.define_singleton_method(:load_sprite, original) if original
    File.delete(proof) if proof && File.file?(proof)
    File.delete(path) if path && File.file?(path)
  end

  def self.test_base_art(directory)
    path = File.join(directory, "base-133-0-aa.png")
    proof = path + Ironmon::TRACKER_SPRITE_CREDIT_SUFFIX
    base = PIFSprite.new(:BASE, 133, nil, "aa")
    artwork = sprite(Color.new(20, 40, 60))
    artwork.scale_bitmap(3)
    artwork.bitmap.save_to_png(path)

    extractor = BaseSpriteExtracter.instance
    original_path = extractor.method(:getSpritesheetPath)
    original_tile = extractor.method(:ironmon_sprite_fix_original_load_bitmap_from_spritesheet)
    extractor.define_singleton_method(:getSpritesheetPath) { |_requested| path }
    color = nil
    extractor.define_singleton_method(:ironmon_sprite_fix_original_load_bitmap_from_spritesheet) do |requested|
      raise "Checked the wrong tile" unless requested.alt_letter == "aa"
      IronmonSpriteArtistCreditTests.sprite(color).bitmap
    end
    Ironmon.tracker_restore_cached_sprite_credit(base, path)
    assert(File.binread(proof) == "generated", "an empty variant cannot credit main fallback art")
    File.delete(proof)
    color = Color.new(90, 85, 100)
    Ironmon.tracker_restore_cached_sprite_credit(base, path)
    assert(File.binread(proof) == "generated", "different base pixels must not receive credit")
    File.delete(proof)
    color = Color.new(20, 40, 60)
    Ironmon.tracker_restore_cached_sprite_credit(base, path)
    assert(File.binread(proof) == Digest::SHA256.hexdigest(File.binread(path)),
      "the exact enlarged base tile receives its matching digest")
  ensure
    artwork.dispose if artwork
    extractor.define_singleton_method(:getSpritesheetPath, original_path) if original_path
    extractor.define_singleton_method(:ironmon_sprite_fix_original_load_bitmap_from_spritesheet, original_tile) if original_tile
    File.delete(proof) if proof && File.file?(proof)
    File.delete(path) if path && File.file?(path)
  end

  def self.run
    pif_sprite = PIFSprite.new(:CUSTOM, 94, 6, "a")
    test_materialization(pif_sprite)
    directory = "Data/ironmon-credit-test-#{Process.pid}"
    Dir.mkdir(directory)
    created = true
    test_recorded_art(pif_sprite, directory)
    test_base_art(directory)
  ensure
    Dir.rmdir(directory) if created
  end
end

IronmonSpriteArtistCreditTests.run
