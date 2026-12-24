#===============================================================================
# Sprite loading and lookup performance safeguards
#===============================================================================

require "digest/sha2"

module Ironmon
  SPRITE_CREDIT_CACHE_SCHEMA_VERSION = 1
  TRACKER_SPRITE_PATH_CACHE_LIMIT = 2048
  TRACKER_TRANSPARENT_CACHE_INSPECTION_LIMIT = 512
  TRACKER_SPRITE_CACHE_FOLDER =
    "Graphics/CustomBattlers/local_sprites/IronmonTracker"
  TRACKER_SPRITE_COMPONENT_SCHEMA = 1
  TRACKER_SPRITE_CREDIT_SUFFIX = ".credit-sha256".freeze

  def self.tracker_pokemon_sprites(payload)
    identifiers = payload.is_a?(Hash) ? payload["species_ids"] : nil
    if !identifiers.is_a?(Array) || identifiers.empty? || identifiers.length > 8
      raise TrackerLookupError.new("invalid_page", "Request between one and eight Pokemon sprites.")
    end
    sprites = {}
    identifiers.uniq.each do |identifier|
      sprites[identifier] = tracker_history_sprite_path(identifier)
    end
    return { "sprites" => sprites }
  end

  def self.tracker_history_sprite_path(identifier)
    return nil if !identifier.is_a?(String) || !/\A[A-Z0-9_]+:\d{1,3}\z/.match?(identifier)
    canonical, form = identifier.split(":", 2)
    fusion = /\AB(\d{1,3})H(\d{1,3})\z/.match(canonical)
    if fusion
      body, head = fusion[1].to_i, fusion[2].to_i
      return nil if !body.between?(1, NB_POKEMON) || !head.between?(1, NB_POKEMON)
      variants = list_main_sprites_letters("#{head}.#{body}").sort
      sprite = PIFSprite.new(variants.empty? ? :AUTOGEN : :CUSTOM, head, body, variants.first || "")
    else
      species = GameData::Species.try_get(canonical.to_sym)
      return nil if !species || !species.id_number.between?(1, NB_POKEMON)
      sprite = PIFSprite.new(:BASE, species.id_number, nil, "")
    end
    path = tracker_resolved_sprite_path(sprite)
    return nil if !path || !File.file?(path)
    ensure_tracker_sprite_cache_folder
    metadata = "#{TRACKER_SPRITE_CACHE_FOLDER}/history-#{canonical}-#{form}.json"
    File.binwrite(metadata, tracker_json_generate({ "sprite_path" => path }))
    return path
  rescue StandardError
    return nil
  end

  def self.sprite_credit_catalog(work_checkpoint = nil)
    path = Settings::CREDITS_FILE_PATH
    signature = [
      SPRITE_CREDIT_CACHE_SCHEMA_VERSION,
      File.size(path),
      File.mtime(path).to_i
    ]
    return @sprite_credit_catalog if
      @sprite_credit_catalog && @sprite_credit_catalog_signature == signature
    catalog = Hash.new { |hash, key| hash[key] = {} }
    File.foreach(path).each_with_index do |line, index|
      work_checkpoint.call if work_checkpoint && index % 128 == 0
      row = line.strip.split(',')
      next if row.length < 3
      match = /\A(\d+(?:\.\d+)?)([a-zA-Z]*)\z/.match(row[0].to_s)
      next if !match
      catalog[match[1]][match[2]] = row[2]
    end
    catalog.each_value do |entries|
      entries.freeze
      work_checkpoint.call if work_checkpoint
    end
    catalog.default_proc = nil
    @sprite_credit_catalog = catalog.freeze
    @sprite_credit_catalog_signature = signature.freeze
    return @sprite_credit_catalog
  end

  def self.reset_sprite_credit_catalog
    @sprite_credit_catalog = nil
    @sprite_credit_catalog_signature = nil
  end

  def self.tracker_live_sprite_paths
    @tracker_live_sprite_paths ||= {}
  end

  def self.tracker_sprite_cache_key(pif_sprite)
    return nil if !pif_sprite
    return [
      pif_sprite.type,
      pif_sprite.head_id,
      pif_sprite.body_id,
      pif_sprite.alt_letter,
      pif_sprite.local_path
    ]
  end

  def self.store_tracker_live_sprite_path(key, path)
    cache = tracker_live_sprite_paths
    cache.delete(key)
    cache.delete(cache.keys.first) if cache.length >=
      TRACKER_SPRITE_PATH_CACHE_LIMIT
    cache[key] = path
    return path
  end

  def self.reset_tracker_live_sprite_path_cache
    @tracker_live_sprite_paths = nil
  end

  def self.validated_pif_sprite(pif_sprite)
    return pif_sprite if !pif_sprite || ![:CUSTOM, :AUTOGEN].include?(pif_sprite.type)
    letters = ValidatedCustomSprites.allowed_letters(pif_sprite.head_id, pif_sprite.body_id)
    return pif_sprite if !letters || letters.empty?
    return pif_sprite if pif_sprite.type == :CUSTOM && letters.include?(pif_sprite.alt_letter.to_s)
    pif_sprite.type = :CUSTOM
    pif_sprite.alt_letter = letters.first
    pif_sprite.local_path = nil
    return pif_sprite
  end

  def self.tracker_live_pif_sprite(pokemon, preferred_sprite = nil)
    return validated_pif_sprite(preferred_sprite) if preferred_sprite
    pif_sprite = pokemon.pif_sprite
    if pif_sprite
      begin
        return validated_pif_sprite(pif_sprite) if pif_sprite.species == pokemon.species_data.species
      rescue Exception
      end
    end
    pif_sprite = BattleSpriteLoader.new.get_pif_sprite_from_species(
      pokemon.species
    )
    pokemon.pif_sprite = pif_sprite if
      pif_sprite && pokemon.respond_to?(:pif_sprite=)
    return pif_sprite
  end

  def self.tracker_materialized_sprite_path(pif_sprite)
    type = pif_sprite.type.to_s.downcase
    body = pif_sprite.body_id || 0
    variant = pif_sprite.alt_letter.to_s
    variant = "main" if variant.empty?
    filename = [type, pif_sprite.head_id, body, variant].join("-") + ".png"
    return "#{TRACKER_SPRITE_CACHE_FOLDER}/#{filename}"
  end

  def self.ensure_tracker_sprite_cache_folder
    return if Dir.exist?(TRACKER_SPRITE_CACHE_FOLDER)
    parent = File.dirname(TRACKER_SPRITE_CACHE_FOLDER)
    Dir.mkdir(parent) if !Dir.exist?(parent)
    Dir.mkdir(TRACKER_SPRITE_CACHE_FOLDER)
  end

  def self.load_tracker_sprite_bitmap(loader, pif_sprite)
    extractor = loader.get_sprite_extractor_instance(pif_sprite.type)
    sprite = extractor.load_sprite(pif_sprite)
    return sprite if pif_sprite.type != :CUSTOM && pif_sprite.type != :BASE
    if tracker_sprite_bitmap_visible?(sprite)
      yield if pif_sprite.type == :CUSTOM && block_given?
      return sprite
    end
    sprite.dispose if sprite && sprite.respond_to?(:dispose)
    if pif_sprite.type == :CUSTOM
      fallback = PIFSprite.new(
        :AUTOGEN, pif_sprite.head_id, pif_sprite.body_id, ""
      )
      return loader.get_sprite_extractor_instance(:AUTOGEN).load_sprite(
        fallback
      )
    end
    return nil if pif_sprite.alt_letter.to_s.empty?
    fallback = PIFSprite.new(:BASE, pif_sprite.head_id, nil, "")
    sprite = extractor.load_sprite(fallback)
    return sprite if tracker_sprite_bitmap_visible?(sprite)
    sprite.dispose if sprite && sprite.respond_to?(:dispose)
    return nil
  end

  def self.tracker_sprite_bitmap_visible?(sprite)
    return sprite.respond_to?(:bitmap) && sprite_bitmap_visible?(sprite.bitmap)
  rescue Exception
    return false
  end

  def self.sprite_bitmap_visible?(bitmap)
    return false if !bitmap || bitmap.disposed?
    pixels = bitmap.raw_data
    return 3.step(pixels.bytesize - 1, 4).any? { |alpha| pixels.getbyte(alpha) > 0 }
  end

  def self.tracker_cached_sprite_usable?(path)
    return false if !File.file?(path)
    return true if File.size(path) > TRACKER_TRANSPARENT_CACHE_INSPECTION_LIMIT
    sprite = AnimatedBitmap.new(path)
    return tracker_sprite_bitmap_visible?(sprite)
  rescue Exception
    return false
  ensure
    sprite.dispose if sprite && sprite.respond_to?(:dispose)
  end

  def self.tracker_resolved_sprite_path(pif_sprite)
    return nil if !pif_sprite
    loader = BattleSpriteLoader.new
    local_path = loader.check_for_local_sprite(pif_sprite)
    resolved_local_path = pbResolveBitmap(local_path) if local_path
    if local_path && !resolved_local_path && pif_sprite.local_path
      pif_sprite.local_path = nil
      local_path = loader.check_for_local_sprite(pif_sprite)
      resolved_local_path = pbResolveBitmap(local_path) if local_path
    end
    if resolved_local_path
      path = resolved_local_path.tr("\\", "/")
      tracker_verify_local_base_credit(pif_sprite, path) if pif_sprite.type == :BASE
      tracker_store_sprite_components(pif_sprite, path)
      return path
    end
    cache_path = tracker_materialized_sprite_path(pif_sprite)
    if tracker_cached_sprite_usable?(cache_path)
      tracker_restore_cached_sprite_credit(pif_sprite, cache_path)
      tracker_store_sprite_components(pif_sprite, cache_path)
      return cache_path
    end
    File.delete(cache_path) if File.file?(cache_path)
    custom_art = false
    sprite = load_tracker_sprite_bitmap(loader, pif_sprite) { custom_art = true }
    return nil if !sprite
    ensure_tracker_sprite_cache_folder
    sprite.bitmap.save_to_png(cache_path)
    tracker_record_sprite_credit(cache_path, custom_art) if pif_sprite.type == :CUSTOM
    tracker_restore_cached_sprite_credit(pif_sprite, cache_path) if pif_sprite.type == :BASE
    tracker_store_sprite_components(pif_sprite, cache_path)
    return cache_path
  rescue Exception => e
    echoln "Ironmon tracker sprite materialization failed: #{e.message}"
    return nil
  ensure
    sprite.dispose if sprite && !sprite.disposed?
  end

  def self.tracker_record_sprite_credit(path, verified, credit_path = nil)
    credit_path ||= path + TRACKER_SPRITE_CREDIT_SUFFIX
    temporary_path = "#{credit_path}.#{Process.pid}.tmp"
    proof = verified ? Digest::SHA256.hexdigest(File.binread(path)) : "generated"
    File.binwrite(temporary_path, proof)
    File.rename(temporary_path, credit_path)
  rescue StandardError => error
    echoln "Ironmon tracker sprite credit record failed: #{error.message}"
  ensure
    File.delete(temporary_path) if temporary_path && File.file?(temporary_path)
  end

  def self.tracker_verify_local_base_credit(pif_sprite, path)
    name = "#{pif_sprite.head_id}#{pif_sprite.alt_letter}.png"
    expected = File.join(Settings::CUSTOM_BASE_SPRITES_FOLDER, name)
    return unless File.expand_path(expected).casecmp?(File.expand_path(path))
    ensure_tracker_sprite_cache_folder
    proof = "#{TRACKER_SPRITE_CACHE_FOLDER}/local-#{name}#{TRACKER_SPRITE_CREDIT_SUFFIX}"
    tracker_verify_base_credit(pif_sprite, path, proof)
  rescue StandardError => error
    echoln "Ironmon tracker local sprite credit failed: #{error.message}"
  end

  def self.tracker_verify_base_credit(pif_sprite, path, proof)
    extractor = BaseSpriteExtracter.instance
    sheet = extractor.getSpritesheetPath(pif_sprite)
    return unless File.file?(sheet)
    return if File.file?(proof) && File.mtime(proof) >= [File.mtime(path), File.mtime(sheet)].max

    # The display extractor silently replaces blank variants with the main tile.
    # Credit only the original requested tile, without a fallback or download.
    tile = extractor.ironmon_sprite_fix_original_load_bitmap_from_spritesheet(pif_sprite)
    actual = Bitmap.new(path)
    if sprite_bitmap_visible?(tile)
      exact = AnimatedBitmap.from_bitmap(tile)
      exact.scale_bitmap(extractor.get_resize_scale) if actual.width != tile.width
      matches = exact.bitmap.width == actual.width &&
        exact.bitmap.height == actual.height &&
        exact.bitmap.raw_data.b == actual.raw_data.b
    end
    tracker_record_sprite_credit(path, matches, proof)
  rescue StandardError => error
    echoln "Ironmon tracker base sprite credit failed: #{error.message}"
  ensure
    actual.dispose if actual && !actual.disposed?
    exact.dispose if exact && !exact.disposed?
    tile.dispose if tile && !tile.disposed?
  end

  def self.tracker_restore_cached_sprite_credit(pif_sprite, path)
    if pif_sprite.type == :BASE
      return tracker_verify_base_credit(pif_sprite, path, path + TRACKER_SPRITE_CREDIT_SUFFIX)
    end
    return if pif_sprite.type != :CUSTOM
    credit_path = path + TRACKER_SPRITE_CREDIT_SUFFIX
    return if File.file?(credit_path) && File.mtime(credit_path) >= File.mtime(path)

    # Older custom cache paths could also hold autogenerated fallback art.
    custom = CustomSpriteExtracter.instance.load_sprite(pif_sprite, false)
    return if !tracker_sprite_bitmap_visible?(custom)
    cached = Bitmap.new(path)
    matches = custom.bitmap.width == cached.width &&
      custom.bitmap.height == cached.height &&
      custom.bitmap.raw_data.b == cached.raw_data.b
    tracker_record_sprite_credit(path, true) if matches
  rescue StandardError => error
    echoln "Ironmon tracker cached sprite credit check failed: #{error.message}"
  ensure
    custom.dispose if custom && !custom.disposed?
    cached.dispose if cached && !cached.disposed?
  end

  def self.tracker_component_metadata(number, path)
    species = GameData::Species.get(number)
    return { "name" => species.name, "sprite_path" => path,
             "types" => species.types.map(&:to_s),
             "base_stat_total" => tracker_base_stat_total(original_base_stats_for(species)) }
  end

  def self.tracker_store_sprite_components(pif_sprite, sprite_path)
    return if ![:CUSTOM, :AUTOGEN].include?(pif_sprite.type)
    head = pif_sprite.head_id.to_i
    body = pif_sprite.body_id.to_i
    return if head <= 0 || body <= 0
    root = File.expand_path(".").tr("\\", "/") + "/"
    resolved = File.expand_path(sprite_path).tr("\\", "/")
    return if !resolved.start_with?(root)
    relative = resolved[root.length..-1]
    normalized = relative.tr("A-Z", "a-z")
    digest = Digest::SHA256.hexdigest(normalized)
    metadata_path = "#{TRACKER_SPRITE_CACHE_FOLDER}/components-#{digest}.json"
    context = [head, body, $PokemonSystem && $PokemonSystem.language]
    @tracker_sprite_component_contexts ||= {}
    cached = @tracker_sprite_component_contexts[normalized]
    if cached && cached[:context] == context && File.file?(metadata_path) &&
       File.file?(cached[:head_path]) && File.file?(cached[:body_path])
      return
    end
    head_path = tracker_component_base_sprite_path(head)
    body_path = tracker_component_base_sprite_path(body)
    return if !head_path || !body_path
    document = {
      "schema_version" => TRACKER_SPRITE_COMPONENT_SCHEMA,
      "sprite_path" => relative,
      "head" => tracker_component_metadata(head, head_path),
      "body" => tracker_component_metadata(body, body_path)
    }
    ensure_tracker_sprite_cache_folder
    temporary_path = "#{metadata_path}.#{Process.pid}.tmp"
    File.binwrite(temporary_path, tracker_json_generate(document))
    File.rename(temporary_path, metadata_path)
    @tracker_sprite_component_contexts.delete(
      @tracker_sprite_component_contexts.keys.first
    ) if @tracker_sprite_component_contexts.length >= TRACKER_SPRITE_PATH_CACHE_LIMIT
    @tracker_sprite_component_contexts[normalized] = {
      :context => context, :head_path => head_path, :body_path => body_path
    }
  rescue Exception => e
    echoln "Ironmon tracker sprite component metadata failed: #{e.message}"
  ensure
    File.delete(temporary_path) if temporary_path && File.file?(temporary_path)
  end

  def self.tracker_component_base_sprite_path(number)
    sprite = PIFSprite.new(:BASE, number, nil, "")
    cached = tracker_materialized_sprite_path(sprite)
    if tracker_cached_sprite_usable?(cached)
      tracker_restore_cached_sprite_credit(sprite, cached)
      return cached
    end
    loader = BattleSpriteLoader.new
    local = loader.check_for_local_sprite(sprite)
    extractor = loader.get_sprite_extractor_instance(:BASE)
    return nil if !(local && pbResolveBitmap(local)) &&
      !pbResolveBitmap(extractor.getSpritesheetPath(sprite))
    return tracker_resolved_sprite_path(sprite)
  end
