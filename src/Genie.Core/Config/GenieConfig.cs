using Genie.Core.Runtime;
using Genie.Core.Utility;
using Genie.Core.Parsing;

namespace Genie.Core.Config;

public sealed class GenieConfig
{
    private readonly LocalDirectoryService _localDirectory;

    public GenieConfig(LocalDirectoryService localDirectory)
    {
        _localDirectory = localDirectory;
    }

    public event Action<ConfigFieldUpdated>? ConfigChanged;

    public char ScriptChar { get; set; } = '.';
    public char SeparatorChar { get; set; } = ';';
    public char CommandChar { get; set; } = '#';
    public bool TriggerOnInput { get; set; } = true;

    /// <summary>Warn when a command sent to the game still contains an unexpanded
    /// <c>%var</c>/<c>$var</c> — an undefined variable that leaked through
    /// substitution and is going out literally (e.g. a script's
    /// <c>put go %offtransport</c> sent verbatim because <c>%offtransport</c> was
    /// never set, which DR answers with "What were you referring to?"). Default
    /// on; <c>#config warnrawvars false</c> silences it.</summary>
    public bool WarnRawVars { get; set; } = true;

    /// <summary>Echo every command leaving Genie with the ORIGIN that produced
    /// it — typed / script / trigger / alias / macro / queue / plugin (public
    /// #306). Off by default; <c>#config tracesends true</c> turns it on.
    ///
    /// <para>This exists because a whole class of bug — a command the user
    /// never typed, going out unechoed — is otherwise undiagnosable from the
    /// user's side. The reporter on #306 asked it directly ("is there a way to
    /// tell what command it's trying to send?"), and #256 (the OOC verb
    /// triple-send) would have been self-diagnosing with it. Phantom sends are
    /// by definition NOT locally echoed, so the ordinary game window tells you
    /// nothing; this prints them where you can see them.</para></summary>
    public bool TraceSends { get; set; } = false;

    /// <summary>Genie 4 <c>mycommandchar</c> (Config.cs:17, default '/'):
    /// input starting with this char is echoed and run through the
    /// trigger/action pipeline (see <see cref="TriggerOnInput"/>) but NEVER
    /// sent to the game — "for trigger systems and such". Menu scripts that
    /// capture typed replies (mm_train's <c>~value</c> convention) pair with
    /// <c>#config mycommandchar ~</c> so the reply doesn't reach DR and draw
    /// a "Please rephrase that command."</summary>
    public char MyCommandChar { get; set; } = '/';

    /// <summary>Master enables for the five user rule engines (File ▸ Master
    /// Toggles / <c>#config triggers off</c> …). Rule sets stay loaded and
    /// editable while off — the engines just skip applying them. All default ON
    /// (Genie 4 parity).</summary>
    public bool EnableHighlights { get; set; } = true;
    /// <inheritdoc cref="EnableHighlights"/>
    public bool EnableTriggers { get; set; } = true;
    /// <inheritdoc cref="EnableHighlights"/>
    public bool EnableSubstitutes { get; set; } = true;
    /// <inheritdoc cref="EnableHighlights"/>
    public bool EnableGags { get; set; } = true;
    /// <inheritdoc cref="EnableHighlights"/>
    public bool EnableAliases { get; set; } = true;
    /// <summary>Game-window scrollback cap — how many rendered lines to keep
    /// before trimming the oldest. Genie 5 setting (the Genie 4 <c>maxrowbuffer</c>
    /// was a WinForms paint-batch knob with no Avalonia equivalent). Clamped to
    /// [100, 100000] on set.</summary>
    public int ScrollbackLines { get; set; } = 2000;
    /// <summary>Render the main Game window with AvaloniaEdit instead of the
    /// per-line ItemsControl. Experimental; default off. The legacy renderer
    /// stays the shipped path until parity is proven. Read ONCE, when the dock
    /// layout is built — swapping renderers under a populated buffer is not
    /// worth the complexity, so changing it needs a restart.</summary>
    public bool UseEditorGameWindow { get; set; }
    /// <summary>Render the Raw XML window with AvaloniaEdit instead of the
    /// per-line ItemsControl. Same experimental contract as
    /// <see cref="UseEditorGameWindow"/> — default off, read ONCE when the dock
    /// layout is built, so changing it needs a restart.</summary>
    public bool UseEditorRawXmlWindow { get; set; }
    /// <summary>Render every Stream window (Logons, Talk, Whispers, ...) with
    /// AvaloniaEdit instead of the per-line ItemsControl. One flag governs all
    /// 12 StreamTool instances. Same experimental contract as
    /// <see cref="UseEditorGameWindow"/> — default off, read ONCE when the dock
    /// layout is built, so changing it needs a restart.</summary>
    public bool UseEditorStreamWindow { get; set; }
    public bool ShowSpellTimer { get; set; } = true;
    /// <summary>Built-in Experience tracker ($Skill.* / $TDPs globals + "Experience"
    /// dock panel). Default on. Was the external Plugin_EXPTrackerV5, now in Core.</summary>
    public bool ShowExperience { get; set; } = true;
    /// <summary>Experience-window line density (Genie 4 EXPTracker parity). Higher =
    /// shorter line. 0 = Full (rank, %, learning word, count); 1 = drop the (n/34)
    /// count; 2 = numbers only (rank + %); 3 = short skill names + rank + %;
    /// 4 = Brief (short name + rank). Read by
    /// <see cref="Extensions.Builtin.ExperienceExtension"/> on render.</summary>
    public int ExperienceDensity { get; set; }
    /// <summary>Experience-window rank-gain tracking (Genie 4 EXPTracker parity, #144).
    /// When on, each learning row shows the ranks gained since the session started and
    /// the panel adds a session total. Default off. Read by
    /// <see cref="Extensions.Builtin.ExperienceExtension"/> on render.</summary>
    public bool ExperienceTrackGain { get; set; }
    /// <summary>Experience-window summary placement (Genie 4 EXPTracker parity). When on,
    /// the "Learning Skills: N / Locked / Session" summary drops to a footer beneath the
    /// skill list — the classic G4 EXPTracker look — instead of the G5 header up top.
    /// Default off (keep the current G5 layout). Read by
    /// <see cref="Extensions.Builtin.ExperienceExtension"/> on render.</summary>
    public bool ExperienceG4Layout { get; set; }
    /// <summary>Experience-window config bar (the Density slider / Track gain /
    /// G4 layout strip across the top of the panel). Default on. Pure UI —
    /// hides the controls to reclaim the row, the settings behind them still
    /// apply. Toggled from the Experience window's right-click menu.</summary>
    public bool ExperienceConfigBar { get; set; } = true;
    /// <summary>Experience-window sort mode (Genie 4 EXPTracker's
    /// <c>$ExpTracker.SortType</c>, public #272): 0 = A to Z, 1 = Left to Right
    /// (DR's own `exp` table order — Armor, Weapons, Magic, Survival, Lore),
    /// 2 = Learning Rate high→low, 3 = Learning Rate low→high. Default 2 —
    /// the order Genie 5 has always shown, so existing panels don't reshuffle.</summary>
    public int ExperienceSort { get; set; } = 2;
    /// <summary>Category order for Experience sort mode 1 (Left to Right) — a
    /// comma list over <c>armor, weapons, magic, survival, lore</c>. Reordering it
    /// yields the "Weapons first" / "Magic first" variants without extra modes
    /// (public #272). Categories left out keep their relative Genie 4 order after
    /// the listed ones; unknown skills always sort last.</summary>
    public string ExperienceSortOrder { get; set; } = "armor,weapons,magic,survival,lore";
    /// <summary>Echo experience pulses to the game window (Genie 4 EXPTracker's
    /// <c>$ExpTracker.EchoExp</c>, public #272): each prompt flushes one
    /// <c>Learned: Skill(+2), …</c> line for mindstate gains and a
    /// <c>Pulsed: Skill(-1), …</c> line for drains. Display-only unless
    /// <see cref="ExperienceEchoParse"/> is also on. Default off.</summary>
    public bool ExperienceEcho { get; set; }
    /// <summary>Feed the pulse-echo lines to script actions/triggers/matchwait
    /// as well (Genie 4 EXPTracker's extra <c>#parse Learned: …</c> leg).
    /// Deliberately a separate opt-in: in live combat the synthetic lines hit
    /// the parse pipeline every prompt, and a running combat script whose
    /// action/match patterns brush against them fires commands each pulse —
    /// the 2026-08-29 smoke walk flooded DR into a disconnect this way with
    /// uber running. Default off; display echo works without it.</summary>
    public bool ExperienceEchoParse { get; set; }
    /// <summary>Show rested experience in the Experience window's summary
    /// (Genie 4 EXPTracker's <c>DisplayREXP</c>, public #272): the stored /
    /// usable / cycle-refresh times DR pushes in the <c>exp rexp</c> component.
    /// The $RestedEXP.* globals populate regardless. Default off.</summary>
    public bool ExperienceRested { get; set; }
    /// <summary>Built-in Time Tracker (Elanthian time / sky "Time Tracker" dock panel).
    /// Default on. Was the external Plugin_TimeTrackerV5, now in Core.</summary>
    public bool ShowTimeTracker { get; set; } = true;
    public bool AutoLog { get; set; } = true;
    public bool ClassicConnect { get; set; } = true;
    public string Editor { get; set; } = "notepad.exe";
    /// <summary>Open scripts in an external program instead of the built-in
    /// script editor (public #243): <c>#edit</c>, the Script Manager's Edit and
    /// the Script Bar pencil then use Display Settings → Editor Path, then
    /// <see cref="Editor"/>, then the OS default, as before the built-in editor
    /// existed. Default off.</summary>
    public bool ExternalEditor { get; set; }
    /// <summary>Named window that script <c>[dbg:N]</c> trace lines go to instead
    /// of the Game window (public #366) — any name <c>#echo &gt;window</c> accepts,
    /// created on first use. Empty (the default) keeps them in the Game window;
    /// <c>#config scriptdebugwindow none</c> (or main / game / off) clears it.</summary>
    public string ScriptDebugWindow { get; set; } = "";
    /// <summary>Show map spoilers (public #254): search / objsearch / quick-send arcs
    /// on the canvas and in Less Obvious Paths. Default on — today's behaviour; off
    /// lets a new player use the mapper without secrets pre-revealed.</summary>
    public bool ShowMapSpoilers { get; set; } = true;
    /// <summary>Keep <c>#goto</c> from routing through those arcs (public #254), so a
    /// walk can't lead a new player through a secret either. Default off.</summary>
    public bool AvoidMapSpoilers { get; set; }
    public string Prompt { get; set; } = "> ";
    public bool PromptBreak { get; set; } = true;
    public bool PromptForce { get; set; } = true;
    public bool Condensed { get; set; }
    /// <summary>The two death markers from Genie 4, escaped for regex matching.
    /// The Mobs panel's Restore defaults resets to this.</summary>
    public const string DefaultIgnoreMonsterList = @"appears dead|\(dead\)";
    public string IgnoreMonsterList { get; set; } = DefaultIgnoreMonsterList;

