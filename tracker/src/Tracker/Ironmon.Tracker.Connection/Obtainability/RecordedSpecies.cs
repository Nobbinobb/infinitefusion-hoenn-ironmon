using System.Globalization;

namespace Ironmon.Tracker.Connection.Obtainability;

/// <summary>
/// Supplies dex labels and type badges for species already recorded in a run.
/// </summary>
public static class RecordedSpecies
{
    private const string _normal = "NORMAL";
    private const string _flying = "FLYING";
    private const string _number = "#";
    private const string _defaultForm = ":0";

    /// <summary>
    /// Resolves recorded base species and body/head identities using the local species catalog.
    /// </summary>
    /// <param name="identity">The species and optional form stored in the collection.</param>
    /// <returns>The dex label and ordered type names, with no inferred types for unrecognized forms.</returns>
    public static (string Label, IReadOnlyList<string> Types) Describe(string identity)
    {
        string key = SpeciesKey(identity);
        var catalog = PlayerFusionMappingWorkerCatalog.Load();
        var species = catalog.NormalSpecies.FirstOrDefault(entry => entry.Identity == key);
        if (species is not null)
            return (_number + species.Id.ToString(CultureInfo.InvariantCulture), Types(catalog.TypeNames, species.PrimaryType, species.SecondaryType));

        if (TryFusion(key, out int bodyId, out int headId)
            && catalog.NormalSpecies.FirstOrDefault(entry => entry.Id == bodyId) is { } body
            && catalog.NormalSpecies.FirstOrDefault(entry => entry.Id == headId) is { } head)
        {
            var names = catalog.TypeNames;
            int first = names[head.PrimaryType] == _normal && head.SecondaryType >= 0 && names[head.SecondaryType] == _flying ? head.SecondaryType : head.PrimaryType;
            int second = body.SecondaryType == first ? body.PrimaryType : body.SecondaryType;
            return (key, Types(names, first, second));
        }

        return (key, []);
    }

    /// <summary>
    /// Identifies the single component changed by a confirmed native evolution.
    /// </summary>
    /// <param name="identity">The fusion currently displayed.</param>
    /// <param name="relation">The linked fusion or individual species.</param>
    /// <param name="predecessor">Whether the link leads to a previous form.</param>
    /// <returns>The changed component, or null if the link is ambiguous.</returns>
    public static EvolutionCandidateSide? NativeEvolutionSide(string identity, string relation, bool predecessor)
    {
        if (!TryFusion(SpeciesKey(identity), out int body, out int head))
            return null;

        string key = SpeciesKey(relation);
        if (TryFusion(key, out int linkedBody, out int linkedHead))
        {
            if (body == linkedBody && head != linkedHead)
                return EvolutionCandidateSide.Head;

            if (head == linkedHead && body != linkedBody)
                return EvolutionCandidateSide.Body;

            return null;
        }

        var catalog = PlayerFusionMappingWorkerCatalog.Load();
        if (catalog.NormalSpecies.FirstOrDefault(entry => entry.Identity == key) is not { } target)
            return null;

        bool Matches(int component) => catalog.EvolutionBranches.Any(branch => predecessor
            ? branch.SourceId == target.Id && branch.DestinationId == component
            : branch.SourceId == component && branch.DestinationId == target.Id);
        bool bodyMatch = Matches(body);
        return bodyMatch == Matches(head) ? null : bodyMatch ? EvolutionCandidateSide.Body : EvolutionCandidateSide.Head;
    }

    private static string SpeciesKey(string identity)
        => identity.EndsWith(_defaultForm, StringComparison.Ordinal) ? identity[..^_defaultForm.Length] : identity;

    private static bool TryFusion(string key, out int body, out int head)
    {
        body = head = 0;
        int separator = key.IndexOf('H');
        return key.StartsWith('B') && separator > 1
            && int.TryParse(key.AsSpan(1, separator - 1), NumberStyles.None, CultureInfo.InvariantCulture, out body)
            && int.TryParse(key.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out head)
            && body > 0 && head > 0;
    }

    /// <summary>
    /// Omits missing and repeated secondary types.
    /// </summary>
    /// <param name="names">The catalog's ordered type names.</param>
    /// <param name="primary">The primary type index.</param>
    /// <param name="secondary">The secondary type index, or a negative index for no second type.</param>
    /// <returns>One or two distinct type names.</returns>
    private static IReadOnlyList<string> Types(IReadOnlyList<string> names, int primary, int secondary)
        => secondary < 0 || primary == secondary ? [names[primary]] : [names[primary], names[secondary]];
}
