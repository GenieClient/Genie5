using System.Reactive.Linq;
using System.Reflection;
using Genie.Core.Aliases;
using Genie.Core.Classes;
using Genie.Core.Commanding;
using Genie.Core.Config;
using Genie.Core.Connection;
using Genie.Core.Diagnostics;
using Genie.Core.Events;
using Genie.Core.Gags;
using Genie.Core.GameState;
using Genie.Core.Highlights;
using Genie.Core.Insights;
using Genie.Core.Macros;
using Genie.Core.Mapper;
using Genie.Core.Parser;
using Genie.Core.Parsing;
using Genie.Core.Presets;
using Genie.Core.Queue;
using Genie.Core.Runtime;
using Genie.Core.Scripting;
using Genie.Core.Shunts;
using Genie.Core.Substitutes;
using Genie.Core.Triggers;
using Genie.Core.Variables;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Genie.Core;

/// <summary>
/// Top-level facade for Genie.Core.
///
/// Usage:
/// <code>
/// var cfg = new ConnectionConfig
/// {
///     Mode            = ConnectionMode.DirectSGE,
///     AccountName     = "myaccount",
///     AccountPassword = "...",
///     CharacterName   = "Tirost",
///     GameCode        = "DR"
/// };
///
/// await using var core = new GenieCore(cfg);
///
/// // Subscribe to game text
/// core.GameEvents.OfType&lt;TextEvent&gt;().Subscribe(e => Console.WriteLine(e.Text));
///
/// // Route user input through the full pipeline
/// core.ProcessInput("north");
///
/// await core.ConnectAsync();
/// </code>
/// </summary>
public sealed class GenieCore : IAsyncDisposable, ICommandHost, Genie.Plugins.IPluginHost
{
    /// <summary>Plugin-API contract version (bumped only on a breaking change
    /// to <see cref="Genie.Plugins.IGeniePlugin"/> / <see cref="Genie.Plugins.IPluginHost"/>).</summary>
    public const int PluginInterfaceVersion = 1;

    /// <summary>
    /// App version string read from the running entry assembly's
    /// <see cref="System.Reflection.AssemblyInformationalVersionAttribute"/>.
    /// The csproj's <c>&lt;InformationalVersion&gt;</c> is the single source of
    /// truth — every UI surface (title bar, Updates dialog, About box, plugin
    /// host's <see cref="Genie.Plugins.IPluginHost.HostVersion"/>) reads back
    /// to here, so a csproj bump propagates everywhere without touching code.
    ///
    /// Strips any <c>+commit-sha</c> suffix the .NET SDK appends when
    /// <c>IncludeSourceRevisionInInformationalVersion</c> is on (false in our
    /// csproj today, but defensive against future toggles).
    ///
    /// Falls back to <c>"(dev)"</c> when the entry assembly is missing the
    /// attribute (unit tests, harness invocations).
    /// </summary>
    public static readonly string HostVersionString = ResolveHostVersion();

    private static string ResolveHostVersion()
    {
        var attr = System.Reflection.Assembly.GetEntryAssembly()?
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>();
        var raw = attr?.InformationalVersion ?? "(dev)";
        var plus = raw.IndexOf('+');
        return plus >= 0 ? raw[..plus] : raw;
    }

    // ── Network / parser layer ─────────────────────────────────────────────────
    // PERSISTENT-CORE NOTE: the connection/parser/state-engine and their event
    // subscriptions are the *per-connection* layer — rebuilt by BuildConnection()
    // on every ConnectAsync(cfg) and torn down by TeardownConnection(). They are
    // therefore mutable (no `readonly`). Everything above the relay subjects (the
    // engines, ScriptEngine, AutoMapper, Plugins, the persistent GameState) lives
    // for the whole app session and is built once in the constructor.
    private GameConnection?    _connection;
    private DrXmlParser?       _parser;
    private GameStateEngine?   _stateEngine;
    private IDisposable?       _parserFeed;
    private IDisposable?       _readEndSub;

    /// <summary>True while a raw chunk from the live connection is being parsed,
    /// so the text lines it yields are fed to scripts as server-read lines
    /// (public #433). Game-loop only.</summary>
    private bool _feedingServerRead;
    private IDisposable?       _settingsInfoSub;
    private IDisposable?       _flagsProbeSub;
    private IDisposable?       _gameHostSub;
    private IDisposable?       _connectedVarSub;
    private IDisposable?       _gameEventSub;
    private IDisposable?       _pluginXmlSub;
    private readonly Plugins.GameStateView _pluginStateView;

    /// <summary>The one persistent game-state snapshot. Lives for the core's whole
    /// life (consumers hold it by reference); <see cref="Models.GameState.Reset"/>
    /// clears it in place at the start of each connect.</summary>
    private readonly Models.GameState _state;

    // ── Relay subjects (stable public-observable identity — the linchpin) ───────
    // The public GameEvents / RawXmlStream / ConnectionState observables are
    // long-lived relays the core owns. Each new per-connection parser/connection
    // is subscribed *into* these relays by BuildConnection(); the inner feed subs
    // are torn down per connect but the relays themselves persist. App-side
    // subscribers (the 12 VM Attach() calls, which have no Detach) subscribe ONCE
    // and survive every reconnect — that's what makes a persistent core possible
    // without re-attaching the UI on each connect.
    private readonly System.Reactive.Subjects.Subject<GameEvent>       _gameEventsRelay = new();
    private readonly System.Reactive.Subjects.Subject<string>          _rawXmlRelay     = new();
    private readonly System.Reactive.Subjects.Subject<ConnectionEvent> _connStateRelay  = new();
    private readonly System.Reactive.Subjects.Subject<string>          _sentRelay       = new();
    private IDisposable? _gameEventsRelaySub;
    private IDisposable? _rawXmlRelaySub;
    private IDisposable? _connStateRelaySub;
    private IDisposable? _sentRelaySub;

    // ── Game loop (#251 — docs/internal/GAME_THREAD_DESIGN.md) ────────────────
    /// <summary>The dedicated game thread. Null when <c>#config gamethread off</c>
    /// (the escape hatch) — then the pipeline runs inline on whatever thread the
    /// read loop resumes on (the legacy UI-thread behavior) and the App host
    /// retains its DispatcherTimer pump. Core-lifetime, like the old heartbeat.</summary>
    private readonly GameLoop? _loop;
    private IDisposable? _heartbeat;

    /// <summary>True when the #251 game thread is active. The App host reads
    /// this to skip its legacy DispatcherTimer script pump (the core owns
    /// <see cref="ScriptEngine.ScheduleTick"/> and the 100 ms heartbeat when
    /// the loop exists).</summary>
    public bool GameThreadEnabled => _loop is not null;

    /// <summary>Raised (from a watchdog thread, NOT the UI or game thread) when
    /// one game-loop work item has run longer than <see cref="GameLoop.StallThreshold"/>
    /// — i.e. the game pipeline is wedged in a single statement. The UI stays
    /// alive and should tell the user (and offer #stopall, which posts and takes
    /// effect the moment the wedge ends). At most once per wedged item.</summary>
    public event Action<TimeSpan>? PipelineStalled;

    /// <summary>Run <paramref name="work"/> on the game loop: post when called
    /// from any other thread, invoke inline when already on the loop (or when
    /// the loop is off). Inline-on-loop keeps synchronous re-entrancy semantics
    /// (#parse, trigger feedback) intact.</summary>
    private void RunOnLoop(Action work)
    {
        if (_loop is { IsOnLoop: false } loop) loop.Post(work);
        else work();
    }

    /// <summary>Post a programmatic command line into the command pipeline on
    /// the game thread — the App-side entry point for everything that used to
    /// call <c>Commands.ProcessInput</c> directly from the UI (menu items,
    /// Script Bar chips, mapper walk verbs, Esc's #stopall). Fire-and-forget:
    /// feedback arrives via the echo events, exactly as before.</summary>
    public void PostCommand(string command)
        => RunOnLoop(() => Commands.ProcessInput(command));

    /// <summary>
    /// <see cref="PostCommand"/>, naming what produced the line so
    /// <c>#config tracesends</c> can attribute it (public #306). Used by the
    /// origins that are not ordinary typed input — a macro keypress, a mapper
    /// walk verb — where "which subsystem sent this" is the whole question when
    /// a command the user never typed reaches the game.
    /// </summary>
    public void PostCommand(string command, string origin)
        => RunOnLoop(() =>
        {
            using var _ = Commands.PushOrigin(origin);
            Commands.ProcessInput(command);
        });

    /// <summary>Feed a synthetic protocol line to running scripts' matchers on
    /// the game thread — the automapper's <c>YOU HAVE ARRIVED!</c> /
    /// <c>AUTOMAPPER MOVEMENT FAILED</c> signals (AutoWalkService), which
    /// matchwait-driven scripts (travel.cmd, hunt.cmd) block on.</summary>
    public void PostScriptGameLine(string line)
        => RunOnLoop(() => Scripts.OnGameLine(line));

    // ── Configuration / runtime ────────────────────────────────────────────────
    private readonly LocalDirectoryService _localDir;

    // Stored at construction so BuildConnection() can (re)build the per-connection
    // layer on each connect: the logger factory makes new GameConnection/parser/
    // state-engine loggers.
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>Loaded configuration. Survives across sessions.</summary>
    public GenieConfig Config { get; }

    /// <summary>Set by the App host (public #257): it performs the entire
    /// two-layer rule load (global + profile, .json + .cfg, Character-over-
    /// Global) itself, so <see cref="ConnectAsync"/> must skip its own
    /// profile-dir .cfg auto-load — that replay clears each engine and would
    /// wipe the layered Global rules. Headless hosts leave this false.</summary>
    public bool HostOwnsRuleLoad { get; set; }

    /// <summary>The #156 dialog capture journal — lazily created against
    /// <see cref="GenieConfig.LogDir"/> on the first dialog event.</summary>
    private Dialogs.DialogJournal? _dialogJournal;

    /// <summary>Session inventory of server dialogs (#156 Phase 0c) —
    /// backs <c>#dialogs list</c> / <c>#dialogs report</c>.</summary>
    private readonly Dialogs.DialogSessionTracker _dialogTracker = new();

    /// <summary>Live state of every server-driven dialog DR has described
    /// (#156 Phase 1). Bespoke surfaces (injuries panel, vitals bar) are
    /// excluded by the engine, so this holds only what a generic renderer
    /// owns.</summary>
    public Dialogs.ServerDialogEngine ServerDialogs { get; } = new();

    /// <summary>Per-profile decisions about where each server dialog renders
    /// (#156 Phase 1). Loaded from the connected profile's
    /// <c>dialogmappings.json</c>; the host writes through
    /// <see cref="SaveDialogMappings"/> after the chooser or settings grid
    /// changes one.</summary>
    public Dialogs.ServerDialogMappings DialogMappings { get; } = new();

    /// <summary>Per-window logging (public #270, Genie 4 Window Logger parity):
    /// rules loaded from the connected profile's <c>windowlog.json</c>, fed every
    /// displayed stream line from <see cref="ProcessGameTextEvent"/>. Buffered
    /// and written off the game thread; closed at disconnect.</summary>
    public WindowLogging.WindowLogSink WindowLogs { get; }

    /// <summary>Healing panel settings — per-spell mana and prep-to-cast wait
    /// (public #263). Loaded from the connected profile's <c>healing.json</c>;
    /// the host writes through <see cref="SaveHealingSettings"/>.</summary>
    public Health.HealingSettings Healing { get; } = new();

    // ── Command pipeline ───────────────────────────────────────────────────────
    private readonly CommandQueue _commandQueue;
    private readonly EventQueue   _eventQueue;

    /// <summary>Input router: alias expansion, separator split, #cmd dispatch, game send.</summary>
    public CommandEngine Commands { get; }

    // ── Rule engines ───────────────────────────────────────────────────────────
    public ClassEngine         Classes        { get; }
    public VariableEngine      Variables      { get; }
    public AliasEngine         Aliases        { get; }
    public TriggerEngineFinal  Triggers       { get; }
    public HighlightEngine     Highlights     { get; }
    public NameHighlightEngine NameHighlights { get; }
    public PresetEngine        Presets        { get; }
    public SubstituteEngine    Substitutes    { get; }
    public GagEngine           Gags           { get; }
    /// <summary><c>#shunt</c> rules (public #248) — consulted by the display
    /// layer after substitutes and gags.</summary>
    public ShuntEngine         Shunts         { get; }
    public MacroEngine         Macros         { get; }
    public AutoMapperEngine    AutoMapper     { get; }

    /// <summary>Live per-stage timing for the performance overlay. Collection is
    /// gated by <see cref="Diagnostics.PipelineMetrics.Enabled"/> (off until the
    /// overlay is shown); regex match-timeouts are always counted.</summary>
    public Diagnostics.PipelineMetrics Metrics { get; } = new();

    /// <summary>Loaded plugins. Phase 1 = in-process registration; the DLL
    /// loader bolts discovery onto this same manager.</summary>
    public Plugins.PluginManager Plugins      { get; }

    // ── Mapper ────────────────────────────────────────────────────────────────
    // AutoMapperEngine itself is persistent (built once); the adapter that feeds
    // it from the live parser/state is per-connection (rebuilt by BuildConnection).
    private MapperGameStateAdapter? _mapperAdapter;

    /// <summary>
    /// JSON load/save for <see cref="MapZone"/>. Exposed so the UI layer can
    /// list, load, save, and merge zones — including pulling refreshes from
    /// the public GenieClient/Maps repo via a
    /// <see cref="Update.Updaters.MapsUpdater"/> constructed against this
    /// repository and the user's chosen Maps dir.
    /// </summary>
    public MapZoneRepository  ZoneRepository { get; } = new();

    // ── Scripting ──────────────────────────────────────────────────────────────
    private readonly TypeAheadSession _typeAhead;
    // ScriptGlobalsSync mirrors live game state → script globals; it binds to the
    // per-connection parser + identity, so it is rebuilt per connect.
    private ScriptGlobalsSync? _globalsSync;
    // Skill-history recorder (Analytics) — bound to the per-connection character
    // identity + connection state, so it is rebuilt per connect like _globalsSync.
    private Analytics.SkillHistoryRecorder? _skillHistory;
    private readonly Diagnostics.LiveAudit _liveAudit;

    /// <summary>Set when a room-defining event arrives (NavEvent or the
    /// room-title component); consumed on the next prompt to unblock the script
    /// <c>move</c> command. Coalescing to the prompt lets uid-less "(**)" rooms —
    /// which emit no NavEvent — still wake a paused move (PR #92). Reset per
    /// connect (the persistent core keeps this field across reconnect).</summary>
    private bool _roomChangedSincePrompt;

    /// <summary>.cmd script runner. Includes built-in EXP and info trackers.</summary>
    public ScriptEngine Scripts { get; }

    // ── Public observables (stable surface, relay-backed) ───────────────────────
    // These return the persistent relay subjects (see above), NOT the per-connection
    // parser/connection directly — so a subscription taken once survives reconnect.

    /// <summary>Typed game events (TextEvent, ProgressBarEvent, RoundTimeEvent, …).</summary>
    public IObservable<GameEvent>       GameEvents      => _gameEventsRelay;

    /// <summary>Test-only seam: pushes an event onto <see cref="GameEvents"/>
    /// without a live connection. Internal — visible to Genie.Core.Tests and
    /// Genie.App.Tests via <see cref="System.Runtime.CompilerServices.InternalsVisibleToAttribute"/>
    /// (see AssemblyInfo.cs / Genie.Core.csproj) so VM Attach() tests can drive
    /// the real subscribe callback instead of reflecting into the private relay.</summary>
    internal void PublishGameEventForTests(GameEvent e) => _gameEventsRelay.OnNext(e);

    /// <summary>Raw XML stream — subscribe for logging, recording, or custom processing.</summary>
    public IObservable<string>          RawXmlStream    => _rawXmlRelay;

    /// <summary>Commands actually written to the socket, in wire order — the
    /// outbound twin of <see cref="RawXmlStream"/>. Survives reconnects like
    /// the other relays. Subscribe to attribute a server reply to the command
    /// that caused it, including sends the client made on its own.</summary>
    public IObservable<string>          SentCommands    => _sentRelay;

    /// <summary>Connection lifecycle events.</summary>
    public IObservable<ConnectionEvent> ConnectionState => _connStateRelay;

    /// <summary>The active skill-history recorder (Analytics window's data
    /// source), or null when recording isn't active for this connection —
    /// analytics off at connect, no character identity (LIST mode), or a
    /// replay session without <c>#config analyticsreplay on</c>.</summary>
    public Analytics.SkillHistoryRecorder? SkillHistory => _skillHistory;

    /// <summary>Session Insights: the deterministic
    /// advisor tier — typed session facts + built-in detectors, advisory only,
    /// local only. Persistent across reconnects; reset on a
    /// character switch. The App's Insights panel reads
    /// <see cref="InsightsEngine.Snapshot"/> and subscribes to its
    /// change events.</summary>
    public InsightsEngine Insights { get; }

    private IDisposable? _insightsEventsSub;
    private IDisposable? _insightsSentSub;

    /// <summary>Mirror a new Session Insights finding into the main window as
    /// a gaggable, class-gated <c>[advisor]</c> one-liner. The
    /// class is re-ensured on every line because a character switch clears the
    /// ClassEngine and an unknown class reads inactive.</summary>
    private void EchoAdvisorFinding(InsightFinding finding)
    {
        if (!Classes.Ensure("advisor", defaultActive: true)) return;
        var line = $"[advisor] {finding.Title}";
        if (Gags.ShouldGag(line)) return;
        RaiseEchoLine(line, EchoKind.Advisor);
    }

