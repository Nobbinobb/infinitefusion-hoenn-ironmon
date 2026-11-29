using System.Security.Cryptography;
using System.Text;

namespace Ironmon.Tracker.Connection.Obtainability;

/// <summary>
/// Generates the deterministic binary recipe map for the game's compact pool or expanded catalogue request.
/// </summary>
internal static class FusionRecipeMap
{
    private const string _inputMagic = "IRFREQ04";
    private const string _poolInputMagic = "IRFPOOL4";
    private const string _outputMagic = "IRFMAP04";
    private const int _maximumMaterialId = 1023;

    /// <summary>
    /// Generates the map from the game's exact runtime catalogue.
    /// </summary>
    /// <param name="input">The game's complete binary request.</param>
    /// <param name="fusionMappings">The tracker coordinator sharing prepared seed data with lookup.</param>
    /// <returns>The forward and canonical tables, their integrity digest and the optional reverse table.</returns>
    internal static byte[] Generate(byte[] input, PlayerFusionMappingCoordinator fusionMappings)
    {
        using BinaryReader reader = new(new MemoryStream(input, false));
        string format = Encoding.ASCII.GetString(reader.ReadBytes(8));
        if (format == _poolInputMagic)
            return GenerateFromPool(reader, input, fusionMappings);

        if (format != _inputMagic)
            throw new InvalidDataException("Unknown fusion recipe request format.");

        long seed = reader.ReadInt64();
        int count = reader.ReadInt32(), fusionCount = reader.ReadInt32();
        if (count is < 1 or > _maximumMaterialId || fusionCount < 2 || fusionCount > count * count || fusionCount % 2 != 0 || input.Length != 24 + 12 * count + 20 * fusionCount)
            throw new InvalidDataException("Invalid fusion recipe catalogue size.");

        int[] normalBst = new int[count + 1];
        ulong[] normalTypes = new ulong[count + 1];
        for (int i = 1; i <= count; i++)
        {
            normalBst[i] = reader.ReadInt32();
            normalTypes[i] = reader.ReadUInt64();
            if (normalBst[i] is < 1 or > 1530 || normalTypes[i] == 0)
                throw new InvalidDataException("Invalid normal species metrics.");
        }

        int size = count * (count + 1) + 1;
        int[] reverse = new int[size], bst = new int[size];
        ulong[] types = new ulong[size];
        for (int i = 0; i < fusionCount; i++)
        {
            int id = reader.ReadInt32(), mate = reader.ReadInt32();
            if (id <= count || id >= size || mate <= count || mate >= size || id == mate || reverse[id] != 0)
                throw new InvalidDataException("Invalid custom fusion or reverse identifier.");

            reverse[id] = mate;
            bst[id] = reader.ReadInt32();
            types[id] = reader.ReadUInt64();
            if (bst[id] is < 1 or > 1530 || types[id] == 0)
                throw new InvalidDataException("Invalid custom fusion metrics.");
        }

        for (int id = count + 1; id < size; id++)
        {
            if (reverse[id] != 0 && reverse[reverse[id]] != id)
                throw new InvalidDataException("The custom fusion reverse catalogue is not reciprocal.");
        }

        PlayerFusionRecipeAllocator allocator = new(seed, normalBst, normalTypes, reverse, bst, types, FusionMaterialCategories.ForTotals(normalBst));
        int[] forward = allocator.Allocate();
        int[] canonical = allocator.CanonicalMaterials();
        return EncodeResult(input, count, forward, canonical, null);
    }

    /// <summary>
    /// Reconstitutes the game's validated, pinned runtime pool against the packaged native catalogue.
    /// </summary>
    /// <param name="reader">Reader positioned after the compact request signature.</param>
    /// <param name="input">Original bytes identifying the exact cache entry.</param>
    /// <param name="fusionMappings">The coordinator that owns the prepared tracker lookup state.</param>
    /// <returns>The binary map with its complete reverse table.</returns>
    private static byte[] GenerateFromPool(BinaryReader reader, byte[] input, PlayerFusionMappingCoordinator fusionMappings)
    {
        long seed = reader.ReadInt64();
        int count = reader.ReadInt32(), version = reader.ReadInt32(), poolSize = reader.ReadInt32();
        if (count is < 1 or > _maximumMaterialId || input.Length != 92 + (count * count + 7) / 8)
            throw new InvalidDataException("Invalid compact fusion recipe request.");

        string statFingerprint = Encoding.ASCII.GetString(reader.ReadBytes(16));
        string poolFingerprint = Encoding.ASCII.GetString(reader.ReadBytes(16));
        reader.ReadBytes(32);
        string membership = Convert.ToBase64String(reader.ReadBytes((count * count + 7) / 8));
        PlayerFusionMappingWorker worker = fusionMappings.GetRuntimeRecipeWorker(count, version, poolSize, poolFingerprint, membership, statFingerprint);
        var (forward, canonical, reverse) = worker.ExportRecipeTable(seed);
        return EncodeResult(input, count, forward, canonical, reverse);
    }

    /// <summary>
    /// Encodes complete lookup tables with digests for both their request and result.
    /// </summary>
    /// <param name="input">Original request bytes.</param>
    /// <param name="count">Number of normal species.</param>
    /// <param name="forward">Oriented material assignments.</param>
    /// <param name="canonical">Canonical ingredients by result identifier.</param>
    /// <param name="reverse">Reverse mapping when the caller requested native pairing.</param>
    /// <returns>The complete map in the game's cache format.</returns>
    private static byte[] EncodeResult(byte[] input, int count, int[] forward, int[] canonical, IReadOnlyList<int>? reverse)
    {
        byte[] result = new byte[84 + sizeof(int) * (forward.Length + canonical.Length + (reverse?.Count ?? 0))];
        using MemoryStream payload = new(result, writable: true);
        using BinaryWriter writer = new(payload, Encoding.UTF8, true);
        writer.Write(Encoding.ASCII.GetBytes(_outputMagic));
        writer.Write(SHA256.HashData(input));
        writer.Write(count);
        writer.Write(canonical.Length);
        writer.Write(forward.Length);
        foreach (int id in forward)
            writer.Write(id);

        foreach (int pair in canonical)
            writer.Write(pair);

        if (reverse is not null)
        {
            foreach (int mate in reverse)
                writer.Write(mate);
        }

        writer.Flush();
        writer.Write(SHA256.HashData(result.AsSpan(0, (int)payload.Position)));
        writer.Flush();
        return result;
    }
}
