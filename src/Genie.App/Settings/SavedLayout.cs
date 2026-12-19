using System.Text.Json;
using System.Text.Json.Serialization;

namespace Genie.App.Settings;

/// <summary>
/// A user-named snapshot of the App's layout-related state: which dock
/// tools are visible, where the hands strip sits, RT badge position,
/// per-tag visibility filters, main-window size, etc.
///
/// <para>
/// This is the "Workspace presets" feature — Genie 4 parity. Users
/// rearrange their windows for hunting vs crafting vs roleplay and
/// switch between named layouts via the Layout menu. Each saved
/// layout lives at <c>{AppData}/Genie5/Layouts/{Name}.json</c>.
/// </para>
///
/// <para>
/// We intentionally don't serialise the full Dock.Avalonia tree.
/// Tool identity comes from the factory (string IDs); we capture
/// visibility + a handful of cross-cutting display flags and let
/// the factory rebuild the tree on apply. The trade-off is that
/// fine-grained adjustments (splitter positions within a tab group)
/// don't round-trip — those need real dock serialisation, which
/// can land in a later iteration.
/// </para>
/// </summary>
public sealed class SavedLayout
{
    /// <summary>User-given name. Doubles as filename (sanitised on save).</summary>
    public string Name { get; set; } = "Untitled";

    /// <summary>Optional one-liner from the Save As dialog.</summary>
    public string Description { get; set; } = "";

    /// <summary>ISO timestamp of when this layout was saved.</summary>
    public string SavedAt { get; set; } = DateTimeOffset.Now.ToString("O");

    // ── Window geometry ────────────────────────────────────────────────

    public double WindowWidth  { get; set; } = 1280;
    public double WindowHeight { get; set; } = 800;

    /// <summary>Main-window position (DIPs). Only meaningful when
    /// <see cref="HasWindowGeometry"/> is true.</summary>
    public int  WindowX { get; set; }
    public int  WindowY { get; set; }

    /// <summary>Whether the main window was maximized when the layout was saved.
    /// Wins over size on restore (we just re-maximize).</summary>
    public bool WindowMaximized { get; set; }

    /// <summary>True once a layout has actually captured the main-window
    /// geometry. Layouts saved before window geometry rode on the profile leave
    /// this false, so applying them leaves the current window size untouched
    /// instead of snapping to the 1280×800 defaults at (0,0).</summary>
    public bool HasWindowGeometry { get; set; }

    // ── Dock-tool visibility ───────────────────────────────────────────

    /// <summary>String IDs of every tool that should be visible in the
    /// dock. Matches <see cref="Docking.GenieDockFactory"/> tool IDs:
    /// "vitals", "room", "backpack", "mapper", "logons", "talk",
    /// "whispers", "thoughts", "combat", etc.
    /// <para>Retained for backward-compat + as the fallback when
    /// <see cref="DockTree"/> is absent (layouts saved before full-tree
    /// serialisation landed).</para></summary>
    public List<string> VisibleTools { get; set; } = new();

    /// <summary>Full dock-tree snapshot — container structure, proportions,
    /// alignments, and active tabs. When present, this is the authoritative
    /// source for restoring the layout (it round-trips the *arrangement*, not
    /// just which tools are visible). Null for layouts saved before this
    /// feature; those fall back to <see cref="VisibleTools"/>.</summary>
    public Docking.DockNodeSnapshot? DockTree { get; set; }

    /// <summary>Floating windows (tool ids + screen geometry) attached to the
    /// dock root when the layout was saved. Floats live outside the
    /// <see cref="DockTree"/> snapshot, so they need their own capture —
    /// layouts saved before this field simply have an empty list and restore
    /// with no floats (the old behavior).</summary>
    public List<Docking.FloatingWindowSnapshot> FloatingWindows { get; set; } = new();

    /// <summary>Panels pinned to an edge of the main window as side tabs
    /// (public #578). Like floats they live outside the <see cref="DockTree"/>
    /// snapshot; layouts saved before this field have an empty list and
    /// restore with nothing pinned (the old behavior).</summary>
    public List<Docking.PinnedPanelSnapshot> PinnedPanels { get; set; } = new();

    /// <summary>Whether this layout was saved in windowed (MDI) document mode.
    /// On load, the app switches to that mode before rebuilding — so a layout
    /// saved in windowed mode reopens windowed, not tabbed.</summary>
    public bool WindowedMode { get; set; }

    /// <summary>Per-window MDI geometry (position/size/state), keyed by panel
    /// id. Only populated for <see cref="WindowedMode"/> layouts; restores each
    /// floating window where it was when the layout was saved.</summary>
    public Dictionary<string, MdiWindowBounds>? MdiBounds { get; set; }

