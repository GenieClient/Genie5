using System.Collections.ObjectModel;
using System.IO;
using System.Reactive;
using System.Reactive.Linq;
using Genie.App.Highlighting;
using Genie.App.Settings;
using Genie.Core;
using Genie.Core.Aliases;
using Genie.Core.Classes;
using Genie.Core.Config;
using Genie.Core.Gags;
using Genie.Core.Highlights;
using Genie.Core.Layout;
using Genie.Core.Macros;
using Genie.Core.Persistence;
using Genie.Core.Presets;
using Genie.Core.Profiles;
using Genie.Core.Runtime;
using Genie.Core.Shunts;
using Genie.Core.Substitutes;
using Genie.Core.Triggers;
using Genie.Core.Variables;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;

namespace Genie.App.ViewModels;

/// <summary>
/// Top-level Configuration dialog VM. Profile-scoped: every config file lives
/// under <c>Profiles/{Char}-{Acct}/</c> (the same per-character dir Core loads
/// from at connect) so each character can have its own highlights, triggers,
/// aliases, etc.
///
/// <para>Engine selection rules:</para>
/// <list type="bullet">
///   <item>When <see cref="SelectedProfile"/> equals the connected profile,
///         engine accessors return the LIVE engines from <see cref="GenieCore"/>
///         — edits take effect immediately on incoming game text.</item>
///   <item>When <see cref="SelectedProfile"/> is a different profile (or null),
///         accessors return draft engines pre-loaded from that profile's
///         directory on disk. Edits save to disk and pick up on the next
///         connect to that profile.</item>
/// </list>
///
/// <para>Switching <see cref="SelectedProfile"/> in the dropdown clears all
/// draft engines so the next access re-loads against the new profile's files.</para>
/// </summary>
public class ConfigurationViewModel : ReactiveObject
{
    private readonly GenieCore?           _core;
    private readonly string               _configRoot;
    private readonly Func<ConnectionProfile?, string> _profileDirResolver;
    private readonly ConnectionProfile?   _connectedProfile;
    private readonly WindowSettingsStore  _windowSettings;
    private readonly DisplaySettings?     _display;
    private readonly string?              _displayPath;
    private readonly PersistenceService   _persistence = new();

    /// <summary>List of saved profiles for the picker dropdown. Plus a synthetic
    /// "(no profile / global)" entry when there's no connected profile so users
    /// with legacy global config can still see and edit it.</summary>
    public ObservableCollection<ConnectionProfile> Profiles { get; } = [];

    /// <summary>Which profile is currently being edited. Driving signal for
    /// path scoping + live-vs-draft engine selection.</summary>
    [Reactive] public ConnectionProfile? SelectedProfile { get; set; }

    /// <summary>Display string naming BOTH the profile and the editing mode —
    /// "Editing: Renucci (live)" or "Editing: Renucci (draft)". The mode half
    /// matters more than the name (public #350): before it, the label read
    /// identically whether the dialog was writing to the live engines or to a
    /// draft copy, so a user adding triggers before their first connection got
    /// no feedback and no effect, which is indistinguishable from the feature
    /// being broken — and is how it was reported.</summary>
    public extern string EditingLabel { [ObservableAsProperty] get; }

    /// <summary>The draft-mode banner text, or "" when editing live. Bound
    /// directly to a banner's visibility as well as its content.</summary>
    public extern string DraftNotice { [ObservableAsProperty] get; }

    /// <summary>True when the picker is on the same profile that's currently
    /// connected — edits in the dialog write directly to the live engines.</summary>
    public extern bool IsEditingConnectedProfile { [ObservableAsProperty] get; }

    public ReactiveCommand<Unit, Unit> CloseCommand { get; }

    public event Action? RequestClose;

    public ConfigurationViewModel(
        GenieCore?           core,
        string               configRoot,
        ProfileStore         profiles,
        ConnectionProfile?   connectedProfile,
        WindowSettingsStore  windowSettings,
        DisplaySettings?     display     = null,
        string?              displayPath = null,
        Func<ConnectionProfile?, string>? profileDirResolver = null)
    {
        _core             = core;
        _configRoot       = configRoot;
        // The host's resolver (MainWindowViewModel.GetProfileConfigDir) keeps
        // this dialog writing to the SAME per-character dir Core loads from.
        // Fallback (tests / design-time): global Config for null, else the
        // per-character path under the default root.
        _profileDirResolver = profileDirResolver ?? (p => p is null
            ? configRoot
            : Genie.Core.Config.GenieConfig.ProfileDirFor(
                  Path.GetDirectoryName(Path.GetFullPath(configRoot))!,
                  p.CharacterName, p.AccountName));
        _connectedProfile = connectedProfile;
        _windowSettings   = windowSettings;
        _display          = display;
        _displayPath      = displayPath;

        foreach (var p in profiles.Profiles) Profiles.Add(p);

        // Sensible default: editing the connected profile if there is one,
        // otherwise the first saved profile, otherwise null (legacy global mode).
        SelectedProfile = connectedProfile ?? Profiles.FirstOrDefault();

        // Reset drafts whenever the editing target changes so the next engine
        // accessor re-loads from the new profile's directory.
        this.WhenAnyValue(x => x.SelectedProfile)
            .Subscribe(_ => ClearDrafts());

        this.WhenAnyValue(x => x.SelectedProfile)
            .Select(p =>
            {
                var live = IsLive(p);
                return p is null
                    ? $"Editing: (no profile / global) ({(live ? "live" : "draft")})"
                    : $"Editing: {p.Name} ({(live ? "live" : "draft")})";
            })
            .ToPropertyEx(this, x => x.EditingLabel);

        this.WhenAnyValue(x => x.SelectedProfile)
            .Select(IsLive)
            .ToPropertyEx(this, x => x.IsEditingConnectedProfile);

        // The banner under the profile bar. Deliberately states the CONSEQUENCE
        // rather than the state — "draft" alone means nothing to someone whose
        // first act with a new client is to add a trigger and press the key.
        this.WhenAnyValue(x => x.SelectedProfile)
            .Select(p => IsLive(p)
                ? ""
                : "These edits are saved to disk but are NOT active in this session — " +
                  "they apply the next time you connect to this profile. " +
                  "Triggers, macros and aliases added here will not fire until then.")
            .ToPropertyEx(this, x => x.DraftNotice);

        CloseCommand = ReactiveCommand.Create(() => { RequestClose?.Invoke(); });
    }

