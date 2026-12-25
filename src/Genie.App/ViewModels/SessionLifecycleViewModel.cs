using System.Reactive.Linq;
using Genie.App.Diagnostics;
using Genie.Core;
using Genie.Core.Connection;
using Genie.Core.Profiles;
using ReactiveUI;

namespace Genie.App.ViewModels;

/// <summary>
/// The session-lifecycle machinery around a connect, extracted verbatim from
/// <see cref="MainWindowViewModel"/> (public #606, connection/session slice):
/// the auto-reconnect state machine (Genie 4 parity: Game.cs CheckReconnect /
/// EventConnectionLost, with the DR-ToS "no resume while away" guards), the
/// owned auto-launched Lich process (launch plan, reattach/replace, stop, and
/// the <c>#config lichdebug</c> log tail), the remote-lichserver approval
/// (#lc to another machine), and the AutoLog rendered-text session log.
/// </summary>
/// <remarks>
/// What is deliberately NOT here: the connect orchestration itself
/// (<c>ConnectAsync</c> / <c>DisconnectAsync</c> / <c>ReplaceSessionAsync</c>,
/// the Connect dialog and startup/cold-connect resolution) — that is the
/// composition root's job and stays on the host, which also keeps the
/// test-facing forwarders for this type's internals (the headless and App
/// suites drive <c>ScheduleReconnect</c>, <c>PlanLichLaunch</c>,
/// <c>PrepareOwnedLich</c>, <c>ApproveLichServerAsync</c> and the launch-key
/// statics on the host). The connection state the window shows
/// (<c>IsConnected</c>, <c>ConnectionStatus</c>, the padlock) stays on the
/// host too — the give-up path writes it through <paramref name="markDisconnected"/>.
/// </remarks>
public sealed class SessionLifecycleViewModel : ReactiveObject
{
    private readonly Func<GenieCore?>          _core;
    private readonly GameTextViewModel         _gameText;
    private readonly Func<ConnectionConfig?>   _lastConnectionConfig;
    private readonly Func<ConnectionProfile?>  _connectedProfile;
    private readonly Func<bool>                _isConnected;
    private readonly Func<ConnectionConfig, ConnectionProfile?, bool, Task<bool>> _connectAsync;
    private readonly Action                    _markDisconnected;
    private readonly Func<LichServerQuestion, IObservable<bool>> _confirmRemoteLichServer;
    private readonly Func<bool>                _getManualDisconnect;
    private readonly Action<bool>              _setManualDisconnect;
    private readonly Func<int?>                _getOwnedLichProcessId;
    private readonly Action<int?>              _setOwnedLichProcessId;
    private readonly Func<string?>             _getOwnedLichLaunchKey;
    private readonly Action<string?>           _setOwnedLichLaunchKey;

    public SessionLifecycleViewModel(
        Func<GenieCore?>          core,
        GameTextViewModel         gameText,
        string                    logsDir,
        Func<ConnectionConfig?>   lastConnectionConfig,
        Func<ConnectionProfile?>  connectedProfile,
        Func<bool>                isConnected,
        Func<ConnectionConfig, ConnectionProfile?, bool, Task<bool>> connectAsync,
        Action                    markDisconnected,
        Func<LichServerQuestion, IObservable<bool>> confirmRemoteLichServer,
        Func<bool>                getManualDisconnect,
        Action<bool>              setManualDisconnect,
        Func<int?>                getOwnedLichProcessId,
        Action<int?>              setOwnedLichProcessId,
        Func<string?>             getOwnedLichLaunchKey,
        Action<string?>           setOwnedLichLaunchKey)
    {
        _core                    = core;
        _gameText                = gameText;
        _lastConnectionConfig    = lastConnectionConfig;
        _connectedProfile        = connectedProfile;
        _isConnected             = isConnected;
        _connectAsync            = connectAsync;
        _markDisconnected        = markDisconnected;
        _confirmRemoteLichServer = confirmRemoteLichServer;
        _getManualDisconnect     = getManualDisconnect;
        _setManualDisconnect     = setManualDisconnect;
        _getOwnedLichProcessId   = getOwnedLichProcessId;
        _setOwnedLichProcessId   = setOwnedLichProcessId;
        _getOwnedLichLaunchKey   = getOwnedLichLaunchKey;
        _setOwnedLichLaunchKey   = setOwnedLichLaunchKey;

        // AutoLog (Genie 4) — automatic rendered-text session log. Started in
        // ConnectAsync when Config.AutoLog is on; stopped in DisconnectAsync.
        AutoLogger = new SessionTextLogger(logsDir);
    }