    // ── Type-ahead (UI counter) ─────────────────────────────────────────────
    /// <summary>Commands sent to the game awaiting a prompt — the live
    /// type-ahead buffer occupancy shown by the command-bar counter.</summary>
    public int TypeAheadInFlight => _typeAhead.InFlight;
    /// <summary>The current type-ahead cap (1 free / 2 premium / 3 +LTB, or the
    /// server-calibrated value).</summary>
    public int TypeAheadLimit    => _typeAhead.Limit;
    /// <summary>Raised when <see cref="TypeAheadInFlight"/> or
    /// <see cref="TypeAheadLimit"/> changes. May fire off the UI thread.</summary>
    public event Action? TypeAheadChanged
    {
        add    => _typeAhead.Changed += value;
        remove => _typeAhead.Changed -= value;
    }

    /// <summary>
    /// Genie 4's disconnect-verb rule (<c>Game.SendText</c>, which every send went
    /// through): a command starting with <c>qui</c> or <c>exi</c>, any case, ends
    /// the session on purpose, so the drop that follows must not auto-reconnect.
    /// Leading spaces are ignored. The App checks each of <see cref="SentCommands"/>
    /// with it (#419).
    /// </summary>
    public static bool IsDisconnectVerb(string command)
    {
        var t = command.AsSpan().TrimStart();
        return t.StartsWith("qui", StringComparison.OrdinalIgnoreCase)
            || t.StartsWith("exi", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Timed connect-progress sink (TLS attempt, per-step SGE timings,
    /// fallback, game-server connect) surfaced to the game window so a stall can
    /// be isolated to an exact step. Set once by the host; persisted on the core
    /// and applied to each per-connection <see cref="GameConnection"/> as it's
    /// built (the connection doesn't exist until the first connect).</summary>
    private Action<string>? _connectionDiag;
    public Action<string>? ConnectionDiag
    {
        get => _connectionDiag;
        set { _connectionDiag = value; if (_connection is not null) _connection.Diag = value; }
    }

    /// <summary>When <c>true</c>, the granular per-step SGE marks are emitted to
    /// <see cref="ConnectionDiag"/> alongside the always-on high-level status
    /// lines. Driven by <c>#config conndebug</c>; set by the host. Persisted on the
    /// core and applied to each per-connection connection as it's built.</summary>
    private bool _connectionVerboseDiag;
    public bool ConnectionVerboseDiag
    {
        get => _connectionVerboseDiag;
        set { _connectionVerboseDiag = value; if (_connection is not null) _connection.VerboseDiag = value; }
    }

    /// <summary>Current live game state snapshot. One persistent instance for the
    /// core's life (reset in place per connect), so consumers can hold it by ref.</summary>
    public Models.GameState             State           => _state;

    /// <summary>Resolved per-character profile directory chosen at construction time.</summary>
    public string                       ProfileDirectory { get; private set; } = string.Empty;

    // ── UI echo hooks ──────────────────────────────────────────────────────────

    /// <summary>
    /// Raised by <c>#echo</c>, scripts, and internal command handlers.
    /// UI subscribes to display text in the main game window.
    /// </summary>
    public event Action<string>?                   EchoLine;

    /// <summary>
    /// Raised for every script-originated line — the single "this came from a
    /// script" signal. Covers anything the <see cref="ScriptEngine"/> emits via
    /// its echo channel (<c>[script]</c> status lines, <c>[dbg:N]</c> traces,
    /// <c>echo</c>/<c>#echo</c> output, abort messages) AND the game commands a
    /// script issues. The main game window classifies these as Script lines
    /// (governed by the "Script Lines" filter); the Scripts panel uses the same
    /// stream for its scrollback. Distinct from <see cref="EchoLine"/>, which
    /// carries user-typed command echoes and system diagnostics.
    /// </summary>
    public event Action<string>?                   ScriptOutputLine;

    /// <summary>
    /// Every line raised on <see cref="EchoLine"/> or <see cref="ScriptOutputLine"/>,
    /// with what produced it (public #406), so the game window can colour it
    /// with the matching Genie 4 preset: <c>inputuser</c> for a typed command,
    /// <c>inputother</c> for a command a script sent, <c>scriptecho</c> for script
    /// output and Genie's own messages. Fires right after the untyped event,
    /// with the same (plugin-processed) text.
    /// </summary>
    public event Action<string, EchoKind>?         ClassifiedEchoLine;

    /// <summary>
    /// Raised by directed <c>#echo &gt;window #color</c>. Args: (text, windowName?, hexColor?).
    /// Null window/color means fall back to main window / default colour.
    /// </summary>
    public event Action<string, string?, string?>? EchoToWindow;

    /// <summary>
    /// Raised by <c>#echo</c> with a colour and/or <c>mono</c> flag but no
    /// <c>&gt;window</c> redirect — a styled line for the <em>main</em> game
    /// window. Args: (text, colour?, mono). Colour is a named colour or
    /// <c>#rrggbb</c> (null = default echo colour); mono = monospaced font.
    /// </summary>
    public event Action<string, string?, bool>? EchoStyledLine;

    // ── Echo funnels ─────────────────────────────────────────────────────────
    private long _lastSendFailureTicks;

    /// <summary>
    /// Fire-and-forget send for the two paths that cannot await: typed input and
    /// a script's <c>put</c>. With no connection the line is dropped, by design
    /// (issue #88: a script runs offline and its sends resume when a connection
    /// exists). Any other failure used to end as an unobserved task fault: the
    /// command never reached the game and nothing said so. It now shows as
    /// <c>[genie] send failed: …</c> (public #585), at most once a second so a
    /// script looping on a dead link cannot flood the window.
    /// </summary>
    private void SendAndReport(string text)
    {
        if (_connection is not { } conn) return;

        Task send;
        try { send = conn.SendCommandAsync(text); }
        catch (Exception ex) { ReportSendFailure(text, ex); return; }

        if (send.IsCompletedSuccessfully) return;
        _ = send.ContinueWith(
            static (t, state) =>
            {
                var (core, line) = ((GenieCore, string))state!;
                core.ReportSendFailure(line, t.Exception!.GetBaseException());
            },
            (this, text),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void ReportSendFailure(string text, Exception ex)
    {
        // The designed offline case: a connection object with no live link
        // (between reconnect attempts, or torn down under the send).
        if (ex is Genie.Core.Connection.NotConnectedException) return;

        (_pipelineLog ??= _loggerFactory.CreateLogger("Genie.Core.Pipeline"))
            .LogWarning(ex, "Send failed: {Command}", text);

        var now  = Environment.TickCount64;
        var last = Interlocked.Read(ref _lastSendFailureTicks);
        if (last != 0 && now - last < 1000) return;
        if (Interlocked.CompareExchange(ref _lastSendFailureTicks, now == 0 ? 1 : now, last) != last) return;

        var line = $"[genie] send failed: '{text.Trim()}' did not reach the game ({ex.Message})";
        RunOnLoop(() => RaiseEchoLine(line));
    }

    // Every echoed display line runs through the plugin chain (OnEcho) before
    // its event fires — a deliberate Genie 5 extension (Genie 4 never ran
    // echoes through ParseText). A plugin can rewrite the line or gag it
    // (null return suppresses the event). Plugin echoes emitted from inside
    // OnEcho pass through undispatched (PluginManager re-entrancy guard).

    private void RaiseEchoLine(string text, EchoKind kind = EchoKind.Message)
    {
        var t = Plugins is null ? text : Plugins.DispatchEcho(text, "main");
        if (t is null) return;
        EchoLine?.Invoke(t);
        ClassifiedEchoLine?.Invoke(t, kind);
    }

    // ── Pipeline fault containment (2026-08-31 stability review) ─────────────────────────────
    // The per-line pipeline runs inline on one thread with every consumer chained
    // off two Subjects, and Subject dispatch does not isolate subscribers. Before
    // this, one throwing consumer skipped every later one — the UI relay included,
    // so the player's game text just stopped — and with the game loop off it
    // escaped into the read loop and disconnected the session outright.
    //
    // Containment is applied two ways: PipelineContainment.Contained() guards every
    // subscriber of the two hot streams (including the four engines that subscribe
    // inside their own constructors), and Guard() below wraps the individual legs
    // of ProcessGameTextEvent so a bad trigger or script cannot starve the relay
    // that displays the line.

    private ILogger? _pipelineLog;

    /// <summary>Distinct faults already echoed this session. A consumer that throws
    /// on a common line throws on EVERY such line, so the window is told once per
    /// distinct fault and the rest go to the log — the containment must not become
    /// its own flood. Capped so a fault whose message varies per line (an index or
    /// a name in the text) cannot grow this without bound.</summary>
    private readonly HashSet<string> _reportedFaults = new(StringComparer.Ordinal);
    private const int MaxDistinctFaultEchoes = 16;

    /// <summary>Log a contained pipeline fault and, the first time each distinct one
    /// is seen, say so in the game window. Never throws.</summary>
    private void ReportPipelineFault(string stage, Exception ex)
    {
        try
        {
            (_pipelineLog ??= _loggerFactory.CreateLogger("Genie.Core.Pipeline"))
                .LogError(ex, "Contained pipeline fault in {Stage}", stage);

            bool first;
            lock (_reportedFaults)
            {
                first = _reportedFaults.Count < MaxDistinctFaultEchoes
                     && _reportedFaults.Add($"{stage}|{ex.GetType().Name}|{ex.Message}");
            }

            if (first)
                RaiseEchoLine(
                    $"[genie] {stage} error contained — {ex.GetType().Name}: {ex.Message}. "
                    + "That line was dropped for this one consumer; the session is unaffected. "
                    + "Repeats of this fault go to the log only.");
        }
        catch { /* the fault reporter must never fault */ }
    }

    /// <summary>Run one pipeline leg with its fault contained, so the legs after it
    /// — above all the relay that puts the line on screen — still run.</summary>
    private void Guard(string stage, Action leg)
    {
        try { leg(); }
        catch (Exception ex) { ReportPipelineFault(stage, ex); }
    }

    private void RaiseScriptOutput(string text, EchoKind kind = EchoKind.ScriptEcho)
    {
        var t = Plugins is null ? text : Plugins.DispatchEcho(text, "main");
        if (t is null) return;
        ScriptOutputLine?.Invoke(t);
        ClassifiedEchoLine?.Invoke(t, kind);
    }

    private void RaiseEchoToWindow(string text, string? window, string? color)
    {
        if (IsPhantomVarWindow(window, "#echo")) window = null;   // → main, not a phantom panel
        var t = Plugins is null ? text : Plugins.DispatchEcho(text, string.IsNullOrEmpty(window) ? "main" : window!);
        if (t is not null) EchoToWindow?.Invoke(t, window, color);
    }

    // ── Phantom-window guard (directed-echo to an unresolved variable) ────────
    // A resolved #echo/#link/#clear/#window target that still contains '$' is an
    // unresolved script variable: Genie substitutes every DEFINED $var, so a
    // surviving '$' means the name was undefined or mistyped (e.g. '>$Log' for
    // '>Log'). Genie 4 dropped such directed echoes silently — an unknown window
    // fell through both AddText branches in FormMain.ClassCommand_EchoText, so the
    // text was discarded. Genie 5's dock factory would instead manufacture a
    // phantom '$Log' window (GetOrCreatePluginWindow). We route the text to the
    // main window (never eat it, per the App's directed-echo contract) and warn
    // ONCE per bad name so the typo is visible and fixable, without breaking the
    // legitimate custom-window feature (real names like ExpMods/Data still work).
    private readonly HashSet<string> _warnedVarWindows = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>True when a resolved window target still holds an unresolved
    /// variable (contains '$'). No legitimate window is named with a '$'; a
    /// surviving one means variable substitution found no such <c>$var</c>.</summary>
    public static bool IsUnresolvedVarWindow(string? window)
        => !string.IsNullOrEmpty(window) && window.IndexOf('$') >= 0;

    /// <summary>If <paramref name="window"/> is an unresolved-variable target,
    /// warn once (naming the likely intended <c>&gt;name</c>) and return true so
    /// the caller drops the phantom target. False for normal windows.</summary>
    private bool IsPhantomVarWindow(string? window, string context)
    {
        if (!IsUnresolvedVarWindow(window)) return false;
        var name = window!.Trim();
        if (_warnedVarWindows.Add(name))
            RaiseEchoLine(
                $"[genie] {context} >{name}: '{name}' is an unresolved variable " +
                $"(did you mean '>{name.TrimStart('$')}'?). Declare custom windows with '#window add'.");
        return true;
    }

    private void RaiseEchoStyled(string text, string? color, bool mono)
    {
        var t = Plugins is null ? text : Plugins.DispatchEcho(text, "main");
        if (t is not null) EchoStyledLine?.Invoke(t, color, mono);
    }

    /// <summary>
    /// Raised by <c>#link</c> (Genie 4 clickable menu link). Args: (text,
    /// command, window?). The App renders <c>text</c> as a clickable link in the
    /// target window (null = main); clicking runs <c>command</c> through
    /// <see cref="ProcessInput"/>.
    /// </summary>
    public event Action<string, string, string?>? EchoLinkLine;

    /// <summary>
    /// Raised by <c>#img</c> / <c>#image</c> (public #361) with a parsed,
    /// file-validated request. The App decodes and draws the picture (Core stays
    /// UI-free); console / headless builds have no subscriber and drop it.
    /// </summary>
    public event Action<ImageRequest>? EchoImageLine;

    /// <summary>
    /// Raised by <c>#clear [&gt;window]</c>. Arg is the target window name, or
    /// null for the main game window. The App empties the matching panel.
    /// </summary>
    public event Action<string?>? ClearWindow;

    /// <summary>
    /// Raised by <c>#window &lt;sub&gt; "name"</c> (Genie 4 named-window
    /// lifecycle). Args: (sub-command, window name). The App creates / shows /
    /// hides / clears the matching dock panel.
    /// </summary>
    public event Action<string, string>? WindowCommandRequested;

    // ── Constructor ────────────────────────────────────────────────────────────

    public GenieCore(
        string?         dataDirectoryOverride = null,
        ILoggerFactory? loggerFactory = null,
        bool?           gameThreadOverride = null)
    {
        _loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;

        // ── Config (data root fixed for the whole app session) ─────────────────
        // The root is the discovered AppData/portable location, or an explicit
        // override taken from the startup/first profile. It is NOT repointed per
        // connect — a later connect to a profile with a different data directory
        // warns (App-side) rather than relocating everything live.
        _localDir = new LocalDirectoryService("Genie5", AppContext.BaseDirectory);
        if (!string.IsNullOrWhiteSpace(dataDirectoryOverride))
            _localDir.UseExplicitRoot(dataDirectoryOverride);

        Config = new GenieConfig(_localDir);
        Config.Load();

        // ── Game loop (#251) ───────────────────────────────────────────────────
        // Created before anything that posts to it; lives for the core's whole
        // life (spanning reconnects). `#config gamethread off` restores the
        // legacy inline/UI-thread pipeline at the next app launch.
        // gameThreadOverride bypasses the config: unit tests pass false so the
        // pipeline stays inline/deterministic on the test thread.
        if (gameThreadOverride ?? Config.GameThread)
        {
            _loop = new GameLoop();
            _loop.ItemFailed = ex =>
                RaiseEchoLine($"[genie] game-pipeline error (contained): {ex.Message}");
            _loop.Stalled += elapsed => PipelineStalled?.Invoke(elapsed);
        }

        // ── Persistent game state ───────────────────────────────────────────────
        // One instance for the core's whole life: the plugin state view, the script
        // globals mirror, the mapper adapter and AutoMapper.Skills all hold it by
        // reference, so each connect clears it in place (State.Reset) — never
        // replaces it — and those consumers keep working across reconnect.
        _state = new Models.GameState();

        // Plugin layer — read-only state view + manager (this GenieCore is the
        // IPluginHost). The view wraps the persistent state, so it survives reconnect.
        _pluginStateView = new Plugins.GameStateView(_state);
        Plugins          = new Plugins.PluginManager(this);
        // The Spell Timer, Experience and Time Tracker trackers are built in to
        // Core (Genie.Core/Extensions/Builtin), registered on the ScriptEngine's
        // ExtensionManager. The PluginManager handles only external DLL plugins
        // (e.g. InventoryView) loaded from {AppData}/Genie5/Plugins on connect.

        // Route caught regex match-timeouts (from the trigger/highlight/
        // substitute/gag safety layer) into the metrics collector so the overlay
        // can surface a per-component timeout count.
        RegexSafety.TimeoutSink = Metrics.RecordTimeout;

        // ── Command pipeline ───────────────────────────────────────────────────
        _commandQueue = new CommandQueue();
        _eventQueue   = new EventQueue();
        Commands      = new CommandEngine(Config, _commandQueue, _eventQueue, this);

        // ── Rule engines (dependency order: ClassEngine first) ─────────────────
        Classes    = new ClassEngine();
        Commands.Classes = Classes;        // wire #class command → engine
        Variables  = new VariableEngine(Commands);
        Commands.Variables = Variables;    // wire #var command → engine
        // #var / #tvar / #math / #unvar changes reach plugins (public #581).
        Commands.VariableChanged = (name, value) => Plugins.DispatchVariableChanged(name, value);
        Aliases    = new AliasEngine(Commands);
        Aliases.Classes  = Classes;        // class-scope filter (Genie 4 parity)
        Commands.Aliases = Aliases;        // wire #alias command + bare-input expansion

        Triggers       = new TriggerEngineFinal(this, Commands);
        Triggers.Classes = Classes;
        Commands.Triggers = Triggers;        // wire #trigger command → engine

        Highlights     = new HighlightEngine();
        Highlights.Classes = Classes;
        Commands.Highlights = Highlights;    // wire #highlight command → engine

        NameHighlights = new NameHighlightEngine();
        Commands.Names = NameHighlights;     // wire #names command → engine

        Presets = new PresetEngine();   // seeded with Wrayth defaults
        Commands.Presets = Presets;     // wire #preset command → engine

        Substitutes    = new SubstituteEngine();
        Substitutes.Classes = Classes;
        Commands.Substitutes = Substitutes;  // wire #substitute command → engine
        Commands.DialogTracker = _dialogTracker;   // wire #dialogs → session inventory (#156)

        // Per-window logs (public #270). Warnings arrive on the flush thread and
        // are posted to the loop so they echo in order with everything else.
        WindowLogs = new WindowLogging.WindowLogSink(
            new WindowLogging.WindowLogRules(), () => Config.LogDir);
        WindowLogs.Warning += msg => RunOnLoop(() => RaiseEchoLine(msg));
        Commands.WindowLogs = WindowLogs;          // wire #windowlog → rules + sink

        Gags           = new GagEngine();
        Gags.Classes   = Classes;
        Commands.Gags = Gags;                // wire #gag command → engine

        Shunts          = new ShuntEngine();
        Shunts.Classes  = Classes;
        Commands.Shunts = Shunts;            // wire #shunt command → engine (public #248)

        Macros = new MacroEngine();
        Macros.Classes  = Classes;           // class-scope filter (Genie 4 parity)
        Commands.Macros = Macros;            // wire #macro command → engine

        // ── Mapper ─────────────────────────────────────────────────────────────
        // Start with an empty zone; the user opts in to auto-mapping via the UI
        // (IsEnabled = false by default = lookup-only mode).
        AutoMapper     = new AutoMapperEngine(new MapZone { Name = "(unsaved)" });
        // The adapter that feeds AutoMapper from the live parser/state is built
        // per connect (BuildConnection); the engine itself persists.

        // Skill-weighted pathfinding: hand the engine a reference to the
        // live SkillStore so FindPath can filter out exits the character
        // can't take. LiveSkills is a member of the persistent state, so this
        // reference stays valid forever.
        AutoMapper.Skills = _state.LiveSkills;
        // CharacterClass + CharacterLevel are deliberately NOT set here. Setting
        // them once at construction would freeze them at the app-start values
        // (guild Unknown, circle 0), so class/level-gated exits would never
        // enforce (#95). They're refreshed from live state in SyncMapperGlobals
        // (runs once at build, then on every room change) once the parser has
        // seen the guild and `info` has filled in the circle.

        // ── Scripting ──────────────────────────────────────────────────────────
        _typeAhead = new TypeAheadSession();
        // All script-originated output flows through ScriptOutputLine — the
        // single "this came from a script" signal the UI uses to classify a
        // line as a Script line (governed by the "Script Lines" filter):
        //   • echo callback — "[script] X started/done", "[dbg:N]" traces,
        //     `echo`/`#echo` output, abort messages;
        //   • sendCommand   — the actual game commands a script issues
        //     (`put north`, …), so they're visible/toggleable as script
        //     activity (Genie 4 surfaces script-sent commands too).
        // Routed to ScriptOutputLine ONLY (not EchoLine) so the game window
        // shows each script line once; EchoLine is reserved for user-typed
        // command echoes and system diagnostics. The Scripts panel also reads
        // ScriptOutputLine for its own scrollback.
        // The send/echo delegates are wrapped in RunOnLoop: .cmd ticks already
        // run on the game loop (inline invoke), but .js scripts call them from
        // their own threads — posting marshals those host calls onto the loop,
        // which fixes the pre-existing JS-thread races for free (non-atomic
        // TypeAheadSession._inFlight, PluginManager.DispatchEcho concurrency).
        Scripts    = new ScriptEngine(
            scriptsDir:    Config.ScriptDir,
            typeAhead:     _typeAhead,
            sendCommand:   cmd => RunOnLoop(() =>
                           {
                               // Genie 4 command-bar directives (#348). Scripts
                               // do NOT pass through SendToGame — this delegate
                               // is their sink — and Genie 4 gates the directive
                               // for every origin, script `put` included. Handled
                               // here rather than at each `_sendCommand` call
                               // site, which is the same reason the mycommandchar
                               // mirror notes this delegate covers them all.
                               if (Commanding.CommandBarDirective.TryParse(cmd, out var scriptDirective))
                               {
                                   CommandBarRequested?.Invoke(scriptDirective);
                                   return;
                               }
                               cmd = Commanding.CommandBarDirective.Unescape(cmd, Config?.SeparatorChar ?? ';');

                               if (Config?.TraceSends == true)
                                   RaiseEchoLine($"[send:script] {cmd}");

                               RaiseScriptOutput(cmd, EchoKind.ScriptCommand);
                               _typeAhead.NotifySent();
                               // The mapper must see script sends exactly as it sees
                               // SendToGame's (below, :1508). It keeps the LAST sent
                               // move pending until the next room block, and a refused
                               // move ("You can't go there.") emits no room block, so
                               // only a later send can clear it. Live 2026-09-26: a typed
                               // `up` the game refused stayed pending while
                               // automapper.cmd's `climb massive stairway` (this sink)
                               // moved the player; the arrival was attributed to `up`
                               // and auto-create wrote a phantom up/down arc pair
                               // between the two rooms.
                               AutoMapper.OnCommandSent(cmd);
                               // Genie 4 $lastcommand is set in Game.SendText, which
                               // every outgoing line goes through, script `put`
                               // included (public #577). This sink bypasses
                               // SendToGame, so set it here too: `#send 5
                               // $lastcommand` after a web must retry what the
                               // script sent, not the player's last typed line.
                               // Lines that never reach the game (directives above,
                               // mycommandchar lines the engine keeps local) don't
                               // get this far.
                               if (Scripts is { } engine) engine.Globals["lastcommand"] = cmd;
                               // Offline (no live connection) the game-bound send is
                               // dropped — a script can still run, set variables,
                               // toggle trigger classes and #connect (issue #88).
                               // Sends resume the moment a connection exists.
                               SendAndReport(cmd);
                           }),
            echo:          msg => RunOnLoop(() => RaiseScriptOutput(msg)),
            handleHashCmd: cmd => RunOnLoop(() =>
            {
                // Named, so a script's # command is never taken for typed input,
                // even inline inside a typed dispatch (gamethread off).
                using var _ = Commands.PushOrigin("script");
                Commands.ProcessInput(cmd, interactive: false);
            }),
            injectGameLine: line => RunOnLoop(() => InjectParsedLine(line)));

        // $globals in substitute replacement text, resolved at match time
        // (public #246). Same expansion typed input and trigger actions use, so
        // $charactername means one thing across the whole client. Wired HERE
        // rather than beside the engine's other wiring because it captures
        // Scripts, which does not exist until the line above.
        Substitutes.ExpandVariables = Scripts.ExpandGlobalVars;

        // Script-issued `/commands` get the same client-side offer as typed
        // input: built-in extensions first (the engine calls
        // Extensions.DispatchSlashCommand itself), then external plugins here.
        // Without this leg a Genie 4 plugin's commands worked when typed but
        // leaked to the game when a .cmd script issued them, so every dependent
        // legacy script had to be rewritten — public #325 (Barnacus' Tracker
        // `send /timers start BLESS`). Plugins is constructed above, so the
        // capture is safe. Only '/'-prefixed script sends reach this.
        Scripts.PluginInput = cmd => Plugins.DispatchInput(cmd);

        // Live config for the runtime script settings (ScriptTimeout,
        // MaxGoSubDepth, AbortDupeScript, ScriptExtension).
        Scripts.Config = Config;

        // ── Session Insights ────────────────────────────────
        // The deterministic advisor tier: typed facts + built-in detectors. Purely
        // rule-based, nothing leaves the machine. Persistent like the engines;
        // its subscriptions ride the relays, so they survive reconnects.
        // ADVISORY ONLY: the engine gets observers, never a send path.
        Insights = new InsightsEngine { Enabled = Config.Insights };
        _insightsEventsSub = GameEvents.Subscribe(e => { try { Insights.OnGameEvent(e); } catch { /* contained */ } });
        _insightsSentSub   = SentCommands.Subscribe(c => { try { Insights.OnSentCommand(c); } catch { /* contained */ } });
        Scripts.ScriptStarted  += name => Insights.OnScriptStarted(name);
        Scripts.ScriptFinished += name => Insights.OnScriptFinished(name);
        Scripts.LabelEntered   += (script, label) => Insights.OnLabelEntered(script, label);
        Scripts.ScriptReloaded += name => Insights.OnScriptReloaded(name);
        // The Experience tracker is registered by the ScriptEngine ctor above.
        if (Scripts.Extensions.Extensions.OfType<Extensions.Builtin.ExperienceExtension>().FirstOrDefault() is { } expTracker)
            expTracker.SkillUpdated += (name, rank, pct, mind) => Insights.OnSkillPulse(name, rank, pct, mind);
        // New findings mirror into the main window as gaggable "[advisor]"
        // one-liners; the panel is the full-detail surface.
        Insights.FindingRaised += finding => RunOnLoop(() => EchoAdvisorFinding(finding));
        Config.ConfigChanged += field =>
        {
            if (field == Genie.Core.Config.ConfigFieldUpdated.Insights)
                Insights.Enabled = Config.Insights;
        };

        // ── Script pump (#251: the core owns it when the game loop is on) ──────
        // ScheduleTick gives RT-precise one-shot wakeups; the 100 ms heartbeat
        // covers pause/delay/condition waits the engine doesn't self-schedule,
        // and pumps the #send/#event queues. Both run ON the loop, so
        // Commands.Tick's live State reads stop being cross-thread. With the
        // loop off, the App host wires its legacy DispatcherTimer pump instead
        // (it checks GameThreadEnabled).
        if (_loop is { } gameLoop)
        {
            Scripts.ScheduleTick = delay => gameLoop.PostDelayed(delay, () => Scripts.Tick());
            _heartbeat = gameLoop.PostRepeating(TimeSpan.FromMilliseconds(100), () =>
            {
                Scripts.Tick();
                Insights.Tick();   // self-limits to one detector pass per interval
                Commands.Tick(
                    _state.Combat.InRoundTime,
                    _state.ActiveStatuses.ContainsKey(Models.CharacterStatus.Webbed),
                    _state.ActiveStatuses.ContainsKey(Models.CharacterStatus.Stunned));
            });
        }

        // $connected exists from app launch, seeded "0" (Genie 4 parity:
        // Lists/Globals.cs:882 seeds the reserved var "0" at startup). Without
        // this the global didn't exist until the first BuildConnection, so a
        // script started BEFORE the session's first connect — the natural way
        // to run a reconnect watcher — resolved $connected through the
        // persisted #var store (a stale imported connected=1 row read "1"
        // while fully offline) or, with no row, left it literal (public #294).
        // The connection layer owns it from here: ScriptGlobalsSync re-seeds
        // "0" per connect and _connectedVarSub tracks the live link.
        Scripts.Globals["connected"] = "0";
        Scripts.OnConnectionState(false);

        // Wire game-state callbacks for RT-gated script pausing (closures over the
        // persistent state, so they stay valid across reconnect).
        Scripts.InRoundtime              = () => _state.Combat.InRoundTime;
        Scripts.RoundTimeRemainingSeconds = () => (int)Math.Ceiling(_state.Combat.RoundTimeRemaining);
        // $spelltime — seconds since the current spell was prepared (Genie 4).
        Scripts.SpellTimeSeconds          = () => (int)_state.Combat.SpellTimeSeconds;
        // $spellstarttime — RAW SERVER epoch of the prep start, 0 if none (#151).
        // Deliberately the raw twin, not the clock-offset-converted
        // SpellTimeStart: scripts compose it against the equally-raw $casttime
        // (#261 — the server-minus-server difference must stay skew-immune).
        Scripts.SpellStartTimeEpoch       = () => _state.Combat.SpellTimeStartServerEpoch;
        // $casttimeremaining — live countdown to fully-prepped (G4 Globals.cs:215:
        // spellpreptime − elapsed, clamped at 0; 0 with no spell held). Same
        // integer-epoch prepLen arithmetic as $spellpreptime (see
        // ScriptGlobalsSync.OnPrompt) so the two variables always agree.
        Scripts.CastTimeRemainingSeconds  = () =>
        {
            if (_state.Combat.SpellTimeStart is not { } prepStart) return 0;
            var end = _state.Combat.CastTimeEnd;
            if (end <= prepStart) return 0;
            var prepLen  = end.ToUnixTimeSeconds() - prepStart.ToUnixTimeSeconds();
            var elapsed  = (long)_state.Combat.SpellTimeSeconds;
            return (int)Math.Max(0L, prepLen - elapsed);
        };
        // #config ignorescriptwarnings — suppress non-fatal script parse advisories (#151).
        Scripts.WarningsSuppressed        = () => Config.IgnoreScriptWarnings;
        Scripts.EchoTo                   = (msg, win, color) => RunOnLoop(() => RaiseEchoToWindow(msg, win, color));
        Scripts.EchoStyled               = (msg, color, mono) => RunOnLoop(() => RaiseEchoStyled(msg, color, mono));
        // Named-window seam for the built-in trackers (Spell Timer / Experience /
        // Time Tracker), which re-render a whole dock panel each prompt. Same event
        // the App's ExperienceViewModel + generic PluginWindowViewModel consume.
        Scripts.SetWindow                = (win, content) => SetPluginWindow?.Invoke(win, content);
        // Let scripts read $name for a persistent #var value (Variables.Store) —
        // the script engine's own Globals hold only live game state + #tvar
        // session globals. Fixes #82 ($var set via `put #var …` now readable +
        // persistable like a typed #var).
        Scripts.UserVarLookup            = name => Variables?.Store.Get(name);

        // Client-side /command claim for CommandEngine-routed sends (queued
        // #send/#event items, alias expansions, trigger actions): same
        // extension dispatch that typed input (ProcessInput above) and script
        // puts (ScriptEngine.TrySlashCommand) already get. Genie 4 ran every
        // outbound send through the plugins' ParseInput at the send sink, so
        // e.g. `#send /track clear` was consumed there too (finding #9).
        Commands.ClientSlashCommand      = s => Scripts.Extensions.DispatchSlashCommand(s);

        // …and the external-plugin leg of the same offer (public #326). Without
        // it a `/`-command produced by an alias expansion, a trigger action, a
        // quick-send segment or one plugin's own host.SendCommand went to the
        // game verbatim ("Please rephrase that command."), so a Genie 4 plugin
        // could serve a typed or scripted command but not a triggered one.
        // Extensions above get first refusal; plugins may rewrite or swallow.
        Commands.PluginInput             = cmd => Plugins.DispatchInput(cmd);

        // Honour the settings.cfg tracker toggles, and re-sync when they change.
        SyncTrackerToggles();
        Config.ConfigChanged += field => { if (field == Genie.Core.Config.ConfigFieldUpdated.Trackers) SyncTrackerToggles(); };

        // Honour the rule-engine master toggles (highlights / triggers /
        // substitutes / gags / aliases), and re-sync on File ▸ Master Toggles
        // or a typed `#config triggers off`.
        SyncMasterToggles();
        Config.ConfigChanged += field => { if (field == Genie.Core.Config.ConfigFieldUpdated.MasterToggles) SyncMasterToggles(); };

        // Re-filter the room's creature list the moment the monster-count
        // ignore list changes (Mobs-panel editor or typed `#config
        // monstercountignorelist`), and re-mirror $monstercount/$monsterlist
        // so scripts stay consistent with the panel. The Mobs panel subscribes
        // to the same ConfigChanged event later (at Attach), so it reads the
        // recomputed state — the same ordering guarantee the room-objs path
        // relies on.
        Config.ConfigChanged += field =>
        {
            if (field != Genie.Core.Config.ConfigFieldUpdated.MonsterIgnore) return;
            _stateEngine?.RecomputeCreatures();
            _globalsSync?.RefreshMonsterVars();
        };

        // ScriptGlobalsSync (the live-game-state → $globals mirror) binds to the
        // per-connection parser + the connect's character identity, so it is built
        // per connect in BuildConnection().

        // Mirror the AutoMapper's current location into the script globals so
        // scripts can read $roomid / $zoneid / $zonename / $roomnote (Genie 4
        // parity — the mapper-sourced reserved vars deferred from #45). $roomid is the MAPPER
        // node id (the numbers #goto and scripts compare against, e.g.
        // `if $roomid != 156`), distinct from the server's $gameroomid. Seeded
        // now for scripts that start before any move; refreshed on every
        // CurrentNodeChanged. Scripts.Globals is concurrent, so the mapper-thread
        // write is safe against script-thread reads.
        SyncMapperGlobals();
        AutoMapper.CurrentNodeChanged += SyncMapperGlobals;
        AutoMapper.RoomLocated        += EchoMappedExits;
        AutoMapper.DescriptionMismatch += EchoDescriptionMismatch;

        // Mapper room-resolution trace (`#config mapperdebug on`). Attached and
        // detached live so a player hunting a "the map stopped following me"
        // report can turn it on mid-session, walk the stretch, and turn it off
        // without reconnecting. Detaching nulls the sink so the engine pays
        // nothing (it never builds the message strings) when off.
        SyncMapperDebug();
        Config.ConfigChanged += field =>
        {
            if (field == Genie.Core.Config.ConfigFieldUpdated.MapperDebug) SyncMapperDebug();
        };

        // The mapper's on/off switch (`#config automapper`, Genie 4 parity, #401).
        AutoMapper.IsTracking = Config.AutoMapper;
        Config.ConfigChanged += field =>
        {
            if (field == Genie.Core.Config.ConfigFieldUpdated.AutoMapper)
                AutoMapper.IsTracking = Config.AutoMapper;
        };

        // ── Live Audit (developer troubleshooting) ────────────────────────────
        // Off until `#audit on`. Tees raw XML + parsed events + live zone/room
        // into <LogDir>/live_audit.log so a collaborator can follow the session
        // without the user pasting XML/screenshots.
        _liveAudit = new Diagnostics.LiveAudit(
            System.IO.Path.Combine(Config.LogDir, "live_audit.log"),
            RawXmlStream, GameEvents,
            name => Scripts.Globals.TryGetValue(name, out var v) ? v : "");
        // Log every top-level command (incl. script-fired #goto) to the audit.
        Commands.CommandObserved = cmd => _liveAudit.Note("CMD", cmd);
    }

    /// <summary>
    /// Build (or rebuild) the per-connection layer for <paramref name="cfg"/>: the
    /// <see cref="GameConnection"/>, parser, state-engine, and all their event
    /// subscriptions, the mapper adapter, the script-globals mirror, and the AI
    /// buffer. Called by <see cref="ConnectAsync(ConnectionConfig, CancellationToken)"/>
    /// after <see cref="TeardownConnection"/> has disposed any previous connection.
    /// The engines, ScriptEngine, AutoMapper, Plugins and the relay subjects are
    /// NOT rebuilt — they persist for the whole app session.
    /// </summary>
    private void BuildConnection(ConnectionConfig cfg, bool reloadRules = true)
    {
        var lf = _loggerFactory;

        // Apply user-configured FE identifier (e.g. STORM vs GENIE). DR appears
        // to send richer click markup to clients identifying as STORM. The
        // setting persists in settings.cfg; toggle via `#config frontend storm`.
        if (!string.IsNullOrWhiteSpace(Config.FrontEndIdentifier) &&
            !cfg.FrontEndId.Equals(Config.FrontEndIdentifier, StringComparison.OrdinalIgnoreCase))
        {
            cfg = cfg with { FrontEndId = Config.FrontEndIdentifier };
        }

        // Server-activity watchdog default (`#config activitytimeout`, seconds).
        // DR can end a session without closing the TCP socket — the peer keeps
        // ACKing keepalive probes while the game stream is dead, so nothing ever
        // fires: no Disconnected, no "disconnected" line, $connected stuck at 1
        // (observed live 2026-08-04/06: sessions the server logged off sat
        // "Connected" for 40+ min / all night). The server never goes quiet for
        // more than ~30s on a healthy link, so a minutes-scale silence watchdog
        // is a safe default. Callers that set their own timeout (TestHarness
        // DROP) keep it; Config 0 turns the watchdog off.
        if (cfg.ServerActivityTimeoutMs == 0 && Config.ActivityTimeout > 0)
            cfg = cfg with { ServerActivityTimeoutMs = Config.ActivityTimeout * 1000 };

        // ── Network stack (per connection) ───────────────────────────────────────
        var connection = new GameConnection(cfg,
            new SgeAuthClient(lf.CreateLogger<SgeAuthClient>()),
            lf.CreateLogger<GameConnection>(),
            _loop);
        var parser      = new DrXmlParser(lf.CreateLogger<DrXmlParser>());

        // Every consumer below subscribes through these contained views, never the
        // raw Subjects (2026-08-31 stability review). Subject dispatch aborts at the first throwing
        // subscriber and skips the rest, so without this a single bad consumer takes
        // the UI relay down with it and the player's text stops arriving. Applied
        // here, at the one place both streams are handed out, so the engines that
        // subscribe inside their own constructors are covered too.
        lock (_reportedFaults) _reportedFaults.Clear();   // fresh session, re-report faults once each
        var events = parser.GameEvents.Contained(ex => ReportPipelineFault("game-event", ex));
        var rawXml = connection.RawXmlStream.Contained(ex => ReportPipelineFault("raw-xml", ex));

        var stateEngine = new GameStateEngine(events, _state,
            lf.CreateLogger<GameStateEngine>());
        // Live config for RoundTimeOffset (applied to each RoundTimeEvent).
        stateEngine.Config = Config;
        // Events the engine synthesizes from plain text join the same stream
        // parser events go out on (public #277), so a consumer subscribes once.
        stateEngine.Emit = e => _gameEventsRelay.OnNext(e);

        _connection  = connection;
        _parser      = parser;
        _stateEngine = stateEngine;

        // Re-apply the host-set connect-progress sinks to the fresh connection
        // (the host sets these once on the core; the connection is new each time).
        connection.Diag        = _connectionDiag;
        connection.VerboseDiag = _connectionVerboseDiag;

        // Wire raw XML → parser (timed as the Parse stage; no-op overhead when
        // the overlay is hidden because Metrics.Enabled is false).
        _parserFeed = rawXml.Subscribe(xml =>
        {
            _feedingServerRead = true;
            try { Guard("parser", () => Metrics.Time(PipelineStage.Parse, () => parser.Feed(xml))); }
            finally { _feedingServerRead = false; }
        });

        // End of one network read → release scripts whose waitfor/matchwait
        // matched a line of it (Genie 4 SetBufferEnd parity, public #433).
        _readEndSub = connection.ReadEndStream.Subscribe(
            _ => Guard("scripts", () => Scripts.OnServerReadEnd()));

        // Mapper adapter — feeds the persistent AutoMapper from this parser/state.
        var mapperAdapter = new MapperGameStateAdapter(_state, events);
        _mapperAdapter = mapperAdapter;
        AutoMapper.Attach(mapperAdapter);

        // Mirror live game state into Scripts.Globals so community scripts can read
        // $righthand / $stamina / $hidden / $gameroomid / the per-exit booleans
        // ($north etc.) and the rest of Genie 4's reserved-variable vocabulary.
        // Bound to this connection's parser + character identity; its ctor seeds the
        // initial globals (gamehost="", gameport="0", clientVersion, …).
        _globalsSync = new ScriptGlobalsSync(
            _state, Scripts.Globals, events,
            gameCode:      cfg.GameCode,
            characterName: cfg.CharacterName,
            accountName:   cfg.AccountName,
            clientVersion: HostVersionString,
            promptForce:   () => Config.PromptForce);

        // Skill-history recorder (Analytics). Needs a character identity to
        // key its folder; skipped for LIST/anonymous sessions and for replay
        // unless #config analyticsreplay is on (replay timestamps are fake).
        // #config analytics off gates writes live inside the recorder.
        _skillHistory?.Dispose();
        _skillHistory = null;
        if (!string.IsNullOrWhiteSpace(cfg.CharacterName)
            && !string.IsNullOrWhiteSpace(cfg.AccountName)
            && (cfg.Mode != ConnectionMode.DevReplay || Config.AnalyticsReplay))
        {
            var expExt = Scripts.Extensions.Extensions
                .OfType<Extensions.Builtin.ExperienceExtension>()
                .FirstOrDefault();
            if (expExt is not null)
            {
                var histLog = _loggerFactory.CreateLogger("Genie.Core.Analytics");
                _skillHistory = new Analytics.SkillHistoryRecorder(
                    Config, expExt, connection.StateStream,
                    cfg.CharacterName, cfg.AccountName,
                    isReplay: cfg.Mode == ConnectionMode.DevReplay,
                    log: msg => histLog.LogInformation("{Message}", msg));
            }
        }

        // ── Game event routing ─────────────────────────────────────────────────
        // Note: Scripts.OnGameLine already calls Extensions.DispatchGameLine internally —
        // no need to route TextEvents to the extension manager separately.
        _gameEventSub = events.Subscribe(evt =>
        {
            // Built-in trackers consume fully-parsed events (Spell Timer's
            // percWindow TextEvents + ClearStreamEvent, the Experience tracker's
            // exp ComponentEvents) — reliable across the connection's tag-splitting
            // chunk boundaries, unlike raw XML.
            Scripts.OnGameEvent(evt);

            switch (evt)
            {
                case TextEvent te:
                    ProcessGameTextEvent(te);
                    break;

                case PromptEvent pe:
                    _typeAhead.NotifyConsumed();   // server caught up → free a type-ahead slot
                    // Unblock `move` BEFORE resuming RT/pause scripts (OnPrompt).
                    // We coalesce the room-change to the prompt (turn boundary)
                    // because DR emits NO NavEvent for "(**)" rooms (no server uid)
                    // — yet the player IS in a new room; the flag is set by NavEvent
                    // OR the room-title component below, so both uid and uid-less
                    // rooms wake the script (PR #92). Order matters: a `move` that a
                    // pause/wait-resumed script issues DURING OnPrompt must wait for
                    // the NEXT room change, not be unblocked by THIS turn's (which
                    // preceded it). Running OnRoomChanged first restores the pre-#92
                    // NavEvent-before-prompt order and avoids that premature unblock
                    // (harness MOVEORDER / the F1 finding); it does not regress
                    // normal walking, where a move parked from a prior turn unblocks
                    // here either way.
                    if (_roomChangedSincePrompt)
                    {
                        _roomChangedSincePrompt = false;
                        Scripts.OnRoomChanged();   // unblock `move` in running scripts
                    }
                    Scripts.OnPrompt();            // advance RT-gated script execution
                    Plugins.DispatchPrompt();
                    break;

                case NavEvent:
                    _roomChangedSincePrompt = true;
                    break;

                case ComponentEvent ce
                    when ce.ComponentId.Equals("room title", StringComparison.OrdinalIgnoreCase):
                    // Room arrival without a NavEvent (e.g. "(**)" no-uid rooms).
                    _roomChangedSincePrompt = true;
                    break;

                case FlagsReportEvent fr:
                    // Connect-time `flags` probe result (issue #29): warn if any
                    // stream-affecting flag is in an untested state.
                    HandleFlagsReport(fr);
                    break;

                case OpenDialogEvent od:
                    // #156 dialog capture journal: an unseen dialog's open tag
                    // is logged so its geometry/title accompany the content
                    // block below.
                    _dialogTracker.Observe(od);
                    ServerDialogs.Observe(od);
                    // Keep the settings grid able to show a friendly name.
                    DialogMappings.NoteTitle(od.Id, od.Title);
                    (_dialogJournal ??= new Dialogs.DialogJournal(Config.LogDir))
                        .ObserveOpen(od.Id, od.RawXml);
                    break;

                case DialogDataEvent dd:
                    // First sighting of a dialog id → journal its raw block
                    // (the renderer fixtures for #156 accrue from normal play)
                    // and say so once.
                    _dialogTracker.Observe(dd);
                    ServerDialogs.Observe(dd);
                    if ((_dialogJournal ??= new Dialogs.DialogJournal(Config.LogDir))
                        .Observe(dd.DialogId, dd.RawXml))
                        RaiseEchoLine(
                            $"[dialogs] new server dialog '{dd.DialogId}' captured → Logs/{Dialogs.DialogJournal.FileName}");
                    break;

                case CloseDialogEvent cd:
                    ServerDialogs.Observe(cd);
                    break;

                case ExposeDialogEvent xd:
                    ServerDialogs.Observe(xd);
                    break;

                case DynaStreamEvent ds:
                    // Content for a server dialog's streamBox (#324 → #156).
                    ServerDialogs.Observe(ds);
                    break;

                case ClearStreamEvent cs:
                    // Shared with the inv panel and SpellTimer's percWindow —
                    // a no-op here unless a dialog owns a control by that id.
                    ServerDialogs.ClearStream(cs.StreamId);
                    break;
            }
        });

        // Plugins see raw XML chunks (Genie 4 ParseXML parity) for structured
        // data the typed events don't surface — e.g. <component id='exp X'>.
        _pluginXmlSub = rawXml.Subscribe(
            xml => Guard("plugin-xml", () => Metrics.Time(PipelineStage.Plugins, () => Plugins.DispatchXml(xml))));

        // ── Ready-for-input signal ─────────────────────────────────────────────
        // StormFront / DevReplay: <settingsInfo/> is authoritative (see docs/SGE_PROTOCOL.md).
        // Wizard mode: no XML tags arrive, fire on TCP connect instead.
        // Headless Lich: Lich performed the login and consumed <settingsInfo/>
        // (and the whole login block, room components included) before we
        // attached — it never reaches us, so waiting on it means the auto-look
        // and connect script never run (issues #126/#127). Lich's detachable
        // listener only accepts clients after login completes, so TCP
        // Connected IS the ready signal in this mode. A Lich proxy is not this
        // case: Genie logs in and the whole login, <settingsInfo/> included,
        // comes through Lich to Genie, as on a direct login.
        // Flags probe (issue #29) needs the XML stream — skip it in Wizard mode.
        _flagsProbeEligible = cfg.ClientMode != GameClientMode.Wizard;

        if (cfg.ClientMode == GameClientMode.Wizard)
        {
            _settingsInfoSub = connection.StateStream
                .Where(e => e.Kind == ConnectionEventKind.Connected)
                .Take(1)
                .Subscribe(_ => OnConnectReady());
        }
        else if (cfg.Mode == ConnectionMode.LichHeadless)
        {
            _settingsInfoSub = connection.StateStream
                .Where(e => e.Kind == ConnectionEventKind.Connected)
                .Take(1)
                .Subscribe(_ => OnConnectReady(lichAttachParser: parser));
        }
        else
        {
            _settingsInfoSub = events
                .OfType<SettingsInfoEvent>()
                .Take(1)
                .Subscribe(_ => OnConnectReady());
            // On a login of our own a `flags` sent before the game's login text is
            // out gets no answer (#526), so the probe waits for the first prompt.
            _flagsProbeSub = events
                .OfType<PromptEvent>()
                .Take(1)
                .Subscribe(_ => { var __ = SendFlagsProbeAsync(); });
        }

        // ── $gamehost / $gameport ──────────────────────────────────────────────
        // Publish the resolved game endpoint into the script globals each time
        // the connection reports Connected (Genie 4 parity, unblocks #45). NOT
        // Take(1) — it must refresh on every reconnect (e.g. a #connect to a
        // different character). Seeded empty/0 by ScriptGlobalsSync.SeedInitial.
        _gameHostSub = connection.StateStream
            .Where(e => e.Kind == ConnectionEventKind.Connected)
            .Subscribe(_ =>
            {
                Scripts.Globals["gamehost"] = connection.ResolvedGameHost;
                Scripts.Globals["gameport"] = connection.ResolvedGamePort > 0
                    ? connection.ResolvedGamePort.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : "0";

                // Seed the DR type-ahead limit from the account tier reported by
                // the SGE login: free/basic = 1 line, premium = 2 (premium grants
                // an extra type-ahead line). A premium+LTB account (3 lines) self-
                // calibrates up via the server cap message if it ever overruns.
                // Only a login of Genie's own (DirectSGE, LichProxy) knows the
                // tier; LichHeadless/DevReplay keep the default and rely on
                // cap-message calibration. Refreshes each (re)connect.
                if (cfg.Mode.LogsInWithSge())
                    _typeAhead.Limit = connection.AccountPremium ? 2 : 1;

                // Fresh session → clear any stale type-ahead count so the UI
                // counter starts empty.
                _typeAhead.ResetInFlight();

                // The server re-describes its own dialogs every session, so
                // last session's are stale the moment a new one starts (#156).
                ServerDialogs.Reset();

                // The player's own health reading is last session's too, and may
                // be another character's (public #458). The dialog re-sends its
                // readings at login; the wound-and-scar detail waits for `health`.
                _state.PatientHealth.TryRemove(Health.PatientHealth.SelfPatient, out var _lastSelfChart);
            });

        // ── $connected ─────────────────────────────────────────────────────────
        // Genie 4 parity (Game.cs GameSocket_EventConnected/EventDisconnected):
        // $connected tracks the live link, "1" while connected and "0" once it
        // drops — for ANY reason (clean close, server idle-out, dead link). Before
        // this, $connected was seeded "1" at construction and never reset, so a
        // script polling it after a drop saw a stale "1" forever (issue #87).
        // Plugins are notified too (OnVariableChanged), matching Genie 4's
        // VariableChanged broadcast.
        //
        // ORDERING: this must subscribe BEFORE _connStateRelaySub (end of this
        // method) — Subjects dispatch in subscription order, so the global is
        // already "1" when outside observers (App, harness) see Connected.
        // Since the per-connect seed became "0" (public #294), a relay
        // subscriber reading $connected on the Connected event depends on it.
        _connectedVarSub = connection.StateStream.Subscribe(TrackConnection);

        // ── Per-character profile directory ────────────────────────────────────
        // Switch ConfigProfileDir to Profiles/{Char}-{Acct}/ so each character
        // has its own cfg files. First time a given character connects, any
        // legacy Config/*.cfg files seed the new directory automatically.
        // LIST mode and unauthenticated replay sessions fall back to the
        // shared Config dir.
        ProfileDirectory = Config.ApplyCharacterProfile(cfg.CharacterName, cfg.AccountName);

        // Dialog layout mappings follow the profile (#156). Session-only state —
        // "ask me later" deferrals and which choosers have already been shown —
        // is dropped here, so an unanswered dialog asks again this session.
        DialogMappings.ResetSession();
        DialogMappings.Load(Path.Combine(
            Config.ConfigProfileDir, Dialogs.ServerDialogMappings.FileName));

        // Per-window logging rules follow the profile too, falling back to the
        // shared Config copy for a character with none of its own (public #270).
        WindowLogs.Rules.Load(WindowLogging.WindowLogRules.PathToLoad(
            Config.ConfigProfileDir, Config.ConfigDir));

        // Healing panel mana/wait values follow the profile too (public #263),
        // and are mirrored into the Genie 4 GCTextBox* globals so a script
        // reading $GCTextBoxManaHW sees what the panel will send.
        Healing.Load(Path.Combine(Config.ConfigProfileDir, Health.HealingSettings.FileName));
        Healing.MirrorTo((name, value) => Scripts.Globals[name] = value);

        // ── Auto-load persisted rule sets ──────────────────────────────────────
        // Genie 4 loads classes.cfg / aliases.cfg / variables.cfg /
        // highlights.cfg / triggers.cfg / substitutes.cfg / gags.cfg from
        // the profile directory at startup. We mirror that here so #*  save
        // persists across launches. Skip silently when a file doesn't exist
        // so a fresh install isn't greeted by a wall of "no … file" warnings.
        //
        // Gated by reloadRules: the host clears the persistent engines and reloads
        // only on a CHARACTER change (clear-then-load). A same-character reconnect
        // passes reloadRules=false so a running script's runtime-added rules survive
        // (issue #88 / #46 Phase 3). The host's own .json rule load is gated the
        // same way, so both formats stay in lockstep.
        //
        // Also gated by !HostOwnsRuleLoad (public #257): the App host performs
        // the ENTIRE two-layer load itself — global + profile, .json + .cfg,
        // with Character-over-Global layering — BEFORE this connect runs.
        // Replaying the profile .cfg here on top would clear each engine and
        // wipe the layered Global rules. Headless hosts (TestHarness, REPLAY)
        // leave the flag false and keep this Genie 4-parity load.
        if (reloadRules && !HostOwnsRuleLoad)
        {
            // On the loop (#251): BuildConnection runs on the connect caller's
            // thread while the heartbeat ticks the engines on the game thread.
            // FIFO puts these loads ahead of any game data from the dial below.
            RunOnLoop(() =>
            {
                var profileDir = Config.ConfigProfileDir;
                if (File.Exists(Path.Combine(profileDir, "classes.cfg")))
                    Commands.ProcessInput("#class load");
                if (File.Exists(Path.Combine(profileDir, "aliases.cfg")))
                    Commands.ProcessInput("#alias load");
                if (File.Exists(Path.Combine(profileDir, "variables.cfg")))
                    Commands.ProcessInput("#var load");
                if (File.Exists(Path.Combine(profileDir, "highlights.cfg")))
                    Commands.ProcessInput("#highlight load");
                if (File.Exists(Path.Combine(profileDir, "triggers.cfg")))
                    Commands.ProcessInput("#trigger load");
                if (File.Exists(Path.Combine(profileDir, "substitutes.cfg")))
                    Commands.ProcessInput("#substitute load");
                if (File.Exists(Path.Combine(profileDir, "gags.cfg")))
                    Commands.ProcessInput("#gag load");
                if (File.Exists(Path.Combine(profileDir, "macros.cfg")))
                    Commands.ProcessInput("#macro load");
                if (File.Exists(Path.Combine(profileDir, "shunts.cfg")))
                    Commands.ProcessInput("#shunt load");
                // public #534: the Genie 4 import, #names save and #preset save
                // write these, so they load at connect like the others.
                if (File.Exists(Path.Combine(profileDir, "names.cfg")))
                    Commands.ProcessInput("#names load");
                if (File.Exists(Path.Combine(profileDir, "presets.cfg")))
                    Commands.ProcessInput("#preset load");
            });
        }

        // AI lives in the optional Genie.Ai assembly (public #609): a host that
        // enables an AI surface constructs its AiContextBuffer over the
        // persistent RawXmlStream relay below — Core knows nothing about it.

        // ── Relay feeds (LAST — so the internal consumers above run before UI) ───
        // Forward THIS connection's streams into the persistent relay subjects the
        // App subscribed to once (and which survive every reconnect). onError is
        // swallowed and OnCompleted is intentionally NOT forwarded, so tearing down
        // a connection can never complete/error the relays out from under live
        // subscribers. These three subs are disposed first in TeardownConnection.
        //
        // TextEvents are NOT forwarded here — ProcessGameTextEvent relays them
        // itself after the plugin transform (rewrite/gag), so UI consumers only
        // ever see the plugin-approved text. Everything else passes through raw.
        _gameEventsRelaySub = events.Subscribe(
            e => { if (e is not TextEvent) _gameEventsRelay.OnNext(e); }, static _ => { });
        _rawXmlRelaySub     = rawXml.Subscribe(x => _rawXmlRelay.OnNext(x), static _ => { });
        // SentCommandStream is the one choke point every outbound command passes
        // through — GameConnection publishes it after the flush, in wire order,
        // whatever the source (typed, alias, trigger action, script put/send,
        // JS genie.put, link click). That makes it the correct home for the
        // plugins' observe-only OnCommandSent hook, whose contract reads "a
        // command was actually sent to the game (user, alias, script, or link
        // click) — after OnInput transforms". PluginManager.DispatchCommand had
        // existed since the plugin host landed but had no caller anywhere, so
        // OnCommandSent had never once fired for any plugin (found while fixing
        // public #325). Each() swallows a throwing plugin, so a bad hook cannot
        // break the relay.
        _sentRelaySub       = connection.SentCommandStream.Subscribe(x =>
        {
            Plugins.DispatchCommand(x);
            _sentRelay.OnNext(x);
        }, static _ => { });
        _connStateRelaySub  = connection.StateStream.Subscribe(s => _connStateRelay.OnNext(s), static _ => { });
    }

    // ── ICommandHost ───────────────────────────────────────────────────────────

    void ICommandHost.Echo(string text) => RaiseEchoLine(text);

    void ICommandHost.EchoTo(string text, string? window, string? color)
        => RaiseEchoToWindow(text, window, color);

    void ICommandHost.EchoMain(string text, string? color, bool mono)
        => RaiseEchoStyled(text, color, mono);

    void ICommandHost.EchoLink(string text, string command, string? window)
        => EchoLinkLine?.Invoke(text, command, IsPhantomVarWindow(window, "#link") ? null : window);

    void ICommandHost.EchoImage(ImageRequest request)
        => EchoImageLine?.Invoke(IsPhantomVarWindow(request.Window, "#img") ? request with { Window = null } : request);

    void ICommandHost.EchoClear(string? window)
    {
        if (IsPhantomVarWindow(window, "#clear")) return;   // don't clear Main for a typo'd target
        ClearWindow?.Invoke(window);
    }

    void ICommandHost.WindowCommand(string sub, string window)
    {
        if (IsPhantomVarWindow(window, "#window " + sub)) return;   // refuse to create a $-named window
        WindowCommandRequested?.Invoke(sub, window);
    }

    void ICommandHost.SetWindowComment(string window, string comment)
        => WindowCommentRequested?.Invoke(window, comment);

    /// <summary>Raised by <c>#comment &lt;window&gt; &lt;text&gt;</c> (Genie 4
    /// title annotation). Args: (window, comment); a blank comment clears it.
    /// The App sets the matching dock panel's title bar.</summary>
    public event Action<string, string>? WindowCommentRequested;

    void ICommandHost.SetStatusBar(string text, int index)
        => StatusBarRequested?.Invoke(text, index);

    /// <summary>
    /// Raised by <c>#statusbar</c> / <c>#status</c>. Carries the text and the
    /// 1-10 slot index. The App routes it to the ten positional slots under
    /// the vitals Status Bar (#111); Console / headless builds with no
    /// subscriber drop it (Genie 4 parity — a status write with no bar is a
    /// silent no-op).
    /// </summary>
    public event Action<string, int>? StatusBarRequested;

    // ── Unexpanded-variable-in-outgoing-command guard ────────────────────────
    // Sibling of the phantom-window echo guard (IsUnresolvedVarWindow): there a
    // '$'-var leaked into an #echo TARGET; here a %var/$var leaks into a game
    // COMMAND. A command reaching SendToGame that still holds a %name/$name token
    // is an UNDEFINED variable substitution left literal — e.g. a script's
    // `put go %offtransport` sent verbatim because `%offtransport` was never set,
    // which DR answers with the unhelpful "What were you referring to?". We warn
    // once per distinct bad command so the cause is explicit instead of silent.
    private readonly HashSet<string> _warnedRawVarCommands = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>True when <paramref name="command"/> still contains a
    /// <c>%name</c>/<c>$name</c> token — an unexpanded (undefined) variable about
    /// to be sent to the game literally. Detects a <c>%</c>/<c>$</c> immediately
    /// followed by a variable-name char (letter or underscore); a bare
    /// <c>%</c>/<c>$</c> or one before a digit is left alone to avoid
    /// false-positives on literal text. Outputs the first offending token.</summary>
    public static bool ContainsUnexpandedVar(string? command, out string token)
    {
        token = "";
        if (string.IsNullOrEmpty(command)) return false;
        var m = System.Text.RegularExpressions.Regex.Match(command, @"[%$][A-Za-z_][A-Za-z0-9_.]*");
        if (!m.Success) return false;
        token = m.Value;
        return true;
    }

    /// <summary>
    /// Genie 4's command-bar directives asked for a line (public #348): put
    /// <c>Text</c> in the command input with the caret at <c>CaretIndex</c>,
    /// replacing what the bar holds when <c>ClearFirst</c> is set and inserting
    /// at the caret otherwise. Nothing is sent to the game.
    /// </summary>
    public event Action<Commanding.CommandBarDirective.Result>? CommandBarRequested;

    void ICommandHost.SendToGame(string text, bool userInput, string origin, string? echoOverride)
    {
        // Genie 4 command-bar directives — `@` (caret marker) and `\x` (clear the
        // input first). Gated HERE, at the one sink every origin funnels
        // through, exactly as Genie 4 gates it in ClassCommand_SendText: a
        // macro, a trigger action, an alias expansion and a script `put` must
        // all behave the same, or `#macro {F1} {look @}` would work while the
        // identical text from a trigger sent a literal "look @" to DR.
        //
        // Runs BEFORE the echo below: the text never reaches the game, so
        // echoing it as a sent command would be a lie.
        if (Commanding.CommandBarDirective.TryParse(text, out var directive))
        {
            CommandBarRequested?.Invoke(directive);
            return;
        }

        // Not a directive, but it may still carry an escaped marker — `look
        // \@home` has to arrive as "look @home", not with the backslash — or an
        // escaped separator: `recite One\;Two` arrives as "recite One;Two"
        // (public #648, Genie 4 SendTextToGame).
        text = Commanding.CommandBarDirective.Unescape(text, Config?.SeparatorChar ?? ';');

        // Local echo of user-typed commands so the player can see what they sent.
        // Script/alias commands are not echoed here — scripts have their own echo path.
        // When echoOverride is provided (e.g. UI link click passing the friendly
        // display name), use it instead of the raw text so the user sees
        // "get a tapered cutlass" instead of "get #49489411 in #49489410".
        if (userInput)
            RaiseEchoLine(echoOverride ?? text, EchoKind.Command);

        // Genie 4 mycommandchar (Game.cs SendText: `!sText.StartsWith(
        // cMyCommandChar)` gates the socket write, lastcommand, and activity
        // stamp): a line starting with the char is echoed and fed to triggers
        // (below) but NEVER reaches the game — "for trigger systems and such".
        // Pairs with mm_train-style typed-reply capture: `#config
        // mycommandchar ~` keeps a "~armband" reply out of DR (no "Please
        // rephrase that command.").
        var localOnly = text.Length > 0 && Config is not null && text[0] == Config.MyCommandChar;

        if (!localOnly)
        {
            // #config tracesends (public #306): name every outgoing command and
            // what produced it. A phantom send is by definition NOT echoed
            // locally, so without this the user sees DR's "Please rephrase
            // that command." with nothing above it to explain the send.
            if (Config?.TraceSends == true)
                RaiseEchoLine($"[send:{(origin.Length > 0 ? origin : userInput ? "typed" : "internal")}] {text}");

            // Let the mapper observe the outgoing command — it parses movement
            // directions ("n", "go bridge", etc.) so it can correlate the
            // subsequent room change with the direction we just moved.
            AutoMapper.OnCommandSent(text);

            // Genie 4 reserved $lastcommand — the last line sent to the game.
            Scripts.Globals["lastcommand"] = text;

            _typeAhead.NotifySent();

            // Diagnostic: a command going to the game with a surviving %var/$var
            // is an undefined variable sent literally. Warn once per distinct bad
            // command (default on; #config warnrawvars false to silence).
            if ((Config?.WarnRawVars ?? true) && ContainsUnexpandedVar(text, out var rawVar)
                && _warnedRawVarCommands.Add(text.Trim()))
                RaiseEchoLine(
                    $"[genie] sent '{text.Trim()}' with an unexpanded variable '{rawVar}' — " +
                    $"it is undefined, so the game got it literally (that's the \"What were you " +
                    $"referring to?\" cause). Silence with #config warnrawvars false.");

            // Offline (no live connection) the send is dropped — user input is
            // still echoed and observed by the mapper above, so the command bar
            // stays usable while disconnected (issue #88).
            SendAndReport(text);
        }

        // Genie 4 triggeroninput (Config.cs:19 default TRUE; FormMain:4127):
        // SENT text also runs through the trigger/action pipeline, so menu
        // scripts can capture typed input — mm_train's
        // `action (input) var input $1;… when ~(.*)` fires on a typed "~500".
        // Scripts + global triggers only (Genie 4's ParseTriggers): plugins
        // already receive typed input via Plugins.DispatchInput in
        // ProcessInput. Guarded like Genie 4's m_bParseTriggers so a trigger
        // action that sends text can't re-fire triggers for its own send.
        if ((Config?.TriggerOnInput ?? true) && !_triggerOnInputActive)
        {
            _triggerOnInputActive = true;
            try
            {
                Scripts.OnGameLine(text);
                if (!(Config?.ParseGameOnly ?? false))
                    Triggers.ProcessLine(text);
            }
            finally { _triggerOnInputActive = false; }
        }
    }

    /// <summary>Re-entrancy guard for the triggeroninput feed above — a
    /// trigger/action that sends text must not re-fire triggers for that
    /// same sent text (Genie 4 FormMain.m_bParseTriggers).</summary>
    private bool _triggerOnInputActive;

    void ICommandHost.RunScript(string text)
    {
        var parts = ArgumentParser.ParseArgs(text);
        if (parts.Count == 0) return;
        Scripts.TryStart(parts[0], [.. parts.Skip(1)]);
    }

    /// <summary>
    /// Server-ready handler (fires once per connect: on <c>&lt;settingsInfo/&gt;</c>
    /// for StormFront/DevReplay, on TCP Connected for Wizard mode). Sends the
    /// initial <c>look</c>, then launches <see cref="GenieConfig.ConnectScript"/>
    /// if one is configured (Genie 4 parity). A bad/missing connect-script name
    /// must never break the connect, so failures are swallowed.
    /// </summary>
    /// <summary>
    /// Parse the server's type-ahead cap report — "(Sorry,) you may only type
    /// ahead N line(s)." — and set the shared <see cref="TypeAheadSession.Limit"/>
    /// to N. DR phrases the single-line case as the word "one"; multi-line as a
    /// digit. This is the authoritative correction for a mis-seeded limit.
    /// </summary>
    private void CalibrateTypeAhead(string line)
    {
        const string marker = "type ahead ";
        int i = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (i < 0) return;
        var rest = line[(i + marker.Length)..].TrimStart();
        // Grab the token after the marker (a digit run or a number word).
        int end = 0;
        while (end < rest.Length && !char.IsWhiteSpace(rest[end]) && rest[end] != '.') end++;
        var token = rest[..end];

        int cap = token.ToLowerInvariant() switch
        {
            "one"   => 1,
            "two"   => 2,
            "three" => 3,
            "four"  => 4,
            _ => int.TryParse(token, out var n) ? n : 0,
        };
        if (cap >= 1 && cap != _typeAhead.Limit)
            _typeAhead.Limit = cap;
    }

    /// <summary>
    /// The per-line game-text pipeline for a live <see cref="TextEvent"/>.
    /// Genie 4 order — plugins FIRST (its <c>ParsePluginText</c> ran before
    /// <c>TriggerParse</c>), then scripts, triggers, and finally the relay to
    /// UI consumers — and, as a deliberate Genie 5 extension, the plugin
    /// transform is HONORED: a rewrite feeds the modified text to scripts,
    /// triggers, and the display; a <c>null</c> gags the line everywhere
    /// downstream. A rewritten line drops its link/bold/preset spans (their
    /// offsets are meaningless in the new text). <see cref="GameStateEngine"/>,
    /// <see cref="Scripting.ScriptGlobalsSync"/>, the mapper, and the built-in
    /// extensions all run off the RAW parser events, so a plugin gag can never
    /// corrupt game state — it is authoritative over what is *seen*, not what
    /// *happened*. Type-ahead calibration also reads the raw text: it is a
    /// safety net the server owns, not something a plugin may disable.
    /// </summary>
    internal void ProcessGameTextEvent(TextEvent te)
    {
        // Self-calibrate the type-ahead limit from the server's own cap
        // report ("(Sorry,) you may only type ahead N line(s).") so a
        // wrong seed (e.g. a Lich/DevReplay default, or premium+LTB) is
        // corrected by the authority. Cheap guard before any parsing.
        if (te.Text.IndexOf("type ahead", StringComparison.OrdinalIgnoreCase) >= 0)
            Guard("type-ahead calibration", () => CalibrateTypeAhead(te.Text));

        // Each per-line consumer is timed into its own stage so the overlay
        // shows which feature is eating the frame. The Time wrapper is a
        // zero-overhead passthrough while disabled.
        // Each leg is contained separately (2026-08-31 stability review). The relay on the last
        // line is what actually puts the text on screen, so it must be reachable
        // even when a consumer above it throws — a user's trigger action blanking
        // the game window is the failure this ordering exists to prevent. A failed
        // plugin transform leaves `transformed` at the original text, so the line
        // displays unrewritten rather than vanishing.
        string? transformed = te.Text;
        Guard("plugin text", () => Metrics.Time(PipelineStage.Plugins,
                     () => transformed = Plugins.DispatchGameText(te.Text, te.Stream)));
        if (transformed is null) return;                    // gagged — nothing downstream
        var ev = string.Equals(transformed, te.Text, StringComparison.Ordinal)
            ? te
            : te with { Text = transformed, Links = null, BoldSpans = null, PresetSpans = null };

        Guard("scripts", () => Metrics.Time(PipelineStage.Scripts, () => Scripts.OnGameLine(ev.Text, _feedingServerRead)));   // match/waitfor + EXP/info trackers
        // ParseGameOnly (Genie 4 parity): when on, fire triggers only on
        // the main game stream, not secondary stream-windows (thoughts,
        // logons, combat, …). Default off → triggers see every stream.
        //
        // DR double-sends a talk/whispers line — once on its own stream,
        // once again as a bare `main` copy tagged ev.DuplicateEcho (see
        // TextEvent). Left ungated that's a double trigger pass with
        // ParseGameOnly off (both copies satisfy "every stream"), so the
        // duplicate is skipped there — the stream-tagged original already
        // covered it. With ParseGameOnly on, the duplicate is instead the
        // ONLY copy on "main", so it's exactly the Main-targeted line Genie 4
        // fires TriggerParse on for a talk line — skipping it there would
        // silently drop speech triggers. Either mode nets exactly one pass.
        Guard("triggers", () => Metrics.Time(PipelineStage.Triggers, () =>
        {
            var parseGameOnly = Config?.ParseGameOnly ?? false;
            var fires = parseGameOnly ? ev.Stream == "main" : !ev.DuplicateEcho;
            if (fires)
                Triggers.ProcessLine(ev.Text);                                     // user-defined triggers
        }));
        Guard("window log", () => LogWindowLine(ev));
        _gameEventsRelay.OnNext(ev);                        // UI consumers see the approved text
    }

    /// <summary>
    /// Offer a displayed line to the per-window logs (public #270). Only enqueues
    /// — the sink writes off the game thread. A <c>main</c> line is logged as the
    /// game window shows it: substitutes applied, gagged lines and DR's bare
    /// duplicate of a talk/whisper line skipped. Stream windows show their text
    /// unsubstituted, so it is logged as-is.
    /// </summary>
    private void LogWindowLine(TextEvent ev)
    {
        var stream = string.IsNullOrEmpty(ev.Stream) ? "main" : ev.Stream;
        WindowLogs.NoteStream(stream);
        if (!WindowLogs.Covers(stream)) return;

        var text = ev.Text;
        if (stream.Equals("main", StringComparison.OrdinalIgnoreCase))
        {
            if (ev.DuplicateEcho) return;
            text = Substitutes.Apply(text);
            if (Gags.ShouldGag(text)) return;
        }
        Scripts.Globals.TryGetValue("charactername", out var character);
        Scripts.Globals.TryGetValue("game", out var game);
        WindowLogs.Observe(stream, text, character, game);
    }

    /// <summary>
    /// Inject a synthetic line into the full per-line pipeline as if the server
    /// had emitted it — the Genie 4 <c>#parse</c> primitive. Runs the same legs
    /// as a live <see cref="TextEvent"/> in the same order — plugins first (the
    /// transform is honored: rewrite feeds scripts/triggers, <c>null</c> gags
    /// the injection; Genie 4 fed #parse to plugins observe-only and LAST), then
    /// scripts' waitfor/match + built-in trackers, then the global user-trigger
    /// list — but deliberately omits the game-only bits: it never echoes to a
    /// window, never reaches the game socket, and skips type-ahead calibration.
    /// Reached from a scripted <c>#parse</c> (via the ScriptEngine injector
    /// callback) and a typed <c>#parse</c> from the command bar (via the command
    /// host). The argument arrives already <c>$</c>/<c>%</c>-expanded by the
    /// caller, matching Genie 4's <c>ParseGlobalVars</c> on the #parse argument.
    /// </summary>
    /// <summary>Re-entry depth of <see cref="InjectParsedLine"/>: a #parse whose
    /// injected line fires a trigger/action that #parses again nests
    /// synchronously with a fresh tick budget each level — unbounded recursion
    /// (deep-dive Phase 0). Single-threaded (loop/pipeline thread), so a plain
    /// field suffices.</summary>
    private int _parseDepth;
    private const int MaxParseDepth = 16;

    public void InjectParsedLine(string line)
    {
        if (string.IsNullOrEmpty(line)) return;
        if (_parseDepth >= MaxParseDepth)
        {
            RaiseEchoLine($"[genie] #parse: re-entry depth limit ({MaxParseDepth}) reached — " +
                          $"dropped '{line}' (a #parse trigger loop?).");
            return;
        }
        _parseDepth++;
        try
        {
            // Treat as the main stream so the ParseGameOnly gate (below) always
            // lets injected text reach triggers — Genie 4 fed #parse to triggers
            // unconditionally.
            var transformed = Plugins.DispatchGameText(line, "main");
            if (transformed is null) return;                    // plugin gagged the injection
            Scripts.OnGameLine(transformed);                    // scripts (waitfor/match) + built-in trackers + JS waiters
            if (!(Config?.ParseGameOnly ?? false))
                Triggers.ProcessLine(transformed);              // global user-defined triggers
        }
        finally { _parseDepth--; }
    }

    /// <summary>Follow the live link for scripts: <c>$connected</c>, the pacing of
    /// their sends, and the line Genie 4 gave them when a connection ended:
    /// <c>[HH:mm] Connection closed.</c>, or <c>[HH:mm] Connection lost. (reason)</c>
    /// for a broken link (Genie 4 Core/Connection.cs). Scripts written for Genie 4
    /// wait for it after <c>quit</c>. The window has its own "disconnected" line,
    /// so this one goes to scripts and triggers only.</summary>
    internal void TrackConnection(ConnectionEvent e)
    {
        var value = e.Kind == ConnectionEventKind.Connected ? "1" : "0";
        Scripts.Globals.TryGetValue("connected", out var current);
        if (current == value) return;   // no change — don't churn the var or spam plugins
        Scripts.OnConnectionState(value == "1");   // scripts pace their sends on a live link only
        Scripts.Globals["connected"] = value;
        Plugins.DispatchVariableChanged("connected", value);
        if (current == "1")             // was up: a connection has ended
        {
            var stamp = DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            var line  = e.Kind == ConnectionEventKind.Error
                ? $"[{stamp}] Connection lost. ({(string.IsNullOrWhiteSpace(e.Message) ? "Unknown" : e.Message.Trim())})"
                : $"[{stamp}] Connection closed.";
            // Guarded like every other leg of the line pipeline: this runs inside
            // the connection-state subscriber, ahead of the host's own. A script,
            // trigger or plugin that throws here must not keep the Disconnected
            // event from reaching the host (window marker, auto-reconnect, Lich).
            RunOnLoop(() => Guard("scripts", () => InjectParsedLine(line)));
        }
        // The send count was just cleared: run the scripts now, so one held at
        // the gate goes on at once and does not wait for the next heartbeat.
        RunOnLoop(() => Guard("scripts", () => Scripts.Tick()));
    }

    private void OnConnectReady(DrXmlParser? lichAttachParser = null)
    {
        // Lich attach (#126/#127): the login block Lich consumed was the only
        // unprompted source of room components and character identity. Arm the
        // parser's one-shot captures, then reconstruct both — `look` re-emits
        // the room as display text (folded into synthetic components while the
        // seed is armed), and the `,eq` ident query asks Lich itself for the
        // bare character name once XMLData.name is populated (`info` can't be
        // used: its Name field embeds optional pre-titles and surname).
        if (lichAttachParser is not null)
        {
            lichAttachParser.BeginRoomSeedCapture();
            lichAttachParser.BeginLichIdentWindow();
        }
        var __ = SendConnectSeedAsync(lichAttach: lichAttachParser is not null);

        var connectScript = Config.ConnectScript;
        if (!string.IsNullOrWhiteSpace(connectScript))
        {
            try { Scripts.TryStart(connectScript.Trim(), Array.Empty<string>()); }
            catch { /* never let a connect-script error abort the session */ }
        }
    }

    /// <summary>The connect-ready sends, sequenced so the ident query can't
    /// interleave with `look` on the socket. Failures are swallowed — a link
    /// that dies mid-seed is reported by the disconnect path, not here.</summary>
    private async Task SendConnectSeedAsync(bool lichAttach)
    {
        try
        {
            if (_connection is null) return;
            await _connection.SendCommandAsync("look").ConfigureAwait(false);
            if (lichAttach)
                // XMLData.name is often still nil for a beat after FE attach (fresh
                // Lich launch / before game XML fills identity). Bare
                // `"…" + XMLData.name` raises NilClass#to_str in Lich ExecScript.
                // Wait briefly (≤3s), then respond only when we have a non-empty name.
                await _connection.SendCommandAsync(
                        ",eq 30.times{ break unless XMLData.name.to_s.empty?; sleep 0.1 }; " +
                        "n=XMLData.name.to_s; respond \"GENIE5-IDENT #{n}\" unless n.empty?")
                    .ConfigureAwait(false);

            // Lich logged in before we attached, so the game answers at once.
            // A login of our own sends the probe at the first prompt instead.
            if (lichAttach)
                await SendFlagsProbeAsync().ConfigureAwait(false);
        }
        catch { /* connection dropped during the seed — nothing to do */ }
    }

    /// <summary>Flag-state probe (issue #29): silently read the DR `flags` verb and
    /// warn if any stream-affecting flag is in a state the parser wasn't verified
    /// against. Arms the parser's suppression window first so the response never
    /// displays, then sends. Skipped in Wizard/plain-text mode and when
    /// <c>#config flagscheck</c> is off.</summary>
    private async Task SendFlagsProbeAsync()
    {
        try
        {
            if (!Config.FlagsCheck || !_flagsProbeEligible) return;
            if (_parser is not { } parser || _connection is not { } connection) return;
            parser.BeginFlagsCaptureWindow();
            await connection.SendCommandAsync("flags").ConfigureAwait(false);
        }
        catch { /* connection dropped — nothing to do */ }
    }

    /// <summary>False in Wizard/plain-text mode (no XML stream to verify against);
    /// set per connect in <see cref="BuildConnection"/>. Gates the connect-time
    /// flags probe together with <see cref="GenieConfig.FlagsCheck"/>.</summary>
    private bool _flagsProbeEligible;

    /// <summary>The DR flags that shape the room text the parser reads, and the
    /// state it is verified against (issue #29 — captured from a live StormFront
    /// session 2026-07-09). A connect-time probe warns when any of these differs.
    /// BattleBrief, CombatBrief, ConciseThoughts and HidePreStrings are left out
    /// (#562): they change combat wording, thought length and other players'
    /// titles, which only a player's own triggers and scripts read. StatusPrompt
    /// is left out too since #564: with it OFF $prompt still gets the status
    /// letters (PromptStatus). The other ~24 flags are cosmetic/social. Keyed case-insensitively on DR's own spelling.</summary>
    private static readonly IReadOnlyDictionary<string, bool> VerifiedFlagBaseline =
        new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            ["RoomNames"]       = true,    // room title component present
            ["Description"]     = true,    // room-desc <preset> present
            ["RoomBrief"]       = false,   // full (not brief) room text
            ["MonsterBold"]     = true,    // creatures wrapped in <pushBold> (ties to #160)
            ["HidePostStrings"] = false,
            ["ShowRoomID"]      = true,    // room IDs shown on LOOK
        };

    /// <summary>What a flag of <see cref="VerifiedFlagBaseline"/> does in its
    /// other state, as the notice says it.</summary>
    private static readonly IReadOnlyDictionary<string, string> FlagNoticeText =
        new Dictionary<string, string>
        {
            ["RoomNames"]       = "The game window shows no room titles.",
            ["Description"]     = "The game window shows no room descriptions.",
            ["RoomBrief"]       = "Room descriptions in the game window are shortened.",
            ["MonsterBold"]     = "Creatures are not bold, so Genie counts none.",
            ["HidePostStrings"] = "Text after a name is shortened, e.g. \"(dead)\".",
            ["ShowRoomID"]      = "Room titles in the game window omit the room number.",
        };

    /// <summary>Compare a <see cref="FlagsReportEvent"/> against
    /// <see cref="VerifiedFlagBaseline"/> and echo a short notice: one row for
    /// each flag in an untested state (name, state, what it does), then how to
    /// change one and how to hide the notice. Each line is an
    /// <see cref="EchoKind.Notice"/>, so the columns line up. Silent when
    /// everything matches.</summary>
    private void HandleFlagsReport(FlagsReportEvent report)
    {
        var rows  = new List<(string Flag, bool On)>();
        var width = 0;
        foreach (var (flag, expected) in VerifiedFlagBaseline)
        {
            if (!report.Flags.TryGetValue(flag, out var actual) || actual == expected) continue;
            rows.Add((flag, actual));
            width = Math.Max(width, flag.Length);
        }
        if (rows.Count == 0) return;   // all stream-affecting flags as expected — stay quiet

        Notice("[genie] flags check: these flag settings may not be supported");
        Notice("");
        foreach (var (flag, on) in rows)
            Notice($"  {flag.PadRight(width)}  {(on ? " ON" : "OFF")}   {FlagNoticeText[flag]}");
        Notice("");
        Notice($"  To change a flag type: flag {rows[0].Flag} <on|off>");
        Notice("  (To hide this notice type: #config flagscheck off)");

        void Notice(string line) => RaiseEchoLine(line, EchoKind.Notice);
    }

    /// <summary>Apply the settings.cfg tracker toggles (spelltimer / showexperience /
    /// showtimetracker) to the built-in tracker extensions' Enabled flags. Matching
    /// is by extension Name; unknown names are ignored.</summary>
    private void SyncTrackerToggles()
    {
        foreach (var ext in Scripts.Extensions.Extensions)
        {
            switch (ext.Name)
            {
                case "SpellTimer":  ext.Enabled = Config.ShowSpellTimer;  break;
                case "Experience":
                    ext.Enabled = Config.ShowExperience;
                    // Density (and any other render-affecting setting) changed: re-render
                    // now so the View → Density menu / #config give instant feedback.
                    if (ext is Extensions.Builtin.ExperienceExtension exp) exp.Refresh();
                    break;
                case "TimeTracker": ext.Enabled = Config.ShowTimeTracker; break;
            }
        }
    }

    /// <summary>Apply the settings.cfg master toggles to the rule engines'
    /// Enabled flags. Rules stay loaded; the engines just skip applying them.</summary>
    private void SyncMasterToggles()
    {
        Highlights.Enabled  = Config.EnableHighlights;
        Triggers.Enabled    = Config.EnableTriggers;
        Substitutes.Enabled = Config.EnableSubstitutes;
        Gags.Enabled        = Config.EnableGags;
        Aliases.Enabled     = Config.EnableAliases;
    }

    void ICommandHost.StopScript(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            // No name → stop the most-recently-started script (Genie 4 #stop
            // semantics). With nothing running, the call is a quiet no-op.
            var last = Scripts.Instances.LastOrDefault();
            if (last is not null) Scripts.Stop(last.Name);
        }
        else
        {
            Scripts.Stop(name);
        }
    }

    void ICommandHost.ClearSendQueue() => Scripts.ClearPendingSends();

    void ICommandHost.StopAllScripts() => Scripts.StopAll();

    void ICommandHost.PauseAllScripts() => Scripts.PauseAll();

    void ICommandHost.ResumeAllScripts() => Scripts.ResumeAll();

    void ICommandHost.PauseScript(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) Scripts.PauseAll();
        else                                 Scripts.PauseScript(name);
    }

    void ICommandHost.ResumeScript(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) Scripts.ResumeAll();
        else                                 Scripts.ResumeScript(name);
    }

    void ICommandHost.SetTraceLevelAll(int level)
    {
        // Clamp to the same 0-10 range the engine recognises elsewhere; -1 turns it off.
        if (level < 0) level = 0;
        if (level > 10) level = 10;
        foreach (var inst in Scripts.Instances)
            inst.DebugLevel = level;
    }

    void ICommandHost.PauseOrResumeScript(string? name) => Scripts.PauseOrResume(name);

    void ICommandHost.ReloadScript(string? name) => Scripts.RequestReload(name);

    void ICommandHost.ShowScriptVars(string? name, string filter)
        => EchoDumpLines(Scripts.VarsLines(name, filter ?? string.Empty), name);

    void ICommandHost.ShowScriptTrace(string? name)
        => EchoDumpLines(Scripts.TraceDumpLines(name), name);

    private void EchoDumpLines(IReadOnlyList<string> lines, string? name)
    {
        if (lines.Count == 0)
        {
            RaiseEchoLine(string.IsNullOrEmpty(name) || name!.Equals("all", StringComparison.OrdinalIgnoreCase)
                ? "No scripts running."
                : $"No running script named {name}.");
            return;
        }
        foreach (var l in lines) RaiseEchoLine(l);
    }

    void ICommandHost.SetScriptDebugLevel(int level, string? name)
    {
        if (string.IsNullOrEmpty(name) || name!.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            // Per-name so each script echoes and fires DebugLevelChanged (the
            // Script Bar chips track the live level) — unlike the quiet
            // #traceall path above, which predates the event.
            foreach (var n in Scripts.RunningScriptNames())
                if (!Scripts.IsJavaScript(n)) Scripts.SetTrace(n, level);
        }
        else
        {
            Scripts.SetTrace(name!, level);
        }
    }

    /// <summary>Raised when <c>#script explorer</c> asks the App layer to open
    /// the Script Manager window. No subscriber (Console/headless build) falls
    /// back to an explanatory echo.</summary>
    public event Action? ScriptExplorerRequested;

    void ICommandHost.ShowScriptExplorer()
    {
        if (ScriptExplorerRequested is null)
            RaiseEchoLine("The Script Explorer requires the App UI.");
        else
            ScriptExplorerRequested.Invoke();
    }

    IReadOnlyList<string> ICommandHost.ScriptStatusLines(string? filter)
        => Scripts.StatusLines(filter);

    IReadOnlyList<string> ICommandHost.RunningScripts()
        => Scripts.RunningScriptNames();

    void ICommandHost.SetGlobalVariable(string name, string value)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        Scripts.Globals[name] = value ?? string.Empty;
    }

