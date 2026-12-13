using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Media;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;

namespace Genie.App.Settings;

/// <summary>
/// User-tweakable visual settings for the game text display. Stored as JSON
/// in the app's <c>Config\display.json</c> file.
///
/// Property changes push immediately into <see cref="Application.Resources"/>
/// so any control bound via <c>DynamicResource</c> repaints live without
/// needing the data layer to raise per-line property-changed notifications.
/// </summary>
public sealed class DisplaySettings : ReactiveObject
{
    // ── Resource keys (referenced from AXAML via {DynamicResource ...}) ───────

    public const string GameBrushKey      = "GameBrush";
    public const string EchoBrushKey      = "EchoBrush";
    public const string GameFontFamilyKey = "GameFontFamily";
    public const string GameFontSizeKey   = "GameFontSize";
    public const string EchoFontStyleKey  = "EchoFontStyle";


    // ── Persisted properties (stored as hex strings / primitives) ─────────────

    [Reactive] public string GameColorHex  { get; set; } = "#CCCCCC";

    /// <summary>
    /// Name of the active UI theme (#20) — a built-in preset ("Dark",
    /// "Light", "Solarized Dark", …) or a custom theme from
    /// <c>Config/Themes/*.json</c>. Applied at startup by
    /// <c>Theming.ThemeService.ApplyStartup()</c> (chrome + Fluent variant
    /// only — game-text colours below stay authoritative so user tweaks
    /// survive relaunches). Empty/unknown falls back to "Dark".
    /// </summary>
    [Reactive] public string ThemeName { get; set; } = "Dark";
    [Reactive] public bool   EchoItalic    { get; set; } = true;
    [Reactive] public string FontFamily    { get; set; } = "Consolas,Courier New,monospace";
    [Reactive] public double FontSize      { get; set; } = 13d;

    /// <summary>
    /// Legacy: the Mapper canvas background before it moved into the
    /// <c>automapper.panel</c> preset (public #406). Read once on upgrade: a
    /// colour the user picked is copied into the preset, then this is cleared
    /// and no longer written. Null in a current display.json.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? MapBackgroundHex { get; set; }

    /// <summary>
    /// Legacy: the map's label text colour before it moved into the
    /// <c>automapper.panel</c> preset (public #406). Migrated and cleared like
    /// <see cref="MapBackgroundHex"/>.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? MapTextHex { get; set; }

    /// <summary>The one-time ui.* preset upgrade has run (public #406): saved
    /// presets holding Genie 4's stock chrome colours were set to Default. See
    /// <c>MainWindowViewModel.UpgradeUiPresets</c>.</summary>
    public bool UiPresetsUpgraded { get; set; }

    /// <summary>The one-time vitals preset upgrade has run (public #406): saved
    /// health/mana/stamina/spirit/concentration presets still holding Genie 5's
    /// old stock colours were reset to the current defaults. See
    /// <see cref="Settings.StockPresetUpgrade"/>.</summary>
    public bool VitalsPresetsUpgraded { get; set; }

    /// <summary>The one-time vitals track move has run (public #461): a saved
    /// vitals preset's background (the bar's track until then) was moved to its
    /// <c>&lt;bar&gt;.track</c> preset. See
    /// <see cref="Settings.StockPresetUpgrade.MoveVitalsTracks"/>.</summary>
    public bool VitalsTracksMoved { get; set; }

    /// <summary>The one-time roundtime preset upgrade has run: a saved
    /// <c>roundtime</c> preset still holding Genie 5's old stock Aqua on
    /// <c>#00004B</c> was reset to the current default (MediumBlue, Genie 4's).</summary>
    public bool RoundtimePresetUpgraded { get; set; }

    /// <summary>Show the on-map colour legend (#157). Default on.</summary>
    [Reactive] public bool   ShowMapLegend { get; set; } = true;

    // ── Compact-map options (#450) — the Mapper as a small docked minimap ──
    /// <summary>The Mapper's Details flyout slides out when the pointer crosses
    /// its strip. Off = it opens only when the strip is clicked. Default on.</summary>
    [Reactive] public bool   MapDetailsOnHover { get; set; } = true;

    /// <summary>Show the toolbar above the map (zone, level, zoom, edit). Default on.</summary>
    [Reactive] public bool   ShowMapToolbar { get; set; } = true;