    /// <summary>
    /// Split a pipe-joined regex (the <see cref="IgnoreMonsterList"/> format)
    /// on its TOP-LEVEL <c>|</c> alternatives only — a naive Split('|') would
    /// break apart groups like <c>(rat|hog)</c>. Tracks escapes, character
    /// classes, and group nesting; empty alternatives are dropped. The inverse
    /// of <c>string.Join("|", …)</c>, used by the Mobs-panel ignore-list
    /// editor to show one alternative per row.
    /// </summary>
    public static List<string> SplitTopLevelAlternatives(string pattern)
    {
        var parts = new List<string>();
        if (string.IsNullOrWhiteSpace(pattern)) return parts;

        var current = new System.Text.StringBuilder();
        var depth   = 0;
        var inClass = false;
        var escaped = false;

        foreach (var ch in pattern)
        {
            if (escaped) { current.Append(ch); escaped = false; continue; }
            switch (ch)
            {
                case '\\':                                  current.Append(ch); escaped = true; break;
                case '[' when !inClass:                     current.Append(ch); inClass = true; break;
                case ']' when inClass:                      current.Append(ch); inClass = false; break;
                case '(' when !inClass:                     current.Append(ch); depth++; break;
                case ')' when !inClass && depth > 0:        current.Append(ch); depth--; break;
                case '|' when !inClass && depth == 0:
                    if (current.Length > 0) parts.Add(current.ToString());
                    current.Clear();
                    break;
                default:                                    current.Append(ch); break;
            }
        }
        if (current.Length > 0) parts.Add(current.ToString());
        return parts;
    }
    public int ScriptTimeout { get; set; } = 5000;
    public int MaxGoSubDepth { get; set; } = 50;
    public bool Reconnect { get; set; } = true;
    public bool IgnoreCloseAlert { get; set; }
    public bool PlaySounds { get; set; } = true;
    public bool KeepInput { get; set; }
    public bool AbortDupeScript { get; set; } = true;
    /// <summary>Suppress non-fatal script-engine warnings (bad-condition / malformed-if
    /// advisories) — Genie 4 <c>ignorescriptwarnings</c> (#151). Default off (warnings
    /// shown). Hard errors and script-abort notices are always shown.</summary>
    public bool IgnoreScriptWarnings { get; set; }
    public bool ParseGameOnly { get; set; }

    /// <summary>Silently probe the DR <c>flags</c> verb once at connect and warn
    /// if any stream-affecting flag differs from the parser's verified baseline
    /// (issue #29). Default on; the probe is suppressed from display and skipped
    /// in Wizard/plain-text mode. Toggle with <c>#config flagscheck on|off</c>.</summary>
    public bool FlagsCheck { get; set; } = true;

    /// <summary>The mapper's master switch — Genie 4's <c>automapper</c> setting
    /// (File ▸ AutoMapper Enabled there; Maps ▸ AutoMapper Settings ▸ Enable here).
    /// When off, game text and sent commands are not passed to the mapper, so it
    /// stops tracking the room ($roomid and the other mapper variables keep their
    /// last values), and <c>#goto</c> / <c>#mapper</c> reply that the mapper is
    /// disabled. <strong>Default on</strong>, as in Genie 4, and saved like any
    /// other setting. It never changes Record mode: that is
    /// <see cref="AutoMapperRecord"/> (#401).</summary>
    public bool AutoMapper { get; set; } = true;

    /// <summary>Record mode — "auto-map as you walk": the engine creates new
    /// nodes for rooms the loaded zone doesn't contain, instead of staying
    /// lookup-only. Read into <c>AutoMapperEngine.IsEnabled</c> at mapper attach
    /// and followed live from there (#274); the ⏺ Record toggle and
    /// <c>#mapper record</c> write back here. Set with
    /// <c>#config automapperrecord true|false</c>.
    /// <para><strong>Default off</strong>, matching the engine's own default and
    /// the reasoning at <c>AutoMapperEngine</c>'s match branch: an imported
    /// community map is read-only until the user opts in, so a wrong match can't
    /// silently mutate the right node and fork the map from upstream. The value is
    /// session-only: <see cref="Load"/> ignores it and <see cref="Save"/> writes
    /// <c>False</c>, so every launch starts with Record off. Record edits the
    /// loaded map in memory, which is easy to leave on by accident and then
    /// pollute (teleport arrivals, wrong-match arcs).</para>
    /// <para>Until #401 this was the <c>automapper</c> key, which in Genie 4 was
    /// the mapper's on/off switch; scripts written for Genie 4 run
    /// <c>#config automapper true</c> and were turning Record on.</para></summary>
    public bool AutoMapperRecord { get; set; }

    /// <summary>Opacity (0–255) of the ghost rooms drawn for the floors directly
    /// above and below the current level; 0 hides them (single-level view).
    /// Applied live via <c>ConfigFieldUpdated.AutoMapper</c> (#275).</summary>
    public int AutoMapperAlpha { get; set; } = 255;

    /// <summary>When <c>true</c> (default), <c>#goto</c> hands the walk to the
    /// community <c>automapper.cmd</c> script whenever one exists in the Scripts
    /// (or repo-scripts) directory — Genie 4 parity, so map special-move
    /// directives (<c>script ggbypass</c>, <c>ice nw</c>, …) and the script's
    /// pacing globals are honored. When the script is absent the built-in
    /// walker drives the path; <c>#config automapperscript false</c> forces the
    /// built-in walker always. Cross-zone gotos always use the built-in walker.</summary>
    public bool AutoMapperScript { get; set; } = true;

    /// <summary>When <c>true</c>, the connection sequence emits its granular
    /// per-step SGE protocol marks (<c>→K sent</c>, <c>←32-byte key</c>,
    /// <c>→auth</c>, TCP/TLS handshake timings…) into the game window. The
    /// high-level connect status lines show regardless. Default OFF — a normal
    /// login stays quiet; flip on to capture a full trace when diagnosing a
    /// connection stall (<c>#config conndebug true</c>). Complementary to
    /// <see cref="LichDebug"/> for Lich connection diagnosis.</summary>
    public bool ConnDebug { get; set; }

    /// <summary>Seconds of total server silence before the connection is declared
    /// dead (the app-level activity watchdog in <c>GameConnection</c>). DR's
    /// server never goes quiet for more than ~30s on a healthy link (prompt/vitals
    /// heartbeats), but it can end a session WITHOUT closing the TCP socket — the
    /// peer keeps ACKing keepalive probes while the game stream is dead, so TCP
    /// keepalive never fires and the client shows Connected (and <c>$connected</c>
    /// stays 1) indefinitely. Default 300 (5 min, &gt;10× the observed worst-case
    /// gap); clamped to 60–3600; <c>0</c> disables the watchdog entirely.
    /// <c>#config activitytimeout</c>.</summary>
    public int ActivityTimeout { get; set; } = 300;

    /// <summary>Run the game pipeline (read loop → parser → state → scripts →
    /// triggers → plugins) on a dedicated game thread instead of the UI thread
    /// (#251 / docs/internal/GAME_THREAD_DESIGN.md). Default ON. The loop is
    /// core-lifetime, so a change takes effect at the next app launch —
    /// <c>#config gamethread off</c> is the escape hatch if the beta misbehaves.</summary>
    public bool GameThread { get; set; } = true;

    /// <summary>
    /// Optional safeguard for click-to-walk / <c>#goto</c> traversal: when
    /// <c>true</c>, an in-progress auto-walk pauses itself after the window
    /// has been unfocused for <see cref="AutoWalkUnfocusSeconds"/> seconds
    /// (the user clicks Resume to continue). <strong>Default OFF</strong> —
    /// DR's Scripting Policy asks players to be *responsive to the game*, not
    /// to keep the client window focused, so this is purely opt-in for users
    /// who want an extra idle backstop. Genie's job is to be a good frontend;
    /// staying within policy is the player's call.
    /// </summary>
    public bool AutoWalkPauseOnUnfocus { get; set; }

    /// <summary>Seconds of window-unfocus before <see cref="AutoWalkPauseOnUnfocus"/>
    /// pauses an active auto-walk. Minimum 60; only consulted when the toggle
    /// is on.</summary>
    public int AutoWalkUnfocusSeconds { get; set; } = 60;
    public double RoundTimeOffset { get; set; }

    /// <summary>Injuries panel layout: true = assembled body figure, false =
    /// the 4×4 part grid (default). Set from the panel's Figure-layout toggle
    /// or <c>#config injurieslayout figure|grid</c>.</summary>
    public bool InjuriesFigureLayout { get; set; }
    /// <summary>Objects panel (#329): include the room's creatures in the list.
    /// OFF by default — the Mobs panel already covers creatures, so the two
    /// windows don't repeat each other (the reporter's call). Turning it on
    /// gives the Genie 4 window's behaviour, everything after "You also see:",
    /// with creatures in the <c>creatures</c> preset colour. Set from the
    /// panel's Include-creatures checkbox or
    /// <c>#config objectscreatures on|off</c>.</summary>
    public bool ObjectsShowCreatures { get; set; }
    /// <summary>Objects-panel config bar (the "OBJECTS (n)" header row with the
    /// Creatures checkbox across the top of the panel). Default on. Pure UI —
    /// hides the row to reclaim it for the list, the setting behind it still
    /// applies. Toggled from the Objects window's right-click menu
    /// ("Show Config Bar") or <c>#config objectsconfigbar on|off</c>.</summary>
    public bool ObjectsConfigBar { get; set; } = true;
    public bool ShowLinks { get; set; } = true;
    /// <summary>MonsterBold (#131): render DR's &lt;pushBold&gt; creature names /
    /// combat hits in bold + the <c>creatures</c> preset colour, in every window
    /// that shows them. On by default (Wrayth / Genie 3-4 parity).</summary>
    public bool MonsterBold { get; set; } = true;
    /// <summary>Server-driven dialog windows master toggle (#156). Off = no
    /// dialog window renders and no first-seen prompt appears; the state engine
    /// keeps buffering, so turning it back on opens every mapped dialog up to
    /// date. Per-dialog decisions live in <c>dialogmappings.json</c> and are
    /// untouched either way. <c>#config serverdialogs on|off</c>.</summary>
    public bool ServerDialogs { get; set; } = true;
    public bool ShowImages { get; set; } = true;
    public bool WebLinkSafety { get; set; } = true;
    public bool SizeInputToGame { get; set; }
    /// <summary>Copy on select, as in Genie 4: releasing the mouse after
    /// dragging over text in the game window puts the selection on the
    /// clipboard, and a brief "copied N chars to clipboard" notice says so.
    /// Default on. Off, a selection is only copied by Ctrl+C or the window
    /// menu's Copy. Read at each mouse release, so
    /// <c>#config copyonselect on|off</c> applies to the next drag.</summary>
    public bool CopyOnSelect { get; set; } = true;