    void ICommandHost.RemoveGlobalVariable(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        Scripts.Globals.TryRemove(name, out _);
    }

    /// <summary>
    /// <c>#dialogs forget &lt;id&gt;</c> — drop the saved disposition and write
    /// the file back, so the dialog prompts again next time DR sends it.
    /// <see cref="Dialogs.ServerDialogMappings.Remove"/> also clears the
    /// session's deferred/prompted marks, so the re-prompt happens in THIS
    /// session, not only after a reconnect.
    /// </summary>
    bool ICommandHost.ForgetDialog(string dialogId)
    {
        if (string.IsNullOrWhiteSpace(dialogId)) return false;
        if (!DialogMappings.Remove(dialogId)) return false;
        SaveDialogMappings();   // false on a write failure; the in-memory drop stands
        return true;
    }

    // ConcurrentDictionary is itself an IReadOnlyDictionary; enumeration is
    // thread-safe, so #var can list these while the parser thread updates them.
    IReadOnlyDictionary<string, string> ICommandHost.GetGlobalVariables() => Scripts.Globals;

    /// <summary>
    /// <c>$name</c> expansion for the command pipeline (typed input, trigger
    /// actions, script-forwarded <c>#</c> commands — everything that flows
    /// through <c>CommandEngine.ProcessInput</c>). Delegates to
    /// <see cref="ScriptEngine.ExpandGlobalVars"/> so command text resolves
    /// with the SAME Genie 4-parity rules as script text: globals then user
    /// <c>#var</c> values, the reserved clock vars ($date/$time/…), and the
    /// shrink-search with the word-boundary rule. The previous hand-rolled
    /// single-pass expander here parsed greedily and never shrank, so a
    /// dotted filename arg like <c>#log &gt;Ranklog-$charactername.txt</c>
    /// looked up the undefined "charactername.txt" and stayed literal —
    /// creating a file literally named with the <c>$var</c>. Unknown names
    /// still stay literal (Genie 4 <c>ParseGlobalVars</c>); <c>%locals</c>
    /// are untouched at this level.
    /// </summary>
    string ICommandHost.ExpandVariables(string text)
        => Scripts.ExpandGlobalVars(text);