    // ── Engine refs — live when on the connected profile, draft otherwise ────

    private bool EditingConnected => IsLive(SelectedProfile);

    /// <summary>True when <paramref name="profile"/> is the one currently
    /// connected, so the dialog writes to the LIVE engines. Shared by the
    /// engine accessors and by the labels, so the badge can never disagree with
    /// where the edits are actually going.</summary>
    private bool IsLive(ConnectionProfile? profile) =>
        _connectedProfile is not null && profile?.Id == _connectedProfile.Id;

    public HighlightEngine?     HighlightEngine     => EditingConnected ? _core?.Highlights     : GetDraftHighlights();
    public NameHighlightEngine? NameHighlightEngine => EditingConnected ? _core?.NameHighlights : GetDraftNames();
    public PresetEngine?        PresetEngine        => EditingConnected ? _core?.Presets        : GetDraftPresets();
    public TriggerEngineFinal?  TriggerEngine       => EditingConnected ? _core?.Triggers       : GetDraftTriggers();
    public SubstituteEngine?    SubstituteEngine    => EditingConnected ? _core?.Substitutes    : GetDraftSubstitutes();
    public GagEngine?           GagEngine           => EditingConnected ? _core?.Gags           : GetDraftGags();
    public ShuntEngine?         ShuntEngine         => EditingConnected ? _core?.Shunts         : GetDraftShunts();
    public AliasEngine?         AliasEngine         => EditingConnected ? _core?.Aliases        : GetDraftAliases();
    public MacroEngine?         MacroEngine         => EditingConnected ? _core?.Macros         : GetDraftMacros();
    public ClassEngine?         ClassEngine         => EditingConnected ? _core?.Classes        : GetDraftClasses();
    public VariableStore?       VariableStore       => EditingConnected ? _core?.Variables.Store : GetDraftVariables();

    /// <summary>
    /// The live session globals, but only while editing the CONNECTED profile
    /// — a draft profile has no session to keep in step. The Variables panel
    /// uses it to mirror an edit onto a global of the same name, which
    /// otherwise shadows the store row on the <c>$name</c> read path
    /// (public #340). Null offline, so the panel simply skips the mirror.
    /// </summary>
    public IDictionary<string, string>? LiveGlobals =>
        EditingConnected ? _core?.Scripts.Globals : null;

    /// <summary>
    /// Server-dialog layout mappings (#156) for the selected profile: the live
    /// table while editing the connected profile — so an edit re-renders an
    /// open window at once, via <see cref="Genie.Core.Dialogs.ServerDialogMappings.Changed"/>
    /// — otherwise a draft read from that profile's <c>dialogmappings.json</c>.
    /// </summary>
    public Genie.Core.Dialogs.ServerDialogMappings? DialogMappings =>
        EditingConnected ? _core?.DialogMappings : GetDraftDialogMappings();

    /// <summary>
    /// Per-window display settings of the selected profile: the live store
    /// when that profile's folder is the one the live store was loaded from and
    /// saves to, else a draft read from the selected profile's files (public
    /// #528). The live store used to be handed out whichever profile was
    /// picked, so an edit for another profile changed the open windows and
    /// saved their settings over that profile's own.
    /// </summary>
    public WindowSettingsStore WindowSettings =>
        EditingLiveWindowSettings ? _windowSettings : GetDraftWindowSettings();

    /// <summary>True when the selected profile's folder is the live store's
    /// own: the connected profile's, or the shared Config folder in a window
    /// with no profile. Asked of the folder, not the profile, because that is
    /// what <c>MainWindowViewModel.SaveWindowSettings</c> writes to.</summary>
    private bool EditingLiveWindowSettings =>
        ScopedRuleLoader.SameDirectory(_profileDirResolver(SelectedProfile),
                                       _profileDirResolver(_connectedProfile));

    private WindowSettingsStore? _draftWindowSettings;