    /// <summary>Genie 4's fixed value, and the default here.</summary>
    public const int DefaultHistoryMinLength = 3;

    /// <summary>The shortest command the command bar keeps for Up-arrow recall
    /// (public #509). Genie 4 left out anything under 3 characters, so walking
    /// by hand (<c>n</c>, <c>ne</c>, <c>go</c>) did not bury the commands worth
    /// repeating; a shorter one is still sent. <c>#config historyminlength 1</c>
    /// keeps every command. Read at each submit.</summary>
    public int HistoryMinLength { get; set; } = DefaultHistoryMinLength;
    public bool UpdateMapperScripts { get; set; }
    /// <summary>Keep the main window above all other applications (Genie 4's
    /// <c>alwaysontop</c> key). The App binds <c>Window.Topmost</c> to its
    /// display.json copy of this flag (so it applies at launch, before the core
    /// exists) and keeps the two in sync: <c>#config alwaysontop on|off</c> /
    /// <c>#config load</c> update the window live via
    /// <see cref="ConfigFieldUpdated.AlwaysOnTop"/>, and the Layout-menu toggle
    /// writes back here. When the stores disagree at core build, display.json
    /// wins.</summary>
    public bool AlwaysOnTop { get; set; }
    /// <summary>Keep scrollbars at full width instead of auto-hiding (public #365).
    /// Genie 5 key mirroring <c>DisplaySettings.AlwaysShowScrollbars</c> the same
    /// way <see cref="AlwaysOnTop"/> does: display.json wins at core build, and
    /// <c>#config alwaysshowscrollbars on|off</c> applies live via
    /// <see cref="ConfigFieldUpdated.AlwaysShowScrollbars"/>.</summary>
    public bool AlwaysShowScrollbars { get; set; }
    /// <summary>Open the "Disconnected" popup when a session ends (public #555).
    /// Genie 5 key mirroring <c>DisplaySettings.ShowDisconnectPopup</c> (Layout ▸
    /// Disconnect Popup) the way <see cref="AlwaysShowScrollbars"/> does:
    /// display.json wins at core build, and <c>#config disconnectpopup on|off</c>
    /// applies live via <see cref="ConfigFieldUpdated.DisconnectPopup"/>. Off by
    /// default, as Genie 4 had no popup; the timestamped <c>disconnected</c>
    /// line is printed either way.</summary>
    public bool DisconnectPopup { get; set; }
    public bool CheckForUpdates { get; set; } = true;
    public bool AutoUpdate { get; set; }
    public string ScriptExtension { get; set; } = "cmd";
    public string ConnectScript { get; set; } = string.Empty;

    /// <summary>
    /// Front-end identifier sent in the post-auth FE handshake (e.g.
    /// <c>FE:GENIE</c> or <c>FE:WRAYTH</c>). DR gates some features on this —
    /// server-side toggles like <c>EXPBRIEF</c> and richer <c>&lt;d cmd&gt;</c>
    /// click markup are only granted to clients identifying as Wrayth. For DR the
    /// value is <c>WRAYTH</c> (Genie 4's own DR handshake, Core/Game.cs:3218) —
    /// NOT <c>STORM</c>/<c>STORMFRONT</c>, which is the GemStone-side name and does
    /// NOT unlock DR's Wrayth gate (verified live 2026-08-01). Default matches
    /// Genie 4 (<c>GENIE</c>). Set via <c>#config frontend wrayth</c>, then reconnect.
    /// </summary>
    public string FrontEndIdentifier { get; set; } = "GENIE";

    // ── Lich auto-launch (#lc / #lconnect / #lichconnect) ────────────────────
    // Genie 4 parity: its #lc / #lichconnect starts the Lich Ruby proxy for you
    // (cmd → ruby → lich.rbw), waits, then connects. Genie 5's #lichconnect
    // historically only *attached* to an already-running Lich. These keys add
    // the "start Lich for me" half — opt-in and idempotent: with the toggle on,
    // a LichHeadless connect launches Lich ONLY if its port isn't already
    // listening (so a manually-started Lich is just attached to, unchanged).

    /// <summary>Master opt-in for auto-starting Lich on a <c>#lc</c> /
    /// <c>#lconnect</c> / <c>#lichconnect</c> connect. Default OFF — with it off,
    /// those verbs behave as before (attach to an already-running Lich). When on,
    /// the connect launches Lich (via <see cref="LichRubyPath"/> +
    /// <see cref="LichPath"/> + <see cref="LichArguments"/>) if nothing is already
    /// listening on the Lich host/port, waits up to <see cref="LichStartPause"/>
    /// seconds for it to come up, then connects. <c>#config lichautolaunch on</c>.</summary>
    public bool LichAutoLaunch { get; set; }

    /// <summary>Path to the Ruby executable used to run Lich. Empty = rely on
    /// <c>ruby</c> being on the system PATH (the common case on macOS/Linux).
    /// Only validated (must exist) when non-empty. <c>#config lichruby {path}</c>.</summary>
    public string LichRubyPath { get; set; } = string.Empty;

    /// <summary>Path to the Lich script to launch (e.g. <c>lich.rbw</c> on
    /// Windows, <c>lich.rb</c> elsewhere). Required for auto-launch. Genie 4's
    /// <c>LichPath</c>. <c>#config lichpath {path}</c>.</summary>
    public string LichPath { get; set; } = string.Empty;

    /// <summary>Extra arguments passed to Lich after the script path (e.g.
    /// <c>--login MyChar --without-frontend --detachable-client=8000</c>).
    /// Supports <c>{character}</c> and <c>{port}</c> placeholders, expanded at
    /// auto-launch from the profile's Character field and the port Lich listens on
    /// (e.g. <c>--login {character} --dragonrealms --genie --headless {port}</c>).
    /// Genie 4's <c>LichArguments</c>. <c>#config lichargs {args}</c>.</summary>
    public string LichArguments { get; set; } = string.Empty;

    /// <summary>Maximum seconds to wait for the Lich port to open after
    /// launching it, before giving up. Clamped 1–120. Genie 4's
    /// <c>LichStartPause</c> (a fixed sleep); Genie 5 polls the port and returns
    /// as soon as it's up, so this is an upper bound. <c>#config lichstartpause N</c>.
    /// Default 15, and the launcher never waits less than
    /// <see cref="Connection.LichLauncher.MinStartPauseSeconds"/> (public #682): 8
    /// was too short for some Lich installs, and a longer limit costs nothing
    /// because the wait ends as soon as the port opens or Lich exits.</summary>
    public int LichStartPause { get; set; } = 15;

    /// <summary>Genie 4's <c>lichserver</c>: where a Lich started the Genie 4 way
    /// (<c>--genie</c>, no <c>--login</c>) waits for the game key, used by the
    /// "Lich proxy (Genie 4 style)" mode (<see cref="Connection.ConnectionMode.LichProxy"/>).
    /// Default <c>127.0.0.1</c>; <c>localhost</c> means the same. Not a headless Lich's
    /// endpoint, which is the profile's host and port. <c>#config lichserver {host}</c>.</summary>
    public string LichServer { get; set; } = Connection.ConnectionConfig.DefaultLichServerHost;

    /// <summary>Genie 4's <c>lichport</c>: the port of that Lich. 0 (the default)
    /// is the connecting instance's game port, where Lich listens for its instance
    /// flags: 11024 Prime, 11124 Platinum, 11324 The Fallen, 11624 Test. Genie 4
    /// used one port for every instance; set this only for a Lich that listens
    /// elsewhere. <c>#config lichport {port}</c>, <c>#config lichport 0</c> to reset.</summary>
    public int LichPort { get; set; }

    /// <summary>When <c>true</c> and Genie auto-launched (owns) Lich, new lines
    /// from that session's <c>temp/debug-*.log</c> are mirrored into the game
    /// window with a <c>[lich-debug]</c> prefix for the whole owned session.
    /// Default OFF. Independent of <see cref="ConnDebug"/> — enable both for a
    /// full Lich connection diagnosis. <c>#config lichdebug true</c>.</summary>
    public bool LichDebug { get; set; }

    /// <summary>When <c>true</c>, the automapper echoes one <c>[mapper]</c> trace
    /// line per server turn: the room block it received, which change triggered a
    /// re-resolve (or that it was suppressed for having no delta), and which
    /// matching tier placed the player. Default OFF. This is the only way to tell
    /// the three "map stopped following me" failures apart from the outside —
    /// suppressed update, wrong match, or no room data at all.
    /// <c>#config mapperdebug true</c>.</summary>
    public bool MapperDebug { get; set; }

    public string ScriptDirRaw { get; set; } = "Scripts";

    /// <summary>Where the Scripts updater pulls repo scripts to (issue #221).
    /// Empty (the default) = pull straight into <see cref="ScriptDir"/>, the
    /// pre-#221 behavior. When set, repo pulls land here instead and the script
    /// engine resolves names from <see cref="ScriptDir"/> first, then falls
    /// back to this folder — so a locally-edited copy in ScriptDir shadows the
    /// repo copy and survives updates. <c>#config reposcriptdir</c>.</summary>
    public string RepoScriptDirRaw { get; set; } = "";
    public string SoundDirRaw { get; set; } = "Sounds";
    public string TtsVoiceDirRaw { get; set; } = "Voices";
    public string ArtDirRaw { get; set; } = "Art";
    public string PluginDirRaw { get; set; } = "Plugins";
    public string MapDirRaw { get; set; } = "Maps";
    public string ConfigDirRaw { get; set; } = "Config";
    public string ProfileConfigDirRaw { get; set; } = "Config";
    public string LogDirRaw { get; set; } = "Logs";

    public string ScriptDir => _localDirectory.Current.ResolvePath(ScriptDirRaw);

    /// <summary>Resolved repo-scripts pull target — <see cref="ScriptDir"/>
    /// when <see cref="RepoScriptDirRaw"/> is blank (feature off), else the
    /// configured folder resolved the same way ScriptDir is.</summary>
    public string RepoScriptDir => string.IsNullOrWhiteSpace(RepoScriptDirRaw)
        ? ScriptDir
        : _localDirectory.Current.ResolvePath(RepoScriptDirRaw);
    public string SoundDir => _localDirectory.Current.ResolvePath(SoundDirRaw);
    /// <summary>Local dir holding sherpa-onnx Piper voice models for TTS
    /// (one subfolder per voice: <c>.onnx</c> + <c>tokens.txt</c> +
    /// <c>espeak-ng-data/</c>). Backs <c>#speak</c> and per-stream read-aloud.</summary>
    public string TtsVoiceDir => _localDirectory.Current.ResolvePath(TtsVoiceDirRaw);