    void ICommandHost.CheckScript(string name)
    {
        foreach (var line in Scripts.CheckScript(name))
            RaiseEchoLine(line);
    }

    void ICommandHost.EditScript(string name)
    {
        // The actual editor lives in the App layer: the built-in script
        // editor, or (#config externaleditor on) a cross-platform
        // Process.Start of the user's configured editor. We just raise the
        // event so the App-layer subscriber can do the work.
        // If no one is listening (Console / headless test harness), echo a
        // diagnostic so callers know nothing happened.
        if (EditScriptRequested is null)
            RaiseEchoLine($"[editor] no editor host wired — '{name}' not opened.");
        else
            EditScriptRequested.Invoke(name);
    }

    /// <summary>
    /// Raised when something asks to open a script for editing — <c>#edit
    /// foo</c> from the command bar. The App subscribes and handles the file
    /// resolution and opens the built-in script editor, or the user's
    /// configured external editor with <c>#config externaleditor on</c>
    /// (public #243).
    /// </summary>
    public event Action<string>? EditScriptRequested;

    void ICommandHost.LayoutCommand(string args)
    {
        // Layout storage + dock manipulation are App-layer concerns; forward
        // the raw args to the subscriber. Console builds with no handler just
        // get a diagnostic.
        if (LayoutCommandRequested is null)
            RaiseEchoLine("[layout] no layout host wired (Console build).");
        else
            LayoutCommandRequested.Invoke(args);
    }