    /// <summary>Show the status strip below the map (room title, exit buttons,
    /// less-obvious paths). Default on.</summary>
    [Reactive] public bool   ShowMapStatusStrip { get; set; } = true;

    /// <summary>Right-click on a room starts the walk at once instead of opening
    /// the Go Here menu. Default off: the menu guards against a mis-click
    /// starting a long walk.</summary>
    [Reactive] public bool   MapRightClickWalks { get; set; }

    /// <summary>
    /// Sort order for the Mapper's zone dropdown: <c>"name"</c> (A–Z, default),
    /// <c>"recent"</c> (file last-write time, newest first), or <c>"number"</c>
    /// (numeric <c>MapNN</c> order — files not named <c>Map&lt;number&gt;…</c>,
    /// e.g. event maps like Hollow_Eve, sink to the bottom alphabetically).
    /// Stored as a stable key, not the UI label, so labels can be reworded.
    /// </summary>
    [Reactive] public string MapZoneSort { get; set; } = "name";

    /// <summary>
    /// Whether the Wrayth-style horizontal status bar (health/mana/stamina/spirit/
    /// concentration) is shown below the command bar. Independent of the dockable
    /// <c>VitalsTool</c>, so you can have both, either, or neither.
    /// </summary>
    [Reactive] public bool   ShowStatusBar { get; set; } = true;

    /// <summary>
    /// Whether the Icon Bar — the Genie 4 status-chip strip (posture, stunned,
    /// bleeding, hidden, invisible, webbed, joined, poisoned, diseased) — is
    /// shown below the vitals status bar. Default on (Genie 4 parity);
    /// Layout ▸ Icon Bar toggles it.
    /// </summary>
    [Reactive] public bool   ShowIconBar { get; set; } = true;

    /// <summary>Show the type-ahead pip counter beside the command input. Default on; Layout menu → "Type-Ahead Counter" hides it (pure UI — type-ahead tracking itself keeps running).</summary>
    [Reactive] public bool   ShowTypeAheadCounter { get; set; } = true;

    /// <summary>
    /// Whether docked panel groups show their banner — the accent bar above the
    /// content carrying the active panel's name (public #302 / #320).
    ///
    /// <para>It duplicates information the tab strip already carries: a group's
    /// tabs are always drawn, single-panel groups included, so the selected tab
    /// names the panel whether or not the banner is there. Turning it off gives
    /// the height back to the content, which matters most on short stacked
    /// panels where the two chrome bands can outweigh the text between them.</para>
    ///
    /// <para><b>Global, not per-panel</b>, because the banner belongs to the dock
    /// GROUP rather than to a window: the stream dock alone puts ten dockables
    /// behind one banner. A per-window setting would make the banner appear and
    /// disappear as the user switched tabs inside a group, moving the content
    /// under the pointer. Floating windows keep their own per-window
    /// Hide Title Bar (#181), which is unaffected by this.</para>
    ///
    /// <para><b>Trade-off:</b> the banner is also the drag handle for re-docking
    /// a group. While hidden, panels are moved by turning it back on first.</para>
    /// </summary>
    [Reactive] public bool   ShowWindowBanners { get; set; } = true;

    /// <summary>
    /// Genie 4 "Magic Panels" (<c>SetMagicPanels</c> / config key
    /// <c>Genie/HealthBar Magic</c>): whether the magic widgets are shown —
    /// the mana bar on the status bar (its column collapses so the other four
    /// vitals stretch, G4's 5 → 4 ColumnCount flip) plus the prepared-spell
    /// label and cast bar on the hands strip. Default on, like Genie 4;
    /// non-casters turn it off to reclaim the space. Toggle via
    /// View → Magic Panels.
    /// </summary>
    [Reactive] public bool   ShowMagicPanels { get; set; } = true;

    /// <summary>
    /// Combined spell timer: off (default) keeps Genie 4's two widgets, the
    /// "(N) Spell" label counting up and the separate cast bar counting down.
    /// On, the spell box itself is the cast bar: it fills with the
    /// <c>castbar</c> preset and empties over the prep time, and the seconds
    /// left go on the end of the label, "(N) Spell (M)". Toggle via
    /// Layout → Combined Spell Timer; rides on saved layouts.
    /// </summary>
    [Reactive] public bool   CombinedSpellTimer { get; set; }

