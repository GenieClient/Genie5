using System.Diagnostics;
using System.Net.Sockets;
using System.Reactive.Subjects;
using System.Text;
using Genie.Core.Events;
using Microsoft.Extensions.Logging;

namespace Genie.Core.Connection;

/// <summary>
/// Manages the live TCP connection to DragonRealms (directly, through Lich, or a dev replay).
///
/// Responsibilities:
///   - Perform SGE auth (DirectSGE mode) or connect straight to the headless Lich / replay
///   - Read the raw XML byte stream, accumulate into lines/tags
///   - Publish every raw XML chunk to <see cref="RawXmlStream"/> for the parser
///     (and, via GenieCore's persistent relay, any optional consumer — e.g. the
///     Genie.Ai assembly's analyzer, public #609)
///   - Handle reconnection on drop
///   - Send commands back to the game server
///
/// The connection class intentionally knows nothing about game semantics — it only
/// moves bytes.  All interpretation happens downstream in DrXmlParser / GameState.
/// </summary>
public sealed class GameConnection : IAsyncDisposable
{
    private readonly ConnectionConfig       _cfg;
    private readonly SgeAuthClient          _sge;
    private readonly ILogger<GameConnection> _log;

    // ── Observable streams (hot, multicast) ─────────────────────────────────

    /// <summary>
    /// Raw XML text chunks exactly as received from the game server.
    /// Subscribers: DrXmlParser (game state), AiContextBuffer (AI), Logger.
    /// </summary>
    private readonly Subject<string> _rawXmlSubject  = new();
    public IObservable<string> RawXmlStream => _rawXmlSubject;

    /// <summary>
    /// Every command actually written to the socket, in wire order, published
    /// after the flush succeeds. This is the outbound twin of
    /// <see cref="RawXmlStream"/>: without it a capture records only the
    /// server's reaction, so a command the client sent on its own — an
    /// injuries poll, an extension refresh, a `;`-split segment — is invisible
    /// and its rejection ("Please rephrase that command.") unattributable.
    /// Subscribers: AnalystCapture.
    /// </summary>
    private readonly Subject<string> _sentSubject = new();
    public IObservable<string> SentCommandStream => _sentSubject;

    /// <summary>
    /// Fires once after every network read whose chunks have all been
    /// published on <see cref="RawXmlStream"/> (same FIFO, so it always follows
    /// them). Genie 4's <c>Connection.DataRecieveEnd</c>: scripts whose
    /// waitfor/matchwait matched a line of that read resume here, after the
    /// rest of the read has been processed (public #433).
    /// </summary>
    private readonly Subject<bool> _readEndSubject = new();
    public IObservable<bool> ReadEndStream => _readEndSubject;

    /// <summary>
    /// Connection lifecycle events (Connected, Disconnected, Reconnecting, Error).
    /// </summary>
    private readonly Subject<ConnectionEvent> _stateSubject = new();
    public IObservable<ConnectionEvent> StateStream => _stateSubject;

    /// <summary>Transport the most recent SGE login used — "TLS" or "plaintext",
    /// or null for non-SGE modes (Lich/DevReplay). Carried in the Connected event
    /// so the UI can show a security indicator.</summary>
    private string? _authTransport;

    private Action<string>? _diag;
    /// <summary>Human-readable, timed connect-progress sink surfaced to the game
    /// window. Forwarded to the SGE client so its per-step timings show too.</summary>
    public Action<string>? Diag
    {
        get => _diag;
        set { _diag = value; _sge.Diag = value; }
    }

    /// <summary>Gates the granular per-step SGE marks (off by default; the
    /// high-level connect status lines always emit). Forwarded to the SGE
    /// client. Driven by <c>#config conndebug</c>.</summary>
    public bool VerboseDiag
    {
        get => _sge.VerboseDiag;
        set => _sge.VerboseDiag = value;
    }

    // ── Internal state ───────────────────────────────────────────────────────
    private TcpClient?    _tcp;
    private NetworkStream? _networkStream;
    private StreamWriter?  _writer;
    // Serializes outbound writes. The .cmd engine sends on the UI thread, but
    // .js scripts run on their own threads and can call SendCommandAsync
    // concurrently — with each other and with .cmd sends. StreamWriter is not
    // thread-safe for concurrent writes, so gate every write+flush.
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private CancellationTokenSource _cts = new();
    private Task?          _readLoop;
    private Task?          _watchdogLoop;

