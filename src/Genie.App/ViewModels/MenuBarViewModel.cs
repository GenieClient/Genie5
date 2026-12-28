using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Dock.Model.Core;
using Genie.App.Diagnostics;
using Genie.App.Docking;
using Genie.App.Settings;
using Genie.Core;
using ReactiveUI;

namespace Genie.App.ViewModels;

/// <summary>
/// The menu-bar glue extracted from <see cref="MainWindowViewModel"/>
/// (public #606): the Edit ▸ Theme family, the Help menu (About / Changelog /
/// external links), the Alterations menu, the Plugins menu (list / load /
/// unload / enable and the <c>#plugin</c> verb bodies), the Window menu's
/// dynamic window lists, the simple Display-flag toggles (status bar, icon
/// bar, hands strip, roundtime position, …), the File ▸ Master Toggles
/// checkboxes, Layout ▸ Align Input, and the File ▸ Open Directory jumps.
///
/// <para>What stays on the host: the per-dockable toggle commands and
/// visibility flags (<c>MakeToggleCommand</c> and friends), windowed/tabbed
/// mode, the Script Bar position commands, Record Session / Mute Sounds
/// (they reconcile host state the title bar composes), and the
/// <c>#plugin</c> dispatcher itself (it also routes to the Updates feed
/// verbs). Host context arrives as injected delegates behind same-named
/// private shims so the moved bodies stay verbatim.</para>
/// </summary>
public sealed class MenuBarViewModel : ReactiveObject
{
    private readonly GameTextViewModel _gameText;
    private readonly AlterationsViewModel _alterations;
    private readonly Theming.ThemeService _themes;
    private readonly SessionLifecycleViewModel _session;
    private readonly ScriptingViewModel _scripting;
    private readonly DisplaySettings _display;
    private readonly string _displayPath;
    private readonly string _configDir;
    private readonly string _logsDir;
    private readonly Func<string> _pluginsDirAccessor;
    private readonly Func<GenieCore?> _coreAccessor;
    private readonly Func<IFactory?> _dockFactory;

    // Same-named shims so the moved bodies read exactly as they did on the host.
    private GameTextViewModel GameText => _gameText;
    private AlterationsViewModel Alterations => _alterations;
    private Theming.ThemeService Themes => _themes;
    private SessionLifecycleViewModel Session => _session;
    private ScriptingViewModel Scripting => _scripting;
    private DisplaySettings Display => _display;
    private string _pluginsDir => _pluginsDirAccessor();
    private GenieCore? _core => _coreAccessor();
    private IFactory? DockFactory => _dockFactory();

    // ── Edit ▸ Theme ────────────────────────────────────────────────────────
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

    /// <summary>Opens the community Discord invite in the user's default browser.
    /// Cross-platform via <c>UseShellExecute = true</c>; same pattern the parser
    /// uses for <c>&lt;a href&gt;</c> links from the game stream.</summary>
    public ReactiveCommand<Unit, Unit>                    OpenDiscordCommand       { get; }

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

    // ── Simple Display-flag toggles (Window / Layout / View menus) ──────────
    public ReactiveCommand<Unit, Unit>                    ToggleStatusBarCommand   { get; }
    public ReactiveCommand<Unit, Unit>                    ToggleIconBarCommand     { get; }
    /// <summary>Layout → Type-Ahead Counter. Shows/hides the pip counter beside the command input.</summary>
    public ReactiveCommand<Unit, Unit>                    ToggleTypeAheadCounterCommand { get; }

