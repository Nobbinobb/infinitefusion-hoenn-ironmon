namespace Ironmon.Tracker.Protocol.Nicknames;

/// <summary>
/// Describes the outcome of an app's attempt to connect to the tracker.
/// </summary>
public enum NicknameHandshakeResult
{
    /// <summary>
    /// The app has an authenticated connection.
    /// </summary>
    Accepted = 0,

    /// <summary>
    /// The app must use the current setup code.
    /// </summary>
    InvalidKey = 1,

    /// <summary>
    /// The tracker and app use incompatible protocol versions.
    /// </summary>
    UnsupportedVersion = 2,

    /// <summary>
    /// Another authenticated app is connected.
    /// </summary>
    Busy = 3,

    /// <summary>
    /// A peer sent an invalid handshake message.
    /// </summary>
    InvalidGreeting = 4
}