    /// <summary>The selected profile's window settings as its next connect
    /// would load them: every window the session knows, at its registered
    /// defaults, then the shared <c>windows.json</c>, then the profile's own.
    /// Rows for windows this session has not opened are held by the store and
    /// written back.</summary>
    private WindowSettingsStore GetDraftWindowSettings()
    {
        if (_draftWindowSettings is not null) return _draftWindowSettings;
        var draft = new WindowSettingsStore();
        foreach (var live in _windowSettings.All.Values)
            draft.Register(live.Id, live.DefaultTitle, live.RegisteredFontFamily, live.RegisteredFontSize);
        try
        {
            foreach (var m in _persistence.LoadWindowSettings(Path.Combine(_configRoot, "windows.json")))
                draft.Apply(m, RuleScope.Global);
            if (!SingleLayer)
                foreach (var m in _persistence.LoadWindowSettings(
                             Path.Combine(_profileDirResolver(SelectedProfile), "windows.json")))
                    draft.Apply(m, RuleScope.Character);
        }
        catch { /* an unreadable file leaves the defaults */ }
        return _draftWindowSettings = draft;
    }

    /// <summary>
    /// App-wide display / window-behaviour settings (Always on Top, …) — the
    /// live <see cref="DisplaySettings"/> instance the main window binds to, so
    /// edits here update the window and the Layout-menu checkmarks immediately.
    /// Stored in <c>display.json</c>, not per-profile. Null only when the dialog
    /// is opened without one (defensive; the app always supplies it).
    /// </summary>
    public DisplaySettings? Display => _display;

    /// <summary>
    /// Global script-engine settings (script/command characters, timeout,
    /// GoSub depth, connect script, …). These live on <see cref="GenieConfig"/>
    /// in <c>settings.cfg</c> — app-wide, not per-profile — so the value is the
    /// same regardless of <see cref="SelectedProfile"/>. Null until a core is
    /// connected; the Scripts panel disables itself in that case.
    /// </summary>
    public GenieConfig? ScriptConfig => _core?.Config;

    /// <summary>Optional TTS hooks handed in by the main window (which owns
    /// the TtsService): speak a sample line from the Text-to-Speech tab's
    /// Test button, and drop the cached synth engine after a voice change.
    /// Null when TTS isn't available — the tab disables the Test button.</summary>
    public Action<string>? SpeakSample { get; set; }

    /// <summary>Add / Remove on the Layout ▸ Windows page (public #500), set by
    /// the main window. Act on windows on screen, so offered only while the
    /// page edits the live windows (<see cref="UserWindows"/>).</summary>
    public UserWindowEditor? LiveUserWindows { get; set; }

    /// <summary><see cref="LiveUserWindows"/> when the selected profile's
    /// windows are the ones on screen; null for another profile's settings,
    /// where the page hides the two buttons.</summary>
    public UserWindowEditor? UserWindows => EditingLiveWindowSettings ? LiveUserWindows : null;

    /// <inheritdoc cref="SpeakSample"/>
    public Action? TtsVoiceChanged { get; set; }

    /// <summary>The windows a server dialog can be put beside, as (dock id,
    /// title), for a given dialog id — handed in by the main window, which owns
    /// the dock factory. Null offers no "Existing window" targets.</summary>
    public Func<string?, IReadOnlyList<(string Id, string Title)>>? DialogTargetWindows { get; set; }
    /// <summary>The tab's Install voice… button (#369): download and activate the
    /// default voice, as <c>#tts install</c> does; completes with its success.</summary>
    public Func<System.Threading.Tasks.Task<bool>>? TtsInstallVoice { get; set; }

    /// <summary>Every voice the tab can offer — Piper and system voices in one
    /// list (public #368) — as (ttsvoice value, labelled name). Null lists only
    /// the Piper voices in the voice folder.</summary>
    public Func<IReadOnlyList<(string Value, string Label)>>? TtsListVoices { get; set; }

    // ── Persistence hooks (called by every panel after an edit) ──────────────

    public void OnHighlightsChanged()
    {
        var engine = HighlightEngine;
        if (engine is null) return;
        var mergedGlobal = SaveRuleJsonSplit("highlights.json", engine.Rules,
            r => r.Scope, r => r.Pattern, DiskGlobal().Highlights.Rules,
            (path, subset) => _persistence.SaveHighlights(path, subset));
        SyncCfgSplit("highlights.cfg", engine.Rules, r => r.Scope, mergedGlobal, CfgFormat.HighlightLines);
        if (EditingConnected) UserHighlights.NotifyRulesChanged();
    }

    public void OnNamesChanged()
    {
        var engine = NameHighlightEngine;
        if (engine is null) return;
        List<NameRule> diskGlobal;
        try
        {
            diskGlobal = _persistence.LoadNames(Path.Combine(_configRoot, "names.json"))
                .Select(m => new NameRule(m.Name, m.ForegroundColor, m.BackgroundColor)
                             { Scope = RuleScope.Global })
                .ToList();
        }
        catch { diskGlobal = new(); }
        var mergedGlobal = SaveRuleJsonSplit("names.json", engine.Rules, r => r.Scope, r => r.Name, diskGlobal,
            (path, subset) => _persistence.SaveNames(path, subset));
        // names.cfg loads at connect since public #534, so an existing one is
        // rewritten too, or it would undo this edit at the next connect.
        SyncCfgSplit("names.cfg", engine.Rules, r => r.Scope, mergedGlobal, CfgFormat.NameLines);
        if (EditingConnected) UserHighlights.NotifyRulesChanged();   // #154 repaint visible lines
    }

