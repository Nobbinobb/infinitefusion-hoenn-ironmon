module Ironmon
  class CombatPartnerGenerationError < StandardError; end

  # Edmonds' alternating forest. The caller supplies the current matching and
  # enumerates neighbors on demand, so the full fusion graph is never stored.
  class CombatPartnerAugmenter
    WORD_BITS = 32

    def initialize(partners, neighbors, checkpoint)
      @partners = partners
      @neighbors = neighbors
      @checkpoint = checkpoint
      @count = partners.length
    end

    def complete
      @partners.each_index do |root|
        @checkpoint.call if @checkpoint && root % 512 == 0
        next if @partners[root]
        return false unless augment(root)
      end
      true
    end

    def contracted_word(vertex, word)
      words = @blossom_words[@base[vertex]]
      words ? words.fetch(word, 0) : 0
    end

    private

    def augment(root)
      @parents = Array.new(@count)
      @blossom_words = {}
      @base = Array.new(@count) do |i|
        @checkpoint.call if @checkpoint && i % 512 == 0
        i
      end
      @outer = Array.new(@count, false)
      @queue = [root]
      @outer[root] = true
      cursor = 0
      while cursor < @queue.length
        v = @queue[cursor]
        cursor += 1
        @checkpoint.call if @checkpoint && cursor % 32 == 0
        @neighbors.call(v, self) do |u|
          next if @base[v] == @base[u] || @partners[v] == u
          if u == root || (@partners[u] && @parents[@partners[u]])
            contract(v, u)
          elsif !@parents[u]
            @parents[u] = v
            unless @partners[u]
              flip(u)
              return true
            end
            add_outer(@partners[u])
          end
        end
      end
      false
    end

    def add_outer(v)
      return if @outer[v]
      @outer[v] = true
      @queue << v
    end

    def common_base(a, b)
      ancestors = {}
      loop do
        a = @base[a]
        ancestors[a] = true
        break unless @partners[a]
        a = @parents[@partners[a]]
      end
      b = @base[b]
      b = @base[@parents[@partners[b]]] until ancestors[b]
      b
    end

    def trace(v, common, child, blossom)
      until @base[v] == common
        mate = @partners.fetch(v)
        blossom[@base[v]] = blossom[@base[mate]] = true
        @parents[v] = child
        child = mate
        v = @parents.fetch(mate)
      end
    end

    def contract(v, u)
      common = common_base(v, u)
      blossom = {}
      trace(v, common, u, blossom)
      trace(u, common, v, blossom)
      absorbed = {}
      words = @blossom_words[common] || {common / WORD_BITS => 1 << (common % WORD_BITS)}
      blossom.each_key do |base|
        group = @blossom_words.delete(base)
        if group
          group.each { |word, bits| absorbed[word] = absorbed.fetch(word, 0) | bits }
        else
          word = base / WORD_BITS
          absorbed[word] = absorbed.fetch(word, 0) | (1 << (base % WORD_BITS))
        end
      end
      # Version 1 enqueues newly exposed vertices in original index order.
      # Visit the contracting blossoms in that order without scanning the pool.
      absorbed.keys.sort.each_with_index do |word, index|
        @checkpoint.call if @checkpoint && index % 16 == 15
        bits = absorbed[word]
        words[word] = words.fetch(word, 0) | bits
        until bits.zero?
          vertex = word * WORD_BITS + (bits & -bits).bit_length - 1
          @base[vertex] = common
          add_outer(vertex)
          bits &= bits - 1
        end
      end
      @blossom_words[common] = words
    end

    def flip(v)
      while v
        parent = @parents[v]
        following = @partners[parent]
        @partners[v], @partners[parent] = parent, v
        v = following
      end
    end
  end

  class CombatPartnerMatcher
    RULES_VERSION = 1
    FIRST_GAP = 40
    STRICT_LIMIT = 70
    GAP_STEP = 10
    attr_reader :gap, :shared_types_allowed

    # rows are [canonical dex number, run-specific BST, canonical type mask].
    def initialize(rows, seed, checkpoint = nil)
      if rows.length.odd?
        raise CombatPartnerGenerationError, "An odd combat partner pool of #{rows.length} species cannot pair reciprocally."
      end
      @checkpoint = checkpoint
      salt = Ironmon.fnv1a_64_joined([RULES_VERSION, seed, "combat_partners"])
      @rows = ordered_by(rows) { |(id, bst, _)| [bst, Ironmon.fusion_choice_hash(salt ^ id), id] }
      @count = rows.length
      @bst, @mask = [], []
      @rows.each_with_index do |row, i|
        @checkpoint.call if @checkpoint && i % 512 == 0
        @bst << row[1]
        @mask << row[2]
      end
      @by_random_band = ordered_by(0...@count) do |i|
        [@bst[i] / FIRST_GAP, Ironmon.fusion_choice_hash(salt ^ @rows[i][0]), i]
      end
    end

    def generate
      return {} if @count.zero?
      spread = @bst.last - @bst.first
      [false, true].each do |soft|
        limit = soft ? [FIRST_GAP, spread].max : STRICT_LIMIT
        gap = FIRST_GAP
        loop do
          @gap, @shared_types_allowed = gap, soft
          if match_at_gap
            remove_avoidable_overlap if soft
            return verified_map
          end
          break if gap == limit || gap >= spread
          gap = [gap + GAP_STEP, limit].min
        end
      end
      raise CombatPartnerGenerationError, "This pool has no complete reciprocal combat partner assignment with different type sets."
    end

    private

    # Group by BST, then by successive bytes of the seeded rank. Each small
    # native sort keeps the original [BST, rank, tie] order and can finish in
    # a single slice without a Ruby comparison callback on every comparison.
    def ordered_by(items, &key)
      return items.sort_by(&key) unless @checkpoint && items.size > 512
      groups = {}
      items.each_with_index do |item, index|
        @checkpoint.call if index % 256 == 0
        primary, rank, tie = key.call(item)
        (groups[primary] ||= []) << [rank, tie, item]
      end
      ordered = []
      groups.keys.sort.each { |primary| append_in_rank_order(ordered, groups.delete(primary), 56) }
      ordered
    end

    def append_in_rank_order(ordered, group, shift)
      if group.length <= 512 || shift < 0
        previous_size = ordered.length
        group.sort!.each { |entry| ordered << entry.last }
        @checkpoint.call if (previous_size >> 8) != (ordered.length >> 8)
        return
      end
      buckets = {}
      group.each_with_index do |entry, i|
        @checkpoint.call if i % 512 == 0
        (buckets[(entry.first >> shift) & 255] ||= []) << entry
      end
      buckets.keys.sort.each { |byte| append_in_rank_order(ordered, buckets.delete(byte), shift - 8) }
    end

    def compatible_types?(i, j, soft)
      soft ? @mask[i] != @mask[j] : (@mask[i] & @mask[j]).zero?
    end

    def set_pair(i, j)
      @partners[i] = j
      @partners[j] = i
    end

    def bounds
      @low, @high = {}, {}
      left = right = 0
      @bst.each_with_index do |bst, index|
        @checkpoint.call if @checkpoint && index % 512 == 0
        next if @low.key?(bst)
        left += 1 while @bst[left] < bst - @gap
        right += 1 while right < @count && @bst[right] <= bst + @gap
        @low[bst], @high[bst] = left, right
      end
    end

    def each_neighbor(i, soft = @shared_types_allowed)
      bst = @bst[i]
      lo, hi = @low.fetch(bst), @high.fetch(bst)
      left, right = i - 1, i + 1
      while left >= lo || right < hi
        @checkpoint.call if @checkpoint && (right - left) % 256 <= 1
        if left >= lo
          yield left if compatible_types?(i, left, soft)
          left -= 1
        end
        if right < hi
          yield right if compatible_types?(i, right, soft)
          right += 1
        end
      end
    end

    def augmenting_neighbor_word(vertex, word, forest, available)
      bits = available[word]
      if !bits
        bits = 0
        offset = word * CombatPartnerAugmenter::WORD_BITS
        limit = [@count - offset, CombatPartnerAugmenter::WORD_BITS].min
        limit.times { |bit| bits |= 1 << bit if compatible_types?(vertex, offset + bit, @shared_types_allowed) }
        available[word] = bits
      end
      bits & ~forest.contracted_word(vertex, word)
    end

    # Skip blocks of vertices already in the same blossom. Both directions
    # still offer the nearest original index first, breaking ties to the left.
    def each_augmenting_neighbor(vertex, forest)
      @neighbor_words ||= {}
      available = @neighbor_words[[@shared_types_allowed, @mask[vertex]]] ||= []
      width = CombatPartnerAugmenter::WORD_BITS
      bst = @bst[vertex]
      lo, hi = @low.fetch(bst), @high.fetch(bst)
      left_word = right_word = vertex / width
      center = vertex % width
      middle = augmenting_neighbor_word(vertex, left_word, forest, available)
      left = middle & ((1 << center) - 1)
      right = middle & (-1 << (center + 1))
      loop do
        while left.zero? && left_word * width > lo
          left_word -= 1
          @checkpoint.call if @checkpoint && left_word % 8 == 0
          left = augmenting_neighbor_word(vertex, left_word, forest, available)
        end
        while right.zero? && (right_word + 1) * width < hi
          right_word += 1
          @checkpoint.call if @checkpoint && right_word % 8 == 0
          right = augmenting_neighbor_word(vertex, right_word, forest, available)
        end
        before = left.zero? ? lo - 1 : left_word * width + left.bit_length - 1
        after = right.zero? ? hi : right_word * width + (right & -right).bit_length - 1
        break if before < lo && after >= hi
        if before >= lo && (after >= hi || vertex - before <= after - vertex)
          left ^= 1 << (before % width)
          yield before
        else
          right &= right - 1
          yield after
        end
      end
    end

    # All neighbors of a scarce species are considered. A failing injection on
    # even a subset proves no perfect matching exists. Forced edges are safe.
    def scarce_feasible?
      edges = {}
      tails = (0...[@count, 128].min).to_a + ([@count - 128, 0].max...@count).to_a
      tails.uniq.each do |i|
        list = []
        each_neighbor(i) { |j| list << j; break if list.length > 24 }
        return false if list.empty?
        edges[i] = list if list.length <= 24
      end
      owners = {}
      edges.keys.sort_by { |i| [edges[i].length, i] }.each do |i|
        return false unless assign_scarce(i, edges, owners, {})
        set_pair(i, edges[i][0]) if edges[i].length == 1
      end
      true
    end

    def assign_scarce(i, edges, owners, seen)
      edges.fetch(i).each do |j|
        next if seen[j]
        seen[j] = true
        if !owners[j] || assign_scarce(owners[j], edges, owners, seen)
          owners[j] = i
          return true
        end
      end
      false
    end

    def greedy_strict(order)
      waiting = {}
      order.each_with_index do |i, index|
        @checkpoint.call if @checkpoint && index % 128 == 0
        next if @partners[i]
        group = waiting.find do |mask, candidates|
          (@mask[i] & mask).zero? && (@bst[i] - @bst[candidates.last]).abs <= @gap
        end
        if group
          set_pair(i, group[1].pop)
          waiting.delete(group[0]) if group[1].empty?
        else
          (waiting[@mask[i]] ||= []) << i
        end
      end
    end

    def short_paths(free, soft)
      free.each_with_index do |i, index|
        next if @partners[i]
        (index + 1...free.length).each do |offset|
          @checkpoint.call if @checkpoint && offset % 256 == 0
          j = free[offset]
          break if @bst[j] - @bst[i] > 3 * @gap
          next if @partners[j]
          if @bst[j] - @bst[i] <= @gap && compatible_types?(i, j, soft)
            set_pair(i, j)
          else
            each_neighbor(i, soft) do |other|
              mate = @partners[other]
              next unless mate && (@bst[j] - @bst[mate]).abs <= @gap && compatible_types?(j, mate, soft)
              set_pair(i, other)
              set_pair(j, mate)
              break
            end
          end
          break if @partners[i]
        end
      end
    end

    def match_at_gap
      @partners = Array.new(@count)
      bounds
      return false unless scarce_feasible?
      greedy_strict(@by_random_band)
      greedy_strict((0...@count))
      free = @partners.each_index.select do |i|
        @checkpoint.call if @checkpoint && i % 512 == 0
        !@partners[i]
      end
      short_paths(free, false)
      short_paths(free, true) if @shared_types_allowed
      return true if @partners.all?
      # Restore all legal edges for the exact completion. An unsuccessful
      # heuristic alone must never trigger a wider or less strict rule.
      CombatPartnerAugmenter.new(@partners, method(:each_augmenting_neighbor), @checkpoint).complete
    end

    # Opening the fallback tier can leave a shared edge whose two ends can be
    # reassigned to opposite ends of another pair at the same BST limit.
    def remove_avoidable_overlap
      @partners.each_with_index do |mate, i|
        @checkpoint.call if @checkpoint && i % 512 == 0
        next if mate < i || compatible_types?(i, mate, false)
        each_neighbor(i, false) do |other|
          fourth = @partners.fetch(other)
          next unless (@bst[mate] - @bst[fourth]).abs <= @gap && compatible_types?(mate, fourth, false)
          set_pair(i, other)
          set_pair(mate, fourth)
          break
        end
      end
    end

    def verified_map
      result = {}
      @partners.each_with_index do |j, i|
        @checkpoint.call if @checkpoint && i % 512 == 0
        unless j && i != j && @partners[j] == i && (@bst[i] - @bst[j]).abs <= @gap &&
               compatible_types?(i, j, @shared_types_allowed)
          raise CombatPartnerGenerationError, "The generated combat partner table is inconsistent."
        end
        result[@rows[i][0]] = @rows[j][0]
      end
      result.freeze
    end
  end
end
