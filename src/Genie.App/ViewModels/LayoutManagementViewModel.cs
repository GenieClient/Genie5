using System.Reactive;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Dock.Model.Controls;
using Dock.Model.Core;
using Genie.App.Diagnostics;
using Genie.App.Docking;
using Genie.App.Settings;
using Genie.Core.Layout;
using Genie.Core.Profiles;
using ReactiveUI;

namespace Genie.App.ViewModels;

/// <summary>
/// Layout save/load/default management, extracted verbatim from
/// <see cref="MainWindowViewModel"/> (public #606, layout slice): the layout
/// stores (global + per-profile), capture and apply of a
/// <see cref="Settings.SavedLayout"/>, the Layout-menu commands (Save As,
/// the Save Default family, Load, Browse, Reset, Manage), the <c>#layout</c>
/// command-bar dispatcher, sized layouts (public #493), the startup and
/// on-connect default layouts, and float-memory persistence (public #359).
/// </summary>
/// <remarks>
/// What is deliberately NOT here: the per-panel visibility flags, toggle
/// commands and <c>RefreshVisibilityBools</c> (AXAML-bound reactive dock
/// state, reached through an injected delegate), the windowed/tabbed mode
/// toggle, the dock factory's creation, the window-geometry bridge properties
/// the View wires onto the host, and the <c>CanSaveDefaultForCharacter</c> /
/// <c>SaveDefaultForCharacterHeader</c> menu properties (bound and
/// test-asserted on the host). Every test-facing member keeps a forwarder on
/// MainWindowViewModel, so the suites run unchanged.
/// </remarks>
public sealed class LayoutManagementViewModel
{
    private readonly Func<DisplaySettings>   _display;
    private readonly string                  _displayPath;
    private readonly Func<IFactory?>         _dockFactory;
    private readonly Func<IRootDock?>        _getDockLayout;
    private readonly Action<IRootDock?>      _setDockLayout;
    private readonly Func<Func<(double Width, double Height, int X, int Y, bool Maximized)>?> _captureWindowGeometry;
    private readonly Func<Action<double, double, int, int, bool>?> _applyWindowGeometry;
    private readonly Func<ConnectionProfile?> _connectedProfile;
    private readonly Action                  _refreshProfiles;
    private readonly Action                  _saveProfiles;
    private readonly Action                  _refreshVisibilityBools;
    private readonly Action                  _raiseSaveDefaultHeaders;
    private readonly Func<ConnectionProfile?, string> _getProfileConfigDir;
    private readonly Func<Dictionary<string, Settings.MdiWindowBounds>?> _mdiBoundsCacheF;
    private readonly string                  _floatMemoryPath;

    private GameTextViewModel GameText { get; }
    private MapperViewModel   Mapper   { get; }
    private ProfileStore      Profiles { get; }

    // Same-named shims over host state, so the moved bodies stay verbatim.
    private DisplaySettings    Display         => _display();
    private IFactory?          DockFactory     => _dockFactory();
    private IRootDock?         DockLayout      { get => _getDockLayout(); set => _setDockLayout(value); }
    private Func<(double Width, double Height, int X, int Y, bool Maximized)>? CaptureWindowGeometry => _captureWindowGeometry();
    private Action<double, double, int, int, bool>? ApplyWindowGeometry => _applyWindowGeometry();
    private ConnectionProfile? ConnectedProfile => _connectedProfile();
    private Dictionary<string, Settings.MdiWindowBounds>? _mdiBoundsCache => _mdiBoundsCacheF();
    private void RefreshProfiles()        => _refreshProfiles();
    private void SaveProfiles()           => _saveProfiles();
    private void RefreshVisibilityBools() => _refreshVisibilityBools();
    private string GetProfileConfigDir(ConnectionProfile? profile) => _getProfileConfigDir(profile);

    /// <summary>The global layout store — the host's Genie 4 import dialog
    /// builds over it too.</summary>
    internal Settings.LayoutStore GlobalLayouts => _globalLayouts;

    private readonly Settings.LayoutStore _globalLayouts;
    private Settings.LayoutStore? _profileLayouts;
    private string? _loadedLayoutName;

    public System.Collections.ObjectModel.ObservableCollection<LayoutMenuItem> SavedLayouts { get; }
        = new();

    public Interaction<LayoutSavePrompt, LayoutSaveResult?> ShowLayoutSavePrompt   { get; } = new();
    public Interaction<LayoutOverwriteQuestion, bool>       ConfirmLayoutOverwrite { get; } = new();
    public Interaction<ManageLayoutsViewModel, Unit>        ShowManageLayoutsDialog{ get; } = new();