    /// <summary>Monotonic timestamp (<see cref="Environment.TickCount64"/>) of the
    /// last byte received from the server. Stamped on connect and on every read,
    /// read by the server-activity watchdog. <see cref="Volatile"/>-accessed
    /// because the read loop writes it and the watchdog loop reads it.</summary>
    private long _lastServerActivityTicks;

    public bool IsConnected => _tcp?.Connected ?? false;

    // ── Resolved game endpoint ───────────────────────────────────────────────
    /// <summary>
    /// The host the client actually dialled for the game stream, set on every
    /// (re)connect. DirectSGE → the GAMEHOST the login response returned;
    /// LichHeadless / DevReplay → the headless Lich / replay endpoint. Surfaced as the
    /// <c>$gamehost</c> script global (Genie 4 parity). Empty until first connect.
    /// </summary>
    public string ResolvedGameHost { get; private set; } = string.Empty;

    /// <summary>
    /// True when the last DirectSGE login reported a PREMIUM account. Used to
    /// seed the DR type-ahead limit (premium accounts get an extra type-ahead
    /// line). Stays false for Lich / DevReplay (no SGE handshake), where the
    /// limit instead self-calibrates from the server's cap message.
    /// </summary>
    public bool AccountPremium { get; private set; }

    /// <summary>The port paired with <see cref="ResolvedGameHost"/>; surfaced as
    /// <c>$gameport</c>. 0 until first connect.</summary>
    public int ResolvedGamePort { get; private set; }

    /// <summary>When set, every chunk/state publication is marshaled onto this
    /// loop (the #251 game thread) instead of firing inline on the read-loop
    /// thread — so every subscriber (parser feed, plugin XML dispatch, relays,
    /// recorders) runs on the game thread with unchanged FIFO ordering, because
    /// the marshal happens upstream of the subjects rather than per-subscriber.
    /// Null preserves the legacy inline publish (unit tests, `#config
    /// gamethread off`).</summary>
    private readonly Runtime.GameLoop? _loop;

    public GameConnection(
        ConnectionConfig cfg,
        SgeAuthClient sge,
        ILogger<GameConnection> log,
        Runtime.GameLoop? loop = null)
    {
        _cfg  = cfg;
        _sge  = sge;
        _log  = log;
        _loop = loop;
    }

    // ── Public API ───────────────────────────────────────────────────────────

    public async Task ConnectAsync(CancellationToken externalCt = default)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
        var ct = _cts.Token;