end

class BattleSpriteLoader
  alias ironmon_sprite_fix_original_select_new_pif_fusion_sprite select_new_pif_fusion_sprite
  def select_new_pif_fusion_sprite(head_id, body_id)
    pif_sprite = ironmon_sprite_fix_original_select_new_pif_fusion_sprite(
      head_id, body_id
    )
    pif_sprite = Ironmon.validated_pif_sprite(pif_sprite)
    if pif_sprite && !pif_sprite.local_path
      local_path = check_for_local_sprite(pif_sprite)
      pif_sprite.local_path = local_path if local_path
    end
    return pif_sprite
  end

  alias ironmon_sprite_fix_original_select_new_pif_base_sprite select_new_pif_base_sprite
  def select_new_pif_base_sprite(dex_number)
    pif_sprite = ironmon_sprite_fix_original_select_new_pif_base_sprite(
      dex_number
    )
    if pif_sprite && !pif_sprite.local_path
      local_path = check_for_local_sprite(pif_sprite)
      pif_sprite.local_path = local_path if local_path
    end
    return pif_sprite
  end

  alias ironmon_sprite_fix_original_load_pif_sprite_directly load_pif_sprite_directly
  def load_pif_sprite_directly(pif_sprite)
    pif_sprite = Ironmon.validated_pif_sprite(pif_sprite)
    if pif_sprite && !pif_sprite.local_path
      local_path = check_for_local_sprite(pif_sprite)
      pif_sprite.local_path = local_path if local_path
    end
    return ironmon_sprite_fix_original_load_pif_sprite_directly(pif_sprite)
  end