    // ── Host-resident state (reflected on by tests) ───────────────────────────
    // Three pieces of lifecycle state live as private fields on the HOST, not
    // here: the App suite sets and reads `_manualDisconnect`,
    // `_ownedLichProcessId` and `_ownedLichLaunchKey` by reflection on
    // MainWindowViewModel, so their addresses are frozen (public #606 rule:
    // tests pass unchanged). These same-named property shims keep the moved
    // method bodies verbatim while the data stays on the host.

    /// <summary>The user (or an explicit #connect/Disconnect) tore the link down — do NOT auto-reconnect.
    /// Host-resident (see the shim note above).</summary>
    private bool _manualDisconnect
    {
        get => _getManualDisconnect();
        set => _setManualDisconnect(value);
    }

    /// <summary>PID of a Lich process Genie auto-launched this session. Null when we only
    /// attached to an already-running Lich (never kill that). Cleared after <see cref="StopOwnedLich"/>.
    /// Host-resident (see the shim note above).</summary>
    private int? _ownedLichProcessId
    {
        get => _getOwnedLichProcessId();
        set => _setOwnedLichProcessId(value);
    }

    /// <summary>Character + port key for the owned auto-launched Lich — used to detect a
    /// character/port switch that needs a stop-then-relaunch before connect.
    /// Host-resident (see the shim note above).</summary>
    private string? _ownedLichLaunchKey
    {
        get => _getOwnedLichLaunchKey();
        set => _setOwnedLichLaunchKey(value);
    }

    // ── AutoLog (Genie 4 parity) ──────────────────────────────────────────────
    // The File ▸ Auto Log checkbox and `#config autolog` drive the same config
    // value; a mid-session toggle starts/stops the logger instead of arming the
    // next connect. Both routes funnel through ConfigChanged(Autolog) →
    // SyncAutoLogFromConfig, so they can't drift.

    /// <summary>Automatic rendered-text session log (Genie 4 AutoLog). Started
    /// on connect when <c>Config.AutoLog</c> is set; writes the game window to
    /// <c>{AppData}/Genie5/Logs/{Char}{Game}_{date}.log</c>.</summary>
    public SessionTextLogger AutoLogger { get; }

    private bool   _autoLogEnabled = true;
    private bool   _syncingAutoLog;
    private string _autoLogCharacter = string.Empty;   // session identity captured in ConnectAsync
    private string _autoLogGame      = string.Empty;   // so a mid-session enable names the file correctly

