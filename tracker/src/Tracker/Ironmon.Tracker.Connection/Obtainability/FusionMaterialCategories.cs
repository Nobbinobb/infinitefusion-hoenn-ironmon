using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;

namespace Ironmon.Tracker.Connection.Obtainability;

/// <summary>
/// Reads the shipped material groups for the run's ordered roster of normal Pokémon BSTs.
/// </summary>
internal static class FusionMaterialCategories
{
    private const string _resourcePrefix = "Ironmon.Tracker.Connection.Resources.FusionMaterialCategories.";
    private const string _extension = ".json";
    private const string _schema = "schema_version";
    private const string _speciesCount = "normal_species_count";
    private const string _rows = "pair_rows";
    private static readonly ConcurrentDictionary<string, Lazy<int[][]>> _tables = new(StringComparer.Ordinal);

    /// <summary>
    /// Looks up the preassigned category lists. Normal stat redistribution preserves every material's total.
    /// </summary>
    /// <param name="normalBst">Normal BSTs indexed by species ID, with a reserved zero entry.</param>
    /// <returns>The shared, read-only-by-convention category rows for this roster.</returns>
    internal static int[][] ForTotals(int[] normalBst)
    {
        int count = normalBst.Length - 1;
        byte[] bytes = new byte[checked(count * sizeof(ushort))];
        for (int i = 0; i < count; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * sizeof(ushort)), checked((ushort)normalBst[i + 1]));

        string fingerprint = Convert.ToHexStringLower(SHA256.HashData(bytes));
        return _tables.GetOrAdd(fingerprint, key => new Lazy<int[][]>(() => Read(key, count))).Value;
    }

    /// <summary>
    /// Loads and checks that the packaged lists partition the triangular material table exactly once.
    /// </summary>
    /// <param name="fingerprint">SHA-256 of the normal species totals in ascending ID order.</param>
    /// <param name="count">Number of normal species in the pinned roster.</param>
    /// <returns>The seven lists in increasing BST-gap order.</returns>
    private static int[][] Read(string fingerprint, int count)
    {
        using Stream stream = typeof(FusionMaterialCategories).Assembly.GetManifestResourceStream(_resourcePrefix + fingerprint + _extension)
            ?? throw new InvalidDataException($"No packaged fusion material categories match the {count}-species BST roster ({fingerprint}).");

        using JsonDocument document = JsonDocument.Parse(stream);
        JsonElement root = document.RootElement;
        if (root.GetProperty(_schema).GetInt32() != 2 || root.GetProperty(_speciesCount).GetInt32() != count)
            throw new InvalidDataException("The fusion material category catalogue has an incompatible format or roster.");

        int[][] categories = [.. root.GetProperty(_rows).EnumerateArray().Select(group => group.EnumerateArray().Select(row => row.GetInt32()).ToArray())];
        bool[] seen = new bool[checked(count * (count + 1) / 2)];
        if (categories.Length != 7 || categories.Sum(group => group.Length) != seen.Length)
            throw new InvalidDataException("The fusion material categories do not cover the complete roster.");

        foreach (int[] group in categories)
        {
            foreach (int index in group)
            {
                if ((uint)index >= (uint)seen.Length || seen[index])
                    throw new InvalidDataException("A packaged fusion material row is duplicated or outside the roster.");

                seen[index] = true;
            }
        }
        return categories;
    }
}