    /// <summary>View ▸ Window Banners (#302 / #320) — show or hide the accent bar
    /// above each docked panel group. Global rather than per-panel because the
    /// banner belongs to the dock GROUP, not the window: one banner sits over all
    /// ten stream dockables.</summary>
    public ReactiveCommand<Unit, Unit>                    ToggleWindowBannersCommand { get; }
    public ReactiveCommand<Unit, Unit>                    ToggleMagicPanelsCommand { get; }
    /// <summary>Layout → Combined Spell Timer: the spell box counts down in place of the separate cast bar.</summary>
    public ReactiveCommand<Unit, Unit>                    ToggleCombinedSpellTimerCommand { get; }
    public ReactiveCommand<Unit, Unit>                    ToggleZoneRoomIdCommand  { get; }
    public ReactiveCommand<Unit, Unit>                    ToggleZoneRoomNumberCommand { get; }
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
    /// <summary>Layout ▸ Icon Bar Position ▸ Top / Bottom (#349).</summary>
    public ReactiveCommand<Unit, Unit>                    IconBarToTopCommand      { get; }
    public ReactiveCommand<Unit, Unit>                    IconBarToBottomCommand   { get; }
    /// <summary>Layout ▸ Health Bar Position ▸ Top / Bottom (#349).</summary>
    public ReactiveCommand<Unit, Unit>                    StatusBarToTopCommand    { get; }
    public ReactiveCommand<Unit, Unit>                    StatusBarToBottomCommand { get; }

    // ── File ▸ Open Directory ───────────────────────────────────────────────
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

    /// <summary>Opens the user-data root ({AppData}/Genie5/ or the portable
    /// dir) — Genie 4's File ▸ Open Directory.</summary>
    public ReactiveCommand<Unit, Unit>                    OpenDataFolderCommand { get; }

    /// <summary>Opens the active config directory — the per-character profile
    /// dir when connected (Profiles/{Char}-{Acct}/), else the shared Config/.</summary>
    public ReactiveCommand<Unit, Unit>                    OpenConfigFolderCommand { get; }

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
    internal void SyncMasterTogglesFromConfig()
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
    internal void SyncAlignInputFromConfig()
    {
        if (_core is null) return;
        _syncingAlignInput = true;
        try { AlignInputToGame = _core.Config.SizeInputToGame; }
        finally { _syncingAlignInput = false; }
    }