    /// <summary>Automatic rendered-text session log (Genie 4 AutoLog) on/off.</summary>
    public bool AutoLogEnabled
    {
        get => _autoLogEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _autoLogEnabled, value);
            if (_syncingAutoLog || _core() is not { } core) return;
            core.Config.SetSetting("autolog", value.ToString(), showException: false);
            core.Config.Save();
        }
    }

    /// <summary>Pull `autolog` from config into the menu checkbox, then apply it
    /// to the running session: start the logger on a mid-session enable, stop it
    /// on a disable. While disconnected the flag only arms the next connect
    /// (ConnectAsync does the connect-time start).</summary>
    internal void SyncAutoLogFromConfig()
    {
        if (_core() is not { } core) return;
        _syncingAutoLog = true;
        try { AutoLogEnabled = core.Config.AutoLog; }
        finally { _syncingAutoLog = false; }

        if (!_isConnected() || _autoLogCharacter.Length == 0) return;
        if (core.Config.AutoLog && !AutoLogger.IsLogging)
        {
            StartAutoLog(_autoLogCharacter, _autoLogGame);
        }
        else if (!core.Config.AutoLog && AutoLogger.IsLogging)
        {
            AutoLogger.Stop();
            _gameText.AddSystemLine("[autolog] session logging off.");
        }
    }

    /// <summary>Connect-time entry: remember this session's identity so a
    /// mid-session File ▸ Auto Log enable (<see cref="SyncAutoLogFromConfig"/>)
    /// names the file for THIS session, and begin the log if enabled.</summary>
    internal void BeginAutoLogForConnect(string characterName, string gameCode)
    {
        _autoLogCharacter = characterName;
        _autoLogGame      = gameCode;
        if (_core()?.Config.AutoLog == true)
            StartAutoLog(characterName, gameCode);
    }

    /// <summary>Open the AutoLog file for this session. The notice is emitted
    /// BEFORE Start subscribes, so it isn't itself logged. Start never throws; a
    /// file it cannot open (another instance holding it, a read-only folder)
    /// leaves logging off with a visible line, and the connect carries on.</summary>
    private void StartAutoLog(string characterName, string gameName)
    {
        _gameText.AddSystemLine("[autolog] session logging on → Logs folder. Turn off with File ▸ Auto Log or #config autolog false.");
        if (!AutoLogger.Start(_gameText, characterName, gameName))
            _gameText.AddSystemLine($"[autolog] could not open the session log ({AutoLogger.LastError}) — logging is off for this session.");
        else if (AutoLogger.UsingFallbackFile)
            _gameText.AddSystemLine($"[autolog] today's log is in use by another Genie window — logging to {Path.GetFileName(AutoLogger.CurrentFile)} instead.");
    }

    // ── Auto-reconnect (Genie 4 parity: Game.cs CheckReconnect / EventConnectionLost) ──
    /// <summary>1s ticker that fires a scheduled reconnect once its due time
    /// passes. Lives on the VM (not the per-connect core) so it survives the
    /// core rebuild a reconnect performs. Created lazily, then left running.</summary>
    private Avalonia.Threading.DispatcherTimer? _reconnectTimer;
    /// <summary>When set, a reconnect is due at this wall-clock time; null = none pending.</summary>
    private DateTime? _reconnectAt;
    /// <summary>Number of reconnect attempts since the last good connect — drives the backoff ladder.</summary>
    private int  _reconnectAttempts;
    /// <summary>We reached Connected this session. Only an established link that drops auto-reconnects
    /// (a failed initial login does not).</summary>
    private bool _wasConnected;
    /// <summary>Policy guard: the user has sent at least one command since this connect. An untouched,
    /// unattended session must never resurrect itself (DR ToS: no auto-reconnect-and-resume while away).</summary>
    private bool _userInputSinceConnect;
    /// <summary>A deliberate disconnect verb (DR's <c>quit</c>/<c>exit</c>, Genie 4's <c>qui</c>/<c>exi</c>
    /// prefix rule) went to the game — typed, aliased, triggered or from a script (#419). The server
    /// close that follows is INTENTIONAL, so do NOT auto-reconnect. Cleared only on a fresh connect, as
    /// Genie 4's <c>m_bManualDisconnect</c> was: a later command (another script still running, an
    /// anti-idle loop) must not re-arm reconnect while the server is ending the session. Set from
    /// <see cref="GenieCore.SentCommands"/> off the UI thread, hence volatile.</summary>
    private volatile bool _intentionalGameExit;
    /// <summary>This drop was an UNEXPECTED dead link — the transport raised an <see cref="ConnectionEventKind.Error"/>
    /// (read exception / keepalive failure / activity watchdog) before the paired Disconnected. Only such a drop
    /// auto-reconnects. A clean server-initiated close (DR idle-kick, boot, server exit/quit) arrives as a bare
    /// Disconnected with no Error and must NOT auto-reconnect — the server deliberately ended the session and the
    /// user is idle/away (no resume-while-away). Reset on each fresh connect.</summary>
    private bool _dropWasError;
    /// <summary>The actionable reason for the most recent drop (bad password / PROBLEM / dead
    /// link / timeout), captured from the <see cref="ConnectionEventKind.Error"/> message so the
    /// session-ending "Disconnected" popup (#114) can show it. Null for a clean close.</summary>
    private string? _lastDropReason;

    /// <summary>See <see cref="_wasConnected"/>. The host's connection-event wiring reads it
    /// (lost-link vs failed-login messaging) and its session replacement clears it.</summary>
    internal bool WasConnected { get => _wasConnected; set => _wasConnected = value; }

    /// <summary>See <see cref="_dropWasError"/>. Written by the host's connection-event wiring.</summary>
    internal bool DropWasError { get => _dropWasError; set => _dropWasError = value; }

    /// <summary>See <see cref="_lastDropReason"/>. Written by the host's connection-event wiring;
    /// read for the session-ending "Disconnected" popup (#114).</summary>
    internal string? LastDropReason { get => _lastDropReason; set => _lastDropReason = value; }

    /// <summary>Policy guard for auto-reconnect: the user has actively driven this
    /// session, so a later unexpected drop may be auto-reconnected.</summary>
    internal void NoteUserInput() => _userInputSinceConnect = true;

    /// <summary>Reset reconnect bookkeeping on a fresh, successful connect.
    /// Crucially re-arms the policy guard: the user must send a command in THIS
    /// session before it will ever auto-reconnect.</summary>
    internal void OnConnectionEstablished()
    {
        _wasConnected          = true;
        _manualDisconnect      = false;
        _userInputSinceConnect = false;
        _intentionalGameExit   = false;
        _reconnectAttempts     = 0;
        _reconnectAt           = null;
        _dropWasError          = false;
        _lastDropReason        = null;
        EnsureReconnectTimer();
    }

    /// <summary>A command was written to the game (any source): note whether it
    /// was a disconnect verb (#419). See <see cref="_intentionalGameExit"/>.</summary>
    internal void NoteCommandSentToGame(string sent)
    {
        if (GenieCore.IsDisconnectVerb(sent)) _intentionalGameExit = true;
    }

    /// <summary>Whether quit/exit has been sent since this connect, so the next
    /// drop will not auto-reconnect. For tests.</summary>
    internal bool IntentionalGameExit => _intentionalGameExit;

    /// <summary>Decide whether a just-dropped session should auto-reconnect, and
    /// if so schedule the first attempt. No-op for failed logins, manual
    /// teardown, or when <c>#config reconnect</c> is off.</summary>
    internal void MaybeArmAutoReconnect()
    {
        if (_reconnectAt is not null) return;            // already scheduled for this drop
        if (!_wasConnected)            return;            // never established (failed login) — don't loop
        if (_manualDisconnect)         return;            // user/explicit teardown — stay down
        if (_intentionalGameExit)      return;            // quit/exit was sent (typed or scripted) — the session ended on purpose
        if (!(_core()?.Config.Reconnect ?? false)) return; // auto-reconnect disabled (#config reconnect false)
        if (_lastConnectionConfig() is null) return;

        _wasConnected = false;                            // consume so the paired event doesn't re-arm

        // Policy guard (DR ToS: no auto-reconnect-and-resume while away). Decided
        // here, at drop time, so an unattended session says so once instead of
        // flickering "Attempting…" then "aborted". A session the user actually
        // drove (sent ≥1 command) is eligible.
        if (!_userInputSinceConnect)
        {
            _gameText.AddSystemLine("Auto-reconnect skipped — no commands were sent this session.");
            return;
        }

        ScheduleReconnect();
    }

    /// <summary>Number of auto-reconnect attempts before giving up. The bounded
    /// ladder is ~2 retries at 8s then 3 at 30s (≈1.75 min total), after which we
    /// stop and show Disconnected rather than retrying forever.</summary>
    private const int MaxAutoReconnectAttempts = 5;

    /// <summary>Schedule the next reconnect attempt on the bounded backoff ladder:
    /// the first couple of retries at 8s, then 30s, then give up at
    /// <see cref="MaxAutoReconnectAttempts"/> and surface "Disconnected". <see
    /// cref="_reconnectAttempts"/> is the count already made (incremented in
    /// CheckReconnect before each attempt), so the switch picks the delay BEFORE the
    /// next attempt.</summary>
    internal void ScheduleReconnect()
    {
        if (_reconnectAttempts >= MaxAutoReconnectAttempts)
        {
            // Ladder exhausted — stop retrying and tell the user plainly.
            _reconnectAt = null;
            _markDisconnected();
            _gameText.AddSystemLine(
                $"Auto-reconnect gave up after {MaxAutoReconnectAttempts} attempts. Disconnected — use #connect to retry.");
            return;
        }

        var delay = _reconnectAttempts switch
        {
            <= 1 => TimeSpan.FromSeconds(8),    // first couple, quick
            _    => TimeSpan.FromSeconds(30),   // then hold at 30s
        };
        _reconnectAt = DateTime.Now + delay;
        _gameText.AddSystemLine(
            $"Attempting to reconnect in {delay.TotalSeconds:0} seconds (attempt {_reconnectAttempts + 1}/{MaxAutoReconnectAttempts}).");
        EnsureReconnectTimer();
    }

    /// <summary>Whether an auto-reconnect attempt is scheduled. For tests.</summary>
    internal bool ReconnectPending => _reconnectAt is not null;

    internal void CancelPendingReconnect()
    {
        _reconnectAt       = null;
        _reconnectAttempts = 0;
    }

    /// <summary>Lazily create the 1s reconnect ticker. It only acts when a
    /// reconnect is actually pending, so leaving it running idle is cheap.</summary>
    private void EnsureReconnectTimer()
    {
        if (_reconnectTimer is not null) return;
        _reconnectTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _reconnectTimer.Tick += (_, _) => CheckReconnect();
        _reconnectTimer.Start();
    }

    /// <summary>Fire a due reconnect — but abort if the user never touched the
    /// session (the DR-ToS "no auto-reconnect-and-resume while away" guard).</summary>
    private void CheckReconnect()
    {
        if (_reconnectAt is null)              return;
        if (DateTime.Now < _reconnectAt.Value) return;

        if (!_userInputSinceConnect)
        {
            _reconnectAt = null;
            _gameText.AddSystemLine("Reconnect aborted — no user input since the last connect.");
            return;
        }

        _reconnectAt = null;
        _reconnectAttempts++;
        _ = DoAutoReconnectAsync();
    }

    private async Task DoAutoReconnectAsync()
    {
        var cfg     = _lastConnectionConfig();
        var profile = _connectedProfile();
        if (cfg is null) return;

        try
        {
            // Single establish attempt (isAutoReconnect) — success fires the
            // Connected event, which resets all the bookkeeping above.
            await _connectAsync(cfg, profile, true);
        }
        catch (Exception ex)
        {
            ErrorLog.Log("DoAutoReconnect", ex);
            // Failed to re-establish: escalate and try again, unless the user
            // disabled reconnect or tore things down while we were trying.
            if ((_core()?.Config.Reconnect ?? false) && !_manualDisconnect && !_intentionalGameExit)
                ScheduleReconnect();
        }
    }

    // ── Owned auto-launched Lich (Genie 4 #lc parity) ─────────────────────────

    /// <summary>UTC start time of the owned auto-launched Lich — used to ignore leftover
    /// <c>temp/debug-*.log</c> files from earlier runs when <c>lichdebug</c> mirrors logs.</summary>
    private DateTime? _ownedLichProcessStartUtc;

    /// <summary>The <em>expanded</em> lichargs the owned Lich was actually launched with
    /// ({character}/{port} already filled). The debug-log tailer resolves <c>--temp=</c>
    /// from this, not from the live <c>#config lichargs</c> template: a template like
    /// <c>--temp=temp-{character}</c> would otherwise send the tailer to a literal
    /// <c>temp-{character}</c> directory, and lichdebug would look like it does nothing.
    /// It also pins the tail to where the running process writes when the template is
    /// edited mid-session.</summary>
    private string? _ownedLichArguments;

    /// <summary>Live-tails the owned Lich's <c>temp/debug-*.log</c> into the game window
    /// when <c>#config lichdebug</c> is on. Null when not tailing.</summary>
    private Genie.Core.Connection.LichDebugLogTailer? _lichDebugTailer;

    /// <summary>How long a teardown waits for the owned Lich to actually exit before
    /// dropping its debug tail anyway. Bounds a Lich that ignores the stop.</summary>
    private static readonly TimeSpan OwnedLichExitWait = TimeSpan.FromSeconds(15);

    /// <summary>Extra tail time after the owned Lich is gone, so its last buffered
    /// writes land on disk and get polled before the mirror shuts down.</summary>
    private static readonly TimeSpan OwnedLichPostExitGrace = TimeSpan.FromSeconds(3);

    /// <summary>True while <see cref="_confirmRemoteLichServer"/> is waiting for an answer.</summary>
    private bool _lichServerQuestionOpen;

    /// <summary>Remote <c>lichserver</c> hosts the player said Yes to since Genie
    /// started, whether or not the approval could be saved.</summary>
    private readonly HashSet<string> _lichServersApprovedThisRun = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// For a Lich proxy connect to a <c>lichserver</c> on another machine: true
    /// when the player has confirmed that host, now or before. The first time,
    /// the host's <c>ConfirmRemoteLichServer</c> interaction asks, and a Yes is
    /// remembered in <see cref="Genie.Core.Connection.LichServerApprovals"/>. No,
    /// or nobody to ask, refuses the connect with a line that says why, so a
    /// script that runs <c>#lc</c> unattended can't send the login anywhere new.
    /// One question is open at a time: a connect that arrives while it is (a
    /// script running <c>#lc</c> in a loop) is refused the same way. Hosts on
    /// this machine (<see cref="Genie.Core.Connection.LichServerApprovals.IsApproved"/>)
    /// and other modes are always true.
    /// </summary>
    internal async Task<bool> ApproveLichServerAsync(ConnectionConfig cfg)
    {
        if (cfg.Mode != ConnectionMode.LichProxy || _core() is not { } core) return true;
        var host = cfg.ResolvedLichServerHost;

        var approvals = Genie.Core.Connection.LichServerApprovals.In(core.Config.ConfigDir);
        if (approvals.IsApproved(host) || _lichServersApprovedThisRun.Contains(host.Trim())) return true;

        bool yes = false;
        if (!_lichServerQuestionOpen)
        {
            _lichServerQuestionOpen = true;
            try
            {
                yes = await _confirmRemoteLichServer(new LichServerQuestion(host, cfg.ResolvedLichServerPort));
            }
            catch (UnhandledInteractionException<LichServerQuestion, bool>)
            {
                yes = false;   // no window to ask in
            }
            finally
            {
                _lichServerQuestionOpen = false;
            }
        }

        if (!yes)
        {
            _gameText.AddSystemLine(
                $"[lich] not connecting: lichserver is another machine ({host}) and sending the login there " +
                "wasn't confirmed. To play through a Lich on this machine, run #config lichserver 127.0.0.1.");
            return false;
        }
        // Remembered for this run too, so a Yes that can't be saved isn't asked
        // again by the connect it was given for (ReplaceSessionAsync asks before
        // the old session closes, then ConnectAsync checks again).
        _lichServersApprovedThisRun.Add(host.Trim());
        if (!approvals.Approve(host))
            _gameText.AddSystemLine(
                $"[lich] couldn't save the approval for {host}; Genie will ask again after it restarts.");
        return true;
    }

    /// <summary>Stable key for the owned auto-launched Lich (character + port).</summary>
    internal static string OwnedLichLaunchKey(string? characterName, int port) =>
        $"{characterName ?? ""}\0{port}";

    /// <summary>The port in an <see cref="OwnedLichLaunchKey"/>, or null.</summary>
    internal static int? OwnedLichLaunchPort(string? key)
    {
        var at = key?.LastIndexOf('\0') ?? -1;
        return at >= 0 && int.TryParse(key![(at + 1)..], out var port) ? port : null;
    }

    /// <summary>
    /// Genie 4 #lc parity: optionally start Lich for the user before connecting
    /// through it. Opt-in (Config.LichAutoLaunch) and idempotent — if Lich is
    /// already listening on its port this attaches without launching, so
    /// a manually-started Lich still works. A hard launch failure aborts the
    /// connect (a doomed LichHeadless connect would only fail with a vaguer error).
    /// lichargs may use {character}/{port} placeholders filled from this connect.
    /// Genie-started Lich is owned (PID tracked) and stopped on disconnect /
    /// character change; an AlreadyRunning attach is never claimed as owned.
    /// <para>
    /// Lich proxy (Genie 4's own #lc): Genie logs in and Lich, started with
    /// --genie and the instance flags, waits for the key on the instance's
    /// game port. That listener takes one front end and closes, so a Lich
    /// that has already taken a session can't be reattached to.
    /// </para>
    /// </summary>
    /// <returns>True to carry on with the connect; false when it must stop
    /// (the reason has been said in the game window).</returns>
    internal async Task<bool> AutoLaunchLichAsync(ConnectionConfig coreCfg)
    {
        if (_core() is not { } core) return true;   // ConnectAsync already guards the core
        if (!coreCfg.Mode.GoesThroughLich() || !core.Config.LichAutoLaunch) return true;

        // Port and arguments: the headless port with lichargs as given, or for
        // the Lich proxy the instance's game port with --genie and the instance
        // flags added.
        var ownedAction = PlanLichLaunch(coreCfg, core.Config.LichArguments,
                                         out var plan, out var launchKey, out var planError,
                                         lichPath: core.Config.LichPath);
        if (ownedAction is null)
        {
            _gameText.AddSystemLine(planError);
            return false;
        }
        var lichHost = plan.Host;
        var lichPort = plan.Port;
        var lichArgs = plan.Arguments;

        if (ownedAction == Genie.Core.Connection.OwnedLichAction.Reattach
            && _ownedLichProcessId is int reattachPid)
        {
            _gameText.AddSystemLine(
                $"[lich] reattaching to owned process {reattachPid} on {lichHost}:{lichPort}.");
            SyncOwnedLichDebugTail();
        }
        else
        {
            // Owned PID gone (crash / external kill) — drop the stale claim so a
            // fresh Launched outcome can take ownership again. The tail lingers
            // instead of stopping dead: whatever Lich wrote as it died is the most
            // useful thing lichdebug can show here.
            if (_ownedLichProcessId is int stalePid
                && !Genie.Core.Connection.LichLauncher.TryIsProcessAlive(stalePid))
            {
                LingerOwnedLichDebugTail(stalePid);
                _ownedLichProcessId = null;
                _ownedLichProcessStartUtc = null;
                _ownedLichLaunchKey = null;
                _ownedLichArguments = null;
            }

            // EnsureRunningAsync uses ConfigureAwait(false); marshal progress onto
            // the UI thread so GameText.Lines isn't mutated during / across a
            // CollectionChanged (character change races the "disconnected" line).
            var lich = await Genie.Core.Connection.LichLauncher.EnsureRunningAsync(
                lichHost, lichPort,
                core.Config.LichRubyPath, core.Config.LichPath, lichArgs,
                core.Config.LichStartPause,
                progress: msg => Avalonia.Threading.Dispatcher.UIThread.Post(
                    () => _gameText.AddSystemLine(msg)));
            _gameText.AddSystemLine(lich.Message);
            if (lich.Outcome == Genie.Core.Connection.LichLaunchOutcome.Failed)
                return false;   // don't attempt a connect we know can't reach Lich

            // Only claim ownership on a fresh launch, and never overwrite an
            // existing owned PID (AlreadyRunning must not become "ours").
            if (lich.Outcome == Genie.Core.Connection.LichLaunchOutcome.Launched
                && lich.ProcessId is int pid
                && _ownedLichProcessId is null)
            {
                _ownedLichProcessId = pid;
                _ownedLichProcessStartUtc = lich.ProcessStartTimeUtc ?? DateTime.UtcNow;
                _ownedLichLaunchKey = launchKey;
                _ownedLichArguments = lichArgs;   // expanded — the tailer resolves --temp= from these
                SyncOwnedLichDebugTail();
            }
        }

        return true;
    }

    /// <summary>
    /// The launch plan for an auto-launch connect, with the Lich Genie started
    /// earlier settled (<see cref="PrepareOwnedLich"/>). A plan made while a Lich
    /// was listening only attaches, so its arguments are not checked and have no
    /// front-end or instance flags. If settling stopped that Lich (it was started
    /// for another character, or it was a Lich proxy that had had its session)
    /// and it held this connect's port, the launcher will start a new one there,
    /// so the plan is made again as for a port nothing listens on, with the checks
    /// and flags a launch needs. A Lich stopped on another port leaves this
    /// port's listener, and so the attach plan, as they were.
    /// </summary>
    /// <returns>What the caller does next, or null when there is no plan
    /// (<paramref name="error"/> says why).</returns>
    internal Genie.Core.Connection.OwnedLichAction? PlanLichLaunch(
        ConnectionConfig cfg, string? lichArguments,
        out Genie.Core.Connection.LichLaunchPlan plan, out string launchKey, out string error,
        Func<string, int, bool>? isListening = null, string? lichPath = null)
    {
        launchKey = string.Empty;
        if (!Genie.Core.Connection.LichLaunchPlan.TryCreate(cfg, lichArguments, out plan, out error, isListening, lichPath))
            return null;

        // Only a stopped Lich that held this connect's port changes what's
        // listening there. One on another port (a Lich proxy on 11024 while this
        // attaches to a headless Lich on 8000) leaves the attach plan as it is.
        var ownedBefore = _ownedLichProcessId;
        var ownedPortBefore = OwnedLichLaunchPort(_ownedLichLaunchKey);
        var action = PrepareOwnedLich(cfg.Mode, cfg.CharacterName, plan, out launchKey);
        if (ownedBefore is not null && _ownedLichProcessId is null && ownedPortBefore == plan.Port
            && !Genie.Core.Connection.LichLaunchPlan.TryCreate(
                   cfg, lichArguments, out plan, out error, isListening: static (_, _) => false, lichPath))
            return null;
        return action;
    }

    /// <summary>
    /// Before an auto-launch: settle the Lich Genie started earlier, if any.
    /// <list type="bullet">
    ///   <item>Another character or port: it is stopped, so the new Lich can
    ///   bind the port (AlreadyRunning would otherwise leave this window attached
    ///   to the wrong character).</item>
    ///   <item>The same character and port, still alive: a headless Lich is
    ///   reattached to (<see cref="Genie.Core.Connection.OwnedLichAction.Reattach"/>).
    ///   Calling the launcher there could start a <em>second</em> Lich if the
    ///   headless port is briefly not listening (Lich recreates the listener after
    ///   a front end drops) and then take the new PID as owned. A Lich proxy takes
    ///   one front end, so one that has stopped listening is stopped
    ///   (<see cref="Genie.Core.Connection.OwnedLichAction.Replace"/>) and one
    ///   still waiting is used as it is (<see cref="Genie.Core.Connection.OwnedLichAction.Use"/>).</item>
    /// </list>
    /// </summary>
    /// <returns>What the caller does next: reattach, or go through the launcher.</returns>
    internal Genie.Core.Connection.OwnedLichAction PrepareOwnedLich(
        ConnectionMode mode, string? characterName, Genie.Core.Connection.LichLaunchPlan plan, out string launchKey)
    {
        launchKey = OwnedLichLaunchKey(characterName, plan.Port);
        if (_ownedLichProcessId is not null
            && !string.Equals(_ownedLichLaunchKey, launchKey, StringComparison.OrdinalIgnoreCase))
            StopOwnedLich();

        if (_ownedLichProcessId is not int ownedPid
            || !string.Equals(_ownedLichLaunchKey, launchKey, StringComparison.OrdinalIgnoreCase)
            || !Genie.Core.Connection.LichLauncher.TryIsProcessAlive(ownedPid))
            return Genie.Core.Connection.OwnedLichAction.Use;

        var action = Genie.Core.Connection.LichLaunchPlan.ForOwnedLich(
            mode,
            mode == ConnectionMode.LichProxy
                && Genie.Core.Connection.LichLauncher.IsListening(plan.Host, plan.Port));
        if (action == Genie.Core.Connection.OwnedLichAction.Replace)
            StopOwnedLich();
        return action;
    }

    /// <summary>Kill a Lich process Genie auto-launched. No-op when we only attached
    /// to an already-running Lich (<see cref="_ownedLichProcessId"/> null).</summary>
    internal void StopOwnedLich()
    {
        if (_ownedLichProcessId is not int pid) return;
        var startedUtc = _ownedLichProcessStartUtc;
        _ownedLichProcessId = null;
        _ownedLichProcessStartUtc = null;
        _ownedLichLaunchKey = null;
        _ownedLichArguments = null;
        // With the start time: a reused process id is never killed (public #585).
        Genie.Core.Connection.LichLauncher.TryStop(pid, startedUtc, out var message);
        if (!string.IsNullOrEmpty(message))
            _gameText.AddSystemLine(message);
        // Kill first, tail after: Lich logs the FE detach, script shutdown and its
        // disconnect reason on the way out, and those are the lines lichdebug is
        // wanted for. LingerOwnedLichDebugTail keeps reading until the process is
        // actually gone.
        LingerOwnedLichDebugTail(pid);
    }

    /// <summary>
    /// Start or stop mirroring the owned Lich's <c>temp/debug-*.log</c> based on
    /// <c>#config lichdebug</c> and whether we currently own a Lich process.
    /// </summary>
    internal void SyncOwnedLichDebugTail()
    {
        var core = _core();
        if (core is null || !core.Config.LichDebug || _ownedLichProcessId is null)
        {
            StopOwnedLichDebugTail();
            return;
        }

        var notBefore = _ownedLichProcessStartUtc
                        ?? TryGetProcessStartUtc(_ownedLichProcessId.Value)
                        ?? DateTime.UtcNow;
        _ownedLichProcessStartUtc ??= notBefore;

        // Resolve --temp= from the args the owned process was launched with, not the
        // live template: placeholders are already expanded there ({character} in a
        // --temp= path), and a mid-session #config lichargs edit doesn't move where the
        // running Lich writes. Falling back to the template keeps a tail possible if the
        // launch args were never recorded; that value can be malformed (the launcher
        // only validated what it launched), hence the catch.
        string? tempDir;
        try
        {
            tempDir = Genie.Core.Connection.LichDebugLogTailer.ResolveTempDirectory(
                core.Config.LichPath, _ownedLichArguments ?? core.Config.LichArguments);
        }
        catch (FormatException ex)
        {
            _gameText.AddSystemLine($"[lich-debug] {ex.Message} Fix #config lichargs.");
            return;
        }

        if (string.IsNullOrEmpty(tempDir))
        {
            _gameText.AddSystemLine("[lich-debug] cannot resolve Lich temp directory (set #config lichpath).");
            return;
        }

        if (_lichDebugTailer is not null)
            return;   // already tailing this owned session

        var tailer = new Genie.Core.Connection.LichDebugLogTailer();
        _lichDebugTailer = tailer;
        tailer.Start(
            tempDir,
            notBefore,
            onLine: line => Avalonia.Threading.Dispatcher.UIThread.Post(
                () => _gameText.AddSystemLine($"[lich-debug] {line}")),
            onFileBound: path => Avalonia.Threading.Dispatcher.UIThread.Post(
                () => _gameText.AddSystemLine($"[lich-debug] tailing {path}")),
            onIdle: dir => Avalonia.Threading.Dispatcher.UIThread.Post(
                () => _gameText.AddSystemLine(
                    $"[lich-debug] no debug-*.log in {dir} — still watching. If you set a temp " +
                    "directory in #config lichargs, Lich only honours the --temp=PATH form.")));
    }

    /// <summary>Stop the debug tail immediately. For "the user turned lichdebug off" —
    /// a teardown of the Lich process itself should use <see cref="LingerOwnedLichDebugTail"/>
    /// so the shutdown lines still arrive.</summary>
    private void StopOwnedLichDebugTail()
    {
        var tailer = _lichDebugTailer;
        _lichDebugTailer = null;
        try { tailer?.Dispose(); }
        catch { /* best-effort */ }
    }

    /// <summary>
    /// Hand the current tailer off to a background wait that keeps mirroring until
    /// <paramref name="processId"/> exits (plus <see cref="OwnedLichPostExitGrace"/>),
    /// then stops it.
    /// </summary>
    /// <remarks>
    /// The field is cleared up front, so a reconnect that launches a fresh Lich starts
    /// its own tailer immediately instead of waiting on this one — the two read
    /// different files, and the dying session's last lines are the point of the linger.
    /// </remarks>
    private void LingerOwnedLichDebugTail(int processId)
    {
        var tailer = _lichDebugTailer;
        _lichDebugTailer = null;
        if (tailer is null) return;

        _gameText.AddSystemLine(
            "[lich-debug] Lich is shutting down — still mirroring its final lines.");

        _ = Task.Run(async () =>
        {
            try
            {
                await tailer.StopAfterProcessExitAsync(
                    processId, OwnedLichExitWait, OwnedLichPostExitGrace);
            }
            catch { /* best-effort */ }
            finally
            {
                try { tailer.Dispose(); } catch { /* best-effort */ }
            }

            Avalonia.Threading.Dispatcher.UIThread.Post(
                () => _gameText.AddSystemLine("[lich-debug] stopped (Lich exited)."));
        });
    }

    private static DateTime? TryGetProcessStartUtc(int processId)
    {
        try
        {
            using var proc = System.Diagnostics.Process.GetProcessById(processId);
            return proc.StartTime.ToUniversalTime();
        }
        catch
        {
            return null;
        }
    }
}
