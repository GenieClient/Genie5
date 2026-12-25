namespace Genie.Core.Connection;

/// <summary>
/// A send with no live link: never connected, between reconnect attempts, or
/// after the connection was torn down. It is the one send failure that is by
/// design. A script may run offline, and its game-bound lines are dropped
/// until a connection exists, so callers that fire and forget swallow this
/// and report every other failure (public #585).
/// </summary>
public sealed class NotConnectedException : InvalidOperationException
{
    public NotConnectedException() : base("Not connected.") { }
}
