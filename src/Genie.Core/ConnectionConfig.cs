namespace Genie.Core.Connection;

/// <summary>
/// SGE game client protocol requested during character select.
/// </summary>
public enum GameClientMode
{
    /// <summary>StormFront XML stream (default). Full structured data for parsing.</summary>
    StormFront,

    /// <summary>
    /// Wizard / plain-text mode. No XML tags — server sends human-readable text only.
    /// Used for ground-truth comparison: connect a second character in this mode alongside
    /// an XML-mode character to validate parser output against the real display text.
    /// </summary>
    Wizard
}

/// <summary>
/// How Genie.Core reaches the game server.
/// </summary>
public enum ConnectionMode
{
    // The numbers are stored in saved profiles: never renumber. Names follow
    // Lich 5's own terms. Before the rename, LichHeadless was called LichProxy
    // and LichProxy was called LichRelay.

    /// <summary>
    /// Normal: authenticate via SGE HTTPS, then open TCP to the returned host:port.
    /// </summary>
    DirectSGE = 0,

    /// <summary>
    /// Headless Lich ("Headless Lich (detachable client)" in the Connect
    /// dialog): skip SGE auth entirely and attach to a Lich started with
    /// <c>--login CHARACTER --headless PORT</c>. Lich runs "without a frontend"
    /// and exposes a detachable client on that port, which Genie connects to.
    /// Lich handles authentication and stream augmentation.
    /// </summary>
    LichHeadless = 1,

    /// <summary>
    /// Development / testing: connect to a local mock server replaying recorded XML.
    /// </summary>
    DevReplay = 2,

    /// <summary>
    /// The Lich proxy ("Lich proxy (Genie 4 style)" in the Connect dialog),
    /// Genie 4's <c>#lc</c>: Genie logs in through SGE with the account and
    /// password, as in <see cref="DirectSGE"/>, then sends the game key to a
    /// Lich started with <c>--genie --dragonrealms</c> and no <c>--login</c>,
    /// instead of to the game. That Lich "pretends to be" the game host on the
    /// game port of its instance (<see cref="LichGameProxy.ListenPort"/>) and
    /// opens the game connection itself, so it needs no saved login of its own.
    /// </summary>
    LichProxy = 3,
}

/// <summary>Grouping of <see cref="ConnectionMode"/> values by what they do.</summary>
public static class ConnectionModeExtensions
{
    /// <summary>True when Genie itself logs in through SGE with an account and
    /// password: <see cref="ConnectionMode.DirectSGE"/> and
    /// <see cref="ConnectionMode.LichProxy"/>.</summary>
    public static bool LogsInWithSge(this ConnectionMode mode) =>
        mode is ConnectionMode.DirectSGE or ConnectionMode.LichProxy;

    /// <summary>True when the game stream comes through a Lich:
    /// <see cref="ConnectionMode.LichHeadless"/> and <see cref="ConnectionMode.LichProxy"/>.</summary>
    public static bool GoesThroughLich(this ConnectionMode mode) =>
        mode is ConnectionMode.LichHeadless or ConnectionMode.LichProxy;
}

/// <summary>
/// All runtime-configurable parameters for a game connection.
/// </summary>
public sealed record ConnectionConfig
{
    // ── SGE (direct) ────────────────────────────────────────────────────────
    public string SgeHost        { get; init; } = "eaccess.play.net";
    public int    SgePort        { get; init; } = 7900;

    /// <summary>
    /// When true (default), authenticate over TLS to <see cref="SgeTlsPort"/>
    /// (7910) instead of plaintext <see cref="SgePort"/> (7900). The SGE
    /// handshake is byte-for-byte identical either way — only the transport
    /// differs. TLS is preferred (on 7900 the account password is only
    /// XOR-obfuscated with a key the server sends in the clear), so this defaults
    /// ON — and it's now SAFE to default on because <c>SgeAuthClient</c>
    /// automatically falls back to plaintext 7900 if the 7910 handshake fails or
    /// stalls (7910 is intermittently flaky even though the pinned cert is
    /// current). Set false to force plaintext and skip the TLS attempt entirely.
    /// </summary>
    public bool   UseTls         { get; init; } = true;

    /// <summary>
    /// TLS SGE port. Live-verified (2026-05-31) speaking the SGE protocol over
    /// TLS 1.2 (AES-128). Lich 5 also authenticates here by default.
    /// </summary>
    public int    SgeTlsPort     { get; init; } = 7910;

    /// <summary>
    /// The SGE port actually dialled given <see cref="UseTls"/>:
    /// 7910 for TLS, 7900 for plaintext.
    /// </summary>
    public int    ResolvedSgePort => UseTls ? SgeTlsPort : SgePort;

    public string AccountName    { get; init; } = string.Empty;
    public string AccountPassword{ get; init; } = string.Empty;
    /// <summary>
    /// The character name to select after login (DR supports multiple characters per account).
    /// </summary>
    public string CharacterName  { get; init; } = string.Empty;
    /// <summary>
    /// Game code sent to SGE — "DR" for DragonRealms Prime, "DRF" for Fallen, etc.
    /// </summary>
    public string GameCode       { get; init; } = "DR";

    // ── Headless Lich ───────────────────────────────────────────────────────
    public string LichHeadlessHost  { get; init; } = "127.0.0.1";
    public int    LichHeadlessPort  { get; init; } = 8000;

