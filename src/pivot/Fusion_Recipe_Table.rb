# Seed-wide fusion assignments, shared by gameplay and tracker lookup.
require "digest/sha2"

module Ironmon
  class PlayerFusionMapper
    RECIPE_MAP_MAGIC = "IRFMAP04".b.freeze
    RECIPE_CACHE_SLOTS = 16
    RECIPE_IO_CHUNK = 64 * 1024
    RECIPE_REPLY_LIMIT = 11 * 1024 * 1024
    RECIPE_ERROR_LIMIT = 4096
    GAME_FRAME_FIBER = Fiber.current

    class RecipeCatalogueError < PlayerFusionMappingError; end

    def recipe_species_ids
      ensure_recipe_table
      @recipe_table[:ids]
    end

    def recipe_backed?(species)
      id = recipe_species_number(species)
      return false unless id && id > NB_POKEMON && id <= NB_POKEMON * (NB_POKEMON + 1)
      ensure_recipe_table
      @recipe_table[:canonical][id] != 0
    end

    def canonical_material_ids(species)
      return nil unless recipe_backed?(species)
      code = @recipe_table[:canonical][recipe_species_number(species)]
      [code >> MATERIAL_ID_BITS, code & MATERIAL_ID_MASK]
    end

    # Bootstrap and verify a release from the game's actual species and reverse
    # descriptors before the embedded worker catalogue for that release exists.
    def prepare_from_runtime_catalogue
      @expand_recipe_inputs = true
      ensure_recipe_table
    end

    def self.shared_recipe_table(key)
      @recipe_tables && @recipe_tables[key]
    end

    def self.remember_recipe_table(key, table)
      @recipe_tables ||= {}
      @recipe_tables.delete(key)
      @recipe_tables.shift while @recipe_tables.length >= 2
      @recipe_tables[key] = table
    end

    # A reset can discard a suspended preparation Fiber before it can run ensure.
    def cancel_recipe_request
      @recipe_pipe.close if @recipe_pipe && !@recipe_pipe.closed?
    ensure
      @recipe_pipe = nil
    end

    private

    def recipe_species_number(value)
      return value if value.is_a?(Integer)
      return value.id_number if value.respond_to?(:id_number)
      record = GameData::Species.try_get(value)
      record && record.id_number
    end

    def compact_recipe_request
      service = Ironmon.custom_fusion_pool_service
      same_pool = @fusion_pool.equal?(service.numbers) || @fusion_pool.equal?(service.pool)
      return nil unless same_pool && @base_stat_generator.respond_to?(:source_fingerprint)
      info = service.info
      profile = Ironmon.active_generation_profile_id
      stat_id = @base_stat_generator.source_fingerprint
      return nil unless stat_id.to_s.match?(/\A[0-9a-f]{16}\z/) &&
        info[:fingerprint].to_s.match?(/\A[0-9a-f]{16}\z/) && profile.to_s.match?(/\A[0-9a-f]{64}\z/)
      "IRFPOOL4".b + [@seed, NB_POKEMON, info[:schema_version], info[:size]].pack("q<V3") +
        stat_id + info[:fingerprint] + [profile].pack("H*") + service.packed_pool_membership
    end

    def expanded_recipe_request
      ensure_fusion_pool
      bytes = "IRFREQ04".b + [@seed, NB_POKEMON, @fusion_pool_ids.length].pack("q<V2")
      (1..NB_POKEMON).each do |id|
        normal = GameData::Species.get(id)
        bytes << [normal_bst(normal), type_mask([normal.type1, normal.type2])].pack("VQ<")
      end
      @fusion_pool_ids.each_with_index do |id, index|
        prepare_target_data(id)
        bytes << [id, @paired_result_ids.fetch(id), target_bst(id), target_type_mask(id)].pack("V3Q<")
        @work_checkpoint.call if @work_checkpoint && (index % 512).zero?
      end
      bytes
    end

    def open_recipe_pipe
      name = ENV.fetch("IRONMON_RECIPE_PIPE", "IronmonFusionRecipes-#{Ironmon::TRACKER_PORT}")
      unless name.match?(/\A[A-Za-z0-9][A-Za-z0-9_.-]{0,179}\z/)
        raise PlayerFusionMappingError, "The tracker recipe pipe name is invalid."
      end
      deadline = Process.clock_gettime(Process::CLOCK_MONOTONIC) + 2.0
      begin
        return File.open("\\\\.\\pipe\\#{name}", "r+b")
      rescue Errno::ENOENT, Errno::EACCES, Errno::EBUSY
        if Process.clock_gettime(Process::CLOCK_MONOTONIC) >= deadline
          raise PlayerFusionMappingError, "Open the matching Ironmon tracker to prepare this run's fusion recipes."
        end
        wait_for_recipe_io
        retry
      end
    end

    def wait_for_recipe_io
      started = Process.clock_gettime(Process::CLOCK_MONOTONIC)
      if started >= @recipe_deadline
        raise PlayerFusionMappingError, "The tracker timed out while preparing fusion recipes."
      end
      if @work_checkpoint
        @work_checkpoint.call
      elsif Thread.current.equal?(Thread.main) && !Fiber.current.equal?(GAME_FRAME_FIBER)
        # The outer game loop owns rendering while an archive or lookup Fiber waits.
        Fiber.yield
      else
        sleep(0.008)
        Graphics.update if defined?(Graphics) && Fiber.current.equal?(GAME_FRAME_FIBER)
        return
      end
      # A foreground consumer may resume the same Fiber immediately.
      sleep(0.001) if Process.clock_gettime(Process::CLOCK_MONOTONIC) - started < 0.001
    end

    def write_recipe_bytes(bytes)
      offset = 0
      while offset < bytes.bytesize
        chunk = bytes.byteslice(offset, RECIPE_IO_CHUNK)
        count = @recipe_pipe.write_nonblock(chunk, exception: false)
        if count == :wait_writable || count == 0
          wait_for_recipe_io
          next
        end
        offset += count
      end
    end

    def read_recipe_bytes(length)
      bytes = "".b
      while bytes.bytesize < length
        count = [length - bytes.bytesize, RECIPE_IO_CHUNK].min
        chunk = @recipe_pipe.read_nonblock(count, exception: false)
        if chunk == :wait_readable
          wait_for_recipe_io
          next
        end
        raise EOFError, "The tracker closed its recipe connection." if !chunk || chunk.empty?
        bytes << chunk
      end
      bytes
    end

    def request_recipe_table(request)
      @recipe_deadline = Process.clock_gettime(Process::CLOCK_MONOTONIC) + 120.0
      @recipe_pipe = open_recipe_pipe
      write_recipe_bytes([request.bytesize].pack("V"))
      write_recipe_bytes(request)
      length = read_recipe_bytes(4).unpack1("l<")
      if length < 0 && -length <= RECIPE_ERROR_LIMIT
        detail = read_recipe_bytes(-length).force_encoding(Encoding::UTF_8).scrub
        raise RecipeCatalogueError, detail
      end
      unless length.between?(1, RECIPE_REPLY_LIMIT)
        raise PlayerFusionMappingError, "The tracker returned an invalid fusion recipe response length."
      end
      read_recipe_bytes(length)
    rescue SystemCallError, IOError => error
      raise PlayerFusionMappingError, "The fusion recipe connection to the tracker failed: #{error.message}"
    ensure
      cancel_recipe_request
    end

    def ensure_recipe_table
      return if @recipe_table
      compact = compact_recipe_request unless @expand_recipe_inputs
      request = compact || expanded_recipe_request
      key = Digest::SHA256.digest(request)
      table = self.class.shared_recipe_table(key)
      if !table
        folder = File.expand_path(File.join(System.data_directory, "Ironmon"))
        Dir.mkdir(folder) unless File.directory?(folder)
        cache = File.join(folder, "fusion-recipes-v3-#{key.getbyte(0) % RECIPE_CACHE_SLOTS}.bin")
        table = read_recipe_cache(cache, key) unless @expand_recipe_inputs
        if !table
          begin
            raw = request_recipe_table(request)
          rescue RecipeCatalogueError => compact_error
            raise unless compact
            request = expanded_recipe_request
            begin
              raw = request_recipe_table(request)
            rescue PlayerFusionMappingError => expanded_error
              raise PlayerFusionMappingError, "#{expanded_error.message} (Packaged catalogue: #{compact_error.message})"
            end
          end
          source_key = Digest::SHA256.digest(request)
          table = decode_recipe_table(raw, source_key)
          unless table
            raise PlayerFusionMappingError, "The tracker returned an invalid or incomplete fusion recipe table."
          end
          save_recipe_cache(cache, key, raw, table[:reverse], source_key) unless @expand_recipe_inputs
        end
        self.class.remember_recipe_table(key, table)
      end
      install_recipe_table(table)
    rescue PlayerFusionMappingError
      # A foreground read can lose its pipe while the reconnect screen prepares this same request.
      table = self.class.shared_recipe_table(key)
      raise unless table
      install_recipe_table(table)
    end

    def install_recipe_table(table)
      @recipe_table = table
      @paired_result_ids = table[:reverse]
      @fusion_pool_membership = table[:membership]
    end

    def read_recipe_cache(path, key)
      return nil unless File.file?(path)
      decode_recipe_table(File.binread(path), key)
    rescue IOError, SystemCallError
      nil
    end

    def save_recipe_cache(path, key, raw, reverse, source_key)
      rows = NB_POKEMON * (NB_POKEMON + 1) / 2
      size = 2 * rows + 1
      if raw.bytesize != 84 + (rows + 2 * size) * 4 || source_key != key
        body = RECIPE_MAP_MAGIC + key + raw.byteslice(40, 12 + (rows + size) * 4) + reverse.pack("V*")
        raw = body + Digest::SHA256.digest(body)
      end
      temp = "#{path}.tmp-#{Process.pid}-#{object_id}"
      File.binwrite(temp, raw)
      File.rename(temp, path)
    rescue IOError, SystemCallError
      nil
    ensure
      begin
        File.delete(temp) if temp && File.file?(temp)
      rescue SystemCallError
      end
    end

    def decode_recipe_table(raw, expected_key)
      n = NB_POKEMON
      rows = n * (n + 1) / 2
      size = n * (n + 1) + 1
      short = 84 + 4 * (rows + size)
      return nil unless raw.bytesize == short || raw.bytesize == short + 4 * size
      return nil unless raw.byteslice(0, 8) == RECIPE_MAP_MAGIC && raw.byteslice(8, 32) == expected_key
      return nil unless raw.byteslice(40, 12).unpack("V3") == [n, size, rows]
      return nil unless Digest::SHA256.digest(raw.byteslice(0, raw.bytesize - 32)) == raw.byteslice(-32, 32)
      forward = raw.byteslice(52, 4 * rows).unpack("V*")
      canonical = raw.byteslice(52 + 4 * rows, 4 * size).unpack("V*")
      reverse = if raw.bytesize != short
                  raw.byteslice(52 + 4 * (rows + size), 4 * size).unpack("V*")
                elsif @paired_result_ids
                  Array.new(size) { |id| @paired_result_ids[id] || 0 }
                end
      return nil unless reverse
      membership = Array.new(size, false)
      ids = []
      size.times do |id|
        @work_checkpoint.call if @work_checkpoint && (id & 1023).zero?
        mate = reverse[id]
        if mate != 0
          return nil if id <= n || mate <= n || mate >= size || mate == id || reverse[mate] != id
          membership[id] = true
        end
        code = canonical[id]
        next if code == 0
        return nil unless mate != 0 && canonical[mate] != 0
        body = code >> MATERIAL_ID_BITS
        head = code & MATERIAL_ID_MASK
        return nil unless body.between?(1, n) && head.between?(1, n)
        first, second = body <= head ? [body, head] : [head, body]
        result = forward[(first - 1) * (2 * n - first + 2) / 2 + second - first]
        return nil if result >= size || (body <= head ? result : reverse[result]) != id
        ids << id
      end
      forward.each_with_index do |id, index|
        @work_checkpoint.call if @work_checkpoint && (index & 2047).zero?
        return nil unless id > n && id < size && canonical[id] != 0
      end
      { :forward => forward.freeze, :canonical => canonical.freeze, :reverse => reverse.freeze,
        :membership => membership.freeze, :ids => ids.freeze }.freeze
    end
  end
end
