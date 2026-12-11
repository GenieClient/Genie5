using Genie.Core.Connection;

namespace Genie.Core.Commanding;

/// <summary>
/// A parsed <c>#connect</c> / <c>#reconnect</c> / <c>#lichconnect</c> request,
/// forwarded from <see cref="CommandEngine"/> through <see cref="ICommandHost.Connect"/>
/// to the App layer (which owns the connection lifecycle, profiles, and dialogs).
///
/// <para>
/// <see cref="Args"/> are the tokens AFTER the verb, already <c>$variable</c>-expanded
/// by <see cref="CommandEngine.ProcessInput"/>. Genie 4 grammar
/// (<c>_refs/Genie4/Core/Command.cs</c> Connect()):
/// <list type="bullet">
///   <item><b>0 args</b> → reconnect the last session.</item>
///   <item><b>1 arg</b> → connect a saved profile looked up by name.</item>
///   <item><b>4 args</b> → explicit <c>account password character game</c>.</item>
/// </list>
/// </para>
///
/// <para>
/// <see cref="IsLich"/> is set by the <c>#lichconnect</c> verb — the same forms,
/// but routed through Lich, as in Genie 4: Genie logs in and sends the game key to
/// Lich (<see cref="Connection.ConnectionMode.LichProxy"/>) when it has the
/// credentials. A profile saved in a Lich mode keeps it; a profile without a
/// saved password, or <c>lichargs</c> for a Lich that logs in itself, attach to a
/// running headless Lich (<see cref="Connection.ConnectionMode.LichHeadless"/>)
/// (<see cref="ModeForProfile"/>).
/// The explicit form logs in with the credentials and sends the game key to Lich,
/// as Genie 4's <c>#lc</c> did (<see cref="Connection.ConnectionMode.LichProxy"/>).
/// </para>
/// </summary>
public sealed record ConnectRequest(IReadOnlyList<string> Args, bool IsLich)
{
    /// <summary>The mode a connect to a saved profile uses. <c>#lc</c> keeps a
    /// profile's own Lich mode. A direct profile with a saved password logs in
    /// through the Lich proxy, as Genie 4's <c>#lc &lt;profile&gt;</c> did, unless
    /// <c>lichargs</c> start a Lich that logs in itself (<c>--login</c>,
    /// <c>--headless</c>, …): that is the headless setup, and the Lich proxy would
    /// refuse those arguments anyway. Without a password there is nothing to log
    /// in with, so it attaches to a headless Lich.</summary>
    public static Connection.ConnectionMode ModeForProfile(
        Connection.ConnectionMode profileMode, bool isLich, bool hasPassword, string? lichArguments = null) =>
        !isLich || profileMode.GoesThroughLich() ? profileMode
        : profileMode == Connection.ConnectionMode.DirectSGE && hasPassword
          && !Connection.LichGameProxy.MakesLichLogIn(lichArguments) ? Connection.ConnectionMode.LichProxy
        : Connection.ConnectionMode.LichHeadless;

    /// <summary>The mode of the explicit <c>account password character game</c>
    /// form. <c>#lc</c> logs in and hands the key to the Lich proxy, as Genie 4's did.</summary>
    public static Connection.ConnectionMode ModeForCredentials(bool isLich) =>
        isLich ? Connection.ConnectionMode.LichProxy : Connection.ConnectionMode.DirectSGE;
}