end

class CustomSpriteExtracter
  alias ironmon_sprite_fix_original_should_update_spritesheet? should_update_spritesheet?
  def should_update_spritesheet?(pif_sprite)
    return false if pbResolveBitmap(getSpritesheetPath(pif_sprite))
    return ironmon_sprite_fix_original_should_update_spritesheet?(pif_sprite)
  end
end

class BaseSpriteExtracter
  alias ironmon_sprite_fix_original_load_bitmap_from_spritesheet load_bitmap_from_spritesheet
  def load_bitmap_from_spritesheet(pif_sprite)
    bitmap = ironmon_sprite_fix_original_load_bitmap_from_spritesheet(pif_sprite)
    return bitmap if !bitmap || pif_sprite.alt_letter.to_s.empty? || Ironmon.sprite_bitmap_visible?(bitmap)
    bitmap.dispose
    main = PIFSprite.new(:BASE, pif_sprite.head_id, nil, "")
    return ironmon_sprite_fix_original_load_bitmap_from_spritesheet(main)
  end

  alias ironmon_sprite_fix_original_should_update_spritesheet? should_update_spritesheet?
  def should_update_spritesheet?(pif_sprite)
    return false if pbResolveBitmap(getSpritesheetPath(pif_sprite))
    return ironmon_sprite_fix_original_should_update_spritesheet?(pif_sprite)
  end
