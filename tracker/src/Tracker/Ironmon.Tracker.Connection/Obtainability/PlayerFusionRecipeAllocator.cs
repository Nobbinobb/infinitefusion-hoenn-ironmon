using System.Numerics;
using System.Text;

namespace Ironmon.Tracker.Connection.Obtainability;

/// <summary>
/// Allocates all playable ingredient orders together so duplicate choices, reversals and low-material bonuses see the same run-wide state.
/// </summary>
internal sealed class PlayerFusionRecipeAllocator
{
    private const int _rangeStep = 5;
    private const int _lowMaterialLimit = 300;
    private const int _bonusLimit = 400;
    private const int _highMaterialLimit = 650;
    private const int _highResultFloor = 600;
    private const int _rankVersion = 2;
    private const ulong _hashOffset = 14695981039346656037UL;
    private const ulong _hashPrime = 1099511628211UL;
    private const string _rollPurpose = "bst_target";
    private const string _rankingPurpose = "target_match";
    private const string _rankDelimiter = "|";
    private static readonly int[] _reuseRates = [100, 35, 18, 12, 8, 4, 2];
    private readonly long _seed;
    private readonly int[] _reverse;
    private readonly int[] _bst;
    private readonly ulong[] _types;
    private readonly int[] _counts;
    private readonly byte[][] _rankSuffix;
    private readonly int[] _families;
    private readonly int[] _sums;
    private readonly int[] _positions;
    private readonly ulong[] _unused;
    private readonly ulong[][] _lowAtMost;
    private readonly ulong[][] _highAtMost;
    private readonly Dictionary<ulong, ulong[]> _compatibleMasks = [];
    private readonly int[] _centers;
    private readonly int _wordCount;
    private readonly Row[] _rows;
    private readonly int[] _forward;
    private readonly int[] _normalBst;
    private readonly int[][] _categoryRows;
    private readonly ulong[] _normalTypes;
    private readonly int[] _allSpecies;
    private readonly int _maximum;