    /// <summary>Selected TTS voice — the folder name under
    /// <see cref="TtsVoiceDir"/> (e.g. <c>vits-piper-en_US-lessac-medium</c>).
    /// Empty = use the first installed voice found. Set by <c>#tts use</c>.
    /// A voice installed on the computer itself (SAPI5 / say / spd-say, public
    /// #368) is stored as <c>system:&lt;name&gt;</c>; a bare value is always a
    /// Piper folder, so older settings load unchanged.</summary>
    public string TtsVoice { get; set; } = "";

    /// <summary>Master switch for per-stream read-aloud (auto-speak game text).
    /// Off by default — opt-in. <c>#speak</c> works regardless. <c>#tts read</c>.</summary>
    public bool TtsRead { get; set; }

    /// <summary>Comma-separated streams read aloud when <see cref="TtsRead"/> is
    /// on (e.g. <c>whispers,talk,thoughts,death</c>). Default excludes floods
    /// (combat/atmospherics/logons) and the streams DR duplicates a line onto —
    /// <c>main</c> and <c>ooc</c> both carry a second copy of a whispers line
    /// (public #256), so reading either alongside <c>whispers</c> double-speaks.
    /// Edited by <c>#tts read/mute &lt;stream&gt;</c>.</summary>
    public string TtsReadStreamsRaw { get; set; } = "whispers,talk,thoughts,death";

    /// <summary>True when <paramref name="stream"/> should be read aloud now
    /// (master on AND stream in the allowlist).</summary>
    public bool TtsReadsStream(string stream) =>
        TtsRead && !string.IsNullOrEmpty(stream) &&
        TtsReadStreamsRaw
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(s => s.Equals(stream, StringComparison.OrdinalIgnoreCase));

    /// <summary>Per-stream read-aloud urgency overrides — CSV of
    /// <c>stream:low|normal|high</c> pairs (e.g. <c>talk:high,combat:low</c>).
    /// Empty = built-in defaults (whispers/death High; logons/atmospherics/
    /// familiar Low; everything else Normal). Malformed pairs are ignored,
    /// duplicates last-wins. Edited by <c>#tts priority</c>.</summary>
    public string TtsStreamPriorityRaw { get; set; } = "";

    /// <summary>Read-aloud urgency for <paramref name="stream"/> — the
    /// <see cref="TtsStreamPriorityRaw"/> override when present, else the
    /// built-in default map. Never throws on malformed input.</summary>
    public TtsUrgency TtsUrgencyFor(string stream)
    {
        string s = (stream ?? "").Trim().ToLowerInvariant();
        if (TtsStreamPriorityOverrides().TryGetValue(s, out var u)) return u;
        return TtsDefaultUrgencyFor(s);
    }

    /// <summary>The built-in urgency map with no overrides applied —
    /// whispers/death barge in; the chatty background streams stay Low;
    /// everything else Normal.</summary>
    public static TtsUrgency TtsDefaultUrgencyFor(string stream) =>
        (stream ?? "").Trim().ToLowerInvariant() switch
        {
            "whispers" or "death" => TtsUrgency.High,
            "logons" or "atmospherics" or "familiar" => TtsUrgency.Low,
            _ => TtsUrgency.Normal,
        };