    public void OnPresetsChanged()
    {
        var engine = PresetEngine;
        if (engine is not null)
        {
            List<PresetRule> diskGlobal;
            try
            {
                diskGlobal = _persistence.LoadPresets(Path.Combine(_configRoot, "presets.json"))
                    .Select(m => new PresetRule
                    {
                        Id = m.Id, ForegroundColor = m.ForegroundColor,
                        BackgroundColor = m.BackgroundColor, HighlightLine = m.HighlightLine,
                        Scope = RuleScope.Global,
                    })
                    .ToList();
            }
            catch { diskGlobal = new(); }
            var mergedGlobal = SaveRuleJsonSplit("presets.json", engine.Presets.Values, r => r.Scope, r => r.Id,
                diskGlobal, (path, subset) => _persistence.SavePresets(path, subset));   // #149
            SyncCfgSplit("presets.cfg", engine.Presets.Values, r => r.Scope, mergedGlobal,
                rules => CfgFormat.PresetLines(rules));   // public #534, as for names
        }
        if (EditingConnected) UserHighlights.NotifyRulesChanged();
    }

    public void OnTriggersChanged()
    {
        var engine = TriggerEngine;
        if (engine is null) return;
        var mergedGlobal = SaveRuleJsonSplit("triggers.json", engine.Triggers,
            r => r.Scope, r => r.Pattern, DiskGlobal().Triggers.Triggers,
            (path, subset) => _persistence.SaveTriggers(path, subset));
        SyncCfgSplit("triggers.cfg", engine.Triggers, r => r.Scope, mergedGlobal, CfgFormat.TriggerLines);
    }

    public void OnSubstitutesChanged()
    {
        var engine = SubstituteEngine;
        if (engine is null) return;
        var mergedGlobal = SaveRuleJsonSplit("substitutes.json", engine.Rules,
            r => r.Scope, r => r.Pattern, DiskGlobal().Substitutes.Rules,
            (path, subset) => _persistence.SaveSubstitutes(path, subset));
        SyncCfgSplit("substitutes.cfg", engine.Rules, r => r.Scope, mergedGlobal, CfgFormat.SubstituteLines);
        if (EditingConnected) UserHighlights.NotifyRulesChanged();
    }

    public void OnGagsChanged()
    {
        var engine = GagEngine;
        if (engine is null) return;
        var mergedGlobal = SaveRuleJsonSplit("gags.json", engine.Rules,
            r => r.Scope, r => r.Pattern, DiskGlobal().Gags.Rules,
            (path, subset) => _persistence.SaveGags(path, subset));
        SyncCfgSplit("gags.cfg", engine.Rules, r => r.Scope, mergedGlobal, CfgFormat.GagLines);
    }

    public void OnShuntsChanged()
    {
        var engine = ShuntEngine;
        if (engine is null) return;
        var mergedGlobal = SaveRuleJsonSplit("shunts.json", engine.Rules,
            r => r.Scope, r => r.Pattern, DiskGlobal().Shunts.Rules,
            (path, subset) => _persistence.SaveShunts(path, subset));
        SyncCfgSplit("shunts.cfg", engine.Rules, r => r.Scope, mergedGlobal, CfgFormat.ShuntLines);
    }

    public void OnAliasesChanged()
    {
        var engine = AliasEngine;
        if (engine is null) return;
        var mergedGlobal = SaveRuleJsonSplit("aliases.json", engine.Aliases,
            r => r.Scope, r => r.Name, DiskGlobal().Aliases.Aliases,
            (path, subset) => _persistence.SaveAliases(path, subset));
        SyncCfgSplit("aliases.cfg", engine.Aliases, r => r.Scope, mergedGlobal, CfgFormat.AliasLines);
    }

    public void OnMacrosChanged()
    {
        var engine = MacroEngine;
        if (engine is null) return;
        var mergedGlobal = SaveRuleJsonSplit("macros.json", engine.Rules,
            r => r.Scope, r => r.Key, DiskGlobal().Macros.Rules,
            (path, subset) => _persistence.SaveMacros(path, subset));
        SyncCfgSplit("macros.cfg", engine.Rules, r => r.Scope, mergedGlobal, CfgFormat.MacroLines);
    }

    public void OnVariablesChanged()
    {
        var store = VariableStore;
        if (store is null) return;
        // Split by layer like the eight rule types (public #315): each variable goes
        // back to the file it came from, and a this-character value that
        // shadows a shared one never drops the shared one from its file.
        var mergedGlobal = SaveRuleJsonSplit("variables.json", store.GetAll().Values.ToList(),
            v => v.ConfigScope, v => v.Name, DiskGlobal().Variables.GetAll().Values,
            (path, subset) => _persistence.SaveVariables(path, subset));
        SyncCfgSplit("variables.cfg", store.GetAll().Values.ToList(), v => v.ConfigScope, mergedGlobal,
            CfgFormat.VariableLines);
    }

    /// <summary>One class for the split save: name, state, and layer.</summary>
    private readonly record struct ClassEntry(string Name, bool IsActive, RuleScope Scope);