    /// <summary>
    /// Indexes both orientations of every reverse family by their combined strength.
    /// </summary>
    /// <param name="seed">Run seed.</param>
    /// <param name="normalBst">Generated normal species totals by identifier.</param>
    /// <param name="normalTypes">Normal type masks by identifier.</param>
    /// <param name="reverse">Reciprocal species mapping for the complete custom pool.</param>
    /// <param name="bst">Generated fusion stat totals by identifier.</param>
    /// <param name="types">Fusion type masks by identifier.</param>
    /// <param name="categoryRows">Precomputed material row indices grouped by increasing BST gap.</param>
    internal PlayerFusionRecipeAllocator(long seed, int[] normalBst, ulong[] normalTypes, int[] reverse, int[] bst, ulong[] types, int[][] categoryRows)
    {
        _seed = seed;
        _normalBst = normalBst;
        _categoryRows = categoryRows;
        _normalTypes = normalTypes;
        _reverse = reverse;
        _bst = bst;
        _types = types;
        _counts = new int[reverse.Length];
        _rankSuffix = new byte[reverse.Length][];
        _allSpecies = [.. Enumerable.Range(1, reverse.Length - 1).Where(id => reverse[id] != 0)];
        _maximum = _allSpecies.Max(id => bst[id]);
        _families = [.. _allSpecies.Where(id => id < reverse[id]).OrderBy(id => bst[id] + bst[reverse[id]])];
        _sums = [.. _families.Select(id => bst[id] + bst[reverse[id]])];
        _positions = new int[reverse.Length];
        _wordCount = (_families.Length + 63) / 64;
        _unused = new ulong[_wordCount];
        _lowAtMost = [.. Enumerable.Range(0, _maximum + 2).Select(_ => new ulong[_wordCount])];
        _highAtMost = [.. Enumerable.Range(0, _maximum + 2).Select(_ => new ulong[_wordCount])];
        ulong[] materials = [.. normalTypes.Skip(1).Distinct()];
        foreach (ulong first in materials)
        {
            foreach (ulong second in materials)
                _compatibleMasks.TryAdd(first | second, []);
        }

        foreach (ulong mask in _compatibleMasks.Keys.ToArray())
            _compatibleMasks[mask] = new ulong[_wordCount];

        for (int pos = 0; pos < _families.Length; pos++)
        {
            int a = _families[pos], b = reverse[a], word = pos >> 6;
            ulong bit = 1UL << (pos & 63);
            _positions[a] = _positions[b] = pos;
            _unused[word] |= bit;
            _lowAtMost[Math.Min(bst[a], bst[b]) + 1][word] |= bit;
            _highAtMost[Math.Max(bst[a], bst[b]) + 1][word] |= bit;
        }

        ulong[][] firstTypes = new ulong[64][], secondTypes = new ulong[64][];
        for (int pos = 0; pos < _families.Length; pos++)
        {
            int a = _families[pos], b = reverse[a];
            IndexTypes(firstTypes, types[a], pos);
            IndexTypes(secondTypes, types[b], pos);
        }

        foreach (var entry in _compatibleMasks)
        {
            for (int word = 0; word < _wordCount; word++)
            {
                ulong a = 0, b = 0;
                for (ulong t = entry.Key; t != 0; t &= t - 1)
                {
                    int type = BitOperations.TrailingZeroCount(t);
                    a |= firstTypes[type]?[word] ?? 0;
                    b |= secondTypes[type]?[word] ?? 0;
                }
                entry.Value[word] = a & b;
            }
        }

        for (int bound = 1; bound < _lowAtMost.Length; bound++)
        {
            for (int w = 0; w < _wordCount; w++)
            {
                _lowAtMost[bound][w] |= _lowAtMost[bound - 1][w];
                _highAtMost[bound][w] |= _highAtMost[bound - 1][w];
            }
        }

        _centers = new int[Math.Max(_maximum + 65, _bonusLimit + 1)];
        int position = 0;
        for (int target = 0; target < _centers.Length; target++)
        {
            while (position < _families.Length && _sums[position] < 2 * target)
                position++;
            _centers[target] = Math.Min(_wordCount - 1, position >> 6);
        }
        foreach (int id in _allSpecies)
            _rankSuffix[id] = Encoding.ASCII.GetBytes(FormattableString.Invariant($"{id}|{reverse[id]}"));

        int count = normalBst.Length - 1;
        _rows = new Row[count * (count + 1) / 2];
        _forward = new int[_rows.Length];

        void IndexTypes(ulong[][] table, ulong mask, int pos)
        {
            for (ulong t = mask; t != 0; t &= t - 1)
            {
                int type = BitOperations.TrailingZeroCount(t);
                (table[type] ??= new ulong[_wordCount])[pos >> 6] |= 1UL << (pos & 63);
            }
        }
    }