    /// <summary>Parsed view of <see cref="TtsStreamPriorityRaw"/> — lowercased
    /// stream → urgency. Malformed pairs are skipped, duplicates last-wins.</summary>
    public IReadOnlyDictionary<string, TtsUrgency> TtsStreamPriorityOverrides()
    {
        var map = new Dictionary<string, TtsUrgency>(StringComparer.Ordinal);
        foreach (var pair in TtsStreamPriorityRaw.Split(',',
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int i = pair.IndexOf(':');
            if (i <= 0 || i == pair.Length - 1) continue;
            string name = pair[..i].Trim().ToLowerInvariant();
            TtsUrgency? u = pair[(i + 1)..].Trim().ToLowerInvariant() switch
            {
                "low" => TtsUrgency.Low,
                "normal" => TtsUrgency.Normal,
                "high" => TtsUrgency.High,
                _ => null,
            };
            if (name.Length > 0 && u is not null) map[name] = u.Value;
        }
        return map;
    }

    /// <summary>TTS speaking rate multiplier — 1.0 = the voice's natural pace,
    /// higher = faster. Clamped 0.5–3.0. <c>#tts rate</c>.</summary>
    public double TtsRate { get; set; } = 1.0;

    /// <summary>TTS output volume, 0–100 percent of the voice's full level
    /// (attenuation only, so it can never clip). <c>#tts volume</c>.</summary>
    public int TtsVolume { get; set; } = 100;
    /// <summary>Local cache dir for DR room/scene art (downloaded JPGs). Backs
    /// <c>showimages</c> / the Scene panel.</summary>
    public string ArtDir => _localDirectory.Current.ResolvePath(ArtDirRaw);

    /// <summary>
    /// Maps and Plugins are shared resources — community map data and installed
    /// plugin binaries — so they always resolve against the shared root, even
    /// when a profile uses its own per-profile data folder. This keeps one copy
    /// for every profile instead of an empty folder per override. See
    /// <see cref="Runtime.LocalDirectoryService.Shared"/>.
    /// </summary>
    public string MapDir => _localDirectory.Shared.ResolvePath(MapDirRaw);

    /// <inheritdoc cref="MapDir"/>
    public string PluginDir => _localDirectory.Shared.ResolvePath(PluginDirRaw);

    /// <summary>The shared data root itself (the Genie5 folder — per-user data dir
    /// or the portable dir), for files shared across characters and profiles, e.g.
    /// the Genie-4-compatible <c>InventoryView.xml</c> catalog.</summary>
    public string DataRoot => _localDirectory.Shared.ResolvePath("");

    public string ConfigDir => _localDirectory.Current.ResolvePath(ConfigDirRaw);
    public string ConfigProfileDir => _localDirectory.Current.ResolvePath(ProfileConfigDirRaw);

    // ── Session Insights ─────────────────────────────────

    /// <summary>Master switch for Session Insights — the deterministic
    /// in-session detectors (failure clusters, stalled skills, script loops,
    /// burden). Local-only; nothing leaves the machine. Off by default while it
    /// is new: turn it on with <c>#config insights on</c> or the Enabled box in
    /// the Insights window.</summary>
    public bool Insights { get; set; } = false;

    // ── Analytics (local skill-history recording) ───────────────────────────

    /// <summary>Master switch for local skill-history recording (the Analytics
    /// window's data). On by default — local-only JSONL under
    /// <see cref="AnalyticsDir"/>, never uploaded. <c>#config analytics</c>.</summary>
    public bool Analytics { get; set; } = true;

    /// <summary>Seconds between skill-history snapshot flushes (clamped 10–600).
    /// <c>#config analyticsinterval</c>.</summary>
    public int AnalyticsInterval { get; set; } = 60;

    /// <summary>Days of raw snapshot history to keep before folding into daily
    /// rollups (0 = keep raw forever). <c>#config analyticsretentiondays</c>.</summary>
    public int AnalyticsRetentionDays { get; set; } = 90;

    /// <summary>Record DevReplay sessions too (their rows are marked replay and
    /// hidden from charts by default) — a development/testing aid, off by
    /// default because replay timestamps are fake. <c>#config analyticsreplay</c>.
    /// Read at connect time; toggle then reconnect.</summary>
    public bool AnalyticsReplay { get; set; }

    /// <summary>True once the one-time "skill history is being recorded"
    /// advisory has been acknowledged for this profile — the dialog never
    /// repeats after either Keep-enabled or Turn-off.</summary>
    public bool AnalyticsNoticeShown { get; set; }

    public string AnalyticsDirRaw { get; set; } = "Analytics";

    /// <summary>Root folder for skill-history data (one subfolder per
    /// character slug). <c>#config analyticsdir</c>.</summary>
    public string AnalyticsDir => _localDirectory.Current.ResolvePath(AnalyticsDirRaw);
    public string LogDir => _localDirectory.Current.ResolvePath(LogDirRaw);

    /// <summary>
    /// Switch <see cref="ConfigProfileDir"/> to a per-character path of the form
    /// <c>Profiles/{Char}-{Acct}/</c>. When either name is empty (LIST mode,
    /// replay sessions with no auth) this falls back silently to the legacy
    /// shared <c>Config</c> directory.
    ///
    /// On first use for a given character — i.e. the per-character directory
    /// holds none of the <see cref="CfgFiles"/> yet — any legacy
    /// <c>Config/*.cfg</c> files are copied into the new directory as a seed.
    /// (The trigger is cfg-file absence, not directory absence: the host UI
    /// may pre-create the folder for windows.json / Layouts before the
    /// character's first connect, and that must not defeat the seed.) This
    /// means the first character a user logs in as after upgrading inherits
    /// their old shared settings; subsequent characters start as copies of
    /// the same baseline. From there each character's rule sets diverge
    /// independently.
    ///
    /// Returns the resolved absolute path so callers can log it.
    /// </summary>
    public string ApplyCharacterProfile(string? characterName, string? accountName)
    {
        if (string.IsNullOrWhiteSpace(characterName) || string.IsNullOrWhiteSpace(accountName))
        {
            // Fall back to the shared Config dir — leaves ProfileConfigDirRaw
            // at its default of "Config" so non-character sessions still
            // round-trip with the historical layout.
            ProfileConfigDirRaw = ConfigDirRaw;
            return ConfigProfileDir;
        }

        var slug = CharacterSlug(characterName, accountName);
        var rel  = Path.Combine("Profiles", slug);
        ProfileConfigDirRaw = rel;

        var full = ConfigProfileDir;
        Directory.CreateDirectory(full);
        // One-time seed from legacy Config/*.cfg so the user's existing
        // aliases / classes / etc. carry into their first character. "First
        // time" = no cfg file in the dir yet; once any rule set is saved
        // per-character the seed never runs again for this character.
        var legacy = ConfigDir;
        if (Directory.Exists(legacy) && !legacy.Equals(full, StringComparison.OrdinalIgnoreCase)
            && !CfgFiles.Any(n => File.Exists(Path.Combine(full, n))))
        {
            foreach (var name in CfgFiles)
            {
                var src = Path.Combine(legacy, name);
                var dst = Path.Combine(full, name);
                if (File.Exists(src) && !File.Exists(dst))
                {
                    try { File.Copy(src, dst); } catch { /* best-effort seed */ }
                }
            }
        }
        return full;
    }

    /// <summary>Filesystem-safe per-character folder slug — <c>{Char}-{Acct}</c>
    /// with illegal characters stripped. Shared by the <c>Profiles</c> config
    /// dirs and the <c>Analytics</c> history folders so one character maps to
    /// one identity everywhere.</summary>
    public static string CharacterSlug(string characterName, string accountName) =>
        $"{Sanitize(characterName)}-{Sanitize(accountName)}";

    /// <summary>
    /// Pure-path version of <see cref="ApplyCharacterProfile"/>: the absolute
    /// per-character config directory for <paramref name="dataRoot"/> —
    /// <c>{root}/Profiles/{Char}-{Acct}/</c>, falling back to the shared
    /// <c>{root}/Config/</c> when either name is missing (mirroring the
    /// engine's fallback for LIST / unauthenticated sessions). No side
    /// effects: nothing is created and <see cref="ProfileConfigDirRaw"/> is
    /// untouched. This is THE path contract between Core (which loads
    /// <c>*.cfg</c> from here at connect) and any host UI that persists
    /// per-character files — hosts must write where this points or their
    /// files are never read back. Assumes the default <c>Config</c> dir name;
    /// a <c>configdir</c> override in <c>settings.cfg</c> only shifts the
    /// no-character fallback, which hosts don't use for per-character data.
    /// </summary>
    public static string ProfileDirFor(string dataRoot, string? characterName, string? accountName)
    {
        var root = Path.GetFullPath(dataRoot);
        return string.IsNullOrWhiteSpace(characterName) || string.IsNullOrWhiteSpace(accountName)
            ? Path.Combine(root, "Config")
            : Path.Combine(root, "Profiles", CharacterSlug(characterName, accountName));
    }

    /// <summary>Files that are character-specific and should follow the profile dir.</summary>
    private static readonly string[] CfgFiles =
    {
        "classes.cfg", "aliases.cfg", "variables.cfg",
        "highlights.cfg", "triggers.cfg", "substitutes.cfg", "gags.cfg",
        "macros.cfg",
    };

    /// <summary>
    /// Strip filesystem-illegal characters from a character or account name.
    /// DR character/account names are practically always alphanumeric, but
    /// this guards against rogue input.
    /// </summary>
    private static string Sanitize(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        var sb  = new System.Text.StringBuilder(name.Length);
        foreach (var c in name)
            sb.Append(Array.IndexOf(bad, c) >= 0 ? '_' : c);
        return sb.ToString().Trim();
    }

    public bool Save(string fileName = "settings.cfg")
    {
        try
        {
            var path = Path.IsPathRooted(fileName) ? fileName : Path.Combine(ConfigDir, fileName);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var pairs = ToConfigPairs();
            var lines = new List<string>(pairs.Count);
            foreach (var (key, raw) in pairs)
            {
                // Keys whose truth lives in another file are never written
                // here — see NotPersistedKeys.
                if (NotPersistedKeys.Contains(key)) continue;
                // Record is session-only: always written as False (see AutoMapper).
                var value = key.Equals(SessionOnlyKey, StringComparison.OrdinalIgnoreCase)
                    ? bool.FalseString
                    : raw;
                lines.Add($"#config {{{key}}} {{{value}}}");
            }
            File.WriteAllLines(path, lines);
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// The complete settings.cfg key→value map as ordered (key, value) pairs.
    /// Single source of truth shared by <see cref="Save"/> (writes one
    /// <c>#config {key} {value}</c> line each) and <see cref="GetSetting"/>
    /// (reads a current value). Keys match the <see cref="SetSetting"/> cases.
    /// </summary>
    public IReadOnlyList<(string Key, string Value)> ToConfigPairs()
    {
        // One read of update-feeds.json serves both maps-feed keys.
        var (mapFestivals, mapQuests) = ReadMapFeedFolders();
        return new (string, string)[]
    {
        ("alwaysontop", AlwaysOnTop.ToString()),
        ("alwaysshowscrollbars", AlwaysShowScrollbars.ToString()),
        ("disconnectpopup", DisconnectPopup.ToString()),
        ("classicconnect", ClassicConnect.ToString()),
        ("scriptchar", ScriptChar.ToString()),
        ("separatorchar", SeparatorChar.ToString()),
        ("commandchar", CommandChar.ToString()),
        ("mycommandchar", MyCommandChar.ToString()),
        ("triggeroninput", TriggerOnInput.ToString()),
        ("warnrawvars", WarnRawVars.ToString()),
        ("tracesends", TraceSends.ToString()),
        ("highlights", EnableHighlights.ToString()),
        ("triggers", EnableTriggers.ToString()),
        ("substitutes", EnableSubstitutes.ToString()),
        ("gags", EnableGags.ToString()),
        ("aliases", EnableAliases.ToString()),
        ("scrollbacklines", ScrollbackLines.ToString()),
        ("useeditorgamewindow", UseEditorGameWindow.ToString()),
        ("useeditorrawxmlwindow", UseEditorRawXmlWindow.ToString()),
        ("useeditorstreamwindow", UseEditorStreamWindow.ToString()),
        ("spelltimer", ShowSpellTimer.ToString()),
        ("showexperience", ShowExperience.ToString()),
        ("experiencedensity", ExperienceDensity.ToString()),
        ("experiencetrackgain", ExperienceTrackGain.ToString()),
        ("experienceg4layout", ExperienceG4Layout.ToString()),
        ("experienceconfigbar", ExperienceConfigBar.ToString()),
        ("experiencesort", ExperienceSort.ToString()),
        ("experiencesortorder", ExperienceSortOrder),
        ("experienceecho", ExperienceEcho.ToString()),
        ("experienceechoparse", ExperienceEchoParse.ToString()),
        ("experiencerested", ExperienceRested.ToString()),
        ("showtimetracker", ShowTimeTracker.ToString()),
        ("autolog", AutoLog.ToString()),
        ("automapper", AutoMapper.ToString()),
        ("automapperrecord", AutoMapperRecord.ToString()),
        ("automapperalpha", AutoMapperAlpha.ToString()),
        ("showmapspoilers", ShowMapSpoilers.ToString()),
        ("avoidmapspoilers", AvoidMapSpoilers.ToString()),
        ("automapperscript", AutoMapperScript.ToString()),
        ("conndebug", ConnDebug.ToString()),
        ("activitytimeout", ActivityTimeout.ToString()),
        ("gamethread", GameThread.ToString()),
        ("editor", Editor),
        ("externaleditor", ExternalEditor.ToString()),
        ("scriptdebugwindow", ScriptDebugWindow),
        ("prompt", Prompt),
        ("promptbreak", PromptBreak.ToString()),
        ("promptforce", PromptForce.ToString()),
        ("condensed", Condensed.ToString()),
        ("monstercountignorelist", IgnoreMonsterList),
        ("scripttimeout", ScriptTimeout.ToString()),
        ("maxgosubdepth", MaxGoSubDepth.ToString()),
        ("roundtimeoffset", RoundTimeOffset.ToString()),
        ("injurieslayout", InjuriesFigureLayout ? "figure" : "grid"),
        ("objectscreatures", ObjectsShowCreatures.ToString()),
        ("objectsconfigbar", ObjectsConfigBar.ToString()),
        ("scriptdir", ScriptDirRaw),
        ("reposcriptdir", RepoScriptDirRaw),
        ("sounddir", SoundDirRaw),
        ("ttsvoicedir", TtsVoiceDirRaw),
        ("ttsvoice", TtsVoice),
        ("ttsread", TtsRead.ToString()),
        ("ttsreadstreams", TtsReadStreamsRaw),
        ("ttsstreampriority", TtsStreamPriorityRaw),
        ("ttsrate", TtsRate.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ("ttsvolume", TtsVolume.ToString()),
        ("insights", Insights.ToString()),
        ("analytics", Analytics.ToString()),
        ("analyticsinterval", AnalyticsInterval.ToString()),
        ("analyticsretentiondays", AnalyticsRetentionDays.ToString()),
        ("analyticsreplay", AnalyticsReplay.ToString()),
        ("analyticsnoticeshown", AnalyticsNoticeShown.ToString()),
        ("analyticsdir", AnalyticsDirRaw),
        ("artdir", ArtDirRaw),
        ("mapdir", MapDirRaw),
        ("plugindir", PluginDirRaw),
        ("configdir", ConfigDirRaw),
        ("logdir", LogDirRaw),
        ("updatemapperscripts", UpdateMapperScripts.ToString()),
        ("reconnect", Reconnect.ToString()),
        ("ignoreclosealert", IgnoreCloseAlert.ToString()),
        ("keepinputtext", KeepInput.ToString()),
        ("sizeinputtogame", SizeInputToGame.ToString()),
        ("copyonselect", CopyOnSelect.ToString()),
        ("historyminlength", HistoryMinLength.ToString()),
        ("muted", (!PlaySounds).ToString()),
        ("abortdupescript", AbortDupeScript.ToString()),
        ("ignorescriptwarnings", IgnoreScriptWarnings.ToString()),
        ("parsegameonly", ParseGameOnly.ToString()),
        ("flagscheck", FlagsCheck.ToString()),
        ("autowalkpauseonunfocus", AutoWalkPauseOnUnfocus.ToString()),
        ("autowalkunfocusseconds", AutoWalkUnfocusSeconds.ToString()),
        ("showlinks", ShowLinks.ToString()),
        ("monsterbold", MonsterBold.ToString()),
        ("serverdialogs", ServerDialogs.ToString()),
        ("showimages", ShowImages.ToString()),
        ("weblinksafety", WebLinkSafety.ToString()),
        ("connectscript", ConnectScript),
        ("lichautolaunch", LichAutoLaunch.ToString()),
        ("lichruby", LichRubyPath),
        ("lichpath", LichPath),
        ("lichargs", LichArguments),
        ("lichstartpause", LichStartPause.ToString()),
        ("lichserver", LichServer),
        ("lichport", LichPort.ToString()),
        ("lichdebug", LichDebug.ToString()),
        ("mapperdebug", MapperDebug.ToString()),
        ("autoupdate", AutoUpdate.ToString()),
        ("checkforupdates", CheckForUpdates.ToString()),
        ("mapfestivals", mapFestivals.ToString()),
        ("mapquests", mapQuests.ToString()),
        ("scriptextension", ScriptExtension),
        ("frontend", FrontEndIdentifier),
    };
    }

    // ── Maps feed subfolders (#config mapfestivals / mapquests) ──────────────

    /// <summary>
    /// <c>#config</c> keys whose value is read from, and written to, another
    /// file — <see cref="Save"/> never writes them to settings.cfg and
    /// <see cref="Load"/> ignores them there, so a stale copy can never
    /// overwrite the real store at the next launch. Today: <c>mapfestivals</c>
    /// and <c>mapquests</c>, which live per Maps feed row in
    /// <c>update-feeds.json</c> (<see cref="Update.FeedEntry.IncludeFestivalMaps"/> /
    /// <see cref="Update.FeedEntry.IncludeQuestMaps"/>) so the Updates dialog
    /// and the typed command share one source of truth.
    /// </summary>
    public static readonly IReadOnlySet<string> NotPersistedKeys =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mapfestivals", "mapquests" };

    /// <summary>Current state of the two maps-feed subfolder toggles: on when
    /// ANY Maps feed row has the folder enabled. Never throws — an unreadable
    /// update-feeds.json reads as both off, the same as a fresh install.</summary>
    private (bool Festivals, bool Quests) ReadMapFeedFolders()
    {
        try
        {
            var maps = new Update.FeedConfigStore(ConfigDir).Load().Maps;
            return (maps.Any(f => f.IncludeFestivalMaps), maps.Any(f => f.IncludeQuestMaps));
        }
        catch { return (false, false); }
    }

    /// <summary>Flip one subfolder toggle on EVERY Maps feed row and write
    /// update-feeds.json back. The typed command is a global switch; the
    /// Updates dialog's per-row checkboxes are the fine-grained control.</summary>
    private void SetMapFeedFolder(bool festivals, bool on)
    {
        var store = new Update.FeedConfigStore(ConfigDir);
        var cfg   = store.Load();
        foreach (var feed in cfg.Maps)
        {
            if (festivals) feed.IncludeFestivalMaps = on;
            else           feed.IncludeQuestMaps    = on;
        }
        if (!store.Save(cfg))
            throw new InvalidOperationException($"Could not write {store.FilePath}.");
    }

    /// <summary>
    /// Alternate names <see cref="SetSetting"/> accepts for existing keys,
    /// mapped to the canonical settings.cfg key. <see cref="GetSetting"/>
    /// resolves through this so any name that can be set can also be read
    /// (<c>#config fe</c> ≡ <c>#config frontend</c>). Aliases stay out of
    /// <see cref="ToConfigPairs"/> — <see cref="Save"/> writes canonical
    /// keys only.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> SettingAliases =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["fe"] = "frontend",
            ["rubypath"] = "lichruby",
        };

    /// <summary>
    /// Current value of a settings.cfg key (case-insensitive), or <c>null</c>
    /// if the key isn't a recognized setting. The read counterpart of
    /// <see cref="SetSetting"/>; backs <c>#config {key}</c> get + script reads.
    /// Accepts the same <see cref="SettingAliases"/> as the setter.
    /// </summary>
    public string? GetSetting(string key)
    {
        if (SettingAliases.TryGetValue(key, out var canonical))
            key = canonical;
        foreach (var (k, v) in ToConfigPairs())
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
                return v;
        return null;
    }

    /// <summary>
    /// settings.cfg keys that persist + can be edited (Scripts tab / <c>#config</c>)
    /// but are <b>not yet acted on</b> by Genie 5 — the feature they configure
    /// isn't built. <c>#config list</c> and the Scripts tab flag these as
    /// "(reserved)" so users aren't misled. <b>Remove a key here when you wire
    /// its behaviour.</b>
    /// </summary>
    public static readonly IReadOnlySet<string> ReservedKeys =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>True if <paramref name="key"/> is persisted/editable but not yet
    /// wired to any behaviour — see <see cref="ReservedKeys"/>.</summary>
    public static bool IsReserved(string key) => ReservedKeys.Contains(key);

    /// <summary>
    /// Settings only the player may change: they name a program Genie starts
    /// (<c>lichruby</c>, <c>lichpath</c>, <c>editor</c>) or its arguments
    /// (<c>lichargs</c>), decide whether Genie starts it (<c>lichautolaunch</c>),
    /// say where the Lich proxy sends the login (<c>lichserver</c>,
    /// <c>lichport</c>), or which code and settings Genie loads
    /// (<c>plugindir</c>: plugin DLLs; <c>configdir</c>: where settings are read),
    /// where <c>#log</c> may write (<c>logdir</c>: <c>#log</c> stays inside it,
    /// #553, so a script that could move it could write anywhere), or whether
    /// a web link opens without asking (<c>weblinksafety</c>, #558).
    /// <c>#config</c> sets them only from a line typed on the command line, not
    /// from a script, trigger, alias, macro, link or button (see
    /// <c>CommandEngine</c>). Reading them is unchanged. Not here:
    /// <c>externaleditor</c>, which only chooses between the built-in editor
    /// and the one configured, and the other folders, which hold data.
    /// </summary>
    public static readonly IReadOnlySet<string> PlayerOnlyKeys =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "lichruby", "lichpath", "lichargs", "lichautolaunch", "lichserver", "lichport",
            "editor", "plugindir", "configdir", "logdir", "weblinksafety",
        };

    /// <summary>True for a <see cref="PlayerOnlyKeys"/> key, or an alias of one
    /// (<see cref="SettingAliases"/>: <c>rubypath</c> is <c>lichruby</c>).</summary>
    public static bool IsPlayerOnly(string key) => PlayerOnlyKeysContain(key.Trim());

    /// <summary>The line that says why a player-only key was not set from
    /// <paramref name="from"/> ("a script", "a trigger", …).</summary>
    public static string PlayerOnlyRefusal(string key, string from)
    {
        var k = key.Trim().ToLowerInvariant();
        var canonical = SettingAliases.TryGetValue(k, out var c) ? c : k;
        var why = canonical switch
        {
            "plugindir" or "configdir" => "it chooses which plugins and settings Genie loads",
            "logdir"                   => "it chooses the folder #log may write to",
            "weblinksafety"            => "it decides whether a web link opens without asking you first",
            _                          => "it starts a program, decides whether Genie starts one, or where your login goes",
        };
        return $"[config] {k} was not changed: {why}, so only you can set it, by typing #config {k} on the " +
               $"command line. This came from {from}.";
    }

    /// <summary>When set, the next <see cref="Load"/> leaves the
    /// <see cref="PlayerOnlyKeys"/> as they are (and clears this): a
    /// <c>#config load</c> a script ran, or a file a script wrote, can't set
    /// them. The host sets it for an untyped <c>#config load</c>.</summary>
    public bool LoadKeepsPlayerOnly { get; set; }

    private static bool PlayerOnlyKeysContain(string key) =>
        PlayerOnlyKeys.Contains(SettingAliases.TryGetValue(key, out var canonical) ? canonical : key);

    /// <summary>
    /// Display grouping for <c>#config list</c> — ordered category headers, each
    /// naming the settings.cfg keys that print under it (keys are alphabetised
    /// within a section by the listing). Keys are matched against
    /// <see cref="ToConfigPairs"/>; any key not named here falls into a trailing
    /// "Other" bucket, so a newly-added setting is never silently dropped from
    /// the listing. <b>When you add a key to <see cref="ToConfigPairs"/>, add it
    /// to the right section here too.</b> The order of the sections is the order
    /// they print in.
    /// </summary>
    public static readonly IReadOnlyList<(string Category, string[] Keys)> ConfigCategories = new (string, string[])[]
    {
        ("Connection",       new[] { "activitytimeout", "classicconnect", "conndebug", "connectscript", "flagscheck", "frontend", "reconnect" }),
        ("Lich",             new[] { "lichautolaunch", "lichruby", "lichpath", "lichargs", "lichstartpause", "lichserver", "lichport", "lichdebug" }),
        ("Window / Input",   new[] { "alwaysontop", "alwaysshowscrollbars", "disconnectpopup", "ignoreclosealert", "keepinputtext", "sizeinputtogame", "copyonselect", "historyminlength", "scrollbacklines", "useeditorgamewindow", "useeditorrawxmlwindow", "useeditorstreamwindow" }),
        ("Display / Parser", new[] { "spelltimer", "showexperience", "experiencedensity", "experiencetrackgain", "experienceg4layout", "experienceconfigbar", "experiencesort", "experiencesortorder", "experienceecho", "experienceechoparse", "experiencerested", "showtimetracker", "prompt", "promptbreak", "promptforce", "condensed", "monstercountignorelist", "monsterbold", "parsegameonly", "roundtimeoffset", "showlinks", "showimages", "weblinksafety", "injurieslayout", "objectscreatures", "objectsconfigbar" }),
        ("Master Toggles",   new[] { "highlights", "triggers", "substitutes", "gags", "aliases", "serverdialogs" }),
        ("Scripting",        new[] { "scriptchar", "separatorchar", "commandchar", "mycommandchar", "triggeroninput", "warnrawvars", "tracesends", "scripttimeout", "maxgosubdepth", "abortdupescript", "ignorescriptwarnings", "scriptextension", "editor", "externaleditor", "scriptdebugwindow", "gamethread" }),
        ("Mapper",           new[] { "automapper", "automapperrecord", "automapperalpha", "automapperscript", "updatemapperscripts", "mapperdebug", "showmapspoilers", "avoidmapspoilers" }),
        ("Auto-Walk",        new[] { "autowalkpauseonunfocus", "autowalkunfocusseconds" }),
        ("Sound / TTS",      new[] { "muted", "ttsvoice", "ttsvoicedir", "ttsread", "ttsreadstreams", "ttsstreampriority", "ttsrate", "ttsvolume" }),
        ("Logging",          new[] { "autolog" }),
        ("Analytics",        new[] { "insights", "analytics", "analyticsinterval", "analyticsretentiondays", "analyticsreplay", "analyticsnoticeshown", "analyticsdir" }),
        ("Updates",          new[] { "autoupdate", "checkforupdates", "mapfestivals", "mapquests" }),
        ("Directories",      new[] { "scriptdir", "reposcriptdir", "sounddir", "artdir", "mapdir", "plugindir", "configdir", "logdir" }),
    };

    /// <summary>The one setting that is never persisted: Record (auto-create rooms).</summary>
    private const string SessionOnlyKey = "automapperrecord";

    /// <summary>The mapper's on/off switch (see <see cref="AutoMapper"/>).</summary>
    private const string MapperEnabledKey = "automapper";

    /// <summary>Genie 4's default <c>lichport</c> line (<c>11024</c>, Prime's game
    /// port), which it writes for every user. Read as Genie 5's default, 0, which
    /// is 11024 on Prime and the right port on the other instances.</summary>
    internal static bool IsGenie4DefaultLichPort(string key, string value) =>
        key.Equals("lichport", StringComparison.OrdinalIgnoreCase) && value.Trim() == "11024";

    /// <summary>
    /// A hint when <paramref name="lichArguments"/> look like placeholders whose
    /// braces were lost: <c>--login character</c> or <c>--headless port</c> as
    /// plain words. Genie's <c>{…}</c> grouping takes the braces off a one-word
    /// group, so <c>#config lichargs --login {character} --headless {port}</c>
    /// stores <c>--login character --headless port</c>; the whole value needs
    /// braces round it to keep the inner ones. Null when there's nothing to say.
    /// The hint gives the command with the placeholders put back.
    /// </summary>
    public static string? LichArgsBraceHint(string? lichArguments)
    {
        if (string.IsNullOrWhiteSpace(lichArguments)) return null;
        var tokens = lichArguments.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var lost = new List<string>();
        for (int i = 0; i + 1 < tokens.Length; i++)
        {
            var flag = tokens[i]; var next = tokens[i + 1];
            if (flag.Equals("--login", StringComparison.OrdinalIgnoreCase)
                && next.Equals("character", StringComparison.OrdinalIgnoreCase))
            { tokens[i + 1] = "{character}"; if (!lost.Contains("{character}")) lost.Add("{character}"); }
            else if (flag.Equals("--headless", StringComparison.OrdinalIgnoreCase)
                     && (next.Equals("port", StringComparison.OrdinalIgnoreCase)
                         || next.EndsWith(":port", StringComparison.OrdinalIgnoreCase)))
            { tokens[i + 1] = next[..^4] + "{port}"; if (!lost.Contains("{port}")) lost.Add("{port}"); }
        }
        if (lost.Count == 0) return null;
        return $"[lich] lichargs read '{lichArguments.Trim()}': if you meant the {string.Join(" and ", lost)} " +
               (lost.Count == 1 ? "placeholder" : "placeholders") + ", the braces were taken off by #config's {…} " +
               "grouping. Put one pair of braces round the whole value to keep them: " +
               $"#config lichargs {{{string.Join(' ', tokens)}}}";
    }

    /// <summary>A Genie 4 <c>lichserver</c> that is not this machine. Genie
    /// sends the login key there, unencrypted, so it is not taken over from a
    /// Genie 4 file or import: the player sets it with <c>#config lichserver</c>.</summary>
    internal static bool IsRemoteLichServer(string key, string value) =>
        key.Equals("lichserver", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(value)
        && !Connection.LichGameProxy.IsLoopback(value.Trim().Trim('"', '\'').Trim());

    /// <summary>Why a <see cref="IsRemoteLichServer"/> value was not taken over,
    /// and the line that sets it by hand. Shared by the Genie 4 importer and
    /// <see cref="Load"/>, so both say the same thing.</summary>
    internal static string RemoteLichServerNotTaken(string value, string notTaken)
    {
        var host = value.Trim().Trim('"', '\'').Trim();
        return $"'lichserver' is another machine ({host}). Genie sends the login to it unencrypted, " +
               $"so it is {notTaken}; if Lich runs there, set it with '#config lichserver {host}'";
    }

    private readonly List<string> _loadNotices = new();

    /// <summary>Lines the last <see cref="Load"/> has for the player: a value
    /// from a Genie 4 file it did not take, and why. The host prints them.</summary>
    public IReadOnlyList<string> LoadNotices => _loadNotices;

    public bool Load(string fileName = "settings.cfg")
    {
        // The flag is for this load only, whether or not there is a file to read.
        var keepPlayerOnly = LoadKeepsPlayerOnly;
        LoadKeepsPlayerOnly = false;
        var path = Path.IsPathRooted(fileName) ? fileName : Path.Combine(ConfigDir, fileName);
        _loadNotices.Clear();
        if (!File.Exists(path)) return false;
        var rows = File.ReadLines(path)
            .Select(ArgumentParser.ParseArgs)
            .Where(p => p.Count == 3)
            .ToList();
        // Before #401 `automapper` was Record mode, which Genie 5 always saved
        // as False. A file written since #401 always has an `automapperrecord`
        // line; one without it was written by an older Genie 5 (or by Genie 4),
        // and its `automapper` value is not a choice the user made, so it is
        // ignored and the mapper stays on (the default).
        bool savedSince401 = rows.Any(p => p[1].Equals(SessionOnlyKey, StringComparison.OrdinalIgnoreCase));
        foreach (var parts in rows)
        {
            if (keepPlayerOnly && IsPlayerOnly(parts[1])) continue;
            // Record (auto-create rooms) is session-only: never restored from disk.
            if (parts[1].Equals(SessionOnlyKey, StringComparison.OrdinalIgnoreCase)) continue;
            if (!savedSince401 && parts[1].Equals(MapperEnabledKey, StringComparison.OrdinalIgnoreCase)) continue;
            // Genie 4 writes `lichport 11024` (Prime's game port) whether or not it
            // was chosen. Genie 5 knows each instance's port, so a file not written
            // by Genie 5 keeps the per-instance default (0) for that value.
            if (!savedSince401 && IsGenie4DefaultLichPort(parts[1], parts[2])) continue;
            // Nor does it take a lichserver on another machine from such a file,
            // and it says so: the next save writes the default, and someone who
            // really ran Lich there needs to know why it stopped working.
            if (!savedSince401 && IsRemoteLichServer(parts[1], parts[2]))
            {
                _loadNotices.Add($"[lich] {Path.GetFileName(path)}: " +
                                 RemoteLichServerNotTaken(parts[2], "not taken from a Genie 4 settings file"));
                continue;
            }
            // Keys owned by another file (update-feeds.json) are never
            // restored from here either — a hand-added line would otherwise
            // overwrite the Updates dialog's choice on every launch.
            if (NotPersistedKeys.Contains(parts[1])) continue;
            SetSetting(parts[1], parts[2], showException: false);
        }
        return true;
    }

    public IReadOnlyList<string> SetSetting(string key, string value = "", bool showException = true)
    {
        var messages = new List<string>();
        try
        {
            switch (key.ToLowerInvariant())
            {
                case "scriptchar": ScriptChar = FirstCharOrDefault(value, ScriptChar); break;
                case "separatorchar": SeparatorChar = FirstCharOrDefault(value, SeparatorChar); break;
                case "commandchar": CommandChar = FirstCharOrDefault(value, CommandChar); break;
                case "mycommandchar": MyCommandChar = FirstCharOrDefault(value, MyCommandChar); break;
                case "triggeroninput": TriggerOnInput = ToBool(value); break;
                case "warnrawvars": WarnRawVars = ToBool(value); break;
                case "tracesends": TraceSends = ToBool(value); break;
                case "highlights": EnableHighlights = ToBool(value); Notify(ConfigFieldUpdated.MasterToggles); break;
                case "triggers": EnableTriggers = ToBool(value); Notify(ConfigFieldUpdated.MasterToggles); break;
                case "substitutes": EnableSubstitutes = ToBool(value); Notify(ConfigFieldUpdated.MasterToggles); break;
                case "gags": EnableGags = ToBool(value); Notify(ConfigFieldUpdated.MasterToggles); break;
                case "aliases": EnableAliases = ToBool(value); Notify(ConfigFieldUpdated.MasterToggles); break;
                case "scrollbacklines": ScrollbackLines = Math.Clamp(UtilityCore.StringToInteger(value), 100, 100000); break;
                case "useeditorgamewindow": UseEditorGameWindow = ToBool(value); break;
                case "useeditorrawxmlwindow": UseEditorRawXmlWindow = ToBool(value); break;
                case "useeditorstreamwindow": UseEditorStreamWindow = ToBool(value); break;
                case "spelltimer": ShowSpellTimer = ToBool(value); Notify(ConfigFieldUpdated.Trackers); break;
                case "showexperience": ShowExperience = ToBool(value); Notify(ConfigFieldUpdated.Trackers); break;
                case "experiencedensity": ExperienceDensity = Math.Clamp(UtilityCore.StringToInteger(value), 0, 4); Notify(ConfigFieldUpdated.Trackers); break;
                case "experiencetrackgain": ExperienceTrackGain = ToBool(value); Notify(ConfigFieldUpdated.Trackers); break;
                case "experienceg4layout": ExperienceG4Layout = ToBool(value); Notify(ConfigFieldUpdated.Trackers); break;
                case "experienceconfigbar": ExperienceConfigBar = ToBool(value); Notify(ConfigFieldUpdated.Trackers); break;
                case "experiencesort": ExperienceSort = Math.Clamp(UtilityCore.StringToInteger(value), 0, 3); Notify(ConfigFieldUpdated.Trackers); break;
                case "experiencesortorder": ExperienceSortOrder = value.Trim(); Notify(ConfigFieldUpdated.Trackers); break;
                case "experienceecho": ExperienceEcho = ToBool(value); Notify(ConfigFieldUpdated.Trackers); break;
                case "experienceechoparse": ExperienceEchoParse = ToBool(value); Notify(ConfigFieldUpdated.Trackers); break;
                case "experiencerested": ExperienceRested = ToBool(value); Notify(ConfigFieldUpdated.Trackers); break;
                case "showtimetracker": ShowTimeTracker = ToBool(value); Notify(ConfigFieldUpdated.Trackers); break;
                case "autolog": AutoLog = ToBool(value); Notify(ConfigFieldUpdated.Autolog); break;
                case "classicconnect": ClassicConnect = ToBool(value); Notify(ConfigFieldUpdated.ClassicConnect); break;
                case "editor": Editor = value; break;
                case "externaleditor": ExternalEditor = ToBool(value); break;
                case "scriptdebugwindow": ScriptDebugWindow = NormalizeWindowName(value); break;
                case "prompt": Prompt = NormalizePrompt(value); break;
                case "promptbreak": PromptBreak = ToBool(value); break;
                case "promptforce": PromptForce = ToBool(value); break;
                case "condensed": Condensed = ToBool(value); break;
                case "monstercountignorelist": IgnoreMonsterList = value; Notify(ConfigFieldUpdated.MonsterIgnore); break;
                case "scripttimeout": ScriptTimeout = (int)UtilityCore.StringToDouble(value); break;
                case "maxgosubdepth": MaxGoSubDepth = int.TryParse(value, out var mgd) ? mgd : MaxGoSubDepth; break;
                case "roundtimeoffset": RoundTimeOffset = UtilityCore.StringToDouble(value); break;
                case "injurieslayout":
                    // "figure" or "grid"; anything else falls back to grid.
                    InjuriesFigureLayout = value.Trim().Equals("figure", StringComparison.OrdinalIgnoreCase);
                    break;
                case "objectscreatures":
                    ObjectsShowCreatures = ToBool(value);
                    Notify(ConfigFieldUpdated.ObjectsCreatures);
                    break;
                case "objectsconfigbar":
                    ObjectsConfigBar = ToBool(value);
                    Notify(ConfigFieldUpdated.ObjectsConfigBar);
                    break;
                case "scriptdir": ScriptDirRaw = SetDir(value); break;
                // Blank is meaningful here (= pull into scriptdir, feature
                // off), so don't run it through SetDir's create-the-folder
                // validation like the always-set directory keys.
                case "reposcriptdir": RepoScriptDirRaw = string.IsNullOrWhiteSpace(value) ? "" : SetDir(value); break;
                case "sounddir": SoundDirRaw = SetDir(value); break;
                case "ttsvoicedir": TtsVoiceDirRaw = SetDir(value); break;
                case "ttsvoice": TtsVoice = value.Trim(); break;
                case "ttsread": TtsRead = ToBool(value); break;
                case "ttsreadstreams": TtsReadStreamsRaw = value.Trim(); break;
                case "ttsstreampriority": TtsStreamPriorityRaw = value.Trim().ToLowerInvariant(); break;
                case "ttsrate":
                    // Ignore garbage (StringToDouble returns -1) rather than
                    // stomping the current rate; clamp real values to sane speech.
                    var ttsRate = UtilityCore.StringToDouble(value);
                    if (ttsRate > 0) TtsRate = Math.Clamp(ttsRate, 0.5, 3.0);
                    break;
                case "ttsvolume":
                    var ttsVol = (int)UtilityCore.StringToDouble(value);
                    if (ttsVol >= 0) TtsVolume = Math.Clamp(ttsVol, 0, 100);
                    break;
                case "insights": Insights = ToBool(value); Notify(ConfigFieldUpdated.Insights); break;
                case "analytics": Analytics = ToBool(value); break;
                case "analyticsinterval":
                    var ai = (int)UtilityCore.StringToDouble(value);
                    if (ai > 0) AnalyticsInterval = Math.Clamp(ai, 10, 600);
                    break;
                case "analyticsretentiondays":
                    var ar = (int)UtilityCore.StringToDouble(value);
                    if (ar >= 0) AnalyticsRetentionDays = Math.Clamp(ar, 0, 3650);
                    break;
                case "analyticsreplay": AnalyticsReplay = ToBool(value); break;
                case "analyticsnoticeshown": AnalyticsNoticeShown = ToBool(value); break;
                case "analyticsdir": AnalyticsDirRaw = SetDir(value); break;
                case "artdir": ArtDirRaw = SetDir(value); break;
                case "mapdir": MapDirRaw = SetDir(value); break;
                case "plugindir": PluginDirRaw = SetDir(value); break;
                case "configdir": ConfigDirRaw = SetDir(value); break;
                case "logdir": LogDirRaw = SetDir(value); Notify(ConfigFieldUpdated.LogDir); break;
                case "reconnect": Reconnect = ToBool(value); Notify(ConfigFieldUpdated.Reconnect); break;
                case "ignoreclosealert": IgnoreCloseAlert = ToBool(value); break;
                case "muted": PlaySounds = !ToBool(value); Notify(ConfigFieldUpdated.Muted); break;
                case "keepinputtext": KeepInput = ToBool(value); Notify(ConfigFieldUpdated.KeepInput); break;
                case "abortdupescript": AbortDupeScript = ToBool(value); break;
                case "ignorescriptwarnings": IgnoreScriptWarnings = ToBool(value); break;
                case "parsegameonly": ParseGameOnly = ToBool(value); break;
                case "flagscheck": FlagsCheck = ToBool(value); break;
                case "automapper": AutoMapper = ToBool(value); Notify(ConfigFieldUpdated.AutoMapper); break;
                case "automapperrecord": AutoMapperRecord = ToBool(value); Notify(ConfigFieldUpdated.AutoMapper); break;
                case "automapperalpha": AutoMapperAlpha = ClampAlpha(value); Notify(ConfigFieldUpdated.AutoMapper); break;
                case "showmapspoilers": ShowMapSpoilers = ToBool(value); Notify(ConfigFieldUpdated.MapSpoilers); break;
                case "avoidmapspoilers": AvoidMapSpoilers = ToBool(value); Notify(ConfigFieldUpdated.MapSpoilers); break;
                case "automapperscript": AutoMapperScript = ToBool(value); break;
                case "conndebug": ConnDebug = ToBool(value); break;
                case "gamethread": GameThread = ToBool(value); break;
                case "activitytimeout":
                    // 0 = watchdog off; anything else clamps to 60s–1h so a typo
                    // can't declare a healthy-but-quiet link dead (server heartbeat
                    // gaps up to ~30s are normal) or park detection out past useful.
                    var at = (int)UtilityCore.StringToDouble(value);
                    if (at >= 0) ActivityTimeout = at == 0 ? 0 : Math.Clamp(at, 60, 3600);
                    break;
                case "showlinks": ShowLinks = ToBool(value); break;
                case "monsterbold": MonsterBold = ToBool(value); break;
                case "serverdialogs": ServerDialogs = ToBool(value); Notify(ConfigFieldUpdated.ServerDialogs); break;
                case "showimages": ShowImages = ToBool(value); Notify(ConfigFieldUpdated.ImagesEnabled); break;
                case "sizeinputtogame": SizeInputToGame = ToBool(value); Notify(ConfigFieldUpdated.SizeInputToGame); break;
                case "copyonselect": CopyOnSelect = ToBool(value); break;
                case "historyminlength": HistoryMinLength = int.TryParse(value, out var hml) && hml >= 1 ? hml : HistoryMinLength; break;
                case "updatemapperscripts": UpdateMapperScripts = ToBool(value); Notify(ConfigFieldUpdated.UpdateMapperScripts); break;
                case "alwaysontop": AlwaysOnTop = ToBool(value); Notify(ConfigFieldUpdated.AlwaysOnTop); break;
                case "alwaysshowscrollbars": AlwaysShowScrollbars = ToBool(value); Notify(ConfigFieldUpdated.AlwaysShowScrollbars); break;
                case "disconnectpopup": DisconnectPopup = ToBool(value); Notify(ConfigFieldUpdated.DisconnectPopup); break;
                case "weblinksafety": WebLinkSafety = ToBool(value); break;
                case "autowalkpauseonunfocus": AutoWalkPauseOnUnfocus = ToBool(value); break;
                case "autowalkunfocusseconds":
                    AutoWalkUnfocusSeconds = Math.Max(60, (int)UtilityCore.StringToDouble(value));
                    break;
                case "connectscript": ConnectScript = value; break;
                case "lichautolaunch": LichAutoLaunch = ToBool(value); break;
                case "rubypath":
                case "lichruby":
                    LichRubyPath = value.Trim();
                    break;
                case "lichpath": LichPath = value.Trim(); break;
                case "lichargs": LichArguments = value.Trim(); break;
                case "lichstartpause": LichStartPause = Math.Clamp((int)UtilityCore.StringToDouble(value), 1, 120); break;
                case "lichserver": LichServer = ParseLichServer(value); break;
                case "lichport":   LichPort   = ParseLichPort(value); break;
                case "lichdebug": LichDebug = ToBool(value); Notify(ConfigFieldUpdated.LichDebug); break;
                case "mapperdebug": MapperDebug = ToBool(value); Notify(ConfigFieldUpdated.MapperDebug); break;
                case "autoupdate": AutoUpdate = ToBool(value); Notify(ConfigFieldUpdated.AutoUpdate); break;
                case "checkforupdates": CheckForUpdates = ToBool(value); Notify(ConfigFieldUpdated.CheckForUpdates); break;
                // Written straight to update-feeds.json — see NotPersistedKeys.
                case "mapfestivals": SetMapFeedFolder(festivals: true,  on: ToBool(value)); break;
                case "mapquests":    SetMapFeedFolder(festivals: false, on: ToBool(value)); break;
                case "scriptextension": ScriptExtension = string.IsNullOrWhiteSpace(value) ? "cmd" : value; break;
                case "frontend":
                case "fe":
                    // Normalize to uppercase since the FE handshake string uses upper.
                    FrontEndIdentifier = string.IsNullOrWhiteSpace(value) ? "GENIE" : value.ToUpperInvariant();
                    break;
                default:
                    if (showException) throw new InvalidOperationException($"Config {key} was not recognized.");
                    break;
            }
            messages.Add($"Set {key.ToLowerInvariant()}: {value}");
            messages.Add("Don't forget to persist settings after edits.");
            return messages;
        }
        catch { if (showException) throw; return messages; }
    }

    /// <summary><c>lichserver</c>: a host name or address. Empty (or <c>""</c>)
    /// resets it to <c>127.0.0.1</c>. A port belongs in <c>lichport</c>, so
    /// <c>host:port</c> and a bare number are refused rather than stored to fail
    /// at connect.</summary>
    internal static string ParseLichServer(string value)
    {
        var v = (value ?? "").Trim().Trim('"', '\'').Trim();
        if (v.Length == 0) return Connection.ConnectionConfig.DefaultLichServerHost;
        if (v.Contains(':') && !System.Net.IPAddress.TryParse(v, out _))
            throw new ArgumentException(
                $"lichserver takes a host only, e.g. 127.0.0.1; put the port in #config lichport ('{v}').");
        if (v.All(char.IsDigit))
            throw new ArgumentException(
                $"lichserver takes a host, e.g. 127.0.0.1; '{v}' looks like a port (use #config lichport).");
        if (v.Any(char.IsWhiteSpace))
            throw new ArgumentException($"lichserver takes one host name or address ('{v}').");
        return v;
    }

    /// <summary><c>lichport</c>: 1–65535, or 0 for the instance's game port.</summary>
    internal static int ParseLichPort(string value)
    {
        var v = (value ?? "").Trim().Trim('"', '\'').Trim();
        if (v.Length == 0) return 0;
        if (!int.TryParse(v, System.Globalization.NumberStyles.None,
                          System.Globalization.CultureInfo.InvariantCulture, out var port) || port > 65535)
            throw new ArgumentException(
                $"lichport takes a port from 1 to 65535, or 0 for the instance's game port ('{v}').");
        return port;
    }

    /// <summary>A window-name setting: a leading <c>&gt;</c> is accepted (the
    /// <c>#echo &gt;window</c> spelling), and none / off / main / game mean the Game
    /// window, stored as empty.</summary>
    private static string NormalizeWindowName(string value)
    {
        var name = (value ?? "").Trim().TrimStart('>').Trim();
        return name.ToLowerInvariant() is "" or "none" or "off" or "main" or "game" ? "" : name;
    }

    private string SetDir(string value)
    {
        _localDirectory.ValidateDirectory(value);
        return value.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private void Notify(ConfigFieldUpdated field) => ConfigChanged?.Invoke(field);

    private static bool ToBool(string value) => value.ToLowerInvariant() switch
    {
        "on" or "true" or "1" => true,
        _ => false
    };

    private static char FirstCharOrDefault(string value, char defaultValue) =>
        string.IsNullOrEmpty(value) ? defaultValue : value[0];

    private static string NormalizePrompt(string value) => value.ToLowerInvariant() switch
    {
        "on" or "true" or "1" => "> ",
        "off" or "false" or "0" => string.Empty,
        _ => value
    };

    private static int ClampAlpha(string value)
    {
        if (!int.TryParse(value, out var parsed)) return 255;
        return Math.Clamp(parsed, 0, 255);
    }
}
