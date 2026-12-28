using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Linq;
using Avalonia.Media;
using Avalonia.Threading;
using Genie.App.Services;
using Genie.App.Settings;
using Genie.Core;
using Genie.Core.Commanding;
using Genie.Core.Mapper;
using Genie.Core.Update;
using Genie.Core.Update.Sources;
using Genie.Core.Update.Updaters;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;

namespace Genie.App.ViewModels;

/// <summary>
/// Backs the Mapper dockable tool. Subscribes to the live
/// <see cref="AutoMapperEngine"/> and surfaces current-room state for the UI.
/// Also exposes <see cref="AutoCreateEnabled"/> so the user can toggle the
/// engine between "just look up" and "auto-create new rooms as I explore",
/// <see cref="UpdateMapsCommand"/> for pulling the latest zone XMLs from
/// the official <a href="https://github.com/GenieClient/Maps">GenieClient/Maps</a>
/// repository, a zone-selector dropdown (<see cref="AvailableZones"/> +
/// <see cref="SelectedZoneFile"/>), and <see cref="GotoNodeCommand"/> which
/// walks the player to the clicked room using the engine's BFS pathfinder.
/// </summary>
public partial class MapperViewModel : ReactiveObject
{
    [Reactive] public string ZoneName        { get; private set; } = "(disconnected)";
    [Reactive] public string CurrentTitle    { get; private set; } = "(unknown)";
    [Reactive] public string CurrentServerId { get; private set; } = "";
    [Reactive] public int    RoomCount       { get; private set; }

    /// <summary>The mapper <c>$roomid</c> — the current map node's id, matching the
    /// script variable scripts/<c>#goto</c> compare against (NOT the server's
    /// <c>$gameroomid</c>, e.g. 1010002). Defaults to "0" off-map, like
    /// <c>$roomid</c> itself. Used by the status-bar location line (#66).</summary>
    [Reactive] public string CurrentRoomId { get; private set; } = "0";

    /// <summary>The mapper <c>$zoneid</c> — the active zone's Genie 4 numeric id
    /// (e.g. "33"). Defaults to "0" off-map, like <c>$zoneid</c>. Shown on the
    /// status-bar location line when the user picks "Zone Number" mode (#66).</summary>
    [Reactive] public string CurrentZoneId { get; private set; } = "0";

    /// <summary>The DISPLAYED zone's Genie 4 numeric id — always the map on
    /// screen, never held. <c>#mapper zone</c> reports what it just loaded, so
    /// it reads this rather than <see cref="CurrentZoneId"/> (#273).</summary>
    [Reactive] public string DisplayedZoneId { get; private set; } = "0";

    /// <summary>The CHARACTER's zone name, held across a browse the same way
    /// <see cref="CurrentRoomId"/> / <see cref="CurrentZoneId"/> are (#273).
    /// <see cref="ZoneName"/> follows the DISPLAYED map, which is what the map
    /// panel's own header wants; the status-bar location line must not, or its
    /// zone and room fields would name two different places at once.</summary>
    [Reactive] public string CurrentZoneName { get; private set; } = "(disconnected)";

    private ObservableAsPropertyHelper<string>? _locationDisplay;
    /// <summary>Compact "Zone: … · Room: …" readout for the optional status-bar
    /// location line (#66). Zone name + DR's live server room id, live-updating.</summary>
    public string LocationDisplay => _locationDisplay?.Value ?? "";

    /// <summary>
    /// Compass exits from the current room — "north", "northeast", "down",
    /// "up", etc. Rendered as clickable buttons in the Mapper status strip
    /// alongside the Less Obvious Paths buttons. Clicking sends the direction
    /// word through <see cref="CommandEngine.ProcessInput"/> exactly like a
    /// typed move — aliases, triggers, pace settings, and the Mapper engine's
    /// own direction-tracking all apply.
    /// </summary>
    public ObservableCollection<string> CurrentObviousExits { get; } = new();

    // ── Map colours: the automapper.* presets (public #406) ───────────────
    /// <summary>
    /// The map's colours, built from the <c>automapper.*</c> presets and bound to
    /// <see cref="Controls.MapCanvas.Palette"/>. Rebuilt whenever presets change
    /// (Presets tab, the pickers below, <c>#mapper color</c>, a layout, a reload).
    /// </summary>
    [Reactive] public Controls.MapPalette Palette { get; private set; } = Controls.MapPalette.Stock;

    /// <summary>
    /// Reads and writes the presets. Set by <c>MainWindowViewModel</c>: the shared
    /// presets file at startup, the session's store once Genie's engine is built.
    /// </summary>
    public PresetColorStore? PresetStore
    {
        get => _presetStore;
        set { _presetStore = value; RefreshPalette(); }
    }
    private PresetColorStore? _presetStore;
    private bool _syncingColours;

    /// <summary>
    /// The map background: <c>automapper.panel</c>'s background. Bound to the
    /// Details panel's picker and set by <c>#mapper color bg</c> and by loading a
    /// layout; setting it changes the preset (live and on disk).
    /// </summary>
    [Reactive] public Color  MapBackground      { get; set; } = Controls.MapPalette.Stock.Background;

    /// <summary>The map background as a brush, for the panel behind the canvas.</summary>
    [Reactive] public IBrush MapBackgroundBrush { get; private set; } = new SolidColorBrush(Controls.MapPalette.Stock.Background);

    /// <summary>
    /// The map's label text: <c>automapper.panel</c>'s colour. Bound to the
    /// Details panel's picker and set by <c>#mapper color text</c>; setting it
    /// changes the preset.
    /// </summary>
    [Reactive] public Color  MapTextColor       { get; set; } = Controls.MapPalette.Stock.Text;

    /// <summary>Rebuild <see cref="Palette"/> from the presets and show its
    /// panel colours in the pickers (without writing them back).</summary>
    public void RefreshPalette()
    {
        var store = _presetStore;
        Controls.MapPalette palette;
        if (store is null) palette = Controls.MapPalette.Stock;
        else
        {
            var (fg, bg) = store.Reader();
            palette = Controls.MapPalette.From(fg, bg);
        }
        if (palette == Palette) return;
        Palette = palette;
        _syncingColours = true;
        try
        {
            MapBackground      = palette.Background;
            MapTextColor       = palette.Text;
            MapBackgroundBrush = new SolidColorBrush(palette.Background);
        }
        finally { _syncingColours = false; }
    }

    /// <summary>
    /// One-time upgrade (public #406): a map background or text colour picked in
    /// an earlier Genie 5 (kept in <c>display.json</c>) moves into
    /// <c>automapper.panel</c>, so the map looks the same afterwards. The old
    /// defaults (#EEE8AA / #1A1A1A background, #000000 text) weren't picked by
    /// anyone and leave the preset as it is, so a Genie 4 import keeps its
    /// colours. The display.json fields are then cleared and no longer written.
    /// </summary>
    public static bool MigrateLegacyColours(DisplaySettings display, PresetColorStore store)
    {
        static bool Picked(string? hex, params string[] defaults) =>
            !string.IsNullOrWhiteSpace(hex) &&
            !defaults.Any(d => d.Equals(hex.Trim(), StringComparison.OrdinalIgnoreCase)) &&
            Controls.MapPalette.Parse(hex) is not null;

        if (display.MapBackgroundHex is null && display.MapTextHex is null) return false;

        var bg   = Picked(display.MapBackgroundHex, "#EEE8AA", "#1A1A1A") ? display.MapBackgroundHex!.Trim() : null;
        var text = Picked(display.MapTextHex, "#000000")                  ? display.MapTextHex!.Trim()       : null;
        if (bg is not null || text is not null)
            store.Set(Controls.MapPalette.PanelPreset, text, bg);

        display.MapBackgroundHex = null;
        display.MapTextHex       = null;
        return true;
    }

    /// <summary>
    /// Non-compass arcs from the current room — "go small alleyway",
    /// "climb trellis", etc. Rendered as clickable buttons in the Mapper
    /// panel; clicking sends <see cref="LessObviousPath.MoveCommand"/>
    /// through the same pipeline as a typed command.
    /// </summary>
    public ObservableCollection<LessObviousPath> CurrentLessObviousPaths { get; } = new();

    // ── Graphical-canvas bindings ─────────────────────────────────────────
    /// <summary>Active zone reference, surfaced for the MapCanvas binding.</summary>
    [Reactive] public MapZone? ActiveZone  { get; private set; }

    /// <summary>Current node reference, surfaced for the MapCanvas binding.</summary>
    [Reactive] public MapNode? ActiveNode  { get; private set; }

    /// <summary>
    /// Editable copy of <see cref="ActiveNode"/>'s Notes string. Bound to
    /// the Details panel's Notes textbox; the user types here, then clicks
    /// "Save" to push the edit back into the live <see cref="MapNode"/> and
    /// persist the zone XML. We keep a separate field rather than two-way-
    /// binding directly to the node so unsaved keystrokes don't trigger a
    /// disk write on every character.
    /// </summary>
    [Reactive] public string CurrentNotes { get; set; } = "";

    /// <summary>
    /// When <c>true</c>, the auto-hiding Details flyout stays open even when
    /// the pointer leaves it — toggled by the pin button in the panel header.
    /// When <c>false</c> (the default) the flyout collapses to a thin
    /// "DETAILS" strip on the map's right edge and only slides out while
    /// hovered. Session-only; not persisted.
    /// </summary>
    [Reactive] public bool DetailsPinned { get; set; }

    /// <summary>
    /// File-system last-write time of the loaded zone XML. Surfaces in the
    /// Details panel as "Last updated: N days ago" so the user can spot
    /// stale data (a zone from 6 months ago might be missing recently-added
    /// rooms). Null when no zone is loaded or the file no longer exists.
    /// </summary>
    [Reactive] public DateTime? ZoneLastWriteTime { get; private set; }

    /// <summary>
    /// Friendly age string derived from <see cref="ZoneLastWriteTime"/>:
    /// "today", "yesterday", "3 days ago", "2 weeks ago", "5 months ago".
    /// Empty when no zone is loaded.
    /// </summary>
    [Reactive] public string ZoneAgeDisplay { get; private set; } = "";

    /// <summary>
    /// True when the loaded zone XML is older than ~30 days. Used to flash
    /// a "may be stale" hint in the Details panel — community maps update
    /// frequently and old local copies can miss new rooms / exits.
    /// </summary>
    [Reactive] public bool IsZoneStale { get; private set; }

    /// <summary>
    /// Push <see cref="CurrentNotes"/> back into <see cref="ActiveNode"/>
    /// and save the zone XML to disk. No-op when no node or no zone file
    /// is selected.
    /// </summary>
    public ReactiveCommand<Unit, Unit>? SaveNotesCommand { get; private set; }

    /// <summary>Z-level the canvas should display. Editable by the UI.</summary>
    [Reactive] public int     Level        { get; set; }

    /// <summary>Opacity (0–255) of the ghost rooms drawn for the floors directly
    /// above/below the current level (Genie 4 <c>AutoMapperAlpha</c>). Read from
    /// <c>GenieConfig.AutoMapperAlpha</c> on <see cref="Attach"/>; bound to
    /// <c>MapCanvas.AutoMapperAlpha</c>. 0 = single-level view.</summary>
    [Reactive] public int     AutoMapperAlpha { get; private set; } = 255;

    /// <summary>On-map colour legend toggle (#157) — two-way. Persists to
    /// display.json and drives <c>MapCanvas.ShowLegend</c>. Defaults on until a
    /// DisplaySettings is attached.</summary>
    public bool ShowMapLegend
    {
        get => _display?.ShowMapLegend ?? true;
        set
        {
            if (_display is null || _display.ShowMapLegend == value) return;
            _display.ShowMapLegend = value;
            try { if (!string.IsNullOrEmpty(_displayPath)) _display.Save(_displayPath); } catch { /* best effort */ }
            this.RaisePropertyChanged();
        }
    }

    // ── Compact-map options (#450) ────────────────────────────────────────
    // Same shape as ShowMapLegend: two-way, stored in display.json, and the
    // stock value until a DisplaySettings is attached.

    /// <summary>The Details flyout opens when the pointer crosses its strip.
    /// Off = it opens only on a click (which pins it). Default on.</summary>
    public bool MapDetailsOnHover
    {
        get => _display?.MapDetailsOnHover ?? true;
        set => SetDisplayFlag(d => d.MapDetailsOnHover, (d, v) => d.MapDetailsOnHover = v, value);
    }

    /// <summary>Show the toolbar above the map. Default on.</summary>
    public bool ShowMapToolbar
    {
        get => _display?.ShowMapToolbar ?? true;
        set => SetDisplayFlag(d => d.ShowMapToolbar, (d, v) => d.ShowMapToolbar = v, value);
    }

    /// <summary>Show the status strip below the map. Default on.</summary>
    public bool ShowMapStatusStrip
    {
        get => _display?.ShowMapStatusStrip ?? true;
        set => SetDisplayFlag(d => d.ShowMapStatusStrip, (d, v) => d.ShowMapStatusStrip = v, value);
    }

    /// <summary>Right-click on a room walks there at once, skipping the Go Here
    /// menu. Default off.</summary>
    public bool MapRightClickWalks
    {
        get => _display?.MapRightClickWalks ?? false;
        set => SetDisplayFlag(d => d.MapRightClickWalks, (d, v) => d.MapRightClickWalks = v, value);
    }