    public ReactiveCommand<Unit, Unit>           SaveLayoutAsCommand      { get; }
    public ReactiveCommand<Unit, Unit>           SaveDefaultLayoutCommand { get; }
    public ReactiveCommand<Unit, Unit>           SaveDefaultLayoutForCharacterCommand { get; }
    public ReactiveCommand<Unit, Unit>           SaveDefaultLayoutForAllCommand { get; }
    public ReactiveCommand<Unit, Unit>           SaveSizedDefaultLayoutForCharacterCommand { get; }
    public ReactiveCommand<Unit, Unit>           SaveSizedDefaultLayoutForAllCommand { get; }
    public ReactiveCommand<LayoutMenuItem, Unit> LoadLayoutCommand        { get; }
    public ReactiveCommand<LayoutMenuItem, Unit> BrowseLayoutCommand      { get; }
    public ReactiveCommand<Unit, Unit>           ResetLayoutCommand       { get; }
    public ReactiveCommand<Unit, Unit>           RefreshLayoutListCommand { get; }
    public ReactiveCommand<Unit, Unit>           ManageLayoutsCommand     { get; }

    public LayoutManagementViewModel(
        GameTextViewModel     gameText,
        MapperViewModel       mapper,
        ProfileStore          profiles,
        Func<DisplaySettings> display,
        string                displayPath,
        Func<IFactory?>       dockFactory,
        Func<IRootDock?>      getDockLayout,
        Action<IRootDock?>    setDockLayout,
        Func<Func<(double Width, double Height, int X, int Y, bool Maximized)>?> captureWindowGeometry,
        Func<Action<double, double, int, int, bool>?> applyWindowGeometry,
        Func<ConnectionProfile?> connectedProfile,
        Action                refreshProfiles,
        Action                saveProfiles,
        Action                refreshVisibilityBools,
        Action                raiseSaveDefaultHeaders,
        Func<ConnectionProfile?, string> getProfileConfigDir,
        Func<Dictionary<string, Settings.MdiWindowBounds>?> mdiBoundsCache,
        string                globalLayoutsDir,
        string                builtinLayoutsDir,
        string                floatMemoryPath)
    {
        GameText                 = gameText;
        Mapper                   = mapper;
        Profiles                 = profiles;
        _display                 = display;
        _displayPath             = displayPath;
        _dockFactory             = dockFactory;
        _getDockLayout           = getDockLayout;
        _setDockLayout           = setDockLayout;
        _captureWindowGeometry   = captureWindowGeometry;
        _applyWindowGeometry     = applyWindowGeometry;
        _connectedProfile        = connectedProfile;
        _refreshProfiles         = refreshProfiles;
        _saveProfiles            = saveProfiles;
        _refreshVisibilityBools  = refreshVisibilityBools;
        _raiseSaveDefaultHeaders = raiseSaveDefaultHeaders;
        _getProfileConfigDir     = getProfileConfigDir;
        _mdiBoundsCacheF         = mdiBoundsCache;
        _floatMemoryPath         = floatMemoryPath;

        // Global layout presets — one JSON per layout, at {AppData}/Genie5/Layouts/.
        // Per-profile presets attach on connect (see SetProfileLayoutScope).
        // Built-in presets ("Strongbox", "Shadowveil") ship beside the exe under
        // Layouts/ (csproj copies them) and overlay read-only under user saves.
        _globalLayouts = new Settings.LayoutStore(globalLayoutsDir, builtinLayoutsDir);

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

    /// <summary>Map backgrounds a layout carries without anyone having chosen
    /// them: Genie 5's old display default and its old dark default.</summary>
    private static bool IsUnchosenLayoutMapBackground(string hex)
        => hex.Trim().ToUpperInvariant() is "#EEE8AA" or "#1A1A1A";

    /// <summary>Apply a layout known by its name only. The store is looked up
    /// as <c>#layout load</c> does, the profile's own first.</summary>
    internal void ApplyLayout(Settings.SavedLayout layout)
        => ApplyLayout(layout, layout.Name is { Length: > 0 } name ? ResolveLayout(name)?.Store : null);

    /// <summary>
    /// Push a loaded <see cref="Settings.SavedLayout"/> back into the
    /// live VM + DisplaySettings + DockFactory. Display settings are
    /// applied first (cheap, instant); tool-visibility toggles run
    /// last because Dock.Avalonia mutations need a UI-thread tick.
    /// </summary>
    /// <param name="layout">The layout to apply.</param>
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
    internal bool HasUserDefinedDefaultLayout()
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
    internal void FloatMapperAfterLayout()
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
    internal void RefreshSavedLayoutList()
    {
        SavedLayouts.Clear();
        // CanSaveDefaultForCharacter / SaveDefaultForCharacterHeader live on
        // the host (AXAML-bound there); this tells it to re-read them.
        _raiseSaveDefaultHeaders();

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
    internal bool DefaultLayoutGoesToProfile => ConnectedProfile is not null && _profileLayouts is not null;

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

    // ── Float memory persistence (public #359) ──────────────────────────────

    /// <summary>How long to wait for the dock to settle before writing float
    /// memory. A drag-redock raises several change events in a row, and the
    /// initial layout build raises one per tool.</summary>
    private static readonly TimeSpan FloatMemorySaveDelay = TimeSpan.FromSeconds(2);

    private Avalonia.Threading.DispatcherTimer? _floatMemorySaveTimer;

    /// <summary>Restart the debounce; the write happens when the dock goes
    /// quiet. Cheap to call on every change event, which is the point.</summary>
    internal void ScheduleFloatMemorySave()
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
}