        for (int attempt = 0; attempt <= _cfg.MaxReconnectAttempts; attempt++)
        {
            if (attempt > 0)
            {
                EmitState(new ConnectionEvent(ConnectionEventKind.Reconnecting, attempt));
                _log.LogInformation("Reconnect attempt {Attempt}/{Max}",
                    attempt, _cfg.MaxReconnectAttempts);
                await Task.Delay(_cfg.ReconnectDelayMs, ct);
            }

            try
            {
                // Bound the connect+auth phase with an explicit deadline — async
                // socket connect/read don't time out on their own, so a server
                // that accepts the TCP connection but never answers would hang
                // the whole connect forever (no event, greyed UI). On expiry we
                // raise it as a non-retryable failure with a clear reason.
                using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attemptCts.CancelAfter(_cfg.ConnectTimeoutMs);
                try
                {
                    await EstablishConnectionAsync(attemptCts.Token);
                }
                catch (OperationCanceledException)
                    when (attemptCts.IsCancellationRequested && !ct.IsCancellationRequested)
                {
                    throw new SgeAuthException(
                        $"connection timed out after {_cfg.ConnectTimeoutMs / 1000}s — couldn't reach the " +
                        $"{_cfg.Mode} login server. Check your network/VPN and that the server is reachable. " +
                        "(Repeated bad-password attempts can briefly rate-limit the login server.)");
                }
                EmitState(new ConnectionEvent(ConnectionEventKind.Connected, 0, _authTransport));
                // With a game loop, run the read loop on the thread pool so its
                // continuations never recapture the caller's (UI) sync context —
                // the pipeline then runs wherever Publish marshals it (the loop).
                // Without one, keep the legacy inline start: continuations
                // recapture the connect caller's context, which is what keeps
                // the old single-threaded-on-UI behavior intact (`#config
                // gamethread off`, unit tests).
                _readLoop = _loop is null
                    ? ReadLoopAsync(ct)
                    : Task.Run(() => ReadLoopAsync(ct), CancellationToken.None);
                // Server-activity watchdog (runs when ServerActivityTimeoutMs > 0;
                // GenieCore defaults it from `#config activitytimeout`). TCP
                // keepalive (configured in EstablishConnectionAsync) catches a
                // dead PEER, but not a dead SESSION: DR can log a character off
                // without closing the socket, and the peer's TCP stack keeps
                // ACKing probes while the game stream is dead — no event ever
                // fires and the client shows Connected forever. DR's server
                // heartbeats at least every ~30s on a healthy link, so a
                // minutes-scale silence window tells idle from dead safely.
                if (_cfg.ServerActivityTimeoutMs > 0)
                    _watchdogLoop = _loop is null
                        ? WatchdogLoopAsync(ct)
                        : Task.Run(() => WatchdogLoopAsync(ct), CancellationToken.None);
                return;
            }
            catch (OperationCanceledException) { throw; }
            catch (SgeAuthException ex) when (!ex.Retryable)
            {
                // Non-transient: bad credentials, a server PROBLEM (already
                // logged in / character in game / billing / unavailable). A reply
                // that could not be read (Retryable) is not one of these: it
                // falls to the catch below and is tried again. Retrying won't change the outcome, so
                // surface the real reason and stop immediately instead of burning
                // MaxReconnectAttempts on a futile loop (the symptom that turned
                // a "character is currently in game" into ~50s of silent retries
                // ending in a generic failure).
                _log.LogWarning("SGE login refused (non-retryable): {Reason}", ex.Message);
                EmitState(new ConnectionEvent(ConnectionEventKind.Error, 0, ex.Message));
                throw;
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Connection attempt {Attempt} failed", attempt + 1);
                EmitState(new ConnectionEvent(ConnectionEventKind.Error, 0, ex.Message));
            }
        }