end

alias ironmon_sprite_fix_original_map_alt_sprite_letters_for_pokemon map_alt_sprite_letters_for_pokemon
def map_alt_sprite_letters_for_pokemon(sprite_name)
  match = /\A(\d+)\.(\d+)\z/.match(sprite_name.to_s)
  if match
    statuses = Ironmon::ValidatedCustomSprites.allowed_statuses(match[1].to_i, match[2].to_i)
    return statuses.dup if statuses && !statuses.empty?
  end
  return Ironmon.sprite_credit_catalog.fetch(sprite_name.to_s, {}).dup
rescue Ironmon::GenerationProfileUnavailable
  raise
rescue Exception => e
  echoln "Ironmon sprite credit cache failed: #{e.message}"
  return ironmon_sprite_fix_original_map_alt_sprite_letters_for_pokemon(
    sprite_name
  )
end

module Ironmon
  class << self
    alias ironmon_sprite_fix_original_tracker_sprite_path tracker_sprite_path
    def tracker_sprite_path(pokemon, preferred_sprite = nil)
      pif_sprite = tracker_live_pif_sprite(pokemon, preferred_sprite)
      key = tracker_sprite_cache_key(pif_sprite)
      cache = tracker_live_sprite_paths
      if key && cache.key?(key)
        tracker_store_sprite_components(pif_sprite, cache[key])
        return cache[key]
      end
      normalized = tracker_resolved_sprite_path(pif_sprite)
      resolved_key = tracker_sprite_cache_key(pif_sprite)
      store_tracker_live_sprite_path(resolved_key, normalized) if
        resolved_key && normalized
      return normalized
    rescue Exception
      return ironmon_sprite_fix_original_tracker_sprite_path(
        pokemon, preferred_sprite
      )
    end
  end
end