    public MenuBarViewModel(
        GameTextViewModel gameText,
        AlterationsViewModel alterations,
        Theming.ThemeService themes,
        SessionLifecycleViewModel session,
        ScriptingViewModel scripting,
        DisplaySettings display,
        string displayPath,
        string configDir,
        string logsDir,
        Func<string> pluginsDir,
        Func<GenieCore?> core,
        Func<IFactory?> dockFactory)
    {
        _gameText           = gameText;
        _alterations        = alterations;
        _themes             = themes;
        _session            = session;
        _scripting          = scripting;
        _display            = display;
        _displayPath        = displayPath;
        _configDir          = configDir;
        _logsDir            = logsDir;
        _pluginsDirAccessor = pluginsDir;
        _coreAccessor       = core;
        _dockFactory        = dockFactory;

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

        ToggleKeepRoundTimeVisibleCommand = ReactiveCommand.Create(() =>
        {
            Display.KeepRoundTimeVisible = !Display.KeepRoundTimeVisible;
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

        OpenRecordingsFolderCommand = ReactiveCommand.Create(OpenRecordingsFolder);
        OpenLogInEditorCommand      = ReactiveCommand.Create(OpenLogInEditor);
        // File ▸ Open Directory: data root + active config dir (Logs/Maps/
        // Scripts/Plugins reuse their existing commands). The config dir is
        // read at click time so it tracks the per-character profile switch.
        OpenDataFolderCommand       = ReactiveCommand.Create(
            () => OpenFolder(Path.GetDirectoryName(_configDir)!, "OpenDataFolder"));
        OpenConfigFolderCommand     = ReactiveCommand.Create(
            () => OpenFolder(_core?.Config.ConfigProfileDir ?? _configDir, "OpenConfigFolder"));
    }

    // ── #plugin verb bodies (the dispatcher stays on the host) ──────────────

    internal void PluginCmdList()
    {
        GameText.AddSystemLine("[plugin] loaded:");
        var any = false;
        foreach (var p in _core!.Plugins.Plugins)
        {
            GameText.AddSystemLine($"  {p.Name} v{p.Version}  [{p.Id}]  {(p.Enabled ? "enabled" : "disabled")}{(_core.Plugins.IsVerified(p.Id) ? "  verified" : "")}");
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

    internal void PluginCmdSetEnabled(string idOrName, bool enabled)
    {
        if (string.IsNullOrWhiteSpace(idOrName)) { GameText.AddSystemLine($"[plugin] usage: #plugin {(enabled ? "enable" : "disable")} <id|name>"); return; }
        if (FindPlugin(idOrName) is not { } p) { GameText.AddSystemLine($"[plugin] not loaded: '{idOrName}'"); return; }
        p.Enabled = enabled;
        RefreshPluginList();
        GameText.AddSystemLine($"[plugin] '{p.Name}' {(enabled ? "enabled" : "disabled")}.");
    }

    internal void PluginCmdUnload(string idOrName)
    {
        if (string.IsNullOrWhiteSpace(idOrName)) { GameText.AddSystemLine("[plugin] usage: #plugin unload <id|name>"); return; }
        if (FindPlugin(idOrName) is not { } p) { GameText.AddSystemLine($"[plugin] not loaded: '{idOrName}'"); return; }
        _core!.Plugins.Unload(p.Id);
        RefreshPluginList();
        GameText.AddSystemLine($"[plugin] unloaded '{p.Id}'.");
    }

    internal void PluginCmdLoad(string file)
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
    internal void RefreshPluginList()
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
            }, verified: _core.Plugins.IsVerified(id)));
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

    internal void OpenPluginsFolder() => OpenFolder(_pluginsDir, "OpenPluginsFolder");

    // ── Window ▸ Plugin / Script / Server Dialog window lists ───────────────

    /// <summary>Rebuild the Window → Plugin Windows submenu from the factory's
    /// live set of plugin panels. Called when the Window menu opens.</summary>
    internal void RefreshPluginWindowList()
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

    // ── Shared open helpers ─────────────────────────────────────────────────

    /// <summary>Open a folder in the OS file browser, creating it if missing.
    /// See <see cref="Genie.Core.Runtime.FileBrowser"/> for why this must use
    /// <c>ArgumentList</c> rather than string arguments (paths with spaces,
    /// e.g. macOS <c>~/Library/Application Support/Genie5</c>). Internal: the
    /// host injects it into the Capture / Scripting / MapperGlue view-models,
    /// which are constructed before this one.</summary>
    internal static void OpenFolder(string dir, string logTag)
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
    /// Opens the recordings folder in the OS file browser. Mirrors
    /// <see cref="MapperGlueViewModel.OpenMapsFolderCommand"/>. Creates the directory if it doesn't
    /// exist yet (user may have installed but never recorded).
    /// </summary>
    private void OpenRecordingsFolder() => OpenFolder(_logsDir, "OpenRecordingsFolder");

    /// <summary>
    /// File ▸ Open Log In Editor (Genie 4 parity). Opens the Auto Log text file
    /// in the configured external editor via the shared
    /// <see cref="ScriptingViewModel.LaunchExternalEditor"/> ladder (Display
    /// Settings → #config editor → OS default). Prefers the live session's open log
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
            var target = Session.AutoLogger.CurrentFile;
            if (string.IsNullOrEmpty(target) || !File.Exists(target))
                target = MostRecentLogFile();

            if (string.IsNullOrEmpty(target))
            {
                GameText.AddSystemLine(
                    "[log] No log files yet. Turn on File ▸ Auto Log (or #config autolog true) to start writing one. Opening the Logs folder…");
                OpenRecordingsFolder();
                return;
            }

            var opened = Scripting.LaunchExternalEditor(target);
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
}
