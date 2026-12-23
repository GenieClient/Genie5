using System.Reactive;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Dock.Model.Controls;
using Dock.Model.Core;
using Genie.App.Diagnostics;
using Genie.App.Docking;
using Genie.App.Highlighting;
using Genie.App.Settings;
using Genie.Core;
using Genie.Core.Aliases;
using Genie.Core.Capture;
using Genie.Core.Classes;
using Genie.Core.Connection;
using Genie.Core.Dialogs;
using Genie.Core.Events;
using Genie.Core.Gags;
using Genie.Core.Highlights;
using Genie.Core.Layout;
using Genie.Core.Macros;
using Genie.Core.Persistence;
using Genie.Core.Profiles;
using Genie.Core.Runtime;
using Genie.Core.Shunts;
using Genie.Core.Substitutes;
using Genie.Core.Triggers;
using Genie.Core.Variables;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;

namespace Genie.App.ViewModels;

public class MainWindowViewModel : ReactiveObject, IActivatableViewModel
{
    public ViewModelActivator Activator { get; } = new();

    // ── Sub-ViewModels ────────────────────────────────────────────────────────

    public GameTextViewModel   GameText   { get; } = new();
    public VitalsViewModel     Vitals     { get; } = new();
    public RoomViewModel       Room       { get; } = new();
    public InventoryViewModel  Inventory  { get; } = new();
    public MapperViewModel     Mapper     { get; } = new();
    public CommandViewModel    Command    { get; }
    public StreamTabsViewModel StreamTabs { get; } = new();
    public ExperienceViewModel Experience { get; } = new();
    public ActiveSpellsViewModel ActiveSpells { get; } = new();
    public TimeTrackerViewModel TimeTracker { get; } = new();
    public InventoryViewViewModel InventoryView { get; } = new();
    public ScriptBarViewModel  ScriptBar  { get; } = new();

    /// <summary>Backs the top-level Alterations menu and its designer dialog —
    /// the Genie 4 Alteration Buddy plugin brought in as a first-class feature.
    /// Not a dockable panel: nothing here tracks the session (see the type's
    /// own remarks).</summary>
    public AlterationsViewModel Alterations { get; } = new();

    /// <summary>Backs the dockable Scripts panel (running list with per-script
    /// Stop, a Start… picker, and the script output log). Distinct from
    /// <see cref="ScriptBar"/>, which is the always-on bottom strip.</summary>
    public ScriptsViewModel    Scripts    { get; } = new();

    /// <summary>Backs the dockable Scene panel — DR room/scene artwork
    /// (<c>&lt;resource picture&gt;</c>), gated by <c>showimages</c>.</summary>
    public SceneViewModel      Scene      { get; } = new();

    /// <summary>Backs the dockable Mobs panel — creatures in the room (#86).</summary>
    public MobsViewModel       Mobs       { get; } = new();

    /// <summary>Backs the dockable Players panel — other players in the room (#86).</summary>
    public PlayersViewModel    Players    { get; } = new();

    /// <summary>Backs the dockable Objects panel — what's on the ground (#329).</summary>
    public ObjectsViewModel    Objects    { get; } = new();

    /// <summary>Backs the dockable Raw XML panel — verbatim live server stream
    /// for parser dev / protocol debugging (#14). Hidden by default.</summary>
    public RawXmlViewModel     RawXml     { get; } = new();

    /// <summary>Backs the dockable Injuries panel — body-silhouette wound/scar
    /// display from the server's injuries dialog (#18). Hidden by default.</summary>
    public InjuriesViewModel   Injuries   { get; } = new();
    /// <summary>Backs the dockable Healing panel — the Empath healing console
    /// fed by perceive-health readings (public #263). Hidden by default.</summary>
    public HealingViewModel    Healing    { get; } = new();

    /// <summary>Backs the dockable Analytics panel — skill-history charts
    /// (XP/hour, gain curves, session comparison) over the local recorder's
    /// data. Hidden by default.</summary>
    public AnalyticsViewModel  Analytics  { get; } = new();

    /// <summary>
    /// Global layout presets, shared across every character —
    /// <c>{AppData}/Genie5/Layouts/</c>. Always present.
    /// </summary>
    private Settings.LayoutStore _globalLayouts = null!;

    /// <summary>
    /// Per-profile layout presets for the connected saved profile —
    /// <c>Profiles/{Char}-{Acct}/Layouts/</c>. Null when not connected, or
    /// connected via bare credentials (no saved profile to scope to).
    /// </summary>
    private Settings.LayoutStore? _profileLayouts;

    /// <summary>Name of the layout on screen: the last one loaded or saved.
    /// Null before any, and after a reset. Save Layout As suggests it.</summary>
    private string? _loadedLayoutName;


    /// <summary>Current set of saved layouts, refreshed for the Layout
    /// menu each time it opens. ObservableCollection so the menu's
    /// ItemsControl picks up additions / deletions live. Each item wraps
    /// the layout name together with a pre-bound <see cref="LoadLayoutCommand"/>
    /// reference so the menu DataTemplate can bind without an ancestor
    /// cast — see <see cref="LayoutMenuItem"/>. The list ends with a
    /// separator and the Browse entry.</summary>
    public System.Collections.ObjectModel.ObservableCollection<LayoutMenuItem> SavedLayouts { get; }
        = new();

    // ── Docking ───────────────────────────────────────────────────────────────

    [Reactive] public IRootDock? DockLayout  { get; private set; }
    public IFactory?  DockFactory { get; private set; }

    // ── Connection state ──────────────────────────────────────────────────────

    [Reactive] public string             ConnectionStatus { get; private set; } = "Disconnected";
    [Reactive] public bool               IsConnected      { get; private set; }

    /// <summary>Padlock glyph for the status bar showing the login transport:
    /// 🔒 = TLS (encrypted), 🔓 = plaintext (TLS unavailable), "" = N/A /
    /// disconnected. <see cref="ConnectionSecurityTip"/> is the hover text.</summary>
    [Reactive] public string             ConnectionSecurity    { get; private set; } = "";
    [Reactive] public string             ConnectionSecurityTip { get; private set; } = "";

    /// <summary>
    /// Profile that backs the current (or most recent) connection. Set by
    /// <see cref="ConnectAsync"/> when a saved profile was picked in the Connect
    /// dialog. Drives per-profile config storage paths and the title bar.
    /// </summary>
    [Reactive] public ConnectionProfile? ConnectedProfile { get; internal set; }   // internal for tests

    /// <summary>
    /// The <see cref="ConnectionConfig"/> used by the most recent successful
    /// connect (or attempt). Survives disconnect so reopening the Connect
    /// dialog can pre-fill the just-used credentials — important for the
    /// bare-credential / no-saved-profile path where, without this, the
    /// dialog would fall back to auto-selecting some saved profile instead
    /// of showing what the user just typed.
    /// </summary>
    public ConnectionConfig? LastConnectionConfig { get; private set; }

    // ── Commands & interactions ───────────────────────────────────────────────

    public Interaction<Unit, ConnectResult?>              ShowConnectDialog        { get; } = new();
    public Interaction<DisplaySettings, bool>             ShowDisplaySettingsDialog{ get; } = new();
    public Interaction<ConfigurationViewModel, Unit>      ShowConfigurationDialog  { get; } = new();
    public Interaction<Genie4ImportViewModel, Unit>       ShowGenie4ImportDialog   { get; } = new();
    public Interaction<EditExitViewModel, bool>           ShowEditExitDialog       { get; } = new();
    public Interaction<LinkRoomsViewModel, bool>          ShowLinkRoomsDialog      { get; } = new();
    public Interaction<ZoneConnectionsViewModel, Unit>    ShowZoneConnectionsDialog{ get; } = new();
    public ReactiveCommand<Unit, Unit>                    ConnectCommand           { get; }
    public ReactiveCommand<Unit, Unit>                    DisconnectCommand        { get; }
    public ReactiveCommand<Unit, Unit>                    DisplaySettingsCommand   { get; }
    public ReactiveCommand<Unit, Unit>                    ConfigurationCommand     { get; }
    public ReactiveCommand<Unit, Unit>                    Genie4ImportCommand      { get; }
    public ReactiveCommand<Unit, Unit>                    ZoneConnectionsCommand   { get; }
    public ReactiveCommand<Unit, Unit>                    SaveLayoutAsCommand      { get; }
    public ReactiveCommand<Unit, Unit>                    SaveDefaultLayoutCommand { get; }
    /// <summary>Layout ▸ Save Default Layout ▸ For &lt;Character&gt; (public #506).</summary>
    public ReactiveCommand<Unit, Unit>                    SaveDefaultLayoutForCharacterCommand { get; }
    /// <summary>Layout ▸ Save Default Layout ▸ For All Characters (public #506).</summary>
    public ReactiveCommand<Unit, Unit>                    SaveDefaultLayoutForAllCommand { get; }
    /// <summary>Layout ▸ Save Sized Default Layout ▸ For &lt;Character&gt; (public #493).</summary>
    public ReactiveCommand<Unit, Unit>                    SaveSizedDefaultLayoutForCharacterCommand { get; }
    /// <summary>Layout ▸ Save Sized Default Layout ▸ For All Characters (public #493).</summary>
    public ReactiveCommand<Unit, Unit>                    SaveSizedDefaultLayoutForAllCommand { get; }
    public ReactiveCommand<LayoutMenuItem, Unit>          LoadLayoutCommand        { get; }
    /// <summary>Load Layout ▸ Browse for Layout: pick a layout file anywhere
    /// on disk. Takes the menu entry like its neighbours; it is not used.</summary>
    public ReactiveCommand<LayoutMenuItem, Unit>          BrowseLayoutCommand      { get; }
    public ReactiveCommand<Unit, Unit>                    RefreshLayoutListCommand { get; }
    public ReactiveCommand<Unit, Unit>                    ManageLayoutsCommand     { get; }
    public Interaction<ManageLayoutsViewModel, Unit>      ShowManageLayoutsDialog  { get; } = new();

    // ── Edit → Theme (#20) ──────────────────────────────────────────────────
    /// <summary>Theme presets + custom themes; rebuilt on menu open so radio
    /// checks and newly-dropped Config/Themes files stay fresh.</summary>
    public System.Collections.ObjectModel.ObservableCollection<ThemeMenuItem> ThemeMenuItems { get; }
        = new();
    public ReactiveCommand<ThemeMenuItem, Unit>           ApplyThemeCommand        { get; }
    public ReactiveCommand<Unit, Unit>                    SaveThemeAsCommand       { get; }
    public ReactiveCommand<Unit, Unit>                    EditThemeCommand         { get; }
    public ReactiveCommand<Unit, Unit>                    ResetThemeCommand        { get; }
    public ReactiveCommand<Unit, Unit>                    RefreshThemeListCommand  { get; }
    /// <summary>Input = suggested name; output = chosen name or null (cancel).</summary>
    public Interaction<string, string?>                   ShowThemeNamePrompt      { get; } = new();
    /// <summary>Theme editor dialog; output = true when the user saved.</summary>
    public Interaction<ThemeEditorViewModel, bool>        ShowThemeEditorDialog    { get; } = new();
    /// <summary>Theme registry + apply pipeline. Created right after
    /// <see cref="Display"/> loads; startup-applies the persisted theme.</summary>
    public Theming.ThemeService Themes { get; }

    /// <summary>Preset colour reads/writes for editors outside the Presets tab
    /// (public #406). Null until the core exists.</summary>
    public Settings.PresetColorStore? PresetColors { get; private set; }

    // ── Help menu (Updates) ─────────────────────────────────────────────────
    public ReactiveCommand<Unit, Unit>                    ShowUpdatesCommand       { get; }
    public Interaction<UpdatesDialogViewModel, Unit>      ShowUpdatesDialog        { get; } = new();

    // ── Help menu (About) ───────────────────────────────────────────────────
    public ReactiveCommand<Unit, Unit>                    ShowAboutCommand         { get; }
    public Interaction<Unit, Unit>                        ShowAboutDialog          { get; } = new();
    public ReactiveCommand<Unit, Unit>                    ShowChangelogCommand     { get; }
    public Interaction<Unit, Unit>                        ShowChangelogDialog      { get; } = new();
    public ReactiveCommand<Unit, Unit>                    ShowMapperSettingsCommand{ get; }
    public Interaction<Unit, Unit>                        ShowMapperSettingsDialog { get; } = new();

    // ── Alterations menu ──────────────────────────────────────────────────────
    /// <summary>Alterations ▸ Open Designer. The int payload is the library index
    /// to load on open, or -1 for a blank design; the Saved Designs submenu uses
    /// it to jump straight to an entry.</summary>
    public ReactiveCommand<Unit, Unit>                    ShowAlterationDesignerCommand { get; }
    public ReactiveCommand<int,  Unit>                    OpenAlterationCommand         { get; }
    public Interaction<int, Unit>                         ShowAlterationDesignerDialog  { get; } = new();
    /// <summary>Alterations ▸ Import from Genie 4 — merges an Alteration Buddy
    /// <c>alterations.csv</c> into the library.</summary>
    public ReactiveCommand<Unit, Unit>                    ImportAlterationsCommand      { get; }
    /// <summary>Alterations ▸ Export for Genie 4.</summary>
    public ReactiveCommand<Unit, Unit>                    ExportAlterationsCommand      { get; }
    /// <summary>Alterations ▸ Reload Library — pick up a hand-edited file.</summary>
    public ReactiveCommand<Unit, Unit>                    ReloadAlterationsCommand      { get; }
    /// <summary>Alterations ▸ Open Library Folder.</summary>
    public ReactiveCommand<Unit, Unit>                    OpenAlterationsFolderCommand  { get; }
    /// <summary>Alterations ▸ Alteration Guide (Elanthipedia).</summary>
    public ReactiveCommand<Unit, Unit>                    OpenAlterationGuideCommand    { get; }
    /// <summary>Alterations ▸ The Witch's Workshop — the community design
    /// reference Alteration Buddy linked from its own form.</summary>
    public ReactiveCommand<Unit, Unit>                    OpenWitchsWorkshopCommand     { get; }

    /// <summary>Fired on a session-ending disconnect (one that is NOT
    /// auto-reconnecting) when <see cref="DisplaySettings.ShowDisconnectPopup"/>
    /// is on — surfaces a modal "Disconnected" notice for unmissable leave-game
    /// feedback (#114). The string payload is the notice body.</summary>
    public Interaction<string, Unit>                      ShowDisconnectNotice     { get; } = new();

    /// <summary>Opens the community Discord invite in the user's default browser.
    /// Cross-platform via <c>UseShellExecute = true</c>; same pattern the parser
    /// uses for <c>&lt;a href&gt;</c> links from the game stream.</summary>
    public ReactiveCommand<Unit, Unit>                    OpenDiscordCommand       { get; }

    // ── Scripts menu (Genie 4 parity) ───────────────────────────────────────
    // Routes through ICommandHost methods on the live core. None of these
    // commands take parameters; the parameterised one (TraceAllScripts)
    // takes an integer-as-string from the menu CommandParameter.
    public ReactiveCommand<Unit, Unit>                    ListRunningScriptsCommand { get; }
    public ReactiveCommand<Unit, Unit>                    PauseAllScriptsCommand    { get; }
    public ReactiveCommand<Unit, Unit>                    ResumeAllScriptsCommand   { get; }
    public ReactiveCommand<Unit, Unit>                    AbortAllScriptsCommand    { get; }
    public ReactiveCommand<string, Unit>                  TraceAllScriptsCommand    { get; }
    public ReactiveCommand<Unit, Unit>                    OpenScriptsFolderCommand  { get; }

    // ── Help menu (external links) ──────────────────────────────────────────
    // Ported from the Genie 4 Help menu (Forms/FormMain). Each opens a URL in
    // the user's default browser via OpenUrl(). GitHub / Wiki / Latest Release
    // point at the Genie 5 repo (GenieClient/Genie5); the Community Links are
    // game/community resources carried over unchanged from Genie 4.
    /// <summary>Opens the Genie 5 GitHub releases page (latest signed builds).</summary>
    public ReactiveCommand<Unit, Unit>                    OpenLatestReleaseCommand { get; }
    /// <summary>Opens the Genie 5 source repository on GitHub.</summary>
    public ReactiveCommand<Unit, Unit>                    OpenGitHubCommand        { get; }
    /// <summary>Opens the Genie 5 wiki.</summary>
    public ReactiveCommand<Unit, Unit>                    OpenWikiCommand          { get; }
    /// <summary>Community Links → Play.net (Simutronics account/billing portal).</summary>
    public ReactiveCommand<Unit, Unit>                    OpenPlayNetCommand       { get; }
    /// <summary>Community Links → Elanthipedia (the DragonRealms community wiki).</summary>
    public ReactiveCommand<Unit, Unit>                    OpenElanthipediaCommand  { get; }
    /// <summary>Community Links → DR Service (drservice.info).</summary>
    public ReactiveCommand<Unit, Unit>                    OpenDrServiceCommand     { get; }
    /// <summary>Community Links → Lich 5 community Discord.</summary>
    public ReactiveCommand<Unit, Unit>                    OpenLichDiscordCommand   { get; }
    /// <summary>Community Links → Isharon's Genie Settings (elanthia.org/GenieSettings).</summary>
    public ReactiveCommand<Unit, Unit>                    OpenIsharonSettingsCommand { get; }

    /// <summary>True when a background check found at least one enabled feed with an update available.
    /// Drives the Help-menu badge ("Help ●") so users see availability without opening the dialog.</summary>
    [Reactive] public bool                                UpdatesAvailable         { get; private set; }
    /// <summary>Menu header bound by MainWindow.axaml — appends a bullet when <see cref="UpdatesAvailable"/>.</summary>
    public string HelpMenuHeader => UpdatesAvailable ? "_Help ●" : "_Help";

    // ── Help ▸ Update Settings (per-kind startup-check + auto-apply) ──────────
    // Eight checkboxes persisted in update-feeds.json (FeedConfig.*Policy).
    // Setters write through immediately; _updateTogglesLoading suppresses the
    // write-back while the constructor seeds the initial values from disk.

    private bool _updateTogglesLoading;
    private bool _checkCoreOnStartup    = true;
    private bool _checkMapsOnStartup    = true;
    private bool _checkPluginsOnStartup = true;
    private bool _checkScriptsOnStartup = true;
    private bool _autoUpdateCore;
    private bool _autoUpdateMaps;
    private bool _autoUpdatePlugins;
    private bool _autoUpdateScripts;

    public bool CheckCoreOnStartup
    {
        get => _checkCoreOnStartup;
        set { this.RaiseAndSetIfChanged(ref _checkCoreOnStartup, value); SaveUpdatePolicy(c => c.CorePolicy.CheckOnStartup = value); }
    }
    public bool CheckMapsOnStartup
    {
        get => _checkMapsOnStartup;
        set { this.RaiseAndSetIfChanged(ref _checkMapsOnStartup, value); SaveUpdatePolicy(c => c.MapsPolicy.CheckOnStartup = value); }
    }
    public bool CheckPluginsOnStartup
    {
        get => _checkPluginsOnStartup;
        set { this.RaiseAndSetIfChanged(ref _checkPluginsOnStartup, value); SaveUpdatePolicy(c => c.PluginsPolicy.CheckOnStartup = value); }
    }
    public bool CheckScriptsOnStartup
    {
        get => _checkScriptsOnStartup;
        set { this.RaiseAndSetIfChanged(ref _checkScriptsOnStartup, value); SaveUpdatePolicy(c => c.ScriptsPolicy.CheckOnStartup = value); }
    }
    /// <summary>Auto-apply for Core downloads + stages via Velopack, installing
    /// when the app EXITS — never a surprise restart mid-session.</summary>
    public bool AutoUpdateCore
    {
        get => _autoUpdateCore;
        set { this.RaiseAndSetIfChanged(ref _autoUpdateCore, value); SaveUpdatePolicy(c => c.CorePolicy.AutoApply = value); }
    }
    public bool AutoUpdateMaps
    {
        get => _autoUpdateMaps;
        set { this.RaiseAndSetIfChanged(ref _autoUpdateMaps, value); SaveUpdatePolicy(c => c.MapsPolicy.AutoApply = value); }
    }
    public bool AutoUpdatePlugins
    {
        get => _autoUpdatePlugins;
        set { this.RaiseAndSetIfChanged(ref _autoUpdatePlugins, value); SaveUpdatePolicy(c => c.PluginsPolicy.AutoApply = value); }
    }
    public bool AutoUpdateScripts
    {
        get => _autoUpdateScripts;
        set { this.RaiseAndSetIfChanged(ref _autoUpdateScripts, value); SaveUpdatePolicy(c => c.ScriptsPolicy.AutoApply = value); }
    }

    /// <summary>Load-modify-save one policy field in update-feeds.json. Skipped
    /// while the constructor is seeding the checkboxes from that same file.</summary>
    private void SaveUpdatePolicy(Action<Genie.Core.Update.FeedConfig> mutate)
    {
        if (_updateTogglesLoading) return;
        try
        {
            var store = new Genie.Core.Update.FeedConfigStore(_configDir);
            var cfg   = store.Load();
            mutate(cfg);
            store.Save(cfg);
        }
        catch { /* a failed save costs one forgotten checkbox, not a crash */ }
    }

    /// <summary>Seed the eight Update Settings checkboxes from update-feeds.json.</summary>
    private void LoadUpdatePolicies()
    {
        _updateTogglesLoading = true;
        try
        {
            var cfg = new Genie.Core.Update.FeedConfigStore(_configDir).Load();
            CheckCoreOnStartup    = cfg.CorePolicy.CheckOnStartup;
            CheckMapsOnStartup    = cfg.MapsPolicy.CheckOnStartup;
            CheckPluginsOnStartup = cfg.PluginsPolicy.CheckOnStartup;
            CheckScriptsOnStartup = cfg.ScriptsPolicy.CheckOnStartup;
            AutoUpdateCore        = cfg.CorePolicy.AutoApply;
            AutoUpdateMaps        = cfg.MapsPolicy.AutoApply;
            AutoUpdatePlugins     = cfg.PluginsPolicy.AutoApply;
            AutoUpdateScripts     = cfg.ScriptsPolicy.AutoApply;
        }
        catch { /* defaults stand */ }
        finally { _updateTogglesLoading = false; }
    }

    // ── Status-bar update notice (non-intrusive strip above the vitals bar) ──

    /// <summary>One-line summary of what the startup check found / auto-applied
    /// (e.g. "Updates available: Core, Scripts" or "Auto-updated Maps (3 files)").
    /// Empty = the notice strip is collapsed. Click opens the Updates dialog;
    /// the × dismisses until the next check finds something new.</summary>
    [Reactive] public string UpdateNotice { get; private set; } = "";

    public ReactiveCommand<Unit, Unit> DismissUpdateNoticeCommand { get; private set; } = null!;

    // ── Report-XML-gap notice (crowdsourced parser-gap reporting) ────────────

    /// <summary>One-line prompt shown when the parser meets an XML element it
    /// doesn't consume (<see cref="UnknownTagEvent"/>). Empty = the strip is
    /// collapsed. Click drafts a REDACTED GitHub issue and opens the prefill URL
    /// in the browser (nothing is posted automatically); the × dismisses it.
    /// One prompt per tag type per session — the parser rarely meets an unknown
    /// element, so this does not nag.</summary>
    [Reactive] public string XmlGapNotice { get; private set; } = "";

    /// <summary>Prefill new-issue URL for the pending XML-gap draft, opened by
    /// <see cref="ReportXmlGapCommand"/>. Empty when no gap is pending.</summary>
    private Genie.Core.Diagnostics.XmlGapReport.Draft? _pendingXmlGapDraft;

    /// <summary>Tag types already surfaced this session — dedup so the same
    /// unknown element never re-prompts.</summary>
    private readonly System.Collections.Generic.HashSet<string> _reportedGapTags =
        new(System.StringComparer.OrdinalIgnoreCase);

    public ReactiveCommand<Unit, Unit> ReportXmlGapCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> DismissXmlGapNoticeCommand { get; private set; } = null!;

    // ── Plugins menu ────────────────────────────────────────────────────────
    /// <summary>Loaded plugins shown in the Plugins menu (enable/disable).
    /// Rebuilt when the menu opens.</summary>
    public System.Collections.ObjectModel.ObservableCollection<PluginMenuItem> PluginMenuItems { get; } = new();
    /// <summary>Unloaded plugin DLLs in the Plugins folder (Plugins → Load).</summary>
    public System.Collections.ObjectModel.ObservableCollection<PluginFileItem> AvailablePluginFiles { get; } = new();
    /// <summary>Plugin-created dock windows (Window → Plugin Windows). A plugin
    /// surfaces a panel by writing to a named window via the host's SetWindow /
    /// EchoToWindow seam; this list lets the user show/hide each. Rebuilt when
    /// the Window menu opens.</summary>
    public System.Collections.ObjectModel.ObservableCollection<PluginWindowMenuItem> PluginWindowMenuItems { get; } = new();
    /// <summary>Window ▸ Script Windows (#367): the named windows scripts made
    /// (#echo &gt;name, #link, #window) — split out of Plugin Windows, which
    /// used to list both.</summary>
    public System.Collections.ObjectModel.ObservableCollection<PluginWindowMenuItem> ScriptWindowMenuItems { get; } = new();
    /// <summary>Server-driven dialog windows created this session (Window →
    /// Server Dialogs, #156) — how a dialog mapped with auto-open off, or one
    /// the user closed, is found again. Rebuilt when the Window menu opens.</summary>
    public System.Collections.ObjectModel.ObservableCollection<PluginWindowMenuItem> ServerDialogMenuItems { get; } = new();
    public ReactiveCommand<Unit, Unit> OpenPluginsFolderCommand { get; }
    public ReactiveCommand<Unit, Unit> ReloadPluginsCommand     { get; }
    public ReactiveCommand<Unit, Unit> RefreshPluginListCommand { get; }
    // ResetLayoutCommand is declared further down (existing); we re-assign
    // it in the layout-feature block to use the new ApplyLayout helper
    // so the dock + display flags both come back to factory defaults.

    public Interaction<LayoutSavePrompt, LayoutSaveResult?> ShowLayoutSavePrompt   { get; } = new();
    /// <summary>Asked before a layout that exists is written over. Output =
    /// true to replace it.</summary>
    public Interaction<LayoutOverwriteQuestion, bool>     ConfirmLayoutOverwrite   { get; } = new();
    /// <summary>Asked before the first Lich proxy connect to a <c>lichserver</c>
    /// on another machine. Output = true to connect and remember the host.</summary>
    public Interaction<LichServerQuestion, bool>          ConfirmRemoteLichServer  { get; } = new();
    public ReactiveCommand<Unit, Unit>                    ToggleStatusBarCommand   { get; }
    public ReactiveCommand<Unit, Unit>                    ToggleIconBarCommand     { get; }
    /// <summary>Layout → Type-Ahead Counter. Shows/hides the pip counter beside the command input.</summary>
    public ReactiveCommand<Unit, Unit>                    ToggleTypeAheadCounterCommand { get; }

    /// <summary>View ▸ Window Banners (#302 / #320) — show or hide the accent bar
    /// above each docked panel group. Global rather than per-panel because the
    /// banner belongs to the dock GROUP, not the window: one banner sits over all
    /// ten stream dockables.</summary>
    public ReactiveCommand<Unit, Unit>                    ToggleWindowBannersCommand { get; }

    /// <summary>Backs the Icon Bar status-chip strip (Genie 4 parity, #26).</summary>
    public IconBarViewModel IconBar { get; } = new();

    /// <summary>Backs the ten positional <c>#statusbar</c> slots rendered under
    /// the vitals Status Bar (Genie 4 StatusStrip parity, #111).</summary>
    public StatusSlotsViewModel StatusSlots { get; } = new();
    public ReactiveCommand<Unit, Unit>                    ToggleMagicPanelsCommand { get; }
    /// <summary>Layout → Combined Spell Timer: the spell box counts down in place of the separate cast bar.</summary>
    public ReactiveCommand<Unit, Unit>                    ToggleCombinedSpellTimerCommand { get; }
    public ReactiveCommand<Unit, Unit>                    ToggleZoneRoomIdCommand  { get; }
    public ReactiveCommand<Unit, Unit>                    ToggleZoneRoomNumberCommand { get; }
    public ReactiveCommand<Unit, Unit>                    ToggleWindowedModeCommand{ get; }
    public ReactiveCommand<Unit, Unit>                    ToggleGuildInTitleCommand{ get; }
    /// <summary>Window → Disconnect Popup. Toggles the modal "Disconnected" notice (#114).</summary>
    public ReactiveCommand<Unit, Unit>                    ToggleDisconnectPopupCommand { get; }
    /// <summary>Layout → Always on Top. Keeps the main window above other applications.</summary>
    public ReactiveCommand<Unit, Unit>                    ToggleAlwaysOnTopCommand { get; }
    public ReactiveCommand<Unit, Unit>                    ToggleHandsBarCommand    { get; }
    /// <summary>Window → Hands Strip Position → Top. Snaps the strip to the top of the window.</summary>
    public ReactiveCommand<Unit, Unit>                    HandsBarToTopCommand     { get; }
    /// <summary>Window → Hands Strip Position → Bottom. Snaps it back to the Genie 4 position (above vitals).</summary>
    public ReactiveCommand<Unit, Unit>                    HandsBarToBottomCommand  { get; }
    /// <summary>Window → Enhanced Hands Strip. Toggles the dylb0t-derived icon widgets (compass / body / status icons) into / out of the strip.</summary>
    public ReactiveCommand<Unit, Unit>                    ToggleEnhancedHandsStripCommand { get; }
    public ReactiveCommand<Unit, Unit>                    ToggleRestedExpBarCommand { get; }
    /// <summary>Layout → Roundtime → Command Bar. Keeps the RT indicator inline with the input row.</summary>
    public ReactiveCommand<Unit, Unit>                    RoundTimeToCommandBarCommand { get; }
    /// <summary>Layout → Roundtime → Hands Strip. Moves the RT indicator onto the L/R/S row.</summary>
    public ReactiveCommand<Unit, Unit>                    RoundTimeToHandsStripCommand { get; }
    /// <summary>Layout → Roundtime → Badge / Countdown Badge / Countdown Bar (#404).
    /// Parameter: a <see cref="DisplaySettings.RoundTimeStyles"/> value.</summary>
    public ReactiveCommand<string, Unit>                  SetRoundTimeStyleCommand { get; }
    /// <summary>Layout → Roundtime → Keep Visible. Stops the RT indicator collapsing between roundtimes, in either position.</summary>
    public ReactiveCommand<Unit, Unit>                    ToggleKeepRoundTimeVisibleCommand { get; }
    /// <summary>Layout → Script Bar Position → Top. Docks the running-script strip under the menu — Genie 4's default (#357).</summary>
    public ReactiveCommand<Unit, Unit>                    ScriptBarToTopCommand    { get; }
    /// <summary>Layout → Script Bar Position → Bottom. Docks it above the command bar (the Genie 5 arrangement).</summary>
    public ReactiveCommand<Unit, Unit>                    ScriptBarToBottomCommand { get; }
    /// <summary>Layout ▸ Script Bar — Genie 4's checkable show/hide (#349).</summary>
    public ReactiveCommand<Unit, Unit>                    ToggleScriptBarCommand   { get; }
    /// <summary>Layout ▸ Icon Bar Position ▸ Top / Bottom (#349).</summary>
    public ReactiveCommand<Unit, Unit>                    IconBarToTopCommand      { get; }
    public ReactiveCommand<Unit, Unit>                    IconBarToBottomCommand   { get; }
    /// <summary>Layout ▸ Health Bar Position ▸ Top / Bottom (#349).</summary>
    public ReactiveCommand<Unit, Unit>                    StatusBarToTopCommand    { get; }
    public ReactiveCommand<Unit, Unit>                    StatusBarToBottomCommand { get; }

    /// <summary>File → Record Session — toggle raw-XML capture on/off.</summary>
    public ReactiveCommand<Unit, Unit>                    ToggleRecordingCommand   { get; }

    /// <summary>File → Mute Sounds — flip the <c>muted</c> config (the
    /// <c>PlaySounds</c> gate in GenieCore.PlaySound) and persist settings.cfg.</summary>
    public ReactiveCommand<Unit, Unit>                    ToggleMuteCommand        { get; }

    /// <summary>True iff the RT badge should render in its command-bar slot —
    /// i.e. the character is in RT AND the user has chosen the command-bar
    /// position. Computed from <see cref="VitalsViewModel.InRoundTime"/> and
    /// <see cref="DisplaySettings.RoundTimeOnHandsStrip"/>.</summary>
    [Reactive] public bool ShowRtInCommandBar  { get; private set; }

    /// <summary>True iff the RT badge should render inline on the hands strip
    /// (in RT AND user chose hands-strip position).</summary>
    [Reactive] public bool ShowRtOnHandsStrip  { get; private set; }

    /// <summary>Opacity for both RT badges — full while in RT, dimmed when the
    /// badge is only showing because <see cref="DisplaySettings.KeepRoundTimeVisible"/>
    /// keeps it on screen between roundtimes.</summary>
    [Reactive] public double RtBadgeOpacity    { get; private set; } = 0.45;

    /// <summary>Roundtime badge colours from the <c>roundtime.badge</c> preset
    /// (#404): foreground = the Countdown Badge fill, background = the badge,
    /// border = 70 % fill + 30 % background. Fall back to the badge's original
    /// reds when no preset engine is loaded or the preset leaves a colour unset.</summary>
    [Reactive] public IBrush RtBadgeFill       { get; private set; } = RtBadgeStockFill;
    [Reactive] public IBrush RtBadgeBackground { get; private set; } = RtBadgeStockBackground;
    [Reactive] public IBrush RtBadgeBorder     { get; private set; } = new SolidColorBrush(Color.Parse("#8B2929"));

    internal const string RtBadgePreset = "roundtime.badge";
    private static readonly IBrush RtBadgeStockFill       = new SolidColorBrush(Color.Parse("#A03030"));
    private static readonly IBrush RtBadgeStockBackground = new SolidColorBrush(Color.Parse("#5A1A1A"));

    /// <summary>Re-read the <c>roundtime.badge</c> preset into the badge brushes.</summary>
    internal void RefreshRtBadgeColors()
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(RefreshRtBadgeColors);
            return;
        }
        var fill = Highlighting.DefaultHighlights.PresetForeground(RtBadgePreset) ?? RtBadgeStockFill;
        var back = Highlighting.DefaultHighlights.PresetBackground(RtBadgePreset) ?? RtBadgeStockBackground;
        RtBadgeFill       = fill;
        RtBadgeBackground = back;
        RtBadgeBorder     = fill is ISolidColorBrush f && back is ISolidColorBrush b
            ? new SolidColorBrush(Mix(f.Color, b.Color, 0.7))
            : fill;

        static Color Mix(Color a, Color b, double t) => Color.FromArgb(
            (byte)Math.Round(a.A * t + b.A * (1 - t)),
            (byte)Math.Round(a.R * t + b.R * (1 - t)),
            (byte)Math.Round(a.G * t + b.G * (1 - t)),
            (byte)Math.Round(a.B * t + b.B * (1 - t)));
    }

    /// <summary>True iff the Script Bar should render in its TOP slot — i.e. a
    /// script is running AND the user picked the top position (#357). The strip
    /// is instantiated in both slots and gated by these two flags, mirroring
    /// how the hands strip handles its own top/bottom choice.</summary>
    [Reactive] public bool ShowScriptBarTop    { get; private set; }

    /// <summary>True iff the Script Bar should render in its BOTTOM slot
    /// (a script is running AND the user kept the default position).</summary>
    [Reactive] public bool ShowScriptBarBottom { get; private set; }

    /// <summary>True while <see cref="SessionRecorder"/> is actively writing the
    /// raw XML stream to disk. Drives the File-menu checkbox + the title-bar
    /// "● REC" suffix.</summary>
    [Reactive] public bool IsRecording        { get; private set; }

    /// <summary>True while SFX are muted (<c>Config.PlaySounds</c> false / the
    /// <c>muted</c> settings.cfg key). Drives the File-menu checkbox; kept in
    /// sync with <c>#config muted</c> and profile loads via ConfigChanged.</summary>
    [Reactive] public bool IsMuted            { get; private set; }

    /// <summary>Full window title with optional " ● REC" suffix when recording.
    /// Composed reactively from <see cref="ConnectionStatus"/>, <see cref="CharacterGuild"/>,
    /// and <see cref="IsRecording"/>.</summary>
    [Reactive] public string WindowTitle      { get; private set; } = "Genie 5";

    /// <summary>The connection status as the title shows it. Only "Connected" names
    /// the character, so a window that dropped, was refused at login or is
    /// reconnecting did not say whose it was. Genie 4's title kept the name
    /// ("DR: Name [Not connected]"); here the statuses of the window's own
    /// connection get it. Every other status is shown as it is: after a start-up
    /// error the name would read as the profile that failed.</summary>
    internal static string StatusForTitle(string status, string who)
        => who.Length != 0 && IsNotConnectedStatus(status) ? $"{status} — {who}" : status;

    private const string DisconnectedStatus = "Disconnected";
    private const string FailedStatus       = "Connection failed";
    private const string ReconnectingStatus = "Reconnecting";

    private static bool IsNotConnectedStatus(string status)
        => status == DisconnectedStatus || status == FailedStatus
           || status.StartsWith(ReconnectingStatus + " ", StringComparison.Ordinal);

    /// <summary>Who the Connect dialog would open on: the last connection made in
    /// this window, else the only saved profile (the dialog's "Initial population").
    /// Empty when it would open blank.</summary>
    internal string DefaultConnectionIdentity()
    {
        if (LastConnectionConfig is { } last)
            return Genie.Core.Profiles.CharacterIdentity.Format(last.CharacterName, last.AccountName);
        return Profiles.Profiles.Count == 1 ? Profiles.Profiles[0].DisplayName() : "";
    }

    private void UpdateWindowTitle()
    {
        var guild = (Display.ShowGuildInTitle && !string.IsNullOrWhiteSpace(CharacterGuild))
            ? $" — {CharacterGuild}" : "";
        var sec   = string.IsNullOrEmpty(ConnectionSecurity) ? "" : $"  {ConnectionSecurity}";
        var rec   = IsRecording ? "  🔴 REC" : "";
        var cap   = IsCapturing ? "  🔴 CAP" : "";
        var status = StatusForTitle(ConnectionStatus, DefaultConnectionIdentity());
        WindowTitle = $"Genie 5 {Genie.Core.GenieCore.HostVersionString} — {status}{sec}{guild}{rec}{cap}";
    }

    /// <summary>Character guild for the title bar, parsed from the <c>info</c>
    /// verb (empty until the player runs <c>info</c>). Appended to the title
    /// as " — {Guild}" only when non-empty.</summary>
    [Reactive] public string CharacterGuild   { get; private set; } = "";

    /// <summary>Raw-XML session capture. One file per Start invocation under
    /// <c>{AppData}/Genie5/Logs/</c>. Always present (constructed once at startup);
    /// only active when toggled via <see cref="ToggleRecordingCommand"/>.</summary>
    public SessionRecorder Recorder { get; }

    /// <summary>Automatic rendered-text session log (Genie 4 AutoLog). Started
    /// on connect when <c>Config.AutoLog</c> is set; writes the game window to
    /// <c>{AppData}/Genie5/Logs/{Char}{Game}_{date}.log</c>.</summary>
    public SessionTextLogger AutoLogger { get; }
    public ReactiveCommand<Unit, Unit>                    ResetLayoutCommand       { get; }
    public ReactiveCommand<Unit, Unit>                    ExitCommand              { get; }
    /// <summary>
    /// File → Maps Directory... — opens a folder picker so the user can point
    /// Genie at a different Maps location, e.g. their own <c>git clone</c> of
    /// GenieClient/Maps. Persists to <c>paths.json</c>, then re-scans the new
    /// directory for zones and rebuilds the auto-detect server-id index.
    /// </summary>
    public ReactiveCommand<Unit, Unit>                    SetMapsDirectoryCommand  { get; }

    /// <summary>
    /// File → Open Maps Folder — opens the CURRENT Maps directory in the OS
    /// file browser so the user can see their XML zone files directly.
    /// Complements <see cref="SetMapsDirectoryCommand"/> (which is for
    /// *changing* the directory, not viewing it — a folder picker hides
    /// files which surprised users who clicked it expecting to see maps).
    /// </summary>
    public ReactiveCommand<Unit, Unit>                    OpenMapsFolderCommand    { get; }

    /// <summary>
    /// Opens the recordings directory (`{AppData}/Genie5/Logs/`) in the OS
    /// file browser. Helps users find raw-XML recordings they captured via
    /// File → Record Session — without it they'd have to hand-navigate the
    /// AppData path, which most users can't easily find.
    /// </summary>
    public ReactiveCommand<Unit, Unit>                    OpenRecordingsFolderCommand { get; }

    /// <summary>File ▸ Open Log In Editor — opens the current (or most recent)
    /// Auto Log file in the configured external editor. Genie 4 parity; see
    /// <see cref="OpenLogInEditor"/>.</summary>
    public ReactiveCommand<Unit, Unit>                    OpenLogInEditorCommand { get; }

    // File ▸ Open Directory submenu (issue #26 — Genie 4 had a single "Open
    // Directory" that opened the data root; the submenu adds direct jumps).
    // Maps / Scripts / Plugins reuse their existing commands.

    /// <summary>Opens the user-data root ({AppData}/Genie5/ or the portable
    /// dir) — Genie 4's File ▸ Open Directory.</summary>
    public ReactiveCommand<Unit, Unit>                    OpenDataFolderCommand { get; }

    /// <summary>Opens the active config directory — the per-character profile
    /// dir when connected (Profiles/{Char}-{Acct}/), else the shared Config/.</summary>
    public ReactiveCommand<Unit, Unit>                    OpenConfigFolderCommand { get; }

    // ── Analyst Capture (redacted, analyst-readable session captures) ──────────

    /// <summary>Master gate for the Analyst Capture feature. OFF by default each
    /// session (it's a policy-sensitive capability); enabling it shows a one-time
    /// explainer. Drives the Analyst-menu checkbox and enables the run items.</summary>
    [Reactive] public bool AnalystCaptureEnabled { get; private set; }

    /// <summary>True while an analyst capture is actively writing. Drives the
    /// title-bar "🔴 CAP" suffix and the Stop Capture menu item.</summary>
    [Reactive] public bool IsCapturing { get; private set; }

    /// <summary>Recipes for the <b>Analyst ▸ Run Capture Recipe</b> submenu —
    /// built-ins (shipped beside the exe) plus any in the user recipe dir.</summary>
    public System.Collections.ObjectModel.ObservableCollection<RecipeMenuItem> CaptureRecipes { get; } = new();

    /// <summary>Analyst → Enable Analyst Capture — toggles the feature (one-time
    /// explainer on first enable). Async because the explainer is a dialog.</summary>
    public ReactiveCommand<Unit, Unit>                    ToggleAnalystCaptureCommand { get; }

    /// <summary>Runs a capture recipe: confirm dialog → start capture → run the
    /// recipe's `.cmd` via the script engine. Bound per-row in the recipe submenu.</summary>
    public ReactiveCommand<RecipeMenuItem, Unit>          RunRecipeCommand            { get; }

    /// <summary>Analyst → Start Manual Capture — begin a capture with no recipe
    /// (the user drives the game; Stop Capture ends it).</summary>
    public ReactiveCommand<Unit, Unit>                    StartManualCaptureCommand   { get; }

    /// <summary>Analyst → Stop Capture — end the active capture and write meta.</summary>
    public ReactiveCommand<Unit, Unit>                    StopCaptureCommand          { get; }

    /// <summary>Analyst → Open Capture Folder — reveal the capture output dir.</summary>
    public ReactiveCommand<Unit, Unit>                    OpenCaptureFolderCommand    { get; }

    /// <summary>Analyst → Set Capture Folder — pick where captures are written
    /// (the readable dir the analyst reads from). Persisted per machine.</summary>
    public ReactiveCommand<Unit, Unit>                    SetCaptureFolderCommand     { get; }

    /// <summary>Analyst → Set Recipe Folder — pick an extra directory of user
    /// recipes loaded alongside the built-ins.</summary>
    public ReactiveCommand<Unit, Unit>                    SetRecipeFolderCommand      { get; }

    // ── Tool visibility (display-only; private setters guarantee these only
    // change via the Toggle commands, never via stray binding pushes) ────────
    [Reactive] public bool GameVisible     { get; private set; } = true;
    [Reactive] public bool VitalsVisible   { get; private set; } = true;
    [Reactive] public bool RoomVisible     { get; private set; } = true;
    [Reactive] public bool BackpackVisible { get; private set; } = true;
    [Reactive] public bool MapperVisible   { get; private set; } = true;
    [Reactive] public bool ExperienceVisible { get; private set; }   // hidden by default (opt-in)
    [Reactive] public bool AnalyticsVisible  { get; private set; }   // hidden by default (opt-in)
    [Reactive] public bool ActiveSpellsVisible { get; private set; } // hidden by default (opt-in)
    [Reactive] public bool TimeTrackerVisible { get; private set; }  // hidden by default (opt-in)
    [Reactive] public bool InventoryViewVisible { get; private set; } // hidden by default (opt-in)
    [Reactive] public bool LogonsVisible   { get; private set; } = true;
    [Reactive] public bool TalkVisible     { get; private set; } = true;
    [Reactive] public bool WhispersVisible { get; private set; } = true;
    [Reactive] public bool ThoughtsVisible { get; private set; } = true;
    [Reactive] public bool CombatVisible   { get; private set; } = true;
    [Reactive] public bool FamiliarVisible { get; private set; } = true;
    [Reactive] public bool DeathVisible    { get; private set; } = true;
    [Reactive] public bool AssessVisible   { get; private set; } = true;
    [Reactive] public bool AtmosphericsVisible { get; private set; }   // hidden by default (opt-in, #85)
    [Reactive] public bool OocVisible      { get; private set; }   // hidden by default (opt-in, #260)
    [Reactive] public bool ConversationVisible { get; private set; }   // hidden by default (opt-in, #260)
    [Reactive] public bool GroupVisible    { get; private set; }   // hidden by default (opt-in, #260)
    [Reactive] public bool LogVisible      { get; private set; } = true;
    [Reactive] public bool ItemLogVisible  { get; private set; } = true;
    [Reactive] public bool ScriptsVisible  { get; private set; }   // hidden by default (opt-in)
    [Reactive] public bool SceneVisible    { get; private set; }   // hidden by default (opt-in)
    [Reactive] public bool MobsVisible     { get; private set; }   // hidden by default (opt-in)
    [Reactive] public bool PlayersVisible  { get; private set; }   // hidden by default (opt-in)
    [Reactive] public bool ObjectsVisible  { get; private set; }   // hidden by default (opt-in)
    [Reactive] public bool RawXmlVisible   { get; private set; }   // hidden by default (opt-in, #14)
    [Reactive] public bool InjuriesVisible { get; private set; }   // hidden by default (opt-in, #18)
    [Reactive] public bool HealingVisible  { get; private set; }   // hidden by default (opt-in, public #263)

    /// <summary>
    /// Is a text stream's dock panel currently open? Handed to
    /// <see cref="StreamTabsViewModel.Attach"/> so the closed-panel fallback
    /// (mirror the line into Main so it isn't lost) is decided next to the
    /// EchoToMain echo, which the same event also has to consider. The
    /// visibility flags live here, the routing rule lives there.
    /// <para>
    /// Streams with no case fall through as visible, i.e. never mirrored:
    /// "main" needs no mirroring, and atmospherics / log / itemlog are
    /// deliberately excluded (they're opt-in or already consolidated feeds).
    /// </para>
    /// <para>
    /// <c>ooc</c> IS listed even though it too is opt-in and hidden by default
    /// (public #260). Falling through as "visible" would make its
    /// <see cref="Genie.Core.Layout.WindowSettings.IfClosed"/> setting a dead
    /// letter — the resolver is only consulted for a panel reported closed. Its
    /// shipped default resolves to Drop, matching DR's own <c>ifClosed=''</c>,
    /// so the net behaviour is the same; the difference is that a user who
    /// retargets OOC somewhere else now gets what they asked for. The same holds
    /// for <c>conversation</c> and <c>group</c>, declared the same way.
    /// </para>
    /// </summary>
    private bool IsStreamPanelVisible(string stream) => stream.ToLowerInvariant() switch
    {
        "logons"   => LogonsVisible,
        "talk"     => TalkVisible,
        "whispers" => WhispersVisible,
        "thoughts" => ThoughtsVisible,
        "combat"   => CombatVisible,
        "familiar" => FamiliarVisible,
        "death"    => DeathVisible,
        "assess"   => AssessVisible,
        "ooc"      => OocVisible,
        "conversation" => ConversationVisible,
        "group"    => GroupVisible,
        _          => true,
    };

    // ── Toggle commands (one per dockable) ───────────────────────────────────
    public ReactiveCommand<Unit, Unit> ToggleGameCommand     { get; }
    public ReactiveCommand<Unit, Unit> ToggleVitalsCommand   { get; }
    public ReactiveCommand<Unit, Unit> ToggleRoomCommand     { get; }
    public ReactiveCommand<Unit, Unit> ToggleBackpackCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleMapperCommand   { get; }
    public ReactiveCommand<Unit, Unit> ToggleExperienceCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleAnalyticsCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleActiveSpellsCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleTimeTrackerCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleInventoryViewCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleLogonsCommand   { get; }
    public ReactiveCommand<Unit, Unit> ToggleTalkCommand     { get; }
    public ReactiveCommand<Unit, Unit> ToggleWhispersCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleThoughtsCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleCombatCommand   { get; }
    public ReactiveCommand<Unit, Unit> ToggleFamiliarCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleDeathCommand    { get; }
    public ReactiveCommand<Unit, Unit> ToggleAssessCommand   { get; }
    public ReactiveCommand<Unit, Unit> ToggleAtmosphericsCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleOocCommand      { get; }
    public ReactiveCommand<Unit, Unit> ToggleConversationCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleGroupCommand    { get; }
    public ReactiveCommand<Unit, Unit> ToggleLogCommand      { get; }
    public ReactiveCommand<Unit, Unit> ToggleItemLogCommand  { get; }
    public ReactiveCommand<Unit, Unit> ToggleScriptsCommand  { get; }
    public ReactiveCommand<Unit, Unit> ToggleSceneCommand    { get; }
    public ReactiveCommand<Unit, Unit> ToggleMobsCommand     { get; }
    public ReactiveCommand<Unit, Unit> TogglePlayersCommand  { get; }
    public ReactiveCommand<Unit, Unit> ToggleObjectsCommand  { get; }
    public ReactiveCommand<Unit, Unit> ToggleRawXmlCommand   { get; }
    public ReactiveCommand<Unit, Unit> ToggleInjuriesCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleHealingCommand { get; }

    // ── Core ──────────────────────────────────────────────────────────────────

    private GenieCore? _core;

    /// <summary>The data root fixed for this app session when the core was first
    /// built (empty = the default discovered AppData/portable location). The core
    /// is persistent, so this is NOT repointed per connect — a later connect to a
    /// profile with a different data directory warns instead. See WireCore.</summary>
    private string _sessionDataRoot = "";

    /// <summary>The data folder a test handed to the constructor; null for every
    /// real start.</summary>
    private readonly string? _testDataRoot;

    /// <summary>Identity ("char\0account") whose rule files are currently loaded into
    /// the persistent engines. Used to clear-then-load on a CHARACTER change while
    /// leaving a same-character reconnect's runtime rules + running scripts intact
    /// (issue #88 / #46 Phase 3). Empty until the first connect loads rules.</summary>
    private string _loadedRuleKey = "";

    /// <summary>
    /// Read-only access to the live <see cref="GenieCore"/>. Null before the
    /// first connect. Exposed for code-behind hooks (macro key handler,
    /// Ctrl+Right paste, etc.) that need to dispatch input through
    /// <see cref="GenieCore.ProcessInput"/>.
    /// </summary>
    public GenieCore? Core => _core;

    /// <summary>The open built-in script editor windows (public #243). The main
    /// window asks it about unsaved edits before closing.</summary>
    public Genie.App.ScriptEditing.ScriptEditorService ScriptEditors { get; } = new();

    private Genie.App.ScriptEditing.ScriptEditRouter? _editRouter;

    /// <summary>Built-in editor unless <c>#config externaleditor on</c> (public
    /// #243); read per request, so the setting applies to the next edit.</summary>
    private Genie.App.ScriptEditing.ScriptEditRouter EditRouter
    {
        get
        {
            if (_editRouter is not null) return _editRouter;
            ScriptEditors.Notice += line => GameText.AddSystemLine(line);
            return _editRouter = new Genie.App.ScriptEditing.ScriptEditRouter(
                useExternal:  () => _core?.Config?.ExternalEditor == true,
                openBuiltIn:  path => ScriptEditors.Open(path),
                openExternal: path => LaunchExternalEditor(path));
        }
    }

    // ── Profile store ─────────────────────────────────────────────────────────

    /// <summary>
    /// Saved connection profiles. Loaded at startup from <c>Config/profiles.json</c>
    /// under the platform-appropriate user data directory (or alongside the app
    /// in portable mode).
    /// </summary>
    public ProfileStore Profiles { get; } = new();

    /// <summary>
    /// Live display settings (fonts, colors). Edited via Edit → Display Settings.
    /// Changes push directly into <see cref="Avalonia.Application.Resources"/>,
    /// so the UI repaints without per-line property-change notifications.
    /// </summary>
    public DisplaySettings Display { get; }

    // ── Performance overlay + per-component regex safety ──────────────────────

    /// <summary>Live per-stage timing overlay (Performance menu → Show Overlay).</summary>
    public PerfOverlayViewModel Perf { get; } = new();

    /// <summary>Performance → Show Performance Overlay. Toggles the overlay and,
    /// with it, metrics collection (off = zero instrumentation overhead).</summary>
    public ReactiveCommand<Unit, Unit> TogglePerfOverlayCommand { get; }

    private bool _triggersSafety    = true;
    private bool _highlightsSafety  = true;
    private bool _substitutesSafety = true;
    private bool _gagsSafety        = true;

    /// <summary>Regex match-timeout + literal pre-filter for user triggers. ON by
    /// default; toggling applies live to the connected engine and is remembered
    /// for the next connect.</summary>
    public bool TriggersSafety
    {
        get => _triggersSafety;
        set { this.RaiseAndSetIfChanged(ref _triggersSafety, value); if (_core is not null) _core.Triggers.SafetyEnabled = value; }
    }
    /// <summary>Regex safety for user highlight rules (Regex match type).</summary>
    public bool HighlightsSafety
    {
        get => _highlightsSafety;
        set { this.RaiseAndSetIfChanged(ref _highlightsSafety, value); if (_core is not null) _core.Highlights.SafetyEnabled = value; }
    }
    /// <summary>Regex safety for substitute rules.</summary>
    public bool SubstitutesSafety
    {
        get => _substitutesSafety;
        set { this.RaiseAndSetIfChanged(ref _substitutesSafety, value); if (_core is not null) _core.Substitutes.SafetyEnabled = value; }
    }
    /// <summary>Regex safety for gag rules.</summary>
    public bool GagsSafety
    {
        get => _gagsSafety;
        set { this.RaiseAndSetIfChanged(ref _gagsSafety, value); if (_core is not null) _core.Gags.SafetyEnabled = value; }
    }

    // ── Master toggles (File ▸ Master Toggles) ─────────────────────────────
    // Config-backed (settings.cfg keys highlights / triggers / substitutes /
    // gags / aliases / showimages) so they survive restart and stay in sync
    // with a typed `#config triggers off` via ConfigChanged(MasterToggles) —
    // showimages fires ConfigChanged(ImagesEnabled) instead. Setters write
    // through to config and persist; the engines follow via
    // GenieCore.SyncMasterToggles (images via SceneViewModel). Rules stay
    // loaded while off.

    private bool _highlightsEnabled  = true;
    private bool _triggersEnabled    = true;
    private bool _substitutesEnabled = true;
    private bool _gagsEnabled        = true;
    private bool _aliasesEnabled     = true;
    private bool _imagesEnabled      = true;
    private bool _syncingMasterToggles;

    /// <summary>Master enable for user highlight rules (colours + sounds).</summary>
    public bool HighlightsEnabled
    {
        get => _highlightsEnabled;
        set { this.RaiseAndSetIfChanged(ref _highlightsEnabled, value); WriteMasterToggle("highlights", value); }
    }
    /// <summary>Master enable for user triggers.</summary>
    public bool TriggersEnabled
    {
        get => _triggersEnabled;
        set { this.RaiseAndSetIfChanged(ref _triggersEnabled, value); WriteMasterToggle("triggers", value); }
    }
    /// <summary>Master enable for substitute rules.</summary>
    public bool SubstitutesEnabled
    {
        get => _substitutesEnabled;
        set { this.RaiseAndSetIfChanged(ref _substitutesEnabled, value); WriteMasterToggle("substitutes", value); }
    }
    /// <summary>Master enable for gag rules.</summary>
    public bool GagsEnabled
    {
        get => _gagsEnabled;
        set { this.RaiseAndSetIfChanged(ref _gagsEnabled, value); WriteMasterToggle("gags", value); }
    }
    /// <summary>Master enable for alias expansion.</summary>
    public bool AliasesEnabled
    {
        get => _aliasesEnabled;
        set { this.RaiseAndSetIfChanged(ref _aliasesEnabled, value); WriteMasterToggle("aliases", value); }
    }
    /// <summary>Master enable for room/scene artwork (settings.cfg key
    /// <c>showimages</c>). SceneViewModel reacts to the resulting
    /// ConfigChanged(ImagesEnabled) — off clears the picture, on re-fetches.</summary>
    public bool ImagesEnabled
    {
        get => _imagesEnabled;
        set { this.RaiseAndSetIfChanged(ref _imagesEnabled, value); WriteMasterToggle("showimages", value); }
    }

    /// <summary>Push a menu-toggle change into config and persist it. The
    /// engines react to the resulting ConfigChanged(MasterToggles), so this
    /// never touches them directly. No-op while syncing FROM config.</summary>
    private void WriteMasterToggle(string key, bool value)
    {
        if (_syncingMasterToggles || _core is null) return;
        _core.Config.SetSetting(key, value.ToString(), showException: false);
        _core.Config.Save();
    }

    /// <summary>Pull the master toggles from config into the menu
    /// checkboxes — on core wire-up and whenever config changes underneath us
    /// (typed #config, settings.cfg load, profile switch).</summary>
    private void SyncMasterTogglesFromConfig()
    {
        if (_core is null) return;
        _syncingMasterToggles = true;
        try
        {
            HighlightsEnabled  = _core.Config.EnableHighlights;
            TriggersEnabled    = _core.Config.EnableTriggers;
            SubstitutesEnabled = _core.Config.EnableSubstitutes;
            GagsEnabled        = _core.Config.EnableGags;
            AliasesEnabled     = _core.Config.EnableAliases;
            ImagesEnabled      = _core.Config.ShowImages;
        }
        finally { _syncingMasterToggles = false; }
    }

    // ── Auto Log (File ▸ Auto Log) ─────────────────────────────────────────
    // Config-backed (settings.cfg key `autolog`), same checkbox⇄config pattern
    // as the master toggles — but also applied LIVE: flipping it mid-session
    // starts/stops the logger instead of arming the next connect. Both routes
    // (menu click and typed `#config autolog`) funnel through
    // ConfigChanged(Autolog) → SyncAutoLogFromConfig, so they can't drift.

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
            if (_syncingAutoLog || _core is null) return;
            _core.Config.SetSetting("autolog", value.ToString(), showException: false);
            _core.Config.Save();
        }
    }

    // ── Align Input to Game Window (Layout menu — Genie 4 SizeInputToGame) ──
    // Config-backed (settings.cfg key `sizeinputtogame` — defined since the
    // config port but consumed by NOTHING until now). Horizontal-only per
    // Jason's spec: when on, the command bar's left/right margins track the
    // game window's horizontal extent inside the dock (MainWindow.axaml.cs
    // does the geometry); off (default) = full-width command bar.

    private bool _alignInputToGame;
    private bool _syncingAlignInput;

    /// <summary>Layout ▸ Align Input to Game Window on/off (Genie 4 parity).</summary>
    public bool AlignInputToGame
    {
        get => _alignInputToGame;
        set
        {
            this.RaiseAndSetIfChanged(ref _alignInputToGame, value);
            if (_syncingAlignInput || _core is null) return;
            _core.Config.SetSetting("sizeinputtogame", value.ToString(), showException: false);
            _core.Config.Save();
        }
    }

    /// <summary>Pull `sizeinputtogame` from config into the menu checkbox —
    /// both routes (menu click and typed #config) funnel through
    /// ConfigChanged(SizeInputToGame), same shape as the Auto Log sync.</summary>
    private void SyncAlignInputFromConfig()
    {
        if (_core is null) return;
        _syncingAlignInput = true;
        try { AlignInputToGame = _core.Config.SizeInputToGame; }
        finally { _syncingAlignInput = false; }
    }

    /// <summary>Pull `autolog` from config into the menu checkbox, then apply it
    /// to the running session: start the logger on a mid-session enable, stop it
    /// on a disable. While disconnected the flag only arms the next connect
    /// (ConnectAsync does the connect-time start).</summary>
    private void SyncAutoLogFromConfig()
    {
        if (_core is null) return;
        _syncingAutoLog = true;
        try { AutoLogEnabled = _core.Config.AutoLog; }
        finally { _syncingAutoLog = false; }

        if (!IsConnected || _autoLogCharacter.Length == 0) return;
        if (_core.Config.AutoLog && !AutoLogger.IsLogging)
        {
            StartAutoLog(_autoLogCharacter, _autoLogGame);
        }
        else if (!_core.Config.AutoLog && AutoLogger.IsLogging)
        {
            AutoLogger.Stop();
            GameText.AddSystemLine("[autolog] session logging off.");
        }
    }

    /// <summary>Open the AutoLog file for this session. The notice is emitted
    /// BEFORE Start subscribes, so it isn't itself logged. Start never throws; a
    /// file it cannot open (another instance holding it, a read-only folder)
    /// leaves logging off with a visible line, and the connect carries on.</summary>
    private void StartAutoLog(string characterName, string gameName)
    {
        GameText.AddSystemLine("[autolog] session logging on → Logs folder. Turn off with File ▸ Auto Log or #config autolog false.");
        if (!AutoLogger.Start(GameText, characterName, gameName))
            GameText.AddSystemLine($"[autolog] could not open the session log ({AutoLogger.LastError}) — logging is off for this session.");
        else if (AutoLogger.UsingFallbackFile)
            GameText.AddSystemLine($"[autolog] today's log is in use by another Genie window — logging to {Path.GetFileName(AutoLogger.CurrentFile)} instead.");
    }

    /// <summary>
    /// Per-window display settings (title, font, fg/bg, timestamp, redirect).
    /// Edited via Edit → Configuration → Layout. Registered with the known
    /// dock-tool ids at app start; pre-populated with Genie 4 default routing.
    /// </summary>
    public WindowSettingsStore WindowSettings { get; } = new();

    private readonly string _profilesPath;
    private readonly string _displayPath;
    private readonly string _pathsPath;
    private readonly string _configDir;
    private readonly string _defaultMapsDir;

    /// <summary>Where the dock's float memory is persisted —
    /// <c>{Config}/float-memory.json</c>. See
    /// <see cref="Settings.FloatMemoryStore"/>.</summary>
    private readonly string _floatMemoryPath;

    /// <summary>Debounce for <see cref="ScheduleFloatMemorySave"/>. The factory
    /// raises its change event on every dock/undock, and a layout build walks
    /// every tool — far too chatty to write through on each one.</summary>
    private Avalonia.Threading.DispatcherTimer? _floatMemorySaveTimer;

    /// <summary>
    /// In-memory MDI geometry held across a Window-menu mode toggle within a
    /// single session. Captured when leaving windowed mode so toggling back
    /// restores the floating windows where they were. Deliberately NOT
    /// persisted to disk — windowed geometry only survives a restart via a
    /// saved layout (<see cref="SavedLayout.MdiBounds"/>).
    /// </summary>
    private Dictionary<string, Settings.MdiWindowBounds>? _mdiBoundsCache;

    // ── Main-window geometry bridge (set by the View) ───────────────────────
    /// <summary>Set by <c>MainWindow</c>: returns the live window geometry so a
    /// layout save can capture it. Null until the view wires it up.</summary>
    public Func<(double Width, double Height, int X, int Y, bool Maximized)>? CaptureWindowGeometry { get; set; }

    /// <summary>Set by <c>MainWindow</c>: applies geometry from a loaded layout
    /// to the main window. Null until the view wires it up.</summary>
    public Action<double, double, int, int, bool>? ApplyWindowGeometry { get; set; }

    /// <summary>Set by <c>MainWindow</c>: writes text into the command input and
    /// places the caret, for Genie 4's `@` / `\x` directives (public #348).
    /// Arguments are (text, caretIndex, clearFirst). Null until the view wires
    /// it up — the directive is then a no-op rather than a crash, which is the
    /// right failure for a headless host with no command bar.</summary>
    public Action<string, int, bool>? WriteCommandBar { get; set; }

    /// <summary>
    /// Directory the <see cref="SessionRecorder"/> writes raw-XML captures to
    /// (`{AppData}/Genie5/Logs/`). Exposed via <see cref="OpenRecordingsFolderCommand"/>
    /// so users can browse captured `.xml` files from the File menu without
    /// hunting through AppData paths.
    /// </summary>
    private readonly string _logsDir;
    private string _pluginsDir = "";

    /// <summary>
    /// Directory of the built-in Analyst Capture recipes shipped beside the
    /// executable (<c>{appdir}/CaptureRecipes/</c>, copied there by the csproj).
    /// Loaded alongside any user recipe dir (<see cref="PathSettings.CaptureRecipeDirectory"/>).
    /// </summary>
    private string _builtinRecipesDir = "";

    /// <summary>The active analyst capture, or null when none is running.
    /// Recreated per Start because the output dir is user-chosen and may change.</summary>
    private AnalystCapture? _analystCapture;

    /// <summary>UI-thread heartbeat that pumps <see cref="Genie.Core.Scripting.ScriptEngine.Tick"/>
    /// so time-based script unblocks (pause / delay / waitfor) fire even with no
    /// incoming game traffic. Started on connect, stopped on disconnect (#61).</summary>
    private Avalonia.Threading.DispatcherTimer? _scriptHeartbeat;

    // ── Auto-reconnect (Genie 4 parity: Game.cs CheckReconnect / EventConnectionLost) ──
    /// <summary>1s ticker that fires a scheduled reconnect once its due time
    /// passes. Lives on the VM (not the per-connect core) so it survives the
    /// core rebuild a reconnect performs. Created lazily, then left running.</summary>
    private Avalonia.Threading.DispatcherTimer? _reconnectTimer;
    /// <summary>When set, a reconnect is due at this wall-clock time; null = none pending.</summary>
    private DateTime? _reconnectAt;
    /// <summary>Number of reconnect attempts since the last good connect — drives the backoff ladder.</summary>
    private int  _reconnectAttempts;
    /// <summary>The user (or an explicit #connect/Disconnect) tore the link down — do NOT auto-reconnect.</summary>
    private bool _manualDisconnect;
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

    /// <summary>PID of a Lich process Genie auto-launched this session. Null when we only
    /// attached to an already-running Lich (never kill that). Cleared after <see cref="StopOwnedLich"/>.</summary>
    private int? _ownedLichProcessId;

    /// <summary>UTC start time of the owned auto-launched Lich — used to ignore leftover
    /// <c>temp/debug-*.log</c> files from earlier runs when <c>lichdebug</c> mirrors logs.</summary>
    private DateTime? _ownedLichProcessStartUtc;

    /// <summary>Character + port key for the owned auto-launched Lich — used to detect a
    /// character/port switch that needs a stop-then-relaunch before connect.</summary>
    private string? _ownedLichLaunchKey;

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

    /// <summary>Base name of the recipe script whose completion should auto-stop
    /// the current capture (null for a manual capture, which the user stops).</summary>
    private string? _activeCaptureScript;

    /// <summary>Cross-platform SFX backend for trigger/highlight sounds and
    /// <c>#play</c>. Fed gate-passed absolute paths via GenieCore.SoundRequested.</summary>
    private readonly Services.AudioService _audio = new();

    /// <summary>Offline neural TTS backend for <c>#speak</c> (and later
    /// per-stream read-aloud). Fed text via GenieCore.SpeakRequested. Created at
    /// connect time once the voice dir is known.</summary>
    private Services.TtsService? _tts;

    /// <summary>Downloads + installs TTS voice models for <c>#tts install</c>.</summary>
    private readonly Services.VoiceInstaller _voiceInstaller = new();

    /// <summary>True once the one-time "what Analyst Capture does" explainer has
    /// been shown this session, so enabling it again doesn't re-nag.</summary>
    private bool _captureExplained;

    /// <summary>
    /// Session-scoped map of DR's <c>#NNNN</c> container-item-IDs to their
    /// human <c>title</c> (e.g. <c>#37666728 → "My Backpack"</c>). Populated
    /// from <see cref="ContainerEvent"/>s the parser emits at session start
    /// and whenever containers move. Consumed by <see cref="BuildLinkEcho"/>
    /// to render click-echoes like <c>get a tapered cutlass in My Backpack</c>
    /// instead of leaking the raw <c>in #37666728</c> ID.
    /// <para>
    /// ConcurrentDictionary because writes come from the parser's RX
    /// subscription (any thread) and reads happen on the UI thread when
    /// echoing the link click — the contention is trivial but the type's
    /// thread-safety is free and avoids races.
    /// </para>
    /// </summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _containerNouns = new();

    /// <summary>
    /// Loaded path overrides. Currently just <see cref="PathSettings.MapsDirectory"/>;
    /// expanded over time. Persisted to <c>Config\paths.json</c>.
    /// </summary>
    public PathSettings Paths { get; private set; } = new();

    /// <summary>Launch flags parsed from the command line (null in the
    /// design-time / parameterless path). Consumed once by
    /// <see cref="RunStartupConnectAsync"/> after the window is shown.</summary>
    public StartupOptions? Startup { get; }

    /// <summary>Render the main Game window with AvaloniaEdit instead of the
    /// per-line ItemsControl (<c>#config useeditorgamewindow</c>, default off).
    /// Read once from settings.cfg in the constructor — before the dock layout is
    /// built and long before GenieCore exists — and consumed by
    /// <see cref="Genie.App.Docking.GenieDockFactory"/> when it creates the Game
    /// document. Changing the setting needs a restart.</summary>
    public bool UseEditorGameWindow { get; private set; }

    /// <summary>Render the Raw XML window with AvaloniaEdit instead of the
    /// per-line ItemsControl (<c>#config useeditorrawxmlwindow</c>, default
    /// off). Same read-once-at-startup contract as
    /// <see cref="UseEditorGameWindow"/>; consumed by
    /// <see cref="Genie.App.Docking.GenieDockFactory"/> when it creates the
    /// Raw XML tool. Changing the setting needs a restart.</summary>
    public bool UseEditorRawXmlWindow { get; private set; }

    /// <summary>Render every Stream window (Logons, Talk, Whispers, ...) with
    /// AvaloniaEdit instead of the per-line ItemsControl (<c>#config
    /// useeditorstreamwindow</c>, default off). One flag governs all 12
    /// <see cref="Docking.StreamTool"/> instances. Same read-once-at-startup
    /// contract as <see cref="UseEditorGameWindow"/>; consumed by
    /// <see cref="Genie.App.Docking.GenieDockFactory"/> when it creates each
    /// stream tool. Changing the setting needs a restart.</summary>
    public bool UseEditorStreamWindow { get; private set; }

    public MainWindowViewModel() : this(null, null) { }

    public MainWindowViewModel(StartupOptions? startup) : this(startup, null) { }

    /// <summary>Test-only entry point: <paramref name="dataDirectoryOverride"/>
    /// points the whole data root at an isolated directory instead of letting
    /// <see cref="LocalDirectoryService"/> discover the real per-user Genie5
    /// AppData folder — everything below (Profiles.Load, Display.Load, the
    /// Maps migration, ...) then reads/writes under it instead. Null (every
    /// real caller) keeps normal discovery. Mirrors
    /// <see cref="Genie.Core.GenieCore"/>'s own <c>dataDirectoryOverride</c>
    /// parameter.</summary>
    public MainWindowViewModel(StartupOptions? startup, string? dataDirectoryOverride)
    {
        Startup = startup;

        // ── Storage locations ─────────────────────────────────────────────
        // LocalDirectoryService honors portable mode (Config\ next to the exe)
        // and XDG / AppSupport paths on Linux / macOS.
        var dir       = new LocalDirectoryService("Genie5", AppContext.BaseDirectory);
        if (!string.IsNullOrWhiteSpace(dataDirectoryOverride))
            dir.UseExplicitRoot(dataDirectoryOverride);
        _testDataRoot = string.IsNullOrWhiteSpace(dataDirectoryOverride) ? null : dataDirectoryOverride;
        _configDir    = dir.Current.ValidateDirectory("Config");
        _profilesPath = Path.Combine(_configDir, "profiles.json");
        _displayPath  = Path.Combine(_configDir, "display.json");
        _floatMemoryPath = Path.Combine(_configDir, Settings.FloatMemoryStore.FileName);
        _pathsPath    = Path.Combine(_configDir, "paths.json");
        // Recordings live as a sibling to Config (not under it) — same parent
        // dir, so {AppData}/Genie5/{Config, Logs, Maps, Profiles}/ is the layout.
        _logsDir      = Path.Combine(Path.GetDirectoryName(_configDir)!, "Logs");
        _pluginsDir   = Path.Combine(Path.GetDirectoryName(_configDir)!, "Plugins");
        // Built-in capture recipes ship beside the exe (csproj copies them).
        _builtinRecipesDir = Path.Combine(AppContext.BaseDirectory, "CaptureRecipes");

        // Global layout presets — one JSON per layout, at {AppData}/Genie5/Layouts/.
        // Per-profile presets attach on connect (see SetProfileLayoutScope).
        // Built-in presets ("Strongbox", "Shadowveil") ship beside the exe under
        // Layouts/ (csproj copies them) and overlay read-only under user saves.
        var layoutsDir = Path.Combine(Path.GetDirectoryName(_configDir)!, "Layouts");
        _globalLayouts = new Settings.LayoutStore(
            layoutsDir, Path.Combine(AppContext.BaseDirectory, "Layouts"));

        ErrorLog.Initialize(_configDir);

        // Saved alteration designs — account-level, so the shared Config dir
        // rather than a profile dir, and loaded here so the Alterations menu
        // works before any connection.
        Alterations.Initialize(_configDir);

        // ── Game-window renderer (experimental, default off) ───────────────
        // The dock layout is built further down this constructor, and the
        // renderer has to be chosen when the Game document is constructed — but
        // GenieCore (and with it the live GenieConfig) is built lazily, on the
        // first connect or command. So read settings.cfg once, here, through the
        // real config parser rather than a bespoke one, so the value always
        // agrees with `#config useeditorgamewindow`. The instance is discarded:
        // it exists only to answer this single question.
        try
        {
            var startupConfig = new Genie.Core.Config.GenieConfig(dir);
            startupConfig.Load();
            UseEditorGameWindow   = startupConfig.UseEditorGameWindow;
            UseEditorRawXmlWindow = startupConfig.UseEditorRawXmlWindow;
            UseEditorStreamWindow = startupConfig.UseEditorStreamWindow;
        }
        catch (Exception ex)
        {
            // An unreadable/odd settings.cfg must never stop the window opening;
            // fall back to the shipped renderer.
            ErrorLog.Log("MainWindowViewModel.ReadRendererFlag", ex);
        }

        // Announce the resolved data root as the first game-window line.
        // "Which folder is Genie actually reading?" is the first question in
        // every portable-install report (#138) — answer it up front instead
        // of leaving users to folder archaeology.
        GameText.AddSystemLine(
            $"[data] root: {dir.Current.BasePath} ({(dir.Current.IsLocal ? "portable" : "user folder")})");

        // Maps live at the TOP LEVEL of the data tree, parallel to Config/
        // and Scripts/ — matching the Genie 4 layout users already know
        // (Genie 4 ships Art/, Config/, Help/, Icons/, Logs/, Maps/,
        // Plugins/, Scripts/, Sounds/ all at one level). An earlier rev
        // had Maps inside Config/, which (a) didn't match Genie 4 muscle
        // memory and (b) made the folder hard to point a git-clone at.
        // Users can still override via File → Change Maps Directory... to
        // point at a clone of GenieClient/Maps for git workflow.
        _defaultMapsDir     = dir.Current.ResolvePath("Maps");
        Paths               = PathSettings.Load(_pathsPath);

        // ── One-time migration: Config\Maps → Maps ─────────────────────────
        // Earlier builds defaulted to Config\Maps. If that folder exists with
        // files AND the new top-level Maps is empty/missing, move the files
        // up. Move (not copy) so we don't leave stale duplicates that drift
        // out of sync. If the user has explicitly pointed Paths.MapsDirectory
        // elsewhere, do nothing — their override wins.
        if (string.IsNullOrWhiteSpace(Paths.MapsDirectory))
        {
            var legacyMapsDir = Path.Combine(_configDir, "Maps");
            var newHasFiles   = Directory.Exists(_defaultMapsDir) &&
                                Directory.GetFiles(_defaultMapsDir, "*.xml").Length > 0;
            var legacyHasFiles = Directory.Exists(legacyMapsDir) &&
                                 Directory.GetFiles(legacyMapsDir, "*.xml").Length > 0;
            if (legacyHasFiles && !newHasFiles)
            {
                try
                {
                    Directory.CreateDirectory(_defaultMapsDir);
                    foreach (var src in Directory.GetFiles(legacyMapsDir, "*.xml"))
                    {
                        var dst = Path.Combine(_defaultMapsDir, Path.GetFileName(src));
                        if (!File.Exists(dst))
                            File.Move(src, dst);
                    }
                    // Try to remove the now-empty legacy folder. Quietly skip
                    // if it still has non-XML files — better to leave the
                    // empty husk than to lose data we didn't expect.
                    if (Directory.Exists(legacyMapsDir) &&
                        Directory.GetFileSystemEntries(legacyMapsDir).Length == 0)
                        Directory.Delete(legacyMapsDir);
                }
                catch (Exception ex) { ErrorLog.Log("MigrateMapsToTopLevel", ex); }
            }
        }

        // One-time import from a Genie 4 install. If the user has no explicit
        // override and the new location is empty, look for an existing Genie 4
        // Maps directory at %APPDATA%\Genie Client 4\Maps\ and *copy* the
        // XMLs over. Copy (not move) because many users still run Genie 4
        // alongside Genie 5 — taking their data away would break that.
        //
        // Path is Windows-specific; on macOS/Linux the resolved directory
        // simply won't exist, and the whole block is a quiet no-op.
        if (string.IsNullOrWhiteSpace(Paths.MapsDirectory) &&
            (!Directory.Exists(_defaultMapsDir) ||
             Directory.GetFiles(_defaultMapsDir, "*.xml").Length == 0))
        {
            var genie4MapsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Genie Client 4",
                "Maps");

            if (Directory.Exists(genie4MapsDir) &&
                Directory.GetFiles(genie4MapsDir, "*.xml").Length > 0)
            {
                try
                {
                    Directory.CreateDirectory(_defaultMapsDir);
                    foreach (var src in Directory.GetFiles(genie4MapsDir, "*.xml"))
                    {
                        var dst = Path.Combine(_defaultMapsDir, Path.GetFileName(src));
                        if (!File.Exists(dst)) File.Copy(src, dst);
                    }
                }
                catch (Exception ex) { ErrorLog.Log("ImportGenie4Maps", ex); }
            }
        }

        Mapper.MapsDirectory = string.IsNullOrWhiteSpace(Paths.MapsDirectory)
            ? _defaultMapsDir
            : Paths.MapsDirectory;
        // Maps ▸ Update Maps reads the enabled Maps feeds (and their festival /
        // quest subfolder toggles) from the same update-feeds.json the Updates
        // dialog and the startup check use.
        Mapper.FeedConfigDir = _configDir;
        Mapper.Notice = line => Avalonia.Threading.Dispatcher.UIThread.Post(() => GameText.AddSystemLine(line));

        Profiles.Load(_profilesPath);
        if (Profiles.LastLoadError is { } profileFault)
        {
            // The list is empty because the file was unreadable, not because the
            // user has no accounts. Log it: the alternative is a player opening a
            // fresh-looking client and concluding their saved logins are gone.
            ErrorLog.Log("ProfileStore.Load",
                new InvalidOperationException(
                    $"profiles.json could not be read — starting with an empty profile list. {profileFault}"));
        }

        Display = DisplaySettings.Load(_displayPath);
        Display.Apply();  // push values into Application.Resources
        Mapper.AttachDisplay(Display, _displayPath);
        UpgradeVitalsPresets();
        MoveVitalsTracks();
        UpgradeRoundtimePreset();

        // The map's colours are the automapper.* presets (public #406). Until
        // Genie's engine is built (first connect / command) they're read from the
        // shared presets file; a map colour an earlier Genie 5 kept in
        // display.json moves into the preset here, once.
        var startupPresets = new Settings.PresetColorStore(new Genie.Core.Presets.PresetEngine(), _configDir, () => null);
        if (MapperViewModel.MigrateLegacyColours(Display, startupPresets))
        {
            try { Display.Save(_displayPath); } catch { /* best effort: retried next launch */ }
        }
        Mapper.PresetStore = startupPresets;
        UpgradeUiPresets();
        Controls.PresetChrome.Store = startupPresets;   // ui.* chrome presets (#406)

        // ── Themes (#20) ──────────────────────────────────────────────────
        // Re-apply the persisted theme's chrome + Fluent variant on top of
        // the design-time Dark defaults. Chrome only: game-text colours come
        // from display.json (Display.Apply() above), so user tweaks survive.
        Themes = new Theming.ThemeService(Path.Combine(_configDir, "Themes"), Display);
        Themes.ApplyStartup();

        // Register every known dockable with the window-settings store so the
        // Layout tab in Configuration sees the full list. Genie 4 standard ids
        // (talk, whispers, …) inherit IfClosed defaults from the store's
        // built-in table; ours (game-text, vitals, …) just take generic defaults.
        WindowSettings.Register("game-text", "Game");
        WindowSettings.Register("vitals",    "Vitals");
        WindowSettings.Register("room",      "Room");
        WindowSettings.Register("backpack",  "Inventory");
        WindowSettings.Register("logons",    "Logons");
        WindowSettings.Register("talk",      "Talk");
        WindowSettings.Register("whispers",  "Whispers");
        WindowSettings.Register("thoughts",  "Thoughts");
        WindowSettings.Register("combat",    "Combat");
        WindowSettings.Register("familiar",  "Familiar");
        WindowSettings.Register("death",     "Deaths");
        WindowSettings.Register("assess",    "Assess");
        WindowSettings.Register("atmospherics", "Atmospherics");
        WindowSettings.Register("ooc",       "OOC");
        WindowSettings.Register("conversation", "Conversation");
        WindowSettings.Register("group",     "Group");
        WindowSettings.Register("log",       "Log");
        WindowSettings.Register("itemlog",   "ItemLog");
        WindowSettings.Register("mapper",    "Mapper");
        WindowSettings.Register("experience", "Experience");
        WindowSettings.Register("analytics",  "Analytics");
        WindowSettings.Register("active-spells", "Active Spells");
        WindowSettings.Register("time-tracker", "Time Tracker");
        WindowSettings.Register("inventory-view", "Inventory View");
        WindowSettings.Register("scripts",   "Script Manager");   // id predates the panel's evolution into the manager
        WindowSettings.Register("scene",     "Portrait");   // Genie 4's Portrait window (room/scene art); id predates the rename
        WindowSettings.Register("mobs",      "Mobs");
        WindowSettings.Register("players",   "Players");
        WindowSettings.Register("objects",   "Objects");
        WindowSettings.Register("raw-xml",   "Raw XML");
        WindowSettings.Register("injuries",  "Injuries");
        WindowSettings.Register("healing",   "Healing");

        // ── Global → per-window propagation ─────────────────────────────
        // When the user changes DisplaySettings (color, font, etc.), the
        // updated values get pushed into Application.Resources by
        // Display.Apply()'s internal subscription. But each tool's
        // ApplySettings() resolves its per-window foreground/font ONCE at
        // construct + on per-window WindowSettings.Changed — it doesn't
        // see global resource changes on its own.
        //
        // For windows using the "Use default" sentinel
        // (Foreground="Default" / FontFamily=""/ FontSize=0), we want a
        // global change to ripple through. Solution: fire NotifyChanged()
        // on every registered WindowSettings whenever the relevant Display
        // property changes — that re-runs ApplySettings, which re-runs
        // WindowSettingsResolver.* against the freshly-pushed resources.
        //
        // Skip(1) suppresses the initial-value fire (Display.Apply() already
        // pushed the seeded values; nothing to repaint yet at construct).
        Display.WhenAnyValue(
                x => x.GameColorHex,
                x => x.FontFamily,
                x => x.FontSize)
            .Skip(1)
            .Subscribe(_ =>
            {
                foreach (var s in WindowSettings.All.Values)
                    s.NotifyChanged();
            });

        Command = new CommandViewModel((cmd, typed) => SendCommand(cmd, typed),
            () => _core?.Config?.HistoryMinLength ?? Genie.Core.Config.GenieConfig.DefaultHistoryMinLength);

        var factory = new GenieDockFactory(this);

        // Keep the Window-menu check marks aligned with the dock's actual state:
        // when the user closes a tab via its X, the factory raises DockableClosed
        // and we flip the matching bool to false. Same for DockableAdded on re-open.
        factory.DockableClosed += (_, e) =>
        {
            if (e.Dockable?.Id is { Length: > 0 } id)
                Avalonia.Threading.Dispatcher.UIThread.Post(() => SetVisibilityBool(id, false));
        };
        factory.DockableAdded += (_, e) =>
        {
            if (e.Dockable?.Id is { Length: > 0 } id)
                Avalonia.Threading.Dispatcher.UIThread.Post(() => SetVisibilityBool(id, true));
        };

        DockFactory = factory;
        // Build the built-in tabbed layout first. The document mode, window
        // geometry and MDI window positions are NOT restored from the last
        // session: they come from a layout. The global default layout, when
        // the user has set one, replaces this at the end of the constructor
        // (ApplyStartupLayout, public #505); a profile's own default replaces
        // that on connect (ApplyDefaultLayoutForConnect).
        DockLayout  = factory.BuildDefaultLayout();
        // Float memory (public #359) is restored AFTER the layout is built, so
        // a panel the startup layout just docked keeps that placement and only
        // the panels it left closed inherit last session's "I had this floating"
        // decision. See GenieDockFactory.ImportFloatMemory for the precedence.
        factory.ImportFloatMemory(Settings.FloatMemoryStore.Load(_floatMemoryPath));
        factory.FloatMemoryChanged += ScheduleFloatMemorySave;
        // Out-of-box default: the Mapper floats in its own window rather than
        // docking at the centre-bottom. Arm the pending-float flag; the window
        // floats it from MainWindow.OnOpened, once the dock tree + owner window
        // are live (FloatDockable needs both).
        //
        // BUT only for a genuinely fresh setup: if the user has already defined
        // the Mapper's location in a saved default layout/profile, that layout
        // owns placement (applied on connect via ApplyDefaultLayoutForConnect) —
        // don't override it with a float. This is the "keep what the user chose"
        // rule, and it also removes the float→re-dock flicker for those users.
        if (!HasUserDefinedDefaultLayout())
            factory.PendingMapperFloat = true;

        // Wire the Mapper's "pop out" button. Done here (after factory exists)
        // because the VM doesn't carry a factory reference itself.
        Mapper.FloatRequested = () => factory.FloatTool("mapper");

        ConnectCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            var result = await ShowConnectDialog.Handle(Unit.Default);
            if (result is null) return;
            // Same teardown as #connect — character change must drop the old
            // session (and Genie-owned Lich) before the new auto-launch.
            await ReplaceSessionAsync(result.Config, result.Profile);
        });

        DisplaySettingsCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            var ok = await ShowDisplaySettingsDialog.Handle(Display);
            if (!ok) return;
            Display.Save(_displayPath);
            // Mirror #365's toggle into settings.cfg so #config alwaysshowscrollbars
            // and #config list report what the dialog just set.
            if (_core is not null && _core.Config.AlwaysShowScrollbars != Display.AlwaysShowScrollbars)
            {
                _core.Config.AlwaysShowScrollbars = Display.AlwaysShowScrollbars;
                _core.Config.Save();
            }
        });

        ConfigurationCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            // The dialog scopes every config file to the selected profile.
            // When the selected profile matches the connected one, edits go
            // straight to the live engines; otherwise edits act on draft
            // engines loaded from that profile's directory.
            RefreshProfiles();
            var cfgVm = new ConfigurationViewModel(_core, _configDir, Profiles, ConnectedProfile, WindowSettings, Display, _displayPath,
                                                   GetProfileConfigDir);
            // TTS hooks for the Text-to-Speech tab — this VM owns the TtsService.
            cfgVm.SpeakSample     = text => _tts?.Speak(text, Services.TtsPriority.High);
            cfgVm.TtsVoiceChanged = () => _tts?.Reset();
            // Layout ▸ Windows Add / Remove (public #500).
            cfgVm.LiveUserWindows = UserWindows;
            // Server Dialogs grid: the windows a dialog can be put beside.
            cfgVm.DialogTargetWindows = dialogId =>
                (DockFactory as GenieDockFactory)?.DialogTargetWindows(dialogId)
                ?? (IReadOnlyList<(string, string)>)Array.Empty<(string, string)>();
            cfgVm.TtsInstallVoice = () => InstallTtsVoiceAsync(Services.VoiceCatalog.Default);
            // One voice list across Piper + system voices (public #368).
            var tts = _tts;
            cfgVm.TtsListVoices = tts is null
                ? null
                : () => tts.ListVoices().Select(v => (v.SettingValue, tts.Label(v))).ToList();
            await ShowConfigurationDialog.Handle(cfgVm);
        });

        // File -> Import from Genie 4...
        // Opens the Genie4ImportDialog with auto-detected source path +
        // probe + per-type checkboxes + Global/Profile routing. The dialog
        // needs the live engines to apply imports to, so build the core on
        // demand exactly like the first typed command does — offline import
        // into the global Config folder is a designed use case (#164).
        Genie4ImportCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            EnsureCoreBuilt(null, eagerLoadOfflineRules: true);
            if (_core is null) return;   // EnsureCoreBuilt always assigns; guards the nullable field
            var profileDir   = ConnectedProfile is not null ? GetProfileConfigDir(ConnectedProfile) : null;
            var profileChar  = ConnectedProfile?.CharacterName;
            var importVm = new Genie4ImportViewModel(_core, _configDir, profileDir, profileChar,
                globalLayouts:  _globalLayouts,
                profileLayouts: profileDir is not null ? new Settings.LayoutStore(Path.Combine(profileDir, "Layouts")) : null);
            await ShowGenie4ImportDialog.Handle(importVm);
        });

        // File -> Cross-Zone Connections...
        // Opens the meta-graph editor where users curate transit links
        // between zones (boats, climb-walls, etc.). The file lives at
        // {MapsDirectory}/ZoneConnections.xml — same dir as the zone
        // XMLs, so the community Maps repo absorbs it on `git pull`.
        ZoneConnectionsCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            var mapsDir = Mapper.MapsDirectory;
            if (string.IsNullOrWhiteSpace(mapsDir))
            {
                GameText.AddSystemLine("[mapper] No Maps directory set — pick one via File → Change Maps Directory first.");
                return;
            }
            var repo = new Genie.Core.Mapper.ZoneConnectionsRepository(
                System.IO.Path.Combine(mapsDir, "ZoneConnections.xml"));
            var vm = new ZoneConnectionsViewModel(repo, mapsDir);
            await ShowZoneConnectionsDialog.Handle(vm);
        });

        // ── Layout save/load (Workspace presets) ──────────────────────────
        // Captures current panel arrangement + display flags into a named
        // JSON file; loading restores all of them. Matches the muscle
        // memory of Genie 4's Layout menu: "I have a hunt layout and a
        // crafting layout, switch with one click."

        // Save As: prompt for a name via the Interaction, then capture and
        // persist to the ACTIVE store (connected profile, else global). Empty
        // name = user cancelled the prompt.
        SaveLayoutAsCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            // Genie 4's Save Layout As opened with the loaded layout's name.
            var prompt = new LayoutSavePrompt(
                DefaultName:      LoadedLayoutName() is { Length: > 0 } loaded
                                      ? loaded
                                      : $"Layout {DateTime.Now:yyyy-MM-dd}",
                ProfileAvailable: _profileLayouts is not null,
                ProfileNames:     _profileLayouts?.List() ?? Array.Empty<string>(),
                GlobalNames:      _globalLayouts.List());

            Settings.LayoutStore store;
            string name;
            while (true)
            {
                var result = await ShowLayoutSavePrompt.Handle(prompt);
                if (result is null || string.IsNullOrWhiteSpace(result.Name)) return;

                var toProfile = result.Scope == LayoutScope.Profile && _profileLayouts is not null;
                store = toProfile ? _profileLayouts! : _globalLayouts;
                name  = result.Name.Trim();

                // The name is pre-filled and OK is the default button, so ask
                // before a layout is replaced. No goes back to the dialog with
                // the name and scope as they were.
                if (!store.Exists(name)) break;
                var question = new LayoutOverwriteQuestion("Save Layout As",
                    $"The {(toProfile ? "profile" : "global")} layout '{name}' already exists. Replace it?");
                if (await ConfirmLayoutOverwrite.Handle(question)) break;
                prompt = prompt with
                {
                    DefaultName  = name,
                    DefaultScope = toProfile ? LayoutScope.Profile : LayoutScope.Global,
                };
            }

            var layout  = CaptureCurrentLayout();
            layout.Name = name;
            store.Save(layout);
            RememberLoadedLayout(layout.Name, store);
            RefreshSavedLayoutList();
            GameText.AddSystemLine(
                $"[layout] saved '{layout.Name}' ({(ReferenceEquals(store, _profileLayouts) ? "profile" : "global")})");
        });

        // Save Default Layout: Genie 4's item of that name. No dialog while the
        // window has a saved profile (the one it is, or was last, connected on).
        // With none, it writes the default every profile without its own starts
        // with, so the menu asks first; the typed command is a deliberate act
        // and does not.
        SaveDefaultLayoutCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            if (!DefaultLayoutGoesToProfile && !await ConfirmLayoutOverwrite.Handle(
                    new LayoutOverwriteQuestion("Save Default Layout",
                        "This window has no saved profile, so this sets the global default layout, " +
                        "which every profile without a default of its own starts with. Save it?")))
                return;
            SaveDefaultLayout();
        });
        SaveDefaultLayoutCommand.ThrownExceptions.Subscribe(ex => ErrorLog.Log("SaveDefaultLayoutCommand", ex));

        // The submenu's two items (public #506) name where the layout goes, so
        // neither asks first: For All Characters is the global default even
        // while a profile is connected, as Genie 4's one default layout was.
        SaveDefaultLayoutForCharacterCommand = ReactiveCommand.Create(() => SaveDefaultLayout(LayoutScope.Profile));
        SaveDefaultLayoutForCharacterCommand.ThrownExceptions.Subscribe(ex => ErrorLog.Log("SaveDefaultLayoutForCharacterCommand", ex));
        SaveDefaultLayoutForAllCommand = ReactiveCommand.Create(() => SaveDefaultLayout(LayoutScope.Global));
        SaveDefaultLayoutForAllCommand.ThrownExceptions.Subscribe(ex => ErrorLog.Log("SaveDefaultLayoutForAllCommand", ex));
        SaveSizedDefaultLayoutForCharacterCommand = ReactiveCommand.Create(() => SaveSizedDefaultLayout(LayoutScope.Profile));
        SaveSizedDefaultLayoutForCharacterCommand.ThrownExceptions.Subscribe(ex => ErrorLog.Log("SaveSizedDefaultLayoutForCharacterCommand", ex));
        SaveSizedDefaultLayoutForAllCommand = ReactiveCommand.Create(() => SaveSizedDefaultLayout(LayoutScope.Global));
        SaveSizedDefaultLayoutForAllCommand.ThrownExceptions.Subscribe(ex => ErrorLog.Log("SaveSizedDefaultLayoutForAllCommand", ex));
        this.WhenAnyValue(x => x.ConnectedProfile).Subscribe(_ =>
        {
            this.RaisePropertyChanged(nameof(CanSaveDefaultForCharacter));
            this.RaisePropertyChanged(nameof(SaveDefaultForCharacterHeader));
        });

        // ── Edit → Theme commands (#20) ───────────────────────────────────
        // Apply is instant + persisted; the whole UI repaints live via the
        // DynamicResource palette (no restart). Applying a theme also seeds
        // the game-text/echo colours — later Display Settings tweaks and
        // per-stream preset colours always win over the theme.
        ApplyThemeCommand = ReactiveCommand.Create<ThemeMenuItem>(item =>
        {
            if (item is null) return;
            var theme = Themes.Find(item.Name);
            if (theme is null)
            {
                GameText.AddSystemLine($"[theme] unknown theme '{item.Name}'");
                return;
            }
            Themes.Apply(theme);
            Display.Save(_displayPath);
            RefreshThemeList();
            GameText.AddSystemLine($"[theme] applied '{theme.Name}'");
        });

        // Snapshot the live palette (incl. any tweaked game/echo colours)
        // into Config/Themes/{name}.json and make it the active theme.
        SaveThemeAsCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            var name = await ShowThemeNamePrompt.Handle("My Theme");
            if (string.IsNullOrWhiteSpace(name)) return;
            var saved = Themes.SaveCurrentAs(name);
            if (saved is null)
            {
                GameText.AddSystemLine(
                    $"[theme] can't save as '{name}' — that name is reserved by a built-in theme");
                return;
            }
            Display.Save(_displayPath);
            RefreshThemeList();
            GameText.AddSystemLine(
                $"[theme] saved current colours as '{saved.Name}' → {Path.Combine(_configDir, "Themes")}");
        });

        // Edit Theme… — full colour-role editor with live preview. The VM
        // previews every change through ThemeService.Preview, so by the time
        // the dialog closes the app is painted with the edited palette:
        // Save persists + activates it; Cancel/✕ restores the pre-edit state.
        EditThemeCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            var editor = new ThemeEditorViewModel(Themes, Display);
            var saved  = await ShowThemeEditorDialog.Handle(editor);
            if (!saved)
            {
                editor.RestoreOriginal();
                return;
            }

            var theme = editor.BuildTheme();
            if (!Themes.SaveOrUpdateCustom(theme))
            {
                // CanSave gating makes this near-impossible; belt & braces.
                editor.RestoreOriginal();
                GameText.AddSystemLine(
                    $"[theme] can't save '{theme.Name}' — that name is reserved by a built-in theme");
                return;
            }
            Themes.Apply(theme);
            Display.Save(_displayPath);
            RefreshThemeList();
            GameText.AddSystemLine(
                $"[theme] saved and applied '{theme.Name}' → {Path.Combine(_configDir, "Themes")}");
        });

        ResetThemeCommand = ReactiveCommand.Create(() =>
        {
            Themes.Apply(Theming.BuiltInThemes.Dark);
            Display.Save(_displayPath);
            RefreshThemeList();
            GameText.AddSystemLine("[theme] reset to Dark");
        });

        RefreshThemeListCommand = ReactiveCommand.Create(RefreshThemeList);
        RefreshThemeList();

        // Load: parameter is the menu item, which carries the layout's scope so
        // we read from the right store. Applies the saved state to the live VM.
        LoadLayoutCommand = ReactiveCommand.Create<LayoutMenuItem>(item =>
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Name)) return;
            var store  = item.Scope == LayoutScope.Profile ? _profileLayouts : _globalLayouts;
            var loaded = store?.Load(item.Name);
            if (loaded is null)
            {
                GameText.AddSystemLine($"[layout] could not load '{item.Name}'");
                return;
            }
            ApplyLayout(loaded, store);
            GameText.AddSystemLine(
                $"[layout] loaded '{item.Name}'{(item.Scope == LayoutScope.Global ? " (global)" : "")}");
        });

        // Browse: Genie 4's "Load Layout..." was a file dialog. The file is
        // applied, not copied into a store; Save Layout As keeps it.
        BrowseLayoutCommand = ReactiveCommand.CreateFromTask<LayoutMenuItem>(async _ =>
        {
            if (await PickLayoutFileAsync() is { } path)
                await LoadLayoutFromFileAsync(path);
        });
        BrowseLayoutCommand.ThrownExceptions.Subscribe(ex => ErrorLog.Log("BrowseLayoutCommand", ex));

        // Reset: bin the current state and let the dock factory rebuild
        // from the canonical 3-column default. Useful as an "I broke
        // something" escape hatch.
        ResetLayoutCommand = ReactiveCommand.Create(() =>
        {
            // Reset is a *default* presentation, so the Mapper should float
            // (matches first-run). Arm before ApplyLayout — its legacy fallback
            // rebuilds the default tree — then float once the tree settles.
            if (DockFactory is GenieDockFactory rf) rf.PendingMapperFloat = true;
            ApplyLayout(new Settings.SavedLayout
            {
                Name              = "Default",
                VisibleTools      = new List<string> {
                    "game-text", "room", "backpack", "mapper",
                    "logons", "talk", "whispers", "thoughts", "combat",
                },
                HandsStripVisible    = true,
                HandsStripAtBottom   = true,
                ShowStatusBar        = true,
                RoundTimeOnHandsStrip= false,
                ScriptBarAtBottom    = true,
                ShowGameText         = true,
                ShowEchoText         = true,
                ShowScriptText       = true,
            });
            RememberLoadedLayout(null, null);   // the built-in arrangement is not a saved layout
            GameText.AddSystemLine("[layout] reset to default");
            FloatMapperAfterLayout();
        });

        // Refresh the menu's "Load ▶" list — called on SubmenuOpened
        // for the Layout menu so we re-read disk if new files landed.
        RefreshLayoutListCommand = ReactiveCommand.Create(RefreshSavedLayoutList);

        // Manage Layouts… — copy between scopes/profiles, set defaults,
        // rename, delete. Build a VM over the current stores + all profiles,
        // show the dialog, then refresh the Load menu since the set may change.
        ManageLayoutsCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            RefreshProfiles();
            var vm = new ManageLayoutsViewModel(
                _globalLayouts,
                _profileLayouts,
                ConnectedProfile,
                Profiles.Profiles,
                p => new Settings.LayoutStore(Path.Combine(GetProfileConfigDir(p), "Layouts")),
                Display,
                () => Display.Save(_displayPath),
                SaveProfiles)
            {
                IsLoaded = (store, name) => store.Folder == _loadedLayoutFolder
                    && _loadedLayoutName is { } loaded && store.MatchesUserFile(loaded, name),
                // Read at the time of the write, not only when the dialog
                // opened: another window may have deleted the profile since,
                // and a change made to it would write it back (public #533).
                ProfileStillSaved = p => { RefreshProfiles(); return Profiles.IsSaved(p.Id); },
            };
            vm.LoadedLayoutRenamed += name => _loadedLayoutName = name;
            await ShowManageLayoutsDialog.Handle(vm);
            RefreshSavedLayoutList();
        });

        // ── Help → Check for Updates ────────────────────────────────────────
        // Builds a fresh UpdatesDialogViewModel each open so it picks up
        // any feed-config edits made via the #plugin add command bar verb.
        // Maps directory + zone repo + plugin manager come from the live core
        // when connected; pre-connect, the Maps tab works against the
        // configured default directory but plugin install/update needs a
        // running PluginManager to hot-swap (otherwise it just drops the DLL).
        ShowUpdatesCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            var store      = new Genie.Core.Update.FeedConfigStore(_configDir);
            var mapsDir    = Paths?.MapsDirectory is { Length: > 0 } md
                                 ? md
                                 : Path.Combine(Path.GetDirectoryName(_configDir)!, "Maps");
            var zoneRepo   = _core?.ZoneRepository ?? new Genie.Core.Mapper.MapZoneRepository();
            var pluginMgr  = _core?.Plugins;
            // Scripts pull into the repo-scripts target: ScriptDir unless the
            // user set a separate reposcriptdir (issue #221) — the engine
            // resolves from ScriptDir first and falls back to the repo dir, so
            // pulled scripts stay runnable while local edits survive updates.
            // Pre-connect, the shared root.
            var scriptsDir = _core is not null
                                 ? _core.Config.RepoScriptDir
                                 : Path.Combine(Path.GetDirectoryName(_configDir)!, "Scripts");
            var vm = new UpdatesDialogViewModel(store, mapsDir, _pluginsDir, scriptsDir, zoneRepo, pluginMgr);
            await ShowUpdatesDialog.Handle(vm);
            // Re-run a background check so the badge reflects post-dialog state
            // (a successful update during the session should clear the dot).
            // Core is NOT re-checked: each Velopack check spends one of
            // GitHub's 60 anonymous requests an hour. If the dialog checked
            // Core, take its answer; otherwise keep the startup check's.
            if (vm.CoreCanUpdate && !vm.CoreCheckFailed
                && vm.CoreLatestVersion != "(not checked yet)")
                _coreUpdateAvailable = vm.CoreUpdateAvailable;
            _ = CheckForUpdatesInBackgroundAsync(includeCore: false);
        });

        // Help → About — version, links, license, credits. No input/output.
        ShowAboutCommand = ReactiveCommand.CreateFromTask(async () =>
            await ShowAboutDialog.Handle(Unit.Default));

        // Help → Changelog — read the bundled release notes in-app (#155).
        ShowChangelogCommand = ReactiveCommand.CreateFromTask(async () =>
            await ShowChangelogDialog.Handle(Unit.Default));

        // Maps → AutoMapper Settings (#147) — slim consolidation dialog.
        ShowMapperSettingsCommand = ReactiveCommand.CreateFromTask(async () =>
            await ShowMapperSettingsDialog.Handle(Unit.Default));

        // ── Alterations menu ────────────────────────────────────────────────
        // The Alteration Buddy plugin (Djordje, GPL-3.0) brought in-house. The
        // library is plain local files, so every one of these works offline and
        // before connecting — none of them touch the game session.
        ShowAlterationDesignerCommand = ReactiveCommand.CreateFromTask(async () =>
            await ShowAlterationDesignerDialog.Handle(-1));

        OpenAlterationCommand = ReactiveCommand.CreateFromTask<int>(async index =>
            await ShowAlterationDesignerDialog.Handle(index));

        ImportAlterationsCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            var path = await PickAlterationCsvAsync(forSave: false);
            if (string.IsNullOrEmpty(path)) return;

            var added = Alterations.ImportGenie4(path);
            GameText.AddSystemLine(string.IsNullOrEmpty(Alterations.StatusText)
                ? $"[alterations] imported {added} design(s) from {Path.GetFileName(path)}."
                : $"[alterations] {Alterations.StatusText}");
        });

        ExportAlterationsCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            var path = await PickAlterationCsvAsync(forSave: true);
            if (string.IsNullOrEmpty(path)) return;

            var ok = Alterations.ExportGenie4(path);
            GameText.AddSystemLine(ok
                ? $"[alterations] exported {Alterations.Designs.Count} design(s) to {path} " +
                   "(titles and notes are not part of the Genie 4 format and were dropped)."
                : $"[alterations] {Alterations.StatusText}");
        });

        ReloadAlterationsCommand = ReactiveCommand.Create(() =>
        {
            Alterations.Reload();
            GameText.AddSystemLine(string.IsNullOrEmpty(Alterations.StatusText)
                ? $"[alterations] reloaded {Alterations.Designs.Count} design(s)."
                : $"[alterations] {Alterations.StatusText}");
        });

        OpenAlterationsFolderCommand = ReactiveCommand.Create(() =>
            OpenFolder(_configDir, "OpenAlterationsFolder"));

        OpenAlterationGuideCommand = ReactiveCommand.Create(() =>
            OpenUrl("https://elanthipedia.play.net/Alteration", "the Alteration guide"));

        OpenWitchsWorkshopCommand  = ReactiveCommand.Create(() =>
            OpenUrl("https://sites.google.com/site/thewitchsworkshop/", "The Witch's Workshop"));

        // All Help-menu external links funnel through OpenUrl() (defined below),
        // which hands the URL to the OS shell. Ported from the Genie 4 Help menu;
        // the repo links target GenieClient/Genie5, the community links are the
        // same game/community resources Genie 4 shipped.
        OpenDiscordCommand         = ReactiveCommand.Create(() => OpenUrl("https://discord.gg/MtmzE2w",                     "Discord"));
        OpenLatestReleaseCommand   = ReactiveCommand.Create(() => OpenUrl("https://github.com/GenieClient/Genie5/releases/latest", "the releases page"));
        OpenGitHubCommand          = ReactiveCommand.Create(() => OpenUrl("https://github.com/GenieClient/Genie5",          "GitHub"));
        OpenWikiCommand            = ReactiveCommand.Create(() => OpenUrl("https://github.com/GenieClient/Genie5/wiki",     "the wiki"));
        OpenPlayNetCommand         = ReactiveCommand.Create(() => OpenUrl("https://www.play.net/dr",                        "Play.net"));
        OpenElanthipediaCommand    = ReactiveCommand.Create(() => OpenUrl("https://elanthipedia.play.net",                 "Elanthipedia"));
        OpenDrServiceCommand       = ReactiveCommand.Create(() => OpenUrl("https://drservice.info",                        "DR Service"));
        OpenLichDiscordCommand     = ReactiveCommand.Create(() => OpenUrl("https://discord.gg/uxZWxuX",                     "the Lich Discord"));
        OpenIsharonSettingsCommand = ReactiveCommand.Create(() => OpenUrl("https://www.elanthia.org/GenieSettings/",       "Isharon's Genie Settings"));

        // ── Scripts menu (Genie 4 parity) ───────────────────────────────────
        // All routes through #-verbs the CommandEngine already handles via
        // ICommandHost. Going through ProcessInput keeps the audit trail
        // identical to a typed command, which matters for the alias / trigger
        // pipeline and the Game-window echo.
        ListRunningScriptsCommand = ReactiveCommand.Create(() => _core?.PostCommand("#scripts"));
        PauseAllScriptsCommand    = ReactiveCommand.Create(() => _core?.PostCommand("#pauseall"));
        ResumeAllScriptsCommand   = ReactiveCommand.Create(() => _core?.PostCommand("#resumeall"));
        AbortAllScriptsCommand    = ReactiveCommand.Create(() => _core?.PostCommand("#stopall"));
        TraceAllScriptsCommand    = ReactiveCommand.Create<string>(level => _core?.PostCommand($"#traceall {level ?? "0"}"));

        OpenScriptsFolderCommand = ReactiveCommand.Create(() =>
        {
            // Open the SAME folder the script engine actually loads from —
            // Core's resolved ScriptDir — so the menu and the engine never
            // disagree (issue #37). This also honors a per-profile data root
            // and portable mode automatically, since Core's ScriptDir tracks
            // the active data root. Pre-connect, fall back to the shared root
            // next to the config dir.
            var scriptsDir = _core is not null
                                 ? _core.Config.ScriptDir
                                 : Path.Combine(Path.GetDirectoryName(_configDir)!, "Scripts");
            OpenFolder(scriptsDir, "OpenScriptsFolder");
        });

        // Seed the Help ▸ Update Settings checkboxes from update-feeds.json,
        // then fire the startup check so the Help-menu badge + status-bar
        // notice surface any pending updates without the user having to open
        // the dialog. Errors are swallowed — badge stays clear on network
        // failure. The check honours the per-kind CheckOnStartup policies and
        // auto-applies where the matching Auto-Apply toggle is on.
        LoadUpdatePolicies();
        DismissUpdateNoticeCommand = ReactiveCommand.Create(() => { UpdateNotice = ""; });

        DismissXmlGapNoticeCommand = ReactiveCommand.Create(() => { XmlGapNotice = ""; });
        ReportXmlGapCommand = ReactiveCommand.Create(() =>
        {
            if (_pendingXmlGapDraft is { } gapDraft)
                OpenIssueDraft(gapDraft, "the XML gap report");
            XmlGapNotice = "";
        });
        // Listings cache + rate-limit deadline, shared by every Genie window
        // (see GithubApiBudget) — keeps re-checks off GitHub's hourly quota.
        Genie.Core.Update.Sources.GithubApiBudget.CacheDirectory =
            Path.Combine(Path.GetDirectoryName(_configDir)!, "Cache", "github");
        if (StartupUpdateCheckEnabled)
            _ = CheckForUpdatesInBackgroundAsync();

        this.WhenAnyValue(x => x.UpdatesAvailable)
            .Subscribe(_ => this.RaisePropertyChanged(nameof(HelpMenuHeader)));

        // ── Plugins menu ────────────────────────────────────────────────────
        RefreshPluginListCommand = ReactiveCommand.Create(RefreshPluginList);
        OpenPluginsFolderCommand = ReactiveCommand.Create(OpenPluginsFolder);
        ReloadPluginsCommand     = ReactiveCommand.Create(() =>
        {
            if (_core is null) { GameText.AddSystemLine("[plugin] connect first to (re)load plugins."); return; }
            _core.Plugins.DiscoverAndLoad(_pluginsDir);
            RefreshPluginList();
            GameText.AddSystemLine($"[plugin] {_core.Plugins.Plugins.Count} plugin(s) loaded.");
        });

        ToggleStatusBarCommand = ReactiveCommand.Create(() =>
        {
            Display.ShowStatusBar = !Display.ShowStatusBar;
            Display.Save(_displayPath);
        });

        ToggleTypeAheadCounterCommand = ReactiveCommand.Create(() =>
        {
            Display.ShowTypeAheadCounter = !Display.ShowTypeAheadCounter;
            Display.Save(_displayPath);
        });

        ToggleIconBarCommand = ReactiveCommand.Create(() =>
        {
            Display.ShowIconBar = !Display.ShowIconBar;
            Display.Save(_displayPath);
        });

        ToggleWindowBannersCommand = ReactiveCommand.Create(() =>
        {
            Display.ShowWindowBanners = !Display.ShowWindowBanners;
            Display.Save(_displayPath);
        });

        ToggleMagicPanelsCommand = ReactiveCommand.Create(() =>
        {
            Display.ShowMagicPanels = !Display.ShowMagicPanels;
            Display.Save(_displayPath);
        });

        ToggleCombinedSpellTimerCommand = ReactiveCommand.Create(() =>
        {
            Display.CombinedSpellTimer = !Display.CombinedSpellTimer;
            Display.Save(_displayPath);
        });

        ToggleZoneRoomIdCommand = ReactiveCommand.Create(() =>
        {
            Display.ShowZoneRoomId = !Display.ShowZoneRoomId;
            Display.Save(_displayPath);
        });

        ToggleZoneRoomNumberCommand = ReactiveCommand.Create(() =>
        {
            Display.ZoneRoomShowNumber = !Display.ZoneRoomShowNumber;
            Display.Save(_displayPath);
        });

        // Switch between tabbed/docked and windowed (MDI) document modes.
        // Rebuilds the container tree — the panel view-models are reused — but
        // CARRIES the arrangement across (public #363): the panels that are open
        // stay open, closed ones stay closed, and the grouping/sizing is
        // translated as far as the other mode can express it. It used to build
        // the other mode's canonical default, throwing the user's layout away.
        // Then re-syncs the Window-menu check marks against the new tree.
        ToggleWindowedModeCommand = ReactiveCommand.Create(() =>
        {
            if (DockFactory is not GenieDockFactory factory) return;
            if (Display.WindowedMode)
            {
                // Leaving windowed mode — capture the current window geometry
                // into the in-memory cache so toggling back restores positions
                // within this session. (Not written to disk; restart-persistence
                // is via a saved layout only.)
                _mdiBoundsCache = factory.CaptureMdiBounds();
                Display.WindowedMode = false;
                var tabbed = factory.ConvertToTabbedLayout();
                DockLayout = tabbed.Root;
                // Floats need the new tree live and the owner window realized —
                // the same deferral ApplyLayout uses.
                if (tabbed.Floats.Count > 0)
                    Avalonia.Threading.Dispatcher.UIThread.Post(
                        () => { factory.RestoreFloatingWindows(tabbed.Floats); RefreshVisibilityBools(); },
                        Avalonia.Threading.DispatcherPriority.Background);
                // Landing on the default structure presents its floating Mapper.
                if (tabbed.FloatMapper)
                {
                    factory.PendingMapperFloat = true;
                    FloatMapperAfterLayout();
                }
            }
            else
            {
                Display.WindowedMode = true;
                // Reads the open panels + floats, closes the floats (the
                // duplicate-window guard ApplyLayout also needs), then builds.
                DockLayout = factory.ConvertToMdiLayout(_mdiBoundsCache);
            }
            RefreshVisibilityBools();
            GameText.AddSystemLine($"[layout] {(Display.WindowedMode ? "windowed (MDI)" : "tabbed")} mode");
        });

        ToggleGuildInTitleCommand = ReactiveCommand.Create(() =>
        {
            Display.ShowGuildInTitle = !Display.ShowGuildInTitle;
            Display.Save(_displayPath);
        });

        ToggleDisconnectPopupCommand = ReactiveCommand.Create(() =>
        {
            Display.ShowDisconnectPopup = !Display.ShowDisconnectPopup;
            Display.Save(_displayPath);
            // Mirror into settings.cfg so #config disconnectpopup / #config list
            // report the menu's state (public #555).
            if (_core?.Config is { } cfg && cfg.DisconnectPopup != Display.ShowDisconnectPopup)
            {
                cfg.DisconnectPopup = Display.ShowDisconnectPopup;
                cfg.Save();
            }
        });

        ToggleAlwaysOnTopCommand = ReactiveCommand.Create(() =>
        {
            Display.AlwaysOnTop = !Display.AlwaysOnTop;
            Display.Save(_displayPath);
            // Mirror into settings.cfg so #config alwaysontop / #config list
            // report what the window is actually doing (Genie 4 parity key).
            if (_core?.Config is { } cfg && cfg.AlwaysOnTop != Display.AlwaysOnTop)
            {
                cfg.AlwaysOnTop = Display.AlwaysOnTop;
                cfg.Save();
            }
        });

        ToggleHandsBarCommand = ReactiveCommand.Create(() =>
        {
            Display.ShowHandsBar = !Display.ShowHandsBar;
            Display.Save(_displayPath);
        });

        HandsBarToTopCommand = ReactiveCommand.Create(() =>
        {
            Display.HandsAtBottom = false;
            Display.Save(_displayPath);
        });

        HandsBarToBottomCommand = ReactiveCommand.Create(() =>
        {
            Display.HandsAtBottom = true;
            Display.Save(_displayPath);
        });

        ToggleEnhancedHandsStripCommand = ReactiveCommand.Create(() =>
        {
            Display.UseEnhancedHandsStrip = !Display.UseEnhancedHandsStrip;
            Display.Save(_displayPath);
        });

        ToggleRestedExpBarCommand = ReactiveCommand.Create(() =>
        {
            Display.ShowRestedExpBar = !Display.ShowRestedExpBar;
            Display.Save(_displayPath);
        });

        RoundTimeToCommandBarCommand = ReactiveCommand.Create(() =>
        {
            Display.RoundTimeOnHandsStrip = false;
            Display.Save(_displayPath);
        });

        RoundTimeToHandsStripCommand = ReactiveCommand.Create(() =>
        {
            Display.RoundTimeOnHandsStrip = true;
            Display.Save(_displayPath);
        });

        SetRoundTimeStyleCommand = ReactiveCommand.Create<string>(style =>
        {
            Display.RoundTimeStyle = DisplaySettings.RoundTimeStyles.Normalize(style);
            Display.Save(_displayPath);
        });

        // The RT badge repaints whenever presets change or load (#404).
        Highlighting.UserHighlights.RulesChanged += RefreshRtBadgeColors;
        RefreshRtBadgeColors();

        ToggleKeepRoundTimeVisibleCommand = ReactiveCommand.Create(() =>
        {
            Display.KeepRoundTimeVisible = !Display.KeepRoundTimeVisible;
            Display.Save(_displayPath);
        });

        ScriptBarToTopCommand = ReactiveCommand.Create(() =>
        {
            Display.ScriptBarAtBottom = false;
            Display.Save(_displayPath);
        });

        ScriptBarToBottomCommand = ReactiveCommand.Create(() =>
        {
            Display.ScriptBarAtBottom = true;
            Display.Save(_displayPath);
        });

        // #349 — the three Genie 4 Layout-menu items Genie 5 was missing.
        ToggleScriptBarCommand = ReactiveCommand.Create(() =>
        {
            Display.ShowScriptBar = !Display.ShowScriptBar;
            Display.Save(_displayPath);
        });

        IconBarToTopCommand = ReactiveCommand.Create(() =>
        {
            Display.IconBarAtBottom = false;
            Display.Save(_displayPath);
        });

        IconBarToBottomCommand = ReactiveCommand.Create(() =>
        {
            Display.IconBarAtBottom = true;
            Display.Save(_displayPath);
        });

        StatusBarToTopCommand = ReactiveCommand.Create(() =>
        {
            Display.StatusBarAtBottom = false;
            Display.Save(_displayPath);
        });

        StatusBarToBottomCommand = ReactiveCommand.Create(() =>
        {
            Display.StatusBarAtBottom = true;
            Display.Save(_displayPath);
        });

        // ── Session recorder ──────────────────────────────────────────────
        // Logs sit beside Config under {AppData}/Genie5/ to mirror the layout
        // TestHarness writes to. Always allocate the recorder (cheap — just
        // ensures the dir exists); IsRecording stays false until the user
        // toggles via the File menu.
        // Wire a diagnostic-log callback so subscribe/stop events surface in
        // the main Game window. Critical for debugging recorder issues —
        // without this, a silent zero-chunks subscription is invisible.
        Recorder = new SessionRecorder(_logsDir, msg =>
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => GameText.AddSystemLine(msg));
        });

        // AutoLog (Genie 4) — automatic rendered-text session log. Started in
        // ConnectAsync when Config.AutoLog is on; stopped in DisconnectAsync.
        AutoLogger = new SessionTextLogger(_logsDir);
        Recorder.CurrentFileChanged += file =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => IsRecording = file is not null);

        ToggleRecordingCommand = ReactiveCommand.Create(() =>
        {
            if (Recorder.IsRecording)
            {
                Recorder.Stop();
            }
            else if (_core is null)
            {
                // Don't silently no-op — Avalonia's auto-toggle CheckBox on the
                // MenuItem has already flipped the visual checkmark to ✓ at this
                // point, and the user has no way to tell that recording didn't
                // actually start. Tell them in the Game window, and then force
                // IsRecording back to false (the line below) so the menu's
                // OneWay binding repaints it as unchecked.
                GameText.AddSystemLine("[recorder] cannot start — not connected. Connect first, then enable Record Session.");
            }
            else
            {
                var name = !string.IsNullOrWhiteSpace(_core.State.CharacterName)
                    ? _core.State.CharacterName
                    : ConnectedProfile?.CharacterName ?? "unknown";
                Recorder.Start(_core, name);
            }

            // CRITICAL: ALWAYS reconcile the bool to the recorder's actual
            // state at the end of every toggle. Avalonia's `ToggleType=CheckBox`
            // MenuItem auto-toggles its IsChecked on click BEFORE the command
            // runs; if the command then early-returns (e.g. _core was null),
            // the visual ✓ stays on but the recorder never started. Forcing
            // IsRecording = Recorder.IsRecording here pushes the truth back
            // through the OneWay binding so the menu repaints correctly.
            IsRecording = Recorder.IsRecording;
        });

        ToggleMuteCommand = ReactiveCommand.Create(() =>
        {
            var config = _core?.Config;
            if (config is null)
            {
                // Same auto-toggle trap as Record Session above: the checkmark
                // already flipped visually, so say why nothing happened and let
                // the reconcile below repaint it unchecked.
                GameText.AddSystemLine("[sounds] Connect to a game first — settings load with the session.");
            }
            else
            {
                // Route through SetSetting so this is the same write path as
                // `#config muted` — it fires ConfigChanged(Muted) for any other
                // listener — then persist like the #config handler does.
                bool mute = config.PlaySounds;
                config.SetSetting("muted", mute.ToString());
                config.Save();
                if (mute) _audio.Stop();   // cut any in-flight SFX immediately
                GameText.AddSystemLine(mute
                    ? "[sounds] muted — trigger/highlight sounds and #play are off (#config muted true)."
                    : "[sounds] unmuted.");
            }

            // Reconcile the checkbox to the config's actual state (see the
            // IsRecording note above for why this must run on every toggle).
            IsMuted = !(_core?.Config.PlaySounds ?? true);
        });

        // Title-bar composition — show "🔴 REC" suffix while recording so the
        // user can't forget the capture is running (matches the compliance
        // review's recommendation that recording always be visibly indicated).
        // The red-circle emoji (U+1F534) is rendered with its intrinsic red
        // glyph by every modern color-emoji font; OS window-title chrome
        // strings are otherwise plain text with no markup for per-char color,
        // so this is the simplest reliable way to make the indicator red.
        this.WhenAnyValue(x => x.ConnectionStatus, x => x.CharacterGuild,
                          x => x.IsRecording, x => x.Display.ShowGuildInTitle,
                          x => x.IsCapturing, x => x.ConnectionSecurity)
            .Subscribe(_ => UpdateWindowTitle());

        // Compound visibility: ShowRtInCommandBar is true only when the
        // character is in RT AND the user chose the command-bar position.
        // ShowRtOnHandsStrip is its mirror. Bind both XAML badges to these
        // so toggling the position re-routes the visible badge live without
        // needing a converter or MultiBinding in the XAML.
        // KeepRoundTimeVisible pins the badge on outside RT (dimmed via
        // RtBadgeOpacity) so the slot doesn't collapse between roundtimes.
        this.WhenAnyValue(
                x => x.Vitals.InRoundTime,
                x => x.Display.RoundTimeOnHandsStrip,
                x => x.Display.KeepRoundTimeVisible)
            .Subscribe(_ =>
            {
                var shown = Vitals.InRoundTime || Display.KeepRoundTimeVisible;
                ShowRtInCommandBar = shown && !Display.RoundTimeOnHandsStrip;
                ShowRtOnHandsStrip = shown &&  Display.RoundTimeOnHandsStrip;
                RtBadgeOpacity     = Vitals.InRoundTime ? 1.0 : 0.45;
            });

        // Same shape for the Script Bar's two slots (#357): the strip only
        // shows when something is running, in whichever slot the user picked.
        this.WhenAnyValue(
                x => x.ScriptBar.HasScripts,
                x => x.Display.ScriptBarAtBottom,
                x => x.Display.ShowScriptBar)
            .Subscribe(_ =>
            {
                // Three-way now (#349): something is running AND the user has
                // not hidden the strip AND this is the chosen slot.
                var shown = ScriptBar.HasScripts && Display.ShowScriptBar;
                ShowScriptBarTop    = shown && !Display.ScriptBarAtBottom;
                ShowScriptBarBottom = shown &&  Display.ScriptBarAtBottom;
            });

        // ── Per-dockable toggle commands ───────────────────────────────────
        // Each command derives the new desired state from the dock factory's
        // actual state (not from the bool), so the menu and dock can never
        // get out of sync even if something was closed via the dock's own X.
        ToggleGameCommand     = MakeToggleCommand("game-text", v => GameVisible     = v);
        ToggleVitalsCommand   = MakeToggleCommand("vitals",    v => VitalsVisible   = v);
        ToggleRoomCommand     = MakeToggleCommand("room",      v => RoomVisible     = v);
        ToggleBackpackCommand = MakeToggleCommand("backpack",  v => BackpackVisible = v);
        // Mapper gets a bespoke toggle: when shown and the user hasn't pinned
        // its placement via a default layout, open it as a FLOATING window
        // (its natural V5 home — matches the startup auto-float) rather than
        // docked at the centre-bottom. A user with a saved default layout keeps
        // their docked placement.
        ToggleMapperCommand   = ReactiveCommand.Create(() =>
        {
            if (DockFactory is not GenieDockFactory factory) return;
            var newVisible = !factory.IsToolVisible("mapper");
            // FloatedLast first: a user with a saved default layout normally
            // keeps their docked Mapper, but if they floated it this session
            // (or last, via the persisted memory) that's the fresher choice.
            if (newVisible && (factory.FloatedLast("mapper") || !HasUserDefinedDefaultLayout()))
                factory.ShowToolFloating("mapper");
            else
                factory.SetToolVisibility("mapper", newVisible);
            MapperVisible = newVisible;
        });
        ToggleExperienceCommand = MakeToggleCommand("experience", v => ExperienceVisible = v);
        ToggleAnalyticsCommand  = MakeToggleCommand("analytics",  v => AnalyticsVisible  = v);
        ToggleActiveSpellsCommand = MakeToggleCommand("active-spells", v => ActiveSpellsVisible = v);
        ToggleTimeTrackerCommand = MakeToggleCommand("time-tracker", v => TimeTrackerVisible = v);
        ToggleInventoryViewCommand = MakeToggleCommand("inventory-view", v => InventoryViewVisible = v);
        ToggleLogonsCommand   = MakeToggleCommand("logons",    v => LogonsVisible   = v);
        ToggleTalkCommand     = MakeToggleCommand("talk",      v => TalkVisible     = v);
        ToggleWhispersCommand = MakeToggleCommand("whispers",  v => WhispersVisible = v);
        ToggleThoughtsCommand = MakeToggleCommand("thoughts",  v => ThoughtsVisible = v);
        ToggleCombatCommand   = MakeToggleCommand("combat",    v => CombatVisible   = v);
        ToggleFamiliarCommand = MakeToggleCommand("familiar",  v => FamiliarVisible = v);
        ToggleDeathCommand    = MakeToggleCommand("death",     v => DeathVisible    = v);
        ToggleAssessCommand   = MakeToggleCommand("assess",    v => AssessVisible   = v);
        ToggleAtmosphericsCommand = MakeToggleCommand("atmospherics", v => AtmosphericsVisible = v);
        ToggleOocCommand      = MakeToggleCommand("ooc",       v => OocVisible      = v);
        ToggleConversationCommand = MakeToggleCommand("conversation", v => ConversationVisible = v);
        ToggleGroupCommand    = MakeToggleCommand("group",     v => GroupVisible    = v);
        ToggleLogCommand      = MakeToggleCommand("log",       v => LogVisible      = v);
        ToggleItemLogCommand  = MakeToggleCommand("itemlog",   v => ItemLogVisible  = v);
        // The panel reads live off Core (script library scan, running-scripts
        // list, folder open) but Core itself is built lazily on first
        // connect/command (EnsureCoreBuilt). Opening the panel before either
        // of those has happened must not leave it stuck showing an empty
        // library — build Core first via beforeShow, the same on-demand
        // pattern Genie4ImportCommand uses. See also EnsureScriptsPanelReady.
        //
        // preferFloating: the Script Manager's registered home is the 22%-wide
        // right column it shares with Backpack/Experience/etc, and it is a
        // four-pane view (library tree + running list + detail + log) — at that
        // width it's unusable (public #359). Until the user docks it somewhere
        // themselves, it opens as its own window, at whatever size and position
        // they last gave it.
        ToggleScriptsCommand  = MakeToggleCommand("scripts",   v => ScriptsVisible  = v, beforeShow: EnsureScriptsPanelReady, preferFloating: true);
        ToggleSceneCommand    = MakeToggleCommand("scene",     v => SceneVisible    = v);
        ToggleMobsCommand     = MakeToggleCommand("mobs",      v => MobsVisible     = v);
        TogglePlayersCommand  = MakeToggleCommand("players",   v => PlayersVisible  = v);
        ToggleObjectsCommand  = MakeToggleCommand("objects",   v => ObjectsVisible  = v);
        ToggleRawXmlCommand   = MakeToggleCommand("raw-xml",   v => RawXmlVisible   = v);
        ToggleInjuriesCommand = MakeToggleCommand("injuries",  v => InjuriesVisible = v);
        ToggleHealingCommand  = MakeToggleCommand("healing",   v => HealingVisible = v);

        // (ResetLayoutCommand is assigned earlier — using ApplyLayout() with a
        // SavedLayout that goes through factory.BuildDefaultLayout(). A second
        // assignment here previously overwrote that with a shallow
        // SetToolVisibility loop, which left drag-redocked panels in place and
        // forced Vitals into a docked slot. Removed; the earlier assignment is
        // the canonical reset path.)

        DisconnectCommand = ReactiveCommand.CreateFromTask(
            DisconnectAsync,
            this.WhenAnyValue(x => x.IsConnected));

        ExitCommand = ReactiveCommand.Create(() =>
        {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                desktop.Shutdown();
        });

        SetMapsDirectoryCommand     = ReactiveCommand.CreateFromTask(SetMapsDirectoryAsync);
        OpenMapsFolderCommand       = ReactiveCommand.Create(OpenMapsFolder);
        OpenRecordingsFolderCommand = ReactiveCommand.Create(OpenRecordingsFolder);
        OpenLogInEditorCommand      = ReactiveCommand.Create(OpenLogInEditor);
        // File ▸ Open Directory: data root + active config dir (Logs/Maps/
        // Scripts/Plugins reuse their existing commands). The config dir is
        // read at click time so it tracks the per-character profile switch.
        OpenDataFolderCommand       = ReactiveCommand.Create(
            () => OpenFolder(Path.GetDirectoryName(_configDir)!, "OpenDataFolder"));
        OpenConfigFolderCommand     = ReactiveCommand.Create(
            () => OpenFolder(_core?.Config.ConfigProfileDir ?? _configDir, "OpenConfigFolder"));
        TogglePerfOverlayCommand    = ReactiveCommand.Create(() => Perf.Toggle());

        // ── Analyst Capture commands ───────────────────────────────────────
        ToggleAnalystCaptureCommand = ReactiveCommand.CreateFromTask(ToggleAnalystCaptureAsync);
        RunRecipeCommand            = ReactiveCommand.CreateFromTask<RecipeMenuItem>(item => RunRecipeAsync(item.Recipe));
        StartManualCaptureCommand   = ReactiveCommand.CreateFromTask(StartManualCaptureAsync);
        StopCaptureCommand          = ReactiveCommand.Create(() => StopCapture("stopped by user"));
        OpenCaptureFolderCommand    = ReactiveCommand.Create(OpenCaptureFolder);
        SetCaptureFolderCommand     = ReactiveCommand.CreateFromTask(async () => { await SetCaptureFolderAsync(); });
        SetRecipeFolderCommand      = ReactiveCommand.CreateFromTask(SetRecipeFolderAsync);
        RefreshRecipes();

        // ── Exception logging for every async ReactiveCommand ────────────────
        // Without a subscriber on ThrownExceptions, ReactiveUI considers the
        // exception unobserved and tears down the process. Route everything
        // to ErrorLog so causes are recorded instead of silent exits.
        // (This block lives at the END of the constructor on purpose — every
        // command above must already be assigned before we deref it.)
        ConfigurationCommand  .ThrownExceptions.Subscribe(ex => ErrorLog.Log("ConfigurationCommand",   ex));
        ConnectCommand        .ThrownExceptions.Subscribe(ex => ErrorLog.Log("ConnectCommand",         ex));
        DisconnectCommand     .ThrownExceptions.Subscribe(ex => ErrorLog.Log("DisconnectCommand",      ex));
        DisplaySettingsCommand.ThrownExceptions.Subscribe(ex => ErrorLog.Log("DisplaySettingsCommand", ex));

        // Last, with every panel and command in place: open in the user's
        // global default layout, as Genie 4 did (public #505).
        ApplyStartupLayout();
    }

    /// <summary>
    /// Persist the current <see cref="Profiles"/> list to disk. Called by the
    /// connect dialog after a Save / Delete action.
    /// </summary>
    public void SaveProfiles()
    {
        // Save is atomic and non-throwing; a false return means the profile the
        // user just entered did NOT reach disk. Silently dropping that would
        // have them discover it at the next launch.
        if (!Profiles.Save(_profilesPath, ProfileInUse))
            ErrorLog.Log("ProfileStore.Save",
                new IOException($"could not write {_profilesPath} — profile changes were not saved ({Profiles.LastSaveError})."));
        UpdateWindowTitle();   // the only saved profile is named in the title
    }

    /// <summary>
    /// Take in the profiles other running copies of the app have saved since
    /// this one read the file. Called before a profile list is shown, so a
    /// profile made in another window is there to pick, and is not made twice.
    /// </summary>
    public void RefreshProfiles()
    {
        Profiles.Refresh(_profilesPath, ProfileInUse);
        UpdateWindowTitle();   // the only saved profile is named in the title
    }

    /// <summary>The profile a save or refresh keeps in the list though another
    /// window deleted it: the one this window is connected on, and only while
    /// it is connected. It is kept, not written back. <see cref="ConnectedProfile"/>
    /// stays set after a disconnect; without the second condition a window
    /// that once connected on a profile would keep it for as long as it stayed
    /// open.</summary>
    private Guid? ProfileInUse => IsConnected ? ConnectedProfile?.Id : null;

    /// <summary>
    /// File → Maps Directory... Opens a native folder picker, persists the
    /// choice, and re-points the Mapper VM at the new directory. Designed to
    /// be aimed at a <c>git clone</c> of GenieClient/Maps so users can edit
    /// zones in Genie and contribute back via standard git workflow.
    /// </summary>
    /// <summary>
    /// Open the current Maps directory in the host OS's file browser
    /// (Explorer on Windows, Finder on macOS, xdg-open on Linux).
    /// Uses an OS-specific launcher because passing the directory path as
    /// the FileName of <see cref="System.Diagnostics.ProcessStartInfo"/>
    /// fails on Windows ("Location is not available") — Explorer needs the
    /// path as an ARGUMENT, not as the executable.
    /// </summary>
    // ── #plugin command bar handler ─────────────────────────────────────────
    //
    //   #plugin                       list loaded + available
    //   #plugin list
    //   #plugin enable  <id|name>     enable a loaded plugin
    //   #plugin disable <id|name>     disable a loaded plugin
    //   #plugin unload  <id|name>     unload a loaded plugin (releases the .dll)
    //   #plugin load    <file>        load a .dll from the Plugins folder
    //   #plugin reload                re-scan the folder, load all new
    //   #plugin folder                open the Plugins folder
    //   #plugin sources               list configured plugin update feeds
    //   #plugin add     <url>         add a plugin source (paste GitHub URL or owner/repo)
    //   #plugin update                check + apply every enabled plugin feed
    //   #plugin update  <id|name>     check + apply one plugin feed
    private void HandlePluginCommand(string args)
    {
        if (_core is null) { GameText.AddSystemLine("[plugin] connect first."); return; }

        var trimmed = (args ?? string.Empty).Trim();
        var split   = trimmed.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var sub     = split.Length > 0 ? split[0].ToLowerInvariant() : "list";
        var rest    = split.Length > 1 ? split[1].Trim() : string.Empty;

        switch (sub)
        {
            case "":
            case "list":    PluginCmdList();                 break;
            case "enable":  PluginCmdSetEnabled(rest, true); break;
            case "disable": PluginCmdSetEnabled(rest, false);break;
            case "unload":  PluginCmdUnload(rest);           break;
            case "load":    PluginCmdLoad(rest);             break;
            case "reload":  ReloadPluginsCommand.Execute().Subscribe(); RefreshPluginList(); break;
            case "folder":  OpenPluginsFolder();             break;
            case "sources": PluginCmdSources();              break;
            case "add":     PluginCmdAddSource(rest);        break;
            case "update":  _ = PluginCmdUpdateAsync(rest);  break;
            default:
                GameText.AddSystemLine(
                    "[plugin] usage: #plugin [list | enable <id> | disable <id> | unload <id> | load <file> | reload | folder | sources | add <url> | update [<id>]]");
                break;
        }
    }

    private void PluginCmdList()
    {
        GameText.AddSystemLine("[plugin] loaded:");
        var any = false;
        foreach (var p in _core!.Plugins.Plugins)
        {
            GameText.AddSystemLine($"  {p.Name} v{p.Version}  [{p.Id}]  {(p.Enabled ? "enabled" : "disabled")}");
            any = true;
        }
        if (!any) GameText.AddSystemLine("  (none loaded)");

        if (Directory.Exists(_pluginsDir))
        {
            var unloaded = Directory.EnumerateFiles(_pluginsDir, "*.dll")
                .Where(f => !_core.Plugins.IsFileLoaded(f)).ToList();
            if (unloaded.Count > 0)
            {
                GameText.AddSystemLine("[plugin] available to load:");
                foreach (var f in unloaded) GameText.AddSystemLine($"  {Path.GetFileName(f)}");
            }
        }
    }

    /// <summary>Find a loaded plugin by exact id or name (case-insensitive).</summary>
    private Genie.Plugins.IGeniePlugin? FindPlugin(string idOrName)
        => _core!.Plugins.Plugins.FirstOrDefault(p =>
               p.Id.Equals(idOrName,   StringComparison.OrdinalIgnoreCase) ||
               p.Name.Equals(idOrName, StringComparison.OrdinalIgnoreCase));

    private void PluginCmdSetEnabled(string idOrName, bool enabled)
    {
        if (string.IsNullOrWhiteSpace(idOrName)) { GameText.AddSystemLine($"[plugin] usage: #plugin {(enabled ? "enable" : "disable")} <id|name>"); return; }
        if (FindPlugin(idOrName) is not { } p) { GameText.AddSystemLine($"[plugin] not loaded: '{idOrName}'"); return; }
        p.Enabled = enabled;
        RefreshPluginList();
        GameText.AddSystemLine($"[plugin] '{p.Name}' {(enabled ? "enabled" : "disabled")}.");
    }

    private void PluginCmdUnload(string idOrName)
    {
        if (string.IsNullOrWhiteSpace(idOrName)) { GameText.AddSystemLine("[plugin] usage: #plugin unload <id|name>"); return; }
        if (FindPlugin(idOrName) is not { } p) { GameText.AddSystemLine($"[plugin] not loaded: '{idOrName}'"); return; }
        _core!.Plugins.Unload(p.Id);
        RefreshPluginList();
        GameText.AddSystemLine($"[plugin] unloaded '{p.Id}'.");
    }

    private void PluginCmdLoad(string file)
    {
        if (string.IsNullOrWhiteSpace(file)) { GameText.AddSystemLine("[plugin] usage: #plugin load <file.dll>"); return; }
        if (!Directory.Exists(_pluginsDir)) { GameText.AddSystemLine("[plugin] no Plugins folder."); return; }

        // Match by filename, with or without the .dll extension (case-insensitive).
        var match = Directory.EnumerateFiles(_pluginsDir, "*.dll").FirstOrDefault(f =>
        {
            var n = Path.GetFileName(f);
            return n.Equals(file, StringComparison.OrdinalIgnoreCase)
                || Path.GetFileNameWithoutExtension(n).Equals(file, StringComparison.OrdinalIgnoreCase);
        });

        if (match is null) { GameText.AddSystemLine($"[plugin] no such DLL in Plugins folder: '{file}'"); return; }
        if (_core!.Plugins.IsFileLoaded(match)) { GameText.AddSystemLine($"[plugin] already loaded: {Path.GetFileName(match)}"); return; }

        if (_core.Plugins.LoadFile(match)) GameText.AddSystemLine($"[plugin] loaded from {Path.GetFileName(match)}.");
        else                                GameText.AddSystemLine($"[plugin] no plugin found in {Path.GetFileName(match)}.");
        RefreshPluginList();
    }

    /// <summary>Rebuild the Plugins-menu list from the live session's loaded
    /// plugins. Empty when not connected (plugins load on connect).</summary>
    private void RefreshPluginList()
    {
        PluginMenuItems.Clear();
        AvailablePluginFiles.Clear();
        if (_core is null) return;

        // Loaded plugins (enable/disable + unload).
        foreach (var p in _core.Plugins.Plugins)
        {
            var id = p.Id;
            PluginMenuItems.Add(new PluginMenuItem(p, onUnload: () =>
            {
                _core?.Plugins.Unload(id);
                RefreshPluginList();
                GameText.AddSystemLine($"[plugin] unloaded '{id}'.");
            }));
        }

        // Unloaded DLLs in the folder (load each individually).
        if (Directory.Exists(_pluginsDir))
            foreach (var dll in Directory.EnumerateFiles(_pluginsDir, "*.dll"))
            {
                if (_core.Plugins.IsFileLoaded(dll)) continue;
                var path = dll;
                AvailablePluginFiles.Add(new PluginFileItem(Path.GetFileName(dll), onLoad: () =>
                {
                    if (_core?.Plugins.LoadFile(path) == true)
                        GameText.AddSystemLine($"[plugin] loaded from {Path.GetFileName(path)}.");
                    else
                        GameText.AddSystemLine($"[plugin] no plugin found in {Path.GetFileName(path)}.");
                    RefreshPluginList();
                }));
            }
    }

    private void OpenPluginsFolder() => OpenFolder(_pluginsDir, "OpenPluginsFolder");

    // ── Help → Check for Updates: background check ─────────────────────────
    //
    // Runs cheap CheckAsync on every enabled feed in the background, honouring
    // the per-kind Help ▸ Update Settings policies: kinds with CheckOnStartup
    // off are skipped entirely; kinds with Auto-Apply on install what the
    // check finds (Maps / Plugins / Scripts immediately; Core stages via
    // Velopack to install on exit — never a surprise restart). Results drive
    // the Help-menu ● badge and the status-bar UpdateNotice strip. Failures
    // are silent — we'd rather a flaky network not produce a misleading badge.
    /// <summary>The last Core check's answer, reused when a re-check skips Core.</summary>
    private bool _coreUpdateAvailable;

    /// <summary>
    /// Whether a new window checks GitHub for updates as it opens. The test
    /// assemblies turn it off: a check from a test reaches the network, writes
    /// the GitHub cache into the test's data folder, and with Maps auto-apply
    /// on can install maps there, so a test's result would depend on GitHub.
    /// </summary>
    internal static bool StartupUpdateCheckEnabled { get; set; } = true;

    private async Task CheckForUpdatesInBackgroundAsync(bool includeCore = true)
    {
        try
        {
            var store   = new Genie.Core.Update.FeedConfigStore(_configDir);
            var cfg     = store.Load();
            var mapsDir = Paths?.MapsDirectory is { Length: > 0 } md
                              ? md
                              : Path.Combine(Path.GetDirectoryName(_configDir)!, "Maps");
            var zoneRepo = _core?.ZoneRepository ?? new Genie.Core.Mapper.MapZoneRepository();
            var pluginMgr = _core?.Plugins;
            var channel   = string.IsNullOrWhiteSpace(cfg.Core.Channel) ? "stable" : cfg.Core.Channel;

            var available = new List<string>();   // kinds with updates awaiting a click
            var applied   = new List<string>();   // kinds the auto-apply toggles handled

            if (cfg.MapsPolicy.CheckOnStartup)
                foreach (var feed in cfg.Maps.Where(f => f.Enabled))
                {
                    try
                    {
                        // Root folder plus any festival / quest subfolder the
                        // row opted into — same sources the Updates dialog
                        // row builds, so the startup check sees what it sees.
                        var u = new Genie.Core.Update.Updaters.MapsUpdater(
                            zoneRepo, mapsDir, Genie.Core.Update.MapsFeedSources.Create(feed));
                        if (!(await u.CheckAsync()).UpdateAvailable) continue;
                        if (cfg.MapsPolicy.AutoApply && (await u.ApplyAsync()).Succeeded)
                            applied.Add("Maps");
                        else
                            available.Add("Maps");
                    }
                    catch { /* silent — see method header */ }
                }

            if (cfg.PluginsPolicy.CheckOnStartup)
                foreach (var feed in cfg.Plugins.Where(f => f.Enabled))
                {
                    try
                    {
                        var src = new Genie.Core.Update.Sources.GithubReleasesSource(feed.Owner, feed.Repo);
                        var u = new Genie.Core.Update.Updaters.PluginUpdater(
                            feed, src, _pluginsDir, pluginMgr, channel);
                        if (!(await u.CheckAsync()).UpdateAvailable) continue;
                        if (cfg.PluginsPolicy.AutoApply && (await u.ApplyAsync()).Succeeded)
                            applied.Add("Plugins");
                        else
                            available.Add("Plugins");
                    }
                    catch { /* silent — see method header */ }
                }

            // Same repo-scripts pull target the Updates dialog uses (issue
            // #221): ScriptDir unless a separate reposcriptdir is configured.
            var scriptsDir = _core is not null
                                 ? _core.Config.RepoScriptDir
                                 : Path.Combine(Path.GetDirectoryName(_configDir)!, "Scripts");
            if (cfg.ScriptsPolicy.CheckOnStartup)
                foreach (var feed in cfg.Scripts.Where(f => f.Enabled))
                {
                    try
                    {
                        var src = UpdatesDialogViewModel.MakeScriptsSource(feed);
                        var u = new Genie.Core.Update.Updaters.ScriptsUpdater(scriptsDir, new[] { src }, feed.IgnoredFiles);
                        if (!(await u.CheckAsync()).UpdateAvailable) continue;
                        if (cfg.ScriptsPolicy.AutoApply && (await u.ApplyAsync()).Succeeded)
                            applied.Add("Scripts");
                        else
                            available.Add("Scripts");
                    }
                    catch { /* silent — see method header */ }
                }

            // Core app — only meaningful when running from a Velopack install
            // (CoreAppUpdater short-circuits with "(dev build)" otherwise, so
            // there's no risk of spurious badges from dev runs).
            if (!includeCore)
            {
                if (_coreUpdateAvailable) available.Add("Genie");
            }
            else if (cfg.CorePolicy.CheckOnStartup)
                try
                {
                    var coreUrl = $"https://github.com/{cfg.Core.Owner}/{cfg.Core.Repo}";
                    var core    = new Services.CoreAppUpdater(coreUrl, channel);
                    var chk     = await core.CheckAsync();
                    if (!chk.Failed) _coreUpdateAvailable = false;
                    if (chk.UpdateAvailable)
                    {
                        if (cfg.CorePolicy.AutoApply && (await core.StageOnExitAsync()).Succeeded)
                            applied.Add($"Genie v{chk.LatestVersion} (installs on exit)");
                        else
                        {
                            available.Add("Genie");
                            _coreUpdateAvailable = true;
                        }
                    }
                }
                catch { /* silent — see method header */ }

            // Compose the status-bar notice. Both lists empty → clear it, so a
            // previous notice whose updates have since been applied never lingers.
            var avail = available.Distinct().ToList();
            var done  = applied.Distinct().ToList();
            var parts = new List<string>(2);
            if (avail.Count > 0) parts.Add($"Updates available: {string.Join(", ", avail)}");
            if (done.Count  > 0) parts.Add($"Auto-updated: {string.Join(", ", done)}");
            var notice = string.Join("  ·  ", parts);

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                UpdatesAvailable = avail.Count > 0;
                UpdateNotice     = notice;
            });
        }
        catch { /* belt-and-braces */ }
    }

    // ── #plugin sources / add / update ─────────────────────────────────────
    //
    // Backend lives in Genie.Core.Update (see PluginUpdater + GithubReleasesSource +
    // PluginSourceParser + FeedConfigStore). Phase 3 will surface the same operations
    // through a proper Updates dialog; until then these command-line entry points let
    // the user manage and exercise plugin feeds.

    private Genie.Core.Update.FeedConfigStore PluginFeedStore()
        => new(_configDir);

    private void PluginCmdSources()
    {
        var cfg = PluginFeedStore().Load();
        GameText.AddSystemLine("[plugin] sources:");
        if (cfg.Plugins.Count == 0)
        {
            GameText.AddSystemLine("  (none configured) — try `#plugin add https://github.com/Owner/Repo`");
            return;
        }
        foreach (var f in cfg.Plugins)
        {
            var enabled = f.Enabled ? "on " : "off";
            var src     = string.IsNullOrEmpty(f.Owner) ? f.ManifestUrl : $"{f.Owner}/{f.Repo}";
            GameText.AddSystemLine($"  [{enabled}] {f.Name}  ({f.Kind} · {src})  asset={f.AssetPattern}");
        }
    }

    private void PluginCmdAddSource(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            GameText.AddSystemLine("[plugin] usage: #plugin add <github-url-or-owner/repo>");
            return;
        }

        if (!Genie.Core.Update.PluginSourceParser.TryParse(url, out var entry, out var err))
        {
            GameText.AddSystemLine($"[plugin] {err}");
            return;
        }

        var store = PluginFeedStore();
        var cfg   = store.Load();
        // Dedupe by id — re-adding overwrites the prior entry rather than duplicating.
        var existing = cfg.Plugins.FirstOrDefault(p =>
            p.Id.Equals(entry.Id, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            cfg.Plugins.Remove(existing);
            GameText.AddSystemLine($"[plugin] (replacing existing entry for {entry.Id})");
        }
        cfg.Plugins.Add(entry);

        if (store.Save(cfg))
            GameText.AddSystemLine($"[plugin] added '{entry.Name}' ({entry.Owner}/{entry.Repo}, asset {entry.AssetPattern}). Run `#plugin update {entry.Name}` to install.");
        else
            GameText.AddSystemLine($"[plugin] failed to save {store.FilePath}");
    }

    private async Task PluginCmdUpdateAsync(string idOrName)
    {
        var cfg     = PluginFeedStore().Load();
        var channel = cfg.Core.Channel;
        var targets = string.IsNullOrWhiteSpace(idOrName)
            ? cfg.Plugins.Where(p => p.Enabled).ToList()
            : cfg.Plugins.Where(p =>
                  p.Enabled &&
                  (p.Id.Equals(idOrName,   StringComparison.OrdinalIgnoreCase) ||
                   p.Name.Equals(idOrName, StringComparison.OrdinalIgnoreCase))).ToList();

        if (targets.Count == 0)
        {
            GameText.AddSystemLine(string.IsNullOrWhiteSpace(idOrName)
                ? "[plugin] no enabled plugin sources to update."
                : $"[plugin] no enabled source matches '{idOrName}'. Try `#plugin sources`.");
            return;
        }

        foreach (var feed in targets)
        {
            await PluginCmdUpdateOneAsync(feed, channel);
        }
    }

    private async Task PluginCmdUpdateOneAsync(Genie.Core.Update.FeedEntry feed, string channel)
    {
        Genie.Core.Update.Sources.IReleaseSource source;
        switch (feed.Kind.ToLowerInvariant())
        {
            case "github-releases":
                source = new Genie.Core.Update.Sources.GithubReleasesSource(feed.Owner, feed.Repo);
                break;
            default:
                GameText.AddSystemLine($"[plugin] source kind '{feed.Kind}' not supported yet (entry: {feed.Name}).");
                return;
        }

        var updater = new Genie.Core.Update.Updaters.PluginUpdater(
            feed:       feed,
            source:     source,
            pluginsDir: _pluginsDir,
            manager:    _core!.Plugins,
            channel:    channel);

        var progress = new Progress<Genie.Core.Update.UpdateProgress>(p =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                GameText.AddSystemLine($"[plugin:{feed.Name}] {p.Item} — {p.Status}")));

        try
        {
            var check = await updater.CheckAsync();
            if (check.Failed)
            {
                GameText.AddSystemLine($"[plugin:{feed.Name}] check failed: {check.LatestVersion}");
                return;
            }
            if (!check.UpdateAvailable)
            {
                GameText.AddSystemLine($"[plugin:{feed.Name}] up to date ({check.LatestVersion}).");
                return;
            }

            GameText.AddSystemLine($"[plugin:{feed.Name}] update available: {updater.CurrentVersion} → {check.LatestVersion}");
            var result = await updater.ApplyAsync(progress);
            GameText.AddSystemLine($"[plugin:{feed.Name}] {result.Summary}");
            foreach (var e in result.Errors) GameText.AddSystemLine($"[plugin:{feed.Name}] ERROR: {e}");
            RefreshPluginList();
        }
        catch (Exception ex)
        {
            GameText.AddSystemLine($"[plugin:{feed.Name}] FAILED: {ex.Message}");
        }
    }

    /// <summary>Open a folder in the OS file browser, creating it if missing.
    /// See <see cref="Genie.Core.Runtime.FileBrowser"/> for why this must use
    /// <c>ArgumentList</c> rather than string arguments (paths with spaces,
    /// e.g. macOS <c>~/Library/Application Support/Genie5</c>).</summary>
    private static void OpenFolder(string dir, string logTag)
    {
        try
        {
            Genie.Core.Runtime.FileBrowser.OpenDirectory(dir, createIfMissing: true);
        }
        catch (Exception ex) { ErrorLog.Log(logTag, ex); }
    }

    /// <summary>
    /// Opens <paramref name="url"/> in the user's default browser. Hand off to
    /// the OS shell via <c>UseShellExecute = true</c> — required by .NET for URL
    /// strings (the runtime won't launch them as raw filenames) and the same
    /// cross-platform pattern the parser uses for in-game <c>&lt;a href&gt;</c>
    /// link clicks. On failure we surface the URL in the game window so the user
    /// can open it manually rather than failing silently. <paramref name="label"/>
    /// is the human-readable name used in that fallback message.
    /// </summary>
    private void OpenUrl(string url, string label)
    {
        try
        {
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            // NEVER echo ex.Message here: .NET builds it as "…trying to start
            // process '<url>' with working directory '<cwd>'", so it carries the
            // whole URL plus the user's account name — and users paste these
            // lines straight into public issue reports (#307).
            GameText.AddSystemLine(
                $"[help] could not open {label} — {Genie.Core.Diagnostics.BrowserLaunch.SafeReason(ex)}. " +
                $"Visit {Genie.Core.Diagnostics.BrowserLaunch.ShortUrl(url)} manually.");
        }
    }

    /// <summary>
    /// Open a GitHub new-issue prefill URL for <paramref name="draft"/>. If the
    /// browser handoff fails, the draft is written to the log directory and the
    /// user is pointed at the file — the prefill URL carries the entire encoded
    /// issue body, so it is neither printable nor retypable (#307).
    /// </summary>
    private void OpenIssueDraft(Genie.Core.Diagnostics.XmlGapReport.Draft draft, string label)
    {
        try
        {
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(draft.Url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            var reason = Genie.Core.Diagnostics.BrowserLaunch.SafeReason(ex);
            var saved  = _core is null
                ? null
                : Genie.Core.Diagnostics.XmlGapReport.SaveDraft(draft, _core.Config.LogDir);

            GameText.AddSystemLine($"[help] could not open {label} — {reason}.");
            GameText.AddSystemLine(saved is null
                ? "[help] open https://github.com/GenieClient/Genie5/issues/new and describe what you saw."
                : $"[help] the draft is saved at {saved} — open https://github.com/GenieClient/Genie5/issues/new and paste it.");
        }
    }

    /// <summary>Environment/context for an XML-gap issue draft. Version comes
    /// from the assembly InformationalVersion (single source of truth); the git
    /// hash after '+' becomes the parser-commit line when present.</summary>
    private static Genie.Core.Diagnostics.XmlGapReport.ReportContext BuildXmlGapContext(string trigger)
    {
        var asm  = System.Reflection.Assembly.GetEntryAssembly();
        var info = (asm is null ? null : System.Reflection.CustomAttributeExtensions
                       .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(asm)?.InformationalVersion)
                   ?? "5.0.0";
        var plus    = info.IndexOf('+');
        var version = plus >= 0 ? info[..plus] : info;
        var commit  = plus >= 0 ? info[(plus + 1)..] : "local";
        return new Genie.Core.Diagnostics.XmlGapReport.ReportContext(
            AppVersion: version,
            Os:         System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            Commit:     commit,
            Trigger:    trigger);
    }

    private void OpenMapsFolder()
    {
        var dir = Mapper.MapsDirectory;
        if (string.IsNullOrWhiteSpace(dir))
        {
            ErrorLog.Log("OpenMapsFolder", new InvalidOperationException(
                "Maps directory is not configured."));
            return;
        }

        // First-run users typically haven't pulled the Maps repo yet, so
        // OpenFolder creates the configured directory when missing.
        OpenFolder(dir, "OpenMapsFolder");
    }

    /// <summary>
    /// Opens the recordings folder in the OS file browser. Mirrors
    /// <see cref="OpenMapsFolder"/>. Creates the directory if it doesn't
    /// exist yet (user may have installed but never recorded).
    /// </summary>
    private void OpenRecordingsFolder() => OpenFolder(_logsDir, "OpenRecordingsFolder");

    /// <summary>
    /// File ▸ Open Log In Editor (Genie 4 parity). Opens the Auto Log text file
    /// in the configured external editor via the shared
    /// <see cref="LaunchExternalEditor"/> ladder (Display Settings → #config
    /// editor → OS default). Prefers the live session's open log
    /// (<see cref="SessionTextLogger.CurrentFile"/>); when nothing is being
    /// logged right now it falls back to the most recently written
    /// <c>*.log</c> in the Logs folder, so it's still useful after a session
    /// ends. With no logs on disk it reports how to start logging and opens the
    /// Logs folder instead of failing silently.
    /// </summary>
    private void OpenLogInEditor()
    {
        try
        {
            var target = AutoLogger.CurrentFile;
            if (string.IsNullOrEmpty(target) || !File.Exists(target))
                target = MostRecentLogFile();

            if (string.IsNullOrEmpty(target))
            {
                GameText.AddSystemLine(
                    "[log] No log files yet. Turn on File ▸ Auto Log (or #config autolog true) to start writing one. Opening the Logs folder…");
                OpenRecordingsFolder();
                return;
            }

            var opened = LaunchExternalEditor(target);
            GameText.AddSystemLine($"[log] Opened {Path.GetFileName(target)} in {opened}.");
        }
        catch (Exception ex)
        {
            ErrorLog.Log("OpenLogInEditor", ex);
            GameText.AddSystemLine($"[log] Could not open the log in an editor: {ex.Message}");
        }
    }

    /// <summary>Newest <c>*.log</c> in the Logs folder by last-write time, or
    /// null when the folder is missing or empty. Used as the Open-Log fallback
    /// when no session is actively logging.</summary>
    private string? MostRecentLogFile()
    {
        try
        {
            if (!Directory.Exists(_logsDir)) return null;
            return new DirectoryInfo(_logsDir)
                .EnumerateFiles("*.log")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault()?.FullName;
        }
        catch (Exception ex)
        {
            ErrorLog.Log("MostRecentLogFile", ex);
            return null;
        }
    }


    private async Task SetMapsDirectoryAsync()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return;
        if (desktop.MainWindow?.StorageProvider is not { } sp) return;

        IStorageFolder? startLocation = null;
        if (Directory.Exists(Mapper.MapsDirectory))
        {
            try   { startLocation = await sp.TryGetFolderFromPathAsync(Mapper.MapsDirectory); }
            catch { /* picker just falls back to its default location */ }
        }

        var picked = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title              = "Choose Maps directory",
            AllowMultiple      = false,
            SuggestedStartLocation = startLocation,
        });

        var folder = picked?.FirstOrDefault();
        if (folder is null) return;

        var path = folder.Path.LocalPath;
        if (string.IsNullOrWhiteSpace(path)) return;

        Paths.MapsDirectory = path;
        try   { Paths.Save(_pathsPath); }
        catch (Exception ex) { ErrorLog.Log("SaveMapsDirectory", ex); }

        // Re-point the Mapper VM and re-scan. RefreshAvailableZones runs on the
        // current (UI) thread and is cheap; RebuildServerIdIndexAsync kicks
        // off a background scan. Both fire off the MapsDirectory change so
        // the auto-zone-detect index stays in sync with the new location.
        Mapper.MapsDirectory = path;
        Mapper.OnMapsDirectoryChanged();
    }

    // ── Analyst Capture ─────────────────────────────────────────────────────

    /// <summary>Rebuild <see cref="CaptureRecipes"/> from the built-in recipe dir
    /// plus the optional user recipe dir. Each entry carries the shared
    /// <see cref="RunRecipeCommand"/> so the menu container style binds it.</summary>
    private void RefreshRecipes()
    {
        CaptureRecipes.Clear();
        void AddFrom(string? dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            foreach (var r in CaptureRecipe.LoadAll(dir))
                CaptureRecipes.Add(new RecipeMenuItem(r.Name, r, RunRecipeCommand));
        }
        AddFrom(_builtinRecipesDir);
        AddFrom(Paths.CaptureRecipeDirectory);
    }

    /// <summary>Toggle the Analyst Capture feature. First enable shows a one-time
    /// explainer (policy: redaction on, local-only, user-executed). Disabling
    /// stops any active capture.</summary>
    private async Task ToggleAnalystCaptureAsync()
    {
        if (AnalystCaptureEnabled)
        {
            AnalystCaptureEnabled = false;
            if (IsCapturing) StopCapture("analyst capture disabled");
            return;
        }

        if (!_captureExplained &&
            Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d &&
            d.MainWindow is { } owner)
        {
            var dlg = new Genie.App.Views.ConfirmDialog(
                "Enable Analyst Capture",
                "Analyst Capture records a REDACTED copy of this session to a folder you choose, so it " +
                "can be handed to an analyst (or an AI assistant) for parser / analysis work.\n\n" +
                "• Other players' speech (talk / whispers / thoughts / familiar / OOC / group / logons) is " +
                "stripped by default.\n" +
                "• Files are written locally only — nothing is sent anywhere automatically.\n" +
                "• Recipes never auto-run — you start each capture yourself.\n\n" +
                "Enable it now?");
            if (!await dlg.ShowDialog<bool>(owner)) { AnalystCaptureEnabled = false; return; }
            _captureExplained = true;
        }

        AnalystCaptureEnabled = true;
        GameText.AddSystemLine("[analyst] capture enabled — run a recipe or Start Manual Capture from the Analyst menu.");
    }

    /// <summary>Run a capture recipe: confirm → ensure folder → start capture →
    /// run the recipe's `.cmd` through the script engine.</summary>
    private async Task RunRecipeAsync(CaptureRecipe recipe)
    {
        if (!EnsureCaptureReady()) return;

        var dir = await EnsureCaptureFolderAsync();
        if (dir is null) return;

        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime d
            || d.MainWindow is not { } owner) return;

        var sends   = recipe.Sends.Count > 0 ? "  • " + string.Join("\n  • ", recipe.Sends) : "  (none)";
        var streams = string.Join(", ", recipe.BuildRedactor().RedactedStreams);
        var msg =
            (string.IsNullOrWhiteSpace(recipe.Description)  ? "" : recipe.Description + "\n\n") +
            (string.IsNullOrWhiteSpace(recipe.Precondition) ? "" : $"Before you run:\n{recipe.Precondition}\n\n") +
            $"Sends to the game:\n{sends}\n\n" +
            $"Writes a redacted capture (dropping: {streams})\nto: {dir}\n\n" +
            (recipe.EstimatedSeconds > 0 ? $"Takes about {recipe.EstimatedSeconds}s. " : "") +
            "Run now?";

        var dlg = new Genie.App.Views.ConfirmDialog($"Run capture: {recipe.Name}", msg);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        if (recipe.CmdPath is not { } cmdPath || !File.Exists(cmdPath))
        {
            GameText.AddSystemLine($"[analyst] recipe script not found: {recipe.Cmd}");
            return;
        }

        StartCapture(dir, recipe, Path.GetFileNameWithoutExtension(cmdPath));
        if (!_core!.Scripts.TryStartFile(cmdPath))
            StopCapture("recipe failed to start");
    }

    /// <summary>Start a manual (recipe-less) capture; the user drives the game and
    /// stops it via Analyst → Stop Capture.</summary>
    private async Task StartManualCaptureAsync()
    {
        if (!EnsureCaptureReady()) return;
        var dir = await EnsureCaptureFolderAsync();
        if (dir is null) return;
        StartCapture(dir, recipe: null, activeScript: null);
        GameText.AddSystemLine("[analyst] manual capture started — stop it via Analyst → Stop Capture.");
    }

    /// <summary>Guard shared by the capture entry points: feature on + connected.</summary>
    private bool EnsureCaptureReady()
    {
        if (!AnalystCaptureEnabled)
        {
            GameText.AddSystemLine("[analyst] enable Analyst Capture first (Analyst menu).");
            return false;
        }
        if (_core is null || !IsConnected)
        {
            GameText.AddSystemLine("[analyst] connect first — capture needs a live session.");
            return false;
        }
        return true;
    }

    /// <summary>(Re)create the capture for <paramref name="dir"/> and start it on
    /// the current core's streams. Recreated per start since the dir is user-chosen.</summary>
    private void StartCapture(string dir, CaptureRecipe? recipe, string? activeScript)
    {
        var name = !string.IsNullOrWhiteSpace(_core!.State.CharacterName)
            ? _core.State.CharacterName
            : ConnectedProfile?.CharacterName ?? "unknown";

        var meta = new Dictionary<string, string?>
        {
            ["guild"]          = string.IsNullOrWhiteSpace(CharacterGuild) ? null : CharacterGuild,
            ["connectionMode"] = LastConnectionConfig?.Mode.ToString(),
        };

        _analystCapture?.Dispose();
        _analystCapture = new AnalystCapture(dir,
            m => Avalonia.Threading.Dispatcher.UIThread.Post(() => GameText.AddSystemLine(m)));
        _analystCapture.Start(_core.RawXmlStream, _core.GameEvents, name, DateTime.UtcNow, recipe,
            extraMeta: meta, sentCommands: _core.SentCommands);

        _activeCaptureScript = activeScript;
        IsCapturing = true;
    }

    /// <summary>Stop the active capture (if any), writing its meta sidecar.</summary>
    private void StopCapture(string reason)
    {
        if (!IsCapturing && _analystCapture is null) return;
        _analystCapture?.Stop();
        _activeCaptureScript = null;
        IsCapturing = false;
        GameText.AddSystemLine($"[analyst] capture stopped ({reason}).");
    }

    /// <summary>Resolve the capture output dir, prompting for one if unset
    /// ("user-picked"). Returns null if the user cancels.</summary>
    private async Task<string?> EnsureCaptureFolderAsync()
    {
        var dir = Paths.CaptureOutputDirectory;
        if (!string.IsNullOrWhiteSpace(dir))
        {
            try { Directory.CreateDirectory(dir); return dir; }
            catch (Exception ex) { ErrorLog.Log("EnsureCaptureFolder", ex); }
        }
        return await SetCaptureFolderAsync();
    }

    /// <summary>
    /// File picker for Alteration Buddy's <c>alterations.csv</c> — open when
    /// <paramref name="forSave"/> is false, save-as when true. Returns null on
    /// cancel or when there is no desktop lifetime (Console / headless).
    /// The old file was tab-separated despite the .csv name, so the filter
    /// offers .csv but does not insist on it.
    /// </summary>
    private async Task<string?> PickAlterationCsvAsync(bool forSave)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return null;
        if (desktop.MainWindow?.StorageProvider is not { } sp) return null;

        var types = new[]
        {
            new FilePickerFileType("Alteration Buddy file") { Patterns = new[] { "*.csv" } },
            new FilePickerFileType("All files")             { Patterns = new[] { "*" } },
        };

        if (forSave)
        {
            var target = await sp.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title                  = "Export designs for Genie 4",
                SuggestedFileName      = "alterations.csv",
                DefaultExtension       = "csv",
                FileTypeChoices        = types,
            });
            return target?.Path.LocalPath;
        }

        var picked = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title         = "Import alterations.csv from Genie 4",
            AllowMultiple = false,
            FileTypeFilter = types,
        });
        return picked?.FirstOrDefault()?.Path.LocalPath;
    }

    /// <summary>Folder picker for the capture output dir. Persists + returns the
    /// chosen path (null on cancel).</summary>
    private async Task<string?> SetCaptureFolderAsync()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return null;
        if (desktop.MainWindow?.StorageProvider is not { } sp) return null;

        IStorageFolder? start = null;
        var current = Paths.CaptureOutputDirectory;
        if (!string.IsNullOrWhiteSpace(current) && Directory.Exists(current))
        {
            try   { start = await sp.TryGetFolderFromPathAsync(current); }
            catch { /* picker falls back to its default location */ }
        }

        var picked = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title                  = "Choose a folder for analyst captures",
            AllowMultiple          = false,
            SuggestedStartLocation = start,
        });
        var folder = picked?.FirstOrDefault();
        if (folder is null) return null;

        var path = folder.Path.LocalPath;
        if (string.IsNullOrWhiteSpace(path)) return null;

        Paths.CaptureOutputDirectory = path;
        try   { Paths.Save(_pathsPath); }
        catch (Exception ex) { ErrorLog.Log("SaveCaptureFolder", ex); }
        GameText.AddSystemLine($"[analyst] capture folder: {path}");
        return path;
    }

    /// <summary>Folder picker for an extra user-recipe dir; reloads the recipe list.</summary>
    private async Task SetRecipeFolderAsync()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return;
        if (desktop.MainWindow?.StorageProvider is not { } sp) return;

        IStorageFolder? start = null;
        var current = Paths.CaptureRecipeDirectory;
        if (!string.IsNullOrWhiteSpace(current) && Directory.Exists(current))
        {
            try   { start = await sp.TryGetFolderFromPathAsync(current); }
            catch { /* picker falls back to its default location */ }
        }

        var picked = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title                  = "Choose a folder of capture recipes",
            AllowMultiple          = false,
            SuggestedStartLocation = start,
        });
        var folder = picked?.FirstOrDefault();
        if (folder is null) return;

        var path = folder.Path.LocalPath;
        if (string.IsNullOrWhiteSpace(path)) return;

        Paths.CaptureRecipeDirectory = path;
        try   { Paths.Save(_pathsPath); }
        catch (Exception ex) { ErrorLog.Log("SaveRecipeFolder", ex); }
        RefreshRecipes();
        GameText.AddSystemLine($"[analyst] recipe folder: {path} ({CaptureRecipes.Count} recipe(s) total).");
    }

    /// <summary>Open the capture output dir in the OS file browser (creates it if
    /// needed). Mirrors <see cref="OpenRecordingsFolder"/>.</summary>
    private void OpenCaptureFolder()
    {
        var dir = Paths.CaptureOutputDirectory;
        if (string.IsNullOrWhiteSpace(dir))
        {
            GameText.AddSystemLine("[analyst] no capture folder set — use Analyst → Set Capture Folder first.");
            return;
        }
        OpenFolder(dir, "OpenCaptureFolder");
    }

    /// <summary>
    /// Re-sync every <c>XxxVisible</c> bool to the dock factory's actual state.
    /// Called from the Window menu's SubmenuOpened handler so the check marks
    /// always reflect truth at the moment the user looks at them — robust
    /// against any close/move path that doesn't raise an event we caught.
    /// </summary>
    public void RefreshVisibilityBools()
    {
        if (DockFactory is not GenieDockFactory factory) return;

        RefreshPluginWindowList();   // Window menu just opened — refresh dynamic list too

        SetVisibilityBool("game-text", factory.IsToolVisible("game-text"));
        SetVisibilityBool("vitals",    factory.IsToolVisible("vitals"));
        SetVisibilityBool("room",      factory.IsToolVisible("room"));
        SetVisibilityBool("backpack",  factory.IsToolVisible("backpack"));
        SetVisibilityBool("mapper",    factory.IsToolVisible("mapper"));
        SetVisibilityBool("experience", factory.IsToolVisible("experience"));
        SetVisibilityBool("analytics",  factory.IsToolVisible("analytics"));
        SetVisibilityBool("active-spells", factory.IsToolVisible("active-spells"));
        SetVisibilityBool("time-tracker", factory.IsToolVisible("time-tracker"));
        SetVisibilityBool("inventory-view", factory.IsToolVisible("inventory-view"));
        SetVisibilityBool("logons",    factory.IsToolVisible("logons"));
        SetVisibilityBool("talk",      factory.IsToolVisible("talk"));
        SetVisibilityBool("whispers",  factory.IsToolVisible("whispers"));
        SetVisibilityBool("thoughts",  factory.IsToolVisible("thoughts"));
        SetVisibilityBool("combat",    factory.IsToolVisible("combat"));
        SetVisibilityBool("familiar",  factory.IsToolVisible("familiar"));
        SetVisibilityBool("death",     factory.IsToolVisible("death"));
        SetVisibilityBool("assess",    factory.IsToolVisible("assess"));
        SetVisibilityBool("atmospherics", factory.IsToolVisible("atmospherics"));
        SetVisibilityBool("ooc",       factory.IsToolVisible("ooc"));
        SetVisibilityBool("conversation", factory.IsToolVisible("conversation"));
        SetVisibilityBool("group",     factory.IsToolVisible("group"));
        SetVisibilityBool("log",       factory.IsToolVisible("log"));
        SetVisibilityBool("itemlog",   factory.IsToolVisible("itemlog"));
        SetVisibilityBool("scripts",   factory.IsToolVisible("scripts"));
        SetVisibilityBool("scene",     factory.IsToolVisible("scene"));
        SetVisibilityBool("mobs",      factory.IsToolVisible("mobs"));
        SetVisibilityBool("players",   factory.IsToolVisible("players"));
        SetVisibilityBool("objects",   factory.IsToolVisible("objects"));
        SetVisibilityBool("raw-xml",   factory.IsToolVisible("raw-xml"));
        SetVisibilityBool("injuries",  factory.IsToolVisible("injuries"));
        SetVisibilityBool("healing",   factory.IsToolVisible("healing"));
    }

    // ── Plugin-created windows ───────────────────────────────────────────────
    //
    // Plugins surface their own dock panels purely through the named-window seam
    // — IPluginHost.SetWindow(name, content) (replace) and EchoToWindow(name,
    // text) (append). The App owns no per-plugin UI; the dock factory spins up a
    // generic PluginWindowTool the first time a plugin writes to a new name, and
    // the panel then behaves like any built-in tool (dockable, floatable,
    // closable, layout-persisted). "Experience" stays special-cased to its own
    // bespoke panel; everything else is dynamic.

    /// <summary>Window names that must NOT be turned into generic plugin panels:
    /// the Experience panel (its own VM) plus the built-in dock tools / streams,
    /// so a stray <c>#echo &gt;combat</c> or a plugin reusing a built-in name
    /// doesn't spawn a confusing duplicate.</summary>
    private static readonly HashSet<string> ReservedWindowNames =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "experience", "analytics", "active spells", "time tracker", "inventory view", "main", "game", "game-text", "room", "vitals",
            "backpack", "mapper", "scripts", "scene",
            "logons", "talk", "whispers", "thoughts", "combat",
            "familiar", "death", "assess", "atmospherics", "ooc",
            "conversation", "group",
            "mobs", "players", "objects", "injuries", "raw-xml",
            "log", "itemlog",
        };

    /// <summary>Dock-tool id for a reserved built-in window name, so
    /// <c>#window show Assess</c> operates on the real Assess stream panel
    /// instead of no-opping. Returns null for main/game — a script may not
    /// hide the game window.</summary>
    private static string? BuiltInWindowToolId(string name)
        => name.Trim().ToLowerInvariant() switch
        {
            "experience"     => "experience",
            "analytics"      => "analytics",
            "active spells" or "active-spells"   => "active-spells",
            "time tracker"  or "time-tracker"    => "time-tracker",
            "inventory view" or "inventory-view" => "inventory-view",
            "room"           => "room",
            "vitals"         => "vitals",
            "backpack"       => "backpack",
            "mapper"         => "mapper",
            "scripts"        => "scripts",
            "scene"          => "scene",
            "logons"         => "logons",
            "talk"           => "talk",
            "whispers"       => "whispers",
            "thoughts"       => "thoughts",
            "combat"         => "combat",
            "familiar"       => "familiar",
            "death"          => "death",
            "assess"         => "assess",
            "atmospherics"   => "atmospherics",
            "ooc"            => "ooc",
            "conversation"   => "conversation",
            "group"          => "group",
            "mobs"           => "mobs",
            "players"        => "players",
            "objects"        => "objects",
            "injuries"       => "injuries",
            "raw-xml"        => "raw-xml",
            "log"            => "log",
            "itemlog"        => "itemlog",
            _                => null,
        };

    private static bool IsReservedWindow(string? name)
        => string.IsNullOrWhiteSpace(name) || ReservedWindowNames.Contains(name.Trim());

    /// <summary>Add and Remove for Configuration ▸ Layout ▸ Windows (public #500).</summary>
    internal UserWindowEditor UserWindows => new(
        Add: name =>
        {
            name = name.Trim();
            if (name.Length == 0) return (null, "Give the window a name.");
            if (IsReservedWindow(name))
                return (null, $"'{name}' is one of Genie's own windows. Pick another name.");
            if (DockFactory is not GenieDockFactory f) return (null, "The windows aren't ready yet.");
            if (f.TryGetPluginWindow(name) is not null)
                return (null, $"There is already a window called '{name}'.");
            f.GetOrCreatePluginWindow(name, show: true);
            return (WindowSettings.Get(GenieDockFactory.PluginWindowId(name)), null);
        },
        CanRemove: id => DockFactory is GenieDockFactory f && f.IsUserWindow(id),
        Remove:    id => DockFactory is GenieDockFactory f && f.RemoveUserWindow(id));

    /// <summary>
    /// Deliver a <c>#shunt</c>-matched main-window line (public #248) to its
    /// target, through the same names <c>#echo &gt;Window</c> resolves: a stream
    /// window's buffer, or a named window created on first use. Where the line
    /// goes when the target is closed is decided by <see cref="ShuntRouter"/>
    /// (a closed stream follows its IfClosed chain; anything else, and a Drop,
    /// stays in Main). Returns false when the line was NOT delivered elsewhere,
    /// which keeps a moved line in the main window. Runs on the UI thread (the
    /// GameText subscription observes on it), so it touches the dock directly.
    /// </summary>
    private bool DeliverShunt(string window, ShuntedLine line)
    {
        var f = DockFactory as GenieDockFactory;
        var decision = ShuntRouter.Resolve(
            window,
            isStream:   id => StreamTabs.TryGetBuffer(id) is not null,
            isReserved: IsReservedWindow,
            // No dock yet (startup) → streams count as open (their buffers exist
            // and fill regardless); a named window can't be created without one.
            isOpen:     name => StreamTabs.TryGetBuffer(name) is not null
                ? f is null || f.IsToolVisible(name)
                : f is not null && (f.TryGetPluginWindow(name) is null ||
                                    f.IsToolVisible(GenieDockFactory.PluginWindowId(name))),
            store:      WindowSettings);

        switch (decision.Kind)
        {
            case ShuntSinkKind.Stream when StreamTabs.TryGetBuffer(decision.Target!) is { } buf:
                buf.Add(line.Text, line.Bolds, line.Links, line.Presets);
                return true;
            case ShuntSinkKind.Window when f is not null:
                // show:false — like a directed #echo, a shunted line creates
                // (and on first sight shows) the window, but never re-opens one
                // the user closed; the router already sent those to Main.
                f.GetOrCreatePluginWindow(decision.Target!, show: false).AppendLine(line.Text);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Wire the host's plugin-window seam to the dock factory. Both
    /// callbacks marshal to the UI thread — they fire from parser/plugin threads
    /// <summary>
    /// Drive the server-driven dialog windows from the state engine (#156
    /// Phase 1). Every change is resolved against the per-profile mapping: a
    /// dialog nobody has decided about prompts once and renders nothing
    /// meanwhile, while the engine keeps merging its content so whatever the
    /// user picks opens up to date.
    /// </summary>
    private void AttachServerDialogs(GenieCore core)
    {
        core.ServerDialogs.Changes.Subscribe(change =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => OnServerDialogChanged(core, change)));

        // A decision changed under an existing window — the settings grid,
        // #dialogs forget, or the first-seen chooser itself — so apply it now
        // rather than on the server's next delta.
        core.DialogMappings.Changed += id =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => ReapplyServerDialog(core, id));
        core.DialogMappings.Reloaded += () =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => ReconcileServerDialogWindows(core));
        core.Config.ConfigChanged += field =>
        {
            if (field == Genie.Core.Config.ConfigFieldUpdated.ServerDialogs)
                Avalonia.Threading.Dispatcher.UIThread.Post(() => ReconcileServerDialogWindows(core));
        };
    }

    /// <summary>
    /// Bring one dialog's window in line with its current mapping: hidden when
    /// it should not render (ignored, forgotten and awaiting a new answer, or
    /// the <c>serverdialogs</c> master toggle off), otherwise re-rendered from
    /// the engine's state. A forgotten dialog is NOT prompted for here — the
    /// chooser comes up on DR's next delta, not while the user is mid-edit in
    /// Configuration.
    /// </summary>
    private void ReapplyServerDialog(GenieCore core, string dialogId)
    {
        if (DockFactory is not GenieDockFactory factory) return;
        var state = core.ServerDialogs.Get(dialogId);
        var how   = core.DialogMappings.Resolve(dialogId, state?.Location);

        // A different answer about WHERE it goes: forget where the old answer
        // put it, so the window actually moves. An auto-open-only edit keeps
        // the user's placement.
        // A window that was on screen comes straight back in its new place,
        // whatever its auto-open setting says.
        var reshow = false;
        var key = PlacementKey(how);
        if (_serverDialogPlacementKeys.TryGetValue(dialogId, out var was) && was != key)
        {
            reshow = factory.IsToolVisible(GenieDockFactory.ServerDialogId(dialogId));
            factory.ResetServerDialogPlacement(dialogId);
        }
        _serverDialogPlacementKeys[dialogId] = key;

        if (!core.Config.ServerDialogs || !how.ShouldRender)
        {
            factory.HideServerDialog(dialogId);
            return;
        }
        if (state is not null)
            OnServerDialogChanged(core,
                new ServerDialogChange(dialogId, ServerDialogChangeKind.Data, state));
        if (reshow) factory.ExposeServerDialog(dialogId);
    }

    /// <summary>
    /// Re-check every dialog window at once — after the mapping table reloads
    /// at connect (windows restored from a saved layout may belong to dialogs
    /// this profile ignores) and when <c>serverdialogs</c> flips. Turning it
    /// back on re-renders everything the engine buffered meanwhile.
    /// </summary>
    private void ReconcileServerDialogWindows(GenieCore core)
    {
        if (DockFactory is not GenieDockFactory factory) return;

        foreach (var (dockId, _, _) in factory.ServerDialogWindows())
        {
            var dialogId = dockId.Substring(GenieDockFactory.ServerDialogPrefix.Length);
            // A window restored from a saved layout has no engine state until
            // DR sends the dialog; only hide it here, never re-render.
            var how = core.DialogMappings.Resolve(dialogId, core.ServerDialogs.Get(dialogId)?.Location);
            if (!core.Config.ServerDialogs || !how.ShouldRender)
                factory.HideServerDialog(dialogId);
        }

        if (!core.Config.ServerDialogs) return;
        foreach (var state in core.ServerDialogs.Snapshot())
            OnServerDialogChanged(core,
                new ServerDialogChange(state.Id, ServerDialogChangeKind.Data, state));
    }

    private readonly HashSet<string> _hookedServerDialogs = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The mode (and target window) each dialog was last rendered
    /// under, to tell a placement change from an auto-open-only edit.</summary>
    private readonly Dictionary<string, string> _serverDialogPlacementKeys = new(StringComparer.OrdinalIgnoreCase);

    private static string PlacementKey(ServerDialogDisposition how) =>
        how.Mode == ServerDialogMode.ExistingWindow
            ? $"{how.Mode}|{how.Target?.Trim().ToLowerInvariant()}"
            : how.Mode.ToString();

    private async void OnServerDialogChanged(GenieCore core, ServerDialogChange change)
    {
        try
        {
            if (change.Kind == ServerDialogChangeKind.Reset)
            {
                _hookedServerDialogs.Clear();
                Healing.ClearDialogs();
                return;
            }
            if (change.State is null || DockFactory is not GenieDockFactory factory) return;

            // Master toggle off: no windows, no choosers. The engine keeps
            // merging, so turning it back on opens every dialog up to date.
            if (!core.Config.ServerDialogs) return;

            var state = change.State;
            var how   = core.DialogMappings.Resolve(state.Id, state.Location);

            if (how.NeedsPrompt)
            {
                await PromptForServerDialog(core, state);
                return;
            }
            if (!how.ShouldRender) return;

            // Lifecycle only moves an existing window; it never creates one.
            if (change.Kind == ServerDialogChangeKind.Closed)
            {
                factory.HideServerDialog(state.Id);
                return;
            }

            var vm = ServerDialogWindowFor(factory, state, how);
            _serverDialogPlacementKeys[state.Id] = PlacementKey(how);

            vm.SeparatorChar = core.Config.SeparatorChar;
            HookServerDialog(core, factory, vm);
            vm.Apply(state);

            if (change.Kind == ServerDialogChangeKind.Exposed && !how.CreateHidden)
                factory.ExposeServerDialog(state.Id);
        }
        catch (Exception ex)
        {
            // A dialog we cannot render must never take the session down.
            GameText.AddSystemLine(
                $"[dialogs] could not render '{change.DialogId}': {ex.Message}");
        }
    }

    /// <summary>
    /// Get (creating on first sight) a dialog's window under its resolved
    /// disposition, showing it only when that says to. AutoOpen off means
    /// populate silently and let the Window menu open it; DR having closed the
    /// dialog likewise shouldn't re-surface it. "Where DR suggests" reads the
    /// server's placement hints, "Existing window" goes beside the chosen
    /// window; "Its own window" keeps the right-column default. A quiet default
    /// (another character's injuries, public #263) is created hidden, not even
    /// shown the first time: the Healing window carries what it holds.
    /// </summary>
    internal static ServerDialogViewModel ServerDialogWindowFor(
        GenieDockFactory factory, ServerDialogState state, ServerDialogDisposition how)
    {
        var show      = how.AutoOpen && state.IsOpen;
        var placement = how.Mode switch
        {
            ServerDialogMode.WhereDrProposes =>
                ServerDialogPlacement.From(state.Location, state.Width, state.Height),
            ServerDialogMode.ExistingWindow  => ServerDialogPlacement.With(how.Target),
            _                                => ServerDialogPlacement.Default,
        };
        return factory.GetOrCreateServerDialog(state.Id, state.Title, show, placement,
                                               revealOnCreate: !how.CreateHidden);
    }

    /// <summary>Wire one dialog VM's outputs once: a resolved command goes
    /// through the normal user-command path (identical trust model to a
    /// <c>&lt;d cmd&gt;</c> link), a url: through the existing WebLinkSafety
    /// prompt.</summary>
    private void HookServerDialog(GenieCore core, GenieDockFactory factory, ServerDialogViewModel vm)
    {
        if (!_hookedServerDialogs.Add(vm.DialogId)) return;

        // Another character's injuries: merge the empath's own touch/perceive
        // readings, since DR's dialog filters by the viewer's display mode.
        if (vm.Bespoke is OtherInjuriesViewModel other)
        {
            other.AttachReadings(
                patient => core.State.PatientHealth.TryGetValue(patient, out var h) ? h : null,
                core.GameEvents.OfType<Genie.Core.Events.PatientHealthEvent>()
                    .Select(e => e.Health)
                    .ObserveOn(RxApp.MainThreadScheduler));
            // ...and hand it to the Healing window, which shows its bar and
            // buttons and right-click transfers for the same patient (public #263).
            Healing.AttachDialog(other);
        }

        vm.ActionRequested += action =>
        {
            switch (action.Kind)
            {
                case ServerDialogActionKind.GameCommand:
                    core.Commands.ProcessInput(action.Value);
                    break;
                case ServerDialogActionKind.WebLink:
                    Highlighting.DefaultHighlights.OnUrlClicked?.Invoke(action.Value);
                    break;
            }
        };

        vm.CloseRequested += () => factory.HideServerDialog(vm.DialogId);
    }

    /// <summary>
    /// Ask, once, where a newly described dialog should live. Claiming the
    /// prompt first is what keeps a burst of dialogData from stacking identical
    /// choosers; the window is modal to the main window but the game loop runs
    /// on regardless, and the engine keeps buffering this dialog's content.
    /// </summary>
    private async Task PromptForServerDialog(GenieCore core, ServerDialogState state)
    {
        if (!core.DialogMappings.TryClaimPrompt(state.Id)) return;

        var owner = (Avalonia.Application.Current?.ApplicationLifetime
                        as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is null) return;

        var prompt = new Views.ServerDialogPromptDialog(state);
        var mode   = await prompt.ShowDialog<ServerDialogMode?>(owner);

        if (mode is null or ServerDialogMode.AskLater)
        {
            core.DialogMappings.DeferForSession(state.Id);
            return;
        }

        core.DialogMappings.Set(new ServerDialogMapping
        {
            Id       = state.Id,
            Mode     = mode.Value,
            AutoOpen = prompt.AutoOpen,
            Title    = state.Title,
        });
        core.SaveDialogMappings();
        // Set raised DialogMappings.Changed, and ReapplyServerDialog renders
        // whatever accumulated while we were asking.
    }

    /// and mutate the dock tree.</summary>
    private void AttachPluginWindows(GenieCore core)
    {
        // SetWindow(name, content) → replace the panel's contents (snapshot
        // style — how the Experience/Inventory plugins re-render).
        // #367: record which named windows are a plugin's, so the Window menu
        // can list them apart from script windows. Posted ahead of the write
        // that creates the panel (same UI-thread queue, same order).
        core.PluginWindowWritten += window =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (DockFactory is GenieDockFactory f && !string.IsNullOrWhiteSpace(window))
                    f.MarkPluginOwned(window);
            });

        core.SetPluginWindow += (window, content) =>
        {
            if (IsReservedWindow(window)) return;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (DockFactory is GenieDockFactory f)
                {
                    f.MarkPluginOwned(window);   // SetWindow is plugin/extension-only (#367)
                    f.GetOrCreatePluginWindow(window).SetContent(content);
                }
            });
        };

        // EchoToWindow(text, name, color) → append a line (log style). Also
        // covers script `#echo >name …`, which previously had no subscriber.
        // show:false — appended lines create the panel on first sight but must
        // not re-open it on every line if the user closed it.
        // A reserved name never spawns a duplicate plugin panel, but the text
        // must still land somewhere (Genie 4 never ate a directed echo):
        // stream names append to their buffers, everything else — main/game
        // plus the non-text panels (mapper, vitals, experience, …) — falls
        // back to the main game window, keeping the echo colour.
        core.EchoToWindow += (text, window, color) =>
        {
            var buf = window?.Trim().ToLowerInvariant() switch
            {
                "logons"       => StreamTabs.Logons,
                "talk"         => StreamTabs.Talk,
                "whispers"     => StreamTabs.Whispers,
                "thoughts"     => StreamTabs.Thoughts,
                "combat"       => StreamTabs.Combat,
                "familiar"     => StreamTabs.Familiar,
                "death"        => StreamTabs.Death,
                "assess"       => StreamTabs.Assess,
                "atmospherics" => StreamTabs.Atmospherics,
                "ooc"          => StreamTabs.Ooc,
                "conversation" => StreamTabs.Conversation,
                "group"        => StreamTabs.Group,
                "log"          => StreamTabs.Log,
                "itemlog"      => StreamTabs.ItemLog,
                _              => null,
            };
            if (buf is not null)
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (string.IsNullOrEmpty(color)) buf.Add(text);
                    else buf.AddColoredEcho(text, color);
                });
                return;
            }
            if (IsReservedWindow(window))
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (GameText.DisplaySettings?.ShowEchoText == false) return;
                    GameText.AddEcho(text, color, mono: false);
                });
                return;
            }
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (DockFactory is GenieDockFactory f)
                    f.GetOrCreatePluginWindow(window!, show: false).AppendLine(text, color);
            });
        };

        // #link [>window] {text} {command} → a clickable menu line. Clicking
        // runs {command} through the same OnLinkClicked → ProcessInput path the
        // game's own <d cmd> links use. A custom >window renders the link INTO
        // that window (next to its #echo text) so a mm_train-style menu is
        // self-contained; no/reserved/log target falls back to Main. (Stream
        // buffers — log/itemlog — can't render links, so those go to Main too.)
        core.EchoLinkLine += (text, command, window) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                var w = window?.Trim();
                if (!string.IsNullOrEmpty(w) &&
                    !w.Equals("main", StringComparison.OrdinalIgnoreCase) &&
                    !w.Equals("game", StringComparison.OrdinalIgnoreCase) &&
                    w.ToLowerInvariant() is not ("log" or "itemlog") &&
                    !IsReservedWindow(w) &&
                    DockFactory is GenieDockFactory f)
                {
                    f.GetOrCreatePluginWindow(w, show: false).AppendLink(text, command);
                    return;
                }
                GameText.AddLink(text, command);
            });

        // #img [>window] <file> (public #361). Genie 4's un-redirected #img went to
        // the Portrait window, replacing its picture, and fell back to Main when
        // Portrait was closed (FormMain.AddImage + FindIfClosed) — Portrait is
        // hidden by default, so a plain #img normally lands inline in Main.
        // >portrait / >scene name that panel explicitly, same fallback. A custom
        // >window gets an inline picture line (created hidden, like #echo);
        // main/game and the other reserved panels — stream windows included,
        // whose buffers can't draw pictures — fall back to Main, as #link does.
        core.EchoImageLine += request =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                var w = request.Window?.Trim();
                var portrait = string.IsNullOrEmpty(w) ||
                               w.Equals("portrait", StringComparison.OrdinalIgnoreCase) ||
                               w.Equals("scene", StringComparison.OrdinalIgnoreCase);
                var f = DockFactory as GenieDockFactory;
                if (portrait)
                {
                    if (f?.IsToolVisible("scene") == true) { Scene.ShowScriptImage(request.Path); return; }
                }
                else if (!w!.Equals("main", StringComparison.OrdinalIgnoreCase) &&
                         !w.Equals("game", StringComparison.OrdinalIgnoreCase) &&
                         !IsReservedWindow(w) && f is not null)
                {
                    f.GetOrCreatePluginWindow(w, show: false).AppendImage(request);
                    return;
                }
                GameText.AddImage(request);
            });

        // #clear [>window] → empty a window. No target clears Main; a custom
        // >window clears that plugin/menu window (mm_train redraws its menu with
        // "#clear >Menu" before rebuilding). Reserved built-in panels are left
        // alone; log/itemlog clear their line buffers.
        core.ClearWindow += window =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                var w = window?.Trim();
                if (string.IsNullOrEmpty(w) ||
                    w.Equals("main", StringComparison.OrdinalIgnoreCase) ||
                    w.Equals("game", StringComparison.OrdinalIgnoreCase))
                { GameText.Clear(); return; }

                switch (w.ToLowerInvariant())
                {
                    case "log":     StreamTabs.Log.Lines.Clear();     return;
                    case "itemlog": StreamTabs.ItemLog.Lines.Clear(); return;
                }
                if (IsReservedWindow(w)) return;
                if (DockFactory is GenieDockFactory f)
                    f.GetOrCreatePluginWindow(w, show: false).Clear();
            });

        // #window <add|open|show|close|hide|remove|clear> "name" → named-window
        // lifecycle for menu scripts (mm_train adds+opens a window, writes to it,
        // then removes it). add/open/show create + reveal the panel; close/hide/
        // remove hide it; clear empties it. A reserved built-in name operates on
        // the real panel via its dock-tool id — `#window show Assess` (uber.cmd)
        // must reveal the Assess stream window, not spawn an empty duplicate
        // plugin panel (and must still work to REopen one the user closed).
        // Only main/game stays untouchable (BuiltInWindowToolId → null).
        core.WindowCommandRequested += (sub, window) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                var w = window?.Trim();
                if (string.IsNullOrEmpty(w) || DockFactory is not GenieDockFactory f)
                    return;
                if (IsReservedWindow(w))
                {
                    if (BuiltInWindowToolId(w) is not string toolId) return;
                    switch (sub.Trim().ToLowerInvariant())
                    {
                        case "add":
                        case "open":
                        case "show":
                            f.SetToolVisibility(toolId, true);
                            break;
                        case "close":
                        case "hide":
                        case "remove":
                            f.SetToolVisibility(toolId, false);
                            break;
                        case "clear":
                            switch (toolId)
                            {
                                case "log":     StreamTabs.Log.Lines.Clear();     break;
                                case "itemlog": StreamTabs.ItemLog.Lines.Clear(); break;
                            }
                            break;
                    }
                    return;
                }
                switch (sub.Trim().ToLowerInvariant())
                {
                    case "add":
                    case "open":
                    case "show":
                        f.GetOrCreatePluginWindow(w, show: true);
                        break;
                    case "clear":
                        f.GetOrCreatePluginWindow(w, show: false).Clear();
                        break;
                    case "close":
                    case "hide":
                    case "remove":
                        f.SetToolVisibility(GenieDockFactory.PluginWindowId(w), false);
                        break;
                }
            });

        // #comment <window> <text> (#179): annotate a panel's title bar, e.g.
        // `#comment Room 69. 120` → "Room (69. 120)". Blank text clears it.
        core.WindowCommentRequested += (window, comment) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (DockFactory is GenieDockFactory f)
                    f.SetWindowComment(window?.Trim() ?? "", comment ?? "");
            });
    }

    /// <summary>Rebuild the Window → Plugin Windows submenu from the factory's
    /// live set of plugin panels. Called when the Window menu opens.</summary>
    private void RefreshPluginWindowList()
    {
        FillWindowToggleList(PluginWindowMenuItems, f => f.PluginWindows(pluginOwned: true));
        FillWindowToggleList(ScriptWindowMenuItems, f => f.PluginWindows(pluginOwned: false));
        // DR's container windows (#336) are server-described windows too.
        FillWindowToggleList(ServerDialogMenuItems, f => f.ServerDialogWindows().Concat(f.ContainerWindows()).ToList());
    }

    private void FillWindowToggleList(
        System.Collections.ObjectModel.ObservableCollection<PluginWindowMenuItem> items,
        Func<GenieDockFactory, IReadOnlyList<(string Id, string Title, bool Visible)>> source)
    {
        items.Clear();
        if (DockFactory is not GenieDockFactory factory) return;

        foreach (var (id, title, visible) in source(factory))
        {
            var wid = id;   // capture per-iteration for the toggle closure
            items.Add(new PluginWindowMenuItem(title, visible, () =>
            {
                if (DockFactory is GenieDockFactory f)
                    f.SetToolVisibility(wid, !f.IsToolVisible(wid));
            }));
        }
    }

    /// <summary>
    /// Resolve the per-profile config directory. When <paramref name="profile"/>
    /// is null we use the legacy global <c>Config/</c> directory — preserving
    /// behaviour for users who never picked a profile and for fresh installs.
    ///
    /// <para>The path comes from <see cref="Genie.Core.Config.GenieConfig.ProfileDirFor"/>
    /// so it is the SAME <c>Profiles/{Char}-{Acct}/</c> directory Core switches
    /// to at connect (<c>ApplyCharacterProfile</c>) and loads <c>*.cfg</c> rule
    /// files from — and the same one the wiki documents. An earlier scheme used
    /// <c>Config/Profiles/{profile-guid}/</c>, which Core never read: a Genie 4
    /// import saved "this character only" landed in the GUID dir and silently
    /// vanished on restart. Any existing GUID dir is migrated on first resolve.</para>
    ///
    /// <para>A profile with no character/account identity resolves to the shared
    /// <c>Config/</c> dir — again matching where Core actually loads from for
    /// such a session.</para>
    /// </summary>
    private int _presetRepaintQueued;

    private void OnPresetEngineChanged()
    {
        if (Interlocked.Exchange(ref _presetRepaintQueued, 1) == 1) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref _presetRepaintQueued, 0);
            UserHighlights.NotifyRulesChanged();
        });
    }

    /// <summary>Saved presets.json files still holding Genie 5's old stock vitals
    /// colours (White concentration, Aqua mana, …) get the current defaults, once
    /// (public #406 review): nothing read those presets before the bars did, so
    /// nobody chose them, and a saved White concentration would paint a white bar
    /// under a white caption.</summary>
    private void UpgradeVitalsPresets()
    {
        if (Display.VitalsPresetsUpgraded) return;
        var profileDirs = new List<string>();
        foreach (var profile in Profiles.Profiles)
        {
            try { profileDirs.Add(GetProfileConfigDir(profile)); } catch { /* unreadable profile: skip */ }
        }
        Settings.StockPresetUpgrade.Run(
            Settings.StockPresetUpgrade.ConfigDirs(_configDir, profileDirs),
            Settings.StockPresetUpgrade.OldVitals,
            Settings.StockPresetUpgrade.CurrentStock);
        Display.VitalsPresetsUpgraded = true;
        try { Display.Save(_displayPath); } catch { /* retried next launch */ }
    }

    /// <summary>A vitals preset's background was the bar's track; it now colours
    /// the bar's label and the track has its own preset (public #461). Saved
    /// backgrounds move to <c>&lt;bar&gt;.track</c>, once, so no bar changes.</summary>
    private void MoveVitalsTracks()
    {
        if (Display.VitalsTracksMoved) return;
        var profileDirs = new List<string>();
        foreach (var profile in Profiles.Profiles)
        {
            try { profileDirs.Add(GetProfileConfigDir(profile)); } catch { /* unreadable profile: skip */ }
        }
        Settings.StockPresetUpgrade.MoveVitalsTracks(
            Settings.StockPresetUpgrade.ConfigDirs(_configDir, profileDirs));
        Display.VitalsTracksMoved = true;
        try { Display.Save(_displayPath); } catch { /* retried next launch */ }
    }

    /// <summary>A saved roundtime preset still holding Genie 5's old stock Aqua
    /// on navy gets the current default (MediumBlue), once: under the countdown
    /// bar's white label it is unreadable (#418 review).</summary>
    private void UpgradeRoundtimePreset()
    {
        if (Display.RoundtimePresetUpgraded) return;
        var profileDirs = new List<string>();
        foreach (var profile in Profiles.Profiles)
        {
            try { profileDirs.Add(GetProfileConfigDir(profile)); } catch { /* unreadable profile: skip */ }
        }
        Settings.StockPresetUpgrade.Run(
            Settings.StockPresetUpgrade.ConfigDirs(_configDir, profileDirs),
            Settings.StockPresetUpgrade.OldRoundtime,
            Settings.StockPresetUpgrade.CurrentStock);
        Display.RoundtimePresetUpgraded = true;
        try { Display.Save(_displayPath); } catch { /* retried next launch */ }
    }

    public string GetProfileConfigDir(ConnectionProfile? profile)
    {
        if (profile is null) return _configDir;

        // Honor a per-profile data root: when the profile points at its own
        // folder, everything lives under it — matching Core, which repoints
        // its whole data root there (UseExplicitRoot). Empty = default root.
        var dataRoot = profile.DataDirectory is { Length: > 0 } dd
            ? Path.GetFullPath(dd)
            : Path.GetDirectoryName(_configDir)!;

        var dir = Genie.Core.Config.GenieConfig.ProfileDirFor(
            dataRoot, profile.CharacterName, profile.AccountName);
        Directory.CreateDirectory(dir);
        MigrateLegacyGuidProfileDir(dataRoot, profile, dir);
        return dir;
    }

    /// <summary>
    /// One-time migration from the pre-unification per-profile scheme
    /// (<c>Config/Profiles/{profile-guid}/</c>) to the per-character dir Core
    /// reads (<c>Profiles/{Char}-{Acct}/</c>). Moves each file/subfolder that
    /// doesn't already exist at the destination — never overwrites — then
    /// removes the GUID dir if that emptied it. Anything that can't move stays
    /// put; best-effort like the Config\Maps → Maps migration above.
    /// </summary>
    private static void MigrateLegacyGuidProfileDir(string dataRoot, ConnectionProfile profile, string newDir)
    {
        try
        {
            var legacy = Path.Combine(dataRoot, "Config", "Profiles", profile.Id.ToString("N"));
            if (!Directory.Exists(legacy)) return;
            if (string.Equals(Path.GetFullPath(legacy), Path.GetFullPath(newDir),
                              StringComparison.OrdinalIgnoreCase)) return;

            MoveContentsIfAbsent(legacy, newDir);

            // Clean up the GUID dir (and its Profiles parent) when emptied so
            // the stale scheme doesn't linger and confuse folder archaeology.
            if (!Directory.EnumerateFileSystemEntries(legacy).Any())
            {
                Directory.Delete(legacy);
                var parent = Path.GetDirectoryName(legacy)!;
                if (!Directory.EnumerateFileSystemEntries(parent).Any())
                    Directory.Delete(parent);
            }
        }
        catch { /* best-effort — a failed migration must not block startup/connect */ }
    }

    /// <summary>Recursively move everything under <paramref name="from"/> into
    /// <paramref name="to"/>, skipping entries that already exist at the
    /// destination (existing per-character data always wins over legacy).</summary>
    private static void MoveContentsIfAbsent(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from))
        {
            var dest = Path.Combine(to, Path.GetFileName(file));
            if (!File.Exists(dest))
                try { File.Move(file, dest); } catch { /* leave it in the legacy dir */ }
        }
        foreach (var sub in Directory.GetDirectories(from))
        {
            MoveContentsIfAbsent(sub, Path.Combine(to, Path.GetFileName(sub)));
            try
            {
                if (!Directory.EnumerateFileSystemEntries(sub).Any())
                    Directory.Delete(sub);
            }
            catch { /* best-effort */ }
        }
    }

    /// <summary>
    /// Persist the per-window settings (font / colour / timestamp / name-list /
    /// title) to <c>windows.json</c>, split by layer (public #315): each window's row
    /// goes back to the file it came from — the connected profile's, or the
    /// shared Config one — the same split the Configuration → Layout tab
    /// writes. Called when a window right-click menu toggles Time Stamp or
    /// Name List Only so the choice survives a restart. Best-effort: a write
    /// failure must not disrupt play.
    /// </summary>
    public void SaveWindowSettings()
    {
        try
        {
            new PersistenceService().SaveWindowSettingsSplit(
                WindowSettings, GetProfileConfigDir(ConnectedProfile), _configDir);
        }
        catch { /* best-effort — never block gameplay on a settings write */ }
    }

    /// <summary>
    /// Point the per-profile layout store at the connected profile's dir, or
    /// clear it (global-only) when there's no saved profile. Only real saved
    /// profiles get a scope — a bare-credential connection stays global so we
    /// don't strand presets under a throwaway dir.
    /// </summary>
    internal void SetProfileLayoutScope(ConnectionProfile? profile)   // internal for tests
    {
        _profileLayouts = profile is null
            ? null
            : new Settings.LayoutStore(Path.Combine(GetProfileConfigDir(profile), "Layouts"));
    }

    /// <summary>
    /// Saved-layout names offered by the Connect dialog's startup-Layout
    /// picker: the global store's layouts plus (when a profile is selected)
    /// that profile's own store, de-duplicated case-insensitively. The profile
    /// store is resolved fresh here — the dialog can browse profiles we're not
    /// connected to, so <see cref="_profileLayouts"/> (the CONNECTED scope)
    /// can't be used.
    /// </summary>
    public IReadOnlyList<string> ListLayoutNamesFor(ConnectionProfile? profile)
    {
        var names = new List<string>(_globalLayouts.List());
        if (profile is not null)
        {
            try
            {
                var store = new Settings.LayoutStore(
                    Path.Combine(GetProfileConfigDir(profile), "Layouts"));
                foreach (var n in store.List())
                    if (!names.Contains(n, StringComparer.OrdinalIgnoreCase))
                        names.Add(n);
            }
            catch { /* unreadable profile dir — offer globals only */ }
        }
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names;
    }

    /// <summary>
    /// Replay every saved rule file from the connected profile's config dir
    /// (or the global dir for an ad-hoc connection) into the live engines so
    /// anything configured offline via the Configuration dialog is active
    /// from the moment the connection comes up.
    /// </summary>
    private void LoadSavedConfiguration(GenieCore core, bool seedMacros = true)
    {
        var p          = new PersistenceService();
        var profileDir = GetProfileConfigDir(ConnectedProfile);
        var globalDir  = _configDir;

        // Two-layer load (public #257). Each rule type first resolves an
        // EFFECTIVE per-scope set — the dir's .json with any coexisting .cfg
        // replayed on top through the real loaders (the .cfg stays the
        // persisted truth for its dir, exactly as the old single-dir chain
        // behaved) — then Character entries layer over Global: profile rules
        // first (the pattern engines are first-match-wins), then every global
        // rule whose key no profile rule shadows. Each applied rule carries
        // its RuleScope so panel saves write it back to the file it came from
        // instead of forking the whole global set into the profile (the #257
        // bug). A profile-less connection (profileDir == globalDir) is a
        // single layer tagged Global. Core's own .cfg auto-load is suppressed
        // via HostOwnsRuleLoad — replaying it here would clear the engines
        // and wipe the layered Global rules.
        var single = ScopedRuleLoader.SameDirectory(profileDir, globalDir);

        // Shared #257 machinery: per-scope effective engines (json + cfg-over-
        // json via CfgReplay), then Character-over-Global layering into the
        // live engines, every rule tagged with its RuleScope. Classes apply
        // first inside ApplyLayered so Ensure() calls from the rule loaders
        // don't clobber persisted active/inactive state.
        var glob = LayeredRuleLoad.BuildEffectiveScope(globalDir, p);
        var prof = single ? null : LayeredRuleLoad.BuildEffectiveScope(profileDir, p);

        LayeredRuleLoad.ApplyLayered(glob, prof,
            highlights:  core.Highlights,
            triggers:    core.Triggers,
            substitutes: core.Substitutes,
            gags:        core.Gags,
            aliases:     core.Aliases,
            macros:      core.Macros,
            classes:     core.Classes,
            variables:   core.Variables.Store,
            shunts:      core.Shunts);

        LayeredRuleLoad.LoadNames(core.NameHighlights, p, globalDir, single ? null : profileDir);
        LayeredRuleLoad.LoadPresets(core.Presets, p, globalDir, single ? null : profileDir);
        // Preset-coloured UI (the vitals bars, #406) repaints from the loaded set.
        Avalonia.Threading.Dispatcher.UIThread.Post(UserHighlights.NotifyRulesChanged);

        if (seedMacros)
            SeedMacroDefaults(core, p, profileDir, globalDir, single,
                hadAnyMacros: glob.Macros.Rules.Count > 0 || (prof?.Macros.Rules.Count ?? 0) > 0);

        // windows.json is a LIST keyed by window Id, not a monolithic layout
        // doc — global entries first, profile entries override per Id.
        {
            // Each row is tagged with the layer it came from (public #315) so a save
            // writes it back there instead of forking globals into the profile.
            try { foreach (var m in p.LoadWindowSettings(Path.Combine(globalDir, "windows.json"))) WindowSettings.Apply(m, RuleScope.Global); } catch { }
            if (!single)
                try { foreach (var m in p.LoadWindowSettings(Path.Combine(profileDir, "windows.json"))) WindowSettings.Apply(m, RuleScope.Character); } catch { }

            // The dock (StreamTools + their right-click window menus) was built
            // in the constructor, before this connect-time load, so each menu
            // cached its Show-in-Main / Time Stamp / Name List Only / Word Wrap
            // checkmark from the build-time DEFAULT. Apply() mutates the fields
            // silently (no Changed), leaving those checkmarks stale — e.g. a
            // persisted "Show in Main = off" leaves the menu stuck showing "on",
            // disagreeing with the Layout tab which reads the live value. Fire
            // Changed on every registered window so the menus (and each
            // StreamTool's ApplySettings) resync to the loaded values. Marshal to
            // the UI thread — the subscribers touch bound properties, and this
            // load can run off the UI thread on the connect path. Mirrors the
            // Display-change notify loop in the constructor.
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                foreach (var s in WindowSettings.All.Values)
                    s.NotifyChanged();
            });
        }
    }

    /// <summary>The macro defaults a rule load adds and writes back to the macro
    /// file. A step of its own because the load at program start
    /// (<see cref="BuildCoreAtStart"/>) must leave the files as they are.</summary>
    private static void SeedMacroDefaults(GenieCore core, PersistenceService p,
        string profileDir, string globalDir, bool single, bool hadAnyMacros)
    {
        if (hadAnyMacros)
        {
            // #140 migration: profiles seeded before the numpad OPERATOR
            // hotkeys existed get just those four filled in — but only when
            // NONE of them are bound (a deliberately-deleted key stays
            // deleted; rebinds always win). Seeded keys default to Character
            // scope, so the write-back below touches only the profile file —
            // global macros are never forked.
            if (SeedOperatorHotkeys(core.Macros))
                SaveMacrosSplit(p, core.Macros, profileDir, globalDir, single);
        }
        else
        {
            // First run for this profile (and no global macros either): seed
            // Genie 4's classic numpad movement pad so 10-key travel works out
            // of the box. Persisted to the profile dir so it appears in the
            // Macros panel and the user can edit/remove any of it freely.
            SeedDefaultMovementMacros(core.Macros);
            try { p.SaveMacros(Path.Combine(profileDir, "macros.json"), core.Macros.Rules); } catch { /* best-effort seed */ }
        }
    }

    /// <summary>
    /// One-time upgrade (public #406). Genie 5 saves every preset, stock values
    /// included, so a presets.json written by an earlier Genie 5 holds Genie 4's
    /// stock ui.* chrome colours (its Windows greys) that nobody chose. Now that
    /// the ui.* presets paint the chrome, those would turn the menu bar, command
    /// input and status strip light grey under any theme. Each presets.json (the
    /// shared one and every profile's) has such entries set to Default, once; a
    /// colour set afterwards, even the same grey, is left alone.
    /// </summary>
    private void UpgradeUiPresets()
    {
        if (Display.UiPresetsUpgraded) return;
        var p    = new PersistenceService();
        var profileDirs = new List<string>();
        foreach (var profile in Profiles.Profiles)
        {
            try { profileDirs.Add(GetProfileConfigDir(profile)); } catch { /* unreadable profile: skip */ }
        }
        // The shared folder, saved profiles AND every Profiles/ folder on disk: a
        // character reached with #connect and never saved as a profile has its own
        // presets.json, and this runs only once (#406 review).
        var dirs = Settings.StockPresetUpgrade.ConfigDirs(_configDir, profileDirs);

        foreach (var path in dirs.Select(d => Path.Combine(d, "presets.json"))
                                 .Where(File.Exists))
        {
            try
            {
                var models  = p.LoadPresets(path);
                var changed = false;
                foreach (var m in models)
                    if (Genie.Core.UiPresets.IsGenie4Stock(m.Id, m.ForegroundColor, m.BackgroundColor))
                    {
                        m.ForegroundColor = "Default";
                        m.BackgroundColor = "";
                        changed = true;
                    }
                if (!changed) continue;
                RuleFileWatcher.MarkAppWrite(path);
                p.SavePresets(path, models.Select(m => new Genie.Core.Presets.PresetRule
                {
                    Id = m.Id, ForegroundColor = m.ForegroundColor,
                    BackgroundColor = m.BackgroundColor, HighlightLine = m.HighlightLine,
                }));
            }
            catch { /* best effort: an unreadable file keeps its values */ }
        }

        Display.UiPresetsUpgraded = true;
        try { Display.Save(_displayPath); } catch { /* retried next launch */ }
    }

    /// <summary>Split-save the merged macro set by scope (#257): Character
    /// rules to the profile macros.json, Global rules to the shared one.
    /// Single-layer connections write everything to the one file. A scope's
    /// file is only created when it has rules to hold (or already exists, so
    /// deletions apply).</summary>
    private static void SaveMacrosSplit(PersistenceService p, Genie.Core.Macros.MacroEngine engine,
                                        string profileDir, string globalDir, bool single)
    {
        try
        {
            if (single)
            {
                p.SaveMacros(Path.Combine(globalDir, "macros.json"), engine.Rules);
                return;
            }
            var character = engine.Rules.Where(r => r.Scope == RuleScope.Character).ToList();
            var global    = engine.Rules.Where(r => r.Scope == RuleScope.Global).ToList();
            var profPath  = Path.Combine(profileDir, "macros.json");
            var globPath  = Path.Combine(globalDir, "macros.json");
            if (character.Count > 0 || File.Exists(profPath)) p.SaveMacros(profPath, character);
            if (global.Count    > 0 || File.Exists(globPath)) p.SaveMacros(globPath, global);
        }
        catch { /* best-effort */ }
    }

    // ── Live reload of externally edited rule .json files ────────────────────

    /// <summary>Watches the effective config dirs for hand edits to the rule
    /// .json files (highlights/triggers/substitutes/gags/shunts/aliases/variables/
    /// classes) and reloads them into the live engines. Created on first use,
    /// re-scoped on every connect (the profile dir changes with the character).
    /// Lives for the process, like the engines it feeds.</summary>
    private RuleFileWatcher? _ruleFileWatcher;

    private void RescopeRuleFileWatcher()
    {
        if (_ruleFileWatcher is null)
        {
            _ruleFileWatcher = new RuleFileWatcher();
            // Events arrive on a thread-pool thread; engine mutation follows the
            // same rule as the Configuration panels — UI thread only.
            _ruleFileWatcher.RuleFileChanged += name =>
                Avalonia.Threading.Dispatcher.UIThread.Post(() => ReloadRuleFileFromDisk(name));
        }
        _ruleFileWatcher.Rescope(GetProfileConfigDir(ConnectedProfile), _configDir);
    }

    /// <summary>
    /// An external edit to one of the watched rule .json files settled: make
    /// the file the live truth via <see cref="RuleFileLiveReload"/> (parse
    /// first — a torn/corrupt file keeps the current rules — then clear-and-
    /// reload that engine and rewrite a coexisting profile .cfg so the next
    /// connect's .cfg replay doesn't revert the edit). Rules added at runtime
    /// (#trigger add, script #var) that were never saved are dropped by design:
    /// the file on disk is what the user chose to make authoritative.
    /// </summary>
    private void ReloadRuleFileFromDisk(string fileName)
    {
        if (_core is null) return;
        var core = _core;

        int count;
        try
        {
            count = RuleFileLiveReload.Reload(
                fileName,
                GetProfileConfigDir(ConnectedProfile),
                _configDir,
                highlights:  core.Highlights,
                triggers:    core.Triggers,
                substitutes: core.Substitutes,
                gags:        core.Gags,
                aliases:     core.Aliases,
                variables:   core.Variables.Store,
                classes:     core.Classes,
                shunts:      core.Shunts);
        }
        catch (ArgumentException)
        {
            return;   // not a watched rule file — the watcher shouldn't emit these
        }
        catch (Exception ex)
        {
            GameText.AddSystemLine($"[config] {fileName} changed on disk but could not be parsed — keeping current rules ({ex.Message})");
            return;
        }

        // Repaint visible lines for the rule types the render path consults.
        if (fileName is "highlights.json" or "substitutes.json")
            UserHighlights.NotifyRulesChanged();

        GameText.AddSystemLine($"[config] {fileName} changed on disk — reloaded ({count} entries).");
    }

    /// <summary>
    /// Genie 4's classic numpad ("10-key") movement pad. Seeded on first run
    /// for a profile so directional travel works out of the box; the user can
    /// rebind or delete any of these from the Macros panel. Requires NumLock
    /// on (so the OS reports NumPadN rather than the navigation keys).
    /// <code>
    ///   / assess  * health  - fatigue  + look
    ///   7 nw      8 n       9 ne
    ///   4 w       5 out     6 e
    ///   1 sw      2 s       3 se
    ///   0 down
    /// </code>
    /// </summary>
    private static void SeedDefaultMovementMacros(Genie.Core.Macros.MacroEngine macros)
    {
        // Only fill keys that aren't already bound, so this never clobbers a
        // binding loaded earlier in the connect sequence.
        void Bind(string key, string action)
        {
            if (macros.Get(key) is null) macros.Add(key, action);
        }

        Bind("num8", "n");  Bind("num2", "s");
        Bind("num6", "e");  Bind("num4", "w");
        Bind("num9", "ne"); Bind("num7", "nw");
        Bind("num3", "se"); Bind("num1", "sw");
        Bind("num5", "out"); Bind("num0", "down");
        SeedOperatorHotkeys(macros);
    }

    /// <summary>
    /// Genie 3/4's non-movement 10-key hotkeys (public #140): numpad
    /// <c>/ * - +</c> → <c>assess / health / fatigue / look</c>. Seeded only
    /// when NONE of the four is currently bound — first run gets them via
    /// <see cref="SeedDefaultMovementMacros"/>, pre-#140 profiles get them
    /// once via the connect-time migration, and a user who deleted them all
    /// stays clean after re-save. Returns true when anything was added.
    /// </summary>
    private static bool SeedOperatorHotkeys(Genie.Core.Macros.MacroEngine macros)
    {
        var keys = new[] { "num/", "num*", "num-", "num+" };
        if (keys.Any(k => macros.Get(k) is not null)) return false;

        macros.Add("num/", "assess");
        macros.Add("num*", "health");
        macros.Add("num-", "fatigue");
        macros.Add("num+", "look");
        return true;
    }

    /// <summary>
    /// Build a toggle command for the named tool. The command always asks the
    /// dock factory for the actual current state and flips it — this keeps the
    /// menu's check mark and the dock's true state aligned even if the user
    /// closed a tool by some other means (e.g. the X on its tab).
    /// </summary>
    /// <param name="preferFloating">Also open the tool in its own window when it
    /// has NEVER been placed anywhere (<see cref="GenieDockFactory.PrefersFloatingReopen"/>) —
    /// for panels whose registered home is too cramped to be a sensible first
    /// impression, like the Script Manager's 22%-wide column. Opt-in, because it
    /// changes a panel's very first open.
    /// <para>Independent of this flag, EVERY panel reopens floating when it was
    /// floating the last time it was placed (<see cref="GenieDockFactory.FloatedLast"/>,
    /// public #359). Once the user docks it somewhere, that docked spot wins on
    /// every later reopen.</para></param>
    private ReactiveCommand<Unit, Unit> MakeToggleCommand(
        string toolId, Action<bool> updateBool, Action? beforeShow = null, bool preferFloating = false)
        => ReactiveCommand.Create(() =>
        {
            if (DockFactory is not GenieDockFactory factory) return;
            var newVisible = !factory.IsToolVisible(toolId);
            // Only run beforeShow on the transition TO visible — a hide should
            // never have a side effect meant for "the panel is about to be seen".
            if (newVisible) beforeShow?.Invoke();
            // Floated last → comes back floating, for EVERY panel: that's the
            // user's most recent statement about where this thing belongs.
            // preferFloating additionally covers "never placed anywhere", which
            // is opt-in because it changes a panel's very first open.
            if (newVisible && (factory.FloatedLast(toolId)
                               || (preferFloating && factory.PrefersFloatingReopen(toolId))))
                factory.ShowToolFloating(toolId);
            else
                factory.SetToolVisibility(toolId, newVisible);
            // The Opened/Closed events also push this; explicitly setting it
            // here covers cases where the event already fired with the same
            // value (no PropertyChanged would otherwise refresh the binding).
            updateBool(newVisible);
        });

    // ── Float memory persistence (public #359) ──────────────────────────────

    /// <summary>How long to wait for the dock to settle before writing float
    /// memory. A drag-redock raises several change events in a row, and the
    /// initial layout build raises one per tool.</summary>
    private static readonly TimeSpan FloatMemorySaveDelay = TimeSpan.FromSeconds(2);

    /// <summary>Restart the debounce; the write happens when the dock goes
    /// quiet. Cheap to call on every change event, which is the point.</summary>
    private void ScheduleFloatMemorySave()
    {
        if (_floatMemorySaveTimer is null)
        {
            _floatMemorySaveTimer = new Avalonia.Threading.DispatcherTimer
            {
                Interval = FloatMemorySaveDelay,
            };
            _floatMemorySaveTimer.Tick += (_, _) =>
            {
                _floatMemorySaveTimer!.Stop();
                WriteFloatMemory();
            };
        }
        // Stop-then-start is what makes it a debounce rather than a repeat.
        _floatMemorySaveTimer.Stop();
        _floatMemorySaveTimer.Start();
    }

    /// <summary>The main window has closed. The program ends with it and the core
    /// is not disposed on the way out, so the built-ins are told here: the Spell
    /// Timer writes the spells it could not write yet.</summary>
    public void OnMainWindowClosed() => _core?.Scripts.Extensions.Shutdown();

    /// <summary>
    /// Capture the geometry of every open float and write the memory now,
    /// cancelling any pending debounce. Called from
    /// <c>MainWindow.OnClosing</c>: shutdown closes host windows in no
    /// guaranteed order, so we snapshot while the tree is still whole rather
    /// than trusting the per-window close hooks to all have fired.
    /// </summary>
    public void PersistFloatMemoryNow()
    {
        _floatMemorySaveTimer?.Stop();
        if (DockFactory is GenieDockFactory factory) factory.CaptureAllFloatBounds();
        WriteFloatMemory();
    }

    private void WriteFloatMemory()
    {
        if (DockFactory is not GenieDockFactory factory) return;
        Settings.FloatMemoryStore.Save(_floatMemoryPath, factory.ExportFloatMemory());
    }

        /// <summary>Build Core on demand (see <see cref="EnsureCoreBuilt"/>) before
    /// the Script Manager panel is shown. The panel is fully Core-driven —
    /// script library scan, running-scripts list, folder open — but Core is
    /// otherwise built lazily on first connect/command, so showing the panel
    /// without this would leave it stuck with an empty library and a dead
    /// folder-open button. Called from both places the panel can become
    /// visible: <see cref="ToggleScriptsCommand"/> and the dock-driven
    /// "scripts" case in <see cref="SetVisibilityBool"/> (tab dragged back
    /// into view, layout restore, etc.).</summary>
    private void EnsureScriptsPanelReady() => EnsureCoreBuilt(null, eagerLoadOfflineRules: true);

    /// <summary>
    /// Sync the matching <c>XxxVisible</c> bool to <paramref name="visible"/>
    /// for a dockable id reported by the factory's open/close events. We force
    /// a property change even if the value didn't move so the OneWay binding
    /// always re-pushes to <c>MenuItem.IsChecked</c> (otherwise the auto-toggle
    /// from the menu click can leave the visible check mark stuck inverted).
    /// </summary>
    private void SetVisibilityBool(string id, bool visible)
    {
        // Force the property-changed notification by flipping twice when needed.
        switch (id)
        {
            case "game-text": ForceSet(visible, v => GameVisible     = v, () => GameVisible);     break;
            case "vitals":    ForceSet(visible, v => VitalsVisible   = v, () => VitalsVisible);   break;
            case "room":      ForceSet(visible, v => RoomVisible     = v, () => RoomVisible);     break;
            case "backpack":  ForceSet(visible, v => BackpackVisible = v, () => BackpackVisible); break;
            case "mapper":    ForceSet(visible, v => MapperVisible   = v, () => MapperVisible);   break;
            case "experience": ForceSet(visible, v => ExperienceVisible = v, () => ExperienceVisible); break;
            case "analytics": ForceSet(visible, v => AnalyticsVisible = v, () => AnalyticsVisible); break;
            case "active-spells": ForceSet(visible, v => ActiveSpellsVisible = v, () => ActiveSpellsVisible); break;
            case "time-tracker": ForceSet(visible, v => TimeTrackerVisible = v, () => TimeTrackerVisible); break;
            case "inventory-view": ForceSet(visible, v => InventoryViewVisible = v, () => InventoryViewVisible); break;
            case "logons":    ForceSet(visible, v => LogonsVisible   = v, () => LogonsVisible);   break;
            case "talk":      ForceSet(visible, v => TalkVisible     = v, () => TalkVisible);     break;
            case "whispers":  ForceSet(visible, v => WhispersVisible = v, () => WhispersVisible); break;
            case "thoughts":  ForceSet(visible, v => ThoughtsVisible = v, () => ThoughtsVisible); break;
            case "combat":    ForceSet(visible, v => CombatVisible   = v, () => CombatVisible);   break;
            case "familiar":  ForceSet(visible, v => FamiliarVisible = v, () => FamiliarVisible); break;
            case "death":     ForceSet(visible, v => DeathVisible    = v, () => DeathVisible);    break;
            case "assess":    ForceSet(visible, v => AssessVisible   = v, () => AssessVisible);   break;
            case "atmospherics": ForceSet(visible, v => AtmosphericsVisible = v, () => AtmosphericsVisible); break;
            case "ooc":       ForceSet(visible, v => OocVisible       = v, () => OocVisible);       break;
            case "conversation": ForceSet(visible, v => ConversationVisible = v, () => ConversationVisible); break;
            case "group":     ForceSet(visible, v => GroupVisible     = v, () => GroupVisible);     break;
            case "log":       ForceSet(visible, v => LogVisible      = v, () => LogVisible);      break;
            case "itemlog":   ForceSet(visible, v => ItemLogVisible  = v, () => ItemLogVisible);  break;
            case "scripts":
                // Dock-driven show (drag the tab back into view, restore a
                // layout, etc.) bypasses ToggleScriptsCommand — this Core
                // side effect on a checkmark-sync path is intentional; see
                // EnsureScriptsPanelReady.
                if (visible) EnsureScriptsPanelReady();
                ForceSet(visible, v => ScriptsVisible = v, () => ScriptsVisible);
                break;
            case "scene":     ForceSet(visible, v => SceneVisible    = v, () => SceneVisible);    break;
            case "mobs":      ForceSet(visible, v => MobsVisible     = v, () => MobsVisible);     break;
            case "players":   ForceSet(visible, v => PlayersVisible  = v, () => PlayersVisible);  break;
            case "objects":   ForceSet(visible, v => ObjectsVisible  = v, () => ObjectsVisible);  break;
            case "raw-xml":   ForceSet(visible, v => RawXmlVisible   = v, () => RawXmlVisible);   break;
            case "injuries":  ForceSet(visible, v => InjuriesVisible = v, () => InjuriesVisible); break;
            case "healing":   ForceSet(visible, v => HealingVisible  = v, () => HealingVisible);  break;
        }

        static void ForceSet(bool target, Action<bool> set, Func<bool> get)
        {
            if (get() == target)
            {
                // Same value — flip then restore to force a PropertyChanged
                // notification so any OneWay-bound MenuItem.IsChecked refreshes
                // (cures the "checkmark stuck inverted after X-close" bug).
                set(!target);
            }
            set(target);
        }
    }

    /// <summary>
    /// Show a connection/login failure reason in the Game window so it's visible
    /// and persistent — not just a transient title-bar "Error" or a dialog status
    /// that vanishes on close. Used by the connect path (the <c>Error</c>
    /// ConnectionEvent) and by the Connect dialog's character-fetch failure, so
    /// the user always sees *why* a login failed regardless of how they tried.
    /// </summary>
    public void ReportConnectionFailure(string? detail)
    {
        if (!string.IsNullOrWhiteSpace(detail))
            GameText.AddSystemLine($"✖ Connection failed: {detail}");
    }

    /// <summary>
    /// On a successful connect, tell the user which login transport was used and
    /// set the status-bar padlock. TLS = encrypted; plaintext means the TLS
    /// attempt fell back to 7900 (password obfuscated, not encrypted) — flagged
    /// more prominently because it's a security downgrade worth noticing. Non-SGE
    /// modes (Lich/DevReplay) report no transport, so no indicator is shown.
    /// </summary>
    private void ReportConnectionTransport(string? transport)
    {
        if (string.Equals(transport, "TLS", StringComparison.OrdinalIgnoreCase))
        {
            ConnectionSecurity    = "🔒";
            ConnectionSecurityTip = "Login sent over TLS (encrypted).";
            GameText.AddSystemLine("🔒 Connected over TLS (encrypted).");
        }
        else if (string.Equals(transport, "plaintext", StringComparison.OrdinalIgnoreCase))
        {
            ConnectionSecurity    = "🔓";
            ConnectionSecurityTip = "Login sent over plaintext (port 7900) — TLS was unavailable. Your password was obfuscated, not encrypted.";
            GameText.AddSystemLine("🔓 Connected over plaintext (7900) — TLS (7910) was unavailable; your login was obfuscated, not encrypted.");
        }
        else
        {
            ConnectionSecurity    = "";
            ConnectionSecurityTip = "";
        }
    }

    /// <summary>Connect (or reconnect) the given config/profile. Builds the one
    /// persistent <see cref="GenieCore"/> and its once-per-app App wiring on first
    /// use (<see cref="EnsureCoreBuilt"/> → <see cref="WireCore"/>), then runs a
    /// single per-connect pass and dials. The core, engines, a running <c>.cmd</c>
    /// and all rule/script state survive disconnect→reconnect (issue #88 / #46
    /// Phase 3) — we no longer dispose-and-rebuild the core per connect.</summary>
    /// <returns>True once the session is established; false when the connect
    /// stopped before dialing (it has already said why). A failed dial throws.</returns>
    private async Task<bool> ConnectAsync(ConnectionConfig cfg, ConnectionProfile? profile, bool isAutoReconnect = false)
    {
        EnsureCoreBuilt(profile);
        if (_core is null) return false;   // ctor failure (already logged) — nothing to connect
        _macroSeedPending = false;   // this connect's rule load adds the defaults for its profile
        WarnIfDataRootMismatch(profile);

        // Auto-reconnect owns its own backoff ladder (ScheduleReconnect), so the
        // core does a SINGLE establish attempt — otherwise GameConnection's
        // internal retry loop would compound with the VM-level one.
        var coreCfg          = isAutoReconnect ? cfg with { MaxReconnectAttempts = 0 } : cfg;
        // Lich proxy: #config lichserver / lichport, read now so the auto-launch
        // waits where the connect will dial (LastConnectionConfig keeps the
        // unfilled config, so a reconnect reads them afresh).
        coreCfg              = _core.WithLichSettings(coreCfg);
        // A lichserver on another machine gets the login: the player confirms it
        // the first time, before anything about this connect changes.
        if (!await ApproveLichServerAsync(coreCfg)) return false;   // said why
        ConnectedProfile     = profile;   // null if user typed credentials without picking a saved profile
        LastConnectionConfig = cfg;       // original cadence preserved for the Connect dialog + manual reconnects
        CharacterGuild       = "";        // cleared until this session's `info` reveals the guild

        // Scope the per-profile layout store to this profile (global-only for
        // bare-credential connects), refresh the Load menu, and auto-apply the
        // profile's default layout (falling back to the global default, then
        // the built-in layout if neither resolves).
        SetProfileLayoutScope(profile);
        RefreshSavedLayoutList();
        ApplyDefaultLayoutForConnect(profile);

        // Clear-then-load the rule files ONLY on a character change. The engines
        // persist now (the core isn't rebuilt per connect), so without this a
        // second character in the same session would inherit the first's rules.
        // A same-character reconnect (auto-reconnect / #reconnect) keeps reloadRules
        // false so runtime-added rules and a running script's state survive — the
        // whole point of the persistent core (issue #88 / #46 Phase 3). The same
        // flag gates the core's own .cfg load so both rule formats stay in lockstep.
        var ruleKey      = $"{cfg.CharacterName}\0{cfg.AccountName}";
        var alreadyLoaded = string.Equals(ruleKey, _loadedRuleKey, StringComparison.OrdinalIgnoreCase);
        // CLEAR the previous character's rules ONLY on a genuine A→B switch; the
        // first connect from offline must NOT clear (a logon script's #var/#class
        // setup, or a same-char reconnect's runtime rules, must survive). LOAD the
        // profile rules whenever they differ (first connect loads them ON TOP).
        var charSwitch   = _loadedRuleKey.Length > 0 && !alreadyLoaded;
        var reloadRules  = !alreadyLoaded;
        if (reloadRules)
        {
            if (charSwitch) _core!.ResetRuleEngines();   // drop the PREVIOUS character's rules — never the offline/first-connect setup
            LoadSavedConfiguration(_core);    // replay this character's saved .json rules
            _loadedRuleKey = ruleKey;
        }

        // (Re)point the rule-file watcher at this connection's effective config
        // dirs so hand edits to the .json rule files apply without a reconnect.
        RescopeRuleFileWatcher();

        // Re-arm the per-session overlay/metrics that DisconnectAsync detaches.
        UserHighlights.Metrics = _core!.Metrics;   // time the render-path highlight pass
        Perf.Attach(_core.Metrics);

        // AutoLog (Genie 4): begin the rendered-text session log if enabled.
        // The identity is remembered so a mid-session File ▸ Auto Log enable
        // (SyncAutoLogFromConfig) names the file for THIS session.
        _autoLogCharacter = cfg.CharacterName;
        _autoLogGame      = cfg.GameCode;
        if (_core.Config.AutoLog)
            StartAutoLog(cfg.CharacterName, cfg.GameCode);

        // Honour ShowLinks + conndebug for this connect (both can change between
        // sessions via #config).
        Highlighting.DefaultHighlights.LinksEnabled = _core.Config.ShowLinks;
        Highlighting.DefaultHighlights.MonsterBoldEnabled = _core.Config.MonsterBold;   // #131
        _core.ConnectionVerboseDiag = _core.Config.ConnDebug;

        // Genie 4 #lc parity: optionally start Lich for the user before connecting
        // through it. Opt-in (Config.LichAutoLaunch) and idempotent — if Lich is
        // already listening on its port this attaches without launching, so
        // a manually-started Lich still works. A hard launch failure aborts the
        // connect (a doomed LichHeadless connect would only fail with a vaguer error).
        // lichargs may use {character}/{port} placeholders filled from this connect.
        // Genie-started Lich is owned (PID tracked) and stopped on disconnect /
        // character change; an AlreadyRunning attach is never claimed as owned.
        //
        // Lich proxy (Genie 4's own #lc): Genie logs in and Lich, started with
        // --genie and the instance flags, waits for the key on the instance's
        // game port. That listener takes one front end and closes, so a Lich
        // that has already taken a session can't be reattached to.
        if (coreCfg.Mode.GoesThroughLich() && _core.Config.LichAutoLaunch)
        {
            // Port and arguments: the headless port with lichargs as given, or for
            // the Lich proxy the instance's game port with --genie and the instance
            // flags added.
            var ownedAction = PlanLichLaunch(coreCfg, _core.Config.LichArguments,
                                             out var plan, out var launchKey, out var planError,
                                             lichPath: _core.Config.LichPath);
            if (ownedAction is null)
            {
                GameText.AddSystemLine(planError);
                return false;
            }
            var lichHost = plan.Host;
            var lichPort = plan.Port;
            var lichArgs = plan.Arguments;

            if (ownedAction == Genie.Core.Connection.OwnedLichAction.Reattach
                && _ownedLichProcessId is int reattachPid)
            {
                GameText.AddSystemLine(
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
                    _core.Config.LichRubyPath, _core.Config.LichPath, lichArgs,
                    _core.Config.LichStartPause,
                    progress: msg => Avalonia.Threading.Dispatcher.UIThread.Post(
                        () => GameText.AddSystemLine(msg)));
                GameText.AddSystemLine(lich.Message);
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
        }

        // Say where a connect through Lich goes: a script, trigger or settings
        // import can change lichserver / lichport, and a wrong endpoint otherwise
        // only shows up as a timeout.
        if (coreCfg.Mode == ConnectionMode.LichProxy)
            GameText.AddSystemLine(LichProxyConnectLine(coreCfg));
        else if (coreCfg.Mode == ConnectionMode.LichHeadless)
            GameText.AddSystemLine($"[lich] attaching to the headless Lich at {coreCfg.LichHeadlessHost}:{coreCfg.LichHeadlessPort} (detachable client).");

        await _core.ConnectAsync(coreCfg, reloadRules: reloadRules, clearPerCharacter: charSwitch);
        return true;
    }

    /// <summary>
    /// The line a Lich proxy connect prints. For a <c>lichserver</c> that is not
    /// this machine it says so plainly on every connect: the login key and the
    /// session go to that machine unencrypted. The first connect to such a host
    /// has already asked (<see cref="ApproveLichServerAsync"/>); this line keeps
    /// it visible on the connects after that.
    /// </summary>
    internal static string LichProxyConnectLine(ConnectionConfig cfg) =>
        Genie.Core.Connection.LichGameProxy.IsLoopback(cfg.ResolvedLichServerHost)
            ? $"[lich] logging in with Genie, then handing the game to Lich at {cfg.ResolvedLichServerHost}:{cfg.ResolvedLichServerPort}."
            : $"[lich] ⚠ logging in with Genie, then sending the login and the whole session UNENCRYPTED to another machine, " +
              $"{cfg.ResolvedLichServerHost}:{cfg.ResolvedLichServerPort} (#config lichserver). If you did not set that up, " +
              "disconnect and run #config lichserver 127.0.0.1.";

    /// <summary>
    /// For a Lich proxy connect to a <c>lichserver</c> on another machine: true
    /// when the player has confirmed that host, now or before. The first time,
    /// <see cref="ConfirmRemoteLichServer"/> asks, and a Yes is remembered in
    /// <see cref="Genie.Core.Connection.LichServerApprovals"/>. No, or nobody to
    /// ask, refuses the connect with a line that says why, so a script that runs
    /// <c>#lc</c> unattended can't send the login anywhere new. One question is
    /// open at a time: a connect that arrives while it is (a script running
    /// <c>#lc</c> in a loop) is refused the same way. Hosts on this machine
    /// (<see cref="Genie.Core.Connection.LichServerApprovals.IsApproved"/>) and
    /// other modes are always true.
    /// </summary>
    internal async Task<bool> ApproveLichServerAsync(ConnectionConfig cfg)
    {
        if (cfg.Mode != ConnectionMode.LichProxy || _core is null) return true;
        var host = cfg.ResolvedLichServerHost;

        var approvals = Genie.Core.Connection.LichServerApprovals.In(_core.Config.ConfigDir);
        if (approvals.IsApproved(host) || _lichServersApprovedThisRun.Contains(host.Trim())) return true;

        bool yes = false;
        if (!_lichServerQuestionOpen)
        {
            _lichServerQuestionOpen = true;
            try
            {
                yes = await ConfirmRemoteLichServer.Handle(new LichServerQuestion(host, cfg.ResolvedLichServerPort));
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
            GameText.AddSystemLine(
                $"[lich] not connecting: lichserver is another machine ({host}) and sending the login there " +
                "wasn't confirmed. To play through a Lich on this machine, run #config lichserver 127.0.0.1.");
            return false;
        }
        // Remembered for this run too, so a Yes that can't be saved isn't asked
        // again by the connect it was given for (ReplaceSessionAsync asks before
        // the old session closes, then ConnectAsync checks again).
        _lichServersApprovedThisRun.Add(host.Trim());
        if (!approvals.Approve(host))
            GameText.AddSystemLine(
                $"[lich] couldn't save the approval for {host}; Genie will ask again after it restarts.");
        return true;
    }

    /// <summary>True while <see cref="ConfirmRemoteLichServer"/> is waiting for an answer.</summary>
    private bool _lichServerQuestionOpen;

    /// <summary>Remote <c>lichserver</c> hosts the player said Yes to since Genie
    /// started, whether or not the approval could be saved.</summary>
    private readonly HashSet<string> _lichServersApprovedThisRun = new(StringComparer.OrdinalIgnoreCase);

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
    private void StopOwnedLich()
    {
        if (_ownedLichProcessId is not int pid) return;
        _ownedLichProcessId = null;
        _ownedLichProcessStartUtc = null;
        _ownedLichLaunchKey = null;
        _ownedLichArguments = null;
        Genie.Core.Connection.LichLauncher.TryStop(pid, out var message);
        if (!string.IsNullOrEmpty(message))
            GameText.AddSystemLine(message);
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
    private void SyncOwnedLichDebugTail()
    {
        if (_core is null || !_core.Config.LichDebug || _ownedLichProcessId is null)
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
                _core.Config.LichPath, _ownedLichArguments ?? _core.Config.LichArguments);
        }
        catch (FormatException ex)
        {
            GameText.AddSystemLine($"[lich-debug] {ex.Message} Fix #config lichargs.");
            return;
        }

        if (string.IsNullOrEmpty(tempDir))
        {
            GameText.AddSystemLine("[lich-debug] cannot resolve Lich temp directory (set #config lichpath).");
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
                () => GameText.AddSystemLine($"[lich-debug] {line}")),
            onFileBound: path => Avalonia.Threading.Dispatcher.UIThread.Post(
                () => GameText.AddSystemLine($"[lich-debug] tailing {path}")),
            onIdle: dir => Avalonia.Threading.Dispatcher.UIThread.Post(
                () => GameText.AddSystemLine(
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

        GameText.AddSystemLine(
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
                () => GameText.AddSystemLine("[lich-debug] stopped (Lich exited)."));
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

    /// <summary>Build the one persistent core + run all once-per-app App wiring the
    /// first time it's needed (a connect, or the first command typed while offline).
    /// The session data root is fixed here: from <paramref name="rootProfile"/> if
    /// it specifies one, else the default discovered (AppData/portable) location.</summary>
    private void EnsureCoreBuilt(ConnectionProfile? rootProfile, bool eagerLoadOfflineRules = false)
    {
        if (_core is not null)
        {
            // Built at program start: this is the first use, where the macro
            // defaults would have been written had the core been built here.
            if (eagerLoadOfflineRules) SeedMacrosLeftOutAtStart();
            return;
        }

        _sessionDataRoot = rootProfile is { DataDirectory.Length: > 0 } ? rootProfile.DataDirectory : "";
        // A test's data folder reaches the core too. Without it the core of a
        // test looked up the real per-user folder and read its settings.cfg.
        // No AI surface in this host: the App deliberately does NOT reference
        // the optional Genie.Ai assembly (public #609), so the LLM client
        // library never ships in its build.
        _core = new GenieCore(
            dataDirectoryOverride: string.IsNullOrEmpty(_sessionDataRoot) ? _testDataRoot : _sessionDataRoot,
            loggerFactory:         null);

        // This host owns the whole two-layer rule load (#257): global +
        // profile, .json + .cfg, layered in LoadSavedConfiguration. Core's own
        // profile-cfg auto-load must not replay on top (it clears each engine,
        // wiping the layered Global rules).
        _core.HostOwnsRuleLoad = true;

        // What the settings load left out of a Genie 4 file, and why.
        foreach (var notice in _core.Config.LoadNotices)
            GameText.AddSystemLine(notice);

        // A profile Data Directory override repoints Core's whole data root
        // away from the session default the startup [data] line announced —
        // say so, or the two silently disagree (#138).
        if (!string.IsNullOrEmpty(_sessionDataRoot))
            GameText.AddSystemLine(
                $"[data] profile override: scripts, rules and layouts load from {Path.GetFullPath(_sessionDataRoot)}");

        WireCore();

        // Watch the global Config dir from the moment engines exist, so rule
        // .json edits apply live even in an offline session. ConnectAsync
        // re-scopes to the profile dir on connect.
        RescopeRuleFileWatcher();

        // Offline-before-connect (#88): when the core is built outside a connect —
        // e.g. the user types a command or runs a logon script while disconnected —
        // eagerly load the global/default saved rules so aliases/triggers/classes/
        // variables are available immediately, instead of running against empty
        // engines. ConnectedProfile is null here, so LoadSavedConfiguration resolves
        // the global Config dir. We deliberately leave _loadedRuleKey empty: the
        // first connect's clear-then-load (ConnectAsync) then reconciles to the
        // connecting character's own profile rules. Skipped on the connect path,
        // where ConnectAsync loads the profile's rules itself.
        if (eagerLoadOfflineRules)
            LoadSavedConfiguration(_core);
    }

    /// <summary>True from <see cref="BuildCoreAtStart"/> until the first use of
    /// the core: the macro defaults are still to be added.</summary>
    private bool _macroSeedPending;

    /// <summary>Genie 4 loaded its plugins when the program started. Here they
    /// load with the core, and the core waits for its first use because its data
    /// folder is fixed when it is built and a profile may name its own. When no
    /// saved profile does, every connect uses the default folder, so building at
    /// start cannot change which folder is used. With no plugin to load, nothing
    /// is built and the start is as before.</summary>
    private void BuildCoreAtStart()
    {
        if (_core is not null || !PluginFilesPresent()) return;

        var own = Profiles.Profiles.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p.DataDirectory));
        if (own is not null)
        {
            GameText.AddSystemLine(
                $"[plugin] not loaded yet: profile '{own.Name}' has its own data folder, " +
                "so plugins load at the first connect or command.");
            return;
        }

        EnsureCoreBuilt(null);
        if (_core is null) return;

        // The shared rules, as the first typed command loads them, so a plugin
        // finds the variables and aliases in place (Genie 4 loaded its config
        // before its plugins). Reading only: starting Genie writes no file.
        _macroSeedPending = true;
        LoadSavedConfiguration(_core, seedMacros: false);
    }

    private bool PluginFilesPresent()
    {
        try { return Directory.Exists(_pluginsDir) && Directory.EnumerateFiles(_pluginsDir, "*.dll").Any(); }
        catch { return false; }
    }

    private void SeedMacrosLeftOutAtStart()
    {
        if (!_macroSeedPending || _core is null) return;
        _macroSeedPending = false;
        var p = new PersistenceService();
        SeedMacroDefaults(_core, p, _configDir, _configDir, single: true,
            hadAnyMacros: LayeredRuleLoad.BuildEffectiveScope(_configDir, p).Macros.Rules.Count > 0);
    }

    /// <summary>A later connect to a profile whose data directory differs from the
    /// session's fixed root can't relocate everything live (the core is persistent),
    /// so warn that a restart is needed rather than silently using the wrong root.</summary>
    private void WarnIfDataRootMismatch(ConnectionProfile? profile)
    {
        var want = profile is { DataDirectory.Length: > 0 } ? Path.GetFullPath(profile.DataDirectory) : "";
        var have = string.IsNullOrEmpty(_sessionDataRoot) ? "" : Path.GetFullPath(_sessionDataRoot);
        if (!string.Equals(want, have, StringComparison.OrdinalIgnoreCase))
            GameText.AddSystemLine(
                "[data] this profile's data directory differs from the one in use this session — " +
                $"restart Genie to switch data directories. In use: {(have.Length == 0 ? "(default)" : have)}.");
    }

    /// <summary>Handle a <c>#tts</c> subcommand (install / use / voices / read /
    /// mute / priority / rate / volume / stop / status). Runs on the engine (UI) thread; the
    /// actual download runs off-thread and reports back via UI-marshaled system
    /// lines.</summary>
    /// <summary>Download and activate <paramref name="voice"/> — <c>#tts install</c>
    /// and the Text-to-Speech tab's Install voice… button (#369). The download runs
    /// off-thread, reports progress as UI-marshaled system lines, and completes
    /// with its success once the voice is active.</summary>
    private Task<bool> InstallTtsVoiceAsync(Services.VoiceInfo voice)
    {
        if (_core is null) return Task.FromResult(false);
        var core     = _core;
        var voiceDir = core.Config.TtsVoiceDir;
        var done     = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Task.Run(async () =>
        {
            bool ok = false;
            try
            {
                ok = await _voiceInstaller.InstallAsync(
                    voice, voiceDir,
                    msg => Avalonia.Threading.Dispatcher.UIThread.Post(() => GameText.AddSystemLine(msg)));
            }
            catch (Exception ex)
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() => GameText.AddSystemLine($"[tts] install failed: {ex.Message}"));
            }
            if (!ok) { done.TrySetResult(false); return; }
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                // Installing a voice signals intent to use it — make it active.
                core.Config.TtsVoice = voice.Id;
                _tts?.Reset();
                GameText.AddSystemLine($"[tts] active voice: {voice.DisplayName}.");
                done.TrySetResult(true);
            });
        });
        return done.Task;
    }

    private void HandleTtsCommand(string args)
    {
        if (_core is null) return;
        void Echo(string m) => GameText.AddSystemLine(m);

        var parts = (args ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string sub = parts.Length > 0 ? parts[0].ToLowerInvariant() : "";
        string voiceDir = _core.Config.TtsVoiceDir;

        switch (sub)
        {
            case "install":
            {
                var voice = parts.Length > 1
                    ? Services.VoiceCatalog.Find(parts[1])
                    : Services.VoiceCatalog.Default;
                if (voice is null)
                {
                    Echo($"[tts] unknown voice '{parts[1]}'. See #tts voices.");
                    return;
                }
                _ = InstallTtsVoiceAsync(voice);
                break;
            }

            case "use":
            case "select":
            {
                if (parts.Length < 2) { Echo("Usage: #tts use <voice>"); break; }
                // System voice names have spaces ("Microsoft Zira Desktop").
                string typed = string.Join(' ', parts[1..]);
                var (backend, name) = Services.TtsVoiceSetting.Parse(typed);

                // Piper first — a catalog alias or a raw folder name, stored bare
                // exactly as before system voices existed.
                if (backend == Services.TtsVoiceSetting.PiperBackend)
                {
                    var v = Services.VoiceCatalog.Find(name);
                    string id = v?.Id ?? name;   // allow a raw folder name too
                    if (Services.VoiceInstaller.IsInstalled(System.IO.Path.Combine(voiceDir, id)))
                    {
                        _core.Config.TtsVoice = id;
                        _tts?.Reset();
                        Echo($"[tts] now using {v?.DisplayName ?? id}. Persists when settings are saved.");
                        break;
                    }
                }

                // Then the computer's own voices (public #368): exact name, or a
                // unique part of one ("zira").
                if (_tts is not null &&
                    Services.TtsVoiceList.Find(
                        _tts.ListVoices().Where(o => o.Backend == Services.TtsVoiceSetting.SystemBackend).ToList(),
                        typed) is { } sys)
                {
                    _core.Config.TtsVoice = sys.SettingValue;
                    _tts.Reset();
                    Echo($"[tts] now using {_tts.Label(sys)}. Persists when settings are saved.");
                    break;
                }

                Echo($"[tts] '{typed}' isn't installed — try #tts install {typed}, or #tts voices.");
                break;
            }

            case "voices":
            case "list":
                Echo("[tts] voices (install with #tts install <name>):");
                foreach (var v in Services.VoiceCatalog.All)
                {
                    string path = System.IO.Path.Combine(voiceDir, v.Id);
                    bool inst = Services.VoiceInstaller.IsInstalled(path);
                    bool active = string.Equals(_core.Config.TtsVoice, v.Id, StringComparison.OrdinalIgnoreCase);
                    Echo($"  {v.Alias,-8} {v.DisplayName} (~{v.ApproxMb} MB)" +
                         $"{(inst ? "  [installed]" : "")}{(active ? "  [active]" : "")}");
                }
                // The computer's own installed voices (public #368).
                {
                    var sysVoices = _tts?.ListVoices()
                        .Where(o => o.Backend == Services.TtsVoiceSetting.SystemBackend).ToList()
                        ?? new List<Services.TtsVoiceOption>();
                    if (sysVoices.Count == 0)
                        Echo("[tts] no system voices found on this computer.");
                    else
                    {
                        Echo("[tts] system voices (select with #tts use <name>):");
                        foreach (var sv in sysVoices)
                        {
                            bool active = string.Equals(_core.Config.TtsVoice, sv.SettingValue, StringComparison.OrdinalIgnoreCase);
                            Echo($"  {sv.Display}{(active ? "  [active]" : "")}");
                        }
                    }
                }
                break;

            case "read":
            {
                if (parts.Length < 2)
                {
                    Echo($"[tts] read-aloud is {(_core.Config.TtsRead ? "on" : "off")}; " +
                         $"streams: {_core.Config.TtsReadStreamsRaw}");
                    Echo("  #tts read on|off  |  #tts read <stream>  |  #tts mute <stream>");
                    break;
                }
                string arg = parts[1].ToLowerInvariant();
                if (arg is "on" or "off")
                {
                    _core.Config.TtsRead = arg == "on";
                    Echo($"[tts] read-aloud {arg}.");
                }
                else
                {
                    var set = SplitStreams(_core.Config.TtsReadStreamsRaw);
                    set.Add(arg);
                    _core.Config.TtsReadStreamsRaw = string.Join(",", set);
                    _core.Config.TtsRead = true;   // enabling a stream implies on
                    Echo($"[tts] reading: {_core.Config.TtsReadStreamsRaw}");
                }
                break;
            }

            case "mute":
            {
                if (parts.Length < 2) { Echo("Usage: #tts mute <stream>"); break; }
                var set = SplitStreams(_core.Config.TtsReadStreamsRaw);
                set.Remove(parts[1].ToLowerInvariant());
                _core.Config.TtsReadStreamsRaw = string.Join(",", set);
                Echo($"[tts] reading: {_core.Config.TtsReadStreamsRaw}");
                break;
            }

            case "priority":
            case "prio":
            {
                if (parts.Length < 2)
                {
                    var overrides = _core.Config.TtsStreamPriorityOverrides();
                    var streams = SplitStreams(_core.Config.TtsReadStreamsRaw);
                    foreach (var key in overrides.Keys) streams.Add(key);
                    Echo("[tts] stream priorities (high barges in, low yields):");
                    foreach (var s in streams)
                        Echo($"  {s,-14} {_core.Config.TtsUrgencyFor(s).ToString().ToLowerInvariant()}" +
                             (overrides.ContainsKey(s) ? "  [override]" : "  [default]"));
                    Echo("  #tts priority <stream> <low|normal|high>  |  #tts priority <stream> default");
                    break;
                }
                string stream = parts[1].ToLowerInvariant();
                if (parts.Length < 3)
                {
                    Echo($"[tts] {stream}: {_core.Config.TtsUrgencyFor(stream).ToString().ToLowerInvariant()}. " +
                         "Usage: #tts priority <stream> <low|normal|high|default>");
                    break;
                }
                string word = parts[2].ToLowerInvariant();
                var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
                foreach (var kv in _core.Config.TtsStreamPriorityOverrides())
                    map[kv.Key] = kv.Value.ToString().ToLowerInvariant();
                if (word == "default")
                    map.Remove(stream);
                else if (word is "low" or "normal" or "high")
                    map[stream] = word;
                else
                {
                    Echo($"[tts] unknown priority '{parts[2]}' — use low, normal, high, or default.");
                    break;
                }
                _core.Config.TtsStreamPriorityRaw = string.Join(",", map.Select(kv => $"{kv.Key}:{kv.Value}"));
                Echo($"[tts] {stream}: {_core.Config.TtsUrgencyFor(stream).ToString().ToLowerInvariant()}" +
                     $"{(word == "default" ? " (default)" : "")}. Persists when settings are saved.");
                break;
            }

            case "stop":
            case "silence":
            case "shutup":
                _tts?.Stop();
                Echo("[tts] stopped.");
                break;

            case "rate":
            {
                if (parts.Length < 2)
                {
                    Echo($"[tts] rate: {FormatRate(_core.Config.TtsRate)} (0.5–3, 1 = normal). Usage: #tts rate <n>");
                    break;
                }
                // SetSetting owns the parse + clamp; garbage leaves the value as-is.
                _core.Config.SetSetting("ttsrate", parts[1], showException: false);
                Echo($"[tts] rate: {FormatRate(_core.Config.TtsRate)}. Applies from the next spoken line; persists when settings are saved.");
                break;
            }

            case "volume":
            case "vol":
            {
                if (parts.Length < 2)
                {
                    Echo($"[tts] volume: {_core.Config.TtsVolume}% (0–100). Usage: #tts volume <n>");
                    break;
                }
                _core.Config.SetSetting("ttsvolume", parts[1], showException: false);
                Echo($"[tts] volume: {_core.Config.TtsVolume}%. Applies from the next spoken line; persists when settings are saved.");
                break;
            }

            case "status":
            {
                Echo($"[tts] voice dir: {voiceDir}");
                int n = 0;
                foreach (var v in Services.VoiceCatalog.All)
                    if (Services.VoiceInstaller.IsInstalled(System.IO.Path.Combine(voiceDir, v.Id)))
                    { Echo($"  installed: {v.DisplayName}"); n++; }
                if (n == 0) Echo("  no voices installed — run #tts install");
                {
                    var (be, nm) = Services.TtsVoiceSetting.Parse(_core.Config.TtsVoice);
                    Echo(nm.Length == 0
                        ? "  voice: first installed Piper voice"
                        : $"  voice: {nm} ({(be == Services.TtsVoiceSetting.PiperBackend ? "Piper" : "system")})");
                }
                Echo($"  read-aloud: {(_core.Config.TtsRead ? "on" : "off")}; " +
                     $"streams: {_core.Config.TtsReadStreamsRaw}");
                if (!string.IsNullOrEmpty(_core.Config.TtsStreamPriorityRaw))
                    Echo($"  priorities: {_core.Config.TtsStreamPriorityRaw} (see #tts priority)");
                Echo($"  rate: {FormatRate(_core.Config.TtsRate)}; volume: {_core.Config.TtsVolume}%");
                break;
            }

            default:
                Echo("Usage: #tts install [voice] | use <voice> | voices | read [on|off|<stream>] | mute <stream> | priority [<stream> <low|normal|high|default>] | rate <n> | volume <n> | stop | status");
                break;
        }
    }

    /// <summary>One-time advisory the first time skill-history recording is
    /// active for this profile: what's recorded, where it lives, how to turn
    /// it off. Three-way: Keep enabled / Turn off (both persist
    /// <c>analyticsnoticeshown</c>) / Esc = decide later (asks again next
    /// connect). Recording is already on while the dialog shows — local-only
    /// data, so nothing leaves the machine either way.</summary>
    private void MaybeShowAnalyticsNotice()
    {
        if (_core?.SkillHistory is not { } hist) return;
        if (_core.Config.AnalyticsNoticeShown || !_core.Config.Analytics) return;

        Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
        {
            var owner = Avalonia.Application.Current?.ApplicationLifetime is
                Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d
                ? d.MainWindow : null;
            if (owner is null) return;

            var dlg = new Views.ConfirmDialog(
                "Skill history recording",
                "Genie now records your character's skill history locally, powering the new\n" +
                "Analytics window (Window → Analytics): XP/hour, skill-gain curves, and\n" +
                "session summaries.\n\n" +
                $"The data is your own character's skill table and nothing else. It is stored\n" +
                $"only on this computer, under:\n  {hist.Directory}\n" +
                "and is never uploaded.\n\n" +
                "Change this anytime: #config analytics off, or the Record toggle in the\n" +
                "Analytics panel.",
                "Keep enabled", "Turn off", "Decide later");
            var choice = await dlg.ShowDialog<bool?>(owner);
            if (choice is null) return;               // ask again next connect
            if (choice == false)
                _core.Config.SetSetting("analytics", "False", showException: false);
            _core.Config.SetSetting("analyticsnoticeshown", "True", showException: false);
            _core.Config.Save();
        });
    }

    /// <summary>Map a stream to its read-aloud urgency — user overrides from
    /// <c>#tts priority</c> first, else the classic defaults (whispers/death
    /// barge in; the chatty/background streams stay Low so they yield).
    /// The map lives in <see cref="Genie.Core.Config.GenieConfig.TtsUrgencyFor"/>;
    /// the enums share numeric values so the cast is exact.</summary>
    private Services.TtsPriority TtsPriorityFor(string stream) =>
        _core is null
            ? Services.TtsPriority.Normal
            : (Services.TtsPriority)(int)_core.Config.TtsUrgencyFor(stream);

    private static SortedSet<string> SplitStreams(string csv) =>
        new(csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
               .Select(s => s.ToLowerInvariant()));

    /// <summary>Rate as typed/stored ("1", "1.25") — invariant dot decimal, no
    /// trailing zeros — so the echo matches what #config ttsrate round-trips.</summary>
    private static string FormatRate(double rate) =>
        rate.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>One-time wiring of the persistent core to the App: VM attaches,
    /// observable subscriptions, #-command handlers, link/sound handlers, plugin
    /// discovery, and the script tick pump. Runs exactly once per app session — the
    /// core and its relay observables persist across reconnect, so these
    /// subscriptions are taken once and never re-taken (re-taking would duplicate
    /// every handler). Per-connect work lives in <see cref="ConnectAsync"/>.</summary>
    private void WireCore()
    {
        if (_core is null) return;   // assigned by EnsureCoreBuilt immediately before this call

        // Mute checkbox ⇄ config. Seed from the freshly built core's config,
        // then track every later write — `#config muted`, settings.cfg loads at
        // connect, `#config reload` — all of which land via SetSetting and fire
        // ConfigChanged(Muted). SetSetting can run off the UI thread (scripts),
        // so marshal the property write.
        IsMuted = !_core.Config.PlaySounds;
        _core.Config.ConfigChanged += field =>
        {
            if (field == Genie.Core.Config.ConfigFieldUpdated.Muted)
                Avalonia.Threading.Dispatcher.UIThread.Post(
                    () => IsMuted = !(_core?.Config.PlaySounds ?? true));
        };

        // Master-toggle checkboxes ⇄ config, same pattern as the mute checkbox:
        // seed from the core's config, then follow every later write —
        // `#config gags off`, settings.cfg loads, profile switches.
        SyncMasterTogglesFromConfig();
        _core.Config.ConfigChanged += field =>
        {
            if (field is Genie.Core.Config.ConfigFieldUpdated.MasterToggles
                      or Genie.Core.Config.ConfigFieldUpdated.ImagesEnabled)
                Avalonia.Threading.Dispatcher.UIThread.Post(SyncMasterTogglesFromConfig);
        };

        // Auto Log checkbox ⇄ config — and the live mid-session start/stop.
        // This also covers the settings.cfg load during connect: ConnectAsync
        // starts the logger from the pre-load config value, and if the loaded
        // file disagrees this handler corrects it right after.
        SyncAutoLogFromConfig();
        _core.Config.ConfigChanged += field =>
        {
            if (field == Genie.Core.Config.ConfigFieldUpdated.Autolog)
                Avalonia.Threading.Dispatcher.UIThread.Post(SyncAutoLogFromConfig);
        };

        // Align Input ⇄ config (`sizeinputtogame`), same seed-then-follow shape.
        SyncAlignInputFromConfig();
        _core.Config.ConfigChanged += field =>
        {
            if (field == Genie.Core.Config.ConfigFieldUpdated.SizeInputToGame)
                Avalonia.Threading.Dispatcher.UIThread.Post(SyncAlignInputFromConfig);
        };

        // Owned-Lich debug-log mirror ⇄ `#config lichdebug` (start/stop mid-session).
        _core.Config.ConfigChanged += field =>
        {
            if (field == Genie.Core.Config.ConfigFieldUpdated.LichDebug)
                Avalonia.Threading.Dispatcher.UIThread.Post(SyncOwnedLichDebugTail);
        };

        // Guild for the title bar — fires when the player runs `info`. DR has
        // no structured guild tag, so we parse it from the info output.
        _core.GameEvents.OfType<GuildEvent>()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(e => CharacterGuild = e.Guild);

        // Character name discovered mid-session (Lich attach ident, issue
        // #127). A Lich quick-connect carries no name, so ConnectionStatus was
        // built from an empty identity and the guild suffix read as the name.
        // Adopt the discovered name into the status line and the remembered
        // config (so Reconnect and the Connect dialog keep it) — but never
        // override a name the user supplied.
        _core.GameEvents.OfType<Genie.Core.Events.CharacterNameEvent>()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(e =>
            {
                if (string.IsNullOrWhiteSpace(e.Name)) return;
                if (!string.IsNullOrWhiteSpace(LastConnectionConfig?.CharacterName)) return;
                if (LastConnectionConfig is not null)
                    LastConnectionConfig = LastConnectionConfig with { CharacterName = e.Name };
                if (IsConnected)
                    ConnectionStatus = $"Connected — {Genie.Core.Profiles.CharacterIdentity.Format(e.Name, LastConnectionConfig?.AccountName ?? "")}";
            });

        // Report XML Gap: when the parser meets an element it doesn't consume
        // (UnknownTagEvent), offer a one-click, human-in-the-loop report. The
        // draft is redacted (policy gate G2) and only a browser prefill URL is
        // produced — nothing is posted automatically. One prompt per tag type
        // per session so a routine gap doesn't nag.
        _core.GameEvents.OfType<UnknownTagEvent>()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(e =>
            {
                if (string.IsNullOrWhiteSpace(e.TagName)) return;
                if (!_reportedGapTags.Add(e.TagName)) return;
                try
                {
                    var fate  = Genie.Core.Parser.DrXmlParser.ClassifyTag(e.TagName);
                    var draft = Genie.Core.Diagnostics.XmlGapReport.Build(
                        e.TagName, fate, e.RawXml ?? "", BuildXmlGapContext($"live element <{e.TagName}>"));
                    _pendingXmlGapDraft = draft;
                    XmlGapNotice = $"Genie received an unrecognized game element: <{e.TagName}>. Help improve the parser — report it?";
                }
                catch (Exception ex) { ErrorLog.Log("XmlGapReport", ex); }
            });

        // Same flow for an injuries-dialog region the panel has no cell for
        // (e.g. tail): the reading would otherwise vanish silently.
        _core.GameEvents.OfType<UnknownInjuryRegionEvent>()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(e =>
            {
                if (string.IsNullOrWhiteSpace(e.Area)) return;
                if (!_reportedGapTags.Add("injuries:" + e.Area)) return;
                try
                {
                    _pendingXmlGapDraft = Genie.Core.Diagnostics.XmlGapReport.BuildInjuryRegion(
                        e.Area, e.ImageName, e.RawXml, BuildXmlGapContext($"injuries dialog region {e.Area}"));
                    XmlGapNotice = $"Genie received an injuries region it can't display: {e.Area}. Help improve the parser — report it?";
                }
                catch (Exception ex) { ErrorLog.Log("XmlGapReport", ex); }
            });

        _core.ConnectionState.ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(e =>
            {
                IsConnected      = e.Kind == ConnectionEventKind.Connected;
                ConnectionStatus = e.Kind switch
                {
                    ConnectionEventKind.Connected    => $"Connected — {Genie.Core.Profiles.CharacterIdentity.Format(LastConnectionConfig?.CharacterName ?? "", LastConnectionConfig?.AccountName ?? "")}",
                    ConnectionEventKind.Error        => FailedStatus,
                    ConnectionEventKind.Reconnecting => $"{ReconnectingStatus} (attempt {e.Attempt})…",
                    _                                 => e.Kind.ToString(),
                };

                // Surface the FULL reason in the Game window. A drop AFTER we were
                // connected (server idle-out, dead link, watchdog trip) is a
                // "Connection lost"; an Error before we ever connected is a failed
                // login — GameConnection carries the actionable detail either way
                // (bad password / PROBLEM 1-4 / TLS / timeout). Before #87 the
                // lost-link case printed nothing at all.
                if (e.Kind == ConnectionEventKind.Error)
                {
                    if (_wasConnected)
                        GameText.AddSystemLine($"⚠ Connection lost: {e.Message}");
                    else
                        ReportConnectionFailure(e.Message);
                    _dropWasError  = true;   // unexpected dead link → eligible to auto-reconnect
                    _lastDropReason = e.Message;   // shown in the #114 disconnect popup if the session ends
                }

                // On connect, announce the login transport (TLS vs plaintext),
                // drive the status-bar padlock, and reset reconnect bookkeeping.
                // Cleared on disconnect/error.
                if (e.Kind == ConnectionEventKind.Connected)
                {
                    _oldLinkClosing = false;   // the old link's close can't still be on its way
                    ReportConnectionTransport(e.Message);
                    OnConnectionEstablished();
                    MaybeShowAnalyticsNotice();
                }
                else if (e.Kind is ConnectionEventKind.Disconnected or ConnectionEventKind.Error)
                {
                    ConnectionSecurity    = "";
                    ConnectionSecurityTip = "";
                }

                // Only an UNEXPECTED dead link auto-reconnects. The transport raises
                // Error (read failure / keepalive trip / activity watchdog) before
                // the paired Disconnected; a clean server-initiated close — DR
                // idle-kick, boot, server `exit`/`quit` — arrives as a bare
                // Disconnected with no Error. A deliberate server close must NOT
                // auto-reconnect (the user is idle/away; no resume-while-away).
                // Network drops still recover via the bounded ladder. Runs before
                // the session-ended notice below so _reconnectAt reflects this drop.
                if (_dropWasError && e.Kind is ConnectionEventKind.Disconnected or ConnectionEventKind.Error)
                    MaybeArmAutoReconnect();

                // Session has truly ended — a Disconnected with no reconnect armed
                // (clean close / manual disconnect / server exit / a dead link that
                // won't recover or whose ladder gave up). Genie 4 parity (#114):
                // always emit a timestamped "disconnected" marker in the Game
                // window, and — unless the user turned it off — pop a modal notice
                // so leaving the game is unmissable. Suppressed while reconnecting
                // (a future Connected will resume the session).
                // Not when it's the old link closing for a new connect (character
                // switch, #connect over an open session): Genie 4 showed nothing
                // then, and the new login is already under way. That one event is
                // taken here; any later Disconnected is a session ending.
                if (e.Kind == ConnectionEventKind.Disconnected && !TakeOldLinkClosing()
                    && _reconnectAt is null)
                    AnnounceSessionEnded(_lastDropReason);

                // Close any in-flight analyst capture when the session ends, so
                // its meta sidecar is written rather than left dangling.
                if (e.Kind is ConnectionEventKind.Disconnected or ConnectionEventKind.Error
                    && IsCapturing)
                    StopCapture("disconnected");
            });

        // Expose the persistent engines to the renderer once (rule reload itself
        // is per-connect — LoadSavedConfiguration runs in ConnectAsync). The engines
        // persist, so the renderer holds them for the whole session.
        UserHighlights.Engine  = _core.Highlights;
        Highlighting.DefaultHighlights.PresetEngine = _core.Presets;      // preset colours (#19)
        // Repaint everything that paints from presets when one changes — a typed
        // #preset included, as in Genie 4 (#406 review). Coalesced: a profile load
        // applies every preset in a row, possibly off the UI thread.
        _core.Presets.Changed += OnPresetEngineChanged;
        // Display Settings / theme editor / theme apply edit the echo presets
        // through this (public #406) — the preset stays the one source.
        PresetColors = new Settings.PresetColorStore(_core.Presets, _configDir,
            () => IsConnected ? GetProfileConfigDir(ConnectedProfile) : null,
            warn: msg => GameText.AddSystemLine(msg));
        Themes.Presets = PresetColors;
        Mapper.PresetStore = PresetColors;   // the map's automapper.* presets (#406)
        Controls.PresetChrome.Store = PresetColors;    // ui.* chrome presets (#406)
        Highlighting.UserHighlights.NotifyRulesChanged();
        Highlighting.DefaultHighlights.NameEngine   = _core.NameHighlights; // name colours (#154)

        // ── Performance / safety ──────────────────────────────────────────────
        // Push the user's current safety choices onto the engines (defaults ON).
        // The overlay attach + metrics handoff is per-connect (Perf.Detach() runs
        // on disconnect), so it lives in ConnectAsync; only the once-per-session
        // sinks are wired here.
        _core.Triggers.SafetyEnabled    = TriggersSafety;
        _core.Highlights.SafetyEnabled  = HighlightsSafety;
        _core.Substitutes.SafetyEnabled = SubstitutesSafety;
        _core.Gags.SafetyEnabled        = GagsSafety;
        // JS overlay: time the .js line-dispatch into the JavaScript stage, and
        // feed the running-.js list. Record() no-ops when the overlay is hidden.
        _core.Scripts.JsDispatchMsSink = ms =>
            _core.Metrics.Record(Genie.Core.Diagnostics.PipelineStage.JavaScript, ms);
        Perf.JsStatsProvider = () => _core.Scripts.JsRunningStats();

        // SimuCoins (#328) gets its credentials from here rather than keeping its
        // own account file the way the Genie 4 plugin did — these are the same
        // play.net credentials the profile store already holds. Core can't reach
        // ProfileStore (it lives in the app layer), so the provider is injected.
        if (_core.Scripts.Extensions.Extensions
                .OfType<Genie.Core.Extensions.Builtin.SimuCoins.SimuCoinsExtension>()
                .FirstOrDefault() is { } simuCoins)
        {
            simuCoins.AccountProvider = all =>
            {
                // A password is only usable if one was actually saved; profiles that
                // prompt for it every time have nothing to hand over.
                var usable = (all
                        ? Profiles.Profiles.AsEnumerable()
                        : ConnectedProfile is { } cp ? new[] { cp } : Array.Empty<ConnectionProfile>())
                    .Where(p => !string.IsNullOrWhiteSpace(p.AccountName)
                             && !string.IsNullOrWhiteSpace(p.EncryptedPassword));

                // One account commonly has a profile per character, so /sca would
                // otherwise sign in to the same account several times over.
                return usable
                    .GroupBy(p => p.AccountName, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First())
                    .Select(p => new Genie.Core.Extensions.Builtin.SimuCoins.SimuCoinsAccount(
                        p.AccountName, Profiles.GetPassword(p)))
                    .Where(a => !string.IsNullOrEmpty(a.Password))
                    .ToList();
            };
        }

        // Wire <d cmd="..."> link clicks to the command pipeline so they
        // behave like the user typed the command. Mirror the ShowLinks
        // config gate so users can opt out of clickable styling entirely.
        // Pass the display text as echoOverride so the Game window shows
        // "get a tapered cutlass" (readable) instead of the raw cmd
        // "get #49489411 in #49489410" (item exist-IDs).
        Highlighting.DefaultHighlights.OnLinkClicked = (cmd, displayText) =>
            _core?.ProcessInput(cmd, echoOverride: BuildLinkEcho(cmd, displayText));
        // LinksEnabled is refreshed per connect in ConnectAsync (ShowLinks can
        // change between sessions via #config).

        // External URL hyperlinks (<a href='URL'>) — DR emits these in the
        // news/login resources block (Simucoin Store, Elanthipedia, etc.).
        // Hand them off to the OS shell so the user's default browser opens
        // the URL. UseShellExecute=true is required by .NET for URL strings
        // (the runtime won't launch them as raw filenames).
        Highlighting.DefaultHighlights.OnUrlClicked = async url =>
        {
            if (string.IsNullOrWhiteSpace(url)) return;

            // WebLinkSafety (Genie 4 parity + anti-phishing): confirm before
            // opening an external URL, showing the FULL destination so a
            // disguised link can't smuggle the user somewhere unexpected. Only
            // real http(s) links reach here — game-command links (<d cmd>) are
            // dispatched separately and are never affected.
            if (_core?.Config.WebLinkSafety == true)
            {
                var owner = (Avalonia.Application.Current?.ApplicationLifetime
                                as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
                if (owner is not null)
                {
                    var ok = await new Views.ConfirmDialog(
                        "Open external link?",
                        $"This will open the following address in your web browser:\n\n{url}\n\nOnly continue if you trust it.")
                        .ShowDialog<bool>(owner);
                    if (!ok) return;
                }
            }

            try
            {
                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                ErrorLog.Log("OnUrlClicked", ex);
            }
        };

        // Highlight SFX → route through GenieCore.PlaySound (gate + resolve),
        // which raises SoundRequested for the audio backend below.
        Highlighting.DefaultHighlights.OnHighlightSound = name => _core?.PlaySound(name);

        // Per-highlight speak → route through GenieCore.Speak as urgent, so a
        // speak-flagged highlight barges in over ordinary stream read-aloud.
        Highlighting.DefaultHighlights.OnHighlightSpeak = text => _core?.Speak(text, urgent: true);

        // SFX backend: play gate-passed absolute paths from trigger/highlight
        // sounds and #play.
        _core.SoundRequested += path => _audio.Play(path);

        // Genie 4 `@` / `\x` command-bar directives (#348). Core decides a line
        // belongs in the input rather than the game; the view owns the TextBox
        // and the caret, so the write hops through the hook MainWindow sets.
        _core.CommandBarRequested += d =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                WriteCommandBar?.Invoke(d.Text, d.CaretIndex, d.ClearFirst);
                // A line a program wrote isn't typed, even after the player
                // presses Enter on it: it can't set a player-only #config key.
                Command.MarkWrittenByProgram();
            });

        // DR's disconnect verbs (the login banner says "Type QUIT or EXIT!"): a
        // server close that follows a deliberate quit/exit ends the session on
        // purpose, so it must NOT auto-reconnect. Checked on every command written
        // to the game, whatever sent it (typed, alias, trigger, script put/send,
        // JS genie.put), as Genie 4 did in Game.SendText (#419). It holds until the
        // next connect, as in Genie 4.
        _core.SentCommands.Subscribe(NoteCommandSentToGame);

        // #beep / #bell → system alert bell (already PlaySounds-gated in Core).
        _core.BeepRequested += () => _audio.Beep();

        // TTS backend: synthesize + speak text from #speak (off-thread, lazy
        // engine init). Voice dir is read live (via the provider) so a runtime
        // #config ttsvoicedir applies without reconnecting; status messages are
        // marshaled to the UI thread and shown as system lines.
        _tts = new Services.TtsService(
            () => _core.Config.TtsVoiceDir,
            () => _core.Config.TtsVoice,
            msg => Avalonia.Threading.Dispatcher.UIThread.Post(() => GameText.AddSystemLine(msg)),
            rateProvider: () => (float)_core.Config.TtsRate,
            volumeProvider: () => _core.Config.TtsVolume / 100f);
        _core.SpeakRequested += (text, urgent) =>
            _tts.Speak(text, urgent ? Services.TtsPriority.High : Services.TtsPriority.Normal);

        // #tts install / voices / status — manage downloadable voices. Marshaled:
        // the handler mutates GameText and writes Config, and with the game
        // thread on (#251) the event fires on the loop, not the UI thread.
        _core.TtsCommandRequested += args =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => HandleTtsCommand(args));

        // Per-stream read-aloud (off by default): auto-speak text on enabled
        // streams. Config is read live so #tts read/mute applies immediately.
        // Enqueue is thread-safe, so no UI marshaling — keep it off the UI thread.
        _core.GameEvents
            .OfType<Genie.Core.Events.TextEvent>()
            .Subscribe(e =>
            {
                if (_tts is null || string.IsNullOrWhiteSpace(e.Text)) return;
                if (_core.Config.TtsReadsStream(e.Stream))
                    _tts.Speak(e.Text, TtsPriorityFor(e.Stream));
            });

        // GameText filters lines based on the user's per-tag visibility
        // toggles (Window → Game Window) — supply Display so it can read
        // ShowGameText / ShowEchoText / ShowScriptText at subscription time.
        GameText.DisplaySettings = Display;
        GameText.DeliverShunt    = DeliverShunt;   // #shunt targets (public #248)
        GameText.Attach(_core);

        // Analytics panel — reads the skill-history store; re-hooks to the
        // per-connection recorder on each Connected event internally.
        Analytics.Attach(_core);
        // AutoLog start is per-connect (uses the login character/game) — see ConnectAsync.

        Vitals.Attach(_core);
        Room.Attach(_core);
        Inventory.Attach(_core);
        Mapper.Attach(_core);
        StreamTabs.Attach(_core, GameText, IsStreamPanelVisible, WindowSettings);
        Experience.Attach(_core);
        ActiveSpells.Attach(_core);
        TimeTracker.Attach(_core);
        InventoryView.Attach(_core);
        // /iv open, /iv search, and scan completion pop the Inventory View
        // window (the VM raises this on the UI thread).
        InventoryView.OpenRequested += () =>
        {
            if (DockFactory is not GenieDockFactory ivFactory) return;
            ivFactory.SetToolVisibility("inventory-view", true);
            InventoryViewVisible = true;
        };
        Scripts.Attach(_core);
        Scene.Attach(_core);
        IconBar.Attach(_core);
        Mobs.Attach(_core);
        Players.Attach(_core);
        Objects.Attach(_core);
        RawXml.Attach(_core);
        Injuries.Attach(_core);
        Healing.Attach(_core);
        AttachServerDialogs(_core);
        AttachPluginWindows(_core);

        // Load external plugin DLLs from {AppData}/Genie5/Plugins (the builtin
        // Experience plugin is already registered in GenieCore's ctor), then
        // populate the Plugins menu.
        _core.Plugins.DiscoverAndLoad(_pluginsDir);
        RefreshPluginList();
        ScriptBar.Attach(_core);

        // Analyst Capture: when a recipe's `.cmd` finishes, close the capture it
        // opened so the meta/timings land without the user clicking Stop. Manual
        // captures (no _activeCaptureScript) are unaffected — they stop on demand.
        Observable.FromEvent<Action<string>, string>(
                h => _core.Scripts.ScriptFinished += h,
                h => _core.Scripts.ScriptFinished -= h)
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(name =>
            {
                if (IsCapturing && _activeCaptureScript is { } s &&
                    string.Equals(s, name, StringComparison.OrdinalIgnoreCase))
                    StopCapture("recipe complete");
            });

        // Edit-in-editor requests come from three places, all routed to the
        // same handler: the Script Bar's pencil button (per-running-script),
        // the Script Manager, and the `#edit <name>` meta-command (from the
        // command bar). All open the built-in script editor, or the external
        // editor ladder with `#config externaleditor on` (public #243) — the
        // App owns that choice, so every source fans in here.
        ScriptBar.EditScript          += OpenScriptInEditor;
        Scripts.EditScriptRequested   += OpenScriptInEditor;
        // Exact-path variant for subfolder scripts / running rows — the
        // name-based OpenScriptInEditor rejects path separators by design.
        Scripts.EditFileRequested     += path => OpenScriptPath(path, "ScriptManager.EditFile");
        // "Edit in external editor" always takes the external ladder,
        // whatever #config externaleditor says.
        Scripts.EditExternalRequested += path =>
        {
            try
            {
                var used = LaunchExternalEditor(path);
                GameText.AddSystemLine($"[editor] opened '{Path.GetFileName(path)}' in {used}");
            }
            catch (Exception ex)
            {
                ErrorLog.Log("ScriptManager.EditExternal", ex);
                GameText.AddSystemLine($"[editor] failed to open '{path}': {ex.Message}");
            }
        };
        _core.EditScriptRequested     += name =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => OpenScriptInEditor(name));

        // Script Manager panel: folder-open reuses the menu command's logic
        // (issue #37 pathing); #script explorer opens/reveals the panel — the
        // typed equivalent of Window → Script Manager (Genie 4 parity).
        Scripts.OpenFolderRequested   += () => OpenScriptsFolderCommand.Execute().Subscribe();

        // Editor strip at the bottom of the panel: shows which rung of the
        // LaunchExternalEditor ladder Edit will use, and lets the user set /
        // clear the Display-settings override (the same value the Display
        // Settings dialog's text box edits).
        Scripts.ResolveEditorDescription = () =>
        {
            if (!string.IsNullOrWhiteSpace(Display.EditorPath))
                return Display.EditorPath;
            if (!string.IsNullOrWhiteSpace(_core?.Config?.Editor))
                return $"{_core!.Config.Editor}  (#config editor)";
            return OperatingSystem.IsWindows() ? "OS default (notepad)" : "OS default";
        };
        Scripts.EditorPathChanged = path =>
        {
            Display.EditorPath = path ?? string.Empty;
            try { Display.Save(_displayPath); }
            catch (Exception ex) { ErrorLog.Log("ScriptManager.SetEditor", ex); }
        };
        Scripts.RefreshEditorDisplay();
        _core.ScriptExplorerRequested += () =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (DockFactory is GenieDockFactory factory &&
                    !factory.IsToolVisible("scripts"))
                {
                    // Same float preference as Scripts → Script Manager — this
                    // is documented as the typed equivalent of that menu item,
                    // so the two must not place the panel differently (#359).
                    if (factory.PrefersFloatingReopen("scripts"))
                        factory.ShowToolFloating("scripts");
                    else
                        factory.SetToolVisibility("scripts", true);
                    ScriptsVisible = true;
                }
            });

        // #statusbar / #status [N] {text} — scripts write progress to the ten
        // positional slots under the vitals Status Bar (#111; moved off the
        // Script Bar so the text survives with no script running). Raised on
        // the engine thread; marshal to the UI thread before touching
        // reactive state.
        _core.StatusBarRequested      += (text, index) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => StatusSlots.SetStatus(index, text));

        // (The script tick pump — #61 — is wired at the end of WireCore so it runs
        // for the core's whole life, including while disconnected, for offline
        // scripts; #88.)

        // #layout … from the command bar — dock + store work happens on the
        // UI thread.
        _core.LayoutCommandRequested  += args =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => HandleLayoutCommand(args));

        // #plugin … — load/unload/enable/disable from the command bar.
        _core.PluginCommandRequested  += args =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => HandlePluginCommand(args));

        // #config / #set / #setting / #settings — open the Configuration dialog
        // (bare), or operate on settings.cfg: get/set a key, save, load, edit,
        // list. UI-thread-bound because the dialog handler executes via
        // ReactiveCommand and the editor launch touches process state.
        // ConfigCommandIssued says whether the player typed the command; by the
        // time the posted handler runs that is no longer known, so it travels
        // with it (_configCommandTyped).
        _core.ConfigCommandIssued     += (args, typed) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                _configCommandTyped = typed;
                try { HandleConfigCommand(args); }
                finally { _configCommandTyped = true; }
            });

        // Always-on-top lives in display.json (applies at app launch, before any
        // core exists) with settings.cfg's Genie 4 `alwaysontop` key as a live
        // alias: #config alwaysontop on|off / #config load land here and drive
        // the same Display flag the window's Topmost is bound to. The menu
        // toggle writes both stores, so this only fires on a genuine change.
        _core.Config.ConfigChanged += field =>
        {
            if (field != Genie.Core.Config.ConfigFieldUpdated.AlwaysOnTop) return;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (_core is null || Display.AlwaysOnTop == _core.Config.AlwaysOnTop) return;
                Display.AlwaysOnTop = _core.Config.AlwaysOnTop;
                Display.Save(_displayPath);
                GameText.AddSystemLine($"[layout] always on top {(Display.AlwaysOnTop ? "on" : "off")}");
            });
        };
        // The ctor's settings.cfg load ran before this subscription, so a stale
        // file value can't undo a toggle made while the core didn't exist yet —
        // display.json is the authority: push it into the live config so
        // #config alwaysontop / #config list report what the window is doing.
        _core.Config.AlwaysOnTop = Display.AlwaysOnTop;

        // "Always show scrollbars" (public #365) — the same two-store shape as
        // always-on-top: display.json is the authority and applies it; the
        // settings.cfg key is the #config alias.
        _core.Config.ConfigChanged += field =>
        {
            if (field != Genie.Core.Config.ConfigFieldUpdated.AlwaysShowScrollbars) return;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (_core is null || Display.AlwaysShowScrollbars == _core.Config.AlwaysShowScrollbars) return;
                Display.AlwaysShowScrollbars = _core.Config.AlwaysShowScrollbars;
                Display.Save(_displayPath);
                GameText.AddSystemLine($"[display] always show scrollbars {(Display.AlwaysShowScrollbars ? "on" : "off")}");
            });
        };
        _core.Config.AlwaysShowScrollbars = Display.AlwaysShowScrollbars;

        // Disconnect popup (public #555) — the same two-store shape: display.json
        // (Layout ▸ Disconnect Popup) is the authority, settings.cfg's
        // `disconnectpopup` is the #config alias a script can set.
        _core.Config.ConfigChanged += field =>
        {
            if (field != Genie.Core.Config.ConfigFieldUpdated.DisconnectPopup) return;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (_core is null || Display.ShowDisconnectPopup == _core.Config.DisconnectPopup) return;
                Display.ShowDisconnectPopup = _core.Config.DisconnectPopup;
                Display.Save(_displayPath);
                GameText.AddSystemLine($"[layout] disconnect popup {(Display.ShowDisconnectPopup ? "on" : "off")}");
            });
        };
        _core.Config.DisconnectPopup = Display.ShowDisconnectPopup;

        // #goto / #go2 … from the command bar or a script — resolve the room
        // against the active zone and start an attended walk. UI-thread-bound
        // because it touches the mapper VM + AutoWalk timer state.
        _core.MapperGotoRequested     += args =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => Mapper.GotoByName(args));

        // #mapper save/load/clear/zone/color/allowdupes/record (#146) — reset is
        // handled in Core; the rest touch the mapper VM (zone files, canvas
        // colours), so run on the UI thread.
        _core.MapperCommandRequested  += args =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => HandleMapperCommand(args));

        // #connect / #reconnect / #lichconnect from the command bar or a script —
        // resolve to a config (reconnect-last / saved profile / explicit creds)
        // and drive the connection. UI-thread-bound because it touches the
        // connection lifecycle. The cold-start path (no live core) routes the
        // same request through TryHandleColdConnect in SendCommand.
        _core.ConnectRequested        += req =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = HandleConnectRequest(req));

        // Mapper Edit-Exit requests — user right-clicks a map node, picks
        // "Edit Exit ▶ {verb}". MapperViewModel raises the event, we open
        // the dialog, and on save we ask the mapper to persist the zone.
        Mapper.EditExitRequested += (node, exit) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
            {
                var fromTitle = node.Title;
                var toTitle   = exit.DestinationId.HasValue
                                && _core.AutoMapper.ActiveZone.Nodes.TryGetValue(exit.DestinationId.Value, out var toNode)
                    ? toNode.Title
                    : "(unknown)";
                var editVm = new EditExitViewModel(exit, fromTitle, toTitle);
                var ok = await ShowEditExitDialog.Handle(editVm);
                if (ok) Mapper.SaveCurrentZone();
            });

        // Mapper "Link to…": the target room was picked — ask for the command(s),
        // then create the link. The zone stays unsaved until the user saves.
        Mapper.LinkRoomsRequested += (from, to) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
            {
                var dlg = new LinkRoomsViewModel($"#{from.Id}  {from.Title}", $"#{to.Id}  {to.Title}");
                if (await ShowLinkRoomsDialog.Handle(dlg))
                    Mapper.ApplyLink(from, to, dlg.Verb, dlg.AddReturn, dlg.ReturnVerb);
                else
                    Mapper.BeginLinkCommand.Execute(null).Subscribe();
            });

        // ── Container noun map: harvest <container target='#NNNN' title='…'/>
        // events into a per-session dict so BuildLinkEcho can substitute
        // container IDs in click-echoes ("get a cutlass in My Backpack"
        // rather than "get a cutlass in #37666728"). Subscription doesn't
        // need to marshal to the UI thread — the dict is concurrent-safe
        // and only read inside OnLinkClicked (which can run on any thread).
        // ── DR container windows (#336): <inv id='stow'> items arrive on the
        // container's own stream; route them to a window titled by DR, created
        // hidden, emptied on <clearContainer>. UI-thread bound (dock mutation).
        var containers = new ContainerWindowRouter(
            name => ((GenieDockFactory)DockFactory!).GetOrCreateContainerWindow(name),
            name => (DockFactory as GenieDockFactory)?.TryGetPluginWindow(name));
        _core.GameEvents
            .Where(e => e is ContainerEvent or ContainerClearEvent
                        || e is TextEvent t && ContainerStreams.IdOf(t.Stream) is not null)
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(e =>
            {
                if (DockFactory is not GenieDockFactory) return;
                switch (e)
                {
                    case ContainerEvent c:      containers.OnContainer(c); break;
                    case ContainerClearEvent x: containers.OnClear(x);     break;
                    case TextEvent t:           containers.OnText(t);      break;
                }
            });

        _core.GameEvents
            .OfType<ContainerEvent>()
            .Subscribe(e =>
            {
                if (string.IsNullOrEmpty(e.TargetId)) return;
                if (string.IsNullOrEmpty(e.Title))
                    _containerNouns.TryRemove(e.TargetId, out _);
                else
                    _containerNouns[e.TargetId] = e.Title;
            });

        // Surface timed connect-progress (TLS attempt, per-SGE-step timings,
        // fallback, game-server connect) into the game window so a stall can be
        // pinned to an exact step. Marshalled to the UI thread (fires from the
        // connection's background task). ConnectionVerboseDiag (the #config
        // conndebug gate) is refreshed per connect in ConnectAsync.
        _core.ConnectionDiag = msg =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => GameText.AddSystemLine(msg));

        // The script tick pump must run for the core's whole life — including while
        // disconnected — so offline scripts' time-based unblocks (PAUSE/delay/
        // WAITFOR) still fire (issue #88). With the #251 game thread on (the
        // default), GenieCore owns both the ScheduleTick wakeups and the 100ms
        // heartbeat ON its loop — wiring a DispatcherTimer here would drag the
        // tick back onto the UI thread. The legacy pump below is the `#config
        // gamethread off` escape-hatch path only.
        if (!_core.GameThreadEnabled)
        {
            _core.Scripts.ScheduleTick = delay =>
                Avalonia.Threading.DispatcherTimer.RunOnce(() => _core?.Scripts.Tick(), delay);
            _scriptHeartbeat ??= new Avalonia.Threading.DispatcherTimer
                { Interval = TimeSpan.FromMilliseconds(100) };
            _scriptHeartbeat.Tick -= OnScriptHeartbeat;
            _scriptHeartbeat.Tick += OnScriptHeartbeat;
            _scriptHeartbeat.Start();
        }

        // #251 watchdog: one game-loop item has been running > 5s — the pipeline
        // is wedged (pathological script statement) but the UI is alive. Say so,
        // and remind the user Esc/#stopall is queued and will land the moment the
        // wedge ends. Fires from a watchdog thread → marshal.
        _core.PipelineStalled += elapsed =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                GameText.AddSystemLine(
                    $"[genie] the game pipeline has been stuck in one operation for {(int)elapsed.TotalSeconds}s " +
                    "(a runaway script statement?). The app stays responsive; Esc / #stopall will take effect " +
                    "as soon as the operation ends."));
    }

    // ── Command-line startup connect ──────────────────────────────────────────

    private bool _startupConnectDone;

    /// <summary>
    /// Acts on <see cref="Startup"/> exactly once: resolves the launch flags
    /// (and/or named profile) into a <see cref="ConnectionConfig"/> and connects
    /// without showing the dialog. Called from the view after the window is
    /// shown. A no-op when there's nothing to connect to, or if an unknown
    /// profile name was supplied (surfaced via the title bar / error log).
    /// </summary>
    public async Task RunStartupConnectAsync()
    {
        if (_startupConnectDone) return;
        _startupConnectDone = true;

        if (Startup is null || !Startup.HasConnectIntent) { BuildCoreAtStart(); return; }

        try
        {
            var (cfg, profile) = ResolveStartupConfig(Startup);
            if (cfg is null) { BuildCoreAtStart(); return; }
            await ConnectAsync(cfg, profile);
        }
        catch (Exception ex)
        {
            ErrorLog.Log("RunStartupConnectAsync", ex);
        }
    }

    /// <summary>
    /// Turns launch flags into a connection. A named profile (if found) supplies
    /// the base config; explicit <c>--host</c>/<c>--port</c> override it. With no
    /// profile and no explicit mode, a bare host/port is treated as a headless Lich
    /// (direct SGE needs a password we never take from the command line).
    /// </summary>
    internal (ConnectionConfig? cfg, ConnectionProfile? profile) ResolveStartupConfig(StartupOptions o)
    {
        ConnectionProfile? profile = null;
        ConnectionConfig?  cfg     = null;

        if (!string.IsNullOrWhiteSpace(o.Profile))
        {
            profile = Profiles.Profiles.FirstOrDefault(p =>
                string.Equals(p.Name, o.Profile, StringComparison.OrdinalIgnoreCase));
            if (profile is null)
            {
                ReportStartupProblem($"Startup: no profile named '{o.Profile}'");
                ErrorLog.Log("ResolveStartupConfig",
                    new InvalidOperationException($"No profile named '{o.Profile}'"));
                // Fall through: an explicit --host can still drive the connect.
            }
            else
            {
                cfg = ConfigFromProfile(profile);
            }
        }

        // Determine the effective mode: explicit flag > profile's mode > Lich
        // (the only credential-free option valid for a CLI-supplied endpoint).
        var mode = o.Mode ?? cfg?.Mode ?? ConnectionMode.LichHeadless;

        // No profile resolved but a host was given → build a fresh config.
        if (cfg is null)
        {
            if (string.IsNullOrWhiteSpace(o.Host) && o.Port is null) return (null, null);
            cfg = new ConnectionConfig { Mode = mode };
        }

        // Lich proxy (--mode=proxy / genie4, or a Lich proxy profile): Genie logs in, so it
        // needs a profile with a saved password; host/port are the Lich end.
        if (mode == ConnectionMode.LichProxy)
        {
            // A --profile that doesn't exist keeps its own message (set above).
            if (profile is null && !string.IsNullOrWhiteSpace(o.Profile))
                return (null, null);
            if (!cfg.Mode.LogsInWithSge() || cfg.AccountPassword.Length == 0)
            {
                // Name what was actually asked for: the flag, or a profile
                // saved as a Lich proxy that has no password.
                ReportStartupProblem(o.Mode is null && profile is not null
                    ? $"Startup: profile '{profile.Name}' logs in with Genie and plays through Lich, " +
                      "so it needs a saved password"
                    : $"Startup: --mode={o.ModeText ?? "proxy"} is the Lich proxy, which logs in with Genie, so it " +
                      "needs --profile=NAME for a direct profile with a saved password. " +
                      "To attach to a headless Lich, use --mode=headless.");
                return (null, null);
            }
            // --mode=proxy / lichproxy used to attach to a headless Lich. A
            // shortcut that still names a port a Lich proxy doesn't listen on
            // (8000, not the instance's game port) is most likely one of those:
            // refuse it rather than send the login and game key there.
            var proxyPort = Genie.Core.Connection.LichGameProxy.ListenPort(cfg.GameCode);
            if (o.ModeChangedMeaning && o.Port is int givenPort && proxyPort > 0 && givenPort != proxyPort)
            {
                ReportStartupProblem(StartupModeChangedMessage(o.ModeText!, givenPort, proxyPort));
                return (null, null);
            }
            return (cfg with
            {
                Mode          = ConnectionMode.LichProxy,
                LichServerHost = string.IsNullOrWhiteSpace(o.Host) ? cfg.LichServerHost : o.Host!,
                LichServerPort = o.Port ?? cfg.LichServerPort,
            }, profile);
        }

        // Apply host/port overrides. For a headless Lich these are its endpoint; for
        // direct SGE they override the eaccess host/port (rarely needed, but
        // honored for symmetry).
        if (cfg.Mode == ConnectionMode.LichHeadless || mode == ConnectionMode.LichHeadless)
        {
            cfg = cfg with
            {
                Mode          = ConnectionMode.LichHeadless,
                LichHeadlessHost = string.IsNullOrWhiteSpace(o.Host) ? cfg.LichHeadlessHost : o.Host!,
                LichHeadlessPort = o.Port ?? cfg.LichHeadlessPort,
            };
        }
        else
        {
            cfg = cfg with
            {
                // --mode=direct on a Lich proxy profile logs in directly.
                Mode    = mode == ConnectionMode.DirectSGE ? ConnectionMode.DirectSGE : cfg.Mode,
                SgeHost = string.IsNullOrWhiteSpace(o.Host) ? cfg.SgeHost : o.Host!,
                SgePort = o.Port ?? cfg.SgePort,
            };
        }

        return (cfg, profile);
    }

    /// <summary>
    /// A launch flag that stops the startup connect: shown in the title bar
    /// (<see cref="ConnectionStatus"/>) and in the game window, where the player
    /// looks when a shortcut didn't connect.
    /// </summary>
    private void ReportStartupProblem(string message)
    {
        ConnectionStatus = message;
        GameText.AddSystemLine(message);
    }

    /// <summary>What a startup <c>--mode=proxy</c> / <c>--mode=lichproxy</c> with a
    /// headless-looking <c>--port</c> says instead of connecting.</summary>
    internal static string StartupModeChangedMessage(string modeText, int port, int proxyPort) =>
        $"Startup: not connecting. --mode={modeText} is the Lich proxy (Genie 4 style), which listens on the " +
        $"instance's game port ({proxyPort}), but --port is {port}. Before the modes took Lich's names, " +
        $"--mode={modeText} attached to a headless Lich: to do that, use --mode=headless. For a Lich proxy " +
        "on another port, use --mode=genie4.";

    /// <summary>Builds a ready-to-connect <see cref="ConnectionConfig"/> from a
    /// saved profile, decrypting the stored password for the SGE path.</summary>
    private ConnectionConfig ConfigFromProfile(ConnectionProfile p) =>
        p.Mode == ConnectionMode.LichHeadless
            ? new ConnectionConfig
              {
                  Mode          = ConnectionMode.LichHeadless,
                  LichHeadlessHost = string.IsNullOrWhiteSpace(p.Host) ? "127.0.0.1" : p.Host,
                  LichHeadlessPort = p.Port > 0 ? p.Port : 8000,
                  CharacterName = p.CharacterName,
                  GameCode      = string.IsNullOrWhiteSpace(p.GameCode) ? "DR" : p.GameCode,
                  FrontEndId    = p.FrontEndId,
              }
            : new ConnectionConfig
              {
                  // A Lich proxy profile logs in like a direct one; only where
                  // the key goes differs (127.0.0.1, the instance's game port).
                  Mode            = p.Mode == ConnectionMode.LichProxy
                                        ? ConnectionMode.LichProxy
                                        : ConnectionMode.DirectSGE,
                  SgeHost         = "eaccess.play.net",
                  SgePort         = 7900,
                  AccountName     = p.AccountName,
                  AccountPassword = Profiles.GetPassword(p),
                  CharacterName   = p.CharacterName,
                  GameCode        = string.IsNullOrWhiteSpace(p.GameCode) ? "DR" : p.GameCode,
                  FrontEndId      = p.FrontEndId,
              };

    /// <summary>
    /// Set when a new connect closed a live link (the Connect dialog,
    /// <c>#connect</c> typed, scripted or from the inbox), until that link's
    /// Disconnected event arrives. That event is not the session ending: Genie 4
    /// closed the old socket silently when connecting over it
    /// (<c>Connection.Connect</c>), so no "disconnected" marker, popup or Lich
    /// stop for it. It covers that one event and nothing else: the new link
    /// dropping, or the new connect failing, is still announced. Cleared when the
    /// new link connects, in case the old link's event never came. UI thread only.
    /// </summary>
    private bool _oldLinkClosing;

    /// <summary>True when this Disconnected event is the old link closing for a
    /// new connect. Takes the flag: the next one is a session ending.</summary>
    private bool TakeOldLinkClosing()
    {
        if (!_oldLinkClosing) return false;
        _oldLinkClosing = false;
        return true;
    }

    /// <summary>True while the old link's Disconnected event is still expected
    /// after a new connect closed it. For tests.</summary>
    internal bool IsReplacingSession => _oldLinkClosing;

    /// <summary>
    /// The session has ended and nothing will resume it: the timestamped
    /// "disconnected" marker in the Game window (Genie 4 parity, #114), a
    /// Genie-started Lich stopped, and the popup unless it is turned off.
    /// </summary>
    private void AnnounceSessionEnded(string? reason)
    {
        GameText.AddSystemLine(WindowTimestamp.Prefix() + "disconnected");

        // Final session end (no auto-reconnect): stop a Genie-started Lich.
        // Idempotent with DisconnectAsync's StopOwnedLich. Not reached while a
        // reconnect is armed, so a transient drop can reattach.
        StopOwnedLich();

        if (!Display.ShowDisconnectPopup) return;
        var body = string.IsNullOrWhiteSpace(reason)
            ? "You have been disconnected from the game."
            : $"You have been disconnected from the game.\n\n{reason}";
        // Fire-and-forget: a modal notice handled by MainWindow. The empty error
        // handler keeps a missing/closing handler (e.g. app shutdown) from
        // surfacing as an unobserved exception.
        ShowDisconnectNotice.Handle(body).Subscribe(_ => { }, _ => { });
    }

    /// <summary>
    /// Close any open session and connect: the Connect dialog and <c>#connect</c>.
    /// The old link closes without a "disconnected" marker or popup
    /// (<see cref="_oldLinkClosing"/>). If the new connect then fails, the player
    /// who was in the game is now out of it, and that is announced here.
    /// </summary>
    internal async Task ReplaceSessionAsync(ConnectionConfig cfg, ConnectionProfile? profile)
    {
        // A lichserver on another machine is asked about before the live session
        // closes, so a No (or nobody there to answer) leaves the player where
        // they were. ConnectAsync asks again only if this didn't settle it.
        EnsureCoreBuilt(profile);
        if (_core is not null && !await ApproveLichServerAsync(_core.WithLichSettings(cfg))) return;

        // An explicit connect supersedes any pending auto-reconnect, which would
        // otherwise fire during a slow login and tear the new link down.
        CancelPendingReconnect();

        var closedLiveLink = IsConnected;
        _oldLinkClosing = closedLiveLink;
        if (closedLiveLink) await DisconnectAsync();
        else _manualDisconnect = true;   // ensure an in-flight drop doesn't race an auto-reconnect

        // The session that is starting has not connected yet, so an error from
        // here on is a failed login, not a lost connection.
        _wasConnected = false;

        var established = false;
        string? failure = null;
        try
        {
            established = await ConnectAsync(cfg, profile);
        }
        catch (Exception ex)
        {
            failure = ex.Message;
            throw;
        }
        finally
        {
            // A link that never connected raises no Disconnected of its own.
            // The old link's, if still on its way, stays covered by the flag.
            if (closedLiveLink && !established)
                AnnounceSessionEnded(failure is null
                    ? "The new connection was not made."
                    : $"The new connection failed: {failure}");
        }
    }

    private async Task DisconnectAsync()
    {
        // User-initiated teardown: mark it so the resulting Disconnected event
        // does NOT auto-reconnect, and cancel any reconnect already scheduled.
        _manualDisconnect  = true;
        CancelPendingReconnect();

        // Stop the raw-XML recorder when the user disconnects — letting it run
        // after the session ends just produces a file that trails off mid-tag.
        // The user can re-toggle Record Session on the next connect.
        Recorder.Stop();
        AutoLogger.Stop();          // close the AutoLog rendered-text file (#15)
        Perf.Detach();              // stop the overlay timer + disable metrics collection
        UserHighlights.Metrics = null;
        // NOTE: the script heartbeat is intentionally NOT stopped here. With a
        // persistent core a .cmd can keep running while disconnected (and a login
        // script sets up + #connects), so its time-based unblocks must keep firing
        // (issue #88). The pump is cheap when no scripts are active.
        if (_core is not null)
            await _core.DisconnectAsync();

        // Manual disconnect ends the Genie-owned Lich session (logout). Kept
        // AFTER the TCP teardown so the FE detach completes first. Auto-reconnect
        // paths do not call this method, so a transient drop can reattach.
        StopOwnedLich();
    }

    /// <summary>Heartbeat handler — pumps the script engine so time-based
    /// unblocks (pause / delay / waitfor) resume without incoming game text (#61),
    /// and the command/event queues so <c>#send</c>/<c>#wait</c>/<c>#event</c>
    /// actually fire. The queues were never pumped in the App until the mapper's
    /// quick-send arcs (<c>pull branch;-.5 push rock;…</c>) exposed it — queued
    /// segments sat forever while the walker re-sent the first segment (smoke
    /// 2026-08-03). Scripts never noticed because the in-script <c>send</c> verb
    /// gates inside the script engine, not through this queue. RT/webbed/stunned
    /// state comes live from GameState so #send keeps its Genie 4 roundtime gate.</summary>
    private void OnScriptHeartbeat(object? sender, EventArgs e)
    {
        _core?.Scripts.Tick();
        if (_core is { } c)
            c.Commands.Tick(
                c.State.Combat.InRoundTime,
                c.State.ActiveStatuses.ContainsKey(Genie.Core.Models.CharacterStatus.Webbed),
                c.State.ActiveStatuses.ContainsKey(Genie.Core.Models.CharacterStatus.Stunned));
    }

    // ── Auto-reconnect (Genie 4 parity: Game.cs CheckReconnect) ───────────────

    /// <summary>Reset reconnect bookkeeping on a fresh, successful connect.
    /// Crucially re-arms the policy guard: the user must send a command in THIS
    /// session before it will ever auto-reconnect.</summary>
    private void OnConnectionEstablished()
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
    private void MaybeArmAutoReconnect()
    {
        if (_reconnectAt is not null) return;            // already scheduled for this drop
        if (!_wasConnected)            return;            // never established (failed login) — don't loop
        if (_manualDisconnect)         return;            // user/explicit teardown — stay down
        if (_intentionalGameExit)      return;            // quit/exit was sent (typed or scripted) — the session ended on purpose
        if (!(_core?.Config.Reconnect ?? false)) return; // auto-reconnect disabled (#config reconnect false)
        if (LastConnectionConfig is null) return;

        _wasConnected = false;                            // consume so the paired event doesn't re-arm

        // Policy guard (DR ToS: no auto-reconnect-and-resume while away). Decided
        // here, at drop time, so an unattended session says so once instead of
        // flickering "Attempting…" then "aborted". A session the user actually
        // drove (sent ≥1 command) is eligible.
        if (!_userInputSinceConnect)
        {
            GameText.AddSystemLine("Auto-reconnect skipped — no commands were sent this session.");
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
            IsConnected      = false;
            ConnectionStatus = "Disconnected";
            GameText.AddSystemLine(
                $"Auto-reconnect gave up after {MaxAutoReconnectAttempts} attempts. Disconnected — use #connect to retry.");
            return;
        }

        var delay = _reconnectAttempts switch
        {
            <= 1 => TimeSpan.FromSeconds(8),    // first couple, quick
            _    => TimeSpan.FromSeconds(30),   // then hold at 30s
        };
        _reconnectAt = DateTime.Now + delay;
        GameText.AddSystemLine(
            $"Attempting to reconnect in {delay.TotalSeconds:0} seconds (attempt {_reconnectAttempts + 1}/{MaxAutoReconnectAttempts}).");
        EnsureReconnectTimer();
    }

    /// <summary>Whether an auto-reconnect attempt is scheduled. For tests.</summary>
    internal bool ReconnectPending => _reconnectAt is not null;

    private void CancelPendingReconnect()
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
            GameText.AddSystemLine("Reconnect aborted — no user input since the last connect.");
            return;
        }

        _reconnectAt = null;
        _reconnectAttempts++;
        _ = DoAutoReconnectAsync();
    }

    private async Task DoAutoReconnectAsync()
    {
        var cfg     = LastConnectionConfig;
        var profile = ConnectedProfile;
        if (cfg is null) return;

        try
        {
            // Single establish attempt (isAutoReconnect) — success fires the
            // Connected event, which resets all the bookkeeping above.
            await ConnectAsync(cfg, profile, isAutoReconnect: true);
        }
        catch (Exception ex)
        {
            ErrorLog.Log("DoAutoReconnect", ex);
            // Failed to re-establish: escalate and try again, unless the user
            // disabled reconnect or tore things down while we were trying.
            if ((_core?.Config.Reconnect ?? false) && !_manualDisconnect && !_intentionalGameExit)
                ScheduleReconnect();
        }
    }

    /// <summary>
    /// Route the typed command through the full Genie pipeline:
    /// alias expansion → separator split → #cmd dispatch → game send.
    /// Local echo of the typed text happens inside <see cref="GenieCore"/>.
    /// </summary>
    // ── Layout save / load helpers ─────────────────────────────────────

    /// <summary>
    /// Capture the current layout-affecting state into a fresh
    /// <see cref="Settings.SavedLayout"/> ready to persist. Reads
    /// from the live VM + DisplaySettings + DockFactory.
    /// </summary>
    internal Settings.SavedLayout CaptureCurrentLayout()
    {
        var layout = new Settings.SavedLayout
        {
            HandsStripVisible     = Display.ShowHandsBar,
            HandsStripAtBottom    = Display.HandsAtBottom,
            ShowStatusBar         = Display.ShowStatusBar,
            RoundTimeOnHandsStrip = Display.RoundTimeOnHandsStrip,
            ScriptBarAtBottom     = Display.ScriptBarAtBottom,
            IconBarVisible        = Display.ShowIconBar,
            IconBarAtBottom       = Display.IconBarAtBottom,
            HealthBarAtBottom     = Display.StatusBarAtBottom,
            CombinedSpellTimer    = Display.CombinedSpellTimer,
            ScriptBarVisible      = Display.ShowScriptBar,
            MagicPanels           = Display.ShowMagicPanels,
            KeepRoundTimeVisible  = Display.KeepRoundTimeVisible,
            RoundTimeStyle        = Display.RoundTimeStyle,
            ShowGameText          = Display.ShowGameText,
            ShowEchoText          = Display.ShowEchoText,
            ShowScriptText        = Display.ShowScriptText,
            MapBackgroundHex      = Controls.MapPalette.Hex(Mapper.Palette.Background),   // automapper.panel (#406)
            WindowedMode          = Display.WindowedMode,
        };

        // Main-window geometry — captured from the View (if it has wired the
        // bridge) so window size/position/maximized ride on the layout profile.
        if (CaptureWindowGeometry is { } capture)
        {
            var g = capture();
            layout.WindowWidth     = g.Width;
            layout.WindowHeight    = g.Height;
            layout.WindowX         = g.X;
            layout.WindowY         = g.Y;
            layout.WindowMaximized = g.Maximized;
            layout.HasWindowGeometry = true;
        }

        // Visible-tool list — walk the dock factory's known tools and
        // record which ones are currently in the dock tree. The factory
        // knows the canonical set; checking IsToolVisible per id gives
        // us a stable, normalised list. Kept as a fallback for clients
        // that read VisibleTools; DockTree below is authoritative.
        if (DockFactory is Docking.GenieDockFactory factory)
        {
            foreach (var id in factory.ToolIds)
            {
                if (factory.IsToolVisible(id))
                    layout.VisibleTools.Add(id);
            }

            // Full-tree snapshot — captures arrangement (proportions,
            // alignments, active tabs, container structure), so loading the
            // layout restores the visual arrangement, not just visibility.
            layout.DockTree = factory.CaptureLayout();

            // Floating windows live in IRootDock.Windows, OUTSIDE the tree
            // snapshot — capture them separately or a saved layout silently
            // drops every floated panel (field report, 2026-07-16).
            layout.FloatingWindows = factory.CaptureFloatingWindows();

            // Side tabs pinned to an edge are outside the tree too (#578).
            layout.PinnedPanels = factory.CapturePinnedPanels();

            // In windowed mode the tree snapshot isn't the arrangement — the
            // per-window MDI geometry is. Capture it so the layout reopens with
            // each floating window where it was.
            if (Display.WindowedMode)
                layout.MdiBounds = factory.CaptureMdiBounds();
        }
        return layout;
    }

    /// <summary>
    /// Push a loaded <see cref="Settings.SavedLayout"/> back into the
    /// live VM + DisplaySettings + DockFactory. Display settings are
    /// applied first (cheap, instant); tool-visibility toggles run
    /// last because Dock.Avalonia mutations need a UI-thread tick.
    /// </summary>
    /// <summary>Map backgrounds a layout carries without anyone having chosen
    /// them: Genie 5's old display default and its old dark default.</summary>
    private static bool IsUnchosenLayoutMapBackground(string hex)
        => hex.Trim().ToUpperInvariant() is "#EEE8AA" or "#1A1A1A";

    /// <summary>Apply a layout known by its name only. The store is looked up
    /// as <c>#layout load</c> does, the profile's own first.</summary>
    internal void ApplyLayout(Settings.SavedLayout layout)
        => ApplyLayout(layout, layout.Name is { Length: > 0 } name ? ResolveLayout(name)?.Store : null);

    /// <param name="from">The store the layout was read from, null for one that
    /// is in none.</param>
    internal void ApplyLayout(Settings.SavedLayout layout, Settings.LayoutStore? from)
    {
        // Any layout applied after the startup one supersedes what the startup
        // layout still had to do once the window opened.
        _startupLayoutPending = null;
        // Display flags — these have property-changed observers that
        // push through to the Avalonia resources so changes show
        // immediately.
        Display.ShowHandsBar           = layout.HandsStripVisible;
        Display.HandsAtBottom          = layout.HandsStripAtBottom;
        Display.ShowStatusBar          = layout.ShowStatusBar;
        Display.RoundTimeOnHandsStrip  = layout.RoundTimeOnHandsStrip;
        Display.ScriptBarAtBottom      = layout.ScriptBarAtBottom;
        // The rest of the bars (Genie 4 saves them all in a layout). Only when
        // the layout records them — an older layout leaves the current bars.
        if (layout.IconBarVisible    is { } iconShown)  Display.ShowIconBar       = iconShown;
        if (layout.IconBarAtBottom   is { } iconBottom) Display.IconBarAtBottom   = iconBottom;
        if (layout.HealthBarAtBottom is { } hpBottom)   Display.StatusBarAtBottom = hpBottom;
        if (layout.CombinedSpellTimer is { } combined)  Display.CombinedSpellTimer = combined;
        if (layout.ScriptBarVisible  is { } barShown)   Display.ShowScriptBar     = barShown;
        if (layout.MagicPanels       is { } magic)      Display.ShowMagicPanels   = magic;
        if (layout.KeepRoundTimeVisible is { } keepRt)  Display.KeepRoundTimeVisible = keepRt;
        if (layout.RoundTimeStyle is { } rtStyle)       Display.RoundTimeStyle = DisplaySettings.RoundTimeStyles.Normalize(rtStyle);
        Display.ShowGameText           = layout.ShowGameText;
        Display.ShowEchoText           = layout.ShowEchoText;
        Display.ShowScriptText         = layout.ShowScriptText;
        // A layout's map background goes into the automapper.panel preset (the
        // one place it's kept, #406) and shows straight away. None, or a default
        // every older layout carries without anyone choosing it — the old display
        // default #EEE8AA (also in built-in Shadowveil) or the old dark #1A1A1A —
        // leaves the map as it is, so applying a layout on connect can't undo a
        // colour set with #preset, #mapper color or a picker (#406 review).
        if (Controls.MapPalette.Parse(layout.MapBackgroundHex) is { } mapBg &&
            !IsUnchosenLayoutMapBackground(layout.MapBackgroundHex!))
            Mapper.MapBackground = mapBg;
        // Switch document mode to match the saved layout BEFORE rebuilding the
        // dock, so a layout saved in windowed mode reopens windowed (not tabbed).
        Display.WindowedMode           = layout.WindowedMode;
        Display.Save(_displayPath);

        // Restore the main-window geometry from the layout (only when the
        // layout actually captured it — older layouts leave the window as-is).
        if (layout.HasWindowGeometry && !_applyingStartupLayout)
            ApplyWindowGeometry?.Invoke(
                layout.WindowWidth, layout.WindowHeight,
                layout.WindowX, layout.WindowY, layout.WindowMaximized);

        if (DockFactory is Docking.GenieDockFactory factory)
        {
            // Tear down any floating HostWindows on the OUTGOING root first.
            // Swapping in a rebuilt tree below doesn't close them (Dock only
            // owns windows via the live root), so a floated tool — e.g. the
            // Mapper, which the default layout floats — would otherwise linger
            // as an orphaned window beside the freshly-floated copy (duplicate
            // travel window on Reset to Default Layout).
            factory.CloseFloatingWindows();
            // A loaded layout supersedes the tabbed arrangement remembered for
            // the next windowed → tabbed toggle (public #363).
            factory.ForgetTabbedArrangement();

            if (layout.WindowedMode)
            {
                // Windowed (MDI): the dock-tree snapshot doesn't capture MDI
                // arrangement — the per-window geometry does. Prefer the
                // layout's own saved geometry, falling back to the in-session
                // cache (null is fine — BuildMdiLayout cascades from defaults).
                var bounds = layout.MdiBounds is { Count: > 0 }
                    ? layout.MdiBounds
                    : _mdiBoundsCache;
                DockLayout = factory.BuildMdiLayout(bounds, layout.DockTree);
            }
            else if (layout.DockTree is not null)
            {
                // Authoritative path: rebuild the whole tree from the snapshot
                // and swap it into the bound DockControl. Restores proportions,
                // alignments, active tabs — the full arrangement.
                DockLayout = factory.BuildLayout(layout.DockTree);
                // Then pin its side tabs back to their edges (#578).
                if (layout.PinnedPanels is { Count: > 0 } pinned)
                    factory.RestorePinnedPanels(pinned);
            }
            else
            {
                // Legacy fallback (layout saved before full-tree serialisation,
                // or Reset). Rebuild the default tree FIRST so every parent
                // ToolDock exists again — Dock auto-removes a ToolDock when its
                // last child is closed, so without the rebuild a hidden tool
                // (e.g. the mapper) could never be re-shown. Then apply the
                // saved visibility set on top of the fresh default.
                DockLayout = factory.BuildDefaultLayout();
                var wanted = new HashSet<string>(layout.VisibleTools, StringComparer.OrdinalIgnoreCase);
                foreach (var id in factory.ToolIds)
                    factory.SetToolVisibility(id, wanted.Contains(id));
            }

            // Re-float the layout's floating windows at their saved geometry.
            // Deferred a UI tick: FloatDockable needs the freshly-assigned tree
            // live on the DockControl and the owner window realized (the same
            // constraint FloatMapperIfPending documents).
            if (layout.FloatingWindows is { Count: > 0 } floats && !_applyingStartupLayout)
                Avalonia.Threading.Dispatcher.UIThread.Post(
                    () => { factory.RestoreFloatingWindows(floats); RefreshVisibilityBools(); },
                    Avalonia.Threading.DispatcherPriority.Background);

            RefreshVisibilityBools();
        }

        RememberLoadedLayout(layout.Name, from);
    }

    /// <summary>
    /// Float the Mapper out into its own window iff a default-layout
    /// presentation armed <see cref="Docking.GenieDockFactory.PendingMapperFloat"/>.
    /// Called from <c>MainWindow.OnOpened</c> for the startup default, and posted
    /// after runtime default rebuilds (Reset, leaving windowed mode). No-op when
    /// the flag isn't armed — e.g. when a saved layout is showing.
    /// </summary>
    public void TryFloatPendingMapper()
    {
        if (DockFactory is GenieDockFactory f) f.FloatMapperIfPending();
    }

    /// <summary>
    /// True when the user has already defined where the Mapper lives by setting
    /// a default layout — the global default (<see cref="DisplaySettings.GlobalDefaultLayout"/>)
    /// or any profile's <see cref="ConnectionProfile.DefaultLayoutName"/>. Such a
    /// layout is applied on connect and owns the Mapper's placement, so the
    /// startup auto-float is suppressed to honour the user's choice. (Explicit
    /// "Reset to Default Layout" still floats — that action asks for the factory
    /// default on purpose.)
    /// </summary>
    private bool HasUserDefinedDefaultLayout()
        => HasUserGlobalDefaultLayout()
           || Profiles.Profiles.Any(p => !string.IsNullOrWhiteSpace(p.DefaultLayoutName));

    /// <summary>True when the global default layout is one the user set.</summary>
    private bool HasUserGlobalDefaultLayout()
        => !string.IsNullOrWhiteSpace(Display.GlobalDefaultLayout)
           // The factory value ("Strongbox", the shipped classic default) is
           // not a *user* choice — it mirrors the built-in arrangement and
           // floats the Mapper itself, so the startup auto-float must keep
           // running for fresh installs exactly as before.
           && !string.Equals(Display.GlobalDefaultLayout,
                  Settings.LayoutStore.ShippedDefaultLayoutName,
                  StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Post <see cref="TryFloatPendingMapper"/> to run after the dock tree has
    /// settled on the freshly-assigned layout. Used by the runtime rebuild paths
    /// (Reset to Default, windowed→tabbed) where the window is already shown.
    /// </summary>
    private void FloatMapperAfterLayout()
        => Avalonia.Threading.Dispatcher.UIThread.Post(
               TryFloatPendingMapper,
               Avalonia.Threading.DispatcherPriority.Background);

    /// <summary>The startup layout while its window geometry and floating
    /// windows still wait for the main window to open.</summary>
    private Settings.SavedLayout? _startupLayoutPending;

    /// <summary>True while <see cref="ApplyStartupLayout"/> applies its layout:
    /// there is no window yet to size or to own a floating window.</summary>
    private bool _applyingStartupLayout;

    /// <summary>
    /// At startup, open in the global default layout
    /// (<see cref="DisplaySettings.GlobalDefaultLayout"/>) when the user has set
    /// one, as Genie 4 opened in its default layout before any connection
    /// (public #505). A windowed (MDI) default comes up windowed. Without one,
    /// or with the shipped default, which is the built-in arrangement, the
    /// built-in layout stays. The layout's window geometry and floating windows
    /// are applied by <see cref="FinishStartupLayout"/> once the window is open.
    /// A layout that cannot be applied leaves the built-in one: it must not stop
    /// Genie starting.
    /// </summary>
    internal void ApplyStartupLayout()
    {
        if (!HasUserGlobalDefaultLayout()) return;
        try
        {
            if (_globalLayouts.Load(Display.GlobalDefaultLayout) is not { } layout) return;
            _applyingStartupLayout = true;
            try { ApplyLayout(layout, _globalLayouts); }
            finally { _applyingStartupLayout = false; }
            _startupLayoutPending = layout;
        }
        catch (Exception ex)
        {
            ErrorLog.Log("ApplyStartupLayout", ex);
            _startupLayoutPending = null;
            if (DockFactory is GenieDockFactory factory)
            {
                Display.WindowedMode = false;
                DockLayout = factory.BuildDefaultLayout();
                RefreshVisibilityBools();
            }
        }
    }

    /// <summary>
    /// The part of the startup layout that needs the main window: its size and
    /// position, and its floating windows. Called from <c>MainWindow.OnOpened</c>.
    /// A no-op when there was no startup layout, or another layout has been
    /// applied since (a command-line connect to a profile with its own default).
    /// </summary>
    public void FinishStartupLayout()
    {
        if (_startupLayoutPending is not { } layout) return;
        _startupLayoutPending = null;

        if (layout.HasWindowGeometry)
            ApplyWindowGeometry?.Invoke(
                layout.WindowWidth, layout.WindowHeight,
                layout.WindowX, layout.WindowY, layout.WindowMaximized);

        if (layout.FloatingWindows is { Count: > 0 } floats && DockFactory is GenieDockFactory factory)
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () => { factory.RestoreFloatingWindows(floats); RefreshVisibilityBools(); },
                Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>
    /// On connect, apply the appropriate default layout: the profile's own
    /// <see cref="ConnectionProfile.DefaultLayoutName"/> from its store, else
    /// the global default (<see cref="DisplaySettings.GlobalDefaultLayout"/>),
    /// else leave the current/built-in layout untouched.
    /// </summary>
    internal void ApplyDefaultLayoutForConnect(ConnectionProfile? profile)
    {
        // The default saved for this window's size comes first (public #493),
        // as Genie 4 tried the sized profile layout before the plain one.
        if (SizedDefaultLayout(profile) is { } sized && sized.Store.Load(sized.Name) is { } sl)
        {
            ApplyLayout(sl, sized.Store);
            return;
        }

        var profileDefault = profile?.DefaultLayoutName;
        if (!string.IsNullOrWhiteSpace(profileDefault))
        {
            // The profile's own store wins; fall back to the global store —
            // the Connect dialog's Layout picker offers both, so a global
            // layout name stored on the profile must resolve too.
            if (_profileLayouts?.Load(profileDefault) is { } pl)
            {
                ApplyLayout(pl, _profileLayouts);
                return;
            }
            if (_globalLayouts.Load(profileDefault) is { } pgl)
            {
                ApplyLayout(pgl, _globalLayouts);
                return;
            }
        }

        var globalDefault = Display.GlobalDefaultLayout;
        if (!string.IsNullOrWhiteSpace(globalDefault)
            && _globalLayouts.Load(globalDefault) is { } gl)
        {
            ApplyLayout(gl, _globalLayouts);
        }
        // else: keep whatever is showing (the layout Genie started in).
    }

    /// <summary>Re-read the disk and rebuild <see cref="SavedLayouts"/>
    /// so the Layout → Load ▶ submenu reflects current state.</summary>
    private void RefreshSavedLayoutList()
    {
        SavedLayouts.Clear();
        this.RaisePropertyChanged(nameof(CanSaveDefaultForCharacter));
        this.RaisePropertyChanged(nameof(SaveDefaultForCharacterHeader));

        // Profile layouts first (the character's own), then global presets
        // suffixed "(Global)" so duplicate names across scopes stay distinct.
        if (_profileLayouts is not null)
            foreach (var name in _profileLayouts.List())
                SavedLayouts.Add(new LayoutMenuItem(name, name, LayoutScope.Profile, LoadLayoutCommand));

        foreach (var name in _globalLayouts.List())
        {
            // Shipped presets read "(Built-in)" until a user save shadows them —
            // then they're the user's copy and label as any other global.
            var suffix = _globalLayouts.IsBuiltIn(name) && !_globalLayouts.HasUserCopy(name)
                ? "(Built-in)" : "(Global)";
            SavedLayouts.Add(new LayoutMenuItem($"{name} {suffix}", name, LayoutScope.Global, LoadLayoutCommand));
        }

        // Last, under a separator (a "-" header draws as one): load from a file.
        SavedLayouts.Add(new LayoutMenuItem("-", "", LayoutScope.Global, LoadLayoutCommand));
        SavedLayouts.Add(new LayoutMenuItem(BrowseLayoutLabel, "", LayoutScope.Global, BrowseLayoutCommand));
    }

    internal const string BrowseLayoutLabel = "_Browse for Layout...";

    /// <summary>Folder of the last file picked with Browse, for this session.</summary>
    private string? _layoutBrowseDir;

    /// <summary>File picker for Load Layout ▸ Browse. Opens where the last
    /// pick was, else in the character's Layouts folder, else the shared one.
    /// Null on cancel or without a desktop window.</summary>
    private async Task<string?> PickLayoutFileAsync()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return null;
        if (desktop.MainWindow?.StorageProvider is not { } sp) return null;

        var dir = _layoutBrowseDir is { } last && Directory.Exists(last)
            ? last
            : (_profileLayouts ?? _globalLayouts).Folder;
        IStorageFolder? start = null;
        try   { start = await sp.TryGetFolderFromPathAsync(dir); }
        catch { /* picker falls back to its default location */ }

        var picked = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title                  = "Load Layout",
            AllowMultiple          = false,
            SuggestedStartLocation = start,
            FileTypeFilter         = new[]
            {
                new FilePickerFileType("Genie layouts") { Patterns = new[] { "*.json", "*.layout" } },
                new FilePickerFileType("All files")     { Patterns = new[] { "*" } },
            },
        });
        var path = picked?.FirstOrDefault()?.Path.LocalPath;
        if (string.IsNullOrWhiteSpace(path)) return null;

        _layoutBrowseDir = Path.GetDirectoryName(path);
        return path;
    }

    /// <summary>Apply a layout file from anywhere on disk: a Genie 5 layout, or
    /// a Genie 4 <c>.layout</c>, which is converted. False when the file is
    /// refused, and then nothing has changed. False also when a file that
    /// passed the check still fails while it is applied; the bars may be set
    /// by then.</summary>
    internal async Task<bool> LoadLayoutFromFileAsync(string path)
    {
        // Read, converted and checked off the UI thread, so a slow disk or a
        // wrong pick does not freeze the window. Applied back on it. The window
        // ids are copied first: the factory's own list belongs to this thread.
        var windows = (DockFactory as GenieDockFactory)?.ToolIds.ToArray() ?? Array.Empty<string>();
        var read = await Task.Run(() => Settings.LayoutFile.Read(path, windows));
        if (read.Layout is not { } layout)
        {
            GameText.AddSystemLine($"[layout] could not load '{path}': {read.Error}");
            return false;
        }

        // A file from outside the stores can hold anything; a throw here would
        // otherwise end the session.
        // The file is in no store, whatever a store holds under its name,
        // unless it is the very file a store keeps that name in.
        try { ApplyLayout(layout, StoreOwning(path)); }
        catch (Exception ex)
        {
            ErrorLog.Log("LoadLayoutFromFile", ex);
            GameText.AddSystemLine($"[layout] could not load '{path}': {ex.Message}");
            return false;
        }

        if (read.Genie4 is { } g4)
        {
            GameText.AddSystemLine(
                $"[layout] loaded Genie 4 layout '{layout.Name}' from {path}: {g4.Converted} windows, in windowed mode");
            if (g4.Skipped.Count > 0)
                GameText.AddSystemLine(
                    $"[layout] windows with no Genie 5 panel (skipped): {string.Join(", ", g4.Skipped)}");
        }
        else
            GameText.AddSystemLine($"[layout] loaded '{layout.Name}' from {path}");
        return true;
    }

    private Settings.LayoutStore? StoreOwning(string path)
        => _profileLayouts is { } own && own.IsOwnFile(path) ? own
         : _globalLayouts.IsOwnFile(path) ? _globalLayouts
         : null;

    /// <summary>Rebuild <see cref="ThemeMenuItems"/> for the Edit → Theme
    /// submenu (#20): re-scan Config/Themes for hand-dropped files and
    /// refresh which entry carries the radio check.</summary>
    private void RefreshThemeList()
    {
        Themes.ReloadCustomThemes();
        ThemeMenuItems.Clear();
        foreach (var t in Themes.All)
            ThemeMenuItems.Add(new ThemeMenuItem(
                t.IsBuiltIn ? t.Name : $"{t.Name} (Custom)",
                t.Name,
                t.Name.Equals(Themes.CurrentName, StringComparison.OrdinalIgnoreCase),
                ApplyThemeCommand));
    }

    // ── #config command bar handler ─────────────────────────────────────────
    //
    //   #config                         → open Configuration dialog
    //   #config save                    → flush DisplaySettings to display.json
    //   #config load                    → reload DisplaySettings from display.json
    //   #config edit                    → open display.json in user's editor
    //   #config <key>                   → echo current value (placeholder)
    //   #config <key> <value>           → set value (placeholder)
    //
    // Genie 4 parity for the four sub-forms (settings.cfg → display.json in
    // Genie 5). Key/value get-set is a placeholder for now — the Configuration
    // dialog covers the realistic editing path; a script-level setting API
    // can land later when needed.
    //
    // Aliases #set / #setting / #settings route here too via CommandEngine.
    /// <summary>Whether the <c>#config</c> being handled was typed by the player
    /// (see <see cref="GenieCore.ConfigCommandIssued"/>). True outside a posted
    /// command, so a direct call is the player's.</summary>
    private bool _configCommandTyped = true;

    private void HandleConfigCommand(string args)
    {
        var trimmed = (args ?? string.Empty).Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            // Bare #config → open the Configuration dialog (the same one as
            // Edit → Configuration… in the menu). ReactiveCommand handles
            // the modal lifecycle.
            ConfigurationCommand.Execute().Subscribe(
                _   => { },
                ex  => Diagnostics.ErrorLog.Log("ConfigCommand.OpenDialog", ex));
            return;
        }

        // Everything past the bare form operates on settings.cfg (GenieConfig),
        // the Genie 4 #config store — NOT display.json. display.json is the
        // App-only visual store, edited via the Configuration dialog + menus.
        var config = _core?.Config;
        if (config is null)
        {
            GameText.AddSystemLine("[config] Connect to a game first — settings load with the session.");
            return;
        }

        var split = trimmed.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var sub   = split[0];                       // preserve case for the key form
        var verb  = sub.ToLowerInvariant();
        var rest  = split.Length > 1 ? split[1].Trim() : string.Empty;

        switch (verb)
        {
            case "save":
                // #config save → flush settings.cfg. Genie 4 parity; safe to
                // call repeatedly. (display.json auto-saves on every menu edit.)
                if (config.Save())
                    GameText.AddSystemLine($"[config] settings.cfg saved → {config.ConfigDir}");
                else
                    GameText.AddSystemLine("[config] Could not save settings.cfg.");
                break;

            case "load":
            case "reload":
                // #config load → re-read settings.cfg into the live config.
                // Values read live (command/script chars, directories) take
                // effect at once; those captured at startup apply on reconnect.
                // Untyped (a script), it leaves the player-only keys alone.
                config.LoadKeepsPlayerOnly = !_configCommandTyped;
                if (config.Load())
                {
                    GameText.AddSystemLine("[config] settings.cfg reloaded. Some settings apply on reconnect.");
                    foreach (var notice in config.LoadNotices)
                        GameText.AddSystemLine(notice);
                }
                else
                    GameText.AddSystemLine("[config] No settings.cfg found to load.");
                break;

            case "list":
                // #config list → dump every key and its current value, grouped
                // under category headers (Connection / Display / Scripting / …)
                // so the long listing is scannable. Keys whose feature isn't
                // wired yet are flagged "(reserved)" so the listing doesn't
                // imply they do something. See GenieConfig.ReservedKeys and
                // GenieConfig.ConfigCategories.
                GameText.AddSystemLine("[config] current settings (settings.cfg) — (reserved) = not yet wired:");
                {
                    var pairs = config.ToConfigPairs()
                                      .ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
                    var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    // Print one category at a time, alphabetised within the
                    // section and column-aligned to that section's widest key.
                    void EmitGroup(string header, IEnumerable<string> keys)
                    {
                        var present = keys.Where(pairs.ContainsKey)
                                          .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                                          .ToList();
                        if (present.Count == 0) return;
                        var pad = present.Max(k => k.Length);
                        GameText.AddSystemLine("");
                        GameText.AddSystemLine($"[{header}]");
                        foreach (var k in present)
                        {
                            shown.Add(k);
                            var line = $"  {k.PadRight(pad)} = {pairs[k]}";
                            GameText.AddSystemLine(
                                Genie.Core.Config.GenieConfig.IsReserved(k) ? $"{line}  (reserved)" : line);
                        }
                    }

                    foreach (var (category, keys) in Genie.Core.Config.GenieConfig.ConfigCategories)
                        EmitGroup(category, keys);

                    // Catch-all: any key not assigned to a category above (e.g. a
                    // newly added setting) so the listing always covers every key.
                    EmitGroup("Other", pairs.Keys.Where(k => !shown.Contains(k)));
                }
                break;

            case "edit":
                OpenSettingsCfgInEditor(config);
                break;

            default:
                // #config <key>          → echo the current value
                // #config <key> <value>  → set it and persist settings.cfg
                if (rest.Length == 0)
                {
                    var current = config.GetSetting(sub);
                    var reserved = Genie.Core.Config.GenieConfig.IsReserved(verb) ? "  (reserved — not yet wired)" : "";
                    GameText.AddSystemLine(current is null
                        ? $"[config] Unknown setting '{sub}'. Try #config list."
                        : $"[config] {verb} = {current}{reserved}");
                }
                else if (!_configCommandTyped && Genie.Core.Config.GenieConfig.IsPlayerOnly(sub))
                {
                    // The core refuses these already; this is where the key is
                    // finally read, so the check holds here too.
                    GameText.AddSystemLine(Genie.Core.Config.GenieConfig.PlayerOnlyRefusal(sub, "a command you didn't type"));
                }
                else
                {
                    try
                    {
                        config.SetSetting(sub, rest);   // throws on an unrecognized key
                        config.Save();
                        var reserved = Genie.Core.Config.GenieConfig.IsReserved(verb) ? "  (reserved — saved, but not yet wired)" : "  (saved)";
                        GameText.AddSystemLine($"[config] {verb} = {config.GetSetting(sub)}{reserved}");
                        if (verb == "lichargs" && Genie.Core.Config.GenieConfig.LichArgsBraceHint(config.LichArguments) is { } braceHint)
                            GameText.AddSystemLine(braceHint);
                    }
                    catch (ArgumentException ex)
                    {
                        // A known key with a value it can't take (e.g. lichport abc):
                        // say what it takes, not that the key doesn't exist.
                        GameText.AddSystemLine($"[config] {ex.Message}");
                    }
                    catch
                    {
                        GameText.AddSystemLine($"[config] Unknown setting '{sub}'. Try #config list.");
                    }
                }
                break;
        }
    }

    /// <summary>Open settings.cfg in an external text editor, using the shared
    /// <see cref="LaunchExternalEditor"/> resolution ladder (Display Settings →
    /// Editor Path → <c>#config editor</c> → OS default). This is #config edit's
    /// Genie 4 behavior, pointed at settings.cfg (GenieConfig) rather than
    /// display.json.</summary>
    private void OpenSettingsCfgInEditor(Genie.Core.Config.GenieConfig config)
    {
        try
        {
            var path = System.IO.Path.Combine(config.ConfigDir, "settings.cfg");
            if (!System.IO.File.Exists(path))
                config.Save();  // first-write — make sure there's a file to open

            LaunchExternalEditor(path);
            GameText.AddSystemLine($"[config] Opened {path}");
            GameText.AddSystemLine(
                "[config] Edits apply on the next #config load or restart. To set a different editor, use \"#config editor <path>\" or Edit → Configuration → Display Settings → Editor Path.");
        }
        catch (Exception ex)
        {
            GameText.AddSystemLine($"[config] Could not open editor: {ex.Message}");
            Diagnostics.ErrorLog.Log("ConfigCommand.Edit", ex);
        }
    }

    // ── #layout command bar handler ─────────────────────────────────────────
    //
    //   #layout                        list all (★ = default)
    //   #layout list
    //   #layout load <name>            load (profile first, then global)
    //   #layout save <name>            save to current scope (profile if connected)
    //   #layout save global  <name>    save to global
    //   #layout save profile <name>    save to this profile
    //   #layout default <name>         set <name> as default in its scope
    //   #layout delete <name>          delete <name> from its scope
    //   #layout reset                  built-in default layout
    /// <summary>#mapper save/load/clear/zone/color/allowdupes/record/path (#146, #498),
    /// dispatched on the UI thread from the command engine (`reset` is handled in
    /// Core). Unknown subcommands echo usage; nothing reaches the game.</summary>
    private void HandleMapperCommand(string args)
    {
        void Echo(string m) => GameText.AddSystemLine(m);
        var parts = (args ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var sub   = parts.Length > 0 ? parts[0].ToLowerInvariant() : "";

        switch (sub)
        {
            case "save":
                Mapper.SaveCurrentZone();
                Echo($"[mapper] {Mapper.LoadStatus}");
                break;

            case "load":
                var reloaded = Mapper.ReloadActiveZone();
                Echo(reloaded is null ? "[mapper] No zone loaded." : $"[mapper] Reloaded {reloaded}.");
                break;

            // Second half of `#mapper reset` (Core already re-resolved the room).
            // Reload the zone from disk so arcs lost in memory come back — unless
            // Record mode holds unsaved work in memory (MapperViewModel decides).
            case "reset":
                if (Mapper.ReloadForReset() is { } resetMsg) Echo(resetMsg);
                break;

            case "clear":
                Mapper.ClearActiveZone();
                Echo("[mapper] Current zone cleared in memory — #mapper save to persist, or #mapper load to undo.");
                break;

            case "zone":
                if (parts.Length > 1)
                {
                    var target = string.Join(" ", parts.Skip(1));
                    Echo(Mapper.SwitchZone(target)
                        ? $"[mapper] Zone: {Mapper.ZoneName} (id {Mapper.DisplayedZoneId})"
                        : $"[mapper] No zone matching '{target}'.");
                }
                // DisplayedZoneId, not CurrentZoneId: this reports the map that
                // is loaded, and CurrentZoneId is deliberately held at the
                // character's zone while browsing (#273).
                else Echo($"[mapper] Current zone: {Mapper.ZoneName} (id {Mapper.DisplayedZoneId})");
                break;

            case "color":
            case "colour":
                HandleMapperColor(parts, Echo);
                break;

            case "allowdupes":
                var dup = parts.Length > 1 ? ParseOnOff(parts[1], Mapper.AllowDuplicate) : !Mapper.AllowDuplicate;
                Mapper.AllowDuplicate = dup;
                Echo($"[mapper] Allow duplicate rooms: {(dup ? "on" : "off")}");
                break;

            case "record":
                // Record (auto-map as you walk) = `automapperrecord`; `automapper`
                // is the mapper's on/off switch, as in Genie 4 (#401).
                var rec = parts.Length > 1 ? ParseOnOff(parts[1], _core!.Config.AutoMapperRecord) : !_core!.Config.AutoMapperRecord;
                _core.Config.SetSetting("automapperrecord", rec.ToString(), showException: false);
                Echo($"[mapper] Record (auto-map as you walk): {(rec ? "on" : "off")}");
                break;

            // Room tags — the write path for #goto @tag. `#mapper tag add bank`
            // tags the current room; `#mapper tags` lists the zone's tags.
            case "tag":
                Echo(Mapper.TagCommand(parts.Length > 1 ? parts[1] : "",
                                       parts.Length > 2 ? string.Join(" ", parts.Skip(2)) : ""));
                break;
            case "tags":
                Echo(Mapper.TagCommand("zone", ""));
                break;

            // Genie 4 `#automapper note <text>` (and its label/notes/labels
            // aliases): append a #goto note to the current room; bare = list.
            case "note": case "notes": case "label": case "labels":
                Echo(Mapper.NoteCommand(RestAfterFirstToken(args)));
                break;

            // Genie 4 `#mapper path <id>`: the path to a room, into $mapperpath (#498).
            case "path":
                Echo(Mapper.PathCommand(parts.Length > 1 ? parts[1] : ""));
                break;

            // Return portals (a connection marked "returns you to where you came from"):
            // show where each would take you now, or forget the remembered origins.
            case "portal": case "portals":
                if (parts.Length > 1 && parts[1].Equals("clear", StringComparison.OrdinalIgnoreCase))
                {
                    Mapper.PortalOrigins.Clear();
                    Echo("[mapper] Portal origins cleared.");
                }
                else if (Mapper.PortalOrigins.Origins.Count == 0)
                    Echo("[mapper] No portal origin remembered — a return portal is used only after you enter a zone through a portal.");
                else
                    foreach (var kv in Mapper.PortalOrigins.Origins)
                        Echo($"[mapper] Return portal in {kv.Key} → {kv.Value.Zone} room {kv.Value.Room}");
                break;

            default:
                Echo("[mapper] Usage: #mapper reset | save | load | clear | zone [<id|name>] | " +
                     "color <bg|text> <colour> | allowdupes [on|off] | record [on|off] | " +
                     "tag add|remove <tag> | tag list | tags | note [<text>] | path <room id> | portal [clear]");
                break;
        }
    }

    private void HandleMapperColor(string[] parts, Action<string> echo)
    {
        if (parts.Length < 3) { echo("[mapper] Usage: #mapper color <bg|text> <colour>"); return; }
        if (!Avalonia.Media.Color.TryParse(parts[2], out var c)) { echo($"[mapper] Not a colour: {parts[2]}"); return; }
        switch (parts[1].ToLowerInvariant())
        {
            case "bg": case "background": Mapper.MapBackground = c; echo($"[mapper] Map background: {parts[2]}"); break;
            case "text": case "fg": case "foreground": Mapper.MapTextColor = c; echo($"[mapper] Map text colour: {parts[2]}"); break;
            default: echo("[mapper] Usage: #mapper color <bg|text> <colour>"); break;
        }
    }

    /// <summary>Everything after the first whitespace-delimited token of
    /// <paramref name="args"/>, original spacing and case intact — for
    /// subcommands whose argument is free text (a room note).</summary>
    private static string RestAfterFirstToken(string? args)
    {
        var s = (args ?? string.Empty).TrimStart();
        var cut = s.IndexOfAny(new[] { ' ', '\t' });
        return cut < 0 ? string.Empty : s[(cut + 1)..].Trim();
    }

    /// <summary>Parse an on/off/toggle flag argument; anything unrecognised toggles.</summary>
    private static bool ParseOnOff(string token, bool current) => token.ToLowerInvariant() switch
    {
        "on" or "true" or "yes" or "1"  => true,
        "off" or "false" or "no" or "0" => false,
        _                               => !current,
    };

    internal void HandleLayoutCommand(string args)
    {
        var trimmed = (args ?? string.Empty).Trim();
        var split   = trimmed.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var sub     = split.Length > 0 ? split[0].ToLowerInvariant() : "list";
        var rest    = split.Length > 1 ? split[1].Trim() : string.Empty;

        switch (sub)
        {
            case "":
            case "list":    LayoutCmdList();              break;
            case "load":
            case "apply":   LayoutCmdLoad(rest);          break;
            case "save":    LayoutCmdSave(rest);          break;
            case "savedefault": LayoutCmdSaveDefault(rest); break;
            case "savesized": LayoutCmdSaveSized(rest);   break;
            case "default": LayoutCmdSetDefault(rest);    break;
            case "delete":
            case "remove":  LayoutCmdDelete(rest);        break;
            case "reset":   ResetLayoutCommand.Execute().Subscribe(); break;
            default:
                GameText.AddSystemLine(
                    "[layout] usage: #layout [list | load <name> | save [global|profile] <name> | savedefault [global|profile] | savesized [global|profile] | default <name> | delete <name> | reset]");
                break;
        }
    }

    private void LayoutCmdList()
    {
        var any = false;
        GameText.AddSystemLine("[layout] saved layouts:");
        if (_profileLayouts is not null)
            foreach (var n in _profileLayouts.List())
            {
                var def = string.Equals(n, ConnectedProfile?.DefaultLayoutName, StringComparison.OrdinalIgnoreCase) ? "  ★ default" : "";
                GameText.AddSystemLine($"  {n}  (profile){def}");
                any = true;
            }
        foreach (var n in _globalLayouts.List())
        {
            var def = string.Equals(n, Display.GlobalDefaultLayout, StringComparison.OrdinalIgnoreCase) ? "  ★ default" : "";
            GameText.AddSystemLine($"  {n}  (global){def}");
            any = true;
        }
        if (!any) GameText.AddSystemLine("  (none saved)");
    }

    /// <summary>Resolve a layout name to its store + scope — profile first
    /// (when connected), then global. Null if not found in either.</summary>
    private (Settings.LayoutStore Store, LayoutScope Scope)? ResolveLayout(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (_profileLayouts is not null && _profileLayouts.Exists(name))
            return (_profileLayouts, LayoutScope.Profile);
        if (_globalLayouts.Exists(name))
            return (_globalLayouts, LayoutScope.Global);
        return null;
    }

    /// <summary>Genie 4's layout file extension, which its scripts type:
    /// <c>#layout load default.layout</c>.</summary>
    private const string Genie4LayoutExtension = ".layout";

    /// <summary>
    /// The layout <c>#layout load</c> means by <paramref name="typed"/>, with the
    /// name it is stored under (public #507). A name is tried as typed first, so
    /// every name that loaded before still loads the same layout. Then, as a
    /// Genie 4 script writes it:
    /// <list type="bullet">
    /// <item>without a trailing <c>.layout</c>: Genie 4 added the extension to
    /// a bare name, so its scripts use either form;</item>
    /// <item><c>default</c> is the default layout: the connected profile's own,
    /// then the global one the user set;</item>
    /// <item>as <c>G4 &lt;name&gt;</c>, the name the Genie 4 import gives a
    /// layout it brings over;</item>
    /// <item>for <c>default</c>, last, the shipped global default.</item>
    /// </list>
    /// Each name is looked up in the profile's layouts first, then the shared.
    /// </summary>
    private (Settings.LayoutStore Store, LayoutScope Scope, string Name)? ResolveLayoutForLoad(string typed)
    {
        (Settings.LayoutStore, LayoutScope, string)? Find(string? name)
            => !string.IsNullOrWhiteSpace(name) && ResolveLayout(name) is { } hit
                ? (hit.Store, hit.Scope, name) : null;

        typed = typed.Trim();
        if (Find(typed) is { } exact) return exact;

        var bare = typed.EndsWith(Genie4LayoutExtension, StringComparison.OrdinalIgnoreCase)
            ? typed[..^Genie4LayoutExtension.Length].TrimEnd()
            : typed;
        if (bare.Length == 0) return null;
        if (!ReferenceEquals(bare, typed) && Find(bare) is { } stripped) return stripped;

        var isDefault = string.Equals(bare, "default", StringComparison.OrdinalIgnoreCase);
        if (isDefault)
        {
            if (Find(ConnectedProfile?.DefaultLayoutName) is { } own) return own;
            if (HasUserGlobalDefaultLayout() && Find(Display.GlobalDefaultLayout) is { } global) return global;
        }

        // The import names a layout from its file, so ask it with the file name.
        if (Find(Settings.Genie4LayoutConverter.ImportedName(bare + Genie4LayoutExtension)) is { } imported)
            return imported;

        return isDefault ? Find(Display.GlobalDefaultLayout) : null;
    }

    private void LayoutCmdLoad(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) { GameText.AddSystemLine("[layout] usage: #layout load <name>"); return; }
        if (ResolveLayoutForLoad(name) is not { } hit) { GameText.AddSystemLine($"[layout] not found: '{name}'"); return; }
        // The layout's version for this window size first, as Genie 4 did (public #493).
        var forSize = "";
        if (!Settings.SizedLayoutNames.IsSized(hit.Name)
            && MainWindowSize() is { } size
            && FindSizedLayout(hit.Name, size) is { } sized)
        {
            hit = (sized.Store, sized.Scope, sized.Name);
            forSize = ", saved for this window size";
        }
        var loaded = hit.Store.Load(hit.Name);
        if (loaded is null) { GameText.AddSystemLine($"[layout] could not read '{hit.Name}'"); return; }
        ApplyLayout(loaded, hit.Store);
        GameText.AddSystemLine($"[layout] loaded '{hit.Name}'{(hit.Scope == LayoutScope.Global ? " (global)" : "")}{forSize}");
    }

    private void LayoutCmdSave(string rest)
    {
        var scope = LayoutScope.Profile;
        var name  = rest;

        // Optional leading scope word, but only when a name follows it — so a
        // layout literally named "global"/"profile" can still be saved.
        var sp = rest.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (sp.Length == 2)
        {
            var first = sp[0].ToLowerInvariant();
            if (first is "global" or "profile")
            {
                scope = first == "global" ? LayoutScope.Global : LayoutScope.Profile;
                name  = sp[1].Trim();
            }
        }

        if (string.IsNullOrWhiteSpace(name)) { GameText.AddSystemLine("[layout] usage: #layout save [global|profile] <name>"); return; }

        Settings.LayoutStore store;
        if (scope == LayoutScope.Profile && _profileLayouts is not null)
            store = _profileLayouts;
        else
        {
            if (scope == LayoutScope.Profile)
                GameText.AddSystemLine("[layout] no profile connected — saving to global.");
            store = _globalLayouts;
        }

        var layout  = CaptureCurrentLayout();
        layout.Name = name.Trim();
        store.Save(layout);
        RememberLoadedLayout(layout.Name, store);
        RefreshSavedLayoutList();
        GameText.AddSystemLine($"[layout] saved '{layout.Name}' ({(ReferenceEquals(store, _profileLayouts) ? "profile" : "global")})");
    }

    /// <summary>Name Save Default Layout uses when there is no other.</summary>
    internal const string DefaultLayoutSaveName = "Default";

    /// <summary>
    /// Layout ▸ Save Default Layout and <c>#layout savedefault</c>: save what is
    /// on screen as the layout applied on connect, in one step. Genie 4's item
    /// of that name wrote its one default layout file. Here the layout goes to
    /// the connected profile, or to the global set when no saved profile is
    /// connected, and is marked as that one's default.
    /// </summary>
    internal void SaveDefaultLayout(LayoutScope? scope = null)
    {
        if (scope == LayoutScope.Profile && !DefaultLayoutGoesToProfile)
        {
            GameText.AddSystemLine(
                "[layout] no saved profile is connected, so there is no character default to save. " +
                "#layout savedefault global saves the default for all characters.");
            return;
        }

        var layout = CaptureCurrentLayout();

        if (scope != LayoutScope.Global && ConnectedProfile is { } profile && _profileLayouts is { } own)
        {
            // Another window may have moved this profile's default, or deleted
            // the profile. Read first: the name is chosen from what is on
            // disk, and a deleted profile is not changed and written back.
            RefreshProfiles();
            if (!ProfileStillSaved(profile, "the default layout")) return;
            layout.Name = NameForDefaultLayout(profile.DefaultLayoutName, own);
            own.Save(layout);
            profile.DefaultLayoutName = layout.Name;
            SaveProfiles();
            RememberLoadedLayout(layout.Name, own);
            GameText.AddSystemLine($"[layout] saved '{layout.Name}' as this profile's default.");
        }
        else
        {
            layout.Name = NameForDefaultLayout(Display.GlobalDefaultLayout, _globalLayouts);
            _globalLayouts.Save(layout);
            Display.GlobalDefaultLayout = layout.Name;
            Display.Save(_displayPath);
            RememberLoadedLayout(layout.Name, _globalLayouts);
            if (DefaultLayoutGoesToProfile)
            {
                // Read first, as above: another window may have changed the
                // profile's own default, which wins over the global one.
                RefreshProfiles();
                var ownDefault = ConnectedProfile?.DefaultLayoutName;
                GameText.AddSystemLine(string.IsNullOrWhiteSpace(ownDefault)
                    ? $"[layout] saved '{layout.Name}' as the default for all characters."
                    : $"[layout] saved '{layout.Name}' as the default for all characters. " +
                      $"This character keeps its own default, '{ownDefault}'.");
            }
            else
                GameText.AddSystemLine($"[layout] no profile connected — saved '{layout.Name}' as the global default.");
        }

        RefreshSavedLayoutList();
    }

    /// <summary>
    /// After <see cref="RefreshProfiles"/>: false, with a line saying why, when
    /// another window has deleted <paramref name="profile"/>. A change to it is
    /// not written then, so reporting it as saved would be wrong (public #533).
    /// Covers the window still connected on it (the profile is held) and one
    /// that has disconnected since (the refresh has dropped it).
    /// </summary>
    private bool ProfileStillSaved(ConnectionProfile profile, string what)
    {
        if (Profiles.IsSaved(profile.Id)) return true;
        GameText.AddSystemLine(
            $"[layout] the profile '{profile.Name}' was deleted in another Genie window, so {what} was not saved to it.");
        return false;
    }

    /// <summary>True when Save Default Layout writes to the connected profile,
    /// false when it writes the global default.</summary>
    private bool DefaultLayoutGoesToProfile => ConnectedProfile is not null && _profileLayouts is not null;

    /// <summary>Show Save Default Layout ▸ For &lt;Character&gt;: only with a
    /// saved profile connected (public #506).</summary>
    public bool CanSaveDefaultForCharacter => DefaultLayoutGoesToProfile;

    /// <summary>That item's header, "For Renucci". An underscore in the name is
    /// doubled so the menu shows it instead of taking it as an access key.</summary>
    public string SaveDefaultForCharacterHeader
    {
        get
        {
            var p = ConnectedProfile;
            var name = !string.IsNullOrWhiteSpace(p?.CharacterName) ? p!.CharacterName : p?.Name;
            return string.IsNullOrWhiteSpace(name) ? "For This _Character" : $"For {name!.Replace("_", "__")}";
        }
    }

    /// <summary><c>#layout savedefault [global|profile]</c>: with no word it
    /// saves where the menu's single item used to, the connected profile, else
    /// the global default.</summary>
    private void LayoutCmdSaveDefault(string rest)
    {
        switch (rest.Trim().ToLowerInvariant())
        {
            case "":        SaveDefaultLayout();                     break;
            case "global":  SaveDefaultLayout(LayoutScope.Global);   break;
            case "profile": SaveDefaultLayout(LayoutScope.Profile);  break;
            default:
                GameText.AddSystemLine("[layout] usage: #layout savedefault [global|profile]");
                break;
        }
    }

    // ── Sized layouts (public #493) ──────────────────────────────────────────
    // A layout saved for one size of the main window, named after the layout it
    // stands in for: "Default 1920x1017". Genie loads it by itself at startup,
    // on connect and when the window is maximised, and #layout load tries it
    // before the plain layout, as Genie 4 did.

    /// <summary>The main window's size, rounded, while there is a window.</summary>
    internal (int Width, int Height)? MainWindowSize()
    {
        if (CaptureWindowGeometry is not { } capture) return null;
        var g = capture();
        var w = (int)Math.Round(g.Width);
        var h = (int)Math.Round(g.Height);
        return w > 0 && h > 0 ? (w, h) : null;
    }

    /// <summary>The name a sized default is saved under for <paramref name="scope"/>:
    /// the profile's own default, else the global default, else "Default".</summary>
    private string DefaultLayoutBaseName(LayoutScope scope)
    {
        if (scope == LayoutScope.Profile && ConnectedProfile?.DefaultLayoutName is { } own && !string.IsNullOrWhiteSpace(own))
            return Settings.SizedLayoutNames.BaseName(own);
        var global = Display.GlobalDefaultLayout;
        return Settings.SizedLayoutNames.BaseName(string.IsNullOrWhiteSpace(global) ? DefaultLayoutSaveName : global);
    }

    /// <summary><paramref name="baseName"/>'s layout for a window of
    /// <paramref name="size"/>, the profile's own first, as a name is looked up.</summary>
    private (Settings.LayoutStore Store, LayoutScope Scope, string Name)? FindSizedLayout(string baseName, (int Width, int Height) size)
    {
        var name = Settings.SizedLayoutNames.Name(baseName, size.Width, size.Height);
        return ResolveLayout(name) is { } hit ? (hit.Store, hit.Scope, name) : null;
    }

    /// <summary>The default layout saved for this window's size, for a connect
    /// on <paramref name="profile"/>: its own default's, then the global one's.</summary>
    private (Settings.LayoutStore Store, LayoutScope Scope, string Name)? SizedDefaultLayout(ConnectionProfile? profile)
    {
        if (MainWindowSize() is not { } size) return null;
        if (profile?.DefaultLayoutName is { } own && !string.IsNullOrWhiteSpace(own)
            && FindSizedLayout(own, size) is { } ownSized)
            return ownSized;
        return FindSizedLayout(DefaultLayoutBaseName(LayoutScope.Global), size);
    }

    /// <summary>
    /// Layout ▸ Save Sized Default Layout and <c>#layout savesized</c>: save what
    /// is on screen as the default layout for the main window's current size.
    /// It goes where Save Default Layout's would, the connected profile or the
    /// global set, under the default's name and the size. The default itself is
    /// left as it is: the sized one is tried first when the window is that size.
    /// </summary>
    internal void SaveSizedDefaultLayout(LayoutScope? scope = null)
    {
        if (scope == LayoutScope.Profile && !DefaultLayoutGoesToProfile)
        {
            GameText.AddSystemLine(
                "[layout] no saved profile is connected, so there is no character default to save. " +
                "#layout savesized global saves the sized default for all characters.");
            return;
        }
        if (MainWindowSize() is not { } size)
        {
            GameText.AddSystemLine("[layout] the window's size isn't known yet, so no sized layout was saved.");
            return;
        }

        var toProfile = scope != LayoutScope.Global && DefaultLayoutGoesToProfile;
        if (toProfile)
        {
            var profile = ConnectedProfile!;
            RefreshProfiles();
            if (!ProfileStillSaved(profile, "the sized default layout")) return;
        }
        var store = toProfile ? _profileLayouts! : _globalLayouts;

        var layout  = CaptureCurrentLayout();
        layout.Name = Settings.SizedLayoutNames.Name(
            DefaultLayoutBaseName(toProfile ? LayoutScope.Profile : LayoutScope.Global), size.Width, size.Height);
        store.Save(layout);
        RememberLoadedLayout(layout.Name, store);
        RefreshSavedLayoutList();
        GameText.AddSystemLine(
            $"[layout] saved '{layout.Name}' {(toProfile ? "for this character" : "for all characters")}. " +
            $"It loads by itself when Genie's window is {size.Width}x{size.Height}.");
    }

    /// <summary><c>#layout savesized [global|profile]</c>, as savedefault.</summary>
    private void LayoutCmdSaveSized(string rest)
    {
        switch (rest.Trim().ToLowerInvariant())
        {
            case "":        SaveSizedDefaultLayout();                    break;
            case "global":  SaveSizedDefaultLayout(LayoutScope.Global);  break;
            case "profile": SaveSizedDefaultLayout(LayoutScope.Profile); break;
            default:
                GameText.AddSystemLine("[layout] usage: #layout savesized [global|profile]");
                break;
        }
    }

    /// <summary>
    /// When the window has opened and when it is maximised: load the layout
    /// saved for its size, if there is one. That is the sized version of the
    /// layout on screen, or of the default when none is loaded. Genie 4 did this
    /// on maximise only; nothing happens when there is no sized layout, or it
    /// is already the one on screen. True when one was loaded.
    /// </summary>
    internal bool ApplySizedLayoutForWindow()
    {
        if (MainWindowSize() is not { } size) return false;
        var loaded   = LoadedLayoutName();
        var baseName = !string.IsNullOrWhiteSpace(loaded)
            ? Settings.SizedLayoutNames.BaseName(loaded)
            : DefaultLayoutBaseName(ConnectedProfile is not null ? LayoutScope.Profile : LayoutScope.Global);
        if (FindSizedLayout(baseName, size) is not { } hit) return false;
        if (string.Equals(_loadedLayoutName, hit.Name, StringComparison.OrdinalIgnoreCase)
            && _loadedLayoutFolder == hit.Store.Folder)
            return false;
        if (hit.Store.Load(hit.Name) is not { } layout) return false;
        ApplyLayout(layout, hit.Store);
        GameText.AddSystemLine($"[layout] loaded '{hit.Name}', saved for this window size.");
        return true;
    }

    /// <summary>The layout on screen keeps its name; with none loaded, the
    /// current default is saved over; with neither, a new one is made. A
    /// layout deleted or renamed elsewhere is not "none loaded":
    /// what is on screen came from it and not from the current default, so a
    /// new one is made and the default's file is left alone. A shipped
    /// name is skipped unless saving back to the profile's own file. The new one is "Default", or
    /// "Default 2" and so on when <paramref name="store"/> already holds a
    /// layout of that name: that one was not asked for and is left alone. The
    /// same goes for a layout that is not <paramref name="store"/>'s own, one
    /// browsed from a file or loaded from the other store: a layout that only
    /// shares its name is not it, so "Hunting" is saved as "Hunting 2".</summary>
    private string NameForDefaultLayout(string? currentDefault, Settings.LayoutStore store)
    {
        bool Usable(string? name) => !string.IsNullOrWhiteSpace(name) && !_globalLayouts.IsBuiltIn(name);

        if (LoadedLayoutLeftItsStore()) return FreeLayoutName(DefaultLayoutSaveName, store);
        if (_loadedLayoutName is { Length: > 0 } loadedName)
        {
            // A sized layout on screen (public #493) stands in for its plain
            // one, so the default is saved under the plain name, not as a
            // second layout for that one size.
            var loaded = Settings.SizedLayoutNames.BaseName(loadedName);
            // A profile can have its own Shadowveil. Saving that file again
            // does not hide the global built-in or replace a different default.
            if (store.Folder == _loadedLayoutFolder && !store.IsBuiltIn(loaded)) return loaded;
            if (Usable(loaded)) return FreeLayoutName(loaded, store);
        }
        if (Usable(currentDefault)) return currentDefault!;
        return FreeLayoutName(DefaultLayoutSaveName, store);
    }

    private static string FreeLayoutName(string name, Settings.LayoutStore store)
    {
        var free = name;
        for (var n = 2; store.Exists(free); n++)
            free = $"{name} {n}";
        return free;
    }

    /// <summary>Folder of the store the loaded layout was in when it was loaded
    /// or saved; null for one that was in none, as a file browsed from elsewhere
    /// is. The name does not say which: the profile and the shared set can each
    /// hold a "Hunting".</summary>
    private string? _loadedLayoutFolder;

    private void RememberLoadedLayout(string? name, Settings.LayoutStore? store)
    {
        _loadedLayoutName   = name;
        _loadedLayoutFolder = store?.Folder;
    }

    /// <summary>True when the store the loaded layout was in no longer holds
    /// it: deleted here, deleted or renamed by another window, or
    /// the store was another profile's. A layout of that name in another store
    /// does not count. Asked at each use and changes nothing: a layout saved
    /// again under its name is the loaded one again.</summary>
    private bool LoadedLayoutLeftItsStore()
        => _loadedLayoutName is { Length: > 0 } name && _loadedLayoutFolder is not null
           && !(LoadedLayoutStore()?.Exists(name) ?? false);

    /// <summary>The loaded layout's name while its store holds it.</summary>
    private string? LoadedLayoutName() => LoadedLayoutLeftItsStore() ? null : _loadedLayoutName;

    /// <summary>The store the loaded layout was in, when this window still has it.</summary>
    private Settings.LayoutStore? LoadedLayoutStore()
        => _loadedLayoutFolder is null ? null
         : _profileLayouts is { } own && own.Folder == _loadedLayoutFolder ? own
         : _globalLayouts.Folder == _loadedLayoutFolder ? _globalLayouts
         : null;

    private void LayoutCmdSetDefault(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) { GameText.AddSystemLine("[layout] usage: #layout default <name>"); return; }
        if (ResolveLayout(name) is not { } hit) { GameText.AddSystemLine($"[layout] not found: '{name}'"); return; }

        if (hit.Scope == LayoutScope.Profile)
        {
            if (ConnectedProfile is null) { GameText.AddSystemLine("[layout] no connected profile to set a default on."); return; }
            // A profile another window deleted goes from the list first, or is
            // held while connected. Changed before that, it would read as
            // edited here and be written back.
            RefreshProfiles();
            if (!ProfileStillSaved(ConnectedProfile, "the default layout")) return;
            ConnectedProfile.DefaultLayoutName = name;
            SaveProfiles();
            GameText.AddSystemLine($"[layout] '{name}' is now this profile's default.");
        }
        else
        {
            Display.GlobalDefaultLayout = name;
            Display.Save(_displayPath);
            GameText.AddSystemLine($"[layout] '{name}' is now the global default.");
        }
    }

    private void LayoutCmdDelete(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) { GameText.AddSystemLine("[layout] usage: #layout delete <name>"); return; }
        if (ResolveLayout(name) is not { } hit) { GameText.AddSystemLine($"[layout] not found: '{name}'"); return; }

        // Shipped built-ins: only a user save that shadows one can be deleted
        // (which reverts to the shipped version); the shipped file itself stays.
        if (hit.Scope == LayoutScope.Global
            && _globalLayouts.IsBuiltIn(name) && !_globalLayouts.HasUserCopy(name))
        {
            GameText.AddSystemLine($"[layout] '{name}' is a built-in layout that ships with Genie — it can't be deleted.");
            return;
        }
        if (hit.Scope == LayoutScope.Global && _globalLayouts.IsBuiltIn(name))
        {
            _globalLayouts.Delete(name);
            RefreshSavedLayoutList();
            GameText.AddSystemLine($"[layout] reverted '{name}' to the shipped version.");
            return;
        }

        // Clear a default pointing at the deleted layout. The profile is read
        // again first: another window may have set or moved its default, or
        // deleted the profile.
        if (hit.Scope == LayoutScope.Profile && ConnectedProfile is not null) RefreshProfiles();
        if (hit.Scope == LayoutScope.Profile && ConnectedProfile is not null
            && string.Equals(ConnectedProfile.DefaultLayoutName, name, StringComparison.OrdinalIgnoreCase))
        {
            ConnectedProfile.DefaultLayoutName = "";
            SaveProfiles();
        }
        else if (hit.Scope == LayoutScope.Global
            && string.Equals(Display.GlobalDefaultLayout, name, StringComparison.OrdinalIgnoreCase))
        {
            Display.GlobalDefaultLayout = "";
            Display.Save(_displayPath);
        }

        hit.Store.Delete(name);
        RefreshSavedLayoutList();
        GameText.AddSystemLine($"[layout] deleted '{name}'");
    }

    /// <param name="typed">False when a script, trigger, alias or macro wrote
    /// the line into the command bar (<see cref="CommandViewModel.TextFromProgram"/>).</param>
    private Task SendCommand(string cmd, bool typed = true)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return Task.CompletedTask;

        // Cold #connect / #reconnect / #lichconnect typed as the FIRST action:
        // handle it before the core is built so the chosen profile's data root is
        // honored when the core is first constructed (the persistent core's data
        // root is fixed at build time). Once a core exists these verbs flow through
        // ProcessInput → CommandEngine → ConnectRequested → HandleConnectRequest.
        if (_core is null && TryHandleColdConnect(cmd))
            return Task.CompletedTask;

        // Persistent core: build it on first use so commands, scripts, #var/#class,
        // aliases, triggers etc. all work while disconnected — a logon script can
        // set variables, toggle trigger classes, then #connect (issue #88). Built
        // with the default data root; a subsequent connect to a custom-root profile
        // warns rather than relocating (see WarnIfDataRootMismatch). The eager flag
        // loads the user's saved global rules so this very first offline command /
        // logon script sees them, not empty engines (M4).
        EnsureCoreBuilt(null, eagerLoadOfflineRules: true);

        // Typed user input cancels any in-flight auto-walk — per the
        // compliance review, "any non-map-click input cancels." The
        // user has taken manual control of the session; respecting
        // that immediately keeps the walker on the responsive side
        // of DR policy. Cancel BEFORE dispatching the typed input
        // so the cancelled walk doesn't try to send a stale step
        // when the next room-change fires.
        if (Mapper.AutoWalk?.Current is not null)
            Mapper.AutoWalk.Cancel("user took manual command");

        // Policy guard for auto-reconnect: the user has actively driven this
        // session, so a later unexpected drop may be auto-reconnected.
        _userInputSinceConnect = true;

        // The command line is the one place input is typed: only it may set a
        // setting that starts a program or sends the login elsewhere (#config).
        // A line a program put in the bar is not typed, Enter or not.
        if (typed) _core!.ProcessInput(cmd, typed: true);
        else _core!.ProcessInput(cmd, typed: false, origin: CommandBarOrigin);
        return Task.CompletedTask;
    }

    /// <summary>Names a submitted line a program wrote into the command bar, in a
    /// refusal ("This came from a line ...") and in <c>#config tracesends</c>.</summary>
    public const string CommandBarOrigin = "line a script, trigger, alias or macro put in the command bar";

    /// <summary>
    /// Recognize a <c>#connect</c> / <c>#reconnect</c> / <c>#lichconnect</c> typed
    /// while disconnected (no live core to route it through) and drive the same
    /// <see cref="HandleConnectRequest"/> path the in-core command wire uses.
    /// Returns <c>true</c> when the input was a connect verb (handled), <c>false</c>
    /// otherwise so the caller can hint that there's nothing to run while
    /// disconnected. Uses the default command char <c>#</c> — the configurable
    /// char only matters once a core (and its config) exists.
    /// </summary>
    private bool TryHandleColdConnect(string cmd)
    {
        var trimmed = cmd.TrimStart();
        if (trimmed.Length == 0 || trimmed[0] != '#') return false;

        var parts = Genie.Core.Parsing.ArgumentParser.ParseArgs(trimmed[1..]);
        if (parts.Count == 0) return false;

        var verb = parts[0].ToLowerInvariant();
        if (verb is not ("connect" or "reconnect" or "lichconnect" or "lconnect" or "lc")) return false;

        IReadOnlyList<string> args = verb == "reconnect"
            ? System.Array.Empty<string>()
            : parts.Skip(1).ToList();
        var req = new Genie.Core.Commanding.ConnectRequest(
            args, IsLich: verb is "lichconnect" or "lconnect" or "lc");
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = HandleConnectRequest(req));
        return true;
    }

    /// <summary>
    /// Interpret a <see cref="Genie.Core.Commanding.ConnectRequest"/> (Genie 4
    /// grammar: 0 args = reconnect last, 1 arg = saved profile by name, 4 args =
    /// explicit <c>account password character game</c>) and drive the connection,
    /// disconnecting any live session first. The Lich variant (<c>#lc</c>) is
    /// Genie 4's: with credentials it logs in and hands the key to the Lich proxy
    /// (<see cref="ConnectionMode.LichProxy"/>); a headless Lich profile, a profile
    /// without a password, or lichargs for a Lich that logs in itself attach to
    /// a headless Lich (<see cref="Genie.Core.Commanding.ConnectRequest.ModeForProfile"/>).
    /// The choice is made in <see cref="ResolveConnectRequest"/>.
    /// </summary>
    internal async Task HandleConnectRequest(Genie.Core.Commanding.ConnectRequest req)
    {
        var (cfg, profile, error) = ResolveConnectRequest(req);
        if (cfg is null)
        {
            GameText.AddSystemLine(error!);
            return;
        }

        var who = string.IsNullOrWhiteSpace(cfg.CharacterName) ? "last session" : cfg.CharacterName;
        GameText.AddSystemLine($"[connect] connecting {who}...");

        // An explicit connect supersedes any pending auto-reconnect.
        CancelPendingReconnect();

        try
        {
            await ReplaceSessionAsync(cfg, profile);
        }
        catch (Exception ex)
        {
            ErrorLog.Log("HandleConnectRequest", ex);
            GameText.AddSystemLine($"[connect] failed: {ex.Message}");
        }
    }

    /// <summary>
    /// The connection a <see cref="Genie.Core.Commanding.ConnectRequest"/> asks
    /// for (the grammar is on <see cref="HandleConnectRequest"/>), or null with
    /// the line to show when it can't be made. Connects nothing.
    /// </summary>
    internal (ConnectionConfig? cfg, ConnectionProfile? profile, string? error) ResolveConnectRequest(
        Genie.Core.Commanding.ConnectRequest req)
    {
        var args = req.Args;
        ConnectionConfig?  cfg;
        ConnectionProfile? profile = null;

        switch (args.Count)
        {
            case 0:   // reconnect the last session
                if (LastConnectionConfig is null)
                {
                    return (null, null, "[connect] nothing to reconnect to — connect once first.");
                }
                cfg     = LastConnectionConfig;
                profile = ConnectedProfile;
                break;

            case 1:   // saved profile by name
            {
                var name = args[0];
                profile = Profiles.Profiles.FirstOrDefault(p =>
                    string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
                if (profile is null)
                {
                    return (null, null, $"[connect] no profile named '{name}'.");
                }
                cfg = ConfigFromProfile(profile);
                // #lc <profile>, as in Genie 4: log in through the Lich proxy when
                // the profile has the credentials, unless lichargs are set up for a
                // Lich that logs in itself (ConnectRequest.ModeForProfile). lichargs
                // live on the core, so build it now; ConnectAsync then finds it built.
                if (req.IsLich) EnsureCoreBuilt(profile);
                cfg = cfg with
                {
                    Mode = Genie.Core.Commanding.ConnectRequest.ModeForProfile(
                        cfg.Mode, req.IsLich, hasPassword: cfg.AccountPassword.Length > 0,
                        lichArguments: _core?.Config.LichArguments),
                };
                break;
            }

            case 4:   // explicit: account password character game
                // #lc with credentials is Genie 4's #lc: Genie logs in and sends
                // the key to Lich (LichProxy). Attaching to a headless Lich would
                // throw the credentials away.
                cfg = new ConnectionConfig
                {
                    Mode            = Genie.Core.Commanding.ConnectRequest.ModeForCredentials(req.IsLich),
                    SgeHost         = "eaccess.play.net",
                    SgePort         = 7900,
                    AccountName     = args[0],
                    AccountPassword = args[1],
                    CharacterName   = args[2],
                    GameCode        = args[3],
                };
                break;

            default:
                return (null, null,
                    "[connect] usage: #connect <profile> | #connect account password character game " +
                    "(use a saved profile to keep your password out of scripts)");
        }

        return (cfg, profile, null);
    }

    /// <summary>
    /// Resolves the external editor for opening script/config files and launches
    /// it on <paramref name="file"/>. Preference ladder, first that launches wins:
    /// <list type="number">
    ///   <item>Display Settings → Editor Path (<see cref="DisplaySettings.EditorPath"/>)</item>
    ///   <item><c>#config editor</c> (<see cref="Genie.Core.Config.GenieConfig.Editor"/>) — Genie 4 parity</item>
    ///   <item>OS default plain-text editor (notepad / <c>open -t</c> / xdg-open)</item>
    /// </list>
    /// Each configured candidate is launched inside try/catch; if it throws (stale
    /// path, or the Windows-only <c>"notepad.exe"</c> default on macOS/Linux) the
    /// next rung is attempted. A bare executable name (e.g. <c>code</c>,
    /// <c>notepad++.exe</c>) resolves via PATH because <c>UseShellExecute=false</c>.
    /// Never shell-launches the file directly: the Windows shell association for
    /// <c>.cmd</c> would EXECUTE it instead of opening it for editing (issue #63).
    /// Returns a human-readable description of whatever launched.
    /// </summary>
    private string LaunchExternalEditor(string file)
    {
        // Normalize once so every rung — custom/config candidates and the OS
        // default — passes the editor the same absolute path.
        var fullPath = System.IO.Path.GetFullPath(file);

        // 1) explicit GUI override, then 2) the #config editor value.
        foreach (var candidate in new[] { Display.EditorPath, _core?.Config?.Editor })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            try
            {
                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(candidate)
                    { UseShellExecute = false, ArgumentList = { fullPath } });
                return candidate;
            }
            catch (Exception ex)
            {
                // Stale path or wrong-OS default — log and fall to the next rung.
                Diagnostics.ErrorLog.Log($"LaunchExternalEditor({candidate})", ex);
            }
        }

        // 3) OS default plain-text editor (see Genie.Core.Runtime.FileBrowser
        // for the platform ladder and the ArgumentList spaces rationale).
        System.Diagnostics.Process.Start(Genie.Core.Runtime.FileBrowser.BuildOpenInDefaultTextEditorInfo(fullPath));
        return "OS default";
    }

    /// <summary>Script file extensions the engine accepts, in lookup priority
    /// order: <c>.cmd</c> (Genie/Wizard dialect), <c>.inc</c> (include helpers),
    /// <c>.js</c> (JavaScript array scripts). Used by <see cref="OpenScriptInEditor"/>
    /// for both existing-file lookup and the new-script type picker — keep in
    /// sync with <see cref="Views.NewScriptTypeDialog"/>.</summary>
    public static readonly string[] SupportedScriptExtensions = { ".cmd", ".inc", ".js" };

    /// <summary>
    /// Opens the named script in the built-in script editor, or — with
    /// <c>#config externaleditor on</c> — the user-configured external editor
    /// (Display Settings → Editor Path, then <c>#config editor</c>; see
    /// <see cref="LaunchExternalEditor"/> for the full ladder). Public #243.
    /// <para>
    /// Lookup is the one a script start uses
    /// (<see cref="Genie.App.ScriptEditing.ScriptEditRouter.ResolveExisting"/>): the
    /// typed name as-is, then the default extension, then <c>.cmd</c> →
    /// <c>.inc</c> → <c>.js</c>, the Scripts folder before the repo-scripts folder
    /// — so the editor opens the copy that actually runs. When no file exists the
    /// script is <b>created</b> in the Scripts folder first (Genie 4 <c>#edit</c>
    /// parity): the typed extension is used if given, else a small dialog asks
    /// which supported type to create. Cancelling the dialog creates nothing.
    /// </para>
    /// </summary>
    public async void OpenScriptInEditor(string name)
    {
        if (_core is null || string.IsNullOrWhiteSpace(name)) return;

        var dir = _core.Scripts.ScriptsDir;
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
        {
            GameText.AddSystemLine($"[editor] scripts directory not found: '{dir}'");
            return;
        }

        name = name.Trim();

        // Script names are bare basenames living directly under ScriptsDir.
        // Reject anything that could escape it (path separators, `..`, or a
        // rooted/drive-qualified path) before we ever touch the filesystem.
        if (!Genie.App.ScriptEditing.ScriptEditRouter.IsValidName(name))
        {
            GameText.AddSystemLine($"[editor] invalid script name: '{name}'");
            return;
        }

        // Did the user type an explicit supported extension (e.g. `foo.js`)?
        var typedExt = Path.GetExtension(name);
        var hasSupportedExt =
            SupportedScriptExtensions.Contains(typedExt, StringComparer.OrdinalIgnoreCase);
        var baseName = hasSupportedExt ? Path.GetFileNameWithoutExtension(name) : name;

        // Locate an existing file, exactly as a start of this name would.
        var candidate = Genie.App.ScriptEditing.ScriptEditRouter.ResolveExisting(_core.Scripts, name);

        // Not found → create it (Genie 4 #edit parity). Honour the typed
        // extension; otherwise ask which supported type to create.
        if (candidate is null)
        {
            var ext = hasSupportedExt
                ? typedExt.ToLowerInvariant()
                : await PromptForScriptTypeAsync(baseName);
            if (ext is null) return;  // user cancelled the type picker

            candidate = Path.Combine(dir, baseName + ext);
            try
            {
                // Seed an empty file — parity with Genie 4's create-on-edit.
                File.WriteAllText(candidate, string.Empty);
                GameText.AddSystemLine($"[editor] created '{Path.GetFileName(candidate)}'");
            }
            catch (Exception ex)
            {
                ErrorLog.Log("OpenScriptInEditor.Create", ex);
                GameText.AddSystemLine(
                    $"[editor] could not create '{baseName + ext}': {ex.Message}");
                return;
            }
        }

        OpenScriptPath(candidate, "OpenScriptInEditor");
    }

    /// <summary>Open an already-resolved script file in the built-in editor or
    /// the external one (<see cref="EditRouter"/>), echoing the outcome.</summary>
    private void OpenScriptPath(string path, string logContext)
    {
        try
        {
            var route = EditRouter.Open(path);
            GameText.AddSystemLine(route == Genie.App.ScriptEditing.ScriptEditRoute.External
                ? $"[editor] opened '{Path.GetFileName(path)}' in the external editor"
                : $"[editor] opened '{Path.GetFileName(path)}'");
        }
        catch (Exception ex)
        {
            ErrorLog.Log(logContext, ex);
            GameText.AddSystemLine($"[editor] failed to open '{Path.GetFileName(path)}': {ex.Message}");
        }
    }

    /// <summary>Asks the user which supported script type to create for a new
    /// script, via <see cref="Views.NewScriptTypeDialog"/>. Returns the chosen
    /// extension (incl. dot) or null on cancel. When no desktop window is
    /// available (headless/tests) falls back to the default <c>.cmd</c> dialect
    /// rather than blocking.</summary>
    private async Task<string?> PromptForScriptTypeAsync(string baseName)
    {
        var owner = (Avalonia.Application.Current?.ApplicationLifetime
            as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is null) return ".cmd";

        return await Views.NewScriptTypeDialog.Show(owner, baseName);
    }

    /// <summary>
    /// Returns script-name completions for the given prefix, sorted
    /// alphabetically (case-insensitive). Used by the command bar's Tab-
    /// completion handler: typing <c>.MC</c> + Tab cycles through
    /// <c>MC_Setup</c>, <c>MC_Hunt</c>, etc.
    /// <para>
    /// Scans the current <c>ScriptsDir</c> for <c>*.cmd</c> and <c>*.inc</c>
    /// files (the two extensions our engine accepts) and returns the
    /// basename (without extension). An empty prefix returns ALL scripts
    /// so the user can cycle through the whole library by typing
    /// <c>.</c> + Tab.
    /// </para>
    /// </summary>
    public IReadOnlyList<string> GetScriptCompletions(string prefix)
    {
        if (_core is null) return Array.Empty<string>();
        var dir = _core.Scripts.ScriptsDir;
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            return Array.Empty<string>();

        try
        {
            return Directory.EnumerateFiles(dir)
                .Where(f =>
                {
                    var ext = Path.GetExtension(f);
                    return ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase)
                        || ext.Equals(".inc", StringComparison.OrdinalIgnoreCase)
                        || ext.Equals(".js",  StringComparison.OrdinalIgnoreCase);
                })
                .Select(f => Path.GetFileNameWithoutExtension(f) ?? "")
                .Where(n => !string.IsNullOrEmpty(n) &&
                            n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex)
        {
            ErrorLog.Log("GetScriptCompletions", ex);
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// Build the friendly echo string for a clicked <c>&lt;d cmd&gt;</c> link.
    /// DR's links carry server-bound item-exist-IDs like
    /// <c>get #49489411 in #49489410</c>, but the visible link text is the
    /// human-readable noun (<c>a tapered cutlass</c>). When the user clicks
    /// the link, the Game-window echo should show the noun-form rather than
    /// the IDs.
    /// <para>
    /// Approach: substitute the FIRST <c>#NNNN</c> occurrence with the link's
    /// visible text (the item being acted on), then substitute any further
    /// <c>#NNNN</c>s against <see cref="_containerNouns"/> — the per-session
    /// map populated from <c>&lt;container&gt;</c> events. The typical
    /// two-ID command <c>get #49489411 in #37666728</c> renders as
    /// <c>get a tapered cutlass in My Backpack</c>. IDs not in the dict
    /// (rare — a container we somehow missed at session start) fall back
    /// to the raw <c>#NNNN</c> form rather than guessing.
    /// </para>
    /// <para>
    /// If <paramref name="cmd"/> has no IDs at all (e.g.
    /// <c>&lt;d&gt;look around&lt;/d&gt;</c> bare-text links), the cmd IS
    /// the readable form and is returned unchanged.
    /// </para>
    /// </summary>
    private string BuildLinkEcho(string cmd, string displayText)
    {
        if (string.IsNullOrWhiteSpace(cmd))          return cmd;
        if (string.IsNullOrWhiteSpace(displayText))  return cmd;
        if (cmd.IndexOf('#') < 0)                    return cmd;

        var index = 0;
        return System.Text.RegularExpressions.Regex.Replace(
            cmd, @"#\d+", m =>
            {
                if (index++ == 0)
                    return displayText;
                return _containerNouns.TryGetValue(m.Value, out var title)
                    ? title
                    : m.Value;
            });
    }
}