    /// <summary>
    /// Creates the final ordered material map and checks that every playable output has a playable reverse.
    /// </summary>
    /// <returns>The first orientation for each unordered material row. The second is its reciprocal reverse.</returns>
    internal int[] Allocate()
    {
        int rowIndex = 0;
        for (int first = 1; first < _normalBst.Length; first++)
        {
            for (int second = first; second < _normalBst.Length; second++, rowIndex++)
            {
                int strong = Math.Max(_normalBst[first], _normalBst[second]);
                int weak = Math.Min(_normalBst[first], _normalBst[second]);
                (int lower, int upper) = PlayerFusionMappingWorker.FusionBstRange(strong, weak);
                ulong roll = Prefix(first, second, _rollPurpose, false);
                int target = lower + (int)(roll % (uint)(upper - lower + 1));
                _rows[rowIndex] = new Row(first, second, strong, weak, lower, upper, target, _normalTypes[first] | _normalTypes[second], Prefix(first, second, _rankingPurpose, true));
            }
        }

        foreach (int index in _categoryRows[0])
            _rows[index].GuaranteedUpgrade = true;

        Parallel.For(0, _rows.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount * 3 / 8) }, index => SetOriginal(index));
        int[] order = [.. Enumerable.Range(0, _categoryRows.Length)];
        for (int i = order.Length - 1; i > 0; i--)
        {
            int other = (int)(Draw(i, 815) % (uint)(i + 1));
            (order[i], order[other]) = (order[other], order[i]);
        }
        foreach (int category in order.OrderBy(category => category != 0))
        {
            foreach (int index in _categoryRows[category].OrderBy(index => Draw(index, 918)).ThenBy(index => index))
                Assign(index, category);
        }
        RepairReverses();
        ApplyLowBonuses();
        for (int i = 0; i < _rows.Length; i++)
        {
            int first = _forward[i];
            Row row = _rows[i];
            if (_counts[first] <= 0 || _counts[_reverse[first]] <= 0)
                throw new InvalidDataException($"Fusion recipe {row.First}+{row.Second} has an unbacked result.");

            bool insideBand = row.BonusAccepted
                ? Math.Min(_bst[first], _bst[_reverse[first]]) >= row.Strong && Math.Max(_bst[first], _bst[_reverse[first]]) <= _bonusLimit
                : Permitted(row, first);

            if (!insideBand || !Compatible(row, first))
                throw new InvalidDataException($"Fusion recipe {row.First}+{row.Second} violates its type or strength rule.");
        }
        return _forward;
    }

    /// <summary>
    /// Selects an executable ordered material recipe for each backed fusion, preferring the least widening and then the lowest ordered key.
    /// </summary>
    /// <returns>Packed body/head pairs indexed by fusion identifier, or zero for an unbacked result.</returns>
    internal int[] CanonicalMaterials()
    {
        int[] widths = Enumerable.Repeat(int.MaxValue, _reverse.Length).ToArray();
        int[] canonical = new int[_reverse.Length];
        for (int index = 0; index < _rows.Length; index++)
        {
            Row row = _rows[index];
            int result = _forward[index];
            int width = row.BonusAccepted ? 0 : Width(row, result);
            Add(result, row.First, row.Second, width);
            if (!row.Self)
                Add(_reverse[result], row.Second, row.First, width);
        }
        return canonical;

        void Add(int result, int body, int head, int width)
        {
            int code = (body << 10) | head;
            if (width < widths[result] || width == widths[result] && code < canonical[result])
                (widths[result], canonical[result]) = (width, code);
        }
    }

    /// <summary>
    /// Resolves the unmodified rolled target and the high-material exception before category assignment.
    /// </summary>
    /// <param name="i">Unordered material row.</param>
    private void SetOriginal(int i)
    {
        Row row = _rows[i];
        int pick = Find(row, row.Min, row.Max);
        if (pick == 0)
            pick = Find(row, row.Floor, row.Ceiling, enforceFloors: true);

        if (row.Weak >= _highMaterialLimit && (pick == 0 || !Permitted(row, pick)))
        {
            pick = Find(row, row.Min, row.Max, enforceFloors: true);
            if (pick == 0)
                pick = Find(row, row.Min - _rangeStep, row.Max + _rangeStep, enforceFloors: true);

            if (pick == 0)
            {
                row.HighException = true;
                row.Min = _highResultFloor;
                row.Max += _rangeStep;
                pick = Find(row, row.Min, row.Max);
            }

            if (pick == 0)
                throw new InvalidDataException($"No high-strength fusion for {row.First}+{row.Second}.");
        }

        if (pick == 0)
            throw new InvalidDataException($"No type-compatible fusion within the allowed strength range for {row.First}+{row.Second}.");
        row.Native = pick;
    }

    /// <summary>
    /// Applies unused priority at the original BST score, followed by seeded duplicate decisions and bounded widening.
    /// </summary>
    /// <param name="i">Unordered material row.</param>
    /// <param name="category">Material BST-gap category.</param>
    private void Assign(int i, int category)
    {
        Row row = _rows[i];
        int pick = row.Native;
        if (Used(row, pick))
        {
            bool fallback = Width(row, pick) > 0;
            int tied = Find(row, fallback ? row.Floor : row.Min, fallback ? row.Ceiling : row.Max, Choice.Unused, enforceFloors: true, maxScore: Score(row.Target, pick));
            if (tied != 0)
                row.Native = pick = tied;
        }

        if (Used(row, pick) && _reuseRates[category] < 100)
        {
            for (int step = 0; step <= 1; step++)
            {
                if (Draw(i, 4000 + step) % 100 < (uint)Math.Min(100, _reuseRates[category] + 20 * step))
                    break;

                int alternate = Find(row, Math.Max(row.Min - _rangeStep * step, row.Floor), Math.Min(row.Max + _rangeStep * step, row.Ceiling), Choice.Unused, signs: pick);
                if (alternate != 0)
                {
                    pick = alternate;
                    break;
                }
            }
        }

        Set(i, pick);
    }

    /// <summary>
    /// Finds the closest legal reverse family, using the seeded orientation rank to break a score tie.
    /// </summary>
    /// <param name="row">Material row and input type mask.</param>
    /// <param name="min">Inclusive BST floor for both orientations.</param>
    /// <param name="max">Inclusive BST ceiling for both orientations.</param>
    /// <param name="choice">Required coverage status.</param>
    /// <param name="signs">Original oriented winner whose strength outcomes must be preserved, or zero.</param>
    /// <param name="enforceFloors">Whether to enforce the per-orientation upgrade floors.</param>
    /// <param name="maxScore">Largest accepted sum of distances from the roll.</param>
    /// <param name="bonus">Whether to use the low-input bonus ranking.</param>
    /// <param name="bonusTarget">The low-input bonus roll when enabled.</param>
    /// <returns>The winning first orientation or zero.</returns>
    private int Find(Row row, int min, int max, Choice choice = Choice.Any, int signs = 0, bool enforceFloors = false, int maxScore = int.MaxValue, bool bonus = false, int bonusTarget = 0)
    {
        int target = bonus ? bonusTarget : row.Target;
        int best = maxScore, result = 0;
        ulong rank = ulong.MaxValue;
        int signA = Math.Sign(_bst[signs] - row.Strong), signB = Math.Sign(_bst[_reverse[signs]] - row.Strong);
        int lowMin = min, highMin = min, lowMax = max, highMax = max;
        if (signs != 0)
        {
            Bound(Math.Min(signA, signB), ref lowMin, ref lowMax);
            Bound(Math.Max(signA, signB), ref highMin, ref highMax);
        }

        if (lowMin > lowMax || highMin > highMax)
            return 0;

        ulong[] lowLower = _lowAtMost[Math.Clamp(lowMin, 0, _maximum + 1)], lowUpper = _lowAtMost[Math.Clamp(lowMax + 1, 0, _maximum + 1)];
        ulong[] highLower = _highAtMost[Math.Clamp(highMin, 0, _maximum + 1)], highUpper = _highAtMost[Math.Clamp(highMax + 1, 0, _maximum + 1)];
        ulong[] compatible = _compatibleMasks[row.Mask];
        void Bound(int sign, ref int lower, ref int upper)
        {
            if (sign <= 0) upper = Math.Min(upper, row.Strong + sign);
            if (sign >= 0) lower = Math.Max(lower, row.Strong + sign);
        }

        void Visit(int word)
        {
            ulong bits = compatible[word] & lowUpper[word] & ~lowLower[word] & highUpper[word] & ~highLower[word];
            if (choice == Choice.Unused) bits &= _unused[word];
            if (choice == Choice.Backed) bits &= ~_unused[word];
            while (bits != 0)
            {
                int a = _families[(word << 6) + BitOperations.TrailingZeroCount(bits)], b = _reverse[a];
                bits &= bits - 1;
                int x = _bst[a], y = _bst[b];
                int score = Math.Abs(x - target) + Math.Abs(y - target);
                if (score > best)
                    continue;

                Try(a, b, x, y, score);
                Try(b, a, y, x, score);
            }
        }

        void Try(int a, int b, int x, int y, int score)
        {
            if (enforceFloors && (x < row.FirstFloor || y < row.SecondFloor)
                || signs != 0 && (Math.Sign(x - row.Strong) != signA || Math.Sign(y - row.Strong) != signB)
                || choice == Choice.Unused && Used(row, a)
                || choice == Choice.Backed && (_counts[a] == 0 || _counts[b] == 0)
                || bonus && row.Self && _counts[b] == 0)
            {
                return;
            }

            ulong candidate = bonus ? BonusRank(row.First, row.Second, a) : Hash(row.Prefix, _rankSuffix[a]);
            if (score < best || candidate < rank || candidate == rank && (result == 0 || a < result))
            {
                best = score;
                rank = candidate;
                result = a;
            }
        }

        int center = _centers[Math.Clamp(target, 0, _centers.Length - 1)], twice = 2 * target;
        int left = center - 1, right = center + 1;
        Visit(center);
        while (left >= 0 || right < _wordCount)
        {
            if (left >= 0)
            {
                int sum = _sums[Math.Min(_sums.Length - 1, ((left + 1) << 6) - 1)];
                if (sum < lowMin + highMin || twice - sum > best)
                {
                    left = -1;
                }
                else
                {
                    Visit(left--);
                }
            }

            if (right < _wordCount)
            {
                int sum = _sums[right << 6];
                if (sum > lowMax + highMax || sum - twice > best)
                {
                    right = _wordCount;
                }
                else
                {
                    Visit(right++);
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Repairs self-material rows whose virtual second orientation lacks a physically playable recipe.
    /// </summary>
    private void RepairReverses()
    {
        for (int i = 0; i < _rows.Length; i++)
        {
            Row row = _rows[i];
            int old = _forward[i];
            if (!row.Self || _counts[_reverse[old]] > 0)
                continue;

            int pick = Find(row, row.Min, row.Max, Choice.Backed, old, true);
            if (pick == 0)
                pick = Find(row, row.Min, row.Max, Choice.Backed, enforceFloors: true);

            if (pick == 0)
                pick = Find(row, row.Min, Math.Min(row.Max + _rangeStep, row.Ceiling), Choice.Backed, enforceFloors: true);

            if (pick != 0)
            {
                Set(i, pick);
                continue;
            }

            (int donor, int result) = FindDonor(old, false);
            if (donor < 0)
            {
                IEnumerable<int> candidates = _allSpecies.Where(id => Compatible(row, id) && Permitted(row, id) && (row.HighException || Math.Min(_bst[id], _bst[_reverse[id]]) >= row.Strong) && Width(row, id) <= _rangeStep)
                    .OrderBy(id => Width(row, id)).ThenBy(id => Score(row.Target, id)).ThenBy(id => Draw(id, i));

                foreach (int candidate in candidates)
                {
                    (donor, result) = FindDonor(candidate, true);
                    if (donor >= 0)
                        break;
                }

                if (donor < 0)
                {
                    pick = Find(row, row.Floor, row.Ceiling, Choice.Backed, enforceFloors: true);
                    if (pick == 0 && !row.HighException && row.Weak >= _highMaterialLimit)
                    {
                        row.HighException = true;
                        row.Min = _highResultFloor;
                        row.Max += _rangeStep;
                        pick = Find(row, row.Floor, row.Ceiling, Choice.Backed, enforceFloors: true);
                    }

                    if (pick == 0)
                        throw new InvalidDataException($"Could not back reverse fusion for {row.First}+{row.Second}.");

                    Set(i, pick);
                    continue;
                }

                Set(i, result);
            }

            Set(donor, result);
        }
    }

    /// <summary>
    /// Finds the closest permissible distinct-ingredient row to support a self-pair and its reverse.
    /// </summary>
    /// <param name="candidate">First orientation of the candidate family.</param>
    /// <param name="joint">Whether both previous donor orientations may lose their last recipe together.</param>
    /// <returns>The donor index and ordered outcome, or a negative index.</returns>
    private (int Donor, int Result) FindDonor(int candidate, bool joint)
    {
        int donor = -1, result = 0, mate = _reverse[candidate];
        var best = (int.MaxValue, int.MaxValue, ulong.MaxValue);
        for (int j = 0; j < _rows.Length; j++)
        {
            Row row = _rows[j];
            if (row.Self || !Compatible(row, candidate))
                continue;

            int old = _forward[j];
            int count = _counts[old], reverseCount = _counts[_reverse[old]];
            if (joint ? (count == 1) != (reverseCount == 1) : count < 2 || reverseCount < 2)
                continue;

            int width = Width(row, candidate);
            if (width > _rangeStep || width > best.Item1 || joint && !Permitted(row, candidate))
                continue;

            for (int side = 0; side < 2; side++)
            {
                int pick = joint || side == 0 ? candidate : mate;
                if (!Permitted(row, pick) || !SameSigns(row, pick, row.Native))
                    continue;

                var key = (width, Score(row.Target, pick), Draw(j, 86));
                if (key.CompareTo(best) < 0)
                    (donor, result, best) = (j, pick, key);

                if (joint)
                    break;
            }
        }

        return (donor, result);
    }

    /// <summary>
    /// Reassigns a low-material row to its bonus roll only when all old playable orientations have another recipe.
    /// </summary>
    private void ApplyLowBonuses()
    {
        IEnumerable<int> eligible = Enumerable.Range(0, _rows.Length).Where(i => _rows[i].Strong <= _lowMaterialLimit)
            .OrderBy(i => BonusRank(0, 0, i)).ThenBy(i => i);

        foreach (int index in eligible)
        {
            Row row = _rows[index];
            int old = _forward[index];
            if (_counts[old] < 2 || !row.Self && _counts[_reverse[old]] < 2)
                continue;

            int target = row.Strong + (int)(Draw(index, 0x524f4c4c) % (uint)(_bonusLimit + 1 - row.Strong));
            int pick = Find(row, row.Strong, _bonusLimit, bonus: true, bonusTarget: target);
            if (pick != 0)
            {
                Set(index, pick);
                row.BonusAccepted = true;
            }
        }
    }

    /// <summary>
    /// Updates actual playable counts for a single assignment, omitting the virtual reverse of a self-pair.
    /// </summary>
    /// <param name="index">Material row index.</param>
    /// <param name="result">First oriented result.</param>
    private void Set(int index, int result)
    {
        int old = _forward[index];
        bool self = _rows[index].Self;
        if (old != 0)
        {
            _counts[old]--;
            if (!self)
                _counts[_reverse[old]]--;
        }

        _forward[index] = result;
        _counts[result]++;
        if (!self)
            _counts[_reverse[result]]++;

        if (old != 0)
            UpdateAvailability(old);

        UpdateAvailability(result);
    }

    /// <summary>
    /// Updates the indexed unused-family bit after changing a playable recipe.
    /// </summary>
    /// <param name="species">A member of the affected reciprocal pair.</param>
    private void UpdateAvailability(int species)
    {
        int pos = _positions[species];
        ulong bit = 1UL << (pos & 63);
        if (_counts[species] > 0 && _counts[_reverse[species]] > 0)
        {
            _unused[pos >> 6] &= ~bit;
        }
        else
        {
            _unused[pos >> 6] |= bit;
        }
    }

    /// <summary>
    /// Tests both orientations against the input types.
    /// </summary>
    /// <param name="row">Material row.</param>
    /// <param name="result">Candidate identifier.</param>
    /// <returns>Whether both results match an input type.</returns>
    private bool Compatible(Row row, int result)
        => (_types[result] & row.Mask) != 0 && (_types[_reverse[result]] & row.Mask) != 0;

    /// <summary>
    /// Tests both stat totals against the permitted material and orientation bounds.
    /// </summary>
    /// <param name="row">Material row.</param>
    /// <param name="result">Candidate identifier.</param>
    /// <returns>Whether both resulting orientations satisfy the strength constraints.</returns>
    private bool Permitted(Row row, int result)
    {
        return _bst[result] >= Math.Max(row.Floor, row.FirstFloor) && _bst[_reverse[result]] >= Math.Max(row.Floor, row.SecondFloor)
            && Math.Max(_bst[result], _bst[_reverse[result]]) <= row.Ceiling;
    }

    /// <summary>
    /// Measures widening beyond the original interval.
    /// </summary>
    /// <param name="row">Material row.</param>
    /// <param name="result">Candidate identifier.</param>
    /// <returns>Maximum outward difference in BST points.</returns>
    private int Width(Row row, int result)
        => Math.Max(0, Math.Max(row.Min - Math.Min(_bst[result], _bst[_reverse[result]]), Math.Max(_bst[result], _bst[_reverse[result]]) - row.Max));

    /// <summary>
    /// Tests both oriented strength outcomes against an existing assignment.
    /// </summary>
    /// <param name="row">Material row.</param>
    /// <param name="a">Candidate result.</param>
    /// <param name="b">Reference result.</param>
    /// <returns>Whether stronger, equal, and weaker outcomes agree in each orientation.</returns>
    private bool SameSigns(Row row, int a, int b)
        => Math.Sign(_bst[a] - row.Strong) == Math.Sign(_bst[b] - row.Strong) && Math.Sign(_bst[_reverse[a]] - row.Strong) == Math.Sign(_bst[_reverse[b]] - row.Strong);

    /// <summary>
    /// Tests whether this row adds any new playable result.
    /// </summary>
    /// <param name="row">Material row.</param>
    /// <param name="result">Candidate identifier.</param>
    /// <returns>True when every playable candidate orientation already has a recipe.</returns>
    private bool Used(Row row, int result)
        => _counts[result] > 0 && (row.Self || _counts[_reverse[result]] > 0);

    /// <summary>
    /// Calculates the combined distance of the two generated BSTs to the rolled target.
    /// </summary>
    /// <param name="target">Rolled target.</param>
    /// <param name="result">Candidate identifier.</param>
    /// <returns>Combined absolute distance in BST points.</returns>
    private int Score(int target, int result) => Math.Abs(_bst[result] - target) + Math.Abs(_bst[_reverse[result]] - target);

    /// <summary>
    /// Constructs the original material roll or ordered result ranking prefix.
    /// </summary>
    /// <param name="first">Lower material identifier.</param>
    /// <param name="second">Upper material identifier.</param>
    /// <param name="purpose">Generator hash domain.</param>
    /// <param name="trailingDelimiter">Whether additional rank components follow.</param>
    /// <returns>Intermediate FNV-1a hash.</returns>
    private ulong Prefix(int first, int second, string purpose, bool trailingDelimiter)
        => Hash(_hashOffset, Encoding.ASCII.GetBytes(FormattableString.Invariant($"{_rankVersion}|{_seed}|player_fusion|{purpose}|{first}|{second}") + (trailingDelimiter ? _rankDelimiter : string.Empty)));

    /// <summary>
    /// Updates the FNV-1a tie rank.
    /// </summary>
    /// <param name="hash">Previous hash state.</param>
    /// <param name="bytes">Bytes to append.</param>
    /// <returns>Unsigned rank.</returns>
    private static ulong Hash(ulong hash, byte[] bytes)
    {
        foreach (byte item in bytes)
            hash = unchecked((hash ^ item) * _hashPrime);

        return hash;
    }

    /// <summary>
    /// Computes the SplitMix64 policy draw without consuming another material's stream.
    /// </summary>
    /// <param name="index">Material or species identifier.</param>
    /// <param name="salt">Purpose identifier.</param>
    /// <returns>Unsigned draw.</returns>
    private ulong Draw(int index, int salt)
    {
        ulong value = unchecked(((ulong)(uint)_seed << 32 ^ (uint)index ^ (ulong)(uint)salt * 0xd6e8feb86659fd93UL) + 0x9e3779b97f4a7c15UL);
        value = unchecked((value ^ value >> 30) * 0xbf58476d1ce4e5b9UL);
        value = unchecked((value ^ value >> 27) * 0x94d049bb133111ebUL);
        return value ^ value >> 31;
    }

    /// <summary>
    /// Computes the low-input bonus ordering and tie rank.
    /// </summary>
    /// <param name="first">First material, or zero for global ordering.</param>
    /// <param name="second">Second material, or zero for global ordering.</param>
    /// <param name="id">Species or ingredient pair index.</param>
    /// <returns>Unsigned 32-bit rank.</returns>
    private uint BonusRank(int first, int second, int id)
    {
        uint rank = unchecked((uint)_seed ^ (uint)first * 73856093U ^ (uint)second * 19349663U ^ (uint)id * 83492791U);
        rank = unchecked((rank ^ rank >> 16) * 0x85ebca6bU);
        rank = unchecked((rank ^ rank >> 13) * 0xc2b2ae35U);
        return rank ^ rank >> 16;
    }

    /// <summary>
    /// Selects which existing coverage states may be considered.
    /// </summary>
    private enum Choice
    {
        Any,
        Unused,
        Backed
    }

    /// <summary>
    /// Stores the stat roll, legal band and native choice for one unordered ingredient key.
    /// </summary>
    /// <remarks>
    /// Initializes the bounds and target for this material pair before assigning its result.
    /// </remarks>
    /// <param name="first">Lower material identifier.</param>
    /// <param name="second">Upper material identifier.</param>
    /// <param name="strong">Higher material BST.</param>
    /// <param name="weak">Lower material BST.</param>
    /// <param name="min">Original minimum BST.</param>
    /// <param name="max">Original maximum BST.</param>
    /// <param name="target">Rolled BST target.</param>
    /// <param name="mask">Combined material types.</param>
    /// <param name="prefix">Seeded result ranking prefix.</param>
    private sealed class Row(int first, int second, int strong, int weak, int min, int max, int target, ulong mask, ulong prefix)
    {
        /// <summary>
        /// Gets the lower material identifier.
        /// </summary>
        internal int First { get; } = first;

        /// <summary>
        /// Gets the upper material identifier.
        /// </summary>
        internal int Second { get; } = second;

        /// <summary>
        /// Gets the higher material BST.
        /// </summary>
        internal int Strong { get; } = strong;

        /// <summary>
        /// Gets the lower material BST.
        /// </summary>
        internal int Weak { get; } = weak;

        /// <summary>
        /// Gets the rolled BST target.
        /// </summary>
        internal int Target { get; } = target;

        /// <summary>
        /// Gets the combined material type mask.
        /// </summary>
        internal ulong Mask { get; } = mask;

        /// <summary>
        /// Gets the seeded ranking prefix.
        /// </summary>
        internal ulong Prefix { get; } = prefix;

        /// <summary>
        /// Gets or sets the lower BST bound.
        /// </summary>
        internal int Min { get; set; } = min;

        /// <summary>
        /// Gets or sets the upper BST bound.
        /// </summary>
        internal int Max { get; set; } = max;

        /// <summary>
        /// Gets or sets the closest original result used as the reference for alternate assignments.
        /// </summary>
        internal int Native { get; set; }

        /// <summary>
        /// Gets or sets whether both high-strength inputs require the relaxed floor.
        /// </summary>
        internal bool HighException { get; set; }

        /// <summary>
        /// Gets or sets whether the spare low-material recipe uses a bonus result.
        /// </summary>
        internal bool BonusAccepted { get; set; }

        /// <summary>
        /// Gets whether only the first ingredient orientation is playable.
        /// </summary>
        internal bool Self => First == Second;

        /// <summary>
        /// Gets the first orientation's guaranteed minimum.
        /// </summary>
        internal int FirstFloor => HighException ? _highResultFloor : GuaranteedUpgrade ? Strong : 0;

        /// <summary>
        /// Gets the second orientation's guaranteed minimum.
        /// </summary>
        internal int SecondFloor => HighException ? _highResultFloor : GuaranteedUpgrade && !Self ? Strong : 0;

        /// <summary>
        /// Gets or sets whether the release catalogue places this pair in the guaranteed upgrade category.
        /// </summary>
        internal bool GuaranteedUpgrade { get; set; }

        /// <summary>
        /// Gets the permitted widened interval floor.
        /// </summary>
        internal int Floor => HighException ? _highResultFloor : Min - _rangeStep;

        /// <summary>
        /// Gets the permitted widened interval ceiling.
        /// </summary>
        internal int Ceiling => HighException ? Max : Max + _rangeStep;
    }
}
