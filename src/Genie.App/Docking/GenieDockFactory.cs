using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Media;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using Dock.Model.Mvvm.Controls;
using Genie.App.ViewModels;
using ReactiveUI;

namespace Genie.App.Docking;

public class GenieDockFactory : Factory
{
    /// <summary>
    /// Every dockable gets an empty capability-overrides object, and every dock
    /// an empty capability policy (public #394). Dock's templates bind through
    /// both (<c>DockCapabilityOverrides.CanDrag</c>,
    /// <c>Owner.DockCapabilityPolicy.CanClose</c> …) for each tab, title bar,
    /// document host and windowed-mode child. Left null, as Dock's model
    /// classes leave them, every one of those bindings logged "Value is null"
    /// for every window, at startup and whenever a window opened; on Linux that
    /// went to the system journal. An empty object carries no override and no
    /// restriction (each of its properties is null, which Dock reads as "not
    /// set"), so behaviour is unchanged; the bindings just have something to
    /// read. Dock calls this for every dockable it initialises, including the
    /// ones created later in the session.
    /// </summary>
    public override void InitDockable(IDockable dockable, IDockable? owner)
    {
        dockable.DockCapabilityOverrides ??= new DockCapabilityOverrides();
        if (dockable is IDock dock)
            dock.DockCapabilityPolicy ??= new DockCapabilityPolicy();
        base.InitDockable(dockable, owner);
    }

    private readonly MainWindowViewModel _vm;

    /// <summary>
    /// Map of dockable-id → (instance, its default parent dock id). Populated
    /// by <see cref="CreateLayout"/> so the Window menu can show/hide both
    /// Tools and Documents by id while remembering where to put them back.
    /// The parent is stored as an <b>id</b>, not a reference, so it survives a
    /// <see cref="BuildLayout"/> tree rebuild — the rebuilt docks keep their
    /// ids, so a live lookup always finds the right parent.
    /// </summary>
    private readonly Dictionary<string, (IDockable Dockable, string ParentId)> _tools =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// How to recreate a structural ToolDock if it was pruned. Dock.Avalonia
    /// collapses (removes) an empty ToolDock when its last child is closed via
    /// the tab X — after which <see cref="SetToolVisibility"/> can no longer
    /// find the parent to re-open the tool into. This records each home dock's
    /// grandparent + placement so we can rebuild it in its original spot.
    /// Grandparents (left-col / center-col / root-layout) are IsCollapsable=false
    /// and therefore always present, so a single level of rebuild is enough.
    /// </summary>
    private readonly record struct DockHome(
        string GrandparentId, Alignment Alignment, double Proportion, bool AtFront);

    private readonly Dictionary<string, DockHome> _dockHomes =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The root returned by <see cref="CreateLayout"/>. Stored so we can walk
    /// the whole layout tree (including floating windows) when answering
    /// visibility queries — reference-equality on stored Dockable instances is
    /// unreliable because Dock.Avalonia may reinstantiate during layout init.
    /// </summary>
    private IRootDock? _root;

    /// <summary>The live MDI <see cref="DocumentDock"/> while in windowed mode
    /// (null in tabbed mode). Its <c>VisibleDockables</c> is the set of windows
    /// currently OPEN — used to persist/restore which windows the user closed.</summary>
    private DocumentDock? _mdiDock;

    /// <summary>
    /// "Last known location" for every registered tool. Captures enough
    /// state to fully reconstruct the tool's home, even when its parent
    /// ToolDock was pruned by Dock.Avalonia after the panel was closed:
    ///
    /// <list type="bullet">
    ///   <item><c>ParentId</c> — the parent dock the tool lived in.</item>
    ///   <item><c>Index</c> — position within that parent's
    ///         <c>VisibleDockables</c>.</item>
    ///   <item><c>GrandparentId</c> — the parent's parent dock; needed when
    ///         the parent itself was pruned and must be rebuilt.</item>
    ///   <item><c>ParentAlignment</c> + <c>ParentProportion</c> — enough to
    ///         re-instantiate the pruned ToolDock with the right placement.
    ///         Null when the parent isn't an IToolDock.</item>
    ///   <item><c>IndexInGrandparent</c> — where to splice the rebuilt
    ///         parent back into the grandparent's children.</item>
    /// </list>
    /// </summary>
    private readonly record struct LastKnownLocation(
        string         ParentId,
        int            Index,
        string?        GrandparentId,
        Alignment?     ParentAlignment,
        double         ParentProportion,
        int            IndexInGrandparent,
        string?        AnchorSiblingId,        // a non-splitter sibling of the parent
                                               // dock — used as a survivor anchor
                                               // when the grandparent itself gets
                                               // collapsed by Dock.Avalonia
        Orientation?   GrandparentOrientation); // the orientation the dissolved
                                                // grandparent had (Vertical for
                                                // center-col) — used by the
                                                // wrap-restore path to recreate
                                                // it around the anchor at the
                                                // right axis

    /// <summary>
    /// "Last known location" for every registered tool. Used by
    /// <see cref="SetToolVisibility"/> as the preferred restore target — gives
    /// users back EXACTLY where they had the panel before close, including
    /// custom positions from drag-redocking.
    ///
    /// <para>Populated three ways:</para>
    /// <list type="number">
    ///   <item>On every layout build (default + snapshot) via
    ///         <see cref="CaptureAllPositions"/>.</item>
    ///   <item>Just before a menu-driven close in
    ///         <see cref="SetToolVisibility"/>'s hide branch.</item>
    ///   <item>On every <c>DockableAdded</c> event so a re-shown tool's
    ///         new position immediately replaces its stale entry.</item>
    /// </list>
    /// </summary>
    private readonly Dictionary<string, LastKnownLocation> _lastKnownPositions =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Screen geometry of a floating window, in the units
    /// <see cref="CaptureFloatingWindows"/> already uses on both ends: Position
    /// in physical pixels, Width/Height in DIPs.</summary>
    private readonly record struct FloatBounds(double X, double Y, double Width, double Height);

    /// <summary>
    /// Where each tool's floating window last sat, for the whole session.
    /// <see cref="CapturePosition"/> deliberately refuses to record a float's
    /// ephemeral dock parent (#35), which left float geometry with nowhere to
    /// live: a panel the user dragged out, sized and positioned came back at
    /// Dock's default placement on every reopen (public #359). Written by
    /// <see cref="CaptureFloatBounds"/> whenever a float is about to go away,
    /// replayed by <see cref="ApplyRememberedFloatBounds"/> on the next float.
    ///
    /// <para>A saved layout's <see cref="FloatingWindowSnapshot"/> remains the
    /// authority across restarts — <see cref="RestoreFloatingWindows"/> applies
    /// it after this cache, so an explicit layout always wins.</para>
    /// </summary>
    private readonly Dictionary<string, FloatBounds> _lastFloatBounds =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Tools whose most recent placement was a floating window rather
    /// than a dock. Maintained alongside <see cref="_lastKnownPositions"/> —
    /// which of the two is fresher is what <see cref="PrefersFloatingReopen"/>
    /// needs to know.</summary>
    private readonly HashSet<string> _floatedLast =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Below these a captured/snapshot float geometry is treated as
    /// degenerate rather than merely small, and ignored.</summary>
    private const double MinFloatWidth  = 100;
    private const double MinFloatHeight = 80;

    // ── Plugin-created windows ───────────────────────────────────────────────
    // Plugins surface their own panels by writing to a named window
    // (IPluginHost.SetWindow / EchoToWindow). We key each by a canonical
    // "pluginwin:<lowercased-name>" id and keep the VM alive for the whole
    // session — even if the user closes the tab — so content keeps accumulating
    // and re-opening shows the latest. The tools dict mirrors it for re-adding
    // to the live tree after a layout rebuild.
    public const string PluginWindowPrefix = "pluginwin:";