    public void OnClassesChanged()
    {
        // Classes save to classes.json like the other rule types, split by
        // layer (public #315) — before this the panel only kept a coexisting
        // classes.cfg current, so on a json-only profile a panel edit lasted
        // the session. The .cfg (Genie 4 import / #class save) still wins at
        // connect when it exists, so it is rewritten per layer too.
        var engine = ClassEngine;
        if (engine is null) return;
        var entries = engine.GetAll()
            .Where(kv => !kv.Key.Equals("default", StringComparison.OrdinalIgnoreCase))
            .Select(kv => new ClassEntry(kv.Key, kv.Value, engine.ScopeOf(kv.Key)))
            .ToList();
        var diskGlobal = DiskGlobal().Classes.GetAll()
            .Where(kv => !kv.Key.Equals("default", StringComparison.OrdinalIgnoreCase))
            .Select(kv => new ClassEntry(kv.Key, kv.Value, RuleScope.Global));
        static IEnumerable<KeyValuePair<string, bool>> Pairs(IEnumerable<ClassEntry> e) =>
            e.Select(c => new KeyValuePair<string, bool>(c.Name, c.IsActive));
        var mergedGlobal = SaveRuleJsonSplit("classes.json", entries, c => c.Scope, c => c.Name, diskGlobal,
            (path, subset) => _persistence.SaveClasses(path, Pairs(subset)));
        SyncCfgSplit("classes.cfg", entries, c => c.Scope, mergedGlobal, e => CfgFormat.ClassLines(Pairs(e)));
    }

    /// <summary>Persist the Server Dialogs panel's edits to the selected
    /// profile's <c>dialogmappings.json</c>.</summary>
    public void OnDialogMappingsChanged()
    {
        if (EditingConnected && _core is not null)
        {
            _core.SaveDialogMappings();
            return;
        }
        if (_draftDialogMappings is { } draft)
            TrySave(() => draft.Save(PathFor(Genie.Core.Dialogs.ServerDialogMappings.FileName)));
    }

    /// <summary>Persist the Layout tab, split by layer (public #315): each window's
    /// row goes back to the file it came from — this character's
    /// <c>windows.json</c> or the shared one — keeping shadowed shared rows.</summary>
    public void OnWindowSettingsChanged()
    {
        var profileDir = _profileDirResolver(SelectedProfile);
        TrySave(() =>
        {
            Directory.CreateDirectory(profileDir);
            _persistence.SaveWindowSettingsSplit(WindowSettings, profileDir, _configRoot);
        });
    }

    /// <summary>Persist global script settings to <c>settings.cfg</c>. The
    /// panel mutates the live <see cref="GenieConfig"/> directly (so changes
    /// take effect immediately); this just flushes them to disk.</summary>
    public void OnScriptSettingsChanged()
    {
        var config = _core?.Config;
        if (config is null) return;
        TrySave(() => config.Save());
    }

    /// <summary>Persist display.json after a window-behaviour edit (Always on
    /// Top). The panel mutates the live <see cref="DisplaySettings"/> directly —
    /// so the window's <c>Topmost</c> and the Layout-menu checkmark update at
    /// once — and this flushes it to disk. Always on Top is also mirrored into
    /// <c>settings.cfg</c> so <c>#config alwaysontop</c> / <c>#config list</c>
    /// stay in step, matching the Layout-menu toggle's behaviour.</summary>
    public void OnDisplaySettingsChanged()
    {
        if (_display is null) return;
        if (_displayPath is not null) TrySave(() => _display.Save(_displayPath));
        if (_core?.Config is { } cfg && cfg.AlwaysOnTop != _display.AlwaysOnTop)
        {
            cfg.AlwaysOnTop = _display.AlwaysOnTop;
            TrySave(() => cfg.Save());
        }
    }

    private static void TrySave(Action save)
    {
        try { save(); } catch { /* non-fatal */ }
    }


    /// <summary>True when the selected profile's dir IS the global Config dir
    /// (profile-less / legacy-global editing) — a single config layer.</summary>
    private bool SingleLayer =>
        ScopedRuleLoader.SameDirectory(_profileDirResolver(SelectedProfile), _configRoot);

    /// <summary>
    /// Keys the user explicitly deleted (or renamed away) at Global scope,
    /// per rule .json file, since that file's last save (#257 Phase 2). The
    /// live engine holds a LAYERED view — a character override shadows its
    /// global twin out of the engine entirely — so the global file is written
    /// as engine-Global-subset MERGED with the on-disk global entries the
    /// engine doesn't carry. Without this set, deleting a global rule via the
    /// panel would be silently resurrected by that merge; with it, only
    /// intentional deletes stick. Panels report through
    /// <see cref="NoteGlobalDelete"/>.
    /// </summary>
    private readonly Dictionary<string, HashSet<string>> _pendingGlobalDeletes =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A panel deleted (or renamed away) a Global-scoped rule; make
    /// the next save of <paramref name="fileName"/> drop <paramref name="key"/>
    /// from the shared file instead of preserving it via the twin merge.</summary>
    public void NoteGlobalDelete(string fileName, string key)
    {
        if (!_pendingGlobalDeletes.TryGetValue(fileName, out var set))
            _pendingGlobalDeletes[fileName] = set = new(StringComparer.OrdinalIgnoreCase);
        set.Add(key);
    }

    /// <summary>Build the per-panel #257 scope-editing handle: whether two
    /// config layers exist for the current selection, and the explicit
    /// global-delete channel bound to that panel's rule file.</summary>
    public Views.ScopeEditingContext ScopeContextFor(string fileName) => new()
    {
        TwoLayers         = !SingleLayer,
        NoteGlobalDelete  = key => NoteGlobalDelete(fileName, key),
        RestoreGlobalTwin = key => RestoreGlobalTwin(fileName, key),
    };