    // ── Cross-cutting display flags ────────────────────────────────────

    public bool   HandsStripVisible    { get; set; } = true;
    public bool   HandsStripAtBottom   { get; set; } = true;
    public bool   ShowStatusBar        { get; set; } = true;
    public bool   RoundTimeOnHandsStrip{ get; set; } = false;

    /// <summary>Where the Script Bar docks — true = bottom (the Genie 5
    /// arrangement), false = top, just under the menu (Genie 4's default).
    /// Defaults to true so layouts saved before #357 keep the old position.</summary>
    public bool   ScriptBarAtBottom    { get; set; } = true;

    // ── The rest of the bars (Genie 4 parity) ─────────────────────────
    // Genie 4's "save layout" writes the same file as its main config, and that
    // file records every bar: IconBar Visible/Dock, HealthBar Visible/Dock/Magic,
    // ScriptBar Visible/Dock (FormMain.SaveXMLConfig). #349 added the Icon Bar
    // and Health bar positions and the Script Bar toggle to display.json only,
    // so switching layouts left them behind. They ride on the layout now.
    //
    // Nullable on purpose: a layout saved before these existed has no key, and
    // loading it must leave the user's current bars alone rather than snap them
    // to a default. null = "this layout doesn't say".

    /// <summary>Icon Bar (posture + condition chips) shown — <c>DisplaySettings.ShowIconBar</c>.</summary>
    public bool?  IconBarVisible       { get; set; }

    /// <summary>Icon Bar docked at the bottom (true) or top — <c>DisplaySettings.IconBarAtBottom</c>.</summary>
    public bool?  IconBarAtBottom      { get; set; }

    /// <summary>Health (vitals) bar docked at the bottom (true) or top —
    /// <c>DisplaySettings.StatusBarAtBottom</c>, Genie 4's <c>HealthBar Dock</c>.</summary>
    public bool?  HealthBarAtBottom    { get; set; }

    /// <summary>Script Bar allowed to show — <c>DisplaySettings.ShowScriptBar</c>,
    /// Genie 4's <c>ScriptBar Visible</c>.</summary>
    public bool?  ScriptBarVisible     { get; set; }

    /// <summary>Combined spell timer (the spell box counts down, no separate
    /// cast bar) — <c>DisplaySettings.CombinedSpellTimer</c>. Same null rule:
    /// an older layout leaves the current choice.</summary>
    public bool?  CombinedSpellTimer   { get; set; }

    /// <summary>Magic Panels (mana bar, prepared-spell label, cast bar) —
    /// <c>DisplaySettings.ShowMagicPanels</c>, Genie 4's <c>HealthBar Magic</c>.</summary>
    public bool?  MagicPanels          { get; set; }

    /// <summary>RT badge stays on screen between roundtimes —
    /// <c>DisplaySettings.KeepRoundTimeVisible</c>. Rides alongside
    /// <see cref="RoundTimeOnHandsStrip"/> so a layout that moves the badge also
    /// says whether it collapses. Same null rule as the bars above.</summary>
    public bool?  KeepRoundTimeVisible { get; set; }

    /// <summary>How roundtime is drawn — <c>DisplaySettings.RoundTimeStyle</c>
    /// (#404): Badge, CountdownBadge or CountdownBar. Same null rule: a layout
    /// saved before this existed leaves the current style.</summary>
    public string? RoundTimeStyle { get; set; }

    /// <summary>Per-tag visibility filters (Window → Game Window).</summary>
    public bool   ShowGameText         { get; set; } = true;
    public bool   ShowEchoText         { get; set; } = true;
    public bool   ShowScriptText       { get; set; } = true;

    /// <summary>Map canvas background hex — kept here so layouts (light map in
    /// town, dark for hunting) carry the map background too. Loading the layout
    /// writes it into the <c>automapper.panel</c> preset, where the map reads it
    /// (public #406). Empty (a layout saved before this field existed) leaves
    /// the map alone.</summary>
    public string? MapBackgroundHex    { get; set; }

    // ── (De)serialisation helpers ──────────────────────────────────────

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        // Dock leaves a ProportionalDock's Proportion at double.NaN to mean
        // "auto / equal share". The DockTree snapshot captures that verbatim,
        // and System.Text.Json rejects NaN/Infinity unless told otherwise —
        // which crashed "Save Layout" (the snapshot legitimately contains NaN).
        // Allow the named literals so NaN round-trips and auto-sized docks stay
        // auto-sized; used for both serialize and deserialize (shared options).
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOpts);

    public static SavedLayout? FromJson(string json)
    {
        try { return JsonSerializer.Deserialize<SavedLayout>(json, JsonOpts); }
        catch { return null; }
    }
}