    /// <summary>
    /// Raised by <c>#layout …</c> from the command bar. Carries the raw
    /// argument string (verb + args). The App subscribes and performs the
    /// save/load/list/default/delete against its layout stores and dock state.
    /// </summary>
    public event Action<string>? LayoutCommandRequested;

    void ICommandHost.PluginCommand(string args)
    {
        if (PluginCommandRequested is null)
            RaiseEchoLine("[plugin] no plugin host wired (Console build).");
        else
            PluginCommandRequested.Invoke(args);
    }

    /// <summary>Raised by <c>#plugin …</c>. The App handles list/enable/disable/
    /// load/unload/reload against <see cref="Plugins"/> and the Plugins folder.</summary>
    public event Action<string>? PluginCommandRequested;

    void ICommandHost.ConfigCommand(string args)
    {
        // The App listens on ConfigCommandIssued, older hosts on
        // ConfigCommandRequested; only with neither is there no host.
        if (ConfigCommandRequested is null && ConfigCommandIssued is null)
        {
            RaiseEchoLine("[config] no config host wired (Console build).");
            return;
        }
        ConfigCommandRequested?.Invoke(args);
        ConfigCommandIssued?.Invoke(args, Commands.CurrentCommandIsTyped);
    }

    /// <summary>
    /// Raised by <c>#config</c> / <c>#set</c> / <c>#setting</c> / <c>#settings</c>.
    /// The App handles the bare form (open Configuration dialog) plus the
    /// <c>save</c> / <c>load</c> (alias <c>reload</c>) / <c>list</c> /
    /// <c>edit</c> subforms and the default <c>#config &lt;key&gt; [value]</c>
    /// read/set form — all against settings.cfg (<c>GenieConfig</c>), not
    /// display.json.
    /// </summary>
    public event Action<string>? ConfigCommandRequested;