    /// <summary>
    /// Whether the optional zone/room location line (the mapper's current zone
    /// + <c>$roomid</c>) is shown at the bottom of the window (#66). Opt-in (off
    /// by default) — handy for travel/scripting so you can always see where you
    /// are without opening the Mapper.
    /// </summary>
    [Reactive] public bool   ShowZoneRoomId { get; set; }

    /// <summary>
    /// For the zone/room location line (#66): when <c>true</c> the Zone field
    /// shows the numeric <c>$zoneid</c> (e.g. "33"); when <c>false</c> (default)
    /// it shows the zone name (e.g. "Riverhaven West Gate"). The Room field is
    /// always <c>$roomid</c>. Only meaningful when <see cref="ShowZoneRoomId"/>
    /// is on.
    /// </summary>
    [Reactive] public bool   ZoneRoomShowNumber { get; set; }

    /// <summary>
    /// Windowed (MDI) document mode — every panel becomes a free-floating
    /// child window inside the main window, à la Genie 4, instead of the
    /// tabbed/docked layout.
    /// <para>
    /// Deliberately <see cref="JsonIgnore"/>: the mode is NOT auto-persisted
    /// across restarts. It's session/layout state only — fresh launches start
    /// tabbed, and the windowed choice (with its per-window geometry) rides on
    /// a saved <see cref="SavedLayout"/> instead. Loading a layout sets this;
    /// the Window-menu toggle flips it for the current session.
    /// </para>
    /// </summary>
    [JsonIgnore]
    [Reactive] public bool   WindowedMode { get; set; }

    /// <summary>
    /// Name of the global layout preset auto-applied on connect when the
    /// connected profile has no <c>DefaultLayoutName</c> of its own (and for
    /// bare-credential connections). Empty means no global default — fall back
    /// to the built-in layout.
    /// <para>Defaults to "Strongbox", the shipped built-in that mirrors the
    /// classic out-of-box arrangement — so fresh installs carry a ★ default
    /// out of the box. Existing installs are untouched: their display.json
    /// already persists this key (usually ""), which wins over the default.</para>
    /// </summary>
    [Reactive] public string GlobalDefaultLayout { get; set; } = LayoutStore.ShippedDefaultLayoutName;

    /// <summary>
    /// Keep the main window above all other applications (binds
    /// <c>Window.Topmost</c>). Persisted here so it applies from the moment the
    /// window opens, before any session/core exists. Mirrored into the Genie 4
    /// parity key <c>settings.cfg alwaysontop</c> (<c>GenieConfig.AlwaysOnTop</c>)
    /// so <c>#config alwaysontop on|off</c> drives the same toggle — this
    /// display.json value is the authority when the two disagree.
    /// </summary>
    [Reactive] public bool AlwaysOnTop { get; set; }

    /// <summary>
    /// Keep every scrollbar at full width instead of letting it auto-hide to a
    /// thin line when idle (public #365). Global — see
    /// <see cref="ScrollBarAutoHide"/>. Mirrored into
    /// <c>settings.cfg alwaysshowscrollbars</c> (<c>GenieConfig.AlwaysShowScrollbars</c>)
    /// so <c>#config alwaysshowscrollbars on|off</c> drives it; this display.json
    /// value is the authority when the two disagree. Default off (stock Avalonia).
    /// </summary>
    [Reactive] public bool AlwaysShowScrollbars { get; set; }

    /// <summary>
    /// Whether the character's guild is appended to the window title
    /// ("Genie 5 — Connected — Name — Guild"). Off hides the guild slot even
    /// when a guild is known. Default on.
    /// </summary>
    [Reactive] public bool ShowGuildInTitle { get; set; } = true;

    /// <summary>
    /// Whether the Wrayth-style hands / prepared-spell strip is shown at all.
    /// Position (top vs. bottom) is controlled by <see cref="HandsAtBottom"/>.
    /// </summary>
    [Reactive] public bool   ShowHandsBar  { get; set; } = true;