    /// <summary>
    /// A panel just deleted a this-character rule (or reset a window's
    /// per-character row): put its shared twin back into the engine the panel
    /// edits — live or draft — so it applies now instead of at the next
    /// connect (public #315). The twin comes from the on-disk global layer and
    /// is tagged Global, so the save that follows leaves the shared file
    /// alone. False when there is no twin, when this is single-layer editing,
    /// or when the twin itself was deleted for everyone earlier in this edit.
    /// </summary>
    public bool RestoreGlobalTwin(string fileName, string key)
    {
        if (SingleLayer || string.IsNullOrEmpty(key)) return false;
        if (PendingDeletes(fileName).Contains(key, StringComparer.OrdinalIgnoreCase)) return false;
        try
        {
            var file = fileName.ToLowerInvariant();
            switch (file)
            {
                case "names.json":
                {
                    if (NameHighlightEngine is not { } names) return false;
                    if (names.Rules.Any(r => r.Name.Equals(key, StringComparison.OrdinalIgnoreCase))) return false;
                    var twin = _persistence.LoadNames(Path.Combine(_configRoot, "names.json"))
                        .FirstOrDefault(m => m.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
                    if (twin is null) return false;
                    names.Add(twin.Name, twin.ForegroundColor, twin.BackgroundColor);
                    if (names.Rules.FirstOrDefault(r => r.Name.Equals(key, StringComparison.OrdinalIgnoreCase)) is { } added)
                        added.Scope = RuleScope.Global;
                    return true;
                }
                case "presets.json":
                {
                    // Every preset id always exists (seeded defaults), so the
                    // twin REPLACES the override rather than filling a gap.
                    if (PresetEngine is not { } presets) return false;
                    var twin = _persistence.LoadPresets(Path.Combine(_configRoot, "presets.json"))
                        .FirstOrDefault(m => m.Id.Equals(key, StringComparison.OrdinalIgnoreCase));
                    if (twin is null) return false;
                    presets.Apply(new PresetRule
                    {
                        Id = twin.Id, ForegroundColor = twin.ForegroundColor,
                        BackgroundColor = twin.BackgroundColor, HighlightLine = twin.HighlightLine,
                        Scope = RuleScope.Global,
                    });
                    return true;
                }
                case "windows.json":
                {
                    var windows = WindowSettings;
                    if (!windows.All.TryGetValue(key, out var window)) return false;
                    var twin = _persistence.LoadWindowSettings(Path.Combine(_configRoot, "windows.json"))
                        .FirstOrDefault(m => m.Id.Equals(key, StringComparison.OrdinalIgnoreCase));
                    if (twin is null) return false;
                    windows.Apply(twin, RuleScope.Global);
                    window.NotifyChanged();
                    return true;
                }
                default:
                    // Consult only the tab being edited. A load failure
                    // in a different tab must not hide this shared rule.
                    return LayeredRuleLoad.RestoreGlobalTwin(DiskGlobal(), fileName, key,
                        highlights:  file == "highlights.json"  ? HighlightEngine  : null,
                        triggers:    file == "triggers.json"    ? TriggerEngine    : null,
                        substitutes: file == "substitutes.json" ? SubstituteEngine : null,
                        gags:        file == "gags.json"        ? GagEngine        : null,
                        aliases:     file == "aliases.json"     ? AliasEngine      : null,
                        macros:      file == "macros.json"      ? MacroEngine      : null,
                        classes:     file == "classes.json"     ? ClassEngine      : null,
                        variables:   file == "variables.json"   ? VariableStore    : null,
                        shunts:      file == "shunts.json"      ? ShuntEngine      : null);
            }
        }
        catch { return false; }   // unreadable shared file: the twin returns at the next connect
    }

    private IReadOnlyCollection<string> PendingDeletes(string fileName) =>
        _pendingGlobalDeletes.TryGetValue(fileName, out var set)
            ? set
            : (IReadOnlyCollection<string>)Array.Empty<string>();

    /// <summary>
    /// The #257 split-save: each rule goes back to the file its
    /// <see cref="RuleScope"/> names — Character rules to the profile copy,
    /// Global rules to the shared Config copy — so a panel edit never forks
    /// the global set into the profile. The global side is the engine's
    /// Global subset merged with <paramref name="diskGlobal"/> (on-disk
    /// entries a character override shadows out of the engine), minus keys
    /// explicitly deleted via <see cref="NoteGlobalDelete"/> — deriving it
    /// from the engine alone wiped shadowed twins on fully-forked profiles.
    /// A scope's file is only created when it has rules to hold (an existing
    /// file is always rewritten, so deletions apply). Single-layer editing
    /// writes everything to the one file. Writes are marked so the
    /// RuleFileWatcher doesn't bounce them back as external edits — it
    /// watches BOTH dirs. Returns the merged global list so the .cfg sync
    /// writes the same content.
    /// </summary>
    private List<T> SaveRuleJsonSplit<T>(string fileName, IEnumerable<T> rules,
        Func<T, RuleScope> scopeOf, Func<T, string> keyOf, IEnumerable<T> diskGlobal,
        Action<string, IReadOnlyList<T>> save)
    {
        var all         = rules.ToList();
        var profilePath = PathFor(fileName);
        if (SingleLayer)
        {
            RuleFileWatcher.MarkAppWrite(profilePath);
            TrySave(() => save(profilePath, all));
            return all;
        }
        var globalPath = Path.Combine(_configRoot, fileName);
        var character  = all.Where(r => scopeOf(r) == RuleScope.Character).ToList();
        var global     = ScopedRuleLoader.MergeGlobalForSave(
            all.Where(r => scopeOf(r) == RuleScope.Global), diskGlobal, keyOf,
            PendingDeletes(fileName));
        if (character.Count > 0 || File.Exists(profilePath))
        {
            RuleFileWatcher.MarkAppWrite(profilePath);
            TrySave(() => save(profilePath, character));
        }
        if (global.Count > 0 || File.Exists(globalPath))
        {
            RuleFileWatcher.MarkAppWrite(globalPath);
            TrySave(() => save(globalPath, global));
        }
        _pendingGlobalDeletes.Remove(fileName);   // applied — don't re-drop later
        InvalidateDraftScopes();                  // disk changed under the cache
        return global;
    }

    /// <summary>Scope-split companion to <see cref="SyncCfgAt"/>: the profile
    /// .cfg is rewritten from the Character subset and the global .cfg from
    /// the SAME merged global content the .json save produced, so the .cfg
    /// dual-write can't re-fork global rules or drop shadowed twins. Same
    /// only-rewrites-an-existing-file rule as ever.</summary>
    private void SyncCfgSplit<T>(string fileName, IEnumerable<T> rules,
        Func<T, RuleScope> scopeOf, IReadOnlyList<T> mergedGlobal,
        Func<IEnumerable<T>, IEnumerable<string>> lines)
    {
        var all        = rules.ToList();
        var profileCfg = Path.Combine(_profileDirResolver(SelectedProfile), fileName);
        if (SingleLayer)
        {
            SyncCfgAt(profileCfg, () => lines(all));
            return;
        }
        SyncCfgAt(profileCfg, () => lines(all.Where(r => scopeOf(r) == RuleScope.Character)));
        SyncCfgAt(Path.Combine(_configRoot, fileName), () => lines(mergedGlobal));
    }

    /// <summary>The on-disk global layer a panel save must not drop (twin
    /// source for <see cref="SaveRuleJsonSplit"/>) — the cached effective
    /// global scope, rebuilt lazily after every save.</summary>
    private LayeredRuleLoad.EffectiveScope DiskGlobal() => DraftScopes().Glob;

    private void InvalidateDraftScopes()
    {
        _draftGlobalScope  = null;
        _draftProfileScope = null;
        _draftScopesBuilt  = false;
    }

    /// <summary>
    /// Keep a coexisting Genie 4-style .cfg in lockstep with the .json we just
    /// wrote. The connect sequence replays .cfg files AFTER the host's .json
    /// load, and each .cfg loader clears its engine first — so when both
    /// stores exist the .cfg wins, and before this sync a stale .cfg (written
    /// by the Genie 4 import or a "#x save") silently reverted every panel
    /// edit at the next connect. Only rewrites a file that already exists:
    /// json-only profiles never get a .cfg forked for them.
    /// </summary>
    private void SyncCfgAt(string path, Func<IEnumerable<string>> lines)
    {
        if (!File.Exists(path)) return;
        TrySave(() => ConfigPersistence.WriteLines(path, lines()));
    }

    /// <summary>
    /// Cached per-scope effective sets backing the draft engines — the same
    /// <see cref="LayeredRuleLoad"/> machinery the connect-time load uses
    /// (json + cfg-over-json per dir, then Character-over-Global layering),
    /// so the dialog and a live connect always agree. Rebuilt lazily after
    /// every <see cref="ClearDrafts"/>. Profile side is null in single-layer
    /// (profile-less) editing.
    /// </summary>
    private LayeredRuleLoad.EffectiveScope? _draftGlobalScope;
    private LayeredRuleLoad.EffectiveScope? _draftProfileScope;
    private bool _draftScopesBuilt;

    private (LayeredRuleLoad.EffectiveScope Glob, LayeredRuleLoad.EffectiveScope? Prof) DraftScopes(string? fileName = null)
    {
        if (!_draftScopesBuilt || (fileName is not null &&
            (_draftGlobalScope!.FailedToLoad(fileName) || _draftProfileScope?.FailedToLoad(fileName) == true)))
        {
            _draftScopesBuilt = false;
            _draftGlobalScope  = LayeredRuleLoad.BuildEffectiveScope(_configRoot, _persistence);
            _draftProfileScope = SingleLayer
                ? null
                : LayeredRuleLoad.BuildEffectiveScope(_profileDirResolver(SelectedProfile), _persistence);
            _draftScopesBuilt = true;
        }
        return (_draftGlobalScope!, _draftProfileScope);
    }

    /// <summary>Path inside the currently-selected profile's config directory,
    /// or the global <c>Config/</c> dir when no profile is selected.</summary>
    private string PathFor(string fileName)
    {
        var dir = _profileDirResolver(SelectedProfile);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, fileName);
    }

