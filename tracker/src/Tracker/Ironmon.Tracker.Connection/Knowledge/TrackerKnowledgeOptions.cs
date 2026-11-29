namespace Ironmon.Tracker.Connection.Knowledge;

/// <summary>
/// Configures tracker-owned run knowledge persistence.
/// </summary>
public sealed class TrackerKnowledgeOptions
{
    /// <summary>
    /// Initializes tracker knowledge persistence options.
    /// </summary>
    /// <param name="rootDirectory">The directory containing tracker-owned data.</param>
    /// <exception cref="ArgumentException">Thrown when the directory is empty.</exception>
    public TrackerKnowledgeOptions(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        RootDirectory = rootDirectory;
        string currentRuns = Path.Combine(rootDirectory, TrackerStorageNames.RunsDirectory);
        if (Directory.Exists(currentRuns))
            return;

        string legacyRuns = Path.Combine(rootDirectory, TrackerStorageNames.LegacyRunsDirectory);
        if (Directory.Exists(legacyRuns))
            Directory.Delete(legacyRuns, recursive: true);

        Directory.CreateDirectory(currentRuns);
    }

    /// <summary>
    /// Gets the directory containing tracker-owned data.
    /// </summary>
    public string RootDirectory { get; }
}