    private readonly Dictionary<string, PluginWindowViewModel> _pluginWindowVms =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PluginWindowTool> _pluginWindowTools =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The ToolDock plugin windows dock into (beside Backpack/Experience
    /// in the right column). Matches the <c>backpack-dock</c> id built in
    /// <see cref="CreateLayout"/>.</summary>
    private const string PluginWindowParentId = "backpack-dock";

    /// <summary>Dock-id prefix for a server-driven dialog window (#156).</summary>
    public const string ServerDialogPrefix = "serverdlg:";

    private readonly Dictionary<string, ServerDialogTool> _serverDialogTools =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The placement each dialog window was last asked for, keyed by
    /// dock id — so an <c>&lt;exposeDialog&gt;</c> reopens it the same way.</summary>
    private readonly Dictionary<string, Genie.Core.Dialogs.ServerDialogPlacement> _serverDialogPlacements =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Left-column home for a <c>location='left'</c> dialog: tabbed
    /// with Room, the top of the left column in the shipped layout.</summary>
    private const string ServerDialogLeftParentId = "room-dock";

    /// <summary>Canonical dock id for a dialog id, so the panel round-trips
    /// through saved layouts.</summary>
    public static string ServerDialogId(string dialogId) =>
        ServerDialogPrefix + (dialogId ?? "").Trim().ToLowerInvariant();

    /// <summary>True if an id is a server-dialog window id (#156).</summary>
    public static bool IsServerDialogId(string? id) =>
        id is not null && id.StartsWith(ServerDialogPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Canonical dock id for a plugin window of the given display name.</summary>
    public static string PluginWindowId(string name) =>
        PluginWindowPrefix + (name ?? "").Trim().ToLowerInvariant();

    /// <summary>True if an id is a plugin-window id (vs a built-in tool).</summary>
    public static bool IsPluginWindowId(string? id) =>
        id is not null && id.StartsWith(PluginWindowPrefix, StringComparison.OrdinalIgnoreCase);

    public GenieDockFactory(MainWindowViewModel vm)
    {
        _vm = vm;
        GenieMdiLayoutManager.Install();   // windowed-mode snapping (#492)
        WireLastKnownPositionTracking();
        WireFloatTitles();
    }

    /// <summary>
    /// Build the main Game document, picking the renderer once. With
    /// <c>#config useeditorgamewindow off</c> (the default) this is the ordinary
    /// <see cref="GameTextDocument"/> and nothing about the shipped path changes;
    /// with it on, the <see cref="EditorGameTextDocument"/> subtype selects the
    /// AvaloniaEdit template instead. Read once here rather than made
    /// live-switchable — swapping renderers under a populated scrollback isn't
    /// worth the complexity, and a restart is a fair price for an experiment.
    /// </summary>
    private GameTextDocument NewGameText(Genie.Core.Layout.WindowSettingsStore ws)
    {
        var settings = ws.Get("game-text");
        return _vm.UseEditorGameWindow
            ? new EditorGameTextDocument(_vm.GameText, settings)
            : new GameTextDocument(_vm.GameText, settings);
    }

    /// <summary>Render the Raw XML window via <see cref="EditorRawXmlTool"/> when
    /// <c>#config useeditorrawxmlwindow</c> is on. Same read-once, type-based
    /// selection as <see cref="NewGameText"/>.</summary>
    private RawXmlTool NewRawXmlTool(Genie.Core.Layout.WindowSettingsStore ws)
    {
        var settings = ws.Get("raw-xml");
        return _vm.UseEditorRawXmlWindow
            ? new EditorRawXmlTool(_vm.RawXml, settings)
            : new RawXmlTool(_vm.RawXml, settings);
    }

    /// <summary>Render every Stream window via <see cref="EditorStreamTool"/>
    /// when <c>#config useeditorstreamwindow</c> is on — one flag governs all
    /// 12 instances. <paramref name="buffer"/> varies (Logons, Talk, ...); the
    /// id derivation (<c>buffer.Name.ToLowerInvariant()</c>) matches
    /// <see cref="StreamTool"/>'s own constructor exactly, so the same
    /// <see cref="Genie.Core.Layout.WindowSettingsStore"/> entry resolves
    /// either way.</summary>
    private StreamTool NewStreamTool(StreamBuffer buffer, Genie.Core.Layout.WindowSettingsStore ws)
    {
        var settings = ws.Get(buffer.Name.ToLowerInvariant());
        return _vm.UseEditorStreamWindow
            ? new EditorStreamTool(buffer, settings)
            : new StreamTool(buffer, settings);
    }

    public override IRootDock CreateLayout()
    {
        // Wire the host-window locator. Dock.Avalonia's FloatDockable silently
        // no-ops when this is null, which is why "Pop out to window" didn't
        // produce a window in the first build — the factory was building a
        // dock-window stub but had no way to host it as an OS-level Window.
        // Keyed by nameof(IDockWindow) per the Dock 11.x convention.
        //
        // The Background + TransparencyLevelHint settings are required: by
        // default HostWindow has a transparent fill and an acrylic transparency
        // hint, so on Windows the floated panel sits on top of whatever's
        // behind it on the desktop instead of looking like a proper opaque
        // window. Forcing an opaque dark fill matches the main window.
        HostWindowLocator = new Dictionary<string, Func<IHostWindow?>>
        {
            [nameof(IDockWindow)] = () =>
            {
                var w = new GenieHostWindow
                {
                    Background           = new SolidColorBrush(Color.FromRgb(0x1f, 0x1f, 0x1f)),
                    TransparencyLevelHint = new[] { WindowTransparencyLevel.None },
                };
                // Remember where the user put this float before it goes away —
                // the chrome's X names no tool id, so the window has to tell us
                // which ones it holds while it still knows (public #359).
                w.BeforeClose = () => CaptureFloatBoundsForHost(w);
                w.TitleSource = () => FloatTitleFor(w);
                return w;
            }
        };

        // Hand each Tool its WindowSettings entry so Layout-tab edits repaint
        // live (font, foreground, background, title).
        var ws       = _vm.WindowSettings;
        var gameText = NewGameText(ws);
        var vitals   = new VitalsTool      (_vm.Vitals,           ws.Get("vitals"));
        var room     = new RoomTool        (_vm.Room,             ws.Get("room"));
        var backpack = new BackpackTool    (_vm.Inventory,        ws.Get("backpack"));
        var mapper   = new MapperTool      (_vm.Mapper,           ws.Get("mapper"));
        var logons   = NewStreamTool(_vm.StreamTabs.Logons,   ws);
        var talk     = NewStreamTool(_vm.StreamTabs.Talk,     ws);
        var whispers = NewStreamTool(_vm.StreamTabs.Whispers, ws);
        var thoughts = NewStreamTool(_vm.StreamTabs.Thoughts, ws);
        var combat   = NewStreamTool(_vm.StreamTabs.Combat,   ws);
        var familiar = NewStreamTool(_vm.StreamTabs.Familiar, ws);
        var death    = NewStreamTool(_vm.StreamTabs.Death,    ws);
        var assess   = NewStreamTool(_vm.StreamTabs.Assess,   ws);
        var atmospherics = NewStreamTool(_vm.StreamTabs.Atmospherics, ws);
        var ooc      = NewStreamTool(_vm.StreamTabs.Ooc,      ws);
        var conversation = NewStreamTool(_vm.StreamTabs.Conversation, ws);
        var group    = NewStreamTool(_vm.StreamTabs.Group,    ws);
        var log      = NewStreamTool(_vm.StreamTabs.Log,      ws);
        var itemlog  = NewStreamTool(_vm.StreamTabs.ItemLog,  ws);
        var experience = new ExperienceTool(_vm.Experience,          ws.Get("experience"));
        var analytics  = new AnalyticsTool (_vm.Analytics,           ws.Get("analytics"));
        var insights   = new InsightsTool  (_vm.Insights,            ws.Get("insights"));
        var activeSpells = new ActiveSpellsTool(_vm.ActiveSpells,    ws.Get("active-spells"));
        var timeTracker = new TimeTrackerTool(_vm.TimeTracker,       ws.Get("time-tracker"));
        var inventoryView = new InventoryViewTool(_vm.InventoryView, ws.Get("inventory-view"));
        var scripts    = new ScriptsTool   (_vm.Scripts,            ws.Get("scripts"));
        var scene      = new SceneTool     (_vm.Scene,              ws.Get("scene"));
        var mobs       = new MobsTool      (_vm.Mobs,               ws.Get("mobs"));
        var players    = new PlayersTool   (_vm.Players,            ws.Get("players"));
        var objects    = new ObjectsTool   (_vm.Objects,            ws.Get("objects"));
        var rawXml     = NewRawXmlTool(ws);
        var injuries   = new InjuriesTool  (_vm.Injuries,           ws.Get("injuries"));
        var healing    = new HealingTool   (_vm.Healing,            ws.Get("healing"));

        // ── Default ship layout — three vertical columns ─────────────────
        //   ┌──────────┬─────────────────────┬──────────┐
        //   │ Room     │ Game                │ Backpack │
        //   │          ├─────────────────────┤          │
        //   │ Streams  │ Mapper              │          │
        //   └──────────┴─────────────────────┴──────────┘
        //   Vitals stays in the registry but is OUT of the default-visible
        //   set — duplicates the bottom Status Bar. Users can re-open via
        //   Window → Vitals. Same pattern for any other panel.

        var documentDock = new DocumentDock
        {
            Id               = "docs",
            IsCollapsable    = false,
            VisibleDockables = CreateList<IDockable>(gameText),
            ActiveDockable   = gameText
        };

        // ── Center column: Game (top) + Mapper (bottom) ─────────────────
        var mapperDock = new ToolDock
        {
            Id               = "mapper-dock",
            Alignment        = Alignment.Bottom,
            Proportion       = 0.40,
            VisibleDockables = CreateList<IDockable>(mapper),
            ActiveDockable   = mapper
        };

        var centerCol = new ProportionalDock
        {
            Id               = "center-col",
            Orientation      = Orientation.Vertical,
            Proportion       = 0.56,   // 1.0 - leftCol(0.22) - backpackDock(0.22).
                                       // Without this, Dock.Avalonia treats centerCol as
                                       // "fill the remainder" but the resulting Grid* on
                                       // the column lacks a concrete star-weight, which
                                       // (a) leaves the horizontal splitters between
                                       // leftCol↔centerCol and centerCol↔backpackDock
                                       // un-draggable (no redistribution math to run), and
                                       // (b) makes Maximize→Restore redistribute the
                                       // recovered pixels unevenly because there's nothing
                                       // anchoring the centre column's share.
            IsCollapsable    = false,
            VisibleDockables = CreateList<IDockable>(
                documentDock,
                new ProportionalDockSplitter(),
                mapperDock
            )
        };

        // ── Left column: Room (top) + stream tabs (bottom) ──────────────
        var roomDock = new ToolDock
        {
            Id               = "room-dock",
            Alignment        = Alignment.Left,
            Proportion       = 0.35,
            VisibleDockables = CreateList<IDockable>(room),
            ActiveDockable   = room
        };

        var streamDock = new ToolDock
        {
            Id               = "streams",
            Alignment        = Alignment.Bottom,
            Proportion       = 0.65,
            VisibleDockables = CreateList<IDockable>(logons, talk, whispers, thoughts, combat, familiar, death, assess, log, itemlog),
            ActiveDockable   = combat   // matches screenshot default — Combat tab active
        };

        var leftCol = new ProportionalDock
        {
            Id               = "left-col",
            Orientation      = Orientation.Vertical,
            Proportion       = 0.22,
            IsCollapsable    = false,
            VisibleDockables = CreateList<IDockable>(
                roomDock,
                new ProportionalDockSplitter(),
                streamDock
            )
        };

        // ── Right column: Backpack (full height) ────────────────────────
        var backpackDock = new ToolDock
        {
            Id               = "backpack-dock",
            Alignment        = Alignment.Right,
            Proportion       = 0.22,
            VisibleDockables = CreateList<IDockable>(backpack),
            ActiveDockable   = backpack
        };

        // ── Root: three columns side-by-side ────────────────────────────
        var rootLayout = new ProportionalDock
        {
            Id               = "root-layout",
            Orientation      = Orientation.Horizontal,
            IsCollapsable    = false,
            VisibleDockables = CreateList<IDockable>(
                leftCol,
                new ProportionalDockSplitter(),
                centerCol,
                new ProportionalDockSplitter(),
                backpackDock
            )
        };

        var root = CreateRootDock();
        root.Id               = "root";
        root.IsCollapsable    = false;
        root.VisibleDockables = CreateList<IDockable>(rootLayout);
        root.ActiveDockable   = rootLayout;
        root.DefaultDockable  = rootLayout;
        _root                 = root;
        _mdiDock              = null;   // tabbed: no MDI host (public #364 routing keys on this)

        // ── Dockable registry for Window-menu visibility toggles ──────────
        // Includes the Game document so the user can re-open it from the menu
        // after clicking the X on its tab.
        // Registry maps each tool to its canonical parent dock — used by
        // SetToolVisibility to re-open a hidden tool in its natural spot.
        // After the layout rebuild the parents differ from the pre-rebuild
        // single sideDock: Room → roomDock, Backpack → backpackDock, etc.
        _tools.Clear();
        _tools[gameText.Id] = (gameText, documentDock.Id);
        // Vitals + Experience are hidden by default and re-open as tabs in the
        // right column beside the Backpack. (They previously pointed at a
        // never-tree-attached "side" dock, so their toggles silently no-op'd.)
        _tools[vitals.Id]   = (vitals,   backpackDock.Id);
        _tools[room.Id]     = (room,     roomDock.Id);
        _tools[backpack.Id] = (backpack, backpackDock.Id);
        _tools[mapper.Id]   = (mapper,   mapperDock.Id);
        _tools[logons.Id]   = (logons,   streamDock.Id);
        _tools[talk.Id]     = (talk,     streamDock.Id);
        _tools[whispers.Id] = (whispers, streamDock.Id);
        _tools[thoughts.Id] = (thoughts, streamDock.Id);
        _tools[combat.Id]   = (combat,   streamDock.Id);
        _tools[familiar.Id] = (familiar, streamDock.Id);
        _tools[death.Id]    = (death,    streamDock.Id);
        _tools[assess.Id]   = (assess,   streamDock.Id);
        // Atmospherics: ambient/weather feed — hidden by default (opt-in, #85);
        // re-open via Window → Atmospherics. Homes in the stream dock.
        _tools[atmospherics.Id] = (atmospherics, streamDock.Id);
        // OOC: out-of-character chat (public #260) — hidden by default, re-open
        // via Window → OOC. Opt-in like Atmospherics because DR already sends a
        // bare `main` copy of every OOC line, so the text is never lost while
        // this panel is closed and a new default tab would be intrusive.
        _tools[ooc.Id]      = (ooc,      streamDock.Id);
        // Conversation / Group (public #260): the other two stream windows DR
        // declares with ifClosed='' — same opt-in, hidden-by-default treatment
        // as OOC, for the same reason.
        _tools[conversation.Id] = (conversation, streamDock.Id);
        _tools[group.Id]    = (group,    streamDock.Id);
        _tools[log.Id]      = (log,      streamDock.Id);
        _tools[itemlog.Id]  = (itemlog,  streamDock.Id);
        // Experience: registered but hidden by default (like Vitals) — re-opens
        // beside the Backpack via Window → Experience. The plugin fills it.
        _tools[experience.Id] = (experience, backpackDock.Id);
        // Analytics: skill-history charts — hidden by default, re-opens beside
        // the Backpack via Window → Analytics (grouped with Experience).
        _tools[analytics.Id] = (analytics, backpackDock.Id);
        // Insights: Session Insights findings — hidden by
        // default, re-opens beside the Backpack via Window → Insights
        // (grouped with Analytics, its sibling observer).
        _tools[insights.Id] = (insights, backpackDock.Id);
        // Active Spells: registered but hidden by default (like Experience) —
        // re-opens beside the Backpack via Window → Active Spells. The Spell
        // Timer fills it. First-class tool (not a plugin window) so it keeps MDI
        // decorations and never re-opens itself on a server push (#112).
        _tools[activeSpells.Id] = (activeSpells, backpackDock.Id);
        // Time Tracker: registered but hidden by default — re-opens beside the
        // Backpack via Window → Time Tracker. The builtin tracker fills it.
        // First-class tool (not a plugin window) for the same reasons as
        // Active Spells: top-level menu entry, no self-re-open on repaint.
        _tools[timeTracker.Id] = (timeTracker, backpackDock.Id);
        // Inventory View: registered but hidden by default — re-opens beside the
        // Backpack via Window → Inventory View, /iv open, or a scan completing.
        // First-class tool for the same reasons as Active Spells / Time Tracker.
        _tools[inventoryView.Id] = (inventoryView, backpackDock.Id);
        // Scripts: registered but hidden by default (like Vitals/Experience) —
        // re-opens beside the Backpack via Window → Scripts.
        _tools[scripts.Id]    = (scripts,    backpackDock.Id);
        // Portrait (id "scene"): room/scene artwork — also hidden by default
        // (re-open via Window → Portrait). Lives beside the Backpack when shown.
        _tools[scene.Id]      = (scene,      backpackDock.Id);
        // Mobs / Players / Objects: room-contents lists — hidden by default
        // (re-open via Window → Mobs / Players / Objects). Home beside the Room
        // panel they complement.
        _tools[mobs.Id]       = (mobs,       roomDock.Id);
        _tools[players.Id]    = (players,    roomDock.Id);
        // Objects (#329): what's on the ground — same home and same
        // hidden-by-default treatment as its Mobs/Players siblings.
        _tools[objects.Id]    = (objects,    roomDock.Id);
        // Raw XML (#14): dev/debug protocol dump — hidden by default, re-opens
        // beside the Backpack via Window → Raw XML (grouped with Scripts/Scene).
        _tools[rawXml.Id]     = (rawXml,     backpackDock.Id);
        // Injuries (#18): body-silhouette wound/scar display — hidden by
        // default, re-opens beside the Backpack (with Vitals it complements).
        _tools[injuries.Id]   = (injuries,   backpackDock.Id);
        // Healing (public #263): the Empath console — hidden by default, homes
        // beside the Injuries panel it complements.
        _tools[healing.Id]    = (healing,    backpackDock.Id);

        // ── Home-dock recreation map ─────────────────────────────────────
        // Mirrors the proportions/alignments set on the ToolDocks above so a
        // home dock that Dock pruned on close can be rebuilt where it lived.
        // Values MUST match the dock definitions above. (The Game DocumentDock
        // is IsCollapsable=false, so it never needs rebuilding.)
        _dockHomes.Clear();
        _dockHomes[roomDock.Id]     = new(leftCol.Id,    Alignment.Left,   0.35, AtFront: true);
        _dockHomes[streamDock.Id]   = new(leftCol.Id,    Alignment.Bottom, 0.65, AtFront: false);
        _dockHomes[mapperDock.Id]   = new(centerCol.Id,  Alignment.Bottom, 0.40, AtFront: false);
        _dockHomes[backpackDock.Id] = new(rootLayout.Id, Alignment.Right,  0.22, AtFront: false);

        // Re-register any plugin windows created earlier this session so their
        // Window-menu toggles still resolve after a default-layout rebuild
        // (Reset / legacy load). They're registered (not force-shown) — the user
        // re-opens via Window → Plugin Windows, same as Vitals/Experience.
        foreach (var (id, tool) in _pluginWindowTools)
            _tools[id] = (tool, backpackDock.Id);
        // Same for server dialog windows, so one that was open when the layout
        // was rebuilt (a windowed-mode toggle, public #363) can be re-opened.
        foreach (var (id, tool) in _serverDialogTools)
            _tools[id] = (tool, PluginWindowParentId);

        AttachWindowMenus();
        return root;
    }

    /// <summary>
    /// Windowed (MDI) layout — every panel is a free-floating child window
    /// inside a single MDI <see cref="DocumentDock"/> (Genie 4 "windowed
    /// mode"). Requires Dock 11.3.9+ (<see cref="DocumentLayoutMode.Mdi"/>).
    /// Panel instances and their DataTemplates are identical to
    /// <see cref="CreateLayout"/>; only the container differs, so the Window
    /// menu, per-window settings, and float/visibility plumbing all carry over.
    /// </summary>
    /// <param name="visibleIds">Panel ids to open as windows. Null = the
    /// default set. When restoring a saved layout this is the set that was open
    /// when it was saved, so windows the user had closed stay closed.</param>
    public IRootDock CreateMdiLayout(IReadOnlyCollection<string>? visibleIds = null)
    {
        // Host-window locator is harmless in MDI mode (children are in-window,
        // not OS windows) but a panel can still be floated out to a real
        // window, so keep it wired exactly as the tabbed path does.
        HostWindowLocator = new Dictionary<string, Func<IHostWindow?>>
        {
            [nameof(IDockWindow)] = () =>
            {
                var w = new GenieHostWindow
                {
                    Background            = new SolidColorBrush(Color.FromRgb(0x1f, 0x1f, 0x1f)),
                    TransparencyLevelHint = new[] { WindowTransparencyLevel.None },
                };
                w.BeforeClose = () => CaptureFloatBoundsForHost(w);
                w.TitleSource = () => FloatTitleFor(w);
                return w;
            }
        };

        var ws         = _vm.WindowSettings;
        var gameText   = NewGameText(ws);
        var vitals     = new VitalsTool      (_vm.Vitals,             ws.Get("vitals"));
        var room       = new RoomTool        (_vm.Room,               ws.Get("room"));
        var backpack   = new BackpackTool    (_vm.Inventory,          ws.Get("backpack"));
        var mapper     = new MapperTool      (_vm.Mapper,             ws.Get("mapper"));
        var logons     = NewStreamTool(_vm.StreamTabs.Logons,   ws);
        var talk       = NewStreamTool(_vm.StreamTabs.Talk,     ws);
        var whispers   = NewStreamTool(_vm.StreamTabs.Whispers, ws);
        var thoughts   = NewStreamTool(_vm.StreamTabs.Thoughts, ws);
        var combat     = NewStreamTool(_vm.StreamTabs.Combat,   ws);
        var familiar   = NewStreamTool(_vm.StreamTabs.Familiar, ws);
        var death      = NewStreamTool(_vm.StreamTabs.Death,    ws);
        var assess     = NewStreamTool(_vm.StreamTabs.Assess,   ws);
        var atmospherics = NewStreamTool(_vm.StreamTabs.Atmospherics, ws);
        var ooc        = NewStreamTool(_vm.StreamTabs.Ooc,      ws);
        var conversation = NewStreamTool(_vm.StreamTabs.Conversation, ws);
        var group      = NewStreamTool(_vm.StreamTabs.Group,    ws);
        var log        = NewStreamTool(_vm.StreamTabs.Log,      ws);
        var itemlog    = NewStreamTool(_vm.StreamTabs.ItemLog,  ws);
        var experience = new ExperienceTool  (_vm.Experience,          ws.Get("experience"));
        var analytics  = new AnalyticsTool   (_vm.Analytics,           ws.Get("analytics"));
        var insights   = new InsightsTool    (_vm.Insights,            ws.Get("insights"));
        var activeSpells = new ActiveSpellsTool(_vm.ActiveSpells,       ws.Get("active-spells"));
        var timeTracker = new TimeTrackerTool (_vm.TimeTracker,        ws.Get("time-tracker"));
        var inventoryView = new InventoryViewTool(_vm.InventoryView,   ws.Get("inventory-view"));
        var scripts    = new ScriptsTool      (_vm.Scripts,            ws.Get("scripts"));
        var scene      = new SceneTool        (_vm.Scene,              ws.Get("scene"));
        var mobs       = new MobsTool         (_vm.Mobs,               ws.Get("mobs"));
        var players    = new PlayersTool      (_vm.Players,            ws.Get("players"));
        var objects    = new ObjectsTool      (_vm.Objects,            ws.Get("objects"));
        var rawXml     = NewRawXmlTool(ws);
        var injuries   = new InjuriesTool     (_vm.Injuries,           ws.Get("injuries"));
        var healing    = new HealingTool      (_vm.Healing,            ws.Get("healing"));

        // Every MDI panel in canonical order, paired with its id.
        var panels = new (string Id, IDockable Dockable)[]
        {
            ("game-text", gameText), ("room", room), ("mapper", mapper), ("backpack", backpack),
            ("logons", logons), ("talk", talk), ("whispers", whispers), ("thoughts", thoughts),
            ("combat", combat), ("familiar", familiar), ("death", death), ("assess", assess),
            ("atmospherics", atmospherics), ("ooc", ooc),
            ("conversation", conversation), ("group", group), ("log", log), ("itemlog", itemlog),
            ("vitals", vitals), ("experience", experience), ("analytics", analytics),
            ("insights", insights),
            ("active-spells", activeSpells),
            ("time-tracker", timeTracker), ("inventory-view", inventoryView),
            ("scripts", scripts), ("scene", scene),
            ("mobs", mobs), ("players", players), ("objects", objects), ("raw-xml", rawXml),
            ("injuries", injuries), ("healing", healing),
        };

        // Which panels open as windows. Default mirrors the tabbed layout
        // (Vitals + Experience stay registered-but-hidden).
        var defaultVisible = new[]
        {
            "game-text", "room", "mapper", "backpack",
            "logons", "talk", "whispers", "thoughts", "combat",
            "familiar", "death", "assess", "log", "itemlog",
        };
        var show = new HashSet<string>(
            visibleIds is { Count: > 0 } ? visibleIds : defaultVisible,
            StringComparer.OrdinalIgnoreCase);

        var visibleDockables = panels.Where(p => show.Contains(p.Id))
                                     .Select(p => p.Dockable).ToArray();
        if (visibleDockables.Length == 0)        // never leave the MDI dock empty
            visibleDockables = new IDockable[] { gameText };
        var active = visibleDockables.FirstOrDefault(
                         d => string.Equals(d.Id, "game-text", StringComparison.OrdinalIgnoreCase))
                     ?? visibleDockables[0];

        var mdiDock = new DocumentDock
        {
            Id                = "mdi",
            Title             = "Windows",
            IsCollapsable     = false,
            CanCreateDocument = false,
            LayoutMode        = DocumentLayoutMode.Mdi,
            VisibleDockables  = CreateList<IDockable>(visibleDockables),
            ActiveDockable    = active,
        };
        _mdiDock = mdiDock;

        var rootLayout = new ProportionalDock
        {
            Id               = "root-layout",
            Orientation      = Orientation.Horizontal,
            IsCollapsable    = false,
            VisibleDockables = CreateList<IDockable>(mdiDock),
        };

        var root = CreateRootDock();
        root.Id               = "root";
        root.IsCollapsable    = false;
        root.VisibleDockables = CreateList<IDockable>(rootLayout);
        root.ActiveDockable   = rootLayout;
        root.DefaultDockable  = rootLayout;
        // Windowed mode CONTAINS its children, as Genie 4's did (public #364).
        // Without this a child dragged by its title text started a Dock
        // drag-drop, and releasing it anywhere that wasn't a drop target —
        // outside the main window, say — floated it into a native OS window
        // with ordinary float chrome instead of the skinned bar. The root
        // policy outranks each panel's own CanFloat, and every float path
        // (that drag, the context menus, FactoryBase.FloatDockable) resolves
        // through it, so nothing can leave the host. ShowToolFloating/FloatTool
        // route to an MDI child on their own, because a refused float would
        // otherwise leave the panel shown nowhere.
        root.RootDockCapabilityPolicy = new DockCapabilityPolicy { CanFloat = false };
        _root                 = root;

        // Registry for Window-menu visibility toggles — ALL panels are
        // registered (so a closed/hidden one can be re-opened from the menu),
        // even though only the `show` set starts visible. No nested home docks
        // in MDI mode.
        _tools.Clear();
        foreach (var p in panels)
            _tools[p.Id] = (p.Dockable, mdiDock.Id);
        _dockHomes.Clear();

        foreach (var (id, tool) in _pluginWindowTools)
            _tools[id] = (tool, mdiDock.Id);
        foreach (var (id, tool) in _serverDialogTools)
            _tools[id] = (tool, mdiDock.Id);

        AttachWindowMenus();
        return root;
    }

    /// <summary>Build + initialise the MDI layout, ready to assign to the
    /// DockControl. MDI counterpart of <see cref="BuildDefaultLayout"/>.
    /// <paramref name="savedBounds"/> (if any) restores each child window's
    /// last position/size/state.</summary>
    /// <param name="savedTree">The layout's tree snapshot, read only for the
    /// titles of the player's own windows it recreates (public #500).</param>
    public IRootDock BuildMdiLayout(
        IReadOnlyDictionary<string, Settings.MdiWindowBounds>? savedBounds = null,
        DockNodeSnapshot? savedTree = null)
    {
        // A window of the player's own (#window add, #echo >name, Layout ▸
        // Windows ▸ Add) in the saved geometry is recreated first, as the
        // tabbed restore does from its tree leaves (public #500). It used to be
        // left out, so a windowed layout came back without ExpMods until a
        // script next wrote to it.
        var recreated = new List<string>();
        if (savedBounds is { Count: > 0 })
        {
            var titles = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            CollectLeafTitles(savedTree, titles);
            foreach (var id in savedBounds.Keys)
            {
                if (!IsPluginWindowId(id) || _pluginWindowTools.ContainsKey(id)) continue;
                CreatePluginWindowTool(id, titles.GetValueOrDefault(id));
                recreated.Add(id);
            }
        }

        // The saved geometry keys are exactly the windows that were open, so
        // restore opens only those (closed windows stay closed).
        var visibleIds = savedBounds is { Count: > 0 } ? savedBounds.Keys.ToList() : null;
        var root = CreateMdiLayout(visibleIds);
        InitLayout(root);
        if (savedBounds is { Count: > 0 }) ApplyMdiBounds(savedBounds);

        // The MDI panel table holds only Genie's own panels, so open the
        // recreated ones here (they already have their geometry).
        foreach (var id in recreated)
            if (!IsToolVisible(id)) SetToolVisibility(id, true);
        CaptureAllPositions();
        return root;
    }

    private static void CollectLeafTitles(DockNodeSnapshot? node, Dictionary<string, string?> titles)
    {
        if (node is null) return;
        if (node.Kind == "leaf" && node.Id is { Length: > 0 } id && node.Title is { Length: > 0 } t)
            titles[id] = t;
        foreach (var c in node.Children) CollectLeafTitles(c, titles);
    }

    /// <summary>True while the live layout is windowed (MDI) mode — set by
    /// <see cref="CreateMdiLayout"/>, cleared by every tabbed build.</summary>
    public bool IsWindowedLayout => _mdiDock is not null;

    // ── Carrying the arrangement across a mode toggle (public #363) ──────────
    // Toggling Windowed Mode used to rebuild the other mode's canonical default
    // from scratch, so the panels the user had open, how they were grouped and
    // how big they were all vanished the moment the item was clicked.

    /// <summary>The tabbed tree (and its floats) as it stood when windowed mode
    /// was last entered, so going back restores it rather than the default.
    /// In-memory only, like the VM's MDI bounds cache; a layout load forgets it
    /// (<see cref="ForgetTabbedArrangement"/>).</summary>
    private DockNodeSnapshot? _tabbedTreeCache;
    private List<FloatingWindowSnapshot>? _tabbedFloatsCache;

    /// <summary>Every registered panel currently shown anywhere — docked, in a
    /// float, or as an MDI child.</summary>
    public IReadOnlyList<string> OpenPanelIds() =>
        _tools.Keys.Where(IsToolVisible).ToList();

    /// <summary>Drop the remembered tabbed arrangement — a layout the user
    /// loads is a fresher statement of what they want than the one they had
    /// before it.</summary>
    public void ForgetTabbedArrangement()
    {
        _tabbedTreeCache   = null;
        _tabbedFloatsCache = null;
    }

    /// <summary>
    /// Tabbed → windowed, keeping the arrangement: every open panel (docked or
    /// floating) becomes an MDI child and every closed one stays closed. A panel
    /// with geometry in <paramref name="cachedBounds"/> (it was a window earlier
    /// this session) goes back there; the rest tile where their dock group was
    /// (<see cref="MdiTiler"/>). The area defaults to the dock area's measured
    /// size. Closes the outgoing floats itself, since it has to read them first.
    /// </summary>
    public IRootDock ConvertToMdiLayout(
        IReadOnlyDictionary<string, Settings.MdiWindowBounds>? cachedBounds,
        double areaWidth = double.NaN, double areaHeight = double.NaN)
    {
        var open   = OpenPanelIds();
        var tree   = CaptureLayout();
        var floats = CaptureFloatingWindows();

        if (!(double.IsFinite(areaWidth) && areaWidth > 0 && double.IsFinite(areaHeight) && areaHeight > 0))
            (areaWidth, areaHeight) = MeasureDockArea();

        // Extras: floats first (they aren't in the tree), then anything else
        // open that the tree walk didn't place.
        var extras = floats.SelectMany(f => f.ToolIds).Concat(open);
        var tiles  = MdiTiler.Tile(tree, areaWidth, areaHeight, extras);

        var bounds = new Dictionary<string, Settings.MdiWindowBounds>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in open)
        {
            if (cachedBounds is not null && cachedBounds.TryGetValue(id, out var cached))
                bounds[id] = cached;
            else if (tiles.TryGetValue(id, out var tile))
                bounds[id] = tile;
        }

        _tabbedTreeCache   = tree;
        _tabbedFloatsCache = floats;

        CloseFloatingWindows();
        var root = BuildMdiLayout(bounds);

        // Plugin windows and server dialogs aren't in the MDI panel table, so
        // BuildMdiLayout can't open them; do it here. ApplyMdiBounds already
        // gave their (session-long) dockables their geometry.
        foreach (var id in open)
            if (!IsToolVisible(id)) SetToolVisibility(id, true);
        return root;
    }

    /// <summary>What <see cref="ConvertToTabbedLayout"/> leaves for the host to
    /// finish once the new tree is live on the DockControl: floats to restore
    /// (they need the owner window realised) and whether the default layout's
    /// floating Mapper should be floated.</summary>
    public sealed record TabbedConversion(
        IRootDock Root, List<FloatingWindowSnapshot> Floats, bool FloatMapper);

    /// <summary>
    /// Windowed → tabbed, keeping the set of open panels. The structure is the
    /// tabbed arrangement the user had before entering windowed mode this
    /// session, or the default when there wasn't one; either way a panel closed
    /// in windowed mode stays closed and one opened there comes back docked at
    /// its last docked spot (or its home).
    /// </summary>
    public TabbedConversion ConvertToTabbedLayout()
    {
        var open = new HashSet<string>(OpenPanelIds(), StringComparer.OrdinalIgnoreCase);
        CloseFloatingWindows();

        IRootDock root;
        var floats = new List<FloatingWindowSnapshot>();
        var floatMapper = false;
        if (_tabbedTreeCache is { } tree)
        {
            // CreateLayout first: it resets the registry and home-dock map to the
            // tabbed ones (the MDI build pointed every panel at "mdi"), and
            // BuildLayout then reuses those registered instances as its leaves.
            CreateLayout();
            root = BuildLayout(tree);
            foreach (var f in _tabbedFloatsCache ?? new List<FloatingWindowSnapshot>())
            {
                var ids = f.ToolIds.Where(open.Contains).ToList();
                if (ids.Count > 0)
                    floats.Add(new FloatingWindowSnapshot
                    {
                        ToolIds = ids, X = f.X, Y = f.Y, Width = f.Width, Height = f.Height,
                    });
            }
        }
        else
        {
            root = BuildDefaultLayout();
            // The default presents the Mapper floating — only if it's open.
            floatMapper = open.Contains("mapper");
        }
        ForgetTabbedArrangement();

        // Reconcile the tree with what was open. A panel headed back to a float
        // is left to RestoreFloatingWindows, which floats it from wherever it is.
        var floated = new HashSet<string>(floats.SelectMany(f => f.ToolIds), StringComparer.OrdinalIgnoreCase);
        foreach (var id in _tools.Keys.ToList())
        {
            var want = open.Contains(id);
            if (want && floated.Contains(id)) continue;
            if (IsToolVisible(id) != want) SetToolVisibility(id, want);
        }
        return new TabbedConversion(root, floats, floatMapper);
    }

    /// <summary>The dock area's size in DIPs, from the bounds Dock tracks on
    /// the top-level layout node; the tiler's fallback when it hasn't been
    /// measured (no window yet).</summary>
    private (double Width, double Height) MeasureDockArea()
    {
        if (_root?.VisibleDockables is { Count: > 0 } top)
        {
            top[0].GetVisibleBounds(out _, out _, out var w, out var h);
            if (double.IsFinite(w) && w > 0 && double.IsFinite(h) && h > 0) return (w, h);
        }
        return (MdiTiler.FallbackWidth, MdiTiler.FallbackHeight);
    }

    // ── Windowed-mode (MDI) per-window geometry ────────────────────────────
    // Every dockable in Dock.Model.Mvvm (Tool AND Document) implements
    // IMdiDocument, so each floating panel carries its own MdiBounds/MdiState.

    /// <summary>Read the current MDI geometry of every panel that has a
    /// non-empty rect. Called before leaving windowed mode and on app close
    /// so positions survive restarts.</summary>
    public Dictionary<string, Settings.MdiWindowBounds> CaptureMdiBounds()
    {
        var result = new Dictionary<string, Settings.MdiWindowBounds>();
        // Iterate the MDI dock's live VisibleDockables — i.e. only the windows
        // currently OPEN. A panel the user closed is no longer here, so it
        // isn't recorded and won't be re-opened on restore. (Iterating _tools
        // would also capture closed panels' stale bounds.)
        if (_mdiDock?.VisibleDockables is not { } open) return result;
        foreach (var dockable in open)
        {
            if (dockable is Dock.Model.Controls.IMdiDocument mdi &&
                dockable.Id is { Length: > 0 } id)
            {
                var r = mdi.MdiBounds;
                // Only capture real, finite rects — a window that was never
                // realised (or is minimised) can report NaN/Infinity bounds,
                // which would crash the layout's JSON write.
                if (double.IsFinite(r.X) && double.IsFinite(r.Y) &&
                    double.IsFinite(r.Width) && double.IsFinite(r.Height) &&
                    r.Width > 0 && r.Height > 0)
                    result[id] = new Settings.MdiWindowBounds(
                        r.X, r.Y, r.Width, r.Height, mdi.MdiState.ToString());
            }
        }
        return result;
    }

    /// <summary>Restore saved MDI geometry onto the freshly built panels.</summary>
    public void ApplyMdiBounds(IReadOnlyDictionary<string, Settings.MdiWindowBounds> bounds)
    {
        foreach (var (_, (dockable, _)) in _tools)
        {
            if (dockable is Dock.Model.Controls.IMdiDocument mdi &&
                dockable.Id is { Length: > 0 } id &&
                bounds.TryGetValue(id, out var b))
            {
                mdi.MdiBounds = new Dock.Model.Core.DockRect(b.X, b.Y, b.Width, b.Height);
                if (Enum.TryParse<Dock.Model.Core.MdiWindowState>(b.State, out var st))
                    mdi.MdiState = st;
            }
        }
    }

    // ── Layout snapshot (full-tree round-trip) ─────────────────────────────

    /// <summary>
    /// Capture the live dock tree (proportions, alignments, active tabs,
    /// container structure) into a serializable snapshot. Leaf tools/documents
    /// are recorded by id; their view-models stay attached to the live
    /// instances, which <see cref="BuildLayout"/> re-uses. Returns null if the
    /// layout hasn't been created yet.
    /// </summary>
    public DockNodeSnapshot? CaptureLayout()
    {
        // root.VisibleDockables[0] is the top-level "root-layout" ProportionalDock.
        if (_root?.VisibleDockables is not { Count: > 0 } top) return null;
        return Capture(top[0]);
    }

    private static DockNodeSnapshot? Capture(IDockable node) => node switch
    {
        ProportionalDockSplitter => new DockNodeSnapshot { Kind = "splitter" },

        ProportionalDock pd => new DockNodeSnapshot
        {
            Kind        = "proportional",
            Id          = pd.Id,
            Orientation = pd.Orientation.ToString(),
            Proportion  = pd.Proportion,
            Children    = CaptureChildren(pd.VisibleDockables),
        },

        DocumentDock dd => new DockNodeSnapshot
        {
            Kind       = "documentdock",
            Id         = dd.Id,
            Proportion = dd.Proportion,
            ActiveId   = dd.ActiveDockable?.Id,
            Children   = CaptureChildren(dd.VisibleDockables),
        },

        ToolDock td => new DockNodeSnapshot
        {
            Kind       = "tooldock",
            Id         = td.Id,
            Alignment  = td.Alignment.ToString(),
            Proportion = td.Proportion,
            ActiveId   = td.ActiveDockable?.Id,
            Children   = CaptureChildren(td.VisibleDockables),
        },

        // Any other dockable is a leaf tool/document — store by id. For plugin
        // windows also persist the Title so the panel restores with its caption
        // before the plugin runs again.
        { } leaf => new DockNodeSnapshot
        {
            Kind  = "leaf",
            Id    = leaf.Id,
            Title = IsPluginWindowId(leaf.Id) ? leaf.Title : null,
        },
    };

    private static List<DockNodeSnapshot> CaptureChildren(IList<IDockable>? children)
    {
        var list = new List<DockNodeSnapshot>();
        if (children is null) return list;
        foreach (var c in children)
            if (Capture(c) is { } snap) list.Add(snap);
        return list;
    }

    // ── Pinned side tabs (public #578) ────────────────────────────────────
    // Pinning a panel moves it out of its ToolDock into one of the root's four
    // pinned lists, outside the tree CaptureLayout walks. Saved separately,
    // like floats.

    /// <summary>The root's pinned lists, one per edge, in a fixed order.</summary>
    private static IEnumerable<(Alignment Side, IList<IDockable>? List)> PinnedLists(IRootDock root) => new[]
    {
        (Alignment.Left,   root.LeftPinnedDockables),
        (Alignment.Right,  root.RightPinnedDockables),
        (Alignment.Top,    root.TopPinnedDockables),
        (Alignment.Bottom, root.BottomPinnedDockables),
    };

    /// <summary>Snapshot every panel pinned to an edge of the main window: its
    /// id, the edge, and the size its slide-out opens at.</summary>
    public List<PinnedPanelSnapshot> CapturePinnedPanels()
    {
        var list = new List<PinnedPanelSnapshot>();
        if (_root is null) return list;
        foreach (var (side, pinned) in PinnedLists(_root))
        {
            if (pinned is null) continue;
            foreach (var d in pinned)
            {
                if (d.Id is not { Length: > 0 } id) continue;
                d.GetPinnedBounds(out _, out _, out var w, out var h);
                bool sized = double.IsFinite(w) && w > 0 && double.IsFinite(h) && h > 0;
                list.Add(new PinnedPanelSnapshot
                {
                    Id     = id,
                    Side   = side.ToString(),
                    Width  = sized ? w : double.NaN,
                    Height = sized ? h : double.NaN,
                    Title  = IsPluginWindowId(id) || IsServerDialogId(id) ? d.Title : null,
                });
            }
        }
        return list;
    }

    /// <summary>Is this panel pinned to an edge of the live root?</summary>
    public bool IsToolPinned(string id) => FindPinned(id) is not null;

    /// <summary>The panel with this id if it is pinned to an edge of the live
    /// root, else null.</summary>
    private IDockable? FindPinned(string id) =>
        _root is null ? null
            : PinnedLists(_root).SelectMany(p => p.List ?? (IEnumerable<IDockable>)Array.Empty<IDockable>())
                                .FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Pin the panels recorded by <see cref="CapturePinnedPanels"/> back to
    /// their edges of the freshly built root. Run right after
    /// <see cref="BuildLayout"/>: pinning is a model change, so unlike floats it
    /// needs no realized window. A panel that the tree already shows, or that
    /// is already pinned, is left where it is; an unknown id is skipped.
    ///
    /// <para>Each panel goes through Dock's own <c>PinDockable</c>, from a
    /// group of its own aligned to the saved edge. That group is not part of
    /// the tree, so unpinning later finds (or makes) a group on that edge —
    /// the same thing Dock does when the panel's old group has gone.</para>
    /// </summary>
    public void RestorePinnedPanels(IEnumerable<PinnedPanelSnapshot> pinned)
    {
        if (_root is null) return;
        foreach (var p in pinned)
        {
            if (p?.Id is not { Length: > 0 } id) continue;
            if (FindByIdInTree(_root, id) is not null || IsToolPinned(id)) continue;
            if (!Enum.TryParse<Alignment>(p.Side, ignoreCase: true, out var side)
                || side is not (Alignment.Left or Alignment.Right or Alignment.Top or Alignment.Bottom))
                side = Alignment.Left;   // Dock pins an unaligned group's panel to the left too

            if (BuildNode(new DockNodeSnapshot { Kind = "leaf", Id = id, Title = p.Title }) is not { } dockable
                || dockable is IDock)
                continue;

            var group = new ToolDock { Id = $"pinned-{id}", Alignment = side };
            group.VisibleDockables = CreateList(dockable);
            group.ActiveDockable   = dockable;
            InitDockable(group, _root);
            InitDockable(dockable, group);
            dockable.OriginalOwner = null;

            PinDockable(dockable);
            if (!IsToolPinned(id))
            {
                // Pinning refused (a panel that can't be pinned): show it docked
                // rather than leave it in a group nobody can see.
                RemoveVisibleDockable(group, dockable);
                SetToolVisibility(id, true);
                continue;
            }

            if (double.IsFinite(p.Width) && p.Width > 0 && double.IsFinite(p.Height) && p.Height > 0)
                dockable.SetPinnedBounds(0, 0, p.Width, p.Height);
        }
    }

    /// <summary>
    /// Rebuild a full dock tree from a snapshot, re-using the live leaf tool
    /// instances from the registry (so view-models stay wired). Returns a new
    /// fully-initialised <see cref="IRootDock"/> ready to assign to the
    /// DockControl. Updates <see cref="_root"/> so subsequent visibility
    /// queries operate on the new tree.
    /// </summary>
    public IRootDock BuildLayout(DockNodeSnapshot snapshot)
    {
        var rootLayout = BuildNode(snapshot);

        var root = CreateRootDock();
        root.Id               = "root";
        root.IsCollapsable    = false;
        root.VisibleDockables = CreateList(rootLayout!);
        root.ActiveDockable   = rootLayout;
        root.DefaultDockable  = rootLayout;
        _root                 = root;
        _mdiDock              = null;

        InitLayout(root);
        // Re-prime the "last-known position" cache against the snapshot's
        // structure — _dockHomes may not match a saved layout's grandparent
        // ids, but _lastKnownPositions just records whatever ended up where.
        CaptureAllPositions();
        return root;
    }

    /// <summary>
    /// Build the canonical default 3-column layout AND initialise it, ready to
    /// assign to the DockControl. Used at startup and as the base for the
    /// legacy (no-snapshot) load path: rebuilding from scratch guarantees every
    /// parent ToolDock exists again, so a tool whose dock was auto-removed when
    /// it was closed can be re-shown. The DockControl runs with
    /// InitializeLayout="False" so this is the single, deterministic init.
    /// </summary>
    public IRootDock BuildDefaultLayout()
    {
        var root = CreateLayout();
        InitLayout(root);
        CaptureAllPositions();
        return root;
    }

    /// <summary>
    /// Armed by the call sites that present the <em>default</em> layout to the
    /// user (first-run startup, Reset to Default Layout, leaving windowed mode).
    /// When set, <see cref="FloatMapperIfPending"/> pops the Mapper out into its
    /// own floating window — the out-of-box default is a floating Mapper, not
    /// one docked at the centre-bottom. Restoring a <em>saved</em> layout never
    /// arms this, so the user's persisted Mapper placement is preserved.
    /// </summary>
    public bool PendingMapperFloat { get; set; }

    /// <summary>
    /// If <see cref="PendingMapperFloat"/> is set, float the Mapper now that the
    /// dock tree is live and the owner window is shown (FloatDockable needs both,
    /// so this must run after the window opens — not at <c>BuildDefaultLayout</c>
    /// time). Idempotent: clears the flag so it fires once per default-layout
    /// presentation. The Mapper stays in the dockable registry with its centre-
    /// bottom home intact, so the user can re-dock it any time.
    /// </summary>
    public void FloatMapperIfPending()
    {
        if (!PendingMapperFloat) return;
        PendingMapperFloat = false;
        FloatTool("mapper");
    }

    // ── Checking a tree from outside the stores ─────────────────────────────
    // BuildLayout trusts its snapshot. A file picked with Load Layout ▸ Browse
    // is checked with these first; keep them in step with BuildNode.

    private static bool IsDockKind(string? kind) => kind is "proportional" or "documentdock" or "tooldock";

    /// <summary>The most windows a tree from a file may hold. Genie has about
    /// thirty, and a plugin or server dialog window is made for each leaf that
    /// names one, so a file cannot ask for thousands.</summary>
    internal const int MaxTreeWindows = 200;

    /// <summary>The most entries a tree from a file may hold: groups, splitters
    /// and windows. <see cref="BuildNode"/> makes an object for each, also for an
    /// empty group. Four a window is every window alone in its group with a
    /// split between each two; the largest shipped layout has 47 for 17 windows.</summary>
    internal const int MaxTreeNodes = 4 * MaxTreeWindows;

    /// <summary>The most document groups a tree from a file may hold. A budget,
    /// not a bound: one takes several times what a tool group takes to show, and
    /// the shipped layouts hold two at most. A layout the program saved can hold
    /// more. Every document group of a loaded layout stays when it is emptied,
    /// so dragging the game window out of a group it shares, emptying that
    /// group, saving and loading leaves one more each time.</summary>
    internal const int MaxTreeDocumentGroups = 32;

    /// <summary>Why <see cref="BuildLayout"/> could not build this tree, or null.</summary>
    internal static string? TreeProblem(DockNodeSnapshot root, IReadOnlySet<string> windows)
    {
        if (!IsDockKind(root.Kind)) return "its dock tree does not start with a group of windows";
        if (GroupProblem(root, windows) is { } problem) return problem;
        // Ids are matched without case, as the windows are looked up.
        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var (nodes, leaves, documents) = Count(root, windows, named);
        if (leaves > MaxTreeWindows) return $"its dock tree holds more than {MaxTreeWindows} windows";
        // The program shows a window in one place. Named again, the builder
        // puts the same window into a second group, and showing it there is slow.
        if (named.Count < leaves) return "its dock tree names a window more than once";
        if (documents > MaxTreeDocumentGroups)
            return $"its dock tree holds more than {MaxTreeDocumentGroups} document groups";
        return nodes > MaxTreeNodes
            ? $"its dock tree holds more than {MaxTreeNodes} groups, splitters and windows"
            : null;
    }

    // What BuildNode makes: every group and splitter, and the windows it can
    // show, whose ids go into `named`. A leaf it skips and a kind it does not
    // know make nothing. Called after GroupProblem, so no group's list and no
    // entry is null.
    private static (int Nodes, int Windows, int DocumentGroups) Count(
        DockNodeSnapshot node, IReadOnlySet<string> windows, HashSet<string> named)
    {
        if (node.Kind == "leaf")
        {
            if (node.Id is not { } id || !IsWindowId(id, windows)) return (0, 0, 0);
            named.Add(id);
            return (1, 1, 0);
        }
        if (node.Kind == "splitter") return (1, 0, 0);
        if (!IsDockKind(node.Kind)) return (0, 0, 0);

        var (nodes, leaves, documents) = (1, 0, node.Kind == "documentdock" ? 1 : 0);
        foreach (var child in node.Children)
        {
            var (n, w, d) = Count(child, windows, named);
            nodes += n; leaves += w; documents += d;
        }
        return (nodes, leaves, documents);
    }

    private static string? GroupProblem(DockNodeSnapshot group, IReadOnlySet<string> windows)
    {
        // A floating window is looked up in the tree by id. A group that
        // answers to a window's id would be floated in its place, empty.
        if (group.Id is { } groupId && IsWindowId(groupId, windows))
            return "a group in its dock tree has the id of a window";
        // NaN is an automatic share; any other share has to be a size.
        if (!double.IsNaN(group.Proportion) && !(double.IsFinite(group.Proportion) && group.Proportion >= 0))
            return "a group in its dock tree has a share that is not a size";
        if (group.Children is null) return "a group in its dock tree has no list of windows";
        // The program's tab groups hold windows only. The builder would make a
        // tab of a group or a splitter put in one, at many times its cost.
        var tabs = group.Kind is "tooldock" or "documentdock";
        foreach (var child in group.Children)
        {
            if (child is null) return "its dock tree has an empty entry";
            if (tabs && (IsDockKind(child.Kind) || child.Kind == "splitter"))
                return "a group of tabs in its dock tree holds a group or a splitter";
            if (IsDockKind(child.Kind) && GroupProblem(child, windows) is { } deeper) return deeper;
        }
        return null;
    }

    /// <summary>True when the tree holds at least one window
    /// <see cref="BuildNode"/> can show: one of <paramref name="windows"/>, or a
    /// plugin or server dialog window, which it makes on the spot. A tree with
    /// none would close every window if it were applied.</summary>
    internal static bool NamesAWindow(DockNodeSnapshot? node, IReadOnlySet<string> windows)
    {
        if (node is null) return false;
        if (node.Kind == "leaf") return node.Id is { } id && IsWindowId(id, windows);
        return IsDockKind(node.Kind) && node.Children is { } children
            && children.Any(child => NamesAWindow(child, windows));
    }

    private static bool IsWindowId(string id, IReadOnlySet<string> windows) =>
        windows.Contains(id) || IsPluginWindowId(id) || IsServerDialogId(id);

    private IDockable? BuildNode(DockNodeSnapshot n)
    {
        switch (n.Kind)
        {
            case "proportional":
            {
                var kids = BuildChildren(n.Children);
                return new ProportionalDock
                {
                    Id               = n.Id ?? "",
                    Orientation      = ParseOrientation(n.Orientation),
                    Proportion       = n.Proportion,
                    IsCollapsable    = false,
                    IsEmpty          = ComputeIsEmpty(kids),
                    VisibleDockables = CreateList(kids.ToArray()),
                };
            }
            case "documentdock":
            {
                var kids = BuildChildren(n.Children);
                return new DocumentDock
                {
                    Id               = n.Id ?? "docs",
                    IsCollapsable    = false,
                    Proportion       = n.Proportion,
                    IsEmpty          = ComputeIsEmpty(kids),
                    VisibleDockables = CreateList(kids.ToArray()),
                    ActiveDockable   = FindById(kids, n.ActiveId),
                };
            }
            case "tooldock":
            {
                var kids = BuildChildren(n.Children);
                return new ToolDock
                {
                    Id               = n.Id ?? "",
                    Alignment        = ParseAlignment(n.Alignment),
                    Proportion       = n.Proportion,
                    IsEmpty          = ComputeIsEmpty(kids),
                    VisibleDockables = CreateList(kids.ToArray()),
                    ActiveDockable   = FindById(kids, n.ActiveId),
                };
            }
            case "splitter":
                return new ProportionalDockSplitter();
            case "leaf":
                if (n.Id is null) return null;
                if (_tools.TryGetValue(n.Id, out var entry)) return entry.Dockable;
                // A plugin window from a saved layout whose plugin hasn't pushed
                // content yet this session — recreate the panel from the snapshot
                // (with its persisted title) so the arrangement restores; the
                // plugin repopulates it on its next SetWindow.
                if (IsPluginWindowId(n.Id))
                {
                    // Window names that were dynamic plugin panels in earlier
                    // builds but are first-class tools now (Time Tracker moved
                    // builtin): map the stale leaf onto the real tool in its
                    // saved spot instead of resurrecting a dead generic panel
                    // no extension will ever write to again.
                    var migrated = n.Id.Substring(PluginWindowPrefix.Length) switch
                    {
                        "time tracker"   => "time-tracker",
                        "inventory view" => "inventory-view",   // was the external DLL's panel
                        _                => null,
                    };
                    if (migrated is not null)
                        return _tools.TryGetValue(migrated, out var m) ? m.Dockable : null;
                    return CreatePluginWindowTool(n.Id, n.Title);
                }
                // A server dialog window from a saved layout (#156): recreate
                // it in its saved spot with its saved title so the arrangement
                // survives a restart. It fills when DR next sends the dialog;
                // the host hides it again if its mapping no longer renders
                // (ReconcileServerDialogWindows).
                if (IsServerDialogId(n.Id))
                    return CreateServerDialogTool(n.Id.Substring(ServerDialogPrefix.Length), n.Title);
                return null;   // unregistered id — skip
            default:
                return null;
        }
    }

    /// <summary>
    /// Mirror of FactoryBase.UpdateIsEmpty for the snapshot-restore path (#219):
    /// docks built here bypass the factory's add/remove bookkeeping, so IsEmpty
    /// (default false) would stay stale for a column that was saved empty — and
    /// the ProportionalDockCollapseSkin keys the visual collapse on IsEmpty.
    /// Children are built bottom-up, so nested docks' IsEmpty is already set.
    /// </summary>
    private static bool ComputeIsEmpty(List<IDockable> kids) =>
        kids.Count == 0 || kids.All(k =>
            k is ISplitter || k is IDock { IsEmpty: true, IsCollapsable: true });

    private List<IDockable> BuildChildren(List<DockNodeSnapshot> children)
    {
        var list = new List<IDockable>();
        foreach (var c in children)
            if (BuildNode(c) is { } node) list.Add(node);
        return list;
    }

    private static IDockable? FindById(List<IDockable> children, string? id)
        => id is null ? null
         : children.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));

    private static Orientation ParseOrientation(string? s)
        => Enum.TryParse<Orientation>(s, ignoreCase: true, out var o) ? o : Orientation.Horizontal;

    private static Alignment ParseAlignment(string? s)
        => Enum.TryParse<Alignment>(s, ignoreCase: true, out var a) ? a : Alignment.Unset;

    // ── Per-window right-click menu ────────────────────────────────────────

    /// <summary>
    /// Build the right-click window menu (Genie 4's Clear / Time Stamp / Name
    /// List Only / Close Window) for every registered dockable that doesn't yet
    /// have one. Idempotent — the dockables persist across layout rebuilds, so a
    /// menu (and its WindowSettings.Changed subscription) is built once.
    /// </summary>
    private void AttachWindowMenus()
    {
        foreach (var (id, entry) in _tools)
            if (entry.Dockable is IWindowMenuHost { WindowMenu: null } host)
                host.WindowMenu = BuildWindowMenu(id, entry.Dockable);
    }

    /// <summary>
    /// Construct the menu model for one window, enabling only the items that
    /// apply to its type: Close for every tool (not the primary game document);
    /// Clear for windows with a line buffer; Time Stamp + Name List Only for the
    /// per-line text feeds (streams + game window).
    /// </summary>
    private WindowMenuModel BuildWindowMenu(string id, IDockable dockable)
    {
        // Close — every dockable except the primary game document.
        ICommand? close = dockable is GameTextDocument
            ? null
            : ReactiveCommand.Create(() => SetToolVisibility(id, false));

        // Clear — windows backed by a clearable line buffer.
        ICommand? clear = dockable switch
        {
            StreamTool st       => ReactiveCommand.Create(() => st.Buffer.Lines.Clear()),
            GameTextDocument gd => ReactiveCommand.Create(() => gd.ViewModel.Lines.Clear()),
            BackpackTool bp     => ReactiveCommand.Create(() => bp.ViewModel.Items.Clear()),
            RawXmlTool rx       => ReactiveCommand.Create(() => rx.ViewModel.Lines.Clear()),
            PluginWindowTool pw => ReactiveCommand.Create(() => pw.ViewModel.Lines.Clear()),
            _                   => null
        };

        // Float / Re-dock — every tool except the primary game document (which,
        // like Close, can't be detached). One toggle; the verb reflects live
        // float state, re-read on menu-open via WindowMenuBehavior.
        (Action? toggleFloat, Func<bool>? floatProbe) = dockable is GameTextDocument
            ? (null, null)
            : ((Action?)(() => ToggleFloat(id)), (Func<bool>?)(() => IsToolFloating(id)));

        // #181: Hide / Show Title Bar — same set as Float (any detachable tool); the
        // menu item shows only while the window is actually floating (WindowMenuModel
        // gates it on live float state).
        (Action? toggleTitleBar, Func<bool>? titleBarHidden) = dockable is GameTextDocument
            ? (null, null)
            : ((Action?)(() => ToggleFloatTitleBar(id)), (Func<bool>?)(() => IsFloatTitleBarHidden(id)));

        // Copy All — windows with a copyable line buffer. Game window reuses its
        // existing clipboard command (also on Ctrl+Shift+C); streams + raw-XML
        // copy their buffer text.
        ICommand? copyAll = dockable switch
        {
            GameTextDocument gd => gd.ViewModel.CopyAllCommand,
            StreamTool st       => ReactiveCommand.CreateFromTask(
                () => WindowClipboard.CopyLinesAsync(st.Buffer.Lines.Select(l => l.Text))),
            RawXmlTool rx       => ReactiveCommand.CreateFromTask(
                () => WindowClipboard.CopyLinesAsync(rx.ViewModel.Lines.Select(l => l.Text))),
            PluginWindowTool pw => ReactiveCommand.CreateFromTask(
                () => WindowClipboard.CopyLinesAsync(pw.ViewModel.Lines.Select(l => l.Text))),
            BackpackTool bp     => ReactiveCommand.CreateFromTask(
                () => WindowClipboard.CopyLinesAsync(bp.ViewModel.Items.Select(l => l.Text))),
            // Field/content panels (#120 follow-up): not line buffers, but
            // their text is just as copy/export-worthy.
            RoomTool rm         => ReactiveCommand.CreateFromTask(
                () => WindowClipboard.CopyLinesAsync(RoomLines(rm))),
            ExperienceTool ex   => ReactiveCommand.CreateFromTask(
                () => WindowClipboard.CopyLinesAsync(ex.ViewModel.Lines.Select(l => l.Text))),
            ActiveSpellsTool sp => ReactiveCommand.CreateFromTask(
                () => WindowClipboard.CopyLinesAsync(ContentLines(sp.ViewModel.Content))),
            TimeTrackerTool tt  => ReactiveCommand.CreateFromTask(
                () => WindowClipboard.CopyLinesAsync(ContentLines(tt.ViewModel.Content))),
            _                   => null
        };

        // Save As… (#120) — same windows that can Copy All, plus the
        // inventory list: export the buffer as plain text via the OS picker.
        ICommand? saveAs = dockable switch
        {
            GameTextDocument gd => ReactiveCommand.CreateFromTask(
                () => WindowSaveAs.SaveLinesAsync(gd.Title, gd.ViewModel.Lines.Select(l => l.Text))),
            StreamTool st       => ReactiveCommand.CreateFromTask(
                () => WindowSaveAs.SaveLinesAsync(st.Title, st.Buffer.Lines.Select(l => l.Text))),
            BackpackTool bp     => ReactiveCommand.CreateFromTask(
                () => WindowSaveAs.SaveLinesAsync(bp.Title, bp.ViewModel.Items.Select(l => l.Text))),
            RawXmlTool rx       => ReactiveCommand.CreateFromTask(
                () => WindowSaveAs.SaveLinesAsync(rx.Title, rx.ViewModel.Lines.Select(l => l.Text))),
            PluginWindowTool pw => ReactiveCommand.CreateFromTask(
                () => WindowSaveAs.SaveLinesAsync(pw.Title, pw.ViewModel.Lines.Select(l => l.Text))),
            RoomTool rm         => ReactiveCommand.CreateFromTask(
                () => WindowSaveAs.SaveLinesAsync(rm.Title, RoomLines(rm))),
            ExperienceTool ex   => ReactiveCommand.CreateFromTask(
                () => WindowSaveAs.SaveLinesAsync(ex.Title, ex.ViewModel.Lines.Select(l => l.Text))),
            ActiveSpellsTool sp => ReactiveCommand.CreateFromTask(
                () => WindowSaveAs.SaveLinesAsync(sp.Title, ContentLines(sp.ViewModel.Content))),
            TimeTrackerTool tt  => ReactiveCommand.CreateFromTask(
                () => WindowSaveAs.SaveLinesAsync(tt.Title, ContentLines(tt.ViewModel.Content))),
            _                   => null
        };

        // Find… (#120) — any window hosting an in-window find bar. Open() rather
        // than IsOpen so the menu item lands on the same UI the Find gesture does:
        // the renderer's own search panel where it has one, the bar otherwise.
        ICommand? find = dockable is IFindHost findHost
            ? ReactiveCommand.Create(() => { findHost.Find.Open(); })
            : null;

        // Word Wrap (#120) — WindowSettings-backed per-window toggle for the
        // TextLine feeds. Plugin windows stay always-wrap (menu-script text
        // depends on it); Raw XML stays always-NoWrap (protocol dump).
        // Experience joined the list so a narrow panel folds its rows instead
        // of hiding them behind an h-scrollbar (Genie 4 EXPTracker look).
        var  wrapInit   = true;
        Action<bool>? wrapToggle = null;
        if (dockable is GameTextDocument or StreamTool or BackpackTool or ExperienceTool)
        {
            var wrapSettings = _vm.WindowSettings.Get(id);
            wrapInit   = wrapSettings.WordWrap;
            wrapToggle = on =>
            {
                wrapSettings.WordWrap = on;
                wrapSettings.NotifyChanged();   // tool re-resolves ToolTextWrapping live
                _vm.SaveWindowSettings();
            };
        }

        // Show Config Bar — panels with a settings strip across the top: the
        // Experience window's Density / Track gain / G4 layout row, and the
        // Objects window's header + Creatures checkbox. The toggle drives the
        // view-model, which persists experienceconfigbar / objectsconfigbar.
        bool          configBarInit   = true;
        Action<bool>? configBarToggle = null;
        switch (dockable)
        {
            case ExperienceTool expTool:
                configBarInit   = expTool.ViewModel.ShowConfigBar;
                configBarToggle = on => expTool.ViewModel.ShowConfigBar = on;
                break;
            case ObjectsTool objTool:
                configBarInit   = objTool.ViewModel.ShowConfigBar;
                configBarToggle = on => objTool.ViewModel.ShowConfigBar = on;
                break;
        }

        // Flash on Activity — every window wired for the unread-tab flash
        // (ActivityTool derivatives; TimeTracker / Analytics / the game
        // document aren't, so their menus hide the item). Uses the tool's OWN
        // ActivitySettings instance — the same one the flash gate reads — so
        // the toggle applies live; ActivityTool also clears an in-progress
        // flash when the setting turns off.
        bool          flashInit   = true;
        Action<bool>? flashToggle = null;
        if (dockable is ActivityTool { ActivitySettings: { } flashSettings })
        {
            flashInit   = flashSettings.FlashOnActivity;
            flashToggle = on =>
            {
                flashSettings.FlashOnActivity = on;
                flashSettings.NotifyChanged();
                _vm.SaveWindowSettings();
            };
        }

        // Public #299: Hide Title Bar while docked alone in a frame — every
        // dockable, the Game window included. Persisted per window; the header
        // itself is collapsed by DockedTitleBar, which watches the menu model.
        var           titleSettings    = _vm.WindowSettings.Get(id);
        bool          dockedTitleInit  = titleSettings.HideTitleBarWhenAlone;
        Action<bool>  dockedTitleToggle = on =>
        {
            titleSettings.HideTitleBarWhenAlone = on;
            titleSettings.NotifyChanged();
            _vm.SaveWindowSettings();
        };
        Func<bool>    aloneProbe = () => IsAloneInFrame(dockable);

        // Time Stamp + Name List Only + Pause Scrolling only make sense for the
        // per-line text feeds; everything else gets Copy All / Save As (where
        // it has a buffer) + Find + Clear + Float + Close.
        if (dockable is not (StreamTool or GameTextDocument))
        {
            var toolMenu = new WindowMenuModel(
                clear:             clear,
                close:             close,
                copyAll:           copyAll,
                saveAs:            saveAs,
                find:              find,
                wordWrapOn:        wrapInit,
                onWordWrapToggled: wrapToggle,
                onToggleFloat:     toggleFloat,
                floatStateProbe:   floatProbe,
                onToggleTitleBar:  toggleTitleBar,
                titleBarHiddenProbe: titleBarHidden,
                configBarOn:        configBarInit,
                onConfigBarToggled: configBarToggle,
                flashOn:            flashInit,
                onFlashToggled:     flashToggle,
                dockedTitleBarHidden:    dockedTitleInit,
                onDockedTitleBarToggled: dockedTitleToggle,
                aloneInFrameProbe:       aloneProbe);

            // Keep the checkmark honest when the visibility changes outside the
            // menu — the value seeded from settings.cfg on connect (Attach), or
            // a typed #config experienceconfigbar / objectsconfigbar.
            if (dockable is ExperienceTool exSync)
                exSync.ViewModel.WhenAnyValue(v => v.ShowConfigBar)
                    .Subscribe(v => toolMenu.SyncConfigBar(v));

            if (dockable is ObjectsTool objSync)
                objSync.ViewModel.WhenAnyValue(v => v.ShowConfigBar)
                    .Subscribe(v => toolMenu.SyncConfigBar(v));

            // Same for Flash on Activity edited from the Layout tab.
            if (dockable is ActivityTool { ActivitySettings: { } fsSync })
                fsSync.Changed += () => toolMenu.SyncFlash(fsSync.FlashOnActivity);

            titleSettings.Changed += () => toolMenu.SyncDockedTitleBar(titleSettings.HideTitleBarWhenAlone);

            return toolMenu;
        }

        var settings = _vm.WindowSettings.Get(id);

        // Sync the buffer to a persisted "Name List Only=true" so it filters from
        // the first line, not only after the menu is first opened.
        ApplyNameListOnly(dockable, settings.NameListOnly);

        // "Show in Main Window" (EchoToMain) — stream windows only; the main
        // game window echoing into itself is meaningless, so GameTextDocument
        // gets no toggle (ShowEchoToMain stays false → the item hides). On by
        // default: every stream mirrors into Main until the user opts out here.
        bool          echoInit   = false;
        Action<bool>? echoToggle = null;
        if (dockable is StreamTool)
        {
            echoInit   = settings.EchoToMain;
            echoToggle = on =>
            {
                settings.EchoToMain = on;
                settings.NotifyChanged();   // StreamTabsViewModel reads this live
                _vm.SaveWindowSettings();
            };
        }

        // Pause Scrolling — toggles the dockable's reactive IsScrollPaused, which
        // the ScrollViewer binds via AutoScrollBehavior.Paused. Transient.
        (bool pausedInit, Action<bool>? pauseToggle) = dockable switch
        {
            GameTextDocument gd => (gd.IsScrollPaused, (Action<bool>?)(on => gd.IsScrollPaused = on)),
            StreamTool st       => (st.IsScrollPaused, (Action<bool>?)(on => st.IsScrollPaused = on)),
            _                   => (false, null)
        };

        var menu = new WindowMenuModel(
            clear:                 clear,
            close:                 close,
            copyAll:               copyAll,
            timestampOn:           settings.Timestamp,
            onTimestampToggled:    on =>
            {
                settings.Timestamp = on;
                settings.NotifyChanged();   // repaint future lines with/without stamp
                _vm.SaveWindowSettings();
            },
            nameListOnlyOn:        settings.NameListOnly,
            onNameListOnlyToggled: on =>
            {
                settings.NameListOnly = on;
                ApplyNameListOnly(dockable, on);
                _vm.SaveWindowSettings();
            },
            scrollPausedOn:        pausedInit,
            onScrollPauseToggled:  pauseToggle,
            onToggleFloat:         toggleFloat,
            floatStateProbe:       floatProbe,
            saveAs:                saveAs,
            find:                  find,
            wordWrapOn:            wrapInit,
            onWordWrapToggled:     wrapToggle,
            echoToMainOn:          echoInit,
            onEchoToMainToggled:   echoToggle,
            onToggleTitleBar:      toggleTitleBar,
            titleBarHiddenProbe:   titleBarHidden,
            flashOn:               flashInit,
            onFlashToggled:        flashToggle,
            dockedTitleBarHidden:    dockedTitleInit,
            onDockedTitleBarToggled: dockedTitleToggle,
            aloneInFrameProbe:       aloneProbe);

        // Keep the checkmarks in sync if the same settings are edited elsewhere
        // (e.g. the Configuration → Layout tab's Time Stamp checkbox).
        settings.Changed += () =>
        {
            menu.SyncTimestamp(settings.Timestamp);
            menu.SyncNameListOnly(settings.NameListOnly);
            menu.SyncWordWrap(settings.WordWrap);
            menu.SyncEchoToMain(settings.EchoToMain);
            menu.SyncFlash(settings.FlashOnActivity);
            menu.SyncDockedTitleBar(settings.HideTitleBarWhenAlone);
        };

        return menu;
    }

    /// <summary>Flatten the Room panel's fields (title, description, exits,
    /// players, objects) to text lines for Copy All / Save As — the panel is
    /// field-based, not a line buffer, so it needs its own flattening. Empty
    /// fields are skipped, mirroring their collapsed rows in the panel.</summary>
    private static IEnumerable<string> RoomLines(RoomTool room)
    {
        var vm = room.ViewModel;
        return new[] { vm.Title, vm.Description, vm.Exits, vm.Players, vm.Objects }
            .Where(f => !string.IsNullOrWhiteSpace(f));
    }

    /// <summary>Split a single-string panel body (Experience, Active Spells,
    /// Time Tracker) into lines for Copy All / Save As.</summary>
    private static IEnumerable<string> ContentLines(string content)
        => string.IsNullOrEmpty(content)
            ? Array.Empty<string>()
            : content.Replace("\r\n", "\n").Split('\n');

    /// <summary>Push the Name List Only flag onto the window's line buffer so its
    /// Add path starts (or stops) filtering.</summary>
    private static void ApplyNameListOnly(IDockable dockable, bool on)
    {
        switch (dockable)
        {
            case StreamTool st:       st.Buffer.NameListOnly      = on; break;
            case GameTextDocument gd: gd.ViewModel.NameListOnly   = on; break;
        }
    }

    // ── Window-management API ──────────────────────────────────────────────

    /// <summary>
    /// True if any dockable with this id exists anywhere in the live layout
    /// tree (including floating windows). Id-based lookup so we're not tripped
    /// up by Dock.Avalonia replacing instances during layout init.
    /// </summary>
    public bool IsToolVisible(string id)
    {
        if (_root is null) return false;
        // A side tab pinned to an edge is open too, though it sits outside
        // the tree (#578): the Window menu shows it ticked.
        return FindByIdInTree(_root, id) is not null || IsToolPinned(id);
    }

    /// <summary>
    /// Show or hide a registered dockable. Showing re-adds it to its original
    /// parent dock and activates the tab. Hiding closes whatever instance is
    /// currently in the tree (in case Dock.Avalonia replaced our stored ref).
    /// </summary>
    public void SetToolVisibility(string id, bool visible)
    {
        if (!_tools.TryGetValue(id, out var entry)) return;
        var (dockable, parentId) = entry;

        // A side tab pinned to an edge (#578). Showing it is a no-op: it is
        // already open, and a plugin re-showing its window on every render
        // must not slide it out each time. Hiding it unpins it into a group on
        // its edge first, then closes it from there like any docked panel, so
        // the Window menu brings it back on that edge — never a second copy
        // docked while the side tab still holds the first.
        if (FindPinned(id) is { } pinned)
        {
            if (visible) return;
            PinDockable(pinned);   // toggles: unpin
            if (_root is null || FindByIdInTree(_root, id) is null) return;
        }

        var current = _root is null ? null : FindByIdInTree(_root, id);
        var currentlyVisible = current is not null;
        if (currentlyVisible == visible)
        {
            // "Show" on a tool that's already visible but floating in a
            // MINIMIZED host window must restore that window — floats have no
            // taskbar button or Alt-Tab entry (#170), so the Window menu is
            // the only way back after the chrome's minimize button.
            if (visible && FindWindowHosting(id)?.Host is Avalonia.Controls.Window host
                && host.WindowState == Avalonia.Controls.WindowState.Minimized)
            {
                host.WindowState = Avalonia.Controls.WindowState.Normal;
                host.Activate();
            }
            return;
        }

        if (visible)
        {
            if (_root is null) return;

            // Windowed mode has exactly one place a panel can go: the MDI host
            // (public #364). The Stage-0 memory below describes the TABBED tree
            // — CapturePosition doesn't overwrite it in windowed mode — and
            // following it here could rebuild a tabbed ToolDock beside the MDI
            // area (root-layout exists in both trees).
            if (_mdiDock is not null && FindByIdInTree(_root, _mdiDock.Id) is IDock mdiHost)
            {
                InitDockable(dockable, mdiHost);
                AddDockable(mdiHost, dockable);
                Reveal(dockable);
                return;
            }

            // Stage 0: last-known-location. If the user dragged this panel
            // somewhere custom and then closed it, restore it to exactly
            // that spot — better UX than always going back to the default
            // home. _lastKnownPositions is populated continuously (initial
            // layout build, every DockableAdded, and just before close).
            if (_lastKnownPositions.TryGetValue(id, out var lastPos))
            {
                // Stage 0a: parent dock still in the tree — simplest restore.
                if (FindByIdInTree(_root, lastPos.ParentId) is IDock lastParent)
                {
                    InitDockable(dockable, lastParent);
                    var count = lastParent.VisibleDockables?.Count ?? 0;
                    if (lastPos.Index >= 0 && lastPos.Index <= count)
                        InsertDockable(lastParent, dockable, lastPos.Index);
                    else
                        AddDockable(lastParent, dockable);
                    Reveal(dockable);
                    return;
                }

                // Stage 0b: parent got pruned (the single-child ToolDock
                // collapsed when its last tool was closed), but the
                // grandparent is still around — rebuild the parent in its
                // recorded position. This is what the user's "previously
                // closed location" requirement needs: when Mapper was alone
                // in mapper-dock and got closed, mapper-dock vanished;
                // recreating it inside center-col with the captured
                // alignment + proportion brings Mapper back to its real
                // home.
                if (!string.IsNullOrEmpty(lastPos.GrandparentId)
                    && lastPos.ParentAlignment.HasValue
                    && FindByIdInTree(_root, lastPos.GrandparentId) is IDock grand)
                {
                    var rebuiltParent = new ToolDock
                    {
                        Id               = lastPos.ParentId,
                        Alignment        = lastPos.ParentAlignment.Value,
                        Proportion       = lastPos.ParentProportion,
                        VisibleDockables = CreateList<IDockable>(),
                    };
                    InitDockable(rebuiltParent, grand);
                    var grandCount = grand.VisibleDockables?.Count ?? 0;
                    if (lastPos.IndexInGrandparent >= 0 && lastPos.IndexInGrandparent <= grandCount)
                        InsertDockable(grand, rebuiltParent, lastPos.IndexInGrandparent);
                    else
                        AddDockable(grand, rebuiltParent);

                    InitDockable(dockable, rebuiltParent);
                    AddDockable(rebuiltParent, dockable);
                    Reveal(dockable);
                    return;
                }

                // Stage 0c/0d: grandparent ALSO got dissolved (the classic
                // Dock.Avalonia "single-non-splitter-child → unwrap" trap).
                // Look for an anchor sibling — a dock that used to share
                // the grandparent with our parent. The anchor survived the
                // unwrap; we use it as a coordinate to find where the
                // grandparent USED to be in the tree, then either:
                //   • 0d (wrap-restore): if the anchor's current parent
                //     has a DIFFERENT orientation than the dissolved
                //     grandparent (e.g. the dissolved center-col was
                //     Vertical, but the anchor now lives in the
                //     Horizontal root-layout), rebuild the missing
                //     grandparent ProportionalDock and move the anchor
                //     into it together with the new ToolDock. Result:
                //     original "Game on top, Mapper below" stacking is
                //     restored.
                //   • 0c (sibling-splice): if orientations match (or we
                //     have no orientation info), just splice the rebuilt
                //     ToolDock as a sibling of the anchor.
                if (!string.IsNullOrEmpty(lastPos.AnchorSiblingId)
                    && lastPos.ParentAlignment.HasValue
                    && FindByIdInTree(_root, lastPos.AnchorSiblingId) is IDockable anchor
                    && FindParentInTree(_root, anchor) is IDock anchorParent)
                {
                    var rebuiltParent = new ToolDock
                    {
                        Id               = lastPos.ParentId,
                        Alignment        = lastPos.ParentAlignment.Value,
                        Proportion       = lastPos.ParentProportion,
                        VisibleDockables = CreateList<IDockable>(),
                    };
                    InitDockable(rebuiltParent, anchorParent);

                    var anchorIdx = anchorParent.VisibleDockables?.IndexOf(anchor) ?? -1;

                    // Stage 0d: orientation-aware wrap-restore. If the
                    // anchor's current parent is a ProportionalDock with a
                    // different orientation than our captured grandparent
                    // (e.g. anchor moved Vertical→Horizontal during the
                    // unwrap), we wrap the anchor in a fresh
                    // ProportionalDock of the original orientation so the
                    // restored stacking matches what the user had.
                    if (lastPos.GrandparentOrientation.HasValue
                        && anchorParent is ProportionalDock anchorProp
                        && anchorProp.Orientation != lastPos.GrandparentOrientation.Value
                        && anchorIdx >= 0
                        && anchorProp.VisibleDockables is { } anchorSiblings)
                    {
                        // Build a new ProportionalDock that will host both
                        // the anchor and the rebuilt mapper-dock. Inherit
                        // the captured grandparent's id so future captures
                        // see consistent ids.
                        var rebuiltGrand = new ProportionalDock
                        {
                            Id               = lastPos.GrandparentId ?? string.Empty,
                            Orientation      = lastPos.GrandparentOrientation.Value,
                            IsCollapsable    = false,
                            VisibleDockables = CreateList<IDockable>(),
                        };

                        // Move the anchor out of its current parent — manual
                        // collection edit since Dock.Avalonia's FactoryBase
                        // doesn't expose a cross-parent move primitive at
                        // this version. Removing also drops any adjacent
                        // ProportionalDockSplitter (the one separating the
                        // anchor from its old neighbour) — without that
                        // cleanup the new wrapper inherits a phantom
                        // splitter.
                        anchorSiblings.RemoveAt(anchorIdx);
                        if (anchorIdx < anchorSiblings.Count
                            && anchorSiblings[anchorIdx] is ProportionalDockSplitter trailingSplitter)
                            anchorSiblings.RemoveAt(anchorIdx);
                        else if (anchorIdx > 0
                            && anchorSiblings[anchorIdx - 1] is ProportionalDockSplitter leadingSplitter)
                            anchorSiblings.RemoveAt(anchorIdx - 1);

                        // Splice the new wrapper at the anchor's old
                        // position in the great-grandparent. Compute the
                        // insertion index AFTER the splitter cleanup above.
                        var insertIdx = Math.Min(anchorIdx, anchorSiblings.Count);

                        // Populate the wrapper: anchor → splitter →
                        // rebuilt mapper-dock. This restores the original
                        // stacking (Game on top, Mapper below in the
                        // Vertical case).
                        InitDockable(anchor,        rebuiltGrand);
                        AddDockable (rebuiltGrand,  anchor);
                        AddDockable (rebuiltGrand,  new ProportionalDockSplitter());
                        InitDockable(rebuiltParent, rebuiltGrand);
                        AddDockable (rebuiltGrand,  rebuiltParent);

                        // Add the tool itself to the new ToolDock.
                        InitDockable(dockable,      rebuiltParent);
                        AddDockable (rebuiltParent, dockable);
                        Reveal(dockable);

                        // Finally drop the wrapper back into the great-
                        // grandparent at the anchor's old slot.
                        InitDockable(rebuiltGrand, anchorParent);
                        if (insertIdx < anchorSiblings.Count)
                            anchorSiblings.Insert(insertIdx, rebuiltGrand);
                        else
                            anchorSiblings.Add(rebuiltGrand);

                        return;
                    }

                    // Stage 0c (fallback): orientations match (or no
                    // orientation info) — simple sibling splice. The panel
                    // comes back next to the anchor on the same axis as
                    // the survivor; the user can drag it elsewhere if
                    // they want.
                    if (anchorIdx >= 0 && anchorParent is ProportionalDock)
                    {
                        InsertDockable(anchorParent, new ProportionalDockSplitter(), anchorIdx + 1);
                        InsertDockable(anchorParent, rebuiltParent, anchorIdx + 2);
                    }
                    else if (anchorIdx >= 0)
                    {
                        InsertDockable(anchorParent, rebuiltParent, anchorIdx + 1);
                    }
                    else
                    {
                        AddDockable(anchorParent, rebuiltParent);
                    }

                    InitDockable(dockable, rebuiltParent);
                    AddDockable(rebuiltParent, dockable);
                    Reveal(dockable);
                    return;
                }
            }

            // Resolve the parent dock live by id — the stored reference would
            // be stale after a BuildLayout rebuild.
            if (FindByIdInTree(_root, parentId) is IDock parent)
            {
                // Re-establish parent / owner wiring before adding. Without
                // this, a dockable that was X-closed re-enters
                // VisibleDockables but the ContentControl never re-binds
                // to it — the tab shows in the strip but the panel beneath
                // stays blank, OR the visual doesn't appear at all. This
                // is the difference between "menu checkbox flipped on" and
                // "user actually sees their panel back."
                InitDockable(dockable, parent);
                AddDockable(parent, dockable);
                Reveal(dockable);
            }
            // The parent ToolDock was pruned when its last child was closed
            // (the tab-X bug). Rebuild it in its home position so the tool
            // returns to the dock it lived in before, instead of silently
            // failing to re-open.
            else if (TryRestoreHomeDock(parentId, dockable))
            {
                // home rebuild succeeded — nothing more to do.
            }
            // Neither the home nor its grandparent survives — normal for any
            // layout the user rearranged, since drag-created containers carry
            // synthetic "auto-" ids. Go where the panels that share this home
            // went (the Backpack and its neighbours for a plugin window), not
            // into whatever group happens to come first in the tree: that was
            // public #305, a plugin's "Spider" window opening as a tab of the
            // stream group holding Atmospherics.
            else if (FindDockHostingHomeSibling(id, parentId) is IDock siblingParent)
            {
                InitDockable(dockable, siblingParent);
                AddDockable(siblingParent, dockable);
                Reveal(dockable);
            }
            // A plugin / script / server-dialog window has no natural place
            // among the built-in groups, so a stray tab inside one of them
            // reads as "my window's text went to Atmospherics". Float it where
            // the user can see it's its own window, and let them dock it.
            else if (IsPluginWindowId(id) || IsServerDialogId(id))
            {
                InitDockable(dockable, _root);
                FloatDockable(dockable);
            }
            // Both the original parent and the home-rebuild failed. This
            // typically happens when a saved layout was loaded that doesn't
            // include the original grandparent (e.g. "center-col" was renamed
            // or the snapshot pre-dates the _dockHomes registration code).
            // Rather than silently leaving the menu checkbox flipped on with
            // nothing on screen, fall back through:
            //   1. Any other ToolDock anywhere in the live tree (so the
            //      panel comes back in a reasonable location).
            //   2. As a last resort, float it in its own OS window so the
            //      user at least sees their panel — they can drag it back
            //      to redock wherever they want.
            else if (FindFirstToolDockInTree(_root) is IDock fallbackParent)
            {
                InitDockable(dockable, fallbackParent);
                AddDockable(fallbackParent, dockable);
                Reveal(dockable);
            }
            else
            {
                InitDockable(dockable, _root);
                FloatDockable(dockable);
            }
        }
        else
        {
            // Capture last-known location before closing so a future re-open
            // can put the panel back exactly where it was — including any
            // drag-redocked custom position. The matching capture for X-button
            // close happens via the DockableAdded hook (the panel's position
            // was recorded the last time it entered the tree).
            //
            // A float's geometry has nowhere else to live — CapturePosition
            // refuses floats by design (#35) — so grab it first. No-op when the
            // tool is docked.
            CaptureFloatBounds(id);
            CapturePosition(current);

            // Close the instance actually in the tree, not our stored reference
            // (which Dock.Avalonia may have replaced during init).
            CloseDockable(current!);
        }
    }

    /// <summary>
    /// The group currently holding another panel registered to the same home
    /// dock as <paramref name="id"/>, wherever the user moved it — or null
    /// when none of them is open. Only tab-hosting docks qualify.
    /// </summary>
    private IDock? FindDockHostingHomeSibling(string id, string parentId)
    {
        if (_root is null) return null;
        foreach (var (otherId, entry) in _tools)
        {
            if (string.Equals(otherId, id, StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.Equals(entry.ParentId, parentId, StringComparison.OrdinalIgnoreCase)) continue;
            if (FindByIdInTree(_root, otherId) is { } sibling
                && FindParentInTree(_root, sibling) is IDock dock and (IToolDock or IDocumentDock))
                return dock;
        }
        return null;
    }

    /// <summary>Home dock for a newly created on-demand window (plugin, script
    /// or server dialog): the MDI container while windowed mode is live —
    /// there are no column docks then — else the right column.</summary>
    private string OnDemandWindowParentId() =>
        _mdiDock is not null && _root is not null && FindByIdInTree(_root, _mdiDock.Id) is not null
            ? _mdiDock.Id
            : PluginWindowParentId;

    /// <summary>Share handed back to an ancestor found squeezed to nothing.
    /// Matches the default layout's left column (0.22), rounded.</summary>
    private const double RestoredProportion = 0.20;

    /// <summary>Below this an ancestor is treated as squeezed out rather than
    /// merely narrow.</summary>
    private const double MinUsableProportion = 0.02;

    /// <summary>
    /// Activate a just-shown dockable and make sure it can actually be seen
    /// (#331).
    ///
    /// <para>Adding a tool back to its home is not enough when the home's
    /// COLUMN has been squeezed to nothing. Drag every panel out of a column
    /// over a few sessions and Dock renormalizes it to <c>Proportion 0</c>; a
    /// saved layout persists that zero, and the column comes back as a live,
    /// empty, zero-width node. <see cref="TryRestoreHomeDock"/> then happily
    /// rebuilds the pruned ToolDock inside it — the model ends up perfect and
    /// the user sees a one-pixel sliver. That was the whole of #331, and it hit
    /// every panel homed there (Mobs, Players, Objects) at once.</para>
    ///
    /// <para>So after activating, walk the ancestor chain and give a usable
    /// share back to anything measuring at zero. NaN proportions are left
    /// alone: NaN means "auto", which the panel already sizes sensibly.</para>
    /// </summary>
    private void Reveal(IDockable dockable)
    {
        SetActiveDockable(dockable);
        if (_root is null) return;

        var node = (IDockable)dockable;
        while (FindParentInTree(_root, node) is { } parent)
        {
            RestoreSqueezedShare(parent, node);
            if (ReferenceEquals(parent, _root)) break;
            node = parent;
        }
    }

    /// <summary>Give <paramref name="child"/> a usable proportion back if it has
    /// been squeezed to zero, scaling its explicit siblings down to make room.
    /// No-op for auto (NaN) or already-visible proportions.</summary>
    private static void RestoreSqueezedShare(IDock parent, IDockable child)
    {
        if (child is not IDock dock) return;
        if (double.IsNaN(dock.Proportion) || dock.Proportion >= MinUsableProportion) return;

        dock.Proportion = RestoredProportion;

        // Siblings with an explicit share have to give the space up, or the
        // column's own container stays over-subscribed and nothing moves.
        // Splitters aren't IDock, so they're skipped for free.
        var siblings = parent.VisibleDockables?
            .OfType<IDock>()
            .Where(s => !ReferenceEquals(s, dock)
                     && !double.IsNaN(s.Proportion)
                     && s.Proportion > 0)
            .ToList();
        if (siblings is not { Count: > 0 }) return;

        var total = siblings.Sum(s => s.Proportion);
        if (total <= 0) return;

        var scale = (1.0 - RestoredProportion) / total;
        foreach (var sibling in siblings) sibling.Proportion *= scale;
    }

    /// <summary>
    /// Recreate a pruned home ToolDock (per <see cref="_dockHomes"/>) inside its
    /// always-present grandparent, drop <paramref name="dockable"/> into it, and
    /// activate it. Returns false if there's no recorded home or the grandparent
    /// can't be found. Splitters are inserted only where one isn't already
    /// adjacent, so re-opening doesn't accumulate duplicate separators.
    /// </summary>
    private bool TryRestoreHomeDock(string parentId, IDockable dockable)
    {
        if (_root is null) return false;
        if (!_dockHomes.TryGetValue(parentId, out var home)) return false;
        if (FindByIdInTree(_root, home.GrandparentId) is not IDock grand) return false;

        var dock = new ToolDock
        {
            Id               = parentId,
            Alignment        = home.Alignment,
            Proportion       = home.Proportion,
            VisibleDockables = CreateList<IDockable>(),
        };

        var kids = grand.VisibleDockables;
        var hadChildren = kids is { Count: > 0 };

        if (home.AtFront)
        {
            InsertDockable(grand, dock, 0);
            // grand is now [dock, <old first child>, …]; separate them unless
            // the old first child is already a splitter.
            if (hadChildren && grand.VisibleDockables is { Count: > 1 } k
                && k[1] is not ProportionalDockSplitter)
                InsertDockable(grand, new ProportionalDockSplitter(), 1);
        }
        else
        {
            if (hadChildren && kids![kids.Count - 1] is not ProportionalDockSplitter)
                AddDockable(grand, new ProportionalDockSplitter());
            AddDockable(grand, dock);
        }

        // Same re-init as the live-parent path in SetToolVisibility — without
        // this, the freshly-rebuilt ToolDock holds a phantom dockable whose
        // visual isn't bound to its content.
        InitDockable(dockable, dock);
        AddDockable(dock, dockable);
        Reveal(dockable);
        return true;
    }

    /// <summary>
    /// Detach a tool into its own top-level floating window. Idempotent:
    /// if the tool is missing from the tree it's a no-op; if it's already
    /// in a floating window Dock.Avalonia handles re-floating gracefully
    /// (the tool's CanFloat must be true, which is the default on Tool).
    /// </summary>
    public void FloatTool(string id)
    {
        if (_root is null) return;
        // Windowed mode contains its children (public #364) — the root policy
        // would refuse the float anyway; don't mark it floated-last either.
        if (IsWindowedLayout) return;
        var current = FindByIdInTree(_root, id);
        if (current is null) return;

        // Base Factory.FloatDockable lifts the dockable into a new HostWindow
        // anchored to the root's Windows collection. Dragging that window's
        // title bar back over the main app shows dock indicators so the user
        // can re-dock it wherever they want.
        FloatDockable(current);
        MarkFloatedLast(id);
        ApplyRememberedFloatBounds(id);
    }

    /// <summary>
    /// Snapshot every floating window attached to the root — the tool ids each
    /// hosts plus its screen geometry — for layout persistence. Floats live in
    /// <see cref="IRootDock.Windows"/>, outside the docked tree that
    /// <see cref="CaptureLayout"/> walks, so without this saved layouts dropped
    /// every floated panel.
    /// </summary>
    public List<FloatingWindowSnapshot> CaptureFloatingWindows()
    {
        var list = new List<FloatingWindowSnapshot>();
        if (_root?.Windows is not { } windows) return list;
        foreach (var w in windows)
        {
            if (w.Layout is not { } layout) continue;
            var ids = new List<string>();
            CollectLeafToolIds(layout, ids);
            if (ids.Count == 0) continue;

            // Read geometry from the REALIZED host window, not the IDockWindow
            // model — Dock doesn't reliably sync X/Y/Width/Height back from the
            // OS window (a moved/resized float can leave the model at 0/NaN,
            // which restored as a giant default-sized window). Same convention
            // on both ends: Position is physical pixels, Width/Height DIPs.
            double x = w.X, y = w.Y, width = w.Width, height = w.Height;
            if (w.Host is Avalonia.Controls.Window host)
            {
                x = host.Position.X;
                y = host.Position.Y;
                if (host.Bounds.Width  > 0) width  = host.Bounds.Width;
                if (host.Bounds.Height > 0) height = host.Bounds.Height;
            }

            list.Add(new FloatingWindowSnapshot
            {
                ToolIds = ids,
                X       = x,
                Y       = y,
                Width   = width,
                Height  = height,
            });
        }
        return list;
    }

    /// <summary>Collect the registry ids of leaf tools/documents under a
    /// floating window's layout tree (skips the wrapper docks).</summary>
    private static void CollectLeafToolIds(IDockable node, List<string> ids)
    {
        if (node is IDock dock)
        {
            if (dock.VisibleDockables is { } kids)
                foreach (var k in kids) CollectLeafToolIds(k, ids);
            return;
        }
        if (node is not ProportionalDockSplitter && node.Id is { Length: > 0 } id)
            ids.Add(id);
    }

    /// <summary>
    /// Re-float the tools recorded by <see cref="CaptureFloatingWindows"/> at
    /// their saved geometry. Must run AFTER the rebuilt tree is live on the
    /// DockControl and the owner window is shown (FloatDockable needs both —
    /// same constraint as <see cref="FloatMapperIfPending"/>). A snapshot that
    /// held several tools restores one float per tool, cascaded from the saved
    /// origin — a deliberate simplification over rebuilding multi-tab float
    /// containers. Unknown/stale ids are skipped.
    /// </summary>
    public void RestoreFloatingWindows(IEnumerable<FloatingWindowSnapshot> floats)
    {
        if (_root is null) return;
        foreach (var f in floats)
        {
            int cascade = 0;
            foreach (var id in f.ToolIds)
            {
                if (string.IsNullOrEmpty(id)) continue;
                if (IsToolFloating(id)) { cascade++; continue; }   // already floating

                if (FindByIdInTree(_root, id) is { } docked)
                    FloatDockable(docked);                          // float the docked instance
                else
                    ShowToolFloating(id);                           // open-closed-tool-floated path

                if (FindWindowHosting(id) is { } w)
                {
                    // Apply only sane, finite geometry — a snapshot captured
                    // from a degenerate model must not blow the float up to a
                    // giant default or park it off-screen. Position and size
                    // are validated independently.
                    bool sizeOk = double.IsFinite(f.Width)  && f.Width  >= MinFloatWidth
                               && double.IsFinite(f.Height) && f.Height >= MinFloatHeight;
                    bool posOk  = double.IsFinite(f.X) && double.IsFinite(f.Y);

                    if (sizeOk) { w.Width = f.Width; w.Height = f.Height; }
                    if (posOk)  { w.X = f.X + cascade * 28; w.Y = f.Y + cascade * 28; }

                    // The HostWindow is already presented; push the geometry
                    // through to the realized OS window as well, then clamp it
                    // onto a visible screen (the Opened-time clamp already ran
                    // with the pre-geometry defaults).
                    if (w.Host is Avalonia.Controls.Window host)
                    {
                        if (sizeOk) { host.Width = f.Width; host.Height = f.Height; }
                        if (posOk)
                            host.Position = new Avalonia.PixelPoint(
                                (int)(f.X + cascade * 28), (int)(f.Y + cascade * 28));
                        if (host is GenieHostWindow g) g.ClampToVisibleScreen();
                    }
                }
                cascade++;
            }
        }
    }

    /// <summary>
    /// Remember where a floating tool's window currently sits so a later reopen
    /// can put it back there (public #359). No-op when the tool isn't floating,
    /// so callers can fire it unconditionally on any close path.
    ///
    /// <para>Geometry comes off the REALIZED window for the same reason
    /// <see cref="CaptureFloatingWindows"/> reads it there: Dock doesn't
    /// reliably sync X/Y/Width/Height back into the IDockWindow model, so a
    /// moved float can leave the model at 0/NaN. A maximized/minimized float is
    /// skipped — its bounds describe the screen, not the user's chosen size, and
    /// the previously cached normal-state geometry is the better answer.</para>
    /// </summary>
    private void CaptureFloatBounds(string id)
    {
        if (FindWindowHosting(id) is not { } w) return;

        double x = w.X, y = w.Y, width = w.Width, height = w.Height;
        if (w.Host is Avalonia.Controls.Window host)
        {
            if (host.WindowState != Avalonia.Controls.WindowState.Normal) return;
            x = host.Position.X;
            y = host.Position.Y;
            if (host.Bounds.Width  > 0) width  = host.Bounds.Width;
            if (host.Bounds.Height > 0) height = host.Bounds.Height;
        }

        if (!double.IsFinite(x) || !double.IsFinite(y)) return;
        if (!double.IsFinite(width)  || width  < MinFloatWidth)  return;
        if (!double.IsFinite(height) || height < MinFloatHeight) return;

        _lastFloatBounds[id] = new FloatBounds(x, y, width, height);
        _floatedLast.Add(id);
        FloatMemoryChanged?.Invoke();
    }

    /// <summary>The title of a floating window: the windows it holds, and whose
    /// they are ("Mapper — Name-account"). With nobody to name, "Mapper — Genie 5".</summary>
    internal static string FloatTitle(IReadOnlyList<string> holds, string who)
        => $"{string.Join(", ", holds)} — {(who.Length > 0 ? who : "Genie 5")}";

    private string? FloatTitleFor(GenieHostWindow host)
    {
        if (_root?.Windows is not { } windows) return null;
        foreach (var w in windows)
        {
            if (!ReferenceEquals(w.Host, host) || w.Layout is not { } layout) continue;
            var names = new List<string>();
            CollectLeafTitles(layout, names);
            return names.Count == 0 ? null : FloatTitle(names, _vm.DefaultConnectionIdentity());
        }
        return null;
    }

    private static void CollectLeafTitles(IDockable node, List<string> names)
    {
        if (node is IDock dock)
        {
            if (dock.VisibleDockables is { } kids)
                foreach (var k in kids) CollectLeafTitles(k, names);
            return;
        }
        if (node is not ProportionalDockSplitter && node.Title is { Length: > 0 } title && !names.Contains(title))
            names.Add(title);
    }

    private void RefreshFloatTitles()
    {
        if (_root?.Windows is not { } windows) return;
        foreach (var w in windows)
            if (w.Host is GenieHostWindow g) g.RefreshTitle();
    }

    /// <summary>Keep the floats' titles true: when a window is moved into or out of
    /// one, and when the main title changes (another character, a connect).</summary>
    private void WireFloatTitles()
    {
        void Soon() => Avalonia.Threading.Dispatcher.UIThread.Post(RefreshFloatTitles);
        DockableAdded  += (_, _) => Soon();
        DockableDocked += (_, _) => Soon();
        DockableMoved  += (_, _) => Soon();
        DockableClosed += (_, _) => Soon();
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.WindowTitle)) RefreshFloatTitles();
        };
    }

    /// <summary>
    /// Capture float geometry for every tool a host window holds, called just
    /// before that window closes. This is the X-button path: nobody names an id,
    /// so we discover them from the window's own layout while it's still
    /// attached to the root (see <see cref="GenieHostWindow.BeforeClose"/>).
    /// </summary>
    private void CaptureFloatBoundsForHost(GenieHostWindow host)
    {
        if (_root?.Windows is not { } windows) return;
        foreach (var w in windows)
        {
            if (!ReferenceEquals(w.Host, host) || w.Layout is not { } layout) continue;
            var ids = new List<string>();
            CollectLeafToolIds(layout, ids);
            foreach (var id in ids) CaptureFloatBounds(id);
        }
    }

    /// <summary>
    /// Put a freshly-floated tool back at the geometry it had the last time it
    /// floated this session (public #359). No-op when nothing was recorded — the
    /// float then keeps Dock's default placement, exactly as before.
    /// </summary>
    private void ApplyRememberedFloatBounds(string id)
    {
        if (!_lastFloatBounds.TryGetValue(id, out var b)) return;
        if (FindWindowHosting(id) is not { } w) return;

        w.X = b.X; w.Y = b.Y; w.Width = b.Width; w.Height = b.Height;

        // The HostWindow is already presented, so push through to the realized
        // OS window as well and clamp — same two-step RestoreFloatingWindows
        // uses, and the clamp matters just as much here: the remembered spot may
        // be on a monitor that has since been unplugged.
        if (w.Host is Avalonia.Controls.Window host)
        {
            host.Width    = b.Width;
            host.Height   = b.Height;
            host.Position = new Avalonia.PixelPoint((int)b.X, (int)b.Y);
            if (host is GenieHostWindow g) g.ClampToVisibleScreen();
        }
    }

    /// <summary>
    /// True when a tool should be reopened as a floating window rather than
    /// docked: it was floating the last time it was placed, or it has never been
    /// placed at all (no docked position was ever captured). Callers opt in per
    /// tool — it's for panels whose registered home is too cramped to be a
    /// sensible first impression, like the Script Manager's 22%-wide side column
    /// holding a four-pane view (public #359).
    /// </summary>
    public bool PrefersFloatingReopen(string id)
        => FloatedLast(id) || !_lastKnownPositions.ContainsKey(id);

    /// <summary>
    /// True when the tool's freshest placement was a floating window. This is
    /// the half of <see cref="PrefersFloatingReopen"/> that every panel honors:
    /// a panel the user deliberately dragged out comes back out, at its
    /// remembered geometry. The other half — "never placed at all, so don't
    /// drop it into a cramped registered home" — stays opt-in per tool, because
    /// applying it everywhere would change first-open behavior for panels whose
    /// docked home is exactly right.
    /// </summary>
    public bool FloatedLast(string id) => _floatedLast.Contains(id);

    /// <summary>
    /// Record geometry for every tool currently in a floating window. The
    /// per-window close hooks cover the ordinary cases, but application
    /// shutdown tears windows down in no guaranteed order — so the host calls
    /// this once, while the tree is still whole, before persisting.
    /// </summary>
    public void CaptureAllFloatBounds()
    {
        if (_root?.Windows is not { } windows) return;
        foreach (var w in windows.ToList())
        {
            if (w.Layout is not { } layout) continue;
            var ids = new List<string>();
            CollectLeafToolIds(layout, ids);
            foreach (var id in ids) CaptureFloatBounds(id);
        }
    }

    /// <summary>Add <paramref name="id"/> to the floated-last set and tell the
    /// host something worth persisting moved.</summary>
    private void MarkFloatedLast(string id)
    {
        if (_floatedLast.Add(id)) FloatMemoryChanged?.Invoke();
    }

    /// <summary>
    /// Raised whenever <see cref="_lastFloatBounds"/> or <see cref="_floatedLast"/>
    /// actually changes. The host debounces this into a write of
    /// <c>Config/float-memory.json</c> so float placement survives a restart —
    /// the caches themselves are in-memory and know nothing about disk.
    /// </summary>
    public event Action? FloatMemoryChanged;

    /// <summary>
    /// The float memory in a shape the host can serialize: every tool we have
    /// geometry or a floated-last flag for. Ids with neither are omitted.
    /// </summary>
    public IReadOnlyDictionary<string, FloatMemoryEntry> ExportFloatMemory()
    {
        var map = new Dictionary<string, FloatMemoryEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, b) in _lastFloatBounds)
            map[id] = new FloatMemoryEntry(b.X, b.Y, b.Width, b.Height, _floatedLast.Contains(id));
        foreach (var id in _floatedLast)
            if (!map.ContainsKey(id))
                map[id] = new FloatMemoryEntry(double.NaN, double.NaN, double.NaN, double.NaN, true);
        return map;
    }

    /// <summary>
    /// Seed the float caches from a previous session's persisted memory. Call
    /// this AFTER the layout has been built.
    ///
    /// <para>Geometry is always taken — remembering how big the user made a
    /// window costs nothing even if the panel is currently docked. The
    /// floated-last FLAG, though, is only taken for a tool that isn't in the
    /// docked tree right now: whatever the startup layout just did with a
    /// visible panel is fresher than last session's opinion, and re-marking a
    /// visibly-docked panel as "floated last" would tear it out of the dock on
    /// the next reopen. A saved layout's <see cref="FloatingWindowSnapshot"/>
    /// still wins over all of this, exactly as it does over the live cache.</para>
    /// </summary>
    public void ImportFloatMemory(IReadOnlyDictionary<string, FloatMemoryEntry> memory)
    {
        foreach (var (id, e) in memory)
        {
            if (double.IsFinite(e.X) && double.IsFinite(e.Y) &&
                double.IsFinite(e.Width)  && e.Width  >= MinFloatWidth &&
                double.IsFinite(e.Height) && e.Height >= MinFloatHeight)
                _lastFloatBounds[id] = new FloatBounds(e.X, e.Y, e.Width, e.Height);

            if (e.FloatedLast && (_root is null || FindByIdInTree(_root, id) is null))
                _floatedLast.Add(id);
        }
    }

    /// <summary>The floating <see cref="IDockWindow"/> whose layout currently
    /// hosts the given tool id, or null if the tool isn't floating.</summary>
    private IDockWindow? FindWindowHosting(string id)
    {
        if (_root?.Windows is not { } windows) return null;
        foreach (var w in windows)
            if (w.Layout is { } layout && FindByIdInTree(layout, id) is not null)
                return w;
        return null;
    }

    /// <summary>
    /// Close every floating <see cref="IDockWindow"/> currently attached to the
    /// root. Swapping a freshly-built tree onto the DockControl does NOT tear
    /// down the old root's HostWindows — Dock.Avalonia only owns windows via the
    /// live root's <see cref="IRootDock.Windows"/> collection, so any tool that
    /// was floated (the out-of-box default floats the Mapper) survives the swap
    /// as an orphaned OS window while the rebuilt tree floats its own copy —
    /// the duplicate-Mapper bug on Reset to Default Layout. Callers invoke this
    /// against the CURRENT root immediately before building the replacement.
    /// </summary>
    public void CloseFloatingWindows()
    {
        if (_root?.Windows is not { } windows) return;
        // Exit() removes the window from the collection as it closes, so iterate
        // a snapshot to avoid mutating-while-enumerating.
        foreach (var w in windows.ToList())
            w.Exit();
    }

    // Base titles captured the first time a #comment is applied to a window,
    // so the annotation can be cleared back to the original (#179).
    private readonly Dictionary<string, string> _windowBaseTitles =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Genie 4 <c>#comment &lt;window&gt; &lt;text&gt;</c>: annotate a dock
    /// panel's title bar as "<c>Base (text)</c>", or restore the base title
    /// when <paramref name="comment"/> is blank. The window name matches a tool
    /// id (e.g. "room", "mapper") or a plugin-window name, case-insensitively.
    /// </summary>
    public void SetWindowComment(string window, string comment)
    {
        if (string.IsNullOrWhiteSpace(window) || _root is null) return;

        // Resolve the target dockable: a built-in tool id (e.g. "room"), else a
        // plugin window by name. Match against what's actually in the tree.
        var id = _tools.Keys.FirstOrDefault(k => k.Equals(window, StringComparison.OrdinalIgnoreCase));
        if (id is null && FindByIdInTree(_root, PluginWindowId(window)) is not null)
            id = PluginWindowId(window);
        if (id is null || FindByIdInTree(_root, id) is not { } dockable) return;

        if (!_windowBaseTitles.TryGetValue(id, out var baseTitle))
        {
            baseTitle = dockable.Title ?? window;
            _windowBaseTitles[id] = baseTitle;
        }
        dockable.Title = string.IsNullOrWhiteSpace(comment)
            ? baseTitle
            : $"{baseTitle} ({comment.Trim()})";
    }

    /// <summary>
    /// True if the tool is currently in one of the root's floating
    /// <see cref="IRootDock.Windows"/> (as opposed to docked in the main
    /// layout). Drives the Window menu's "Float" ⇄ "Re-dock" verb and routes
    /// <see cref="ToggleFloat"/>.
    /// </summary>
    public bool IsToolFloating(string id)
    {
        if (_root?.Windows is not { } windows) return false;
        foreach (var w in windows)
            if (w.Layout is { } layout && FindByIdInTree(layout, id) is not null)
                return true;
        return false;
    }

    /// <summary>Window-menu "Float / Re-dock": float a docked tool, or bring a
    /// floating one back to its docked home.</summary>
    public void ToggleFloat(string id)
    {
        if (IsToolFloating(id)) RedockTool(id);
        else                    FloatTool(id);
    }

    /// <summary>Public #299: whether the dockable is the only visible occupant of
    /// its frame (tool dock or document group) — the case where the frame's
    /// header only repeats this window's name and "Hide Title Bar" is offered.
    /// Reads the live model, since tabs are dragged in and out freely.</summary>
    public static bool IsAloneInFrame(IDockable dockable) =>
        dockable.Owner is IDock { VisibleDockables: { Count: 1 } only } && ReferenceEquals(only[0], dockable);

    /// <summary>#181: whether the tool's floating window currently has its title bar
    /// (Dock chrome) collapsed. False when the tool is docked or its host isn't a
    /// <see cref="GenieHostWindow"/>.</summary>
    public bool IsFloatTitleBarHidden(string id) =>
        FindWindowHosting(id)?.Host is GenieHostWindow g && g.IsTitleBarHidden;

    /// <summary>#181: collapse / restore a floating tool's title bar to reclaim the
    /// chrome's vertical space. No-op unless the tool is floating in a
    /// <see cref="GenieHostWindow"/> (a docked panel has no float title bar).</summary>
    public void ToggleFloatTitleBar(string id)
    {
        if (FindWindowHosting(id)?.Host is GenieHostWindow g)
            g.SetTitleBarHidden(!g.IsTitleBarHidden);
    }

    /// <summary>
    /// Bring a floating tool back into the docked layout at its last docked
    /// location. Closes the floating instance (the now-empty HostWindow is
    /// torn down by Dock.Avalonia) and reuses <see cref="SetToolVisibility"/>'s
    /// home-restore path — the same Stage-0 last-known-location logic that
    /// reopening a closed panel uses. <see cref="CapturePosition"/> deliberately
    /// ignores floating positions, so <c>_lastKnownPositions[id]</c> still
    /// points at the spot the tool was docked before it floated.
    /// </summary>
    public void RedockTool(string id)
    {
        if (_root is null) return;
        var current = FindByIdInTree(_root, id);
        if (current is null || !IsToolFloating(id)) return;

        // Remember the float's geometry first — re-docking is not a statement
        // about where the user wants it when they float it again (public #359).
        CaptureFloatBounds(id);

        // Drop the floating instance, then restore to home. After the close the
        // id is gone from the tree, so SetToolVisibility sees it as hidden and
        // runs its restore branch instead of early-returning.
        CloseDockable(current);
        SetToolVisibility(id, true);
    }

    /// <summary>
    /// Show a registered tool as a floating window when it isn't already in the
    /// tree. Unlike <see cref="FloatTool"/> (which floats a tool that's already
    /// docked), this is the "open it floated" path for a closed tool — it inits
    /// the registered dockable against the root and floats it. Idempotent: if
    /// the tool is already visible anywhere (docked or floating) it's a no-op,
    /// which also avoids spawning a duplicate instance.
    /// </summary>
    public void ShowToolFloating(string id)
    {
        if (_root is null) return;
        // Windowed mode: "open it floated" means "open it as a child window".
        // Every reopen-floating preference (a panel floated last, public #359's
        // Script Manager, a server dialog that asks to float) lands here, and a
        // float is refused inside the MDI host (public #364), so without this
        // route the panel would be shown nowhere.
        if (IsWindowedLayout) { SetToolVisibility(id, true); return; }
        if (FindByIdInTree(_root, id) is not null) return;   // already shown
        if (IsToolPinned(id)) return;                        // shown as a side tab (#578)
        if (!_tools.TryGetValue(id, out var entry)) return;

        var dockable = entry.Dockable;
        InitDockable(dockable, _root);
        FloatDockable(dockable);
        MarkFloatedLast(id);
        ApplyRememberedFloatBounds(id);
    }

    /// <summary>
    /// Record the dockable's current parent + index in
    /// <see cref="_lastKnownPositions"/>, along with the grandparent + parent
    /// alignment / proportion so we can rebuild the parent ToolDock if it
    /// gets pruned later. Walks the live tree to discover the parent rather
    /// than reading <c>Dockable.Owner</c> — the latter is only reliably set
    /// when a dockable enters the tree via <c>AddDockable</c>; tools wired
    /// at <c>CreateLayout</c> time (the initial <c>VisibleDockables</c>
    /// list-init path) have <c>Owner == null</c> until later, which would
    /// make CapturePosition silently fail on the initial cache priming.
    /// </summary>
    private void CapturePosition(IDockable? dockable)
    {
        if (dockable?.Id is not { Length: > 0 } id) return;
        if (_root is null) return;

        // Windowed mode: an MDI child's "position" is its window geometry, not
        // a dock slot. Keep the tabbed memory (and the floated-last flags)
        // intact for when the user switches back (public #363).
        if (_mdiDock is not null) return;

        // Don't overwrite the last DOCKED location with a floating one. While a
        // tool sits in a HostWindow, its parent/grandparent are the ephemeral
        // float containers, which vanish when that window closes — caching them
        // sends a later reopen down the home-fallback path instead of the user's
        // custom docked spot (#35). Keep the prior docked position instead.
        if (_root.Windows?.Any(w => w.Layout is { } l && FindByIdInTree(l, id) is not null) ?? false)
        {
            return;
        }

        // Walk the tree to find this dockable's parent + grandparent rather
        // than relying on Dockable.Owner being set.
        if (FindParentInTree(_root, dockable) is not IDock parent) return;

        // Drag-redock creates fresh ToolDock / ProportionalDock containers
        // with empty Id. Earlier this branch returned silently — which left
        // _lastKnownPositions stuck on the LAST recognised parent (the
        // original home), so a "drag Mapper to a new column → close it →
        // reopen via Window menu" cycle restored to the original home
        // instead of the new spot. Stamping a stable synthetic Id keeps
        // both Stage 0a (parent in tree) and Stage 0b (rebuild from
        // grandparent) viable across the drag-close-reopen cycle.
        EnsureStableId(parent);
        var idx = parent.VisibleDockables?.IndexOf(dockable) ?? -1;

        string?      grandparentId          = null;
        Alignment?   parentAlignment        = null;
        double       parentProportion       = 0;
        int          idxInGrandparent       = -1;
        string?      anchorSiblingId        = null;
        Orientation? grandparentOrientation = null;
        if (FindParentInTree(_root, parent) is IDock grand)
        {
            // Same treatment for the grandparent — when a drag creates a new
            // ProportionalDock to host the new column, its Id is also empty.
            // Without this Stage 0b ("rebuild parent inside grandparent")
            // misses on lookup at restore time even though the grandparent is
            // still live in the tree.
            EnsureStableId(grand);
            grandparentId    = grand.Id;
            idxInGrandparent = grand.VisibleDockables?.IndexOf(parent) ?? -1;
            if (parent is IToolDock toolDock)
            {
                parentAlignment  = toolDock.Alignment;
                parentProportion = toolDock.Proportion;
            }
            if (grand is ProportionalDock propGrand)
                grandparentOrientation = propGrand.Orientation;

            // Find an "anchor sibling": a non-splitter dockable in the same
            // grandparent that we can use as a survivor reference if the
            // grandparent itself collapses. Dock.Avalonia unwraps a
            // ProportionalDock when it ends up with only one non-splitter
            // child — so when we're closing the last toolDock in
            // center-col, both center-col AND mapper-dock disappear and
            // the lone surviving sibling (e.g. the DocumentDock for the
            // Game window) gets promoted directly into the great-
            // grandparent (root-layout). Capturing that survivor lets us
            // walk back to a real container at restore time.
            if (grand.VisibleDockables is { } siblings)
            {
                foreach (var sib in siblings)
                {
                    if (ReferenceEquals(sib, parent)) continue;
                    if (sib is ProportionalDockSplitter) continue;
                    if (string.IsNullOrEmpty(sib.Id))    continue;
                    anchorSiblingId = sib.Id;
                    break;
                }
            }
        }

        _lastKnownPositions[id] = new LastKnownLocation(
            parent.Id, idx, grandparentId, parentAlignment, parentProportion,
            idxInGrandparent, anchorSiblingId, grandparentOrientation);

        // We got here past the floating guard above, so this tool is docked and
        // this is now its freshest placement — a docked panel must not be
        // reopened as a float on the strength of a stale float record (#359).
        // The remembered geometry stays cached for the next deliberate float.
        if (_floatedLast.Remove(id)) FloatMemoryChanged?.Invoke();
    }

    /// <summary>
    /// Stamp a synthetic stable Id on a dock that Dock.Avalonia spawned with
    /// an empty Id (drag-redock containers, occasionally a fresh
    /// ProportionalDock wrapper from a split). Keeps the Id we already
    /// assigned in <c>CreateLayout</c> intact — the synthetic prefix
    /// <c>auto-</c> makes it obvious in diagnostics that this container
    /// wasn't part of the canonical layout. The Id survives for the
    /// lifetime of the container instance, which is exactly the lifetime we
    /// need for <see cref="_lastKnownPositions"/> to round-trip a
    /// drag-close-reopen sequence.
    /// </summary>
    private static void EnsureStableId(IDockable dock)
    {
        if (string.IsNullOrEmpty(dock.Id))
            dock.Id = "auto-" + Guid.NewGuid().ToString("N").Substring(0, 12);
    }

    /// <summary>
    /// Walk the dock tree (recursively, including floating windows) and
    /// return the immediate parent IDock of <paramref name="target"/>, or
    /// null if the target isn't in the tree. Used by
    /// <see cref="CapturePosition"/> because <c>Dockable.Owner</c> isn't
    /// reliably set on tools wired via the initial <c>VisibleDockables</c>
    /// list-init path in <c>CreateLayout</c>.
    /// </summary>
    private static IDock? FindParentInTree(IDockable? node, IDockable target)
    {
        if (node is not IDock dock) return null;
        if (dock.VisibleDockables is { } children)
        {
            foreach (var child in children)
            {
                if (ReferenceEquals(child, target)) return dock;
                if (FindParentInTree(child, target) is { } hit) return hit;
            }
        }
        if (node is IRootDock root && root.Windows is { } windows)
        {
            foreach (var w in windows)
                if (w.Layout is { } layout && FindParentInTree(layout, target) is { } hit)
                    return hit;
        }
        return null;
    }

    /// <summary>
    /// Walk the current dock tree and capture the position of every
    /// registered tool into <see cref="_lastKnownPositions"/>. Called at the
    /// end of every layout build (default + snapshot) so the cache starts
    /// out matching whatever Dock.Avalonia just instantiated. Subsequent
    /// drag-redocking refreshes individual entries via the
    /// <c>DockableAdded</c> hook in <see cref="WireLastKnownPositionTracking"/>.
    /// </summary>
    private void CaptureAllPositions()
    {
        if (_root is null) return;
        foreach (var toolId in _tools.Keys.ToArray())
        {
            if (FindByIdInTree(_root, toolId) is { } d)
                CapturePosition(d);
        }
    }

    /// <summary>
    /// Subscribe to <c>FactoryBase.DockableAdded</c> so we refresh the
    /// <see cref="_lastKnownPositions"/> entry whenever a dockable enters
    /// the tree (initial layout build + drag-redock + menu-driven reopen).
    /// Hooked once at factory construction. The hide branch of
    /// <see cref="SetToolVisibility"/> additionally captures position
    /// immediately before <c>CloseDockable</c>; together the two paths give
    /// us a fresh-enough cache to restore even after drag-then-X-close.
    /// </summary>
    private void WireLastKnownPositionTracking()
    {
        // Capture on any event that can move a dockable. A drag-redock does NOT
        // reliably raise DockableAdded (or raises it before the new parent is
        // wired), so the custom location was never cached and a later reopen
        // restored to the stale home (#35). Also listen for DockableDocked /
        // DockableMoved, and DEFER the capture to the next dispatcher cycle so
        // the tree has settled (the parent linkage is live) before we walk it.
        void Recapture(IDockable? d)
        {
            if (d?.Id is not { Length: > 0 }) return;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => CapturePosition(d));
        }
        DockableAdded  += (_, e) => Recapture(e.Dockable);
        DockableDocked += (_, e) => Recapture(e.Dockable);
        DockableMoved  += (_, e) => Recapture(e.Dockable);
    }

    /// <summary>
    /// Walk the dock tree (recursively, including floating windows) and
    /// return the first <see cref="IToolDock"/> encountered, or null if
    /// none exist. Used by <see cref="SetToolVisibility"/> as the
    /// last-resort fallback when a tool's registered parent has been
    /// pruned AND the home-rebuild path also failed (typically a saved
    /// layout that drops the original grandparent ids).
    /// </summary>
    private static IDock? FindFirstToolDockInTree(IDockable? node)
    {
        if (node is null) return null;
        if (node is IToolDock td) return td;
        if (node is IDock dock)
        {
            if (dock.VisibleDockables is { } children)
                foreach (var child in children)
                    if (FindFirstToolDockInTree(child) is { } hit)
                        return hit;
            if (node is IRootDock root && root.Windows is { } windows)
                foreach (var w in windows)
                    if (w.Layout is { } layout && FindFirstToolDockInTree(layout) is { } hit)
                        return hit;
        }
        return null;
    }

    /// <summary>
    /// Walk the dock tree (including floating windows under any RootDock) and
    /// return the first dockable whose Id matches, or null.
    /// </summary>
    private static IDockable? FindByIdInTree(IDockable node, string id)
    {
        if (string.Equals(node.Id, id, StringComparison.OrdinalIgnoreCase))
            return node;

        if (node is IDock dock)
        {
            if (dock.VisibleDockables is { } children)
                foreach (var child in children)
                    if (FindByIdInTree(child, id) is { } hit)
                        return hit;

            if (node is IRootDock root && root.Windows is { } windows)
                foreach (var w in windows)
                    if (w.Layout is { } layout && FindByIdInTree(layout, id) is { } hit)
                        return hit;
        }
        return null;
    }

    /// <summary>Dockable ids known to the factory — exposed so the VM can iterate the registry.</summary>
    public IReadOnlyCollection<string> ToolIds => _tools.Keys;

    // ── Plugin-window API ────────────────────────────────────────────────────

    /// <summary>
    /// Get the view-model backing a plugin window by its display name, creating
    /// the dock panel the first time. This is the single entry point the host
    /// uses to honour <c>IPluginHost.SetWindow</c> / <c>EchoToWindow</c> for
    /// non-built-in window names.
    ///
    /// <para><paramref name="show"/> controls visibility on <i>this</i> call.
    /// A newly-created window is always shown (you can't see a window that was
    /// never opened). For an existing window: <c>SetWindow</c> passes
    /// <c>show: true</c> — a deliberate full render should re-surface the panel
    /// if the user had closed it (e.g. <c>/iv open</c> after closing the tab).
    /// <c>EchoToWindow</c> passes <c>show: false</c> — a passive appended line
    /// must not yank a closed log panel back open on every line.</para>
    /// </summary>
    /// <param name="revealOnCreate">False creates a brand-new window without showing
    /// it — DR's container windows (#336) fill in the background and are opened from
    /// the Window menu.</param>
    public PluginWindowViewModel GetOrCreatePluginWindow(string name, bool show = true, bool revealOnCreate = true)
    {
        var id = PluginWindowId(name);
        if (!_pluginWindowVms.TryGetValue(id, out var vm))
        {
            var tool = CreatePluginWindowTool(id, name, OnDemandWindowParentId());
            vm = _pluginWindowVms[tool.Id];
            show = revealOnCreate;   // first sight: open so it's actually visible
        }

        // SetToolVisibility resolves the parent dock live by id and no-ops if
        // the panel is already in the tree.
        if (show && !IsToolVisible(id))
            SetToolVisibility(id, true);

        return vm;
    }

    /// <summary>Create + register a plugin-window VM/Tool for an id (no show).
    /// Shared by the runtime path and snapshot restore.</summary>
    /// <param name="parentId">Home dock; the snapshot-restore path takes the
    /// right-column default, the runtime path follows the live layout mode.</param>
    private PluginWindowTool CreatePluginWindowTool(string id, string? name, string parentId = PluginWindowParentId)
    {
        var title = string.IsNullOrWhiteSpace(name)
            ? id.Substring(PluginWindowPrefix.Length)
            : name.Trim();

        var vm   = new PluginWindowViewModel(title);
        // Public #233: register the dynamic window so Configuration → Layout
        // offers per-window fonts for it (one create per id/session — the
        // _pluginWindowTools cache prevents a re-Register clobbering edits).
        var settings = _vm.WindowSettings.Register(id, title);
        var tool = new PluginWindowTool(vm, id, title, settings);

        _pluginWindowVms[id]   = vm;
        _pluginWindowTools[id] = tool;
        _tools[id]             = (tool, parentId);
        tool.WindowMenu        = BuildWindowMenu(id, tool);
        return tool;
    }

    /// <summary>
    /// Get (creating on first sight) the window for a server dialog (#156
    /// Phase 1). Mirrors <see cref="GetOrCreatePluginWindow"/>: on-demand
    /// creation is what keeps a new window off the ten wiring sites a built-in
    /// tool needs.
    ///
    /// <para><paramref name="show"/> false populates the panel silently — the
    /// per-dialog AutoOpen toggle off. A newly created window is always shown
    /// on first sight, because a window nobody has ever seen cannot be found in
    /// the Window menu.</para>
    ///
    /// <para><paramref name="revealOnCreate"/> false skips that first showing,
    /// for a built-in quiet default (<c>injuries-&lt;charnum&gt;</c>, public
    /// #263): the window is still created, so Window ▸ Server Dialogs lists it,
    /// the same way DR's container windows are (public #336).</para>
    /// </summary>
    public ServerDialogViewModel GetOrCreateServerDialog(
        string dialogId, string? title = null, bool show = true,
        Genie.Core.Dialogs.ServerDialogPlacement? placement = null,
        bool revealOnCreate = true)
    {
        var id = ServerDialogId(dialogId);
        if (!_serverDialogTools.TryGetValue(id, out var tool))
        {
            tool = CreateServerDialogTool(dialogId, title);
            show |= revealOnCreate;
        }
        else if (!string.IsNullOrWhiteSpace(title))
        {
            tool.ViewModel.Title = title!;
        }

        _serverDialogPlacements[id] = placement ?? Genie.Core.Dialogs.ServerDialogPlacement.Default;
        if (show) ShowServerDialog(id);
        return tool.ViewModel;
    }

    /// <summary>
    /// Show a dialog window, honouring its placement only where the user has
    /// not placed it themselves (#156, "Where DR proposes"):
    /// <list type="number">
    ///   <item>already visible → just surface it (restores a minimized float);</item>
    ///   <item><c>force-center</c> → a float centred over the main window, every time;</item>
    ///   <item>the user floated it last → back out at its remembered geometry;</item>
    ///   <item>the user docked it somewhere → back to that spot;</item>
    ///   <item>otherwise, first appearance → where DR proposed: a centred float
    ///         sized from its width/height, or docked left or right — or, for
    ///         the "Existing window" answer, a tab beside the chosen window.</item>
    /// </list>
    /// </summary>
    private void ShowServerDialog(string id)
    {
        if (!_serverDialogTools.ContainsKey(id)) return;
        var placement = _serverDialogPlacements.TryGetValue(id, out var p)
            ? p : Genie.Core.Dialogs.ServerDialogPlacement.Default;

        if (IsToolVisible(id))
        {
            SetToolVisibility(id, true);
            return;
        }

        if (placement.Kind == Genie.Core.Dialogs.ServerDialogPlacementKind.FloatAlwaysCentered)
        {
            ShowToolFloating(id);
            SizeAndCenterFloat(id, placement);
            return;
        }
        if (FloatedLast(id))
        {
            ShowToolFloating(id);          // applies the remembered bounds
            return;
        }
        if (!_lastKnownPositions.ContainsKey(id) && placement.Floats)
        {
            ShowToolFloating(id);
            if (!_lastFloatBounds.ContainsKey(id)) SizeAndCenterFloat(id, placement);
            return;
        }
        if (!_lastKnownPositions.ContainsKey(id)
            && placement.Kind == Genie.Core.Dialogs.ServerDialogPlacementKind.WithWindow
            && TryShowBesideWindow(id, placement.Target))
            return;

        // Docked. The home only matters when there is no last-known spot.
        var home = placement.Kind == Genie.Core.Dialogs.ServerDialogPlacementKind.DockLeft
            ? ServerDialogLeftParentId
            : PluginWindowParentId;
        if (_tools.TryGetValue(id, out var entry) && entry.ParentId != home)
            _tools[id] = (entry.Dockable, home);
        SetToolVisibility(id, true);
    }

    /// <summary>
    /// Show dialog window <paramref name="id"/> as a tab in the same group as
    /// <paramref name="targetId"/> — right after it in the tab strip — wherever
    /// that window currently is, docked or floating. When the target is closed,
    /// the dialog goes to the group the target would open into (its registered
    /// home), so the pairing still holds once the target is reopened. False when
    /// neither exists, and the caller falls back to the default dock.
    /// </summary>
    private bool TryShowBesideWindow(string id, string? targetId)
    {
        if (_root is null || string.IsNullOrWhiteSpace(targetId)) return false;
        if (string.Equals(id, targetId, StringComparison.OrdinalIgnoreCase)) return false;
        if (!_tools.TryGetValue(id, out var entry)) return false;

        var target = FindByIdInTree(_root, targetId);
        IDock? group = target is null ? null : FindParentInTree(_root, target);
        if (group is not (IToolDock or IDocumentDock))
        {
            group  = null;
            target = null;
            if (_tools.TryGetValue(targetId, out var home)
                && FindByIdInTree(_root, home.ParentId) is IDock homeDock
                and (IToolDock or IDocumentDock))
                group = homeDock;
        }
        if (group is null) return false;

        var dockable = entry.Dockable;
        InitDockable(dockable, group);
        var at = target is null ? -1 : group.VisibleDockables?.IndexOf(target) ?? -1;
        if (at >= 0) InsertDockable(group, dockable, at + 1);
        else         AddDockable(group, dockable);
        Reveal(dockable);
        return true;
    }

    /// <summary>
    /// Every window a dialog can be put beside, as (dock id, title), sorted by
    /// title — the Server Dialogs grid's "Existing window" picker. Built-in
    /// tools, plugin windows and other dialog windows alike; a dialog is never
    /// offered itself.
    /// </summary>
    public IReadOnlyList<(string Id, string Title)> DialogTargetWindows(string? forDialogId = null)
    {
        var self = forDialogId is null ? null : ServerDialogId(forDialogId);
        return _tools
            .Where(kv => !string.Equals(kv.Key, self, StringComparison.OrdinalIgnoreCase))
            .Select(kv => (Id: kv.Key, Title: kv.Value.Dockable.Title ?? ""))
            .Where(t => !string.IsNullOrWhiteSpace(t.Title))
            .OrderBy(t => t.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Drop everything remembered about where a dialog window was — docked
    /// spot, float geometry — and close it, so the next show places it afresh.
    /// Used when its mapping changes, so switching a dialog to "Where DR
    /// suggests" actually moves it rather than leaving it where the old
    /// answer put it.
    /// </summary>
    public void ResetServerDialogPlacement(string dialogId)
    {
        var id = ServerDialogId(dialogId);
        if (!_serverDialogTools.ContainsKey(id)) return;
        if (IsToolVisible(id)) SetToolVisibility(id, false);
        _lastKnownPositions.Remove(id);
        var changed = _lastFloatBounds.Remove(id) | _floatedLast.Remove(id);
        if (changed) FloatMemoryChanged?.Invoke();
    }

    /// <summary>Default size for a float whose dialog sent no usable
    /// width/height — roughly a small Wrayth dialog.</summary>
    private const double ServerDialogFloatWidth = 320, ServerDialogFloatHeight = 240;

    /// <summary>Room for the float's own chrome (title bar, borders) on top
    /// of the content size DR asked for.</summary>
    private const double ServerDialogChromeHeight = 36, ServerDialogChromeWidth = 16;

    /// <summary>Size a freshly floated dialog from the server's hint and centre
    /// it over the main window, clamped onto a visible screen.</summary>
    private void SizeAndCenterFloat(string id, Genie.Core.Dialogs.ServerDialogPlacement placement)
    {
        if (FindWindowHosting(id) is not { } w) return;

        var width  = (placement.Width  ?? ServerDialogFloatWidth)  + ServerDialogChromeWidth;
        var height = (placement.Height ?? ServerDialogFloatHeight) + ServerDialogChromeHeight;
        w.Width  = width;
        w.Height = height;

        var main = (Avalonia.Application.Current?.ApplicationLifetime
                        as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (main is not null)
        {
            // Position is in device pixels, sizes in DIPs.
            var scale = main.RenderScaling;
            var x = main.Position.X + (main.Bounds.Width  - width)  / 2 * scale;
            var y = main.Position.Y + (main.Bounds.Height - height) / 2 * scale;
            w.X = x; w.Y = y;
            if (w.Host is Avalonia.Controls.Window hostWin)
                hostWin.Position = new Avalonia.PixelPoint((int)x, (int)y);
        }

        if (w.Host is Avalonia.Controls.Window host)
        {
            host.Width  = width;
            host.Height = height;
            if (host is GenieHostWindow g) g.ClampToVisibleScreen();
        }
    }

    /// <summary>
    /// The font a server dialog starts with: the UI's own proportional font,
    /// not the monospaced game font the text windows default to — these are
    /// real controls with captions, and that is how they rendered before they
    /// had per-window settings at all.
    /// </summary>
    internal static (string Family, double Size) ServerDialogDefaultFont()
    {
        var family = Avalonia.Media.FontManager.Current.DefaultFontFamily.Name;
        var size   = Avalonia.Application.Current?.TryGetResource(
                         "ControlContentThemeFontSize", null, out var v) == true
                     && v is double d && d > 0 ? d : 14d;
        return (family, size);
    }

    /// <summary>What <see cref="Genie.Core.Layout.WindowSettingsStore.Register(string,string)"/>
    /// used to give every window, dialogs included. Before #156's settings work
    /// a dialog's row was dropped on load, so a row still carrying exactly this
    /// was never a user choice — it is migrated to the proportional default
    /// rather than turning every dialog monospace on upgrade.</summary>
    private const string LegacyMonoFamily = "Cascadia Mono,Consolas,Courier New,monospace";

    /// <summary>Create + register a server-dialog VM/Tool (no show). Shared by
    /// the runtime path and snapshot restore.</summary>
    private ServerDialogTool CreateServerDialogTool(string dialogId, string? title)
    {
        var id = ServerDialogId(dialogId);
        var vm = new ServerDialogViewModel(dialogId)
        {
            Title = string.IsNullOrWhiteSpace(title) ? dialogId : title!.Trim(),
        };
        // Public #233: register so Configuration → Layout offers per-window
        // settings for it, same as a dynamic plugin window. A row persisted in
        // windows.json is held by the store until now and applied here.
        var (family, size) = ServerDialogDefaultFont();
        var settings = _vm.WindowSettings.Register(id, vm.Title, family, size);
        if (settings.FontFamily == LegacyMonoFamily && settings.FontSize == 13)
        {
            settings.FontFamily = family;
            settings.FontSize   = size;
        }
        var tool = new ServerDialogTool(vm, id, vm.Title, settings);

        _serverDialogTools[id] = tool;
        _tools[id]             = (tool, PluginWindowParentId);
        tool.WindowMenu        = BuildWindowMenu(id, tool);
        return tool;
    }

    /// <summary>Bring an already-created dialog window to the front
    /// (<c>&lt;exposeDialog&gt;</c>).</summary>
    public void ExposeServerDialog(string dialogId) => ShowServerDialog(ServerDialogId(dialogId));

    /// <summary>Hide a dialog window without discarding its state
    /// (<c>&lt;closeDialog&gt;</c>).</summary>
    public void HideServerDialog(string dialogId)
    {
        var id = ServerDialogId(dialogId);
        if (_serverDialogTools.ContainsKey(id) && IsToolVisible(id))
            SetToolVisibility(id, false);
    }

    /// <summary>All server dialog windows created this session, as
    /// (id, title, visible) — for the Window menu.</summary>
    public IReadOnlyList<(string Id, string Title, bool Visible)> ServerDialogWindows()
    {
        var list = new List<(string, string, bool)>();
        foreach (var (id, tool) in _serverDialogTools)
            list.Add((id, tool.Title, IsToolVisible(id)));
        return list;
    }

    /// <summary>All plugin windows created this session, as (id, title, visible)
    /// — drives the Window → Plugin Windows submenu.</summary>
    public IReadOnlyList<(string Id, string Title, bool Visible)> PluginWindows()
    {
        var list = new List<(string, string, bool)>();
        foreach (var (id, tool) in _pluginWindowTools)
            list.Add((id, tool.Title, IsToolVisible(id)));
        return list;
    }

    // ── Window origin (public #367) ─────────────────────────────────────────
    // Script windows (#echo >name, #link, #window) and plugin windows are the
    // same PluginWindowTool objects in one registry, so the origin is recorded
    // beside it. A window counts as a plugin's once a plugin (or built-in
    // extension) has written to it this session; anything else is a script's.
    // A window restored from a saved layout is unclaimed until someone writes
    // to it, so it lists under Script Windows until its plugin next draws it.
    private readonly HashSet<string> _pluginOwnedWindowIds = new(StringComparer.OrdinalIgnoreCase);

    // ── DR container windows (#336) ─────────────────────────────────────────
    // Same registry again, but these are windows DragonRealms describes itself,
    // so the Window menu lists them with the server dialogs, not as script windows.
    private readonly HashSet<string> _containerWindowIds = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The existing window for a name, or null — never creates one.</summary>
    public PluginWindowViewModel? TryGetPluginWindow(string name) =>
        _pluginWindowVms.TryGetValue(PluginWindowId(name), out var vm) ? vm : null;

    /// <summary>The window for a DR container, created hidden on first sight.</summary>
    public PluginWindowViewModel GetOrCreateContainerWindow(string name)
    {
        _containerWindowIds.Add(PluginWindowId(name));
        return GetOrCreatePluginWindow(name, show: false, revealOnCreate: false);
    }

    /// <summary>DR container windows created this session.</summary>
    public IReadOnlyList<(string Id, string Title, bool Visible)> ContainerWindows() =>
        PluginWindows().Where(w => _containerWindowIds.Contains(w.Id)).ToList();

    /// <summary>
    /// A window of the player's own (public #500): one made by <c>#window add</c>,
    /// <c>#echo &gt;name</c> or Configuration ▸ Layout ▸ Windows ▸ Add. Not a
    /// built-in window, a plugin's window or a DR container window, which
    /// Genie 4 called standard windows and would not remove.
    /// </summary>
    public bool IsUserWindow(string id) =>
        IsPluginWindowId(id) && _pluginWindowTools.ContainsKey(id)
        && !_containerWindowIds.Contains(id) && !IsPluginOwned(id);

    /// <summary>
    /// Remove a window of the player's own (public #500, Genie 4's UCWindows
    /// Remove): close it and forget it and its settings, so the next layout save
    /// leaves it out. A script that writes to the name again makes a new one,
    /// as in Genie 4. False, and nothing done, for any other window.
    /// </summary>
    public bool RemoveUserWindow(string id)
    {
        if (!IsUserWindow(id)) return false;
        SetToolVisibility(id, false);
        _pluginWindowVms.Remove(id);
        _pluginWindowTools.Remove(id);
        _tools.Remove(id);
        _lastKnownPositions.Remove(id);
        _vm.WindowSettings.Unregister(id);
        return true;
    }

    /// <summary>Record that a plugin writes to the window named <paramref name="name"/>.</summary>
    public void MarkPluginOwned(string name) => _pluginOwnedWindowIds.Add(PluginWindowId(name));

    public bool IsPluginOwned(string id) => _pluginOwnedWindowIds.Contains(id);

    /// <summary>The plugin-window registry split by origin, for the two Window
    /// menu groups.</summary>
    public IReadOnlyList<(string Id, string Title, bool Visible)> PluginWindows(bool pluginOwned) =>
        PluginWindows().Where(w => !_containerWindowIds.Contains(w.Id) && IsPluginOwned(w.Id) == pluginOwned).ToList();

    // FactoryBase already exposes DockableClosed / DockableAdded events; the
    // VM subscribes to those directly in its constructor so the Window-menu
    // check marks stay aligned with the dock's actual state.
}