    /// <summary>
    /// When the hands strip is visible, should it sit at the BOTTOM of the
    /// window (between the command bar and the vitals strip — Genie 4 style)
    /// or at the TOP (just below the menu bar). Default <c>true</c> = bottom,
    /// matching Genie 4 muscle memory. Toggle via Window → Hands Strip Position.
    /// </summary>
    [Reactive] public bool   HandsAtBottom { get; set; } = true;

    /// <summary>True iff the hands strip is positioned at the top.</summary>
    [JsonIgnore] public bool HandsAtTop      => !HandsAtBottom;

    /// <summary>True iff the hands strip is visible AND positioned at the top.</summary>
    [JsonIgnore] public bool ShowHandsTop    => ShowHandsBar && !HandsAtBottom;

    /// <summary>True iff the hands strip is visible AND positioned at the bottom.</summary>
    [JsonIgnore] public bool ShowHandsBottom => ShowHandsBar &&  HandsAtBottom;

    /// <summary>
    /// Toggles between two visual styles for the hands / status strip.
    /// <para>
    /// <c>false</c> (default) — the original Genie 5 "classic" strip: text
    /// L/R hand labels, six-badge text stance row, and an inline RT badge.
    /// </para>
    /// <para>
    /// <c>true</c> — the "enhanced" strip derived from dylb0t's Genie 5
    /// fork (icon set donated under GPL-3.0, see CREDITS.md). Adds the
    /// pixel-art compass rose, the posture sprite, and the status-effect
    /// icon strip alongside the existing hand / spell / stance widgets.
    /// </para>
    /// Toggled via <c>Window → Enhanced Hands Strip</c>. Persists per-user.
    /// </summary>
    [Reactive] public bool   UseEnhancedHandsStrip { get; set; }

    /// <summary>
    /// Show the rested-EXP gauge at the right end of the hands strip — a
    /// green / yellow / red bar of spendable 3x-learning time. Only appears
    /// once the server has sent a rested-EXP line (accounts without REXP never
    /// do). On by default; toggled via <c>Window → Rested EXP Bar</c>.
    /// </summary>
    [Reactive] public bool   ShowRestedExpBar { get; set; } = false;

    /// <summary>True iff the hands strip is visible at the top AND classic style.</summary>
    [JsonIgnore] public bool ShowHandsTopClassic     => ShowHandsTop    && !UseEnhancedHandsStrip;
    /// <summary>True iff the hands strip is visible at the top AND enhanced style.</summary>
    [JsonIgnore] public bool ShowHandsTopEnhanced    => ShowHandsTop    &&  UseEnhancedHandsStrip;
    /// <summary>True iff the hands strip is visible at the bottom AND classic style.</summary>
    [JsonIgnore] public bool ShowHandsBottomClassic  => ShowHandsBottom && !UseEnhancedHandsStrip;
    /// <summary>True iff the hands strip is visible at the bottom AND enhanced style.</summary>
    [JsonIgnore] public bool ShowHandsBottomEnhanced => ShowHandsBottom &&  UseEnhancedHandsStrip;

    /// <summary>
    /// When the character is in roundtime, where should the "⏱ N.Ns" badge
    /// render? <c>false</c> (default) = inline with the command bar at the
    /// bottom of the window, matching Genie 4's input row. <c>true</c> = as
    /// an inline sub-group on the hands strip alongside L/R/S, so all the
    /// "what's locked right now" indicators live together.
    /// </summary>
    [Reactive] public bool   RoundTimeOnHandsStrip { get; set; }

    /// <summary>Convenience inverse for radio-button binding in the Window menu.</summary>
    [JsonIgnore] public bool RoundTimeOnCommandBar => !RoundTimeOnHandsStrip;

    /// <summary>
    /// Keep the RT badge on screen when there is no roundtime, instead of
    /// collapsing it away. <c>false</c> (default) = the badge appears only
    /// while in RT, so neither the command bar nor the hands strip shifts
    /// during ordinary play. <c>true</c> = the badge stays in whichever
    /// position <see cref="RoundTimeOnHandsStrip"/> picks, dimmed and
    /// reading 0.0s when idle, so the input row never jumps sideways as RT
    /// starts and ends. Toggle via Layout → Roundtime → Keep Visible.
    /// Also rides on saved layouts (<c>SavedLayout.KeepRoundTimeVisible</c>).
    /// </summary>
    [Reactive] public bool   KeepRoundTimeVisible { get; set; }