    private void SetDisplayFlag(Func<DisplaySettings, bool> get, Action<DisplaySettings, bool> set, bool value,
                                [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (_display is null || get(_display) == value) return;
        set(_display, value);
        try { if (!string.IsNullOrEmpty(_displayPath)) _display.Save(_displayPath); } catch { /* best effort */ }
        this.RaisePropertyChanged(name);
    }

    /// <summary>
    /// Scale factor for the map canvas, bound to <c>MapCanvas.Zoom</c>.
    /// Coerced to [0.4, 4.0] inside the control; we let the user push freely
    /// and the control clamps. 1.0 = native size.
    /// </summary>
    [Reactive] public double  ZoomLevel    { get; set; } = 1.0;

    /// <summary>
    /// Bumped every time the engine signals MapChanged. The MapCanvas binds to
    /// this so it knows to repaint even when <see cref="ActiveZone"/> is the
    /// same reference (the engine mutates the Nodes dictionary in place).
    /// </summary>
    [Reactive] public int     RenderTick   { get; private set; }

    /// <summary>
    /// Two-way bound to a CheckBox in the UI. When true, the engine creates
    /// new <c>MapNode</c>s as the player explores; when false it operates in
    /// lookup-only mode and signals <c>RoomNotFoundInZone</c> instead.
    /// </summary>
    [Reactive] public bool   AutoCreateEnabled { get; set; }

    // ── Editor state (Genie 4 AutoMapper edit toolbar parity) ─────────────
    /// <summary>Master toggle: when on, the canvas selects/drags nodes and the
    /// edit toolbar + node-properties panel appear.</summary>
    [Reactive] public bool   EditMode      { get; set; }

    /// <summary>Snap dragged nodes to the grid (always effectively on — the
    /// Genie 4 format stores 20px multiples; see MapCanvas).</summary>
    [Reactive] public bool   SnapToGrid    { get; set; } = true;

    /// <summary>Lock node positions so a drag can't nudge a clean map.</summary>
    [Reactive] public bool   LockPositions { get; set; }

    /// <summary>Genie 4 "Allow Duplicate" — mirror to
    /// <see cref="AutoMapperEngine.AllowDuplicateRooms"/>.</summary>
    [Reactive] public bool   AllowDuplicate { get; set; }

    /// <summary>Show the map's <c>&lt;label&gt;</c> text (landmark names like
    /// "East Gate", "Guard House"). On by default; the toolbar "Labels" toggle
    /// hides them for a cleaner view. Bound to
    /// <see cref="Controls.MapCanvas.FullLabels"/>.</summary>
    [Reactive] public bool   FullLabels    { get; set; } = true;

    /// <summary>The node selected in the canvas (edit mode). Two-way bound.</summary>
    [Reactive] public MapNode? SelectedNode { get; set; }
    /// <summary>The room a pending "Link to…" starts from (null = no link in progress).</summary>
    [Reactive] public MapNode? LinkSource   { get; private set; }

    /// <summary>True when the active zone has unsaved edits. Drives the Save
    /// button's enabled state + a "● unsaved" hint.</summary>
    [Reactive] public bool   IsZoneDirty   { get; private set; }

    // Editable mirrors of the selected node's fields (Edit Panel). The user
    // types here, then Apply pushes them back into the live node.
    [Reactive] public string SelNodeTitle    { get; set; } = "";
    [Reactive] public string SelNodeNotes    { get; set; } = "";
    [Reactive] public string SelNodeColor    { get; set; } = "";
    [Reactive] public string SelNodeServerId { get; set; } = "";
    /// <summary>Editable mirror of the selected room's <see cref="MapNode.Tags"/>,
    /// '|'-separated (commas accepted on Apply). Tags drive <c>#goto @tag</c>;
    /// until this field existed nothing in the app could write one.</summary>
    [Reactive] public string SelNodeTags     { get; set; } = "";

    // ── Label editing (Genie 4 LabelDetails panel) ────────────────────────
    /// <summary>The map label selected on the canvas in edit mode (two-way
    /// with <c>MapCanvas.SelectedLabel</c>). Selecting a label clears the
    /// room selection and vice versa — the canvas enforces that.</summary>
    [Reactive] public MapLabel? SelectedLabel { get; set; }
    /// <summary>Editable mirror of the selected label's text.</summary>
    [Reactive] public string SelLabelText     { get; set; } = "";
    /// <summary>Editable mirror of the selected label's position as Genie 4's
    /// LabelDetails shows it: <c>x, y, z</c> in map pixels.</summary>
    [Reactive] public string SelLabelPosition { get; set; } = "";

    // ── Editor commands ───────────────────────────────────────────────────
    /// <summary>Create a fresh empty zone in the engine (Genie 4 "New").</summary>
    public ReactiveCommand<Unit, Unit> NewZoneCommand        { get; }
    /// <summary>Save the active zone XML (Genie 4 "Save"). Derives a filename
    /// from the zone name for brand-new zones.</summary>
    public ReactiveCommand<Unit, Unit> SaveMapCommand        { get; }
    /// <summary>Delete the selected node (Genie 4 "Remove Selected").</summary>
    public ReactiveCommand<Unit, Unit> RemoveSelectedCommand { get; }
    /// <summary>Renumber node ids to a dense 1..N (Genie 4 "Reset Map IDs").</summary>
    public ReactiveCommand<Unit, Unit> ResetMapIdsCommand    { get; }
    /// <summary>Push the Edit-Panel fields back into the selected node.</summary>
    public ReactiveCommand<Unit, Unit> ApplyNodePropsCommand { get; }
    /// <summary>Invoked by the canvas after a node drag completes — mark dirty
    /// and repaint.</summary>
    public ReactiveCommand<MapNode, Unit> NodeMovedCommand   { get; }
    /// <summary>Delete a specific node — invoked by the canvas (Remove Room
    /// context item / Delete key) with the target node.</summary>
    public ReactiveCommand<MapNode, Unit> RemoveNodeCommand  { get; }
    /// <summary>Add a map label (Genie 4 "New Label"). The canvas passes a
    /// label positioned at the right-click ("Add Label Here"); the toolbar
    /// passes null and the label is placed beside the current room.</summary>
    public ReactiveCommand<MapLabel?, Unit> AddLabelCommand   { get; }
    /// <summary>Right-click "Link to…" (edit mode): remember the source room, then the
    /// next room clicked becomes the target. Null cancels a pending link.</summary>
    public ReactiveCommand<MapNode?, Unit> BeginLinkCommand   { get; }
    /// <summary>Right-click "Add Room Here" (edit mode): add an unlinked room at the click.</summary>
    public ReactiveCommand<MapNode, Unit> AddNodeCommand      { get; }
    /// <summary>Delete a specific label — canvas context item / Delete key.</summary>
    public ReactiveCommand<MapLabel, Unit> RemoveLabelCommand { get; }
    /// <summary>Invoked by the canvas after a label drag completes.</summary>
    public ReactiveCommand<MapLabel, Unit> LabelMovedCommand  { get; }
    /// <summary>Push the Edit-Label fields (text, "x, y, z") back into the
    /// selected label.</summary>
    public ReactiveCommand<Unit, Unit> ApplyLabelPropsCommand { get; }

    // ── Zone selection ────────────────────────────────────────────────────
    /// <summary>Zone filenames (no extension) found in <see cref="MapsDirectory"/>.</summary>
    public ObservableCollection<string> AvailableZones { get; } = new();

    /// <summary>Currently picked zone filename (no extension). Setting this loads it.</summary>
    [Reactive] public string? SelectedZoneFile { get; set; }

    /// <summary>Live status from the last load attempt — empty on success.</summary>
    [Reactive] public string  LoadStatus { get; private set; } = "";

    /// <summary>Re-scan <see cref="MapsDirectory"/> for *.json zone files.</summary>
    public ReactiveCommand<Unit, Unit> RefreshZonesCommand { get; }

    // ── Zone-list sort order ──────────────────────────────────────────────
    // Display labels + persisted keys, index-aligned. display.json stores the
    // KEY ("name"/"recent"/"number") so the UI wording can change freely.
    private static readonly string[] ZoneSortLabels = { "Name", "Recently Changed", "Map Number" };
    private static readonly string[] ZoneSortKeys   = { "name", "recent", "number" };

    /// <summary>Choices for the sort dropdown next to the zone selector.</summary>
    public IReadOnlyList<string> ZoneSortModes => ZoneSortLabels;

    /// <summary>Selected sort label (two-way from the dropdown). Changing it
    /// re-sorts <see cref="AvailableZones"/> and persists to display.json.</summary>
    [Reactive] public string ZoneSortMode { get; set; } = "Name";

    /// <summary>
    /// True when <paramref name="zoneFile"/> does NOT follow the standard
    /// <c>Map&lt;number&gt;…</c> naming scheme — i.e. it's a "special" map
    /// (event zones like Hollow_Eve or Droughtman's_Maze). Drives the SPECIAL
    /// badge in the zone dropdown and the bottom-group placement in Map Number
    /// sort mode.
    /// </summary>
    public static bool IsSpecialMapName(string zoneFile)
        => !MapNumberRx.IsMatch(zoneFile);

    // ── Map update (GenieClient/Maps repo) ────────────────────────────────
    /// <summary>True while <see cref="UpdateMapsCommand"/> is running.</summary>
    [Reactive] public bool   IsUpdating       { get; private set; }

    /// <summary>Live status line — current filename + step. Cleared once idle.</summary>
    [Reactive] public string UpdateStatus     { get; private set; } = "";

    /// <summary>Result summary shown after the last update completes (or fails).</summary>
    [Reactive] public string UpdateSummary    { get; private set; } = "";

    /// <summary>Most errors listed under a finished update's result line; the
    /// rest are counted.</summary>
    internal const int MaxNoticeErrors = 3;

    /// <summary>Tests: the sources an update reads instead of the configured feeds.</summary>
    internal Func<IReadOnlyList<IFileListSource>>? MapsSourcesOverride { get; set; }

    /// <summary>
    /// A <c>[mapper]</c> line for the game window about Update / Repair Maps (and
    /// a failed Float): one when it starts and one with the result or the error.
    /// Genie 4 echoed both in <c>scriptecho</c> (<c>FormMain.updateMapsToolStripMenuItem_Click</c>);
    /// without them the menu items looked as if they did nothing (public #423).
    /// Goes out through <see cref="Notice"/>, like the mapper's other notices.
    /// </summary>
    private void EchoUpdate(string text) => Notice?.Invoke("[mapper] " + text);

    /// <summary>Absolute path to the Maps directory the next update will write into.</summary>
    [Reactive] public string MapsDirectory    { get; set; } = "";

    /// <summary>
    /// True once <see cref="Attach"/> has supplied the zone repository. Reactive
    /// so Update/Repair Maps re-evaluate their CanExecute when it flips: the
    /// Maps directory is set at startup, BEFORE the core attaches, and a plain
    /// <c>_zoneRepo is not null</c> check inside the predicate is only sampled
    /// when IsUpdating/MapsDirectory change — it left both commands greyed out
    /// for the whole session.
    /// </summary>
    [Reactive] public bool HasZoneRepo { get; private set; }

    /// <summary>
    /// True when <see cref="MapsDirectory"/> contains a <c>.git</c> subfolder —
    /// signals the user is pointing Genie at a git working copy of the Maps
    /// repo. Purely informational; the app never runs git commands itself.
    /// Recomputed whenever MapsDirectory changes and after every Update Maps.
    /// </summary>
    [Reactive] public bool   IsGitManaged     { get; private set; }

    /// <summary>
    /// Pulls every zone XML from <c>github.com/GenieClient/Maps</c>, imports
    /// each into our JSON zone format, and merges with any existing zone of
    /// the same name (preserving locally-collected <c>ServerRoomId</c>s).
    /// </summary>
    public ReactiveCommand<Unit, Unit> UpdateMapsCommand { get; }

    /// <summary>Full re-download of every zone, ignoring the installed-revision
    /// manifest — the repair for maps damaged by pre-<c>d883728</c> updates
    /// (public #352). An ordinary update cannot fix those, because it skips any
    /// zone whose upstream SHA has not moved.</summary>
    public ReactiveCommand<Unit, Unit> RepairMapsCommand { get; }

    /// <summary>
    /// Detach the Mapper into its own floating window. Wired by
    /// <c>MainWindowViewModel</c> to <c>GenieDockFactory.FloatTool("mapper")</c>
    /// so the VM doesn't need a direct reference to the factory.
    /// </summary>
    public ReactiveCommand<Unit, Unit> FloatCommand     { get; }

    /// <summary>Cycle the graphical canvas's Z-level filter up by one.</summary>
    public ReactiveCommand<Unit, Unit> LevelUpCommand   { get; }
    /// <summary>Cycle the graphical canvas's Z-level filter down by one.</summary>
    public ReactiveCommand<Unit, Unit> LevelDownCommand { get; }

    /// <summary>Multiply <see cref="ZoomLevel"/> by 1.2 (1 wheel notch in).</summary>
    public ReactiveCommand<Unit, Unit> ZoomInCommand    { get; }
    /// <summary>Divide <see cref="ZoomLevel"/> by 1.2 (1 wheel notch out).</summary>
    public ReactiveCommand<Unit, Unit> ZoomOutCommand   { get; }
    /// <summary>Reset zoom to 1.0 (native).</summary>
    public ReactiveCommand<Unit, Unit> ZoomResetCommand { get; }

    /// <summary>
    /// Walk the player from <see cref="ActiveNode"/> to the clicked target
    /// using <see cref="AutoMapperEngine.FindPath"/>. Each move is sent through
    /// <see cref="CommandEngine.ProcessInput"/> so aliases / triggers / paces
    /// still apply. No-op when there's no current node or no path.
    /// </summary>
    public ReactiveCommand<MapNode, Unit> GotoNodeCommand { get; }

    /// <summary>Left-click on a cross-zone (blue-border) room: switch the mapper
    /// to the connecting map named in the room's note, selecting the reciprocal
    /// border room there. Bound to <see cref="Controls.MapCanvas"/>'s
    /// CrossZoneClickedCommand.</summary>
    public ReactiveCommand<MapNode?, Unit> OpenCrossZoneCommand { get; }

    /// <summary>
    /// True while the user is BROWSING a zone their character isn't placed in
    /// (a manual dropdown pick or a cross-zone click that lands away from the
    /// character). While set, the auto-follow reload paths are suspended so
    /// live room events can't yank the view back — a running travel script
    /// generates a room change every few seconds, which made cross-zone clicks
    /// on Map998_Transports look completely dead (2026-08-04 live smoke: the
    /// click DID load the target map; auto-follow re-loaded Transports in the
    /// same beat). Cleared the moment the engine places the character in the
    /// browsed zone (walked into it, or the user re-picked the character's
    /// actual map and the room resolved).
    /// </summary>
    [Reactive] public bool BrowsingZone { get; private set; }

    // True while an ENGINE-driven zone switch (boundary-note follow /
    // room-search auto-load) is assigning SelectedZoneFile — distinguishes
    // those from USER picks so LoadSelectedZone knows which loads may enter
    // browse mode. Scoped set/finally around the assignment; the WhenAnyValue
    // subscription runs synchronously on the same thread.
    private bool _autoZoneSwitch;

    /// <summary>Toolbar "⌖ Return to Current Zone" — only visible while
    /// <see cref="BrowsingZone"/>. Releases the browse-hold and jumps the view
    /// back to the character's zone.</summary>
    public ReactiveCommand<Unit, Unit> ReturnToCurrentZoneCommand { get; }

    private void ReturnToCurrentZone()
    {
        if (_engine is null) return;
        BrowsingZone = false;
        LoadStatus = "Returning to your character's zone…";

        // Primary: jump straight back to the zone the character last MATCHED
        // in (tracked on every CurrentNodeChanged). Re-deriving the zone from
        // the live room can't handle exits-less rooms, and the auto-load
        // dedupe would swallow the retry anyway.
        if (!string.IsNullOrEmpty(_lastMatchedZoneFile) &&
            !string.Equals(_lastMatchedZoneFile, SelectedZoneFile, StringComparison.OrdinalIgnoreCase) &&
            AvailableZones.Contains(_lastMatchedZoneFile))
        {
            _autoZoneSwitch = true;   // returning-to-follow, not browsing
            try { SelectedZoneFile = _lastMatchedZoneFile; }
            finally { _autoZoneSwitch = false; }
            _engine.Recalculate();
            return;
        }

        // Fallback (character never matched this session, or we're already on
        // their zone): re-arm the auto-load dedupe and re-evaluate the live
        // room — a miss fires RoomNotFoundInZone whose auto-load (no longer
        // suspended) tries the server-id / fingerprint tiers, and reports
        // "No local zone contains …" when the room genuinely can't be placed.
        _lastAutoLoadAttempt = null;
        _engine.Recalculate();
    }

    // The zone file the character most recently MATCHED a room in — the
    // "home" that ⌖ Return to Current Zone restores. Distinct from
    // SelectedZoneFile, which follows whatever map is DISPLAYED (browsing
    // included) — conflating the two was the original return-button bug.
    private string? _lastMatchedZoneFile;

    // Server room id at the moment the browse-hold engaged; a room-change past
    // it releases the hold (browsing is stationary-only — see the
    // RoomNotFoundInZone handler).
    private string? _browseHoldRoomId;

    // True while LoadSelectedZone runs a USER-initiated load — mutes the
    // RoomNotFoundInZone artifact the load itself fires (see the handler).
    private bool _loadingZone;

    /// <summary>
    /// Send a non-compass move command (e.g. "go small alleyway", "climb
    /// trellis") via the command pipeline. Invoked when the user clicks a
    /// button in the Less Obvious Paths strip. CommandEngine handles aliases,
    /// scripts, and roundtime queueing exactly as if they had typed it.
    /// </summary>
    public ReactiveCommand<string, Unit> WalkLessObviousCommand { get; }

    /// <summary>
    /// Send a compass direction (e.g. "north", "northeast", "down") via the
    /// command pipeline. Invoked when the user clicks a button in the Obvious
    /// Exits strip — same code path as <see cref="WalkLessObviousCommand"/>;
    /// kept separate only so the two surfaces can use distinct command
    /// instances if we ever want different CanExecute gates (e.g. disable
    /// compass clicks during roundtime).
    /// </summary>
    public ReactiveCommand<string, Unit> WalkCompassCommand     { get; }

    /// <summary>
    /// Set by the main window VM at startup. Invoked when the user clicks
    /// "Pop out to window" / "Float Mapper Window". Left as a delegate (rather
    /// than an event) so wiring is a single assignment.
    /// </summary>
    public Action? FloatRequested { get; set; }

    private AutoMapperEngine?  _engine;
    private GenieCore?         _core;
    private Genie.Core.Diagnostics.LiveAudit? _audit;
    private MapZoneRepository? _zoneRepo;
    private ZoneRoomIndex?     _roomIndex;   // whole-Maps room index for cross-zone #goto (lazy)
    private IReadOnlyList<ZoneConnection>? _derivedConnections;  // cross-zone links derived from map notes (lazy)
    private CommandEngine?     _commands;
    private DisplaySettings?   _display;
    private bool               _suppressAutoLoad;
    private string?            _displayPath;

    /// <summary>
    /// Drives step-by-step auto-walk when the user picks "Go Here" on a
    /// map node. Null before <see cref="Attach"/> runs; non-null once
    /// the GenieCore is wired. Surface this on the panel so XAML can
    /// bind the "Walking to X — N rooms left" indicator to
    /// <c>AutoWalk.Current</c>. Reactive so those bindings re-resolve when
    /// Attach assigns it — a plain property left them stuck on the failed
    /// pre-attach resolution, which renders as a phantom walk strip (#165).
    /// </summary>
    [Reactive] public AutoWalkService? AutoWalk { get; private set; }

    /// <summary>Cached reference to the live SkillStore — used by
    /// <see cref="MaybeShowSkillsPrompt"/> to decide whether to surface
    /// the banner. Null before Attach.</summary>
    private Genie.Core.Skills.SkillStore? _skillStore;

    /// <summary>
    /// True when the "Fetch your skills?" banner should be visible above
    /// the map canvas. Becomes true when (1) we're connected, (2) a zone
    /// has loaded, (3) the live SkillStore has no rank data yet, and
    /// (4) the user hasn't ticked "Don't ask again." Auto-flips false
    /// when the SkillStore receives its first rank (skill `info` reply
    /// is arriving).
    /// </summary>
    [Reactive] public bool ShowSkillsPrompt { get; private set; }

    /// <summary>
    /// Sends <c>skills</c> through the command pipeline so DR returns
    /// the full skill component dump. The parser's
    /// <c>&lt;component id='exp X'&gt;</c> hook then fills the
    /// SkillStore. Surface this on the Mapper banner.
    /// </summary>
    public ReactiveCommand<Unit, Unit> FetchSkillsCommand { get; }

    /// <summary>
    /// Dismiss the prompt for this session only. Banner hides; will
    /// prompt again on next launch (unless DontAskAgain is also set).
    /// </summary>
    public ReactiveCommand<Unit, Unit> DismissSkillsPromptCommand { get; }

    /// <summary>
    /// Dismiss + persist "don't ask again" to DisplaySettings. Banner
    /// stays hidden permanently for this character.
    /// </summary>
    public ReactiveCommand<Unit, Unit> DontAskAboutSkillsCommand { get; }

    /// <summary>
    /// Raised when the user wants to open the Edit Exit dialog for a
    /// specific exit. The host (MainWindowViewModel) wires this to the
    /// <see cref="MainWindowViewModel.ShowEditExitDialog"/> Interaction.
    /// Done as an event rather than a Reactive command because the
    /// payload is (node, exit) tuples that don't compose cleanly with
    /// ReactiveCommand's single-T input.
    /// </summary>
    public event Action<MapNode, MapExit>? EditExitRequested;

    /// <summary>
    /// Public entry point used by the MapCanvas right-click handler —
    /// when the user picks "Edit Exit ▶ {verb}" the canvas calls this.
    /// We forward the event so the host can open the dialog; on save,
    /// the host persists the zone XML via SaveCurrentZone().
    /// </summary>
    public void RequestEditExit(MapNode node, MapExit exit)
        => EditExitRequested?.Invoke(node, exit);

    /// <summary>
    /// Re-evaluate whether the "Fetch your skills?" banner should be
    /// shown. Called on zone-load (we now have a useful map to walk)
    /// and whenever the user clicks Goto without skill data. Decision
    /// rule: show iff persistently-dismissed flag is false AND the
    /// SkillStore has no rank data yet AND we're actually connected
    /// (avoids prompting on dev-replay / pre-connect).
    /// </summary>
    private void MaybeShowSkillsPrompt(Genie.Core.GenieCore core)
    {
        if (_display?.SkillsPromptDismissed == true) return;
        if (_skillStore is null) return;
        if (_skillStore.Snapshot().Count > 0) return;
        // Don't prompt if not connected — no point sending `skills` if
        // we have no socket to send through.
        if (_commands is null) return;
        ShowSkillsPrompt = true;
    }

    /// <summary>
    /// Reactive command bound to <c>MapCanvas.EditExitCommand</c>. Takes
    /// a (MapNode, MapExit) tuple — the canvas builds the tuple when the
    /// user picks an exit from the right-click "Edit Exit ▶" submenu.
    /// Initialized in the constructor (not field init) so the closure
    /// can reference <see cref="RequestEditExit"/>.
    /// </summary>
    public ReactiveCommand<(MapNode node, MapExit exit), Unit> EditExitCommand { get; private set; } = null!;

    /// <summary>
    /// Persist the active zone to disk after an Edit Exit save. Called
    /// by the host's edit-exit dialog handler once the dialog returns
    /// "ok". Defensive guards so a failed edit doesn't clobber a zone
    /// the user didn't intend to write.
    /// </summary>
    public void SaveCurrentZone()
    {
        if (_engine is null || _zoneRepo is null) return;
        if (string.IsNullOrEmpty(SelectedZoneFile)) return;
        if (string.IsNullOrEmpty(MapsDirectory)) return;

        var path = Path.Combine(MapsDirectory, SelectedZoneFile + ".xml");
        try
        {
            _zoneRepo.Save(path, _engine.ActiveZone);
            _engine.MarkSaved();
            ZoneLastWriteTime = File.GetLastWriteTime(path);
            RefreshZoneAge();
            LoadStatus = "Zone saved.";
            RenderTick++;
        }
        catch (Exception ex)
        {
            LoadStatus = $"Save failed: {ex.Message}";
        }
    }

    // ── Server room ids for the map files (public #499) ─────────────────────

    /// <summary>
    /// <c>#mapper ids</c>: what the loaded map has on file and what is waiting;
    /// <c>#mapper ids save</c>: write the waiting ids into the local map files.
    /// </summary>
    public IReadOnlyList<string> IdsCommand(string arg)
    {
        if (_engine is null || _core is null) return new[] { "[mapper] Mapper not ready." };
        arg = (arg ?? "").Trim().ToLowerInvariant();
        if (arg == "save") return SaveLearnedIds(exceptFile: null);
        if (arg.Length > 0) return new[] { "[mapper] Usage: #mapper ids | #mapper ids save" };

        var zone   = _engine.ActiveZone;
        int onFile = zone.Nodes.Values.Count(n => !string.IsNullOrEmpty(n.ServerRoomId));
        var lines  = new List<string>
        {
            $"[mapper] {zone.Name}: {onFile} of {zone.Nodes.Count} rooms have a server room id on file.",
        };
        var pending = _core.MapIds.Pending;
        if (pending.Count == 0)
            lines.Add("[mapper] No new ids are waiting. They are collected as you walk through rooms the mapper is sure of.");
        else
        {
            lines.Add($"[mapper] {_core.MapIds.PendingCount} new id(s) waiting: " +
                      string.Join(", ", pending.Select(p => $"{p.File} ({p.Count})")) + ".");
            lines.Add(_core.Config.AutoMapperSaveIds
                ? "[mapper] They are written when you leave each map and at disconnect (#config automappersaveids), or now with #mapper ids save."
                : "[mapper] #mapper ids save writes them into your map files; #config automappersaveids on does it without asking.");
        }
        return lines;
    }

    /// <summary>The automappersaveids setting: write the ids of maps the
    /// character has left, or of every map at disconnect. Says so only when it
    /// wrote something or had to leave something out.</summary>
    private void AutoSaveLearnedIds(bool leavingOnly)
    {
        if (_core is null || _engine is null || !_core.Config.AutoMapperSaveIds) return;
        var here = leavingOnly ? _engine.ActiveZone.SourceFile : null;
        if (leavingOnly && here is null) return;
        if (!_core.MapIds.Pending.Any(p => !string.Equals(p.File, here, StringComparison.OrdinalIgnoreCase))) return;
        foreach (var line in SaveLearnedIds(here))
            _core.EchoMapperNotice(line);
    }

    private IReadOnlyList<string> SaveLearnedIds(string? exceptFile)
    {
        if (_core is null || _engine is null || _zoneRepo is null || string.IsNullOrEmpty(MapsDirectory))
            return new[] { "[mapper] Mapper not ready." };
        if (_core.MapIds.PendingCount == 0)
            return new[] { "[mapper] No new server room ids to save." };

        ServerRoomIdCollector.SaveResult result;
        try { result = _core.MapIds.Save(MapsDirectory, _zoneRepo, _engine.ActiveZone, exceptFile); }
        catch (Exception ex) { return new[] { $"[mapper] Saving room ids failed: {ex.Message}" }; }

        var lines = new List<string>();
        if (result.Written > 0)
        {
            lines.Add($"[mapper] Saved {result.Written} server room id(s) to {string.Join(", ", result.Files)}.");
            // The file under the loaded map changed without the map itself
            // being saved: keep its age line honest, and repaint.
            if (result.Files.Any(f => string.Equals(f, SelectedZoneFile, StringComparison.OrdinalIgnoreCase)))
            {
                try { ZoneLastWriteTime = File.GetLastWriteTime(Path.Combine(MapsDirectory, SelectedZoneFile + ".xml")); RefreshZoneAge(); }
                catch { /* the age line is cosmetic */ }
                RenderTick++;
            }
            // Other maps' rooms are found by these ids too.
            _ = RebuildServerIdIndexAsync();
        }
        else if (result.Notes.Count == 0)
            lines.Add("[mapper] No new server room ids to save.");
        foreach (var note in result.Notes) lines.Add("[mapper] " + note);
        return lines;
    }

    // ── #mapper subcommand helpers (#146) ────────────────────────────────────

    /// <summary>Reload the active zone from disk, discarding unsaved in-memory
    /// changes (<c>#mapper load</c>). Returns the zone display name, or null when
    /// nothing is loaded.</summary>
    public string? ReloadActiveZone()
    {
        if (string.IsNullOrEmpty(SelectedZoneFile)) return null;
        LoadSelectedZone(SelectedZoneFile);     // re-reads the file into the engine
        return ZoneName;
    }

    /// <summary>
    /// Second half of <c>#mapper reset</c> (Core has already re-resolved the room):
    /// reload the zone from disk so arcs lost in memory come back. In lookup-only
    /// mode this always happens, silently. With Record mode on it still happens
    /// when nothing is unsaved — a script's <c>#config automapper true</c> at
    /// launch used to block every reload for the whole session, so a zone that
    /// went stale after a ferry or portal never recovered and travel scripts
    /// looped for hours (uber.cmd / travel.cmd, Oct 2026) — and is refused only
    /// when the in-memory zone holds recorded or edited work a reload would lose.
    /// The refusal names the map and what is unsaved, and says the map was left
    /// where it is (public #401): a script that resets to find itself must not
    /// read it as a reload. A reload turns Record off, like any map load.
    /// Returns the line to echo, or null when there is nothing to say.
    /// </summary>
    public string? ReloadForReset()
    {
        if (_engine is null || string.IsNullOrEmpty(SelectedZoneFile)) return null;
        if (!_engine.IsEnabled) { ReloadActiveZone(); FindCharacterAfterReset(); return null; }
        if (IsZoneDirty || _engine.HasUnsavedChanges)
        {
            var n    = _engine.UnsavedChangeCount;
            var what = n > 0 ? $"{n} unsaved recorded change{(n == 1 ? "" : "s")}" : "unsaved edits";
            return $"[mapper] Record mode is on and '{ZoneName}' has {what} — not reloaded, and the map stays on '{ZoneName}'. " +
                   "To keep them: #mapper save, then #mapper reset. To drop them: #mapper load.";
        }
        var name = ReloadActiveZone();
        FindCharacterAfterReset();
        return $"[mapper] Reloaded {name} from disk (nothing unsaved to lose).";
    }

    /// <summary>
    /// <c>#mapper reset</c> also means "find me" (Genie 4 parity, public #459):
    /// when the map on screen is not the one the character is in, look for the
    /// zone that holds the current room and load it. The reload above counts as
    /// a load the user asked for, so it mutes the room miss and holds the view
    /// on the map being browsed; a typed reset must not be held back by either,
    /// nor by the "already tried this room" memory of the zone search.
    /// </summary>
    private void FindCharacterAfterReset()
    {
        if (_engine is null) return;
        if (_engine.CurrentNode is not null && !BrowsingZone) return;   // placed on this map

        BrowsingZone          = false;
        _browseHoldRoomId     = null;
        _engine.ViewIsBrowsing = false;
        _lastAutoLoadAttempt  = null;
        _audit?.Note("RESET", $"#mapper reset: character not on '{_engine.ActiveZone?.Name}' — looking for its zone");
        // Re-resolve with the hold gone: a miss now reaches OnRoomNotFoundInZone
        // and the zone search, and a match on this map places the character.
        _engine.Recalculate();
    }

    /// <summary>Clear the active zone's rooms + labels in memory, keeping its
    /// name/id (<c>#mapper clear</c>). Not written until <c>#mapper save</c>, so
    /// an accidental clear is recoverable with <c>#mapper load</c>.</summary>
    public void ClearActiveZone()
    {
        if (_engine is null) return;
        var cur = _engine.ActiveZone;
        _engine.LoadZone(new Genie.Core.Mapper.MapZone { Name = cur.Name, Genie4Id = cur.Genie4Id });
        LoadStatus = "Zone cleared (in memory — #mapper save to persist).";
        RenderTick++;
    }

    /// <summary>Switch the loaded zone to one whose file matches <paramref name="idOrName"/>
    /// (<c>#mapper zone &lt;id|name&gt;</c>) — exact filename first, then a
    /// case-insensitive contains. Returns false when nothing matches.</summary>
    public bool SwitchZone(string idOrName)
    {
        if (string.IsNullOrWhiteSpace(idOrName)) return false;
        var match = AvailableZones.FirstOrDefault(z => z.Equals(idOrName, StringComparison.OrdinalIgnoreCase))
                 ?? AvailableZones.FirstOrDefault(z => z.IndexOf(idOrName, StringComparison.OrdinalIgnoreCase) >= 0);
        if (match is null) return false;
        SelectedZoneFile = match;               // triggers LoadSelectedZone via WhenAnyValue
        return true;
    }

    /// <summary>
    /// server-room-id → zone-file (no extension). Populated in the background
    /// by <see cref="RebuildServerIdIndexAsync"/> after Attach and after every
    /// successful Update Maps run. Drives the auto-zone-detect behaviour that
    /// fires whenever the engine can't match the player's current room in the
    /// loaded zone (which is the default state at connect time).
    /// </summary>
    private volatile Dictionary<string, string> _serverIdToZoneFile =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// title+exits fingerprint → zone-file. Fallback index used when the
    /// server-id lookup misses — typically because the zone XMLs are imported
    /// from a Genie 4 install that predates the <c>server_id</c> attribute
    /// extension. Built from every node in every local zone, just like the
    /// engine's own internal fingerprint index but scoped across zones.
    /// </summary>
    private volatile Dictionary<string, string> _fingerprintToZoneFile =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Last cache key we attempted an auto-load for. Stops the engine's
    /// RoomNotFoundInZone events (which can fire on every room change while
    /// the wrong zone is loaded) from repeatedly trying to reload the same
    /// missing room. Composed of "id|fingerprint" so a change in either
    /// re-arms the attempt.
    /// </summary>
    private string? _lastAutoLoadAttempt;

    public MapperViewModel()
    {
        // EditExitCommand fans out to the EditExitRequested event so the
        // host can open the dialog (App layer owns dialog show; VM stays
        // UI-free). Initialised here (not field-init) so the closure can
        // see `this.RequestEditExit`.
        EditExitCommand = ReactiveCommand.Create<(MapNode node, MapExit exit), Unit>(tuple =>
        {
            RequestEditExit(tuple.node, tuple.exit);
            return Unit.Default;
        });

        // Wire the command's CanExecute to "not currently running AND have a
        // maps dir AND have a repo". The dir + repo are set by Attach(core).
        var canRun = this.WhenAnyValue(
            x => x.IsUpdating,
            x => x.MapsDirectory,
            x => x.HasZoneRepo,
            (busy, dir, hasRepo) => !busy && !string.IsNullOrWhiteSpace(dir) && hasRepo);

        UpdateMapsCommand = ReactiveCommand.CreateFromTask(UpdateMapsAsync, canRun);
        RepairMapsCommand = ReactiveCommand.CreateFromTask(() => UpdateMapsAsync(repair: true), canRun);

        // Surface failures as a user-visible status line instead of swallowing.
        UpdateMapsCommand.ThrownExceptions.Subscribe(ex =>
        {
            IsUpdating    = false;
            UpdateStatus  = "";
            UpdateSummary = $"Update failed: {ex.Message}";
            EchoUpdate($"Map update failed: {ex.Message}");
        });
        RepairMapsCommand.ThrownExceptions.Subscribe(ex =>
        {
            IsUpdating    = false;
            UpdateStatus  = "";
            UpdateSummary = $"Repair failed: {ex.Message}";
            EchoUpdate($"Map repair failed: {ex.Message}");
        });

        FloatCommand = ReactiveCommand.Create(() => FloatRequested?.Invoke());
        FloatCommand.ThrownExceptions.Subscribe(ex =>
        {
            UpdateSummary = $"Float failed: {ex.Message}";
            EchoUpdate($"Float failed: {ex.Message}");
        });

        // Lambdas wrapped to return Unit so the inferred command type is
        // ReactiveCommand<Unit, Unit> rather than <Unit, int>.
        LevelUpCommand   = ReactiveCommand.Create(() => { Level++; });
        LevelDownCommand = ReactiveCommand.Create(() => { Level--; });

        ZoomInCommand    = ReactiveCommand.Create(() => { ZoomLevel *= 1.2; });
        ZoomOutCommand   = ReactiveCommand.Create(() => { ZoomLevel /= 1.2; });
        ZoomResetCommand = ReactiveCommand.Create(() => { ZoomLevel  = 1.0; });

        // ── Editor commands ───────────────────────────────────────────────
        NewZoneCommand        = ReactiveCommand.Create(NewZone);
        SaveMapCommand        = ReactiveCommand.Create(SaveMap);
        RemoveSelectedCommand = ReactiveCommand.Create(RemoveSelected);
        ResetMapIdsCommand    = ReactiveCommand.Create(ResetMapIds);
        ApplyNodePropsCommand = ReactiveCommand.Create(ApplyNodeProps);
        NodeMovedCommand      = ReactiveCommand.Create<MapNode>(_ => { IsZoneDirty = true; RenderTick++; });
        RemoveNodeCommand     = ReactiveCommand.Create<MapNode>(RemoveNodeById);
        AddLabelCommand       = ReactiveCommand.Create<MapLabel?>(AddLabel);
        AddNodeCommand        = ReactiveCommand.Create<MapNode>(AddRoom);
        BeginLinkCommand      = ReactiveCommand.Create<MapNode?>(BeginLink);
        // The next room selected while a link is pending is its target.
        this.WhenAnyValue(x => x.SelectedNode).Subscribe(n =>
        {
            if (LinkSource is { } src && n is not null && n.Id != src.Id)
            {
                LinkSource = null;
                LinkRoomsRequested?.Invoke(src, n);
            }
        });
        RemoveLabelCommand    = ReactiveCommand.Create<MapLabel>(RemoveLabel);
        LabelMovedCommand     = ReactiveCommand.Create<MapLabel>(l =>
        {
            IsZoneDirty = true; RenderTick++;
            if (ReferenceEquals(l, SelectedLabel)) MirrorSelectedLabel();   // the position field follows the drag
        });
        ApplyLabelPropsCommand = ReactiveCommand.Create(ApplyLabelProps);

        foreach (var c in new IReactiveCommand[]
                 { NewZoneCommand, SaveMapCommand, RemoveSelectedCommand,
                   ResetMapIdsCommand, ApplyNodePropsCommand, NodeMovedCommand, RemoveNodeCommand,
                   AddLabelCommand, RemoveLabelCommand, LabelMovedCommand, ApplyLabelPropsCommand })
            c.ThrownExceptions.Subscribe(ex => LoadStatus = $"Editor error: {ex.Message}");

        // Mirror the selected node's fields into the editable Edit-Panel
        // properties whenever the selection changes (canvas sets SelectedNode
        // via its two-way binding).
        this.WhenAnyValue(x => x.SelectedNode).Subscribe(_ => MirrorSelectedNode());
        this.WhenAnyValue(x => x.SelectedLabel).Subscribe(_ => MirrorSelectedLabel());

        RefreshZonesCommand = ReactiveCommand.Create(RefreshAvailableZones);
        RefreshZonesCommand.ThrownExceptions.Subscribe(ex =>
            LoadStatus = $"Refresh failed: {ex.Message}");

        GotoNodeCommand = ReactiveCommand.Create<MapNode>(n => GotoNode(n));
        GotoNodeCommand.ThrownExceptions.Subscribe(ex =>
            LoadStatus = $"Goto failed: {ex.Message}");

        OpenCrossZoneCommand = ReactiveCommand.Create<MapNode?>(OpenCrossZone);
        OpenCrossZoneCommand.ThrownExceptions.Subscribe(ex =>
            LoadStatus = $"Zone switch failed: {ex.Message}");

        ReturnToCurrentZoneCommand = ReactiveCommand.Create(ReturnToCurrentZone);
        ReturnToCurrentZoneCommand.ThrownExceptions.Subscribe(ex =>
            LoadStatus = $"Return failed: {ex.Message}");

        // Mirror the browse-hold into the engine so Core consumers freeze
        // character-scoped globals ($zoneid/$roomid/…) while the view shows a
        // map the character isn't in — browsing must never rewrite script
        // state (2026-08-06: `#echo $zoneid` read 998 from the browsed
        // Transports map while the character stood in Dirge).
        this.WhenAnyValue(x => x.BrowsingZone)
            .Subscribe(b => { if (_engine is not null) _engine.ViewIsBrowsing = b; });

        // CanExecute: only when there's a current room AND a loaded zone
        // file. The button stays disabled when the user can't possibly
        // have anything useful to save.
        var canSaveNotes = this.WhenAnyValue(
            x => x.ActiveNode, x => x.SelectedZoneFile,
            (node, file) => node is not null && !string.IsNullOrEmpty(file));
        SaveNotesCommand = ReactiveCommand.Create(SaveNotes, canSaveNotes);
        SaveNotesCommand.ThrownExceptions.Subscribe(ex =>
            LoadStatus = $"Save notes failed: {ex.Message}");

        WalkLessObviousCommand = ReactiveCommand.Create<string>(cmd =>
        {
            if (string.IsNullOrWhiteSpace(cmd)) return;
            PostCommand(cmd);
        });
        WalkLessObviousCommand.ThrownExceptions.Subscribe(ex =>
            LoadStatus = $"Walk failed: {ex.Message}");

        WalkCompassCommand = ReactiveCommand.Create<string>(cmd =>
        {
            if (string.IsNullOrWhiteSpace(cmd)) return;
            PostCommand(cmd);
        });
        WalkCompassCommand.ThrownExceptions.Subscribe(ex =>
            LoadStatus = $"Walk failed: {ex.Message}");

        // ── Skills-prompt commands ────────────────────────────────────────
        // Created HERE (constructor), not in Attach(core). These properties are
        // not [Reactive], so assigning them in Attach — which runs AFTER the
        // Mapper banner's Command bindings have already evaluated — left the
        // bindings stuck on null and the three buttons permanently greyed out
        // (a null Command disables an Avalonia Button). The lambdas read
        // _commands / _display / _displayPath at click time (null-safe), exactly
        // like WalkCompassCommand above, so nothing here needs Attach to have run.
        // The skill-weighted pathfinder — and the Edit Exit dialog's Guild /
        // skill gating — work best with the character's guild, circle, and full
        // skill ranks. DR surfaces guild + circle via `info` and the complete
        // skill-rank set via `exp all`; rather than auto-firing on connect
        // (verb-spam), the banner asks the user once. (Wiring that decides WHEN
        // to show the banner stays in Attach, where `core` is available.)
        FetchSkillsCommand = ReactiveCommand.Create(() =>
        {
            PostCommand("info");      // guild + circle → class / level gating
            PostCommand("exp all");   // all skill ranks → skill gating
            ShowSkillsPrompt = false;   // hide immediately; data will arrive shortly
        });
        FetchSkillsCommand.ThrownExceptions.Subscribe(ex =>
            LoadStatus = $"Fetch skills failed: {ex.Message}");

        DismissSkillsPromptCommand = ReactiveCommand.Create(() =>
        {
            ShowSkillsPrompt = false;
        });

        DontAskAboutSkillsCommand = ReactiveCommand.Create(() =>
        {
            ShowSkillsPrompt = false;
            if (_display is not null)
            {
                _display.SkillsPromptDismissed = true;
                if (!string.IsNullOrEmpty(_displayPath))
                    _display.Save(_displayPath);
            }
        });

        // Auto-load the zone when the user picks one from the dropdown. Skip(1)
        // ignores the initial null emission; the _suppressAutoLoad guard lets
        // RefreshAvailableZones re-select a value (after a directory rescan)
        // without triggering a redundant reload.
        this.WhenAnyValue(x => x.SelectedZoneFile)
            .Skip(1)
            .Subscribe(LoadSelectedZone);

        // Re-sort the zone list when the user changes the sort dropdown, and
        // persist the choice. Skip(1) ignores the construction-time emission —
        // Attach() does the first RefreshAvailableZones, and AttachDisplay may
        // set this again from the stored value. RefreshAvailableZones preserves
        // the current selection, so re-sorting never unloads the active zone.
        this.WhenAnyValue(x => x.ZoneSortMode)
            .Skip(1)
            .Subscribe(_ =>
            {
                PersistZoneSort();
                RefreshAvailableZones();
            });

        // The status-bar location line OAPH (#66) is wired in AttachDisplay,
        // where the DisplaySettings are available — its Zone-name-vs-number mode
        // is a user setting (Display.ZoneRoomShowNumber).

        // Whenever the Maps directory changes, recompute the "git-managed"
        // hint. This is purely informational — Genie never runs git itself,
        // but showing the user that they're pointed at a working copy is a
        // small reassurance that their commits go where they expect.
        this.WhenAnyValue(x => x.MapsDirectory)
            .Subscribe(_ => RecomputeIsGitManaged());

        // The pickers (and #mapper color, and a layout) edit automapper.panel:
        // background = map background, colour = label text (public #406). The
        // preset is the one place the colour is kept; RefreshPalette brings the
        // change back into Palette.
        this.WhenAnyValue(x => x.MapBackground)
            .Skip(1)
            .Subscribe(c =>
            {
                if (_syncingColours || _presetStore is not { } store || c == Palette.Background) return;
                store.Set(Controls.MapPalette.PanelPreset, null, Controls.MapPalette.Hex(c));
            });
        this.WhenAnyValue(x => x.MapTextColor)
            .Skip(1)
            .Subscribe(c =>
            {
                if (_syncingColours || _presetStore is not { } store || c == Palette.Text) return;
                store.Set(Controls.MapPalette.PanelPreset, Controls.MapPalette.Hex(c), null);
            });

        // Any preset change (Presets tab, a reload, a character switch, the
        // pickers above) repaints the map. RulesChanged can fire off the UI thread.
        Highlighting.UserHighlights.RulesChanged += () => Dispatcher.UIThread.Post(RefreshPalette);
    }

    /// <summary>
    /// Hand the VM its persistent visual settings + the on-disk path. Called
    /// from <c>MainWindowViewModel</c> once <see cref="DisplaySettings"/> has
    /// loaded.
    /// </summary>
    public void AttachDisplay(DisplaySettings display, string displayPath)
    {
        _display     = display;
        _displayPath = displayPath;
        this.RaisePropertyChanged(nameof(ShowMapLegend));   // reflect the stored value (#157)
        this.RaisePropertyChanged(nameof(MapDetailsOnHover));   // … and the compact-map options (#450)
        this.RaisePropertyChanged(nameof(ShowMapToolbar));
        this.RaisePropertyChanged(nameof(ShowMapStatusStrip));
        this.RaisePropertyChanged(nameof(MapRightClickWalks));

        // Restore the zone-list sort order. Setting the property (when it
        // differs from the default) triggers the ctor subscription, which
        // re-sorts the list; PersistZoneSort is a no-op since the stored key
        // already matches.
        var sortIdx = Array.IndexOf(ZoneSortKeys, display.MapZoneSort);
        if (sortIdx >= 0) ZoneSortMode = ZoneSortLabels[sortIdx];

        // The map colours aren't kept here any more: they're the automapper.*
        // presets (public #406) — see PresetStore / MigrateLegacyColours.

        // Status-bar location line (#66). Zone field follows the user's
        // Zone-name-vs-number setting; Room is always $roomid (the mapper node
        // id), never the server $gameroomid. Wired here (not the constructor) so
        // it can react to the DisplaySettings toggle. Idempotent: the OAPH is
        // built once even if AttachDisplay is somehow called again.
        _locationDisplay ??= this
            .WhenAnyValue(x => x.CurrentZoneName, x => x.CurrentZoneId, x => x.CurrentRoomId)
            .CombineLatest(
                display.WhenAnyValue(d => d.ZoneRoomShowNumber),
                (parts, showNumber) =>
                {
                    var (name, zoneId, roomId) = parts;
                    var zone = showNumber ? zoneId : name;
                    return $"Zone: {zone}   Room: {roomId}";
                })
            .ToProperty(this, x => x.LocationDisplay);
    }

    private void RecomputeIsGitManaged()
    {
        IsGitManaged = !string.IsNullOrWhiteSpace(MapsDirectory) &&
                       Directory.Exists(Path.Combine(MapsDirectory, ".git"));
    }

    /// <summary>
    /// Re-read the two Mapper config keys — <c>automapper</c> (record mode) and
    /// <c>automapperalpha</c> (ghost-floor opacity) — into the live view state.
    /// Both raise <c>ConfigFieldUpdated.AutoMapper</c>, so one handler covers
    /// them; called from <see cref="Attach"/>'s subscription on every such
    /// notification (#274 / #275).
    /// <para>
    /// Safe against the write-back on <see cref="AutoCreateEnabled"/>: setting a
    /// reactive property to its current value raises nothing, and the write-back
    /// is itself change-guarded, so neither direction can re-enter the other.
    /// </para>
    /// </summary>
    private void SyncAutoMapperFromConfig()
    {
        if (_core is null) return;
        AutoMapperAlpha   = _core.Config.AutoMapperAlpha;
        AutoCreateEnabled = _core.Config.AutoMapperRecord;
        // Turning the mapper off (#401) stops room tracking, so a built-in walk
        // could no longer see its moves land; end it rather than leave it hanging.
        if (!_core.Config.AutoMapper && AutoWalk is { Current.State: Services.AutoWalkState.Active or Services.AutoWalkState.Paused })
            AutoWalk.Cancel("mapper disabled");
    }

    /// <summary>Map spoilers (public #254): whether search / objsearch / quick-send
    /// arcs are drawn and listed. Mirrors <c>#config showmapspoilers</c>.</summary>
    [Reactive] public bool ShowMapSpoilers { get; private set; } = true;

    /// <summary>Apply <c>#config showmapspoilers</c> / <c>avoidmapspoilers</c> — the
    /// canvas and Less Obvious Paths re-filter, and routing picks up the avoid flag.</summary>
    private void SyncSpoilersFromConfig()
    {
        if (_core is null) return;
        ShowMapSpoilers = _core.Config.ShowMapSpoilers;
        if (_engine is not null) _engine.AvoidSpoilerMoves = _core.Config.AvoidMapSpoilers;
        Refresh();
    }

    /// <summary>Route a walk/probe verb into the command pipeline on the game
    /// thread (#251). Falls back to the direct engine for a test harness that
    /// attached a CommandEngine without a core.</summary>
    private void PostCommand(string cmd)
    {
        if (_core is { } c) c.PostCommand(cmd);
        else _commands?.ProcessInput(cmd);
    }

    public void Attach(GenieCore core)
    {
        _core     = core;
        _engine   = core.AutoMapper;
        _zoneRepo = core.ZoneRepository;
        HasZoneRepo = _zoneRepo is not null;
        _commands = core.Commands;

        // Tee the auto-load diagnostic (LoadStatus) into the Live Audit log so a
        // zone-edge stall shows WHY ("No local zone contains…" / "Engine can't
        // match…") inline with the raw stream. Note() is a no-op when off.
        _audit = core.Audit;
        this.WhenAnyValue(x => x.LoadStatus)
            .Subscribe(s => { if (!string.IsNullOrEmpty(s)) _audit?.Note("MAP", s); });

        // Ghost-floor opacity for the multi-level map view (Genie 4 parity).
        AutoMapperAlpha = core.Config.AutoMapperAlpha;

        // Auto-walk runs through the same command pipeline as user input
        // (alias expansion / RT gating). The service owns the session
        // state machine + cancellation surfaces; we just hand it the
        // engine + the GenieCore for command dispatch.
        AutoWalk = new Services.AutoWalkService(core, _engine);

        // Cancel any in-flight walk on disconnect — per the compliance
        // review, we never auto-resume across sessions.
        core.ConnectionState
            .Where(s => s.Kind == Genie.Core.Events.ConnectionEventKind.Disconnected
                     || s.Kind == Genie.Core.Events.ConnectionEventKind.Error)
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(_ =>
            {
                AutoWalk.Cancel("connection lost");
                AutoSaveLearnedIds(leavingOnly: false);
            });

        // Server room ids for the map files (public #499). Subscribed after
        // the core's own handler, so the collector already holds the id. The
        // first id learned on a new map is the cue to write the last map's.
        _engine.ServerRoomIdLearned += (_, _, _) =>
            Dispatcher.UIThread.Post(() => AutoSaveLearnedIds(leavingOnly: true));

        // ── Skills prompt wiring ──────────────────────────────────────
        // The Fetch / Skip / Don't-ask commands themselves are created in the
        // constructor (so the banner's bindings resolve non-null at view-load
        // time — see the comment there). Here we only wire WHEN the banner
        // shows/hides, which needs `core`.

        // Show the prompt when a zone is first loaded AND we have no
        // skill data yet AND the user hasn't permanently dismissed it.
        // Re-evaluates whenever ActiveZone changes.
        this.WhenAnyValue(x => x.ActiveZone)
            .Where(z => z is not null)
            .Subscribe(_ => MaybeShowSkillsPrompt(core));

        // Hide the prompt the moment skill data starts arriving.
        core.State.LiveSkills.Changed += () =>
            Dispatcher.UIThread.Post(() => ShowSkillsPrompt = false);

        _skillStore = core.State.LiveSkills;

        Refresh();

        // Dispatch to UI thread — engine events can fire from the parser
        // observable's thread.
        _engine.CurrentNodeChanged += () => Dispatcher.UIThread.Post(() =>
        {
            // The engine may already have followed a boundary stub into the
            // next zone (#426); bring the view's zone up to date first, so the
            // bookkeeping below pairs the room with the zone it belongs to.
            ApplyEngineZoneFollow();
            Refresh();
            if (!BrowsingZone && _engine?.CurrentNode is { } here && !HasZoneNote(here) &&
                !string.IsNullOrEmpty(SelectedZoneFile))
                _lastGoodRoom = (SelectedZoneFile, here.Id);
            // Live Audit: log the mapper's resolved room/zone on EVERY room
            // change — including "(**)" rooms that carry no server id and so
            // produce no NAV line. This is what reveals a cross-zone stall
            // (the mapper staying on the old zone past a boundary).
            var n = _engine?.CurrentNode;
            _audit?.Note("ROOM",
                $"node={(n is null ? "LOST" : n.Id.ToString())} zone='{_engine?.ActiveZone?.Name}' title='{n?.Title}'");
            // While BROWSING, a node match usually means nothing about the
            // character: boundary stubs duplicate their room into the browsed
            // map, so the ANCHOR room "matching" must not release the hold,
            // must not overwrite the remembered home zone, and must not let
            // the engine follow the stub's note and drag the view around.
            // Release paths: the character MOVING (RoomNotFoundInZone sees a
            // new server room id), the ⌖ Return button, the user re-selecting
            // the home zone (LoadSelectedZone's identity check) — and, below,
            // a match on a DIFFERENT room than the hold anchor.
            if (BrowsingZone)
            {
                // A match on a NEW server room means the character is moving
                // AND the browsed zone resolves their rooms — it IS their
                // zone; adopt it. Without this, browsing the character's own
                // zone latched forever (rooms kept matching, so the
                // RoomNotFoundInZone release never fired) and the hold-gated
                // SyncMapperGlobals starved: $roomid/$zoneid read 0 all
                // session while this handler's ungated Refresh() kept the
                // status line tracking (Shroom's #226 live verify; travel.cmd
                // reads $roomid=0 and starts MOVERANDOM).
                if (Services.BrowseHoldPolicy.ShouldReleaseOnMatch(
                        n is not null, _engine?.CurrentServerRoomId, _browseHoldRoomId))
                {
                    BrowsingZone = false;   // reactive mirror clears engine.ViewIsBrowsing
                    _audit?.Note("ROOM", "browse-hold released — new room matched in the browsed zone; adopting it as the character's zone");
                    _lastMatchedZoneFile = SelectedZoneFile;
                    // The match that proved residency ran under the hold, so
                    // the globals sync skipped it. Re-resolve with the hold
                    // off; the recalc re-enters this handler (posted) with
                    // BrowsingZone false and syncs $roomid/$zoneid normally.
                    _engine?.Recalculate();
                }
                return;
            }

            // Remember the zone the character last MATCHED in — this is what
            // "⌖ Return to Current Zone" jumps back to. Derivation-by-rematch
            // alone can't do it: an exits-less room ("Obvious exits: none",
            // e.g. Dirge's Temple Courtyard) has a fingerprint too weak for
            // the auto-load index (2026-08-06 smoke).
            if (n is not null) _lastMatchedZoneFile = SelectedZoneFile;
            // Boundary stubs are followed by the engine itself, in the same
            // room update (see LoadLinkedZoneForEngine / #426).
        });
        _engine.MapChanged         += () => Dispatcher.UIThread.Post(Refresh);
        // #251: the engine fires this on the game thread; the handler mutates
        // VM state (BrowsingZone, LoadStatus) and drives zone loads, so marshal
        // the whole body to the UI thread — same as MapChanged above.
        _engine.ForeignRoomProbe = IsRoomInAnotherZone;
        // #426: the engine follows a boundary stub's note on the game thread,
        // in the same room update, so $zoneid is right before scripts react.
        _engine.LinkedZoneLoader    = LoadLinkedZoneForEngine;
        _engine.LinkedZoneFollowing += OnEngineFollowingZone;
        _engine.RoomNotFoundInZone += (serverId, title, exits) =>
            Dispatcher.UIThread.Post(() => OnRoomNotFoundInZone(serverId, title, exits));
        // Several rooms on this map fit the live room equally (public #407): the
        // engine leaves the position unknown rather than guess. Say so — there
        // is no zone to look for, the room is here.
        _engine.RoomAmbiguousInZone += (title, ids) =>
            Dispatcher.UIThread.Post(() =>
            {
                if (_loadingZone) return;
                _audit?.Note("AMBIGUOUS", $"\"{title}\" fits {ids.Count} rooms in '{_engine?.ActiveZone?.Name}' — position unknown");
                LoadStatus = $"\"{title}\" matches {ids.Count} rooms on this map " +
                             $"(#{string.Join(", #", ids.Take(6))}{(ids.Count > 6 ? ", …" : "")}) — position unknown until the next room.";
            });
        // Record mode ⇄ the `automapper` config key. The SAVED preference picks
        // the starting mode — seeding from the engine's own default (always
        // false) left the key inert: a profile with automapper=True still began
        // every session in lookup-only mode, and `#mapper record on` echoed a
        // state change that never reached the engine (#274). Push the seed into
        // the engine explicitly; the subscription skips the initial emission.
        AutoCreateEnabled = core.Config.AutoMapperRecord;
        _engine.IsEnabled = core.Config.AutoMapperRecord;
        this.WhenAnyValue(x => x.AutoCreateEnabled)
            .Skip(1)   // ignore the initial emission; engine already matches
            .Subscribe(v =>
            {
                if (_engine is not null) _engine.IsEnabled = v;
                // Write back so the ⏺ Record toolbar toggle and the Maps-menu
                // checkbox persist, like `#mapper record` already did. Guarded
                // on an actual change so this and the ConfigChanged handler
                // below can't bounce a value between each other.
                if (_core is not null && _core.Config.AutoMapperRecord != v)
                    _core.Config.SetSetting("automapperrecord", v.ToString(), showException: false);
            });

        // Allow-duplicate mirror (Genie 4 parity) — same pattern. No config key
        // backs this one, so it stays session-only (Genie 4 behaviour).
        AllowDuplicate = _engine.AllowDuplicateRooms;
        this.WhenAnyValue(x => x.AllowDuplicate)
            .Skip(1)
            .Subscribe(v => { if (_engine is not null) _engine.AllowDuplicateRooms = v; });

        // Follow later config writes from ANY source — `#config automapper` /
        // `#mapper record`, Maps ▸ AutoMapper Settings, Configuration ▸ Mapper,
        // settings.cfg loads at connect. Both `automapper` and `automapperalpha`
        // raise ConfigFieldUpdated.AutoMapper, and nothing had ever subscribed:
        // the dialog's ghost-floor slider persisted its value but didn't repaint
        // until the next core build (#275). SetSetting can run off the UI thread
        // (scripts), hence the main-thread hop.
        Observable.FromEvent<Action<Genie.Core.Config.ConfigFieldUpdated>, Genie.Core.Config.ConfigFieldUpdated>(
                h => core.Config.ConfigChanged += h,
                h => core.Config.ConfigChanged -= h)
            .Where(f => f == Genie.Core.Config.ConfigFieldUpdated.AutoMapper)
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(_ => SyncAutoMapperFromConfig());

        // #254: map-spoiler settings, from any source, applied live.
        Observable.FromEvent<Action<Genie.Core.Config.ConfigFieldUpdated>, Genie.Core.Config.ConfigFieldUpdated>(
                h => core.Config.ConfigChanged += h,
                h => core.Config.ConfigChanged -= h)
            .Where(f => f == Genie.Core.Config.ConfigFieldUpdated.MapSpoilers)
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(_ => SyncSpoilersFromConfig());
        SyncSpoilersFromConfig();

        RefreshAvailableZones();

        // Build the server-id → zone-file index in the background. Reading
        // and JSON-parsing every zone file is non-trivial, so don't block
        // the UI thread — auto-detect will simply skip until the index lands.
        _ = RebuildServerIdIndexAsync();
    }

    /// <summary>True when the zone index says a zone OTHER than the loaded one
    /// contains this room (server id first, then title+exits fingerprint) —
    /// the engine's record-mode teleport gate (<c>go moongate</c>).</summary>
    private bool IsRoomInAnotherZone(string serverRoomId, string title, IReadOnlyCollection<string> exits)
    {
        string? file = null;
        if (!string.IsNullOrEmpty(serverRoomId) && _serverIdToZoneFile.TryGetValue(serverRoomId, out var idHit))
            file = idHit;
        else if (_fingerprintToZoneFile.TryGetValue(MapFingerprint.Compute(title, exits), out var fpHit))
            file = fpHit;
        return file is not null
            && !string.Equals(file, SelectedZoneFile, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Engine can't place the current room in the loaded zone — decide
    /// whether to auto-load a zone for it. Runs on the UI thread (posted from
    /// the RoomNotFoundInZone subscription in <see cref="Attach"/>).</summary>
    private void OnRoomNotFoundInZone(string serverId, string title, IReadOnlyCollection<string> exits)
    {
        // A user-initiated zone load is IN PROGRESS: this miss is an
        // artifact of loading a map the character isn't in, not of the
        // character moving. Acting on it here (the by-title boundary-stub
        // follow especially) snapped a fresh browse straight back to the
        // character's map before the browse-hold even engaged.
        if (_loadingZone) return;

        // Browse-hold: the user is deliberately looking at a different map.
        // Every live room event fires this handler while the loaded zone
        // doesn't contain the character (a moving ferry fires one every few
        // seconds), and the auto-load below would instantly yank the view
        // back — which made cross-zone clicks look dead during travel
        // (2026-08-04 smoke). Suspend following until the character shows
        // up in the browsed zone or the user returns to their map.
        if (BrowsingZone)
        {
            // Release the hold the moment the CHARACTER MOVES: the engine
            // can only match rooms in the loaded zone, so keeping the
            // suppression up while the character travels starves tracking
            // completely — no auto-load, no match, $zoneid frozen stale,
            // and travel.cmd's $roomid=0 branch starts MOVERANDOM
            // (2026-08-06 ferry ping-pong). Browsing is a STATIONARY
            // inspection mode; a new server room id means the character is
            // going places, so follow them again.
            if (!string.Equals(serverId, _browseHoldRoomId, StringComparison.OrdinalIgnoreCase))
            {
                BrowsingZone = false;
                _audit?.Note("MISS", "browse-hold released — character moved; resuming auto-follow");
                // fall through to the normal auto-load below
            }
            else
            {
                _audit?.Note("MISS", $"\"{title}\" not in browsed zone '{_engine?.ActiveZone?.Name}' — auto-load suspended (browsing)");
                return;
            }
        }
        _audit?.Note("MISS", $"engine can't place \"{title}\" in '{_engine?.ActiveZone?.Name}' → trying auto-load");
        // First: a boundary stub in THIS zone with this title may name the
        // destination zone (the map's own cross-zone link) — definitive, no
        // fingerprint ambiguity. Fall back to the server-id/fingerprint
        // auto-detect only if there's no such note.
        if (TryFollowZoneNoteByTitle(title)) return;
        TryAutoLoadZoneFor(serverId, title, exits);
    }

    /// <summary>
    /// Cross-zone transition via a boundary room's map note. Genie 4 maps
    /// annotate a shared boundary room with the adjacent zone file it belongs
    /// to, e.g. <c>note="Map7_Northern_Trade_Road.xml|NE Gate|NTR"</c>. When the
    /// mapper lands on such a node, switch to that zone — the same room is a
    /// full node there (with the real forward exits), so <c>$zoneid</c> advances
    /// and a <c>$zoneid</c>-driven script (travel.cmd) can continue across the
    /// boundary. This is the disambiguation a room shared by several maps needs:
    /// the map data itself names the destination zone, removing the ambiguity
    /// that title/fingerprint matching can't resolve.
    /// <para>
    /// #426: the switch happens inside the engine, on the game thread, in the
    /// same room update that landed on the stub — so <c>$zoneid</c> and
    /// <c>$roomid</c> already name the new zone when a script reacts to the
    /// arrival. (Switching here on the UI thread, after the room update, let
    /// travel.cmd / uber.cmd read the old zone and send a second #goto for it.)
    /// This loader runs on the game thread: it touches only the repository, the
    /// maps directory and thread-safe fields, never view state.
    /// </para>
    /// </summary>
    private MapZone? LoadLinkedZoneForEngine(string file)
    {
        // Already on it — also stops re-switch flapping.
        if (string.Equals(file, _engineZoneFile, StringComparison.OrdinalIgnoreCase)) return null;
        var repo = _zoneRepo;
        var dir  = MapsDirectory;
        if (repo is null || string.IsNullOrEmpty(dir)) return null;

        var zone = repo.Load(Path.Combine(dir, file + ".xml"));
        if (zone is null)
            _audit?.Note("XZONE", $"boundary note → '{file}' but that zone isn't available");
        return zone;
    }

    /// <summary>Game thread: the engine is about to load <paramref name="zone"/>
    /// for a boundary stub. Remember it and let the view catch up on the UI
    /// thread (it must not load the file again — the engine already has it).</summary>
    private void OnEngineFollowingZone(string file, MapZone zone)
    {
        _audit?.Note("XZONE", $"boundary note: switching '{_engineZoneFile}' → '{file}'");
        _engineZoneFile = file;
        Volatile.Write(ref _pendingEngineFollow, new EngineZoneFollow(file, zone));
        Dispatcher.UIThread.Post(ApplyEngineZoneFollow);
    }

    private sealed record EngineZoneFollow(string File, MapZone Zone);

    // Set on the game thread by OnEngineFollowingZone, taken on the UI thread.
    private EngineZoneFollow? _pendingEngineFollow;

    // The zone file the ENGINE has loaded (read on the game thread by the loader).
    private volatile string? _engineZoneFile;

    // The zone LoadSelectedZone should show without loading it into the engine
    // (the engine already switched to it — see ApplyEngineZoneFollow).
    private EngineZoneFollow? _engineLoadedZone;

    /// <summary>UI thread: point the view at the zone the engine followed into.
    /// Runs the normal zone-change bookkeeping (portal origins, file age, status)
    /// through LoadSelectedZone, which skips the engine load for it.</summary>
    private void ApplyEngineZoneFollow()
    {
        var follow = Interlocked.Exchange(ref _pendingEngineFollow, null);
        if (follow is null) return;
        if (string.Equals(follow.File, SelectedZoneFile, StringComparison.OrdinalIgnoreCase)) return;

        _engineLoadedZone = follow;
        _followingEngine  = true;
        _autoZoneSwitch   = true;
        try { SelectedZoneFile = follow.File; }
        finally
        {
            _autoZoneSwitch   = false;
            _followingEngine  = false;
            _engineLoadedZone = null;
        }
        if (_engine?.CurrentNode is not null) _lastMatchedZoneFile = follow.File;
    }

    // True while a zone switch runs on behalf of the ENGINE (character
    // movement) rather than a user action — see BrowsingZone.
    private bool _followingEngine;

    /// <summary>Switch zones if <paramref name="node"/>'s note names an adjacent
    /// zone file (and we're not already on it). Returns true when the note was
    /// handled (switched, or already on the noted zone) so callers can stop.</summary>
    private bool FollowZoneNote(MapNode? node)
    {
        if (node is null || string.IsNullOrEmpty(node.Notes)) return false;

        foreach (var token in node.Notes.Split('|'))
        {
            var t = token.Trim();
            if (!t.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;

            var basename = Path.GetFileNameWithoutExtension(t);
            // Already on it — handled (also stops re-switch flapping).
            if (string.Equals(basename, SelectedZoneFile, StringComparison.OrdinalIgnoreCase))
                return true;
            if (!AvailableZones.Contains(basename))
            {
                _audit?.Note("XZONE", $"boundary note → '{basename}' but that zone isn't available");
                return false;
            }

            _audit?.Note("XZONE", $"boundary note: switching '{SelectedZoneFile}' → '{basename}'");
            // Setting this triggers WhenAnyValue → LoadSelectedZone → engine
            // LoadZone + Recalculate, which re-resolves the current room in the
            // new zone. The re-resolved node is the room's home node and won't
            // carry a .xml note, so this fires once, not in a loop.
            // NOTE: the cross-zone CLICK reuses this path, so the auto flag is
            // only held when the ENGINE drove the switch (see MaybeFollowZoneNote
            // caller); OpenCrossZone is a user action and must be allowed to
            // enter browse mode via LoadSelectedZone's detection.
            _autoZoneSwitch = _followingEngine;
            try { SelectedZoneFile = basename; }
            finally { _autoZoneSwitch = false; }
            return true;
        }
        return false;
    }

    /// <summary>
    /// Left-click on a cross-zone room (blue border) in the map view: open the
    /// connecting map (smoke 2026-08-03, task #2). Reuses
    /// <see cref="FollowZoneNote"/>'s note-parse/availability/switch, then
    /// selects the reciprocal border room in the freshly-loaded zone — the node
    /// whose note points back at the zone we came from — so the eye lands on
    /// the connection point instead of an unanchored map. No reciprocal note
    /// (one-way annotation) just leaves the selection cleared by the load.
    /// </summary>
    private void OpenCrossZone(MapNode? node)
    {
        if (node is null) return;
        var from = SelectedZoneFile;
        if (!FollowZoneNote(node))
        {
            // Say WHY nothing happened — the availability miss inside
            // FollowZoneNote is audit-only, which made a failed click read as
            // a dead feature (2026-08-04 live smoke on Map998_Transports).
            var target = node.Notes?.Split('|')
                .Select(t => t.Trim())
                .FirstOrDefault(t => t.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
            LoadStatus = target is null
                ? $"Room {node.Id} carries no linked-map note."
                : $"Linked map '{Path.GetFileNameWithoutExtension(target)}' isn't in the zone list.";
            return;
        }
        if (string.IsNullOrEmpty(from) || _engine?.ActiveZone?.Nodes is null)
            return;
        var back = from + ".xml";
        foreach (var n in _engine.ActiveZone.Nodes.Values)
            if (n.Notes.Contains(back, StringComparison.OrdinalIgnoreCase))
            {
                SelectedNode = n;
                break;
            }
    }

    /// <summary>MISS path: the engine couldn't place the live room in the active
    /// zone, but the active zone may still hold a boundary STUB node with this
    /// title whose note names the destination zone — follow it. Covers the case
    /// where you walk through a gate normally (no graph-walk match) rather than
    /// arriving at the boundary stub via an in-zone arc.</summary>
    private bool TryFollowZoneNoteByTitle(string title)
    {
        if (_engine?.ActiveZone?.Nodes is null || string.IsNullOrWhiteSpace(title)) return false;
        _followingEngine = true;
        try
        {
            foreach (var node in _engine.ActiveZone.Nodes.Values)
                if (string.Equals(node.Title, title, StringComparison.OrdinalIgnoreCase) && FollowZoneNote(node))
                    return true;
        }
        finally { _followingEngine = false; }
        return false;
    }

    /// <summary>
    /// Engine fired RoomNotFoundInZone — try to figure out which zone file
    /// contains that room and load it automatically. Tries in order:
    /// <list type="number">
    ///   <item><b>Server room id</b> — definitive but only works when the
    ///         local zones carry <c>server_id</c> attributes. Empty for any
    ///         zone freshly imported from a Genie 4 install.</item>
    ///   <item><b>Title + exits fingerprint</b> — fallback that works on
    ///         every zone since it just uses fields the engine already has.
    ///         Strong enough to disambiguate most rooms; rare collisions
    ///         (e.g. two zones with a "Town Square North" pointing the same
    ///         compass directions) will pick whichever zone the indexer
    ///         encountered first.</item>
    /// </list>
    /// Runs on the parser thread; the actual zone load is dispatched to the
    /// UI thread so the reactive properties update safely.
    /// </summary>
    /// <summary>
    /// #391: when no map could place the room but the loaded map has a room
    /// like it (the same server room id or title), say in the game window how
    /// they differ, so a map author can fix the file. Silent for a room the
    /// map simply doesn't have. Once per room: the caller is deduplicated.
    /// </summary>
    private void EchoMissDetail()
    {
        if (_engine?.DescribeMiss() is { } detail)
            _core?.EchoMapperNotice(detail);
    }

    private void TryAutoLoadZoneFor(string serverRoomId, string title, IReadOnlyCollection<string> exits)
    {
        var fingerprint = MapFingerprint.Compute(title, exits);
        var exitList    = exits.Count == 0 ? "(none)" : string.Join(", ", exits);

        if (_serverIdToZoneFile.Count == 0 && _fingerprintToZoneFile.Count == 0)
        {
            // Indexes haven't built yet — surface that so the user knows
            // the lookup wasn't silently skipped; subsequent room changes
            // will retry once the background scan completes.
            Dispatcher.UIThread.Post(() =>
                LoadStatus = $"Waiting for zone index (room: '{title}', exits: {exitList}).");
            return;
        }

        // Compose a dedupe key from BOTH inputs — we want a new id OR a
        // new fingerprint to re-arm the attempt, but the same room (same
        // id+fingerprint) firing every state-change should be silenced.
        var attemptKey  = $"{serverRoomId}|{fingerprint}";
        if (string.Equals(_lastAutoLoadAttempt, attemptKey, StringComparison.OrdinalIgnoreCase))
            return;
        _lastAutoLoadAttempt = attemptKey;

        // (1) Definitive: server room id from <nav rm="..."/>
        string? zoneFile = null;
        string  reason   = "";
        if (!string.IsNullOrEmpty(serverRoomId) &&
            _serverIdToZoneFile.TryGetValue(serverRoomId, out var idHit))
        {
            zoneFile = idHit;
            reason   = $"server room {serverRoomId}";
        }
        // (2) Fallback: title + exits fingerprint
        else if (_fingerprintToZoneFile.TryGetValue(fingerprint, out var fpHit))
        {
            zoneFile = fpHit;
            reason   = $"room title \"{title}\"";
        }

        if (zoneFile is null)
        {
            // Index didn't have this room. Always surface so the user (and
            // we while debugging) can see what fingerprint failed — gating
            // this on "zone ever loaded" hid the most common failure case
            // (first connect, no zone yet).
            var idHint = string.IsNullOrEmpty(serverRoomId) ? "" : $" [server {serverRoomId}]";
            var diag   = $"No local zone contains \"{title}\" with exits {exitList}{idHint}.";
            Dispatcher.UIThread.Post(() =>
            {
                // Record mode deferred this room pending our answer (the
                // teleport gate — the arrival had no walk evidence). No zone
                // claims it, so it really is uncharted: record it here after
                // all, as an orphan node. Recording stays hands-off — no
                // toggle needed for teleport travel through mapped areas, and
                // virgin territory reached by teleport still charts.
                if (AutoCreateEnabled && _engine is not null && _engine.RecordDeferredRoom())
                    LoadStatus = $"No local zone contains \"{title}\" — recorded it in '{ZoneName}' (teleport arrival).";
                else
                {
                    LoadStatus = diag;
                    EchoMissDetail();
                }
            });
            return;
        }

        // Genie 4 parity: keep the GLOBAL room search (above) from selecting the
        // transient-transport map (id 998, the community "Transports" —
        // ferries/gondolas/barges). Correction (verified vs G4 source, 2026-08-06):
        // G4 DOES enter Transports aboard a ferry — a bank-zone deck room carries an
        // authored .xml boundary note and G4 follows it (IsLabelFile =
        // Note.Contains(".xml")), sitting on $zoneid=998 for the crossing; G5's
        // FollowZoneNote matches that and is intentionally NOT guarded. What G4
        // lacks is THIS global cross-map search, which on a match miss could snap
        // the active zone to Map998 (or a wrong 998 room) in cases G4 never would.
        // Skipping it here keeps G5's 998-entry authored-note-driven, like G4. It
        // does NOT keep $zoneid on the bank zone (the earlier belief that it did was
        // wrong); whether this guard is what travel.cmd actually needs is still open
        // pending a `#script debug travel` trace.
        if (AutoMapperEngine.IsTransientTransportZone(zoneFile))
        {
            Dispatcher.UIThread.Post(() =>
                LoadStatus = $"Aboard a transport ('{zoneFile}') — keeping zone '{SelectedZoneFile}' (Genie 4 parity).");
            return;
        }

        // Already loaded the right zone but the engine still doesn't match? Don't
        // re-trigger LoadZone (would wipe CurrentNode and loop). Surface this as
        // a diagnostic instead — the room is supposedly in this zone but the
        // engine can't match it, so title/exits parsing or fingerprint encoding
        // has drifted.
        if (string.Equals(SelectedZoneFile, zoneFile, StringComparison.OrdinalIgnoreCase))
        {
            var diag = $"Engine can't match \"{title}\" (exits: {exitList}) in '{zoneFile}'.";
            Dispatcher.UIThread.Post(() =>
            {
                // Same drift case, record-mode flavour: the index says this
                // zone should contain the room but the engine can't match it
                // (stale map, edited titles). If record mode deferred the room
                // (teleport arrival), recording a fresh node is what record
                // mode is for — the srv-veto keeps a later fresh nav from
                // collapsing it into the wrong old node.
                if (AutoCreateEnabled && _engine is not null && _engine.RecordDeferredRoom())
                    LoadStatus = $"\"{title}\" wasn't matched in '{zoneFile}' — recorded it as a new room.";
                else
                {
                    LoadStatus = diag;
                    EchoMissDetail();
                }
            });
            return;
        }

        var pickedZone   = zoneFile;
        var pickedReason = reason;
        Dispatcher.UIThread.Post(() =>
        {
            LoadStatus = $"Auto-detected zone '{pickedZone}' from {pickedReason}.";
            // Setting this triggers WhenAnyValue → LoadSelectedZone → engine.LoadZone,
            // which calls Recalculate() so the player's current room matches.
            // Auto flag: this is the ENGINE following the character, never a
            // browse (see BrowsingZone).
            _autoZoneSwitch = true;
            try { SelectedZoneFile = pickedZone; }
            finally { _autoZoneSwitch = false; }
        });
    }

    /// <summary>
    /// Called by the main window VM after the user picks a new Maps directory.
    /// Re-scans the dropdown list and rebuilds the auto-detect server-id index
    /// in the background — both are needed to keep "Auto-detect zone from
    /// server room id" responsive against the new location.
    /// </summary>
    public void OnMapsDirectoryChanged()
    {
        RefreshAvailableZones();
        _lastAutoLoadAttempt = null;
        ZoneIndexTask = RebuildServerIdIndexAsync();
    }

    /// <summary>The latest background build of the room-to-zone index.</summary>
    internal Task ZoneIndexTask { get; private set; } = Task.CompletedTask;

    private async Task RebuildServerIdIndexAsync()
    {
        if (_zoneRepo is null || string.IsNullOrWhiteSpace(MapsDirectory) || !Directory.Exists(MapsDirectory))
            return;

        var repo = _zoneRepo;
        var dir  = MapsDirectory;

        Dictionary<string, string> idIndex, fpIndex;
        var skipped = new List<(string Path, string Error)>();
        try
        {
        (idIndex, fpIndex) = await Task.Run(() =>
        {
            var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var fps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // Genie 4 XML is the on-disk format — see MapZoneRepository.
            foreach (var file in Directory.GetFiles(dir, "*.xml"))
            {
                // #391: a file that can't be read is reported, not dropped silently.
                var zone = repo.Load(file, out var loadError);
                if (zone is null)
                {
                    if (loadError is not null) skipped.Add((file, loadError));
                    continue;
                }

                var fname = Path.GetFileNameWithoutExtension(file);
                foreach (var node in zone.Nodes.Values)
                {
                    if (!string.IsNullOrEmpty(node.ServerRoomId))
                        ids.TryAdd(node.ServerRoomId, fname);
                    // Title+exits fingerprint — fallback for old maps that
                    // don't yet have server_id attributes. Skips nodes with
                    // no title (rare; would collide as the empty fingerprint).
                    if (!string.IsNullOrWhiteSpace(node.Title))
                    {
                        var fp = MapFingerprint.Compute(node.Title, node.Exits);
                        fps.TryAdd(fp, fname);
                    }
                }
            }
            return (ids, fps);
        });
        }
        catch (Exception ex)
        {
            // Fire-and-forget caller: without this a failed scan left the
            // indexes empty and the status stuck on "Waiting for zone index".
            Genie.App.Diagnostics.ErrorLog.Log("MapperZoneIndex", ex);
            Dispatcher.UIThread.Post(() =>
                LoadStatus = $"Zone index build failed: {ex.Message}");
            return;
        }

        _serverIdToZoneFile    = idIndex;
        _fingerprintToZoneFile = fpIndex;
        _lastAutoLoadAttempt   = null;   // allow re-evaluation against the new indexes

        // Surface a one-liner so the user knows auto-detect is armed.
        // Useful for debugging when the index unexpectedly has 0 entries
        // (Maps dir empty, all XMLs malformed, etc.).
        Dispatcher.UIThread.Post(() =>
        {
            LoadStatus = $"Indexed for auto-detect: {fpIndex.Count} fingerprints, {idIndex.Count} server ids." +
                         (skipped.Count > 0 ? $" {skipped.Count} file(s) skipped (see the game window)." : "");
            // #391: one line per unreadable map file, with the reason (for bad
            // XML, the line and position), as Genie 4 did.
            foreach (var (file, error) in skipped)
                _core?.EchoMapperNotice(MapZoneRepository.SkippedLine(file, error));

            // This index build races the very first room event on connect:
            // Attach() kicks off both the engine's state subscription and
            // this scan in the same breath, and reading + parsing every zone
            // XML in the Maps directory is "non-trivial" (see the comment at
            // the call site). If the room arrives first, TryAutoLoadZoneFor
            // bails out with "Waiting for zone index" — but the engine has
            // already cached that room's title/exits/desc as "last seen", so
            // its own change-detection swallows every later re-check of the
            // SAME room. Nothing then retries the lookup until the player
            // physically moves to a new room (new title/exits), which is
            // exactly the reported symptom: first connection can't find the
            // map, but moving after a manual pick works fine. Force one
            // re-resolution now that the index is actually populated — but
            // only when the character hasn't been placed anywhere yet, so an
            // already-matched room isn't re-evaluated on every index rebuild
            // (e.g. from a Maps-directory change mid-session).
            if (_engine is { CurrentNode: null })
                _engine.Recalculate();
        });
    }

    private void Refresh()
    {
        if (_engine is null) return;

        ZoneName  = string.IsNullOrEmpty(_engine.ActiveZone.Name)
            ? "(unsaved)" : _engine.ActiveZone.Name;
        RoomCount = _engine.ActiveZone.Nodes.Count;

        // Mapper $roomid (#66) — the current node's id (what scripts/#goto use),
        // "0" off-map. Matches the $roomid script variable exactly, NOT the
        // server's $gameroomid.
        //
        // Held while the user is browsing another map (#273). These three are
        // documented as mirrors of $roomid / $zoneid and they feed the
        // status-bar location line, so they have to answer the same question
        // those variables do — "where is my character" — not "which map am I
        // looking at". GenieCore.SyncMapperGlobals bails on the identical flag
        // for the identical reason (GenieCore.cs:1978); this subscriber to the
        // same CurrentNodeChanged event simply never got the guard, so during
        // any legitimate browse the status bar and #goto disagreed, with
        // nothing on screen saying the view was held.
        //
        // Everything else here — ZoneName, RoomCount, ActiveZone, ActiveNode,
        // RenderTick — SHOULD follow the browsed map: that is the canvas the
        // user is deliberately looking at.
        DisplayedZoneId = string.IsNullOrEmpty(_engine.ActiveZone.Genie4Id) ? "0" : _engine.ActiveZone.Genie4Id;

        if (!_engine.ViewIsBrowsing)
        {
            CurrentRoomId = _engine.CurrentNode?.Id.ToString() ?? "0";
            // $zoneid (#66) — the active zone's Genie 4 numeric id, "0" off-map.
            CurrentZoneId = string.IsNullOrEmpty(_engine.ActiveZone.Genie4Id) ? "0" : _engine.ActiveZone.Genie4Id;
            CurrentZoneName = ZoneName;
        }

        // Surface the live references for the canvas. Reference may not have
        // changed since last call (the engine mutates Nodes in place), so we
        // also bump RenderTick to force the canvas to repaint.
        ActiveZone = _engine.ActiveZone;
        ActiveNode = _engine.CurrentNode;
        RenderTick++;

        var node = _engine.CurrentNode;
        CurrentObviousExits.Clear();
        CurrentLessObviousPaths.Clear();
        if (node is not null)
        {
            CurrentTitle    = node.Title;
            CurrentServerId = node.ServerRoomId ?? "";
            // Mirror the node's stored Notes into the editable buffer so the
            // Details panel's TextBox shows whatever is on file for this room.
            // Users edit here then hit Save → SaveNotes() pushes back.
            CurrentNotes    = node.Notes ?? "";

            // Obvious paths = compass-only. Filtering Direction.None keeps
            // "go ...", "climb ..." etc. out of the compass list — they get
            // their own clickable strip below as Less Obvious Paths.
            foreach (var exit in node.Exits)
            {
                if (exit.Direction != Direction.None)
                    CurrentObviousExits.Add(exit.Direction.ToString().ToLowerInvariant());
            }

            // Less Obvious = anything that isn't a compass primitive. Surfacing
            // them as buttons makes "hidden" arcs (go-doors, climb-walls,
            // swim-rivers) actually discoverable instead of buried in the map
            // graph the player can't see.
            foreach (var exit in node.Exits)
            {
                if (exit.Direction == Direction.None && !string.IsNullOrEmpty(exit.MoveCommand)
                    && (ShowMapSpoilers || !MoveVerb.IsSpoilerMove(exit.MoveCommand)))   // #254
                    CurrentLessObviousPaths.Add(new LessObviousPath(exit.MoveCommand, exit.Requires));
            }

            // Follow the player to whichever Z-level they're on, so the canvas
            // doesn't get stranded on level 0 when they go up/down stairs.
            if (Level != node.Z) Level = node.Z;
        }
        else
        {
            CurrentTitle    = "(not yet matched)";
            CurrentServerId = "";
            CurrentNotes    = "";
        }
    }

    /// <summary>
    /// Compute "X ago" + stale-flag from a last-write timestamp. Called
    /// after a zone load or successful save so the Details panel's
    /// freshness indicator reflects the latest disk state.
    /// </summary>
    private void RefreshZoneAge()
    {
        if (ZoneLastWriteTime is null)
        {
            ZoneAgeDisplay = "";
            IsZoneStale    = false;
            return;
        }

        var age = DateTime.Now - ZoneLastWriteTime.Value;
        ZoneAgeDisplay = age.TotalDays switch
        {
            < 1   => "today",
            < 2   => "yesterday",
            < 14  => $"{(int)age.TotalDays} days ago",
            < 60  => $"{(int)(age.TotalDays / 7)} weeks ago",
            < 730 => $"{(int)(age.TotalDays / 30)} months ago",
            _     => $"{(int)(age.TotalDays / 365)} years ago",
        };
        IsZoneStale = age.TotalDays > 30;
    }

    /// <summary>
    /// Push <see cref="CurrentNotes"/> back into the active node and save
    /// the zone XML to disk. Triggered by the Save button next to the
    /// Notes textbox. No-op if there's no active node or no zone file
    /// selected — the button is disabled in that state, but we re-check
    /// defensively here in case the command fires from a stale binding.
    /// </summary>
    private void SaveNotes()
    {
        if (_engine is null || _zoneRepo is null) return;
        if (ActiveNode is null) return;
        if (string.IsNullOrEmpty(SelectedZoneFile)) return;
        if (string.IsNullOrEmpty(MapsDirectory)) return;

        ActiveNode.Notes = CurrentNotes ?? "";

        var path = Path.Combine(MapsDirectory, SelectedZoneFile + ".xml");
        try
        {
            _zoneRepo.Save(path, _engine.ActiveZone);
            _engine.MarkSaved();
            // Updating the file refreshes its last-write time — reflect that
            // in the UI so "today" shows immediately after a save.
            ZoneLastWriteTime = File.GetLastWriteTime(path);
            RefreshZoneAge();
            LoadStatus = $"Saved notes for {ActiveNode.Title}.";
            // Bump the render tick so the canvas re-paints — the room label
            // for this node may have changed (room labels come from Notes).
            RenderTick++;
        }
        catch (Exception ex)
        {
            LoadStatus = $"Save failed: {ex.Message}";
        }
    }

    // ── Editor operations (Genie 4 AutoMapper toolbar) ────────────────────
    private void NewZone()
    {
        if (_engine is null) { LoadStatus = "Mapper not ready."; return; }
        _engineZoneFile = null;   // no file yet
        _engine.NewZone("New Zone");
        // Don't trigger LoadSelectedZone — there's no file yet.
        _suppressAutoLoad = true;
        try { SelectedZoneFile = null; } finally { _suppressAutoLoad = false; }
        SelectedNode      = null;
        ZoneLastWriteTime = null;
        ZoneAgeDisplay    = "";
        IsZoneStale       = false;
        IsZoneDirty       = true;     // unsaved
        EditMode          = true;     // drop straight into editing a blank map
        Refresh();
        LoadStatus = "New zone created — turn on Record (or add rooms), then Save.";
    }

    private void SaveMap()
    {
        if (_engine is null || _zoneRepo is null) { LoadStatus = "Mapper not ready."; return; }
        if (string.IsNullOrWhiteSpace(MapsDirectory)) { LoadStatus = "No Maps directory set."; return; }

        var file = SelectedZoneFile;
        if (string.IsNullOrEmpty(file))
        {
            // Brand-new zone with no backing file — derive a filename from the
            // zone name (sanitised) so New → Save works without a Save-As dialog.
            var zname = _engine.ActiveZone.Name;
            file = SanitizeFileName(string.IsNullOrWhiteSpace(zname) ? "new_zone" : zname);
        }

        var path = Path.Combine(MapsDirectory, file + ".xml");
        try
        {
            _zoneRepo.Save(path, _engine.ActiveZone);
            _engine.MarkSaved();
            ZoneLastWriteTime = File.GetLastWriteTime(path);
            RefreshZoneAge();
            IsZoneDirty = false;
            RenderTick++;

            // Make sure the dropdown reflects a newly-created file and keep it
            // selected WITHOUT re-loading (which would reset CurrentNode).
            if (!AvailableZones.Contains(file))
            {
                _suppressAutoLoad = true;
                try { AvailableZones.Add(file); SelectedZoneFile = file; }
                finally { _suppressAutoLoad = false; }
            }
            LoadStatus = $"Saved {file}.xml ({_engine.ActiveZone.Nodes.Count} rooms).";
        }
        catch (Exception ex)
        {
            LoadStatus = $"Save failed: {ex.Message}";
        }
    }

    private void RemoveSelected()
    {
        // Genie 4 "Remove Selected Nodes/Labels": whichever kind is selected.
        if (SelectedNode is not null) { RemoveNodeById(SelectedNode); return; }
        if (SelectedLabel is not null) { RemoveLabel(SelectedLabel); return; }
        LoadStatus = "No room or label selected.";
    }

    // ── Link rooms ("Link to…") ───────────────────────────────────────────
    /// <summary>Raised when a pending link gets its target; the host shows the
    /// <c>LinkRoomsDialog</c> and calls <see cref="ApplyLink"/> on OK.</summary>
    public event Action<MapNode, MapNode>? LinkRoomsRequested;

    private void BeginLink(MapNode? from)
    {
        LinkSource = from;
        LoadStatus = from is null
            ? "Link cancelled."
            : $"Linking from #{from.Id} {from.Title} — click the target room (Esc cancels).";
    }

    /// <summary>Create the link the dialog described and mark the zone unsaved.</summary>
    public void ApplyLink(MapNode from, MapNode to, string verb, bool addReturn, string? returnVerb)
    {
        if (_engine is null) { LoadStatus = "Mapper not ready."; return; }
        var r = _engine.LinkRooms(from, to, verb, addReturn, returnVerb);
        if (r is null) { LoadStatus = "Could not link those rooms."; return; }
        IsZoneDirty = true;
        RenderTick++;
        LoadStatus = $"Linked #{from.Id} → #{to.Id} via \"{verb.Trim()}\"" +
                     (r.Value.Back is { } b ? $" and back via \"{b.MoveCommand}\"" : "") +
                     ". Save to persist.";
    }

    // ── Manual room add ("Add Room Here") ────────────────────────────────
    private void AddRoom(MapNode at)
    {
        if (_engine is null) { LoadStatus = "Mapper not ready."; return; }
        var node = _engine.AddNode(at.Title, at.PixelX, at.PixelY, at.Z);
        SelectedLabel = null;
        SelectedNode  = node;
        IsZoneDirty   = true;
        RenderTick++;
        LoadStatus = $"Added room #{node.Id} — set its title, exits and server room id in Details, then Save.";
    }

    // ── Label editing (Genie 4 LabelDetails: New / Apply / Remove) ────────
    private void AddLabel(MapLabel? at)
    {
        if (_engine is null) { LoadStatus = "Mapper not ready."; return; }
        var zone = _engine.ActiveZone;

        MapLabel label;
        if (at is not null)
        {
            label = at;
            if (string.IsNullOrEmpty(label.Text)) label.Text = "New Label";
        }
        else
        {
            // Toolbar "+ Label": beside the current room when it is on the
            // viewed floor, else beside the first room of that floor, else at
            // the origin (Genie 4 EventAddLabel puts it at 0,0 on the current Z).
            var anchor = _engine.CurrentNode is { } cur && cur.Z == Level ? cur
                       : zone.Nodes.Values.FirstOrDefault(n => n.Z == Level);
            label = new MapLabel
            {
                Text = "New Label",
                X    = anchor is null ? 0 : (anchor.PixelX + MapProjection.SnapPx) / MapProjection.G4GridPx,
                Y    = anchor is null ? 0 : (anchor.PixelY - MapProjection.SnapPx) / MapProjection.G4GridPx,
                Z    = Level,
            };
        }

        zone.Labels.Add(label);
        SelectedNode  = null;
        SelectedLabel = label;
        IsZoneDirty   = true;
        RenderTick++;
        LoadStatus = $"Added label \"{label.Text}\" — edit it in Details, drag it into place, then Save.";
    }

    private void RemoveLabel(MapLabel label)
    {
        if (_engine is null || label is null) return;
        if (!_engine.ActiveZone.Labels.Remove(label)) return;
        if (ReferenceEquals(SelectedLabel, label)) SelectedLabel = null;
        IsZoneDirty = true;
        RenderTick++;
        LoadStatus = $"Removed label \"{label.Text}\". Save to persist.";
    }

    private void ApplyLabelProps()
    {
        if (SelectedLabel is null) { LoadStatus = "No label selected."; return; }
        var text = (SelLabelText ?? "").Trim();
        if (text.Length == 0) { LoadStatus = "A label needs some text — use Remove to delete it."; return; }

        if (!TryParseLabelPosition(SelLabelPosition, out var px, out var py, out var pz))
        {
            LoadStatus = "Position must be \"x, y, z\" in map pixels (e.g. 180, -36, 0).";
            return;
        }

        SelectedLabel.Text = text;
        SelectedLabel.X    = px / MapProjection.G4GridPx;
        SelectedLabel.Y    = py / MapProjection.G4GridPx;
        SelectedLabel.Z    = pz;
        IsZoneDirty = true;
        RenderTick++;
        LoadStatus = $"Updated label \"{text}\". Save to persist.";
    }

    /// <summary>Genie 4 LabelDetails position syntax: "x, y, z" (z optional,
    /// defaults to the viewed floor). Whitespace-tolerant.</summary>
    internal bool TryParseLabelPosition(string? s, out int x, out int y, out int z)
    {
        x = y = 0; z = Level;
        var parts = (s ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length is < 2 or > 3) return false;
        if (!int.TryParse(parts[0], out x) || !int.TryParse(parts[1], out y)) return false;
        if (parts.Length == 3 && !int.TryParse(parts[2], out z)) return false;
        return true;
    }

    private void MirrorSelectedLabel()
    {
        var l = SelectedLabel;
        SelLabelText     = l?.Text ?? "";
        SelLabelPosition = l is null
            ? ""
            : $"{(int)Math.Round(l.X * MapProjection.G4GridPx)}, {(int)Math.Round(l.Y * MapProjection.G4GridPx)}, {l.Z}";
    }

    // ── #mapper tag / note (write path for #goto @tag and note labels) ─────

    /// <summary>
    /// <c>#mapper tag add|remove &lt;tag&gt;</c> on the character's current room,
    /// <c>#mapper tag list</c> for the room's tags, <c>#mapper tags</c> for every
    /// tag in the zone. Tags are the Genie 5 <c>tags="…"</c> extension that
    /// <c>#goto @tag</c> routes to; the engine's tag index is rebuilt so the
    /// new tag is routable at once. Persists straight to the zone file when
    /// there is one (like Save Notes), else marks the zone dirty.
    /// </summary>
    public string TagCommand(string sub, string arg)
    {
        if (_engine is null) return "[mapper] Mapper not ready.";
        var zone = _engine.ActiveZone;
        sub = (sub ?? "").Trim().ToLowerInvariant();
        arg = (arg ?? "").Trim().Trim('@');

        if (sub is "" or "list" or "zone" or "all")
        {
            if (sub is "zone" or "all" || _engine.CurrentNode is null)
            {
                var counts = zone.Nodes.Values.SelectMany(n => n.Tags.Select(t => t.ToLowerInvariant()))
                                              .GroupBy(t => t).OrderBy(g => g.Key)
                                              .Select(g => $"@{g.Key} ({g.Count()})").ToList();
                return counts.Count == 0
                    ? "[mapper] No tagged rooms in this zone. Tag one with #mapper tag add <tag>."
                    : $"[mapper] Tags in {zone.Name}: {string.Join(", ", counts)}";
            }
            var cur = _engine.CurrentNode;
            return cur.Tags.Count == 0
                ? $"[mapper] Room {cur.Id} ({cur.Title}) has no tags."
                : $"[mapper] Room {cur.Id} ({cur.Title}) tags: {string.Join(", ", cur.Tags.Select(t => "@" + t))}";
        }

        if (_engine.CurrentNode is not { } node)
            return "[mapper] Current location unknown — walk one step so the mapper can place you, then try again.";
        if (arg.Length == 0)
            return "[mapper] Usage: #mapper tag add <tag> | remove <tag> | list";
        if (arg.Contains('|'))
            return "[mapper] A tag can't contain '|' (it separates tags in the map file).";

        switch (sub)
        {
            case "add":
                if (node.HasTag(arg)) return $"[mapper] Room {node.Id} already has @{arg}.";
                node.Tags.Add(arg);
                _engine.NotifyStructureChanged();          // rebuild the tag index → #goto @tag sees it
                return $"[mapper] Tagged room {node.Id} ({node.Title}) @{arg}. {PersistZone()}";
            case "remove":
            case "del":
            case "delete":
                var removed = node.Tags.RemoveAll(t => t.Equals(arg, StringComparison.OrdinalIgnoreCase));
                if (removed == 0) return $"[mapper] Room {node.Id} has no tag @{arg}.";
                _engine.NotifyStructureChanged();
                return $"[mapper] Removed @{arg} from room {node.Id}. {PersistZone()}";
            default:
                return "[mapper] Usage: #mapper tag add <tag> | remove <tag> | list";
        }
    }

    /// <summary>
    /// Genie 4's <c>#automapper note &lt;text&gt;</c> (aliases label/notes/labels):
    /// with text, append a '|'-separated note (a <c>#goto</c> label) to the
    /// current room; bare, list every noted room in the zone.
    /// </summary>
    public string NoteCommand(string arg)
    {
        if (_engine is null) return "[mapper] Mapper not ready.";
        var zone = _engine.ActiveZone;
        arg = (arg ?? "").Trim();

        if (arg.Length == 0)
        {
            var lines = zone.Nodes.Values.Where(n => n.Notes.Length > 0).OrderBy(n => n.Id)
                                         .Select(n => $"\t{n.Notes} ({n.Id})").ToList();
            return lines.Count == 0
                ? $"[mapper] No notes in {zone.Name}."
                : $"[mapper] Notes in {zone.Name}:\n{string.Join("\n", lines)}";
        }

        if (_engine.CurrentNode is not { } node)
            return "[mapper] Current location unknown, cannot add note.";

        node.Notes = node.Notes.Length > 0 ? node.Notes + "|" + arg : arg;
        if (ReferenceEquals(node, ActiveNode)) CurrentNotes = node.Notes;   // the Details field follows
        RenderTick++;
        return $"[mapper] Note added for room {node.Id}: {arg}. {PersistZone()}";
    }

    /// <summary>Write the active zone to its file when it has one (the
    /// SaveNotes behaviour), else leave it dirty for Save. Returns the
    /// trailing status fragment for a command echo.</summary>
    private string PersistZone()
    {
        if (_engine is null || _zoneRepo is null) return "";
        if (string.IsNullOrEmpty(SelectedZoneFile) || string.IsNullOrEmpty(MapsDirectory))
        {
            IsZoneDirty = true;
            return "Save to persist.";
        }
        var path = Path.Combine(MapsDirectory, SelectedZoneFile + ".xml");
        try
        {
            _zoneRepo.Save(path, _engine.ActiveZone);
            _engine.MarkSaved();
            ZoneLastWriteTime = File.GetLastWriteTime(path);
            RefreshZoneAge();
            return $"Saved {SelectedZoneFile}.xml.";
        }
        catch (Exception ex)
        {
            IsZoneDirty = true;
            return $"Save failed: {ex.Message}";
        }
    }

    private void RemoveNodeById(MapNode node)
    {
        if (_engine is null || node is null) return;
        var id = node.Id;
        if (_engine.RemoveNode(id))
        {
            if (SelectedNode?.Id == id) SelectedNode = null;
            IsZoneDirty = true;
            Refresh();
            LoadStatus = $"Removed room {id}. Save to persist.";
        }
    }

    private void ResetMapIds()
    {
        if (_engine is null) { LoadStatus = "Mapper not ready."; return; }
        _engine.ResetMapIds();
        SelectedNode = null;   // ids changed; clear selection to avoid a stale ref
        IsZoneDirty  = true;
        Refresh();
        LoadStatus = "Renumbered room IDs to 1..N. Save to persist.";
    }

    private void ApplyNodeProps()
    {
        if (_engine is null || SelectedNode is null) { LoadStatus = "No room selected."; return; }
        SelectedNode.Title        = SelNodeTitle    ?? "";
        SelectedNode.Notes        = SelNodeNotes    ?? "";
        SelectedNode.Color        = SelNodeColor    ?? "";
        SelectedNode.ServerRoomId = SelNodeServerId ?? "";
        // Tags: '|' or ',' separated, trimmed, de-duplicated case-insensitively.
        SelectedNode.Tags = ParseTags(SelNodeTags);
        // Title + ServerRoomId + Tags feed the lookup indexes — rebuild them.
        _engine.NotifyStructureChanged();
        IsZoneDirty = true;
        RenderTick++;
        LoadStatus = $"Updated room {SelectedNode.Id}. Save to persist.";
    }

    private void MirrorSelectedNode()
    {
        var n = SelectedNode;
        SelNodeTitle    = n?.Title        ?? "";
        SelNodeNotes    = n?.Notes        ?? "";
        SelNodeColor    = n?.Color        ?? "";
        SelNodeServerId = n?.ServerRoomId ?? "";
        SelNodeTags     = n is null ? "" : string.Join("|", n.Tags);
    }

    /// <summary>Split a typed tag list ('|' or ',' separated) into clean,
    /// case-insensitively de-duplicated tags.</summary>
    internal static List<string> ParseTags(string? text)
    {
        var result = new List<string>();
        foreach (var t in (text ?? "").Split(new[] { '|', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var tag = t.TrimStart('@');
            if (tag.Length > 0 && !result.Any(r => r.Equals(tag, StringComparison.OrdinalIgnoreCase)))
                result.Add(tag);
        }
        return result;
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean   = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return string.IsNullOrEmpty(clean) ? "new_zone" : clean;
    }

    // ── Zone selector ─────────────────────────────────────────────────────
    private void RefreshAvailableZones()
    {
        if (string.IsNullOrWhiteSpace(MapsDirectory) || !Directory.Exists(MapsDirectory))
        {
            AvailableZones.Clear();
            return;
        }

        // XML is the canonical format — matches the upstream GenieClient/Maps
        // repo so users can manage their Maps directory as a git clone.
        var files = SortZoneFiles(Directory.GetFiles(MapsDirectory, "*.xml"), ZoneSortMode);

        // Preserve the user's selection across rescans when possible.
        var prev = SelectedZoneFile;
        _suppressAutoLoad = true;
        try
        {
            AvailableZones.Clear();
            foreach (var f in files) AvailableZones.Add(f);
            SelectedZoneFile = prev is not null && files.Contains(prev) ? prev : null;
        }
        finally
        {
            _suppressAutoLoad = false;
        }
    }

    /// <summary>Matches the standard zone naming scheme: <c>Map</c> + number +
    /// optional letter suffix (Map10, Map107a, Map118e). Case-insensitive.</summary>
    private static readonly System.Text.RegularExpressions.Regex MapNumberRx = MapNumberRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"^map(\d+)([a-z]*)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex MapNumberRegex();

    /// <summary>
    /// Order the zone file paths per the user's sort mode and return bare
    /// filenames (no extension) for the dropdown.
    /// <list type="bullet">
    /// <item>Name — plain A–Z (the historic order). Note this is a STRING sort,
    ///   so Map10 lands between Map108 and Map112.</item>
    /// <item>Recently Changed — file last-write time, newest first; handy for
    ///   "which zone was I just editing".</item>
    /// <item>Map Number — numeric MapNN order (Map10 before Map105), letter
    ///   variants after their base number (Map107 &lt; Map107a); special maps
    ///   (no MapNN prefix) sink to the bottom, A–Z.</item>
    /// </list>
    /// </summary>
    private static List<string> SortZoneFiles(string[] paths, string sortMode)
    {
        var key = ZoneSortKeyFor(sortMode);

        IEnumerable<string> ordered = key switch
        {
            "recent" => paths
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .Select(Path.GetFileNameWithoutExtension)
                .Where(s => !string.IsNullOrEmpty(s))
                .Select(s => s!),

            "number" => paths
                .Select(Path.GetFileNameWithoutExtension)
                .Where(s => !string.IsNullOrEmpty(s))
                .Select(s =>
                {
                    var m = MapNumberRx.Match(s!);
                    // Special maps (no MapNN prefix) group AFTER all numbered
                    // maps. long-parse is defensive against absurd digit runs.
                    return m.Success && long.TryParse(m.Groups[1].Value, out var n)
                        ? (Name: s!, Special: 0, Number: n, Suffix: m.Groups[2].Value)
                        : (Name: s!, Special: 1, Number: 0L, Suffix: "");
                })
                .OrderBy(t => t.Special)
                .ThenBy(t => t.Number)
                .ThenBy(t => t.Suffix, StringComparer.OrdinalIgnoreCase)
                .ThenBy(t => t.Name,   StringComparer.OrdinalIgnoreCase)
                .Select(t => t.Name),

            _ => paths
                .Select(Path.GetFileNameWithoutExtension)
                .Where(s => !string.IsNullOrEmpty(s))
                .Select(s => s!)
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase),
        };

        return ordered.ToList();
    }

    private static string ZoneSortKeyFor(string label)
    {
        var i = Array.IndexOf(ZoneSortLabels, label);
        return i >= 0 ? ZoneSortKeys[i] : "name";
    }

    /// <summary>Write the current sort choice to display.json (best-effort,
    /// same pattern as <see cref="ShowMapLegend"/>). No-op before AttachDisplay
    /// or when the stored key already matches.</summary>
    private void PersistZoneSort()
    {
        if (_display is null) return;
        var key = ZoneSortKeyFor(ZoneSortMode);
        if (_display.MapZoneSort == key) return;
        _display.MapZoneSort = key;
        try { if (!string.IsNullOrEmpty(_displayPath)) _display.Save(_displayPath); } catch { /* best effort */ }
    }

    // ── Return-portal origins ─────────────────────────────────────────────
    /// <summary>Where each zone's return portal would take you (see <see cref="PortalOriginTracker"/>).</summary>
    public PortalOriginTracker PortalOrigins { get; } = new();

    // The character's last well-placed room (zone file + node id), kept so that when the
    // zone changes we know which room they stepped out of. Boundary stubs (a note naming
    // another map) are skipped: they are the arrival copy of the NEW room, not the old one.
    private (string Zone, int Node)? _lastGoodRoom;
    // The zone the character is in, as last set by engine-driven tracking (not browsing).
    private string? _trackedZoneFile;

    /// <summary>Where the mapper reports something the user should read in the
    /// game window (Record turned off by a map load). Set by the host.</summary>
    public Action<string>? Notice { get; set; }

    /// <summary>
    /// Genie 4 turns Record off whenever a map loads (Mapper/MapForm.cs: "Turn
    /// off record. Needs to be manually turned on when we are in a room on the
    /// map"). Record left on used to ride into the next map: the rooms of the map
    /// just entered were recorded as new ones, or the map never changed at all
    /// (public #401). Any load from a file ends it: a zone change the mapper
    /// follows, a map picked from the list, <c>#mapper load</c> / <c>reset</c>.
    /// Saving does not load, so recording carries on across a save.
    /// </summary>
    private void TurnRecordOffForLoad(string zoneFile)
    {
        if (!AutoCreateEnabled) return;
        AutoCreateEnabled = false;                    // writes automapperrecord and the engine
        if (_engine is not null) _engine.IsEnabled = false;
        _audit?.Note("RECORD", $"Record mode turned off: map '{zoneFile}' loaded");
        Notice?.Invoke($"[mapper] Record mode turned off: map '{zoneFile}' loaded. Turn it on again to record here (#mapper record on).");
    }

    private void LoadSelectedZone(string? filename)
    {
        if (_suppressAutoLoad)         return;
        if (_engine is null || _zoneRepo is null) return;
        if (string.IsNullOrEmpty(filename))       return;

        var path = Path.Combine(MapsDirectory, filename + ".xml");
        // #426: the engine already followed a boundary stub into this zone —
        // show its copy; don't read the file or load the engine again.
        var engineLoaded = _engineLoadedZone is { } follow &&
                           string.Equals(follow.File, filename, StringComparison.OrdinalIgnoreCase)
            ? follow.Zone : null;
        string? loadError = null;
        var zone = engineLoaded ?? _zoneRepo.Load(path, out loadError);
        if (zone is null)
        {
            // #391: say why, and in the game window too, not only here.
            LoadStatus = loadError is null
                ? $"Could not load {filename}.xml"
                : $"Could not load {filename}.xml: {loadError}";
            if (loadError is not null)
                _core?.EchoMapperNotice($"[mapper] Could not load {filename}.xml: {loadError}");
            return;
        }

        // Before the engine loads: its re-resolve of the current room must not
        // record into the map being loaded.
        TurnRecordOffForLoad(filename);

        // USER-initiated load with a live character: engage the browse intent
        // BEFORE the engine loads. LoadZone fires CurrentNodeChanged
        // synchronously, and GenieCore's SyncMapperGlobals runs on it — setting
        // the freeze only AFTER the load let that sync clobber $zoneid/$roomid
        // with the browsed map's values and 0 (`#echo $zoneid $roomid` read
        // "8 0" instead of the character's "1 236", 2026-08-06). Likewise the
        // load's own artifact room-miss fired RoomNotFoundInZone before the
        // hold existed, and the by-title boundary-stub path snapped the view
        // straight back (clicking Hodierna's Grace on Map1 loaded Map998 and
        // bounced back to Map1 in the same beat, via 998's own "Alfren's
        // Ferry" stub). _loadingZone mutes that artifact miss; the provisional
        // ViewIsBrowsing freeze is finalized (or lifted) right after the load.
        var userLoad = !_autoZoneSwitch &&
                       !string.IsNullOrEmpty(_engine.CurrentServerRoomId);
        if (userLoad) _engine.ViewIsBrowsing = true;   // provisional freeze
        _loadingZone = userLoad;

        // Capture the file's last-write time so the Details panel can show
        // "Last updated: X ago" and flag stale zones. Wrapped in try/catch
        // because the file may have been deleted between Load() and now.
        try
        {
            ZoneLastWriteTime = File.GetLastWriteTime(path);
            RefreshZoneAge();
        }
        catch
        {
            ZoneLastWriteTime = null;
            ZoneAgeDisplay    = "";
            IsZoneStale       = false;
        }

        // Engine-driven zone change (the character moved, not the user browsing): note
        // whether it went through a portal, so a return portal knows where to take you.
        if (_autoZoneSwitch || _followingEngine || _trackedZoneFile is null)
        {
            if (_trackedZoneFile is not null &&
                !string.Equals(_trackedZoneFile, filename, StringComparison.OrdinalIgnoreCase))
            {
                var from = _lastGoodRoom is { } r &&
                           string.Equals(r.Zone, _trackedZoneFile, StringComparison.OrdinalIgnoreCase)
                    ? r.Node.ToString() : null;
                PortalOrigins.OnZoneChanged(_trackedZoneFile, from, filename, _engine.LastSentCommand);
                if (PortalOrigins.Origins.TryGetValue(filename, out var o))
                    _audit?.Note("PORTAL", $"entered '{filename}' through a portal from '{o.Zone}' room {o.Room}");
            }
            _trackedZoneFile = filename;
        }

        // The boundary stub we were standing on (a copy of the new zone's room) tells the
        // engine which of several identical rooms in the new zone is this one.
        var stubHint = _followingEngine && _engine.CurrentNode is { } stub && HasZoneNote(stub) ? stub : null;
        try
        {
            if (engineLoaded is null)
            {
                // Before LoadZone: its re-resolve may follow a stub, and the
                // engine's loader compares against this.
                _engineZoneFile = filename;
                _engine.LoadZone(zone, stubHint);
            }
        }
        finally { _loadingZone = false; }
        IsZoneDirty = false;   // memory now matches the file just read

        // Browse-hold detection: suspend auto-follow while the user
        // deliberately looks at a map that isn't the character's, so room
        // events can't re-load their zone in the same beat (2026-08-04 smoke:
        // cross-zone clicks during a ferry ride looked dead). The rule — and
        // the history behind it, including why it compares zone IDENTITY and
        // never probes for a match — lives on BrowseHoldPolicy.ShouldLatch.
        // Call-site specifics: _autoZoneSwitch drives userLoad: false, and
        // LoadZone → Recalculate ran synchronously above, so CurrentNode is
        // already resolved here.
        BrowsingZone = Services.BrowseHoldPolicy.ShouldLatch(
                           userLoad, _lastMatchedZoneFile, filename);
        // Anchor the hold to the room the character occupied when browsing
        // began — the RoomNotFoundInZone handler releases the hold as soon as
        // a DIFFERENT server room fires (character moved; tracking must win).
        _browseHoldRoomId = BrowsingZone ? _engine.CurrentServerRoomId : null;
        if (!BrowsingZone)
        {
            // Not browsing after all (engine-driven load, or the user picked
            // the character's own zone and the room matched). Lift the
            // provisional freeze and re-resolve so SyncMapperGlobals rewrites
            // the globals with the character's actual values — the sync that
            // fired during LoadZone ran under the freeze and was skipped.
            _engine.ViewIsBrowsing = false;
            if (userLoad) _engine.Recalculate();
        }
        LoadStatus = BrowsingZone
            ? $"Loaded {zone.Name} ({zone.Nodes.Count} rooms) — browsing (tracking paused; returns when your character enters this map or you re-select theirs)."
            : $"Loaded {zone.Name} ({zone.Nodes.Count} rooms).";
    }

    // ── Goto ──────────────────────────────────────────────────────────────
    /// <summary><c>$destination</c> (public #498): the room id a <c>#goto</c>
    /// or a map click is heading for, written before any walk signal so a
    /// script that wakes on the signal reads it; <c>0</c> when the destination
    /// wasn't found. Genie 4: AutoMapper.cs 1222-1253 and 1973.</summary>
    private void SetDestinationVar(int roomId)
    {
        if (_core is not null) _core.Scripts.Globals["destination"] = roomId.ToString();
    }

    /// <summary>
    /// Genie 4's <c>#mapper path &lt;id&gt;</c> (public #498): the path from
    /// the current room to room <paramref name="arg"/> on the loaded map goes
    /// into <c>$mapperpath</c> as <c>|</c>-joined moves, and
    /// <c>[&lt;zone&gt;] mapperpath: &lt;path&gt;</c> is echoed and fed to
    /// script matching. When there is no path to report <c>$mapperpath</c>
    /// keeps its value, as in Genie 4, which said nothing; here the reason is
    /// echoed. Returns the line to echo.
    /// </summary>
    public string PathCommand(string arg)
    {
        if (_engine is null || _core is null) return "[mapper] Mapper not ready.";
        if (!int.TryParse((arg ?? "").Trim(), out var id) || id <= 0)
            return "[mapper] Usage: #mapper path <room id>";

        var zone = _engine.ActiveZone;
        if (!zone.Nodes.TryGetValue(id, out var target))
            return $"[mapper] No room {id} in '{zone.Name}'.";
        var here = _engine.CurrentNode;
        if (here is null)
            return "[mapper] No current room on this map, so there is no path to give.";
        if (here.Id == target.Id)
            return $"[mapper] Already in room {id}.";

        var moves = _engine.FindPath(here, target);
        if (moves is null || moves.Count == 0)
            return $"[mapper] No path to room {id}.";

        var path = MapperScriptVars.PathVariableText(moves);
        var line = MapperScriptVars.PathLine(zone.Name, path);
        _core.Scripts.Globals["mapperpath"] = path;   // before the line a script may be waiting on
        _core.PostScriptGameLine(line);
        return line;
    }

    /// <summary>
    /// Genie 4's <c>#mapper roomid &lt;N&gt;</c>: place the character in room N
    /// of the loaded map (public #610). See <see cref="AutoMapperEngine.PlaceAt"/>
    /// for what it refuses and why.
    /// </summary>
    public string RoomIdCommand(string arg)
    {
        if (_engine is null || _core is null) return "[mapper] Mapper not ready.";
        if (!_core.Config.AutoMapper) return AutoMapperEngine.DisabledMessage;
        arg = (arg ?? "").Trim();
        if (arg.Length == 0)
            return _engine.CurrentNode is { } here && !BrowsingZone
                ? $"[mapper] Current room: #{here.Id} ({here.Title}). To set it: #mapper roomid <room id>"
                : "[mapper] Current room unknown. To set it: #mapper roomid <room id>";
        if (!int.TryParse(arg, out var id) || id <= 0)
            return "[mapper] Usage: #mapper roomid <room id> (a number from the map on screen)";
        // The map on screen is not the character's: its room numbers are
        // another zone's.
        if (BrowsingZone)
            return $"[mapper] The map on screen ('{_engine.ActiveZone.Name}') is not the one your character is on. " +
                   "Use #mapper reset to go back to it first.";

        if (_engine.PlaceAt(id) is { } refusal) return "[mapper] " + refusal;
        return $"[mapper] Current room set to #{id} ({_engine.CurrentNode?.Title}).";
    }

    /// <summary>
    /// Genie 4's <c>#mapper color &lt;colour&gt;</c>: colour the room the
    /// character is in (public #610). The change is in memory until the zone
    /// is saved, like any other edit.
    /// </summary>
    public string RoomColorCommand(string colour)
    {
        if (_engine is null) return "[mapper] Mapper not ready.";
        if (_engine.CurrentNode is not { } here || BrowsingZone)
            return "[mapper] No current room on this map to colour.";
        if (!Avalonia.Media.Color.TryParse(colour, out _)) return $"[mapper] Not a colour: {colour}";
        here.Color = colour;
        _engine.NotifyStructureChanged();
        return $"[mapper] Room #{here.Id} coloured {colour}. #mapper save to keep it.";
    }

    /// <param name="fromGotoCommand">True for a typed or scripted <c>#goto</c>,
    /// which answers <c>DESTINATION FOUND</c> before walking (Genie 4); a
    /// click on the map sets <c>$destination</c> only.</param>
    private void GotoNode(MapNode target, bool fromGotoCommand = false)
    {
        if (_engine is null || AutoWalk is null) return;
        // Genie 4 parity (#401): with the mapper off, a walk only says so.
        if (_core is { Config.AutoMapper: false })
        {
            LoadStatus = Genie.Core.Mapper.AutoMapperEngine.DisabledMessage;
            return;
        }

        SetDestinationVar(target.Id);
        if (fromGotoCommand) AutoWalk.EmitAutomapperSignal(AutomapperSignals.DestinationFound);

        // In-zone: the mapper has placed the player in the currently displayed
        // zone, so origin + target share a graph — use the well-tested single-zone
        // walk. The service sends each move on a CurrentNodeChanged tick (not all
        // at once), respects RT via the command queue, and stops on Esc / typed
        // command / disconnect / window-unfocus-over-60s.
        if (_engine.CurrentNode is not null)
        {
            if (_engine.CurrentNode.Id == target.Id)
            {
                // #427: answer the script, as the built-in walker does
                // (AutoWalkService.Start). Scripts that matchwait on the
                // arrival after a #goto (travel.cmd, uber.cmd) otherwise treat
                // the silence as a failed move: retry, #mapper reset, random move.
                LoadStatus = "Already here.";
                AutoWalk.EmitAutomapperSignal(AutomapperSignals.Arrived);
                return;
            }
            if (TryHandOffToAutomapperScript(_engine.CurrentNode, target)) return;
            if (!AutoWalk.Start(_engine.CurrentNode, target))
                LoadStatus = AutoWalk.LastStatusFlash ?? $"No path to '{target.Title}'.";
            return;
        }

        // The player isn't placed in the displayed zone — you've switched the map
        // to look at another zone. Treat the click as a CROSS-ZONE goto from the
        // player's real room (resolved via the whole-Maps index) to the clicked
        // room in the shown zone.
        if (!TryStartCrossZoneWalk(SelectedZoneFile ?? "", target.Id, target.Title))
            LoadStatus = "Can't path yet — the mapper hasn't placed your character. " +
                         "Connect and walk a step (or the current room isn't mapped), then try again.";
    }

    /// <summary>
    /// Genie 4-parity hand-off (#226): Genie 4's <c>#goto</c> never walked —
    /// it sent <c>.automapper &lt;moves&gt;</c> and the community
    /// <c>automapper.cmd</c> did the walking, which is where special-move
    /// directives (<c>script ggbypass</c>, <c>ice nw</c>, <c>swim …</c>) and
    /// the pacing globals (<c>$caravan</c>/<c>$powerwalk</c>/…) live. When
    /// that script is present (and <c>#config automapperscript</c> is on,
    /// the default), start it with the path as its arguments instead of the
    /// built-in walker. Moves are passed as discrete script args — the
    /// quote-safe equivalent of Genie 4's quoted PathText (NodeList.PathText).
    /// Restart-while-running follows <c>abortdupescript</c> (default on):
    /// a second <c>#goto</c> aborts the running instance and relaunches —
    /// Genie 4's supersede semantics. Returns false (→ built-in walker) when
    /// the hand-off doesn't apply; cross-zone gotos never come here.
    /// </summary>
    private bool TryHandOffToAutomapperScript(MapNode origin, MapNode target)
    {
        if (_core is null || _engine is null || !_core.Config.AutoMapperScript) return false;
        if (!_core.Scripts.ScriptFileExists("automapper")) return false;

        var moves = _engine.FindPath(origin, target);
        if (moves is null || moves.Count == 0) return false;   // let the walker report "no path"

        AutoWalk?.Cancel("handed to automapper.cmd");
        if (!_core.Scripts.TryStart("automapper", moves))
        {
            // Only fails when an instance is running and abortdupescript is off —
            // don't double-drive with the built-in walker on top of it.
            LoadStatus = "automapper.cmd is already running (abortdupescript is off).";
            return true;
        }
        LoadStatus = $"Handed {moves.Count}-move path to automapper.cmd.";
        return true;
    }

    /// <summary>
    /// Resolve a <c>#goto</c> argument to a room in the active zone and start
    /// an attended walk — the typed/scripted equivalent of clicking a room.
    /// Accepts a numeric map id (Genie 4 <c>#goto 232</c>), a note label
    /// (notes are <c>|</c>-separated, Genie 4 parity), or room-title text
    /// (exact match preferred, else a single unambiguous substring match).
    /// </summary>
    public void GotoByName(string arg)
    {
        if (_engine is null) { LoadStatus = "Mapper not ready — load a zone first."; return; }
        arg = arg?.Trim() ?? "";
        if (arg.Length == 0) { SetDestinationVar(0); LoadStatus = "Usage: #goto <room id | label | title | @tag>"; return; }

        // '@tag' → walk to the NEAREST room carrying that tag (Lich
        // find_nearest_by_tag). Needs the current room as the search origin.
        if (arg.StartsWith('@'))
        {
            var tag = arg[1..].Trim();
            if (_engine.CurrentNode is null)
            {
                LoadStatus = "No current room — walk one step so the mapper can match you before #goto @tag.";
                return;
            }
            var nearest = _engine.FindNearestByTag(_engine.CurrentNode, tag);
            if (nearest is null)
            {
                SetDestinationVar(0);
                var known = string.Join(", ", _engine.KnownTags.OrderBy(t => t));
                LoadStatus = known.Length == 0
                    ? $"#goto: no rooms are tagged in '{_engine.ActiveZone.Name}'."
                    : $"#goto @{tag}: no reachable room tagged '{tag}'. Known tags: {known}.";
                return;
            }
            GotoNode(nearest, fromGotoCommand: true);
            return;
        }

        var target = ResolveNode(arg);
        if (target is null)
        {
            // Not in the loaded zone — try a CROSS-ZONE walk: resolve the target
            // through the whole-Maps index and route there with the multi-zone
            // pathfinder. (Common when a travel script fires a room in another zone.)
            if (TryStartCrossZoneGoto(arg)) return;

            SetDestinationVar(0);
            LoadStatus = $"#goto: no room matching '{arg}' in zone '{_engine.ActiveZone.Name}'.";
            // Signal automapper-driven scripts (travel.cmd, …) that this #goto
            // can't be resolved — they matchwait on "DESTINATION NOT FOUND" and
            // would otherwise hang.
            AutoWalk?.EmitAutomapperSignal(AutomapperSignals.DestinationNotFound);
            return;
        }
        GotoNode(target, fromGotoCommand: true);
    }

    /// <summary>Load every zone once and build BOTH the cross-zone room index and
    /// the note-derived cross-zone connections (cached). A single scan of the Maps
    /// folder feeds both, so we don't read 121 zone files twice.</summary>
    private void EnsureMapsScan()
    {
        if (_roomIndex is not null && _derivedConnections is not null) return;
        var loaded = new List<(string ZoneFile, MapZone Zone)>();
        if (_zoneRepo is not null && !string.IsNullOrWhiteSpace(MapsDirectory))
            foreach (var path in _zoneRepo.ListZoneFiles(MapsDirectory))
            {
                var z = _zoneRepo.Load(path);
                if (z is not null) loaded.Add((Path.GetFileNameWithoutExtension(path), z));
            }
        _roomIndex          = ZoneRoomIndex.Build(loaded);
        _derivedConnections = ZoneConnectionDeriver.Derive(loaded);
    }

    /// <summary>Whole-Maps room index for cross-zone resolution (server-room-id /
    /// title → zone + node).</summary>
    private ZoneRoomIndex RoomIndex() { EnsureMapsScan(); return _roomIndex!; }

    /// <summary>Cross-zone connections for the multi-zone pathfinder: the links
    /// derived from the maps' border-room notes MERGED with any hand-authored
    /// ZoneConnections.xml entries. Authored entries augment (and override on an
    /// exact endpoint match) the derived graph rather than replacing it wholesale,
    /// so the placeholder baseline Genie seeds on first launch can't shadow the
    /// derived links. See <see cref="ZoneConnectionMerge"/>.</summary>
    private IReadOnlyList<ZoneConnection> Connections()
    {
        var authored = new ZoneConnectionsRepository(
            Path.Combine(MapsDirectory, "ZoneConnections.xml")).Load();
        EnsureMapsScan();
        return ZoneConnectionMerge.Merge(_derivedConnections!, authored);
    }

    /// <summary>
    /// Attempt a CROSS-ZONE <c>#goto</c>: the target isn't in the loaded zone, so
    /// resolve it through the whole-Maps <see cref="ZoneRoomIndex"/> and, when it
    /// lives in another zone, plan + walk there with <see cref="MultiZonePathfinder"/>.
    /// The walker already executes cross-zone plans (wait countdown + destination-
    /// zone fingerprint arrival). Returns true when it took over the goto (started,
    /// or failed with a surfaced reason); false to let the caller report "not found".
    /// </summary>
    private bool TryStartCrossZoneGoto(string arg)
    {
        if (_zoneRepo is null || string.IsNullOrWhiteSpace(MapsDirectory)) return false;

        var index = RoomIndex();
        // Resolve the target: server-room-id first (exact, game-wide), else a title.
        if (!index.TryResolveServerRoom(arg, out var dest))
        {
            var titleHits = index.ByTitle(arg);
            if (titleHits.Count == 0) return false;   // not a known cross-zone room
            dest = titleHits[0];
        }
        return TryStartCrossZoneWalk(dest.Zone, dest.NodeId, arg, fromGotoCommand: true);
    }

    /// <summary>
    /// Shared cross-zone walk: origin is the player's <b>actual</b> current room —
    /// resolved from its server-room-id via the whole-Maps index, so it works even
    /// when the displayed zone isn't the one they're standing in. Plans with
    /// <see cref="MultiZonePathfinder"/> and hands the plan to the walker (which
    /// executes cross-zone steps via wait-countdown + destination-zone fingerprint
    /// arrival). Returns false when the origin can't be determined (offline / the
    /// current room isn't mapped) or the destination is actually in the same zone.
    /// </summary>
    /// <summary>True when the room's note names another zone file (a boundary stub).</summary>
    private static bool HasZoneNote(MapNode n) =>
        !string.IsNullOrEmpty(n.Notes) &&
        n.Notes.Split('|').Any(x => x.Trim().EndsWith(".xml", StringComparison.OrdinalIgnoreCase));

    private bool TryStartCrossZoneWalk(string destZone, int destNodeId, string destTitle, bool fromGotoCommand = false)
    {
        if (_engine is null || _zoneRepo is null || AutoWalk is null ||
            string.IsNullOrWhiteSpace(MapsDirectory))
            return false;

        var srv = _engine.CurrentServerRoomId;
        if (string.IsNullOrWhiteSpace(srv) || !RoomIndex().TryResolveServerRoom(srv, out var origin))
            return false;   // don't know where the player physically is

        if (string.Equals(origin.Zone, destZone, StringComparison.OrdinalIgnoreCase))
            return false;   // same zone after all — let the in-zone path handle it

        SetDestinationVar(destNodeId);   // a room number on the destination's map
        if (fromGotoCommand) AutoWalk.EmitAutomapperSignal(AutomapperSignals.DestinationFound);

        var pathfinder = new MultiZonePathfinder(
            _zoneRepo, MapsDirectory, Connections(),
            _skillStore, _engine.CharacterClass, _engine.CharacterLevel)
        {
            AvoidSpoilerMoves = _engine.AvoidSpoilerMoves,   // #254
            PortalOrigins     = PortalOrigins.Origins,
        };

        var plan = pathfinder.FindPath(
            origin.Zone, origin.NodeId.ToString(), destZone, destNodeId.ToString());

        // Stand-in nodes: each id is a node number in its own map, so the walker
        // is told the destination's map as well (#516).
        var originNode = new MapNode { Id = origin.NodeId, Title = "current location" };
        var destNode   = new MapNode { Id = destNodeId,   Title = destTitle };
        if (!AutoWalk.StartCrossZone(originNode, destNode, destZone, plan))
            LoadStatus = AutoWalk.LastStatusFlash ?? $"No cross-zone path to '{destTitle}'.";
        return true;
    }

    /// <summary>
    /// Resolve a #goto token to a node, in Genie 4 priority order: numeric id,
    /// then note label (exact, then prefix), then title (exact, then prefix),
    /// then a single unambiguous title substring.
    /// <para>
    /// The prefix steps are Genie 4's shorthand handling (#115): typing
    /// <c>#goto gem</c> reaches a room labelled <c>gems</c>, and <c>#goto
    /// brickwell</c> reaches one labelled/titled <c>brickwell tower</c>. Prefix
    /// matches take the first hit (Genie 4 + the Kzin prototype's resolver
    /// behaviour); the unambiguous-substring fallback only fires when exactly
    /// one title contains the token.
    /// </para>
    /// </summary>
    private MapNode? ResolveNode(string arg)
    {
        var zone = _engine!.ActiveZone;

        // 1) Numeric map id (Genie 4 `#goto 232`).
        if (int.TryParse(arg, out var id) && zone.Nodes.TryGetValue(id, out var byId))
            return byId;

        // Notes hold '|'-separated labels; match the predicate against any one.
        bool Label(MapNode n, Func<string, bool> pred)
            => !string.IsNullOrEmpty(n.Notes) &&
               n.Notes.Split('|').Any(label => pred(label.Trim()));

        // 2) Note label exact → 3) note label prefix (shorthand, #115) →
        //    4) title exact → 5) title prefix (shorthand).
        var hit =
               zone.Nodes.Values.FirstOrDefault(n => Label(n, l => l.Equals(arg, StringComparison.OrdinalIgnoreCase)))
            ?? zone.Nodes.Values.FirstOrDefault(n => Label(n, l => l.StartsWith(arg, StringComparison.OrdinalIgnoreCase)))
            ?? zone.Nodes.Values.FirstOrDefault(n => n.Title.Equals(arg, StringComparison.OrdinalIgnoreCase))
            ?? zone.Nodes.Values.FirstOrDefault(n => n.Title.StartsWith(arg, StringComparison.OrdinalIgnoreCase));
        if (hit is not null) return hit;

        // 6) Final fallback: a single unambiguous title substring.
        var partial = zone.Nodes.Values
            .Where(n => n.Title.IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0)
            .ToList();
        return partial.Count == 1 ? partial[0] : null;
    }

    // ── UpdateMaps implementation ─────────────────────────────────────────
    private Task UpdateMapsAsync() => UpdateMapsAsync(repair: false);

    /// <summary>Config folder holding <c>update-feeds.json</c>; set by the host.
    /// Null (designer / tests) falls back to the hardwired official repo.</summary>
    public string? FeedConfigDir { get; set; }

    /// <summary>
    /// The sources Maps ▸ Update Maps pulls from: every ENABLED Maps feed in
    /// update-feeds.json, each materialised through <see cref="MapsFeedSources"/>
    /// so a row's Festivals / Quests toggles apply here exactly as they do on
    /// the Updates dialog's Update button and the startup check. Until the
    /// feed config is wired (or when no Maps row is enabled) this is the
    /// official GenieClient/Maps root — the menu never silently does nothing.
    /// </summary>
    private IReadOnlyList<IFileListSource> ResolveMapsSources()
    {
        if (MapsSourcesOverride is { } overrideSources) return overrideSources();
        if (!string.IsNullOrWhiteSpace(FeedConfigDir))
        {
            try
            {
                var feeds   = new FeedConfigStore(FeedConfigDir).Load().Maps.Where(f => f.Enabled);
                var sources = feeds.SelectMany(f => MapsFeedSources.Create(f)).ToList();
                if (sources.Count > 0) return sources;
            }
            catch (Exception ex) { Genie.App.Diagnostics.ErrorLog.Log("ResolveMapsSources", ex); }
        }
        return MapsFeedSources.Create(FeedEntry.OfficialMaps());
    }

    /// <summary>
    /// Pull the latest zone XMLs. With <paramref name="repair"/> the installed-
    /// revision manifest is cleared first, so EVERY zone is rewritten from
    /// upstream rather than only the ones whose SHA moved (public #352).
    ///
    /// <para>That is the only way to undo the pre-<c>d883728</c> lossy
    /// round-trip. A damaged zone that is current upstream is skipped by an
    /// ordinary update forever, so the damage — dropped exit types, hidden
    /// flags and descriptions — outlives any number of normal updates while the
    /// map still draws and travel still mostly works.</para>
    /// </summary>
    private async Task UpdateMapsAsync(bool repair)
    {
        if (_zoneRepo is null || string.IsNullOrWhiteSpace(MapsDirectory))
            return;

        IsUpdating    = true;
        UpdateStatus  = "Contacting the map repositories...";
        UpdateSummary = "";
        EchoUpdate(repair
            ? $"Repairing maps in {MapsDirectory}: re-downloading every zone. This may take a moment."
            : $"Updating maps in {MapsDirectory}. This may take a moment.");

        try
        {
            var updater = new MapsUpdater(_zoneRepo, MapsDirectory, ResolveMapsSources());

            // Count BEFORE the rewrite so the summary can state what was
            // actually wrong rather than asking the user to take a full
            // re-download on faith.
            var damagedBefore = 0;
            if (repair)
            {
                UpdateStatus  = "Checking installed zones for damaged exits...";
                damagedBefore = await Task.Run(() => updater.CountDamagedArcs());
                updater.ForgetInstalledRevisions();
                UpdateStatus  = damagedBefore > 0
                    ? $"Found {damagedBefore:N0} damaged arc(s) — re-downloading every zone..."
                    : "No damaged exits found — re-downloading every zone anyway...";
            }

            // Progress reports fire on the HTTP worker thread; marshal text
            // updates back to the UI thread so the binding update is safe.
            var progress = new Progress<UpdateProgress>(p =>
                Dispatcher.UIThread.Post(() =>
                    UpdateStatus = $"[{p.Current}/{p.Total}] {p.Item} — {p.Status}"));

            var result = await updater.ApplyAsync(progress);
            UpdateSummary = repair
                ? $"{result.Summary}  (repair: {damagedBefore:N0} damaged arc(s) found before the rewrite)"
                : result.Summary;
            // Bump room-count display in case the active zone's JSON was
            // refreshed on disk — the engine will pick up the new data the
            // next time the user loads/reloads a zone.
            Refresh();

            // Repopulate the zone dropdown — new files may have appeared.
            RefreshAvailableZones();

            // The result goes out after the refresh, so a refresh that throws
            // is reported as a failed update, not after a line that reads as success.
            EchoResult(repair, UpdateSummary, result);

            // Rebuild the auto-detect index — new zones contain new server
            // room ids the player might walk into. Background task.
            _ = RebuildServerIdIndexAsync();
        }
        finally
        {
            IsUpdating   = false;
            UpdateStatus = "";
        }
    }

    /// <summary>The result line of an update, then up to
    /// <see cref="MaxNoticeErrors"/> of its errors (a source that could not be
    /// listed, a zone that failed to download), so a run that changed nothing
    /// because the repository was unreachable doesn't read as "all current".
    /// With errors and no zone written, the line says the maps were not updated.</summary>
    private void EchoResult(bool repair, string summary, UpdateApplyResult result)
    {
        var errors = result.Errors;
        var done   = repair ? "Maps repaired" : "Maps updated";
        if (errors.Count == 0)
        {
            EchoUpdate($"{done}. {summary}");
            return;
        }
        EchoUpdate(result.Changed == 0
            ? $"{(repair ? "Maps not repaired" : "Maps not updated")}: nothing was written. {summary}"
            : $"{done} with errors. {summary}");
        foreach (var e in errors.Take(MaxNoticeErrors)) EchoUpdate("  " + e);
        if (errors.Count > MaxNoticeErrors) EchoUpdate($"  …and {errors.Count - MaxNoticeErrors} more.");
    }
}

/// <summary>
/// XAML-static converters for the Mapper's zone dropdown. Items stay plain
/// filename strings (the SelectedItem ↔ SelectedZoneFile binding depends on
/// that), so the "special map" distinction is derived per-item at render time
/// instead of being baked into a wrapper object.
/// </summary>
public static partial class ZoneNameConverters
{
    /// <summary>String zone filename → true when it's a special (non-MapNN)
    /// map, e.g. Hollow_Eve. Shows the SPECIAL badge in the dropdown.</summary>
    public static readonly Avalonia.Data.Converters.IValueConverter IsSpecial =
        new Avalonia.Data.Converters.FuncValueConverter<string?, bool>(
            s => !string.IsNullOrEmpty(s) && MapperViewModel.IsSpecialMapName(s));
}
