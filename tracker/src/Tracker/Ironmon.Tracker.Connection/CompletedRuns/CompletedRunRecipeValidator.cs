using System.Text.Json;

namespace Ironmon.Tracker.Connection.CompletedRuns;

/// <summary>
/// Validates persisted completed-run recipe contracts and nested generator manifests.
/// </summary>
internal static class CompletedRunRecipeValidator
{
    private const string _generationProfilePropertyName = "generation_profile_id";
    private const int _sha256HexLength = 64;

    /// <summary>
    /// Determines whether a JSON document has the required nested recipe contract.
    /// </summary>
    /// <param name="root">The parsed recipe root.</param>
    /// <returns><see langword="true"/> when required nested manifests are present as objects.</returns>
    internal static bool HasRequiredShape(JsonElement root)
    {
        return CompletedRunRecipePayload.HasCurrentFormat(root)
            && HasStringProperty(root, _generationProfilePropertyName)
            && HasObjectProperty(root, "configuration")
            && HasObjectProperty(root, "species_generator")
            && HasObjectProperty(root, "ability_generator");
    }

    /// <summary>
    /// Checks the interpretation of the run before any cached or reconstructed data is used.
    /// </summary>
    /// <param name="recipe">The stored or reconnected completed run.</param>
    /// <returns>Whether this tracker understands the run's recipe format and generator.</returns>
    internal static bool IsSupported(CompletedRunRecipePayload recipe)
        => recipe.SchemaVersion == CompletedRunRecipePayload.CurrentSchemaVersion && recipe.PlayerFusionGenerator?.Version == PlayerFusionGeneratorRecipePayload.MaterialRecipeVersion;

    /// <summary>
    /// Validates the required identity and generator metadata of one recipe.
    /// </summary>
    /// <param name="recipe">The recipe to validate.</param>
    internal static void Validate(CompletedRunRecipePayload recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        ArgumentOutOfRangeException.ThrowIfNotEqual(recipe.SchemaVersion, CompletedRunRecipePayload.CurrentSchemaVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipe.RunId);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipe.Result);
        if (!IsLowercaseSha256(recipe.GenerationProfileId))
            throw new ArgumentException("The generation profile ID must be a lowercase SHA-256 value.", nameof(recipe));