    /// <summary>The <see cref="RoundTimeStyle"/> values (#404).</summary>
    public static class RoundTimeStyles
    {
        /// <summary>The red "⏱ N.Ns" badge, no fill — the default.</summary>
        public const string Badge          = "Badge";
        /// <summary>The same red badge with a fill behind the timer that shrinks
        /// from full to empty over the RT.</summary>
        public const string CountdownBadge = "CountdownBadge";
        /// <summary>Genie 4's bar: shrinking fill with the seconds left on it,
        /// coloured by the <c>roundtime</c> preset.</summary>
        public const string CountdownBar   = "CountdownBar";

        /// <summary>A known style, or <see cref="Badge"/> for anything else.</summary>
        public static string Normalize(string? s) => s switch
        {
            CountdownBadge => CountdownBadge,
            CountdownBar   => CountdownBar,
            _              => Badge,
        };
    }

    /// <summary>
    /// How the roundtime indicator is drawn (#404), in whichever position
    /// <see cref="RoundTimeOnHandsStrip"/> picks. One of
    /// <see cref="RoundTimeStyles"/>: <c>Badge</c> (default, the red text
    /// badge), <c>CountdownBadge</c> (that badge with a fill that shrinks over
    /// the RT) or <c>CountdownBar</c> (Genie 4's bar, coloured by the
    /// <c>roundtime</c> preset: foreground = fill, background = track). Pick via
    /// Layout → Roundtime. Also rides on saved layouts
    /// (<c>SavedLayout.RoundTimeStyle</c>).
    /// </summary>
    [Reactive] public string RoundTimeStyle { get; set; } = RoundTimeStyles.Badge;

    /// <summary>Menu radio / visibility helpers for <see cref="RoundTimeStyle"/>.</summary>
    [JsonIgnore] public bool RoundTimeStyleBadge          => RoundTimeStyles.Normalize(RoundTimeStyle) == RoundTimeStyles.Badge;
    [JsonIgnore] public bool RoundTimeStyleCountdownBadge => RoundTimeStyles.Normalize(RoundTimeStyle) == RoundTimeStyles.CountdownBadge;
    [JsonIgnore] public bool RoundTimeStyleCountdownBar   => RoundTimeStyles.Normalize(RoundTimeStyle) == RoundTimeStyles.CountdownBar;
    /// <summary>Either badge style (the red badge is shown, with or without fill).</summary>
    [JsonIgnore] public bool RoundTimeStyleAnyBadge       => !RoundTimeStyleCountdownBar;

    /// <summary>
    /// Where the Script Bar (the running-script chip strip) docks.
    /// <c>true</c> (default) = BOTTOM, between the hands strip and the command
    /// bar, which is where the strip has sat since it shipped.
    /// <c>false</c> = TOP, immediately below the menu bar — Genie 4's own
    /// default (<c>Genie/ScriptBar Dock=Top</c>, FormMain.cs:2389) and where
    /// long-time users look for the running-script list (#357).
    /// Toggle via Layout -> Script Bar Position.
    /// </summary>
    [Reactive] public bool   ScriptBarAtBottom { get; set; } = true;

    /// <summary>Convenience inverse for radio-button binding in the Layout menu.</summary>
    [JsonIgnore] public bool ScriptBarAtTop => !ScriptBarAtBottom;

    /// <summary>
    /// Whether the Script Bar may show at all (public #349). Genie 4's
    /// <c>ShowScriptBarToolStripMenuItem</c> was a checkable parent, so the
    /// strip could be hidden outright; Genie 5 was auto-hide-when-empty only,
    /// which means a user running a long script had no way to reclaim the row.
    /// <c>true</c> (default) keeps today's behaviour exactly — visible while
    /// something is running.
    /// </summary>
    [Reactive] public bool   ShowScriptBar { get; set; } = true;

    /// <summary>
    /// Where the Icon Bar (posture + condition chips) docks. <c>true</c>
    /// (default) = BOTTOM, below the vitals strip, where it has always sat.
    /// <c>false</c> = TOP, below the menu — Genie 4 gave the Icon Bar its own
    /// Dock Top / Dock Bottom submenu (#349).
    /// </summary>
    [Reactive] public bool   IconBarAtBottom { get; set; } = true;