    /// <summary><see cref="ConfigCommandRequested"/>, with whether the command
    /// was typed by the player (<see cref="Commanding.CommandEngine.CurrentCommandIsTyped"/>).
    /// The host's handler runs later, on another thread, where that is no longer
    /// known; it needs it to keep the player-only keys out of an untyped
    /// <c>#config load</c> and set.</summary>
    public event Action<string, bool>? ConfigCommandIssued;

    void ICommandHost.MapperGoto(string args)
    {
        // Mapper room resolution + the attended walk live in the App layer;
        // forward the raw destination argument. Console builds with no handler
        // just get a diagnostic (no UI mapper to drive).
        if (MapperGotoRequested is null)
            RaiseEchoLine("[goto] no mapper host wired (Console build).");
        else
            MapperGotoRequested.Invoke(args);
    }

    void ICommandHost.MapperReset()
    {
        // The AutoMapper engine is shared with the App's MapperViewModel, so a
        // direct re-resolve here repaints the UI + refreshes $roomid/$zoneid via
        // the existing CurrentNodeChanged subscription — no App round-trip.
        AutoMapper.Reset();
        // The App additionally reloads the zone from disk (restores arcs a bad
        // match clobbered, drops the in-session server-id cache) — see
        // MainWindowViewModel.HandleMapperCommand "reset".
        MapperCommandRequested?.Invoke("reset");
    }