        ArgumentException.ThrowIfNullOrWhiteSpace(recipe.GameVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipe.IronmonVersion);
        ArgumentNullException.ThrowIfNull(recipe.Configuration);
        ArgumentOutOfRangeException.ThrowIfLessThan(recipe.Configuration.SchemaVersion, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipe.Configuration.WildPolicy);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipe.Configuration.TrainerPolicy);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipe.Configuration.UnfusionSetting);

        ArgumentNullException.ThrowIfNull(recipe.SpeciesGenerator);
        ArgumentOutOfRangeException.ThrowIfLessThan(recipe.SpeciesGenerator.Version, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipe.SpeciesGenerator.PoolFingerprint);

        ArgumentNullException.ThrowIfNull(recipe.AbilityGenerator);
        ArgumentOutOfRangeException.ThrowIfLessThan(recipe.AbilityGenerator.Version, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(recipe.AbilityGenerator.PoolSize, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipe.AbilityGenerator.PoolFingerprint);

        if (recipe.BaseStatGenerator is not null)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(recipe.BaseStatGenerator.Version, 1);
            ArgumentException.ThrowIfNullOrWhiteSpace(recipe.BaseStatGenerator.SourceFingerprint);
        }

        if (recipe.EvolutionGenerator is not null)
            ValidateEvolutionGenerator(recipe.EvolutionGenerator);

        if (recipe.MoveAccessGenerator is not null)
            ValidateMoveAccessGenerator(recipe.MoveAccessGenerator);

        ArgumentNullException.ThrowIfNull(recipe.PlayerFusionGenerator);
        ArgumentOutOfRangeException.ThrowIfNotEqual(recipe.PlayerFusionGenerator.Version, PlayerFusionGeneratorRecipePayload.MaterialRecipeVersion);
        ArgumentOutOfRangeException.ThrowIfLessThan(recipe.PlayerFusionGenerator.PoolSize, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipe.PlayerFusionGenerator.PoolFingerprint);

        if (recipe.ItemGenerator is not null)
            ValidateItemGenerator(recipe.ItemGenerator);

        if (recipe.Statistics is not null)
            ValidateStatistics(recipe.Statistics);

        if (recipe.OpeningRivalContext is { } opening)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(opening.SchemaVersion, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(opening.ChosenStarterIndex, 0);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(opening.ChosenStarterIndex, 2);
            ArgumentOutOfRangeException.ThrowIfNegative(opening.TrainerGender);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(opening.TrainerGender, 2);
            ArgumentNullException.ThrowIfNull(opening.RivalName);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(opening.RivalName.Length, 128);
            ArgumentOutOfRangeException.ThrowIfNegative(opening.SelectedDifficulty);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(opening.SelectedDifficulty, 2);
            ArgumentOutOfRangeException.ThrowIfNegative(opening.LowestDifficulty);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(opening.LowestDifficulty, 2);
            ArgumentNullException.ThrowIfNull(opening.StarterSpeciesIds);
            if (opening.LabSpeciesId is { } labSpecies)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(labSpecies);
                ArgumentOutOfRangeException.ThrowIfGreaterThan(labSpecies.Length, 64);
            }

            if (opening.WallySpeciesId is not null || opening.WallyPersonalId.HasValue)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(opening.WallySpeciesId);
                ArgumentOutOfRangeException.ThrowIfGreaterThan(opening.WallySpeciesId.Length, 64);
                ArgumentNullException.ThrowIfNull(opening.WallyPersonalId);
                ArgumentOutOfRangeException.ThrowIfNegative(opening.WallyPersonalId.Value);
                ArgumentOutOfRangeException.ThrowIfGreaterThan(opening.WallyPersonalId.Value, (long)uint.MaxValue);
            }

            ArgumentOutOfRangeException.ThrowIfNotEqual(opening.StarterSpeciesIds.Count, 3);
            foreach (string species in opening.StarterSpeciesIds)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(species);
                ArgumentOutOfRangeException.ThrowIfGreaterThan(species.Length, 64);
            }
        }
    }

    /// <summary>
    /// Determines whether a JSON object contains one named object property.
    /// </summary>
    /// <param name="root">The containing JSON object.</param>
    /// <param name="propertyName">The serialized property name.</param>
    /// <returns><see langword="true"/> when the property exists and contains an object.</returns>
    private static bool HasObjectProperty(JsonElement root, string propertyName)
        => root.TryGetProperty(propertyName, out JsonElement value) && value.ValueKind == JsonValueKind.Object;

    /// <summary>
    /// Determines whether a JSON object contains one named non-empty string property.
    /// </summary>
    /// <param name="root">The containing JSON object.</param>
    /// <param name="propertyName">The serialized property name.</param>
    /// <returns><see langword="true"/> when the property exists and contains a non-empty string.</returns>
    private static bool HasStringProperty(JsonElement root, string propertyName)
    {
        return root.TryGetProperty(propertyName, out JsonElement value)
            && value.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(value.GetString());
    }

    /// <summary>
    /// Determines whether a value is exactly one lowercase hexadecimal SHA-256 digest.
    /// </summary>
    /// <param name="value">The value to inspect.</param>
    /// <returns><see langword="true"/> when the value is a lowercase SHA-256 digest.</returns>
    private static bool IsLowercaseSha256(string? value)
    {
        return value is not null
            && value.Length == _sha256HexLength
            && value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');
    }

    /// <summary>
    /// Validates deterministic item-slot generator metadata.
    /// </summary>
    /// <param name="generator">The item generator metadata to validate.</param>
    private static void ValidateItemGenerator(ItemGeneratorRecipePayload generator)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(generator.Version, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(generator.RulesVersion, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(generator.GroundPoolSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(generator.GroundTotalWeight, 1);

        ArgumentException.ThrowIfNullOrWhiteSpace(generator.GroundPoolFingerprint);
        ArgumentOutOfRangeException.ThrowIfLessThan(generator.TmPoolSize, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(generator.TmPoolFingerprint);
        ArgumentException.ThrowIfNullOrWhiteSpace(generator.ResultBanFingerprint);
        ArgumentOutOfRangeException.ThrowIfLessThan(generator.ShopPolicyVersion, 1);
        if (generator.ResultBans.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Item result bans must have identifiers.", nameof(generator));

        if (generator.ResultBans.Distinct(StringComparer.Ordinal).Count() != generator.ResultBans.Count)
            throw new ArgumentException("Item result bans must be unique.", nameof(generator));
    }

    /// <summary>
    /// Validates one authoritative run-statistics payload.
    /// </summary>
    /// <param name="statistics">The statistics to validate.</param>
    private static void ValidateStatistics(RunStatisticsPayload statistics)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(statistics.SchemaVersion, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(statistics.AttemptNumber, 1);
        if (statistics.SaveSlot is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(statistics.SaveSlot);

        ArgumentException.ThrowIfNullOrWhiteSpace(statistics.Result);
        ArgumentOutOfRangeException.ThrowIfNegative(statistics.ActiveSeconds);
        ArgumentOutOfRangeException.ThrowIfNegative(statistics.AttemptsStarted);
        ArgumentOutOfRangeException.ThrowIfNegative(statistics.AttemptsLost);
        ArgumentOutOfRangeException.ThrowIfNegative(statistics.AttemptsWon);
        ArgumentOutOfRangeException.ThrowIfNegative(statistics.AttemptsAbandoned);
        ArgumentOutOfRangeException.ThrowIfNegative(statistics.BattlesCompleted);
        ArgumentOutOfRangeException.ThrowIfNegative(statistics.HighestPlayerLevel);
        ArgumentOutOfRangeException.ThrowIfNegative(statistics.BadgesEarned);
        ArgumentOutOfRangeException.ThrowIfNegative(statistics.TotalItemHealing);
        ArgumentOutOfRangeException.ThrowIfNegative(statistics.WastedItemHealing);
        ArgumentOutOfRangeException.ThrowIfNegative(statistics.ItemsUsed);
        ArgumentOutOfRangeException.ThrowIfNegative(statistics.TrainerSpeciesDistinct);
        ArgumentOutOfRangeException.ThrowIfNegative(statistics.TrainerDefeatedCount);
        if (statistics.TrainerDefeatedBstAverage is double average)
            ArgumentOutOfRangeException.ThrowIfNegative(average);

        if (statistics.TrainerDefeatedBstMinimum is int minimum)
            ArgumentOutOfRangeException.ThrowIfNegative(minimum);

        if (statistics.TrainerDefeatedBstMaximum is int maximum)
            ArgumentOutOfRangeException.ThrowIfNegative(maximum);

        foreach (IReadOnlyDictionary<string, int> counts in statistics.ItemsBySource.Values)
        {
            foreach (int count in counts.Values)
                ArgumentOutOfRangeException.ThrowIfNegative(count);
        }

        foreach (int count in statistics.TrainerSpeciesCounts.Values)
            ArgumentOutOfRangeException.ThrowIfNegative(count);

        foreach (KeyValuePair<string, string> species in statistics.TrainerSpeciesNames)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(species.Key);
            ArgumentException.ThrowIfNullOrWhiteSpace(species.Value);
        }
    }

    /// <summary>
    /// Validates one complete evolution-generator manifest.
    /// </summary>
    /// <param name="generator">The manifest to validate.</param>
    private static void ValidateEvolutionGenerator(EvolutionGeneratorRecipePayload generator)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(generator.Version, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(generator.RulesVersion, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(generator.SourceFingerprint);
        ArgumentException.ThrowIfNullOrWhiteSpace(generator.TaxonomyFingerprint);
        ArgumentException.ThrowIfNullOrWhiteSpace(generator.MethodFingerprint);
        ArgumentException.ThrowIfNullOrWhiteSpace(generator.TargetFingerprint);
        ArgumentNullException.ThrowIfNull(generator.BaseStatGenerator);
        ArgumentOutOfRangeException.ThrowIfLessThan(generator.BaseStatGenerator.Version, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(generator.BaseStatGenerator.SourceFingerprint);
        ArgumentNullException.ThrowIfNull(generator.Fusion);
        ArgumentOutOfRangeException.ThrowIfLessThan(generator.Fusion.Version, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(generator.Fusion.RulesVersion, 1);
        ArgumentNullException.ThrowIfNull(generator.Fusion.TargetPool);
        ArgumentOutOfRangeException.ThrowIfLessThan(generator.Fusion.TargetPool.Version, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(generator.Fusion.TargetPool.Size, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(generator.Fusion.TargetPool.Fingerprint);
    }

    /// <summary>
    /// Validates one complete move-access-generator manifest.
    /// </summary>
    /// <param name="generator">The manifest to validate.</param>
    private static void ValidateMoveAccessGenerator(MoveAccessGeneratorRecipePayload generator)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(generator.Version, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(generator.PoolFingerprint);
        ArgumentException.ThrowIfNullOrWhiteSpace(generator.ContextualRestrictionFingerprint);
        ArgumentException.ThrowIfNullOrWhiteSpace(generator.LevelUpSourceFingerprint);
        ArgumentException.ThrowIfNullOrWhiteSpace(generator.EggSourceFingerprint);
        ValidateMachineSource(generator.Tm);
        ValidateMachineSource(generator.Tr);
        ValidateTutorSource(generator.Tutor);
        ValidateTutorSource(generator.FusionTutor);
    }

    /// <summary>
    /// Validates one machine source manifest.
    /// </summary>
    /// <param name="source">The manifest to validate.</param>
    private static void ValidateMachineSource(MachineSourceRecipePayload source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(source.RosterFingerprint);
        ArgumentException.ThrowIfNullOrWhiteSpace(source.SourceFingerprint);
    }

    /// <summary>
    /// Validates one tutor source manifest.
    /// </summary>
    /// <param name="source">The manifest to validate.</param>
    private static void ValidateTutorSource(TutorSourceRecipePayload source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(source.CatalogFingerprint);
        ArgumentException.ThrowIfNullOrWhiteSpace(source.SourceFingerprint);
    }
}
