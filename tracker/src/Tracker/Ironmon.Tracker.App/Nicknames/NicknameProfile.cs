using System.Security.Cryptography;
using Ironmon.Tracker.Connection.Nicknames;
using Ironmon.Tracker.Protocol.Nicknames;

namespace Ironmon.Tracker.App.Nicknames;

/// <summary>
/// Holds one Windows user's private configuration for the single local naming app.
/// </summary>
internal sealed record NicknameProfile
{
    /// <summary>
    /// Gets whether the tracker should listen at startup.
    /// </summary>
    public bool Enabled { get; init; }

    /// <summary>
    /// Gets the saved listener port, or zero until a port has been chosen.
    /// </summary>
    public int Port { get; init; }

    /// <summary>
    /// Gets the per-pairing authentication key.
    /// </summary>
    public byte[] Key { get; init; } = RandomNumberGenerator.GetBytes(NicknameProtocol.KeySize);

    /// <summary>
    /// Gets the last authenticated display name, or null before pairing.
    /// </summary>
    public string? AppName { get; init; }

    /// <summary>
    /// Gets the pairing's preferences, including private sharing and replacement rules.
    /// </summary>
    public NicknameSettings Settings { get; init; } = new();
}