    void ICommandHost.MapperCommand(string args)
    {
        // save / load / clear / zone / color / allowdupes / record touch the
        // App's MapperViewModel (zone files, canvas colours, UI state), so —
        // unlike reset — they round-trip to the App handler (#146). Console
        // builds with no handler get a diagnostic.
        if (MapperCommandRequested is null)
            RaiseEchoLine("[mapper] no mapper host wired (Console build).");
        else
            MapperCommandRequested.Invoke(args);
    }

    /// <summary>Raised by the non-<c>reset</c> <c>#mapper</c> subcommands (#146),
    /// from the command bar or a script. Carries the text after <c>#mapper</c>;
    /// the App parses the subcommand, drives the mapper, and echoes the result.</summary>
    public event Action<string>? MapperCommandRequested;

    /// <summary>
    /// Raised by <c>#goto</c> / <c>#go2</c> from the command bar or a script.
    /// Carries the raw destination argument (numeric id, note label, or title
    /// text). The App resolves it against the active zone and starts an
    /// attended, RT-gated walk — the typed/scripted equivalent of clicking a
    /// room in the Mapper.
    /// </summary>
    public event Action<string>? MapperGotoRequested;

    void ICommandHost.PlaySound(string soundName) => PlaySound(soundName);

    /// <summary>
    /// Play a sound effect by name. Central gate + resolution for ALL SFX
    /// (trigger/highlight sounds, <c>#play</c>): honors the <c>PlaySounds</c>
    /// config, resolves a bare name against <see cref="GenieConfig.SoundDir"/>
    /// and appends <c>.wav</c> when no extension is given (Genie 4 convention),
    /// then raises <see cref="SoundRequested"/> with the absolute path. The App
    /// plays it; Console builds with no handler are a silent no-op.
    /// </summary>
    public void PlaySound(string soundName)
    {
        if (!Config.PlaySounds || string.IsNullOrWhiteSpace(soundName)) return;
        var name = soundName.Trim();
        var path = Path.IsPathRooted(name) ? name : Path.Combine(Config.SoundDir, name);
        if (!Path.HasExtension(path)) path += ".wav";
        SoundRequested?.Invoke(path);
    }

    /// <summary>Raised with an absolute, gate-passed sound-file path whenever a
    /// sound should play. The App subscribes and dispatches to its audio
    /// backend.</summary>
    public event Action<string>? SoundRequested;

    void ICommandHost.Speak(string text, bool urgent) => Speak(text, urgent);

    /// <summary>
    /// Speak <paramref name="text"/> aloud via TTS (<c>#speak</c>, per-rule
    /// trigger/highlight speak). Trims and ignores blank input, then raises
    /// <see cref="SpeakRequested"/>. The App owns the TTS engine + audio and
    /// synthesizes off-thread; Console builds with no handler are a silent
    /// no-op. The voice/engine lives in the App layer (native libs) so
    /// <see cref="Genie.Core"/> stays UI- and platform-free. <paramref name="urgent"/>
    /// = speak first / barge in (per-rule alerts).
    /// </summary>
    public void Speak(string text, bool urgent = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        SpeakRequested?.Invoke(text.Trim(), urgent);
    }

    /// <summary>Raised with the (trimmed, non-empty) text to speak and its
    /// urgency whenever TTS is requested. The App subscribes and dispatches to
    /// its TTS backend (urgent → high priority / barge-in).</summary>
    public event Action<string, bool>? SpeakRequested;

    void ICommandHost.TtsCommand(string args) => TtsCommandRequested?.Invoke(args ?? "");

    /// <summary>Raised with a <c>#tts</c> subcommand argument string (may be
    /// empty for the bare verb). The App handles install / list / status; a
    /// Console build with no handler is a silent no-op.</summary>
    public event Action<string>? TtsCommandRequested;

    void ICommandHost.FlashWindow() => FlashRequested?.Invoke();

    /// <summary>Raised when <c>#flash</c> wants the main window's taskbar /
    /// dock entry flashed for attention. The App subscribes and calls the
    /// platform attention API; a Console build with no handler is a silent
    /// no-op. May fire from a script thread — subscribers marshal to the UI
    /// thread themselves.</summary>
    public event Action? FlashRequested;

    void ICommandHost.Beep()
    {
        // Same PlaySounds gate as PlaySound (Genie 4 gated Interaction.Beep on
        // bPlaySounds). Gate here so the App backend stays a dumb "make noise".
        if (Config.PlaySounds) BeepRequested?.Invoke();
    }

    /// <summary>Raised when <c>#beep</c> / <c>#bell</c> wants the system alert
    /// sound, after the <c>PlaySounds</c> gate. The App subscribes and plays the
    /// platform bell; a Console build with no handler is a silent no-op. May
    /// fire from a script thread — subscribers marshal as needed.</summary>
    public event Action? BeepRequested;

    void ICommandHost.Connect(ConnectRequest request)
    {
        // The connection lifecycle, saved profiles, and the Connect dialog all
        // live in the App layer; forward the parsed request. Console builds with
        // no handler just get a diagnostic. Note: $lastcommand is deliberately
        // NOT set for #connect (it's an internal command that never reaches the
        // game socket), so an explicit `#connect acct pw …` password never leaks
        // through the lastcommand global.
        if (ConnectRequested is null)
            RaiseEchoLine("[connect] no connect host wired (Console build).");
        else
            ConnectRequested.Invoke(request);
    }

    /// <summary>
    /// Raised by <c>#connect</c> / <c>#reconnect</c> / <c>#lichconnect</c> from
    /// the command bar or a script. The App layer interprets the
    /// <see cref="ConnectRequest"/> (reconnect / saved profile / explicit
    /// credentials) and drives the actual connect.
    /// </summary>
    public event Action<ConnectRequest>? ConnectRequested;

    // ── IPluginHost (explicit — avoids name clashes with ICommandHost.Echo,
    //    the public State (GameState) and Variables (VariableEngine)) ──────────

    string Genie.Plugins.IPluginHost.HostVersion      => HostVersionString;
    int    Genie.Plugins.IPluginHost.InterfaceVersion => PluginInterfaceVersion;

    void Genie.Plugins.IPluginHost.Echo(string text) => RaiseEchoLine(text);

    void Genie.Plugins.IPluginHost.EchoToWindow(string window, string text)
    {
        // Raised BEFORE the echo so the host has recorded the origin by the time
        // the echo creates the panel (#367) — both are marshaled in this order.
        PluginWindowWritten?.Invoke(window);
        RaiseEchoToWindow(text, window, null);
    }

    /// <summary>A plugin wrote to a named window through
    /// <see cref="Genie.Plugins.IPluginHost.EchoToWindow"/> (public #367). Script
    /// <c>#echo &gt;name</c> reaches the same <see cref="EchoToWindow"/> event, so
    /// this is what lets the host tell a plugin's window from a script's.
    /// <see cref="SetPluginWindow"/> is plugin/extension-only and needs no twin.</summary>
    public event Action<string>? PluginWindowWritten;

    void Genie.Plugins.IPluginHost.SetWindow(string window, string content)
        => SetPluginWindow?.Invoke(window, content);

    /// <summary>Raised when a plugin replaces a named window's full contents
    /// (<see cref="Genie.Plugins.IPluginHost.SetWindow"/>). The App surfaces the
    /// window as a dock panel and swaps its text.</summary>
    public event Action<string, string>? SetPluginWindow;

    void Genie.Plugins.IPluginHost.SendCommand(string command) => Commands.ProcessInput(command);

    IReadOnlyDictionary<string, string> Genie.Plugins.IPluginHost.Variables
        => new Dictionary<string, string>(Scripts.Globals);

    string? Genie.Plugins.IPluginHost.GetVariable(string name)
        => Scripts.Globals.TryGetValue(name, out var v) ? v : Variables?.Store.Get(name);

    void Genie.Plugins.IPluginHost.SetVariable(string name, string value)
        => Scripts.Globals[name] = value ?? string.Empty;

    Genie.Plugins.IGameStateView Genie.Plugins.IPluginHost.State => _pluginStateView;

    void Genie.Plugins.IPluginHost.Log(string message) => RaiseEchoLine(message);

    // ── Public API ─────────────────────────────────────────────────────────────

    /// <summary>Serializes <see cref="ConnectAsync"/> so a manual connect racing
    /// the App's auto-reconnect can't interleave teardown / BuildConnection / dial
    /// (issue #88 / #46 Phase 3 — the "M5" re-entrancy guard). Last caller wins: a
    /// concurrent connect awaits the in-flight one, then runs.</summary>
    private readonly System.Threading.SemaphoreSlim _connectGate = new(1, 1);

    /// <summary>
    /// A <see cref="ConnectionMode.LichProxy"/> config with Genie 4's
    /// <c>lichserver</c> / <c>lichport</c> applied: where Lich waits for the game
    /// key. Only fields not set for this connect are filled (an empty host, a
    /// port of 0), so an explicit <c>--host=127.0.0.1</c> wins over the setting,
    /// and the host can apply this before an auto-launch and the connect then
    /// uses the same endpoint.
    /// <c>localhost</c> becomes <c>127.0.0.1</c>, the address Lich binds (a
    /// <c>::1</c> attempt first would only slow the connect down). Other modes
    /// come back unchanged.
    /// </summary>
    public ConnectionConfig WithLichSettings(ConnectionConfig cfg)
    {
        if (cfg.Mode != ConnectionMode.LichProxy) return cfg;

        var host = string.IsNullOrWhiteSpace(cfg.LichServerHost)
            ? (string.IsNullOrWhiteSpace(Config.LichServer) ? ConnectionConfig.DefaultLichServerHost : Config.LichServer.Trim())
            : cfg.LichServerHost.Trim();
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            host = ConnectionConfig.DefaultLichServerHost;

        // Filled with the port actually dialled, never left at 0, so a second
        // call (GenieCore.ConnectAsync after the App's own) can't read
        // #config lichport again: it may have changed during the auto-launch
        // wait in between. The host is filled the same way above.
        var port = cfg.LichServerPort > 0 ? cfg.LichServerPort
                 : Config.LichPort > 0   ? Config.LichPort
                 : LichGameProxy.ListenPort(cfg.GameCode);
        return cfg with { LichServerHost = host, LichServerPort = port };
    }

    /// <summary>
    /// Connect (or reconnect) using <paramref name="cfg"/>. Tears down any previous
    /// connection, resets the persistent game state in place, builds a fresh
    /// per-connection layer (<see cref="BuildConnection"/>), and dials. The engines,
    /// ScriptEngine, AutoMapper, Plugins, a running <c>.cmd</c>, and all script
    /// globals/rule state SURVIVE this — that's the persistent core (issue #88 /
    /// #46 Phase 3). The host builds one <see cref="GenieCore"/> per app session and
    /// calls this for every connect.
    /// </summary>
    public async Task ConnectAsync(ConnectionConfig cfg, CancellationToken ct = default,
                                   bool reloadRules = true, bool clearPerCharacter = true)
    {
        // Guard against overlapping connects (auto-reconnect racing a manual
        // connect, or a double-click): without this, two callers interleave and the
        // second BuildConnection clobbers the _connection the first just dialed.
        await _connectGate.WaitAsync(ct);
        try
        {
            await TeardownConnectionAsync();
            // Fresh session → clear the persistent state in place (consumers hold it by
            // reference). Transient world/vitals always reset; per-character identity +
            // live skill ranks only on a genuine character SWITCH (clearPerCharacter) —
            // a same-char reconnect or the first connect from offline keeps them so the
            // Mapper doesn't re-prompt for info/exp (issue #88 / #46 Phase 3, Change #4).
            _state.Reset(clearPerCharacter);
            _roomChangedSincePrompt = false;   // don't carry a dangling room-change flag across reconnect (PR #92)
            // On a character SWITCH, also drop the builtin trackers' accumulated
            // per-character state so the Experience/Active-Spells panels and their
            // $Skill.*/$SpellTimer.* globals don't bleed the previous character's data
            // into the next. A same-character reconnect / first-from-offline keeps it.
            if (clearPerCharacter)
            {
                Scripts.Extensions.DispatchReset();
                // The next character starts with a clean session model — carrying
                // one character's failure clusters or skill timeline into another's
                // session would produce confidently wrong findings.
                Insights.Reset();
            }
            // Every connect: the game has not said yet who is connected this time.
            Scripts.OnConnecting();
            // reloadRules drives the per-connection .cfg auto-load: replay the
            // connecting character's saved rules (true on first connect AND on a switch;
            // false on a same-char reconnect so runtime-added rules survive).
            BuildConnection(WithLichSettings(cfg), reloadRules);
            await _connection!.ConnectAsync(ct);
        }
        finally
        {
            _connectGate.Release();
        }
    }

