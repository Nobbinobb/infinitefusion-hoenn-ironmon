namespace Ironmon.Tracker.App.Components.Lookup;

/// <summary>
/// Resolves one bounded proof response for search results, fusion materials and graph nodes.
/// </summary>
internal sealed class ObtainabilityBatch
{
    private readonly Dictionary<string, (PokemonObtainabilityStatus Status, bool PartnerOnly)> _bySpecies = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Indexes only the requested species and applies route restrictions only to positive proofs.
    /// </summary>
    /// <param name="requested">The species identifiers sent to the game.</param>
    /// <param name="response">The proof snapshot returned for those identifiers.</param>
    /// <param name="complete">Whether absent species are known to be unobtainable.</param>
    public ObtainabilityBatch(IReadOnlyList<string> requested, PokemonObtainabilityResponsePayload response, bool complete)
    {
        PokemonObtainabilityStatus pending = complete ? PokemonObtainabilityStatus.Unobtainable : PokemonObtainabilityStatus.Calculating;
        foreach (string id in requested)
            _bySpecies[Key(id)] = (pending, false);

        foreach (string id in response.ObtainableSpeciesIds)
        {
            string key = Key(id);
            if (_bySpecies.ContainsKey(key))
                _bySpecies[key] = (PokemonObtainabilityStatus.Obtainable, false);
        }

        Classify(response.PartnerOnlySpeciesIds, PokemonObtainabilityStatus.Obtainable, true);
        Classify(response.UnfusionOnlySpeciesIds, PokemonObtainabilityStatus.UnfusionOnly);
        Classify(response.ReversalOnlySpeciesIds, PokemonObtainabilityStatus.ReversalOnly);
        Classify(response.FusionOnlySpeciesIds, PokemonObtainabilityStatus.FusionOnly);
        Classify(response.TransformationRequiredSpeciesIds, PokemonObtainabilityStatus.TransformationRequired);
    }

    /// <summary>
    /// Gets the proof status and partner restriction for a requested graph node.
    /// </summary>
    /// <param name="speciesId">The requested species, optionally including its form.</param>
    /// <returns>The bounded status and partner restriction.</returns>
    public (PokemonObtainabilityStatus Status, bool PartnerOnly) this[string speciesId] => _bySpecies[Key(speciesId)];

    /// <summary>
    /// Applies a route classification without replacing a partner-only proof.
    /// </summary>
    /// <param name="ids">A subset of the obtainable species.</param>
    /// <param name="status">The more specific positive proof classification.</param>
    /// <param name="partnerOnly">Whether this subset requires partner acquisition.</param>
    private void Classify(IReadOnlyList<string> ids, PokemonObtainabilityStatus status, bool partnerOnly = false)
    {
        foreach (string id in ids)
        {
            string key = Key(id);
            if (_bySpecies.TryGetValue(key, out var proof) && proof is (PokemonObtainabilityStatus.Obtainable, false))
                _bySpecies[key] = (status, partnerOnly);
        }
    }

    /// <summary>
    /// Resolves species-level proofs, which the game reports using the default form.
    /// </summary>
    /// <param name="speciesId">A species identifier with an optional form suffix.</param>
    /// <returns>The species portion of the identifier.</returns>
    private static string Key(string speciesId)
    {
        int separator = speciesId.IndexOf(':');
        return separator >= 0 ? speciesId[..separator] : speciesId;
    }

    /// <summary>
    /// Refreshes a visible search result without disclosing statuses omitted by the game.
    /// </summary>
    /// <param name="match">The current search result.</param>
    /// <returns>The original or refreshed search result.</returns>
    public PokemonSearchMatch Refresh(PokemonSearchMatch match)
    {
        if (match.ObtainabilityStatus is null || !_bySpecies.TryGetValue(Key(match.SpeciesId), out var proof))
            return match;

        return new PokemonSearchMatch
        {
            SpeciesId = match.SpeciesId,
            SpeciesName = match.SpeciesName,
            Types = match.Types,
            Fusion = match.Fusion,
            PartnerOnly = proof.PartnerOnly,
            ObtainabilityStatus = proof.Status
        };
    }

    /// <summary>
    /// Refreshes a visible fusion operand without disclosing statuses omitted by the game.
    /// </summary>
    /// <param name="relation">The current fusion operand.</param>
    /// <returns>The original or refreshed relation.</returns>
    public PokemonRelationSnapshot Refresh(PokemonRelationSnapshot relation)
    {
        if (relation.ObtainabilityStatus is null || !_bySpecies.TryGetValue(Key(relation.SpeciesId), out var proof))
            return relation;

        return new PokemonRelationSnapshot
        {
            SpeciesId = relation.SpeciesId,
            SpeciesName = relation.SpeciesName,
            SpritePath = relation.SpritePath,
            Label = relation.Label,
            PartnerOnly = proof.PartnerOnly,
            ObtainabilityStatus = proof.Status
        };
    }
}