    /// <summary>Convenience inverse for radio-button binding in the Layout menu.</summary>
    [JsonIgnore] public bool IconBarAtTop => !IconBarAtBottom;

    /// <summary>
    /// Where the vitals / Health strip docks. <c>true</c> (default) = BOTTOM,
    /// the Wrayth-style strip at the foot of the window. <c>false</c> = TOP —
    /// Genie 4's <c>HealthBar</c> had the same Dock Top / Dock Bottom pair
    /// (#349).
    /// </summary>
    [Reactive] public bool   StatusBarAtBottom { get; set; } = true;

    /// <summary>Convenience inverse for radio-button binding in the Layout menu.</summary>
    [JsonIgnore] public bool StatusBarAtTop => !StatusBarAtBottom;

    /// <summary>True iff the Icon Bar renders in its TOP slot.</summary>
    [JsonIgnore] public bool ShowIconBarTop    => ShowIconBar && !IconBarAtBottom;
    /// <summary>True iff the Icon Bar renders in its BOTTOM slot.</summary>
    [JsonIgnore] public bool ShowIconBarBottom => ShowIconBar &&  IconBarAtBottom;

    /// <summary>True iff the vitals strip renders in its TOP slot.</summary>
    [JsonIgnore] public bool ShowStatusBarTop    => ShowStatusBar && !StatusBarAtBottom;
    /// <summary>True iff the vitals strip renders in its BOTTOM slot.</summary>
    [JsonIgnore] public bool ShowStatusBarBottom => ShowStatusBar &&  StatusBarAtBottom;

    // ── Per-tag visibility filters (Window → Game Window menu) ────────────
    // Each flag gates one class of line in the main Game window:
    //   ShowGameText   — server-emitted text (room descriptions, combat, NPC speech, …)
    //   ShowEchoText   — typed commands echoed back ("> look", "> n", etc.)
    //   ShowScriptText — script-lifecycle + diagnostic lines ([script] X done, [recorder] …)
    // Defaults to all-visible. The filters run at the GameTextViewModel
    // subscription site, so disabling a class hides BOTH new lines and
    // (after a re-tokenize pass) already-rendered ones.
    [Reactive] public bool ShowGameText   { get; set; } = true;
    [Reactive] public bool ShowEchoText   { get; set; } = true;
    [Reactive] public bool ShowScriptText { get; set; } = true;

    /// <summary>
    /// Absolute path to the user's preferred text editor for "Edit Script"
    /// actions (the pencil button in the Script Bar, plus the
    /// <c>#edit &lt;name&gt;</c> command). When empty (the default) we fall
    /// back to the OS default `.cmd`-file handler via shell launch — usually
    /// Notepad on Windows, TextEdit on macOS, the system default on Linux.
    /// <para>
    /// Genie 4 stored this as <c>editor</c> in settings.cfg; same field,
    /// JSON-serialised. Typical values: <c>C:\Program Files\Notepad++\notepad++.exe</c>,
    /// <c>/usr/bin/code</c>, <c>/Applications/Visual Studio Code.app</c>.
    /// </para>
    /// </summary>
    [Reactive] public string EditorPath { get; set; } = "";

    /// <summary>
    /// Genie 4's Mono Font (<c>Config.MonoFont</c>, <c>Genie/Windows/MonoFont</c>):
    /// the font for DR's <c>&lt;output class="mono"&gt;</c> blocks (EXP, maps,
    /// appraisals, stat tables) and <c>#echo mono</c>, so their columns line up
    /// whatever the window font is (#395). A comma list; the first installed font
    /// wins, and <c>monospace</c> asks the system for its monospace font.
    /// Set in Edit → Display Settings.
    /// </summary>
    [Reactive] public string MonoFontFamily { get; set; } = DefaultMonoFontFamily;

    /// <summary>The <see cref="MonoFontFamily"/> default: Consolas on Windows,
    /// Courier New on macOS, the system monospace font (fontconfig) on Linux.</summary>
    public const string DefaultMonoFontFamily = "Consolas,Courier New,monospace";