        throw new InvalidOperationException(
            $"Failed to connect after {_cfg.MaxReconnectAttempts} attempts.");
    }

    /// <summary>
    /// Sends a game command (e.g. "attack kobold", "get sword").
    /// Automatically appends the newline the game expects.
    /// </summary>
    public async Task SendCommandAsync(string command, CancellationToken ct = default)
    {
        if (_writer is null)
            throw new NotConnectedException();

        _log.LogDebug("→ {Command}", command);
        await WriteUnderGateAsync(command, ct);

        // Published after the flush, outside the gate: subscribers see exactly
        // what reached the wire, in wire order, and a slow subscriber never
        // holds up the next send.
        try { _sentSubject.OnNext(command); } catch (ObjectDisposedException) { /* disposed mid-send */ }
    }

    /// <summary>
    /// One line onto the wire, under the send gate. The writer is read once,
    /// inside the gate: <see cref="Cleanup"/> clears it under the same gate, so
    /// a teardown can neither null it between a check and a use nor dispose it
    /// mid-write (public #585). A .js script sends from its own thread and
    /// outlives a reconnect, so this race is a normal one.
    ///
    /// <para>No await here resumes on the caller's context: the gate must be
    /// released even while that context (the UI thread) is blocked in
    /// <see cref="Cleanup"/> waiting for it.</para>
    /// </summary>
    private async Task WriteUnderGateAsync(string command, CancellationToken ct)
    {
        try { await _sendGate.WaitAsync(ct).ConfigureAwait(false); }
        catch (ObjectDisposedException) { throw new NotConnectedException(); }
        try
        {
            var writer = _writer ?? throw new NotConnectedException();
            await writer.WriteLineAsync(command.AsMemory(), ct).ConfigureAwait(false);
            await writer.FlushAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _sendGate.Release();
        }
    }

    public async Task DisconnectAsync()
    {
        // Only emit Disconnected here if there was no read loop to unwind —
        // when one exists, its own finally block (below, in ReadLoopAsync)
        // already emits it after being cancelled, so emitting again here
        // would double-fire the event for every normal disconnect.
        bool hadReadLoop = _readLoop is not null;

        await _cts.CancelAsync();
        if (_readLoop is not null)
            await _readLoop.ConfigureAwait(false);
        if (_watchdogLoop is not null)
            await _watchdogLoop.ConfigureAwait(false);
        Cleanup();
        if (!hadReadLoop)
            EmitState(new ConnectionEvent(ConnectionEventKind.Disconnected));
    }

    // ── Connection establishment ─────────────────────────────────────────────

    private async Task EstablishConnectionAsync(CancellationToken ct)
    {
        Cleanup();
        _authTransport = null;   // set by the SGE path; stays null for Lich/DevReplay
        _tcp = new TcpClient();

        switch (_cfg.Mode)
        {
            case ConnectionMode.DirectSGE:
                await ConnectViaSgeAsync(ct);
                break;

            case ConnectionMode.LichProxy:
                await ConnectViaSgeAsync(ct, throughLich: true);
                break;

            case ConnectionMode.LichHeadless:
                _log.LogInformation("Attaching to headless Lich {Host}:{Port}",
                    _cfg.LichHeadlessHost, _cfg.LichHeadlessPort);
                await _tcp.ConnectAsync(_cfg.LichHeadlessHost, _cfg.LichHeadlessPort, ct);
                _networkStream = _tcp.GetStream();
                ResolvedGameHost = _cfg.LichHeadlessHost;
                ResolvedGamePort = _cfg.LichHeadlessPort;
                // A headless Lich is already authenticated; no key handshake needed.
                break;

            case ConnectionMode.DevReplay:
                // DevReplay uses a local server that replays a recorded session.
                // The replay server listens on LichHeadlessHost:LichHeadlessPort by convention.
                _log.LogInformation("Connecting to dev-replay server at {Host}:{Port}",
                    _cfg.LichHeadlessHost, _cfg.LichHeadlessPort);
                await _tcp.ConnectAsync(_cfg.LichHeadlessHost, _cfg.LichHeadlessPort, ct);
                _networkStream = _tcp.GetStream();
                ResolvedGameHost = _cfg.LichHeadlessHost;
                ResolvedGamePort = _cfg.LichHeadlessPort;
                break;

            default:
                throw new NotSupportedException($"Unknown connection mode: {_cfg.Mode}");
        }

        // Enable TCP keepalive so a half-open / silently-dropped link (idle NAT
        // timeout, a server that vanishes without a FIN) is detected instead of
        // hanging ReadAsync forever — the core of issue #87. Keepalive probes
        // ride below the application layer, so a healthy-but-idle peer's TCP
        // stack still ACKs them and the link stays up; only a truly dead peer
        // stops answering and trips the failure.
        ConfigureKeepAlive(_tcp!.Client);

        // Seed the activity stamp so the watchdog measures silence from connect,
        // not from process start.
        _lastServerActivityTicks = Environment.TickCount64;

        // UTF-8: DR's XML stream is ASCII-safe but UTF-8 compatible for any
        // extended characters in player names / room descriptions. Without a
        // byte order mark: Encoding.UTF8 has one, and the writer would send it
        // (EF BB BF) in front of the first command.
        _writer = new StreamWriter(_networkStream!, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true)
            { AutoFlush = false, NewLine = "\r\n" };
    }

    /// <summary>
    /// Turn on TCP keepalive and tune the probe cadence so a dead link surfaces
    /// in roughly <c>Time + Interval × RetryCount</c> (≈110s here) instead of the
    /// OS default of two hours. The tuning knobs are best-effort: not every
    /// platform exposes all three, so a failure there leaves plain keepalive on
    /// (the essential part) with OS-default timing.
    /// </summary>
    private void ConfigureKeepAlive(Socket socket)
    {
        try
        {
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "TCP keepalive could not be enabled on this socket");
            return;
        }

        try
        {
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime,       60); // idle seconds before first probe
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval,   10); // seconds between probes
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount,  5); // unanswered probes before dead
        }
        catch (Exception ex)
        {
            // Keepalive is on; only the cadence tuning is unavailable here.
            _log.LogDebug(ex, "TCP keepalive cadence tuning unsupported on this platform — using OS defaults");
        }
    }

    private async Task ConnectViaSgeAsync(CancellationToken ct, bool throughLich = false)
    {
        // Lich proxy: the key goes to a Lich waiting on the instance's game port
        // (Genie 4's #lc). Lich takes exactly one front end and then stops
        // listening, so check it is there before logging in: a key spent on a
        // port nobody listens on is a wasted login, and the reconnect loop would
        // spend one per attempt.
        var lichHost = _cfg.ResolvedLichServerHost;
        var lichPort = _cfg.ResolvedLichServerPort;
        if (throughLich)
        {
            if (_cfg.ClientMode == GameClientMode.Wizard)
                throw new SgeAuthException(
                    "Wizard client mode can't go through Lich: Lich waits for the front end's FE line, which Wizard mode never sends.");
            if (lichPort is < 1 or > 65535)
                throw new SgeAuthException(
                    $"no Lich port for the instance '{_cfg.GameCode}'. Pick DR, DRX, DRF or DRT.");
            if (LichGameProxy.IsLoopback(lichHost) && !LichLauncher.IsLichPortInUse(lichHost, lichPort))
                throw new SgeAuthException(
                    $"Lich isn't listening on {lichHost}:{lichPort}. Start Lich with " +
                    $"'{LichGameProxy.GenieFlag} {string.Join(' ', LichGameProxy.InstanceFlags(_cfg.GameCode))}' " +
                    "and no --login, or turn on #config lichautolaunch (with #config lichpath) so Genie starts it. " +
                    "If your Lich logs in by itself (--login ... --headless PORT), save the profile as " +
                    "'Headless Lich (detachable client)' with that port instead.");
        }

        _log.LogInformation("Authenticating via SGE for {Account}", _cfg.AccountName);
        var sgeResult = await _sge.AuthenticateAsync(_cfg, ct);

        // Remember which transport the login actually used so the UI can show a
        // TLS / plaintext indicator (the TLS attempt auto-falls-back to plain).
        _authTransport = sgeResult.UsedTls ? "TLS" : "plaintext";
        AccountPremium = sgeResult.IsPremium;

        // Through Lich, $gamehost / $gameport name the Lich endpoint, as with a
        // headless Lich and in Genie 4, which swapped GAMEHOST / GAMEPORT for
        // lichserver / lichport. Lich opens the game connection itself, to the
        // host and port its own instance flags give.
        var dialHost = throughLich ? lichHost : sgeResult.GameHost;
        var dialPort = throughLich ? lichPort : sgeResult.GamePort;

        if (throughLich)
        {
            _log.LogInformation("SGE OK → sending the key to Lich at {Host}:{Port} (game {GameHost}:{GamePort})",
                dialHost, dialPort, sgeResult.GameHost, sgeResult.GamePort);
            _diag?.Invoke($"[conn] SGE OK ({_authTransport}) → Lich {dialHost}:{dialPort} (game {sgeResult.GameHost}:{sgeResult.GamePort})");
        }
        else
        {
            _log.LogInformation("SGE OK → connecting to game {Host}:{Port}",
                sgeResult.GameHost, sgeResult.GamePort);
            _diag?.Invoke($"[conn] SGE OK ({_authTransport}) → game {sgeResult.GameHost}:{sgeResult.GamePort}");
        }

        ResolvedGameHost = dialHost;
        ResolvedGamePort = dialPort;

        var swG = Stopwatch.StartNew();
        await _tcp!.ConnectAsync(dialHost, dialPort, ct);
        _diag?.Invoke(throughLich
            ? $"[conn]   Lich connected (+{swG.ElapsedMilliseconds}ms)"
            : $"[conn]   game server connected (+{swG.ElapsedMilliseconds}ms)");
        _networkStream = _tcp.GetStream();

        // Send the key (plain ASCII, terminated with '\n') to prove identity.
        var keyBytes = Encoding.ASCII.GetBytes(sgeResult.GameKey + "\n");
        await _networkStream.WriteAsync(keyBytes, ct);
        await _networkStream.FlushAsync(ct);
        _log.LogDebug("Game key sent ({Len} bytes)", keyBytes.Length);

        // StormFront mode: declare frontend to activate XML event stream.
        // Wizard mode: no FE announcement — the server starts sending plain text
        // immediately after the key. Sending any FE string causes the WIZ server
        // to close the connection.
        if (_cfg.ClientMode != GameClientMode.Wizard)
        {
            // FE identifier comes from ConnectionConfig so users can toggle
            // between FE:GENIE (legacy Genie behavior) and FE:STORM (Wrayth
            // identification, which DR appears to ungate richer click markup
            // for) without recompiling. Default is GENIE for Genie 4 parity.
            var feLine  = $"FE:{_cfg.FrontEndId} /VERSION:5.0.0.1 /P:WIN_UNKNOWN /XML\n";
            var feBytes = Encoding.ASCII.GetBytes(feLine);
            await _networkStream.WriteAsync(feBytes, ct);
            await _networkStream.FlushAsync(ct);
            _log.LogDebug("FE identification sent (StormFront)");
        }
        else
        {
            _log.LogDebug("Wizard mode — skipping FE announcement");
        }

        // "look" is sent by GenieCore when <settingsInfo/> arrives, not here.
        // This keeps the connection layer free of game-semantic knowledge.
    }

    // ── Read loop ────────────────────────────────────────────────────────────

    /// <summary>
    /// Reads the raw XML stream continuously.  The DR stream is not line-delimited
    /// in the traditional sense — it mixes bare text with XML tags in a single flow.
    /// We buffer into logical chunks between tag boundaries and emit each chunk.
    /// </summary>
    private async Task ReadLoopAsync(CancellationToken ct)
    {
        var buffer  = new byte[8192];
        var pending = new StringBuilder(4096);
        // One stateful decoder for the whole connection. Decoding each socket
        // read independently splits any multi-byte UTF-8 sequence that straddles
        // a read boundary into replacement characters; the decoder carries the
        // partial sequence across reads instead (#280).
        var decoder = Encoding.UTF8.GetDecoder();
        var chars   = new char[Encoding.UTF8.GetMaxCharCount(buffer.Length)];

        try
        {
            while (!ct.IsCancellationRequested)
            {
                int bytesRead = await _networkStream!.ReadAsync(buffer, ct);
                if (bytesRead == 0)
                {
                    _log.LogWarning("Server closed connection (0 bytes read).");
                    break;
                }

                // Stamp activity for the server-activity watchdog.
                Volatile.Write(ref _lastServerActivityTicks, Environment.TickCount64);

                int charCount = decoder.GetChars(buffer, 0, bytesRead, chars, 0);
                pending.Append(chars, 0, charCount);

                // Emit complete logical chunks: each complete XML element or
                // bare-text segment between elements.  We flush whenever we see
                // a '>' (end of tag) or '\n' (end of text line), keeping partial
                // tags buffered until complete.
                EmitChunks(pending);
            }
        }
        catch (OperationCanceledException) { /* normal shutdown */ }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _log.LogError(ex, "Read loop error — will trigger reconnect");
            EmitState(new ConnectionEvent(ConnectionEventKind.Error, 0, ex.Message));
        }
        catch (Exception ex)
        {
            // Shutting down, and the read failed instead of being cancelled. On
            // Windows a peer that resets the socket while we cancel completes the
            // pending read with ConnectionReset, not OperationAborted. It is still
            // a normal shutdown: letting it escape made DisconnectAsync, and so
            // GenieCore.DisposeAsync, throw.
            _log.LogDebug(ex, "Read loop ended by a socket error during shutdown");
        }
        finally
        {
            EmitState(new ConnectionEvent(ConnectionEventKind.Disconnected));
        }
    }

    /// <summary>
    /// Backstop watchdog (runs when
    /// <see cref="ConnectionConfig.ServerActivityTimeoutMs"/> &gt; 0 — on by
    /// default via <c>#config activitytimeout</c>). If no byte arrives for the
    /// configured window, declares the link dead: raises an Error event with the
    /// reason, then cancels the connection so the blocked <c>ReadAsync</c>
    /// unwinds and the read loop's <c>finally</c> publishes Disconnected. TCP
    /// keepalive beats this to the punch for a dead peer; this is the ONLY
    /// detector when the peer keeps ACKing keepalive probes while the game
    /// stream itself has gone silent (DR ending a session without closing the
    /// socket — the shape seen live 2026-08-04/06).
    /// </summary>
    private async Task WatchdogLoopAsync(CancellationToken ct)
    {
        var timeoutMs = _cfg.ServerActivityTimeoutMs;
        // Check a few times per window so detection latency is a fraction of it.
        var pollMs = Math.Clamp(timeoutMs / 4, 1_000, 15_000);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(pollMs, ct);
                var idleMs = Environment.TickCount64 - Volatile.Read(ref _lastServerActivityTicks);
                if (idleMs < timeoutMs) continue;

                _log.LogWarning(
                    "Server-activity watchdog tripped: no data for {Idle}ms (>= {Timeout}ms) — declaring link dead.",
                    idleMs, timeoutMs);
                EmitState(new ConnectionEvent(ConnectionEventKind.Error, 0,
                    $"no data from the server for {idleMs / 1000}s — the connection appears to have dropped."));
                await _cts.CancelAsync();   // unblocks ReadAsync → finally → Disconnected
                break;
            }
        }
        catch (OperationCanceledException) { /* normal shutdown */ }
    }

    /// <summary>
    /// Scans the pending buffer for complete XML tags or newline-terminated text lines
    /// and emits each as a discrete chunk to both the parser and AI streams.
    /// Incomplete tags are left in the buffer for the next read.
    /// </summary>
    internal void EmitChunks(StringBuilder pending)
    {
        if (pending.Length == 0) return;

        // Materialize the buffer ONCE per read and scan it with an advancing
        // cursor. The previous version called pending.ToString() AND
        // pending.Remove(0, n) on every chunk — both O(buffer length) — making a
        // burst (login settings block, full inventory dump) O(n²). Here the
        // whole pass is O(n): one ToString, IndexOf calls that advance with the
        // cursor, and a single Clear+Append of the trailing remainder.
        var raw = pending.ToString();
        int pos = 0;
        bool published = false;

        while (pos < raw.Length)
        {
            // Find the next natural split point at or after the cursor: end of an
            // XML tag or a newline.
            int tagClose  = raw.IndexOf('>',  pos);
            int lineBreak = raw.IndexOf('\n', pos);

            int splitAt;
            if (tagClose >= 0 && (lineBreak < 0 || tagClose < lineBreak))
                splitAt = tagClose + 1;          // emit up to and including '>'
            else if (lineBreak >= 0)
                splitAt = lineBreak + 1;         // emit up to and including '\n'
            else
                break;                           // no complete chunk yet — wait

            var chunk = raw.Substring(pos, splitAt - pos);
            pos = splitAt;

            // Publish everything with content. A whitespace-only chunk can only
            // ever be a '\n'-terminated one (whitespace sitting between two tags
            // is swallowed into the chunk that ends at the following '>'), i.e. a
            // BLANK LINE — and dropping those here defeated the parser's
            // blank-line preservation (public #176) on the live path: DrXmlParser
            // never saw the newline, so INFO/LOOK/HELP spacing and blank rows
            // inside a mono block collapsed. Whether a blank is real output or
            // just a tag-adjacent formatting newline is the PARSER's call — it
            // has the context (_emittedTextLine) to tell them apart; the chunker
            // does not. Feeding the parser directly (unit tests, TestHarness
            // REPLAY) bypasses this method, which is why the drop went unnoticed.
            if (chunk.Length == 0) continue;

            Publish(chunk);
            published = true;
        }

        if (published) PublishReadEnd();

        // Retain only the unconsumed remainder (a partial tag / line) for the
        // next read to complete.
        pending.Clear();
        if (pos < raw.Length) pending.Append(raw, pos, raw.Length - pos);
    }

    private void Publish(string chunk)
    {
        if (_log.IsEnabled(LogLevel.Trace))
            _log.LogTrace("← {Chunk}", chunk.TrimEnd());

        if (_loop is { } loop)
        {
            // Marshal to the game thread. This is the single choke point that
            // puts the whole downstream pipeline on the loop; EmitChunks stays
            // on the read-loop thread (it owns the `pending` StringBuilder).
            loop.Post(() => PublishCore(chunk));
        }
        else
        {
            PublishCore(chunk);
        }
    }

    private void PublishReadEnd()
    {
        if (_loop is { } loop)
            loop.Post(PublishReadEndCore);
        else
            PublishReadEndCore();
    }

    private void PublishReadEndCore()
    {
        try { _readEndSubject.OnNext(true); }
        catch (ObjectDisposedException) { }
        catch (Exception ex) { _log.LogError(ex, "Contained subscriber fault publishing read end"); }
    }

    private void PublishCore(string chunk)
    {
        // A posted publish can land after DisposeAsync disposed the subjects
        // (shutdown race) — swallowing is correct: the session is over.
        try
        {
            // Always publish to the parser stream
            _rawXmlSubject.OnNext(chunk);
        }
        catch (ObjectDisposedException) { }
        catch (Exception ex)
        {
            // Last-resort backstop (2026-08-31 stability review). Subscribers are individually
            // contained upstream in GenieCore, so reaching here means a consumer
            // this connection knows nothing about threw. Letting it escape would
            // end the session: with a game loop this runs inside GameLoop.Execute
            // (which would report it and continue), but with `#config gamethread
            // off` — and in every unit test — PublishCore runs INLINE on the read
            // loop, where an escaping exception exits ReadLoopAsync and emits
            // Disconnected. One malformed line must never cost the player a live
            // session, so it is logged and the read loop carries on.
            _log.LogError(ex, "Contained subscriber fault publishing chunk: {Chunk}", chunk);
        }
    }

    /// <summary>Publish a connection lifecycle event, marshaled to the game loop
    /// when one exists. Connection events ride the same FIFO as data, so
    /// Disconnected can never overtake the last data chunk.</summary>
    private void EmitState(ConnectionEvent e)
    {
        if (_loop is { } loop)
            loop.Post(() => { try { _stateSubject.OnNext(e); } catch (ObjectDisposedException) { } });
        else
            _stateSubject.OnNext(e);
    }

    // ── Cleanup ──────────────────────────────────────────────────────────────

    private void Cleanup()
    {
        // The socket goes first, outside the gate: a send stuck in a write on a
        // dead link fails now and lets go of the gate, instead of holding the
        // teardown behind it.
        try { _networkStream?.Dispose(); } catch (Exception ex) { _log.LogDebug(ex, "Stream dispose failed"); }
        try { _tcp?.Dispose(); }           catch (Exception ex) { _log.LogDebug(ex, "Socket dispose failed"); }

        // The writer is cleared under the send gate, so a send never sees it
        // half torn down (public #585). The wait is bounded: a teardown must
        // finish even if a send somehow keeps the gate.
        bool held = false;
        try { held = _sendGate.Wait(TimeSpan.FromSeconds(2)); }
        catch (ObjectDisposedException) { /* already disposed: no sender can be inside */ }
        try
        {
            var writer = _writer;
            _writer = null;
            _networkStream = null;
            _tcp = null;
            // Its stream is closed, so a pending flush has nowhere to go.
            try { writer?.Dispose(); }
            catch (Exception ex) { _log.LogDebug(ex, "Writer dispose failed"); }
        }
        finally
        {
            if (held) _sendGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();

        // With a game loop, the read loop's final publications (data chunks and
        // the Disconnected event) are POSTED — DisconnectAsync only guarantees
        // they are queued. Fence the loop so they flush through the subjects
        // BEFORE the subjects are disposed: subscribers like GenieCore's
        // $connected tracker depend on that last Disconnected actually firing
        // (issue #87 — a stuck $connected=1 is exactly what it fixed). One-way
        // post + await keeps the no-deadlock rule; the cap covers a wedged loop.
        if (_loop is { } loop)
        {
            var fence = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            loop.Post(() => fence.TrySetResult());
            await Task.WhenAny(fence.Task, Task.Delay(TimeSpan.FromSeconds(2))).ConfigureAwait(false);
        }

        _rawXmlSubject.Dispose();
        _sentSubject.Dispose();
        _readEndSubject.Dispose();
        _stateSubject.Dispose();
        _cts.Dispose();
        _sendGate.Dispose();
    }
}