    // ── Draft engines (cleared whenever SelectedProfile changes) ─────────────

    private HighlightEngine?     _draftHighlights;
    private NameHighlightEngine? _draftNames;
    private PresetEngine?        _draftPresets;
    private TriggerEngineFinal?  _draftTriggers;
    private SubstituteEngine?    _draftSubstitutes;
    private GagEngine?           _draftGags;
    private ShuntEngine?         _draftShunts;
    private AliasEngine?         _draftAliases;
    private MacroEngine?         _draftMacros;
    private ClassEngine?         _draftClasses;
    private VariableStore?       _draftVariables;
    private Genie.Core.Dialogs.ServerDialogMappings? _draftDialogMappings;

    private void ClearDrafts()
    {
        _draftHighlights  = null;
        _draftNames       = null;
        _draftPresets     = null;
        _draftTriggers    = null;
        _draftSubstitutes = null;
        _draftGags        = null;
        _draftShunts      = null;
        _draftAliases     = null;
        _draftMacros      = null;
        _draftClasses     = null;
        _draftVariables   = null;
        _draftDialogMappings = null;
        _draftWindowSettings = null;
        _draftGlobalScope  = null;
        _draftProfileScope = null;
        _draftScopesBuilt  = false;
        // Tell every panel "your engine ref changed" so they re-Initialize.
        this.RaisePropertyChanged(nameof(HighlightEngine));
        this.RaisePropertyChanged(nameof(NameHighlightEngine));
        this.RaisePropertyChanged(nameof(PresetEngine));
        this.RaisePropertyChanged(nameof(TriggerEngine));
        this.RaisePropertyChanged(nameof(SubstituteEngine));
        this.RaisePropertyChanged(nameof(GagEngine));
        this.RaisePropertyChanged(nameof(ShuntEngine));
        this.RaisePropertyChanged(nameof(AliasEngine));
        this.RaisePropertyChanged(nameof(MacroEngine));
        this.RaisePropertyChanged(nameof(ClassEngine));
        this.RaisePropertyChanged(nameof(VariableStore));
        this.RaisePropertyChanged(nameof(DialogMappings));
    }

