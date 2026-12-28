namespace Genie.Core.Connection;

/// <summary>
/// A <b>non-transient</b> SGE login failure — bad account/password, a server
/// <c>PROBLEM</c> response (billing, already-logged-in, character-in-game,
/// unavailable). Distinct from network/timeout errors: retrying won't help, so
/// <see cref="GameConnection"/> surfaces the reason and stops immediately
/// instead of burning its reconnect budget on a futile loop.
///
/// <para>
/// The exception is <see cref="Retryable"/>: a login reply that could not be
/// read. Over TLS a reply counts as complete after a short read-idle, so a
/// late second record leaves it cut short. The server refused nothing, and
/// the same login can succeed on the next try or over plaintext (public #585).
/// </para>
///
/// <para>
/// The message is already user-facing (e.g. "SGE login refused: Character is
/// currently in game.") — it flows straight to the connection's Error event and
/// the <c>#connect</c> handler's echo.
/// </para>
/// </summary>
public sealed class SgeAuthException : Exception
{
    public SgeAuthException(string message, bool retryable = false) : base(message)
        => Retryable = retryable;

    /// <summary>True when the reply was unreadable, not a refusal: the TLS
    /// login falls back to plaintext and the connect loop tries again.</summary>
    public bool Retryable { get; }
}
