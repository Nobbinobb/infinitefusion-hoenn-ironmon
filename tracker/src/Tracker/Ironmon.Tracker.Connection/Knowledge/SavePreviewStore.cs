using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ironmon.Tracker.Connection.Knowledge;

/// <summary>
/// Remembers display data for playable manual saves, without menu tokens or pending commands.
/// </summary>
public sealed class SavePreviewStore
{
    private const int MaximumBytes = 256 * 1024;
    private const string DirectoryName = "save-previews";
    private const string Extension = ".json";
    private readonly Lock _gate = new();
    private readonly string? _directory;
    private string? _installation;
    private IReadOnlyList<GameSaveSlotPayload> _slots = [];
    private string? _persisted;

    /// <summary>
    /// Creates a preview cache for this tracker user.
    /// </summary>
    /// <param name="options">The tracker data directory, or null to disable disk access.</param>
    internal SavePreviewStore(TrackerKnowledgeOptions? options)
    {
        if (options is not null)
            _directory = Path.Combine(options.RootDirectory, DirectoryName);
    }

    /// <summary>
    /// Resolves the installation path used by the launcher and the game handshake.
    /// </summary>
    /// <param name="root">A local installation directory.</param>
    /// <returns>A case-independent installation key, or null for an unavailable root.</returns>
    public static string? InstallationKey(string? root)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
                return null;

            string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)).ToUpperInvariant();
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
        }
        catch (Exception error) when (error is IOException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Gets the most recently observed previews for one installation.
    /// </summary>
    /// <param name="root">The selected game directory.</param>
    /// <returns>A snapshot in file order, empty on cache miss or read failure.</returns>
    public IReadOnlyList<GameSaveSlotPayload> Read(string? root)
    {
        if (InstallationKey(root) is not { } key)
            return [];

        lock (_gate)
        {
            if (_installation != key)
                Load(key);

            return _slots;
        }
    }

    /// <summary>
    /// Refreshes the full list only from a ready, versioned game menu.
    /// </summary>
    /// <param name="root">The connected installation.</param>
    /// <param name="menu">The newly received game snapshot.</param>
    internal void Replace(string root, GameManagementPayload menu)
    {
        if (menu.ProtocolVersion != RunManagementProtocol.Version || string.IsNullOrWhiteSpace(menu.MenuId)
            || menu.State is not (RunManagementProtocol.TitleScreenState or RunManagementProtocol.MainMenuState)
            || InstallationKey(root) is not { } key)
        {
            return;
        }

        lock (_gate)
            Save(key, [.. menu.Slots.Where(IsPlayable)]);
    }

    /// <summary>
    /// Replaces one preview after a successful manual save, retaining the other files.
    /// </summary>
    /// <param name="root">The connected installation.</param>
    /// <param name="slot">The committed file reported by the game.</param>
    internal void Update(string root, GameSaveSlotPayload slot)
    {
        if (!IsPlayable(slot) || InstallationKey(root) is not { } key)
            return;

        lock (_gate)
        {
            if (_installation != key)
                Load(key);

            Save(key, [.. _slots.Where(previous => previous.Slot != slot.Slot).Append(slot).OrderBy(item => item.Slot, StringComparer.Ordinal)]);
        }
    }

    /// <summary>
    /// Checks the eligibility and required display fields of a preview.
    /// </summary>
    /// <param name="slot">A save received from disk or the game.</param>
    /// <returns>True when the save can be offered for later verification.</returns>
    public static bool IsPlayable(GameSaveSlotPayload? slot)
    {
        return slot is { Manual: true, Occupied: true, Ironmon: true, Loadable: true, LeadTypes: not null }
            && !string.IsNullOrWhiteSpace(slot.Slot) && !string.IsNullOrWhiteSpace(slot.Revision)
            && slot.LeadTypes.All(type => !string.IsNullOrWhiteSpace(type));
    }

    /// <summary>
    /// Reads a bounded preview file while holding the cache lock.
    /// </summary>
    /// <param name="key">The normalized installation key.</param>
    private void Load(string key)
    {
        _installation = key;
        _slots = [];
        _persisted = null;
        if (_directory is null)
            return;

        try
        {
            using FileStream stream = File.OpenRead(Path.Combine(_directory, key + Extension));
            if (stream.Length > MaximumBytes)
                return;

            byte[] data = new byte[stream.Length];
            stream.ReadExactly(data);
            GameSaveSlotPayload[]? slots = JsonSerializer.Deserialize<GameSaveSlotPayload[]>(data);
            if (slots is null || !slots.All(IsPlayable) || slots.DistinctBy(slot => slot.Slot).Count() != slots.Length)
                return;

            _slots = slots;
            _persisted = Encoding.UTF8.GetString(data);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // A missing or unreadable cache leaves the live game responsible for first discovery.
        }
    }

    /// <summary>
    /// Publishes an immutable snapshot and atomically replaces a changed preview file.
    /// </summary>
    /// <param name="key">The normalized installation key.</param>
    /// <param name="slots">The playable manual saves for that installation.</param>
    private void Save(string key, IReadOnlyList<GameSaveSlotPayload> slots)
    {
        if (_installation != key)
            _persisted = null;

        _installation = key;
        _slots = slots;
        if (_directory is null)
            return;

        try
        {
            string data = JsonSerializer.Serialize(slots);
            if (data == _persisted || Encoding.UTF8.GetByteCount(data) > MaximumBytes)
                return;

            TrackerAtomicFileWriter.WriteAllText(Path.Combine(_directory, key + Extension), data);
            _persisted = data;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // Preview persistence must never interrupt a game connection.
        }
    }
}