    // Publish the draft only after both layers loaded. The other tabs can
    // share a scope containing this failure, so retry from disk next time.
    private T LoadDraft<T>(string fileName, T draft,
        Action<LayeredRuleLoad.EffectiveScope, LayeredRuleLoad.EffectiveScope?, T> apply)
    {
        var (global, profile) = DraftScopes(fileName);
        if (global.FailedToLoad(fileName) || profile?.FailedToLoad(fileName) == true)
            throw new IOException($"Could not load {fileName}.");
        apply(global, profile, draft);
        return draft;
    }

    private HighlightEngine GetDraftHighlights() =>
        _draftHighlights ??= LoadDraft("highlights.json", new HighlightEngine(),
            (g, c, draft) => LayeredRuleLoad.ApplyLayered(g, c, highlights: draft));

    // Kept only once loaded: an empty draft left by a failed load would be
    // saved over the files.
    private NameHighlightEngine GetDraftNames()
    {
        if (_draftNames is not null) return _draftNames;
        var names = new NameHighlightEngine();
        LayeredRuleLoad.LoadNames(names, _persistence, _configRoot,
            SingleLayer ? null : _profileDirResolver(SelectedProfile));
        return _draftNames = names;
    }

    private PresetEngine GetDraftPresets()
    {
        if (_draftPresets is not null) return _draftPresets;
        var presets = new PresetEngine();
        LayeredRuleLoad.LoadPresets(presets, _persistence, _configRoot,
            SingleLayer ? null : _profileDirResolver(SelectedProfile));
        return _draftPresets = presets;
    }

    private TriggerEngineFinal GetDraftTriggers() =>
        _draftTriggers ??= LoadDraft("triggers.json", new TriggerEngineFinal(),
            (g, c, draft) => LayeredRuleLoad.ApplyLayered(g, c, triggers: draft));

    private SubstituteEngine GetDraftSubstitutes() =>
        _draftSubstitutes ??= LoadDraft("substitutes.json", new SubstituteEngine(),
            (g, c, draft) => LayeredRuleLoad.ApplyLayered(g, c, substitutes: draft));

    private GagEngine GetDraftGags() =>
        _draftGags ??= LoadDraft("gags.json", new GagEngine(),
            (g, c, draft) => LayeredRuleLoad.ApplyLayered(g, c, gags: draft));

    private ShuntEngine GetDraftShunts() =>
        _draftShunts ??= LoadDraft("shunts.json", new ShuntEngine(),
            (g, c, draft) => LayeredRuleLoad.ApplyLayered(g, c, shunts: draft));

    private AliasEngine GetDraftAliases() =>
        _draftAliases ??= LoadDraft("aliases.json", new AliasEngine(),
            (g, c, draft) => LayeredRuleLoad.ApplyLayered(g, c, aliases: draft));

    private MacroEngine GetDraftMacros() =>
        _draftMacros ??= LoadDraft("macros.json", new MacroEngine(),
            (g, c, draft) => LayeredRuleLoad.ApplyLayered(g, c, macros: draft));

    private ClassEngine GetDraftClasses() =>
        _draftClasses ??= LoadDraft("classes.json", new ClassEngine(),
            (g, c, draft) => LayeredRuleLoad.ApplyLayered(g, c, classes: draft));

    private Genie.Core.Dialogs.ServerDialogMappings GetDraftDialogMappings()
    {
        if (_draftDialogMappings is not null) return _draftDialogMappings;
        _draftDialogMappings = new Genie.Core.Dialogs.ServerDialogMappings();
        // Profile file only — the mapping has no global layer (v1).
        _draftDialogMappings.Load(Path.Combine(_profileDirResolver(SelectedProfile),
            Genie.Core.Dialogs.ServerDialogMappings.FileName));
        return _draftDialogMappings;
    }

    private VariableStore GetDraftVariables() =>
        _draftVariables ??= LoadDraft("variables.json", new VariableStore(),
            (g, c, draft) => LayeredRuleLoad.ApplyLayered(g, c, variables: draft));
}