    /// <summary>Persist the dialog layout mappings to the connected profile.
    /// Returns false rather than throwing — a settings write must not take the
    /// session down.</summary>
    public bool SaveDialogMappings() =>
        DialogMappings.Save(Path.Combine(
            Config.ConfigProfileDir, Dialogs.ServerDialogMappings.FileName));

    /// <summary>Persist the Healing panel settings to the connected profile and
    /// refresh their <c>GCTextBox*</c> globals (public #263). False on a write
    /// failure; the in-memory values stand.</summary>
    public bool SaveHealingSettings()
    {
        Healing.MirrorTo((name, value) => Scripts.Globals[name] = value);
        return Healing.Save(Path.Combine(Config.ConfigProfileDir, Health.HealingSettings.FileName));
    }

    /// <summary>
    /// Look up a variable the way a script's <c>$name</c> would see it — live
    /// globals first, then the <c>#var</c> store. Used by the Healing panel's
    /// Genie 4 <c>GCTextBox*</c> fallback.
    /// </summary>
    public string? LookupVariable(string name)
        => Scripts.Globals.TryGetValue(name, out var g) ? g : Variables.Store.Get(name);

    /// <summary>Prepare the persistent rule engines for a different character's
    /// shared and profile files. Presets start from the stock palette and
    /// system variables survive. A same-character reconnect skips this reset.</summary>
    public void ResetRuleEngines()
    {
        Classes.Clear();
        Variables.Store.ClearUserVariables();
        Aliases.Clear();
        Triggers.Clear();
        Highlights.Clear();
        NameHighlights.Clear();
        Presets.ResetToDefaults();
        Substitutes.Clear();
        Gags.Clear();
        Shunts.Clear();
        Macros.Clear();
    }

    /// <summary>
    /// Tear down ONLY the per-connection layer (connection, parser, state-engine and
    /// their subscriptions, mapper adapter, globals mirror, AI buffer). The engines,
    /// ScriptEngine, AutoMapper, Plugins and the relay subjects are left intact. A
    /// no-op when no connection has been built yet (cold start / offline).
    /// </summary>
    private async Task TeardownConnectionAsync()
    {
        // Stop feeding the relays FIRST: a disposing parser/connection must never
        // complete/error the persistent relay subjects the App is subscribed to.
        _gameEventsRelaySub?.Dispose(); _gameEventsRelaySub = null;
        _rawXmlRelaySub?.Dispose();     _rawXmlRelaySub     = null;
        _connStateRelaySub?.Dispose();  _connStateRelaySub  = null;
        _sentRelaySub?.Dispose();       _sentRelaySub       = null;

        _gameEventSub?.Dispose();    _gameEventSub    = null;
        _pluginXmlSub?.Dispose();    _pluginXmlSub    = null;
        _parserFeed?.Dispose();      _parserFeed      = null;
        _readEndSub?.Dispose();      _readEndSub      = null;
        // No read end will follow from this connection: never strand a script
        // that matched a line of its last read (public #433).
        RunOnLoop(() => Guard("scripts", () => Scripts.OnServerReadEnd()));
        _settingsInfoSub?.Dispose(); _settingsInfoSub = null;
        _flagsProbeSub?.Dispose();   _flagsProbeSub   = null;
        _gameHostSub?.Dispose();     _gameHostSub     = null;
        _globalsSync?.Dispose();     _globalsSync     = null;
        _skillHistory?.Dispose();    _skillHistory    = null;
        _mapperAdapter?.Dispose();   _mapperAdapter   = null;
        WindowLogs.CloseAll();       // write the tail, release the files (#270)
        _stateEngine?.Dispose();     _stateEngine     = null;
        _parser?.Dispose();          _parser          = null;

        var conn = _connection;
        _connection = null;
        if (conn is not null)
            await conn.DisposeAsync();

        // $connected must survive teardown ordering: when a still-live connection
        // is torn down (a #connect over an open session, app shutdown), the read
        // loop's finally emits Disconnected only DURING conn.DisposeAsync() above
        // — so this subscription is disposed after the connection, not with the
        // other subs, or that final event would land in an unsubscribed subject
        // and leave $connected stuck at "1" for scripts still running offline.
        _connectedVarSub?.Dispose(); _connectedVarSub = null;
    }

    /// <summary>
    /// Sends a raw game command, bypassing the alias/separator pipeline.
    /// Use <c>ProcessInput</c> for user-typed input. A no-op while disconnected.
    /// </summary>
    public async Task SendCommandAsync(string command, CancellationToken ct = default)
    {
        var conn = _connection;
        if (conn is null) return;   // offline → drop (issue #88)
        if (!command.Contains(';'))
        {
            await conn.SendCommandAsync(command, ct);
            return;
        }
        foreach (var part in command.Split(';'))
        {
            var trimmed = part.Trim();
            if (trimmed.Length > 0)
                await conn.SendCommandAsync(trimmed, ct);
        }
    }

    /// <summary>
    /// Route user input through the full command pipeline:
    /// alias expansion → separator split → #cmd routing → game send.
    /// </summary>
    /// <param name="typed">True only for a line the player typed on the command
    /// line; it may set <see cref="Config.GenieConfig.IsPlayerOnly"/> keys.</param>
    /// <param name="origin">What wrote the line, when it was not the player
    /// (for example a line a script put in the command bar): named in a
    /// refusal and by <c>#config tracesends</c>. Empty for typed input.</param>
    public void ProcessInput(string input, string? echoOverride = null, bool typed = false, string origin = "")
    {
        // #251: typed input runs on the game thread, interleaving with game
        // traffic at line boundaries (the loop item is the serialization unit,
        // as the dispatcher job used to be). Fire-and-forget is correct — the
        // feedback (echo, errors) arrives via events; the App renders the local
        // input echo itself at submit time, so typing feels instant under load.
        if (_loop is { IsOnLoop: false } loop)
        {
            loop.Post(() => ProcessInputCore(input, echoOverride, typed, origin));
            return;
        }
        ProcessInputCore(input, echoOverride, typed, origin);
    }

    private void ProcessInputCore(string input, string? echoOverride, bool typed, string origin = "")
    {
        // Console /commands owned by a built-in tracker (e.g. /spelltimer, /exp,
        // /tt) are handled client-side and never reach the game or the triggers.
        // Only offered at this genuine user-input boundary — programmatic sends go
        // straight to Commands.ProcessInput.
        if (!string.IsNullOrEmpty(input) && input.TrimStart().StartsWith('/')
            && Scripts.Extensions.DispatchSlashCommand(input))
            return;

        // External plugins see the typed line next (IGeniePlugin.OnInput) — each
        // may transform it or swallow it entirely (null), the Genie 4 ParseInput
        // contract. Command-driven plugins (e.g. InventoryView's /iv) depend on
        // this to keep their commands off the wire. EVERY typed line is offered
        // here; the script engine additionally offers its '/'-prefixed sends via
        // ScriptEngine.PluginInput (public #325) and the command engine offers
        // its own via CommandEngine.PluginInput (public #326), so a legacy
        // plugin's commands behave the same typed, scripted, aliased or
        // triggered. Only '/'-prefixed commands reach those two extra hooks;
        // EVERY typed line reaches this one. Re-entrancy is handled inside
        // PluginManager.DispatchInput — do NOT rely on call-path bypass for it.
        if (!string.IsNullOrEmpty(input))
        {
            var fromPlugins = Plugins.DispatchInput(input);
            if (fromPlugins is null) return;   // swallowed — no triggers, no game send
            input = fromPlugins;
        }

        // Triggers are NOT run on the typed line here. triggeroninput runs them
        // once, on the text as it is sent (SendToGame, as Genie 4 does in
        // ClassCommand_SendText). A second pass here made every typed line fire
        // its triggers twice, and fed typed # commands to triggers, which
        // Genie 4 never does.
        using var _ = origin.Length > 0 ? Commands.PushOrigin(origin) : null;
        Commands.ProcessInput(input, echoOverride, typed: typed);
    }

    /// <summary>Gracefully close the live connection (a no-op while disconnected).
    /// The core, engines, scripts and relay subscriptions stay alive — a subsequent
    /// <see cref="ConnectAsync(ConnectionConfig, CancellationToken)"/> tears the dead
    /// connection down and builds a fresh one.</summary>
    public Task DisconnectAsync()
        => _connection?.DisconnectAsync() ?? Task.CompletedTask;

    /// <summary>
    /// Attach or detach the mapper's room-resolution trace to match
    /// <c>#config mapperdebug</c>. Lines land in the game window like any other
    /// system echo, so the player can copy the stretch straight out of the log.
    /// </summary>
    private void SyncMapperDebug()
    {
        AutoMapper.Diagnostics = Config.MapperDebug ? msg => RaiseEchoLine(msg) : null;
        if (Config.MapperDebug)
            RaiseEchoLine("[mapper] Room-resolution trace ON. `#config mapperdebug off` to stop.");
    }

    /// <summary>
    /// Push the AutoMapper's current room/zone into the script globals
    /// (<c>$roomid</c> / <c>$zoneid</c> / <c>$zonename</c> / <c>$roomnote</c>).
    /// <c>$roomid</c> is the mapper node id (what <c>#goto</c> and scripts compare
    /// against), not the server's <c>$gameroomid</c>. <c>$roomid</c> and
    /// <c>$zoneid</c> default to <c>"0"</c> (and <c>$zonename</c>/<c>$roomnote</c>
    /// to empty) when there's no current node / unmapped zone (off-map),
    /// matching Genie 3/4 / Genie5.Kzin.
    /// </summary>
    /// <summary>
    /// Genie 4's room-entry echo (public #497): <c>Mapped exits: go gate,
    /// climb stairs</c> for the room's go/climb exits, and in Rising Mists
    /// <c>Mapped directions: …</c> for the rest, whether or not the map window
    /// is open. Coloured by the <c>automapper.exits</c> preset; a gag that
    /// matches the line hides it, which Genie 5 does not do for other echoes.
    /// </summary>
    private void EchoMappedExits()
    {
        if (AutoMapper.ViewIsBrowsing) return;
        var roomExits = Scripts.Globals.TryGetValue("roomexits", out var ex) ? ex : null;
        foreach (var line in MapperScriptVars.MappedExitLines(
                     AutoMapper.CurrentNode, MapperScriptVars.IsRisingMists(roomExits)))
        {
            if (Gags.ShouldGag(line)) continue;
            RaiseEchoLine(line, EchoKind.MapperExits);
        }
    }

    /// <summary>
    /// Genie 4's "Room description mismatch #id" (public #391): walking an
    /// arc reached the room by title, but the map holds other descriptions for
    /// it. Shown only while Record is on, when someone is working on the map,
    /// so it doesn't fill the window in normal play (a room's description can
    /// change with the weather or the time of day).
    /// </summary>
    private void EchoDescriptionMismatch(MapNode node)
    {
        if (!Config.AutoMapperRecord || AutoMapper.ViewIsBrowsing) return;
        RaiseEchoLine($"[mapper] Room description mismatch #{node.Id} (\"{node.Title}\").");
    }

    /// <summary>
    /// A mapper notice for the game window from outside the game loop (the
    /// App's map loading and room auto-detect, public #391): shown like
    /// Genie's other messages, on the game thread.
    /// </summary>
    public void EchoMapperNotice(string text) => RunOnLoop(() => RaiseEchoLine(text));

    private void SyncMapperGlobals()
    {
        // Mapper browse-hold: the DISPLAYED zone isn't where the character is.
        // Freeze the character-scoped globals at their last-known values —
        // overwriting them from the browsed map rewrote $zoneid under running
        // $zoneid-driven scripts (travel.cmd) and printed the browsed map's id
        // for `#echo $zoneid` (2026-08-06). The #45 off-map "0" semantics are
        // unaffected: genuine can't-place-you (not browsing) still writes 0s.
        if (AutoMapper.ViewIsBrowsing) return;

        var node = AutoMapper.CurrentNode;
        var zone = AutoMapper.ActiveZone;
        Scripts.Globals["roomid"]   = node?.Id.ToString() ?? "0";
        // $zoneid → "0" (not empty) when the active zone has no Genie 4 id,
        // matching $roomid's off-map default and the Genie 3/4 parity SaragosDR
        // asked for in #45 (both should read 0 when the mapper can't place you).
        Scripts.Globals["zoneid"]   = string.IsNullOrEmpty(zone?.Genie4Id) ? "0" : zone.Genie4Id;
        Scripts.Globals["zonename"] = zone?.Name ?? string.Empty;
        // $roomnote — the current room's map note/label (Genie 4 reserved var,
        // the last of the deferred mapper-sourced set from #45). Empty off-map.
        Scripts.Globals["roomnote"] = node?.Notes ?? string.Empty;
        // #498: the rest of Genie 4's set. $roomcolor is the room's map colour
        // (the automapper.node preset's background when it has none; that
        // preset off-map too, where Genie 4 left the last value). $northid …
        // $downid are where each compass exit leads, -1 for no exit and all
        // -1 off-map.
        Scripts.Globals["roomcolor"] = MapperScriptVars.RoomColor(
            node, Presets.GetBackground("automapper.node"));
        foreach (var (name, direction) in MapperScriptVars.ExitVariables)
            Scripts.Globals[name] = MapperScriptVars.ExitId(node, direction);
        // #497: the room's go/climb exits, |-joined; empty off-map.
        Scripts.Globals["roomportals"] = MapperScriptVars.RoomPortals(node);

        // #95: refresh the pathfinder's character class + circle from live state
        // so class/level-gated exits (climbs, swims, guild passages) actually
        // enforce once the game has told us who we are. Setting these once at
        // construction froze them at app-start (guild Unknown, circle 0).
        //  • Class comes straight from the live guild.
        //  • Circle is mirrored from the $circle global the InfoTracker fills in
        //    from `info` — nothing else assigns _state.Circle, so this is also
        //    what finally populates it for every other consumer (AI context,
        //    GameStateView). Guard on > 0 so a missing/zero circle never clobbers
        //    a good value back to 0.
        AutoMapper.CharacterClass = _state.Guild != Genie.Core.Models.DrGuild.Unknown
            ? _state.Guild.ToString()
            : null;
        if (Scripts.Globals.TryGetValue("circle", out var circleStr) &&
            int.TryParse(circleStr, out var circle) && circle > 0)
            _state.Circle = circle;
        AutoMapper.CharacterLevel = _state.Circle;
    }

    /// <summary>
    /// Set the Live Audit diagnostic mode (the <c>#audit</c> command). <c>On</c>
    /// tees raw XML + parsed events + live zone/room to
    /// <c>&lt;LogDir&gt;/live_audit.log</c>; <c>XmlHunting</c> adds the XML
    /// tag-coverage pass; <c>Off</c> stops. Returns the log path.
    /// </summary>
    public string SetLiveAudit(Diagnostics.AuditMode mode)
    {
        // Disable first so switching directly between On and XmlHunting takes
        // effect (Enable is a no-op while already enabled) and restarts the log.
        _liveAudit.Disable();
        if (mode == Diagnostics.AuditMode.On)         _liveAudit.Enable();
        else if (mode == Diagnostics.AuditMode.XmlHunting) _liveAudit.Enable(hunting: true);
        return _liveAudit.Path;
    }

    /// <summary>The Live Audit sink — exposed so the App can annotate it (e.g.
    /// the mapper's LoadStatus) into the same chronological stream.</summary>
    public Diagnostics.LiveAudit Audit => _liveAudit;

    /// <summary>App-shutdown disposal: tear down the per-connection layer (if any),
    /// then the persistent engines/relays/scripts. After this the core is dead — the
    /// host builds a new one only on a fresh app session.</summary>
    public async ValueTask DisposeAsync()
    {
        // Per-connection layer first (connection, parser, subs, mapper adapter, AI).
        await TeardownConnectionAsync();

        // Then the once-per-app layer. The game loop drains and joins BEFORE the
        // relay subjects are completed/disposed below, so a queued pipeline item
        // can't land on a dead relay.
        WindowLogs.Dispose();        // stop the flush timer (teardown closed the files)
        _insightsEventsSub?.Dispose();
        _insightsSentSub?.Dispose();
        _heartbeat?.Dispose();
        _heartbeat = null;
        _loop?.Dispose();
        _liveAudit.Dispose();
        AutoMapper.CurrentNodeChanged -= SyncMapperGlobals;
        AutoMapper.RoomLocated        -= EchoMappedExits;
        AutoMapper.DescriptionMismatch -= EchoDescriptionMismatch;
        Plugins.Shutdown();
        // The built-ins too: the Spell Timer writes what it could not write yet.
        Scripts.Extensions.Shutdown();
        Scripts.StopAll();

        // Complete the relay subjects so any lingering subscriber sees the stream
        // end (the feed subs were already disposed by TeardownConnectionAsync).
        _gameEventsRelay.OnCompleted();
        _rawXmlRelay.OnCompleted();
        _connStateRelay.OnCompleted();
        _sentRelay.OnCompleted();
        _gameEventsRelay.Dispose();
        _rawXmlRelay.Dispose();
        _connStateRelay.Dispose();
        _sentRelay.Dispose();
    }
}
