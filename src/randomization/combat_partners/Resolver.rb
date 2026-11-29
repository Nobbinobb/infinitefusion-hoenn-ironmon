module Ironmon
  module CombatPartners
    RULES_VERSION = CombatPartnerMatcher::RULES_VERSION
    FUSION_WORK_VERSION = 2
    CACHE_MAGIC = "IMCP\x01".b.freeze
    MEMORY_ENTRIES = 2
    DISK_SLOTS = 4
    RESET_SLICE_SECONDS = 0.003
    STARTER_SLICE_SECONDS = 0.020
    RESET_INTERVAL_SECONDS = 1.0 / 60

    def self.table(seed, profile_id, version, checkpoint)
      raise CombatPartnerGenerationError, "Unsupported combat partner rules version #{version}." unless version == RULES_VERSION
      raise CombatPartnerGenerationError, "A run seed is required for combat partners." unless seed.is_a?(Integer)
      key = [version, seed, profile_id]
      mapping = cached_table(key)
      return mapping if mapping
      job = [@opening_preparation, @reset_preparation].find { |entry| entry && entry[:key] == key }
      if job
        while job[:fiber]&.alive?
          job[:deadline] = checkpoint && Ironmon.tracker_uptime_seconds + RESET_SLICE_SECONDS
          job[:mapping] = job[:fiber].resume
          checkpoint.call if checkpoint && job[:fiber].alive?
        end
        return @tables[key] if @tables.key?(key)
        mapping = job[:mapping]
      end
      mapping ||= generate(seed, checkpoint)
      write_cache(cache_signature(key), mapping)
      remember_table(key, mapping)
    end

    def self.cached_table(key)
      @tables ||= {}
      return @tables[key] if @tables.key?(key)
      mapping = read_cache(cache_signature(key))
      remember_table(key, mapping) if mapping
    end

    def self.cache_signature(key)
      Digest::SHA256.digest([PlayerFusionMapper::RECIPE_MAP_MAGIC, *key].join("|"))
    end

    def self.remember_table(key, mapping)
      remember_validated_pool(key)
      @opening_preparation = nil if @opening_preparation && @opening_preparation[:key] == key
      @tables.shift if @tables.size >= MEMORY_ENTRIES
      @tables[key] = mapping
    end

    def self.generate(seed, checkpoint)
      inputs = generation_inputs(seed, checkpoint)
      return match_inputs(seed, *inputs, checkpoint)
    end

    def self.generation_inputs(seed, checkpoint)
      generator = BaseStatGenerator.new(seed, Ironmon.base_stat_source_fingerprint, Ironmon.base_stat_formula_version)
      types = {}
      GameData::Type.each { |type| types[type.id] = 1 << types.length }
      stats, first, second, normal = [], [], [], []
      (1..NB_POKEMON).each do |id|
        checkpoint.call if checkpoint && id % 8 == 0
        species = GameData::Species.get(id)
        stats[id] = generator.stats_for(species)
        first[id], second[id] = species.type1, species.type2 || species.type1
        normal << [id, stats[id].values.inject(0, :+), types.fetch(first[id]) | types.fetch(second[id])]
      end
      service = Ironmon.custom_fusion_pool_service
      service.pool(checkpoint) if checkpoint && service.is_a?(ProfileCustomFusionPool)
      return [generator, stats, first, second, types, normal, Ironmon.run_fusion_roster(seed, checkpoint).numbers]
    end

    def self.match_inputs(seed, generator, stats, first, second, types, normal, numbers, checkpoint)
      normal_map = CombatPartnerMatcher.new(normal, seed, checkpoint).generate
      fusions = numbers.each_with_index.map do |id, index|
        checkpoint.call if checkpoint && index % 32 == 0
        body, head0 = (id - 1).divmod(NB_POKEMON)
        head = head0 + 1
        [id, generator.fusion_bst(stats.fetch(body), stats.fetch(head), id), fusion_type_mask(body, head, first, second, types)]
      end
      fusion_map = CombatPartnerMatcher.new(fusions, seed, checkpoint).generate
      mapping = Array.new(NB_POKEMON * (NB_POKEMON + 1) + 1, 0)
      normal_map.each { |a, b| mapping[a] = b }
      fusion_map.each_with_index do |(a, b), index|
        checkpoint.call if checkpoint && index % 512 == 0
        mapping[a] = b
      end
      mapping.freeze
    end

    def self.random_reset_seed(previous)
      random = Random.new
      seed = random.rand(2_147_483_647)
      seed = random.rand(2_147_483_647) while seed == previous
      return seed
    end

    def self.prepare_reset(previous, profile)
      job = @reset_preparation
      if job && job[:previous] == previous && job[:key].last == profile
        return if job.key?(:fiber)
        seed = job[:key][1]
      else
        seed = random_reset_seed(previous)
      end
      @reset_preparation = preparation(seed, profile)
      @reset_preparation[:previous] = previous
    end

    def self.preparation(seed, profile)
      job = { :key => [RULES_VERSION, seed, profile] }
      job[:fiber] = Fiber.new do
        generate(seed, proc { Fiber.yield if job[:deadline] && Ironmon.tracker_uptime_seconds >= job[:deadline] })
      rescue StandardError => error
        echoln "Ironmon could not precompute the next Doubles reset: #{error.message}"
        nil
      end
      job
    end

    def self.validated_pool?(seed, profile)
      @validated_profiles && @validated_profiles[[RULES_VERSION, seed, profile]]
    end

    def self.remember_validated_pool(key)
      @validated_profiles ||= {}
      @validated_profiles.delete(key)
      @validated_profiles.shift if @validated_profiles.size >= DISK_SLOTS
      @validated_profiles[key] = true
    end

    def self.fusion_type_mask(body, head, first, second, types)
      # Mirror the displayed fusion species' canonical type calculation.
      t1 = first[head] == :NORMAL && second[head] == :FLYING ? second[head] : first[head]
      t2 = second[body] == t1 ? first[body] : second[body]
      types.fetch(t1) | types.fetch(t2)
    end

    def self.validate_reset_pool(seed, profile)
      return if validated_pool?(seed, profile)
      _, _, first, second, types, normal, numbers = generation_inputs(seed, nil)
      normal_groups = Hash.new(0)
      normal.each { |_, _, mask| normal_groups[mask] += 1 }
      fusion_groups = Hash.new(0)
      numbers.each do |id|
        body, head0 = (id - 1).divmod(NB_POKEMON)
        fusion_groups[fusion_type_mask(body, head0 + 1, first, second, types)] += 1
      end
      [normal_groups, fusion_groups].each do |groups|
        # At unlimited BST the final tier pairs any two different type masks.
        # Group equal masks together and pair opposite halves of this list:
        # that is a perfect matching exactly when no group exceeds half.
        size = groups.values.sum
        if size.odd? || groups.values.any? { |count| count * 2 > size }
          raise CombatPartnerGenerationError, "This pool has no complete reciprocal combat partner assignment with different type sets."
        end
      end
      remember_validated_pool([RULES_VERSION, seed, profile])
    end

    def self.commit_opening_preparation(seed, profile)
      return if opening_preparation?(seed, profile)
      @opening_preparation = nil
      key = [RULES_VERSION, seed, profile]
      return if cached_table(key)
      reserved = @reset_preparation
      @opening_preparation = if reserved && reserved[:key] == key && reserved[:fiber]
                               reserved
                             else
                               preparation(seed, profile)
                             end
    end

    def self.opening_preparation?(seed, profile)
      @opening_preparation && @opening_preparation[:key] == [RULES_VERSION, seed, profile]
    end

    def self.advance_opening_preparation(seed, profile, foreground = false)
      return false unless opening_preparation?(seed, profile)
      job = @opening_preparation
      advance_preparation(job, foreground)
      table(seed, profile, RULES_VERSION, nil) if !job[:fiber]&.alive? && job[:mapping]
      # A failed speculative slice can still be retried by the foreground consumer.
      @opening_preparation = nil if !job[:fiber]&.alive? && !job[:mapping]
      true
    end

    def self.advance_reset_preparation
      advance_preparation(@reset_preparation)
    end

    def self.advance_preparation(job, foreground = false)
      return unless job && job[:fiber]&.alive?
      now = Ironmon.tracker_uptime_seconds
      return if !foreground && job[:next_slice] && now < job[:next_slice]
      job[:next_slice] = now + RESET_INTERVAL_SECONDS
      job[:deadline] = now + (foreground ? STARTER_SLICE_SECONDS : RESET_SLICE_SECONDS)
      job[:mapping] = Ironmon.with_generation_profile(job[:key].last) { job[:fiber].resume }
    rescue StandardError => error
      job[:fiber] = nil
      echoln "Ironmon could not advance the next Doubles reset: #{error.message}"
    end

    def self.prepared_reset_seed(previous, profile)
      job = @reset_preparation
      return job[:key][1] if job && job[:previous] == previous && job[:key].last == profile
      return nil
    end

    def self.discard_reset_preparation
      @reset_preparation = nil
    end

    def self.discard_unfinished_reset_preparation
      @reset_preparation.delete(:fiber) if @reset_preparation && !@reset_preparation[:mapping]
    end

    def self.path(signature)
      File.join(System.data_directory, "Ironmon", "combat-partners-#{signature.getbyte(0) % DISK_SLOTS}.bin")
    end

    # The digest covers the pinned recipe and table. A collision between disk
    # slots or an interrupted write is a cache miss. The save owns neither file.
    def self.read_cache(signature)
      file = path(signature)
      words = NB_POKEMON * (NB_POKEMON + 1) + 1
      header = CACHE_MAGIC + signature
      return nil unless File.file?(file) && File.size(file) == header.bytesize + 32 + 4 * words
      File.open(file, "rb") do |io|
        return nil unless io.read(header.bytesize) == header
        digest, payload = io.read(32), io.read
        return nil unless Digest::SHA256.digest(signature + payload) == digest
        mapping = payload.unpack("V*")
        return nil unless mapping.each_with_index.all? { |mate, id| mate.zero? || (mate != id && mate < words && mapping[mate] == id) }
        return mapping.freeze
      end
    rescue IOError, SystemCallError
      nil
    end

    def self.write_cache(signature, mapping)
      file = path(signature)
      directory = File.dirname(file)
      begin
        Dir.mkdir(directory)
      rescue Errno::EEXIST
        raise unless File.directory?(directory)
      end
      temp = "#{file}.#{Process.pid}.tmp"
      payload = mapping.pack("V*")
      File.open(temp, "wb") do |io|
        io.write(CACHE_MAGIC + signature + Digest::SHA256.digest(signature + payload))
        io.write(payload)
      end
      File.rename(temp, file)
    rescue IOError, SystemCallError
      # An unavailable cache does not alter the deterministic result.
      nil
    ensure
      begin
        File.delete(temp) if temp && File.file?(temp)
      rescue IOError, SystemCallError
      end
    end

    def self.number(species)
      return species if species.is_a?(Integer)
      return species.id_number if species.respond_to?(:id_number)
      match = /\AB([1-9]\d*)H([1-9]\d*)\z/.match(species.to_s)
      if match
        body, head = match[1].to_i, match[2].to_i
        return body * NB_POKEMON + head if body <= NB_POKEMON && head <= NB_POKEMON
        return nil
      end
      record = GameData::Species.try_get(species)
      record && record.id_number
    end
  end

  def self.prepare_combat_partners(seed = nil, profile_id = nil, rules_version = Configuration::SCHEMA_3_COMBAT_PARTNER_RULES, &checkpoint)
    seed ||= $PokemonGlobal && $PokemonGlobal.ironmon_seed
    profile_id ||= active_generation_profile_id
    with_generation_profile(profile_id) { CombatPartners.table(seed, profile_id, rules_version, checkpoint) }
    true
  end

  def self.combat_partner_species(species_id, seed = nil, profile_id = nil, rules_version = Configuration::SCHEMA_3_COMBAT_PARTNER_RULES)
    seed ||= $PokemonGlobal && $PokemonGlobal.ironmon_seed
    profile_id ||= active_generation_profile_id
    with_generation_profile(profile_id) do
      number = CombatPartners.number(species_id)
      table = CombatPartners.table(seed, profile_id, rules_version, nil)
      mate = table[number] if number && number.positive?
      unless mate && mate.positive?
        raise CombatPartnerGenerationError, "#{species_id} is outside the pinned combat partner pools."
      end
      return GameData::Species.get(mate).id if mate <= NB_POKEMON
      return fusion_species_identity(mate)
    end
  end

  # Each pair emits its larger dex number once, in ascending order of the
  # smaller member. The receiver scans the same pinned pool, skipping indices
  # already assigned. Three bytes per pair keep the shared pipe frame compact.
  def self.combat_partner_fusion_work(seed, profile_id, rules_version = Configuration::SCHEMA_3_COMBAT_PARTNER_RULES, &checkpoint)
    with_generation_profile(profile_id) do
      table = CombatPartners.table(seed, profile_id, rules_version, checkpoint)
      bytes = "".b
      run_fusion_roster(seed, checkpoint).numbers.each_with_index do |number, index|
        checkpoint.call if checkpoint && index % 2048 == 0
        mate = table.fetch(number)
        next if mate < number
        raise CombatPartnerGenerationError, "Combat partner exceeds the worker encoding." if mate >= (1 << 24)
        bytes << (mate & 255) << ((mate >> 8) & 255) << (mate >> 16)
      end
      return { "version" => CombatPartners::FUSION_WORK_VERSION, "sha256" => Digest::SHA256.hexdigest(bytes),
               "pairs" => [bytes].pack("m0") }
    end
  end
end