    // ── Lich proxy (Genie 4's lichserver / lichport) ────────────────────────
    /// <summary>
    /// <see cref="ConnectionMode.LichProxy"/> only: where Lich listens for the
    /// game key. Empty (the default) means not chosen for this connect, and
    /// <see cref="GenieCore.WithLichSettings"/> fills it from Genie 4's
    /// <c>#config lichserver</c>. Any other value, <c>127.0.0.1</c> included,
    /// was chosen (for example by <c>--host</c>) and is kept.
    /// </summary>
    public string LichServerHost  { get; init; } = string.Empty;

    /// <summary>The <c>lichserver</c> default: Lich binds 127.0.0.1.</summary>
    public const string DefaultLichServerHost = "127.0.0.1";

    /// <summary>The host a <see cref="ConnectionMode.LichProxy"/> connect dials:
    /// <see cref="LichServerHost"/>, or <see cref="DefaultLichServerHost"/> when it
    /// is empty.</summary>
    public string ResolvedLichServerHost =>
        string.IsNullOrWhiteSpace(LichServerHost) ? DefaultLichServerHost : LichServerHost.Trim();

    /// <summary>
    /// <see cref="ConnectionMode.LichProxy"/> only: the port Lich listens on.
    /// 0 (the default) takes the game port of <see cref="GameCode"/> from
    /// <see cref="LichGameProxy.ListenPort"/>, which is where Lich listens when it is
    /// started with the matching instance flags. Genie 4's <c>lichport</c>; filled
    /// from <c>#config lichport</c> by <see cref="GenieCore.WithLichSettings"/>.
    /// </summary>
    public int    LichServerPort  { get; init; } = 0;

    /// <summary>The port a <see cref="ConnectionMode.LichProxy"/> connect dials.</summary>
    public int    ResolvedLichServerPort => LichServerPort > 0 ? LichServerPort : LichGameProxy.ListenPort(GameCode);

    // ── Dev replay ──────────────────────────────────────────────────────────
    public string ReplayFilePath { get; init; } = string.Empty;
    /// <summary>
    /// Playback speed multiplier. 1.0 = real-time, 0 = as fast as possible.
    /// </summary>
    public double ReplaySpeed    { get; init; } = 1.0;

    // ── Shared ──────────────────────────────────────────────────────────────
    public ConnectionMode   Mode       { get; init; } = ConnectionMode.DirectSGE;
    /// <summary>
    /// Protocol flavour sent to SGE during character select.
    /// Use <see cref="GameClientMode.Wizard"/> for a second "ground-truth" session
    /// when running DUAL mode to validate parser output against plain text.
    /// </summary>
    public GameClientMode   ClientMode { get; init; } = GameClientMode.StormFront;
    public int    ReadTimeoutMs  { get; init; } = 30_000;
    public int    ReconnectDelayMs { get; init; } = 5_000;
    public int    MaxReconnectAttempts { get; init; } = 10;

    /// <summary>
    /// Application-level dead-link backstop. When &gt; 0, a watchdog declares the
    /// connection dead if no byte arrives from the server for this many
    /// milliseconds. The record default is 0 (unset) so explicit callers keep
    /// full control, but <c>GenieCore.BuildConnection</c> fills an unset value
    /// from <c>#config activitytimeout</c> (default 300s) — this is NOT rare in
    /// the field: DR ends sessions without closing the TCP socket, and the peer
    /// keeps ACKing keepalive probes while the game stream is dead, so TCP
    /// keepalive alone never notices. A healthy DR link is never silent for more
    /// than ~30s (prompt/vitals heartbeats), so minutes of silence means dead.
    /// </summary>
    public int    ServerActivityTimeoutMs { get; init; } = 0;

    /// <summary>
    /// Overall deadline for a single connect+auth attempt. Async socket
    /// connect/read have no inherent timeout, so without this a server that
    /// accepts the TCP connection but never answers (rate-limit after repeated
    /// bad-password attempts, a VPN/firewall blackhole, or an SGE outage) hangs
    /// the connect forever with no event and no user feedback. On expiry the
    /// attempt fails with a clear "connection timed out" message.
    /// </summary>
    public int    ConnectTimeoutMs { get; init; } = 20_000;

    /// <summary>
    /// Front-end identifier sent in the post-auth FE handshake (e.g.
    /// <c>FE:GENIE /VERSION:... /XML</c>). DR appears to gate some click
    /// markup on this — clients identifying as <c>STORM</c> (the
    /// Wrayth/StormFront name) may get richer <c>&lt;d cmd&gt;</c> tags
    /// than clients identifying as <c>GENIE</c>. Defaults to <c>GENIE</c>
    /// to match Genie 4 behavior; flip to <c>STORM</c> to experiment.
    /// </summary>
    public string FrontEndId    { get; init; } = "GENIE";

    /// <summary>
    /// Optional per-profile data root. When non-empty, <see cref="GenieCore"/>
    /// points all of its data folders (Config, Scripts, Maps, Plugins, Logs,
    /// Profiles) under this path instead of the default per-user / portable
    /// location. Carries <c>ConnectionProfile.DataDirectory</c> into the core.
    /// Empty = default root.
    /// </summary>
    public string DataDirectoryOverride { get; init; } = string.Empty;
}