    /// <summary>Size of the mono font. 0 (the default) draws mono blocks at the
    /// window's own font size, as Genie 5 always has; Genie 4 gave the mono font
    /// its own size.</summary>
    [Reactive] public double MonoFontSize   { get; set; }

    /// <summary>
    /// True once the user has clicked "Don't ask again" on the Mapper's
    /// "Fetch your skills?" prompt. The prompt suggests running `skills`
    /// so the skill-weighted pathfinder has data to filter exits with;
    /// some users don't care and want it to stop nagging. Persisted so
    /// the choice survives restarts.
    /// </summary>
    [Reactive] public bool SkillsPromptDismissed { get; set; } = false;

    /// <summary>
    /// Whether a modal "Disconnected" popup is shown when a session ends and is
    /// not auto-reconnecting (server <c>exit</c>/<c>quit</c>, manual disconnect,
    /// or a dead link that won't recover) — Genie 4 parity for unmissable
    /// leave-game feedback (#114). The timestamped <c>disconnected</c> line in
    /// the Game window is always emitted regardless of this flag; this only
    /// gates the extra popup. Off by default (public #555): Genie 4 had no popup,
    /// and the line already says it. Toggle via Layout → Disconnect Popup or
    /// <c>#config disconnectpopup on|off</c> (<c>GenieConfig.DisconnectPopup</c>,
    /// kept in step). A display.json saved before #555 keeps its value.
    /// </summary>
    [Reactive] public bool ShowDisconnectPopup { get; set; }

    // ── Wiring: push into Application.Resources whenever anything changes ────

    [JsonIgnore]
    public bool IsApplied { get; private set; }

    /// <summary>
    /// Hook this once at app startup. Initial values are pushed to resources,
    /// then any later property change is propagated automatically.
    /// </summary>
    public void Apply()
    {
        PushAll();
        this.WhenAnyValue(
                x => x.GameColorHex,
                x => x.EchoItalic,
                x => x.FontFamily,
                x => x.FontSize,
                x => x.MonoFontFamily,
                x => x.MonoFontSize)
            .Subscribe(_ =>
            {
                PushAll();
                // Force already-rendered lines to repaint with the new
                // values. Each TextLine bakes its brushes into Avalonia
                // `Run` inlines at tokenization time, so a change to
                // GameBrush / GameFontFamily / GameFontSize doesn't
                // retroactively recolour existing inlines. Re-running
                // tokenization rebuilds every line with fresh brushes /
                // fonts derived from the new resources.
                //
                // Piggybacks on the highlight pipeline's existing
                // notification — GameTextViewModel already subscribes to
                // UserHighlights.RulesChanged → RetokenizeAllLines.
                // Reusing that path avoids a parallel event bus for
                // settings-driven repaints.
                Highlighting.UserHighlights.NotifyRulesChanged();
            });

        // Banner visibility can't be styled: Dock's chrome template pins the
        // header's IsVisible above style precedence, so it has to be assigned as a
        // local value on each live chrome (see Docking.BannerChrome). Pushed here
        // on every change so the menu item takes effect immediately rather than at
        // next launch, and once now so a persisted "off" applies at startup.
        this.WhenAnyValue(x => x.ShowWindowBanners)
            .Subscribe(Genie.App.Docking.BannerChrome.SetVisible);

        // Same shape for #365: pushed now so a persisted "on" applies at startup,
        // and on every change so the setting takes effect without a restart.
        this.WhenAnyValue(x => x.AlwaysShowScrollbars)
            .Subscribe(ScrollBarAutoHide.SetAlwaysVisible);

        // The hands-strip visibility/position bools are computed properties
        // (JsonIgnore — derived from ShowHandsBar + HandsAtBottom). ReactiveUI's
        // [Reactive] only fires PropertyChanged for the underlying field, so the
        // derived getters won't refresh their bindings on their own. Re-raise
        // PropertyChanged for the derivatives whenever either underlying flips.
        this.WhenAnyValue(x => x.ShowHandsBar, x => x.HandsAtBottom, x => x.UseEnhancedHandsStrip)
            .Subscribe(_ =>
            {
                this.RaisePropertyChanged(nameof(HandsAtTop));
                this.RaisePropertyChanged(nameof(ShowHandsTop));
                this.RaisePropertyChanged(nameof(ShowHandsBottom));
                this.RaisePropertyChanged(nameof(ShowHandsTopClassic));
                this.RaisePropertyChanged(nameof(ShowHandsTopEnhanced));
                this.RaisePropertyChanged(nameof(ShowHandsBottomClassic));
                this.RaisePropertyChanged(nameof(ShowHandsBottomEnhanced));
            });

        // RoundTimeOnCommandBar is JsonIgnore + derived, so it doesn't fire on
        // its own. Re-raise PropertyChanged for it whenever the underlying
        // RoundTimeOnHandsStrip flips so the menu's command-bar radio button
        // refreshes too.
        this.WhenAnyValue(x => x.RoundTimeOnHandsStrip)
            .Subscribe(_ => this.RaisePropertyChanged(nameof(RoundTimeOnCommandBar)));

        // Same for the derived RoundTimeStyle flags (#404).
        this.WhenAnyValue(x => x.RoundTimeStyle)
            .Subscribe(_ =>
            {
                this.RaisePropertyChanged(nameof(RoundTimeStyleBadge));
                this.RaisePropertyChanged(nameof(RoundTimeStyleCountdownBadge));
                this.RaisePropertyChanged(nameof(RoundTimeStyleCountdownBar));
                this.RaisePropertyChanged(nameof(RoundTimeStyleAnyBadge));
            });

        // Same for ScriptBarAtTop (JsonIgnore + derived) so the Layout menu's
        // Top radio button refreshes when the position flips (#357).
        // #349: the Icon Bar / vitals strip compound slot flags are computed,
        // so their inputs have to raise them explicitly or the realized slot
        // never moves.
        this.WhenAnyValue(x => x.ShowIconBar, x => x.IconBarAtBottom)
            .Subscribe(_ =>
            {
                this.RaisePropertyChanged(nameof(IconBarAtTop));
                this.RaisePropertyChanged(nameof(ShowIconBarTop));
                this.RaisePropertyChanged(nameof(ShowIconBarBottom));
            });

        this.WhenAnyValue(x => x.ShowStatusBar, x => x.StatusBarAtBottom)
            .Subscribe(_ =>
            {
                this.RaisePropertyChanged(nameof(StatusBarAtTop));
                this.RaisePropertyChanged(nameof(ShowStatusBarTop));
                this.RaisePropertyChanged(nameof(ShowStatusBarBottom));
            });

        this.WhenAnyValue(x => x.ScriptBarAtBottom)
            .Subscribe(_ => this.RaisePropertyChanged(nameof(ScriptBarAtTop)));
        IsApplied = true;
    }

