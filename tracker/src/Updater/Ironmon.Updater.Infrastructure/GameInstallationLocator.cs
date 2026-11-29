using System.Text.RegularExpressions;
using Ironmon.Updater.Core;
namespace Ironmon.Updater.Infrastructure;

/// <summary>
/// Locates an existing game from a tracker executable and checks its candidate identity without running it.
/// </summary>
public static partial class GameInstallationLocator
{
    internal const string GameExecutable = "InfiniteFusion2.exe";
    private const string PerformanceExecutable = "InfiniteFusion2-performance.exe";
    internal const string GameIni = "Game.ini";
    private const string TrackerExecutable = "Ironmon Tracker.exe";
    private const string GameSection = "[Game]";
    private const string TitleKey = "Title";
    private const string ExpectedTitle = "infinitefusion-hoenn";
    private const string GameSettings = "Data/Scripts/001_Settings.rb";
    private const string HoennVersionAssignment = """^[ \t]*HOENN_VERSION_NUMBER[ \t]*=[ \t]*(["'])([0-9]+\.[0-9]+\.[0-9]+)\1[ \t]*(?:#.*)?$""";
    private const int MaximumSettingsBytes = 128 * 1024;
    private const int MaximumParents = 12;
    private const int MaximumIniBytes = 65536;

    /// <summary>
    /// Gets both supported game executables for installation-specific process checks.
    /// </summary>
    public static IReadOnlyList<string> SupportedExecutables { get; } = Array.AsReadOnly(new[] { GameExecutable, PerformanceExecutable });

    /// <summary>
    /// Reads the installed Hoenn version from the game's settings for display in the tracker.
    /// </summary>
    /// <param name="root">The game directory located for the running tracker.</param>
    /// <returns>The three-part Hoenn version, or <see langword="null"/> if the settings are unavailable or the version is unrecognized.</returns>
    public static string? ReadHoennVersion(string root)
    {
        try
        {
            using var file = File.OpenRead(PlainPaths.Child(root, GameSettings));
            if (file.Length > MaximumSettingsBytes)
                return null;

            using var reader = new StreamReader(file);
            while (reader.ReadLine() is { } line)
            {
                var match = HoennVersionRegex().Match(line);
                if (match.Success && Version.TryParse(match.Groups[2].Value, out var version))
                    return version.ToString();
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return null;
    }

    /// <summary>
    /// Matches a literal Hoenn version assignment in the upstream Ruby settings.
    /// </summary>
    /// <returns>The expression that captures the quoted version.</returns>
    [GeneratedRegex(HoennVersionAssignment, RegexOptions.CultureInvariant)]
    private static partial Regex HoennVersionRegex();

    /// <summary>
    /// Finds the nearest ancestor with a valid executable header and unambiguous game INI title.
    /// </summary>
    /// <param name="trackerExecutable">The fully qualified path of the existing installed tracker executable.</param>
    /// <returns>The candidate game root; a baseline inventory must still authenticate its content.</returns>
    public static string FindFromTracker(string trackerExecutable)
    {
        var tracker = PlainPaths.Full(trackerExecutable);
        if (!File.Exists(tracker) || !Path.GetFileName(tracker).Equals(TrackerExecutable, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(UpdaterText.GameInstallationLocatorTheInstalledTrackerExecutableWasNotFound);

        var directory = Path.GetDirectoryName(tracker);
        for (var depth = 0; depth < MaximumParents && directory is not null; depth++, directory = Path.GetDirectoryName(directory))
        {
            if (!Path.Exists(Path.Combine(directory, GameIni)) && !Path.Exists(Path.Combine(directory, GameExecutable)))
                continue;

            ValidateCandidate(directory);
            return directory;
        }

        throw new DirectoryNotFoundException(UpdaterText.GameInstallationLocatorNoSupportedGameWasFoundAboveTheTracker);
    }

    /// <summary>
    /// Checks candidate identity while leaving full content recognition to the trusted inventory.
    /// </summary>
    /// <param name="root">The fully qualified candidate game directory.</param>
    public static void ValidateCandidate(string root)
    {
        var ini = PlainPaths.Child(root, GameIni);
        var executable = PlainPaths.Child(root, GameExecutable);
        if (!File.Exists(ini) || new FileInfo(ini).Length > MaximumIniBytes || !File.Exists(executable))
            throw new InvalidDataException(UpdaterText.GameInstallationLocatorTheFolderDoesNotContainTheExpectedGameExecutable);

        using var input = File.OpenRead(executable);
        if (input.ReadByte() != 'M' || input.ReadByte() != 'Z')
            throw new InvalidDataException(UpdaterText.GameInstallationLocatorTheGameExecutableHasAnUnsupportedHeader);

        var inGame = false;
        var sections = 0;
        string? title = null;
        foreach (var raw in File.ReadLines(ini))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#'))
                continue;

            if (line.StartsWith('['))
            {
                inGame = line.Equals(GameSection, StringComparison.OrdinalIgnoreCase);
                if (inGame && ++sections > 1)
                    throw new InvalidDataException(UpdaterText.GameInstallationLocatorTheGameINIHasDuplicateGameSections);

                continue;
            }

            var pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (!inGame || pair.Length != 2 || !pair[0].Equals(TitleKey, StringComparison.OrdinalIgnoreCase))
                continue;

            if (title is not null)
                throw new InvalidDataException(UpdaterText.GameInstallationLocatorTheGameINIHasDuplicateTitles);

            title = pair[1];
        }

        if (title != ExpectedTitle)
            throw new InvalidDataException(UpdaterText.GameInstallationLocatorTheGameINIDoesNotIdentifyTheSupportedInfinite);
    }
}