    private void PushAll()
    {
        var res = Application.Current?.Resources;
        if (res is null) return;

        res[GameBrushKey]      = MakeBrush(GameColorHex, fallback: Colors.LightGray);
        // Echo lines are coloured by their preset (inputuser / inputother /
        // scriptecho, public #406); this is only the colour for a preset set to
        // "Default", which — as for every preset — is the normal text colour.
        res[EchoBrushKey]      = MakeBrush(GameColorHex, fallback: Colors.LightGray);
        res[GameFontFamilyKey] = new FontFamily(FontFamily);
        res[GameFontSizeKey]   = FontSize;
        res[EchoFontStyleKey]  = EchoItalic ? Avalonia.Media.FontStyle.Italic : Avalonia.Media.FontStyle.Normal;

        ViewModels.TextLine.MonoFont = Controls.FontChain.Resolve(
            string.IsNullOrWhiteSpace(MonoFontFamily) ? DefaultMonoFontFamily : MonoFontFamily);
        ViewModels.TextLine.MonoFontSize = MonoFontSize > 0 ? MonoFontSize : null;
    }

    private static IBrush MakeBrush(string hex, Color fallback)
        => new SolidColorBrush(Color.TryParse(hex, out var c) ? c : fallback);

    // ── JSON persistence ──────────────────────────────────────────────────────

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static DisplaySettings Load(string path)
    {
        if (!File.Exists(path)) return new DisplaySettings();
        try
        {
            return JsonSerializer.Deserialize<DisplaySettings>(File.ReadAllText(path), Json)
                   ?? new DisplaySettings();
        }
        catch
        {
            return new DisplaySettings();
        }
    }

    public void Save(string path)
        => File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
}
