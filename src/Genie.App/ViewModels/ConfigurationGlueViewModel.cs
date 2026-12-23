using Genie.App.Diagnostics;
using Genie.App.Highlighting;
using Genie.App.Settings;
using Genie.Core;
using Genie.Core.Layout;
using Genie.Core.Persistence;

namespace Genie.App.ViewModels;

/// <summary>
/// The configuration-file machinery around the Configuration dialog, extracted
/// verbatim from <see cref="MainWindowViewModel"/> (public #606, config slice):
/// the <c>#config</c> command-bar dispatcher (open dialog / save / load / list /
/// edit / key get-set), the connect-time replay of the saved rule files into
/// the live engines (the two-layer global + profile load, #257, with the
/// first-run macro seeding), and the rule-file live reload — the watcher that
/// makes hand edits to the rule <c>.json</c> files apply without a reconnect.
/// </summary>
/// <remarks>
/// What is deliberately NOT here: <c>ConfigurationCommand</c> and the
/// <c>ShowConfigurationDialog</c> interaction (the dialog launch itself) stay
/// on the host — a headless suite executes the command on the host and the
/// dialog view-model wires host-owned services (TTS, user windows, dock
/// targets); this type reaches it through <paramref name="openConfigurationDialog"/>.
/// The host also keeps the reflected shell: the App suite invokes
/// <c>HandleConfigCommand</c> and sets the <c>_configCommandTyped</c> field by
/// reflection on MainWindowViewModel, so the field is host-resident (read here
/// through a same-named property shim) and the host method forwards.
/// </remarks>
public sealed class ConfigurationGlueViewModel
{
    private readonly Func<GenieCore?>    _core;
    private readonly GameTextViewModel   _gameText;
    private readonly ScriptingViewModel  _scripting;
    private readonly string              _configDir;
    private readonly Func<string>        _profileConfigDir;
    private readonly WindowSettingsStore _windowSettings;
    private readonly Action              _openConfigurationDialog;
    private readonly Func<bool>          _getConfigCommandTyped;

    public ConfigurationGlueViewModel(
        Func<GenieCore?>    core,
        GameTextViewModel   gameText,
        ScriptingViewModel  scripting,
        string              configDir,
        Func<string>        profileConfigDir,
        WindowSettingsStore windowSettings,
        Action              openConfigurationDialog,
        Func<bool>          configCommandTyped)
    {
        _core                    = core;
        _gameText                = gameText;
        _scripting               = scripting;
        _configDir               = configDir;
        _profileConfigDir        = profileConfigDir;
        _windowSettings          = windowSettings;
        _openConfigurationDialog = openConfigurationDialog;
        _getConfigCommandTyped   = configCommandTyped;
    }

    /// <summary>Whether the <c>#config</c> being handled was typed by the player
    /// (see <see cref="GenieCore.ConfigCommandIssued"/>). HOST-RESIDENT: the App
    /// suite sets the field by reflection on MainWindowViewModel, so the live
    /// state stays there and this same-named shim keeps the moved body verbatim.</summary>
    private bool _configCommandTyped => _getConfigCommandTyped();

    // ── #config command bar handler ─────────────────────────────────────────
    //
    //   #config                         → open Configuration dialog
    //   #config save                    → flush settings.cfg
    //   #config load                    → reload settings.cfg into the live config
    //   #config edit                    → open settings.cfg in user's editor
    //   #config <key>                   → echo current value
    //   #config <key> <value>           → set value and persist
    //
    // Genie 4 parity for the four sub-forms (settings.cfg → display.json in
    // Genie 5). Aliases #set / #setting / #settings route here too via
    // CommandEngine.

    internal void HandleConfigCommand(string args)
    {
        var trimmed = (args ?? string.Empty).Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            // Bare #config → open the Configuration dialog (the same one as
            // Edit → Configuration… in the menu). The host's ReactiveCommand
            // handles the modal lifecycle.
            _openConfigurationDialog();
            return;
        }

        // Everything past the bare form operates on settings.cfg (GenieConfig),
        // the Genie 4 #config store — NOT display.json. display.json is the
        // App-only visual store, edited via the Configuration dialog + menus.
        var config = _core()?.Config;
        if (config is null)
        {
            _gameText.AddSystemLine("[config] Connect to a game first — settings load with the session.");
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
                    _gameText.AddSystemLine($"[config] settings.cfg saved → {config.ConfigDir}");
                else
                    _gameText.AddSystemLine("[config] Could not save settings.cfg.");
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
                    _gameText.AddSystemLine("[config] settings.cfg reloaded. Some settings apply on reconnect.");
                    foreach (var notice in config.LoadNotices)
                        _gameText.AddSystemLine(notice);
                }
                else
                    _gameText.AddSystemLine("[config] No settings.cfg found to load.");
                break;

            case "list":
                // #config list → dump every key and its current value, grouped
                // under category headers (Connection / Display / Scripting / …)
                // so the long listing is scannable. Keys whose feature isn't
                // wired yet are flagged "(reserved)" so the listing doesn't
                // imply they do something. See GenieConfig.ReservedKeys and
                // GenieConfig.ConfigCategories.
                _gameText.AddSystemLine("[config] current settings (settings.cfg) — (reserved) = not yet wired:");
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
                        _gameText.AddSystemLine("");
                        _gameText.AddSystemLine($"[{header}]");
                        foreach (var k in present)
                        {
                            shown.Add(k);
                            var line = $"  {k.PadRight(pad)} = {pairs[k]}";
                            _gameText.AddSystemLine(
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
                    _gameText.AddSystemLine(current is null
                        ? $"[config] Unknown setting '{sub}'. Try #config list."
                        : $"[config] {verb} = {current}{reserved}");
                }
                else if (!_configCommandTyped && Genie.Core.Config.GenieConfig.IsPlayerOnly(sub))
                {
                    // The core refuses these already; this is where the key is
                    // finally read, so the check holds here too.
                    _gameText.AddSystemLine(Genie.Core.Config.GenieConfig.PlayerOnlyRefusal(sub, "a command you didn't type"));
                }
                else
                {
                    try
                    {
                        config.SetSetting(sub, rest);   // throws on an unrecognized key
                        config.Save();
                        var reserved = Genie.Core.Config.GenieConfig.IsReserved(verb) ? "  (reserved — saved, but not yet wired)" : "  (saved)";
                        _gameText.AddSystemLine($"[config] {verb} = {config.GetSetting(sub)}{reserved}");
                        if (verb == "lichargs" && Genie.Core.Config.GenieConfig.LichArgsBraceHint(config.LichArguments) is { } braceHint)
                            _gameText.AddSystemLine(braceHint);
                    }
                    catch (ArgumentException ex)
                    {
                        // A known key with a value it can't take (e.g. lichport abc):
                        // say what it takes, not that the key doesn't exist.
                        _gameText.AddSystemLine($"[config] {ex.Message}");
                    }
                    catch
                    {
                        _gameText.AddSystemLine($"[config] Unknown setting '{sub}'. Try #config list.");
                    }
                }
                break;
        }
    }

    /// <summary>Open settings.cfg in an external text editor, using the shared
    /// <see cref="ScriptingViewModel.LaunchExternalEditor"/> resolution ladder (Display Settings →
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

            _scripting.LaunchExternalEditor(path);
            _gameText.AddSystemLine($"[config] Opened {path}");
            _gameText.AddSystemLine(
                "[config] Edits apply on the next #config load or restart. To set a different editor, use \"#config editor <path>\" or Edit → Configuration → Display Settings → Editor Path.");
        }
        catch (Exception ex)
        {
            _gameText.AddSystemLine($"[config] Could not open editor: {ex.Message}");
            ErrorLog.Log("ConfigCommand.Edit", ex);
        }
    }

    // ── Connect-time replay of the saved configuration ────────────────────────

    /// <summary>
    /// Replay every saved rule file from the connected profile's config dir
    /// (or the global dir for an ad-hoc connection) into the live engines so
    /// anything configured offline via the Configuration dialog is active
    /// from the moment the connection comes up.
    /// </summary>
    internal void LoadSavedConfiguration(GenieCore core, bool seedMacros = true)
    {
        var p          = new PersistenceService();
        var profileDir = _profileConfigDir();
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
            try { foreach (var m in p.LoadWindowSettings(Path.Combine(globalDir, "windows.json"))) _windowSettings.Apply(m, RuleScope.Global); } catch { }
            if (!single)
                try { foreach (var m in p.LoadWindowSettings(Path.Combine(profileDir, "windows.json"))) _windowSettings.Apply(m, RuleScope.Character); } catch { }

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
                foreach (var s in _windowSettings.All.Values)
                    s.NotifyChanged();
            });
        }
    }

    /// <summary>True from the host's <c>BuildCoreAtStart</c> until the first use
    /// of the core: the macro defaults are still to be added.</summary>
    internal bool MacroSeedPending { get; set; }

    /// <summary>First use of a core that was built at program start: add the
    /// macro defaults that the start-time load deliberately left unwritten.</summary>
    internal void SeedMacrosLeftOutAtStart()
    {
        if (!MacroSeedPending || _core() is not { } core) return;
        MacroSeedPending = false;
        var p = new PersistenceService();
        SeedMacroDefaults(core, p, _configDir, _configDir, single: true,
            hadAnyMacros: LayeredRuleLoad.BuildEffectiveScope(_configDir, p).Macros.Rules.Count > 0);
    }

    /// <summary>The macro defaults a rule load adds and writes back to the macro
    /// file. A step of its own because the load at program start
    /// (the host's <c>BuildCoreAtStart</c>) must leave the files as they are.</summary>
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

    // ── Live reload of externally edited rule .json files ────────────────────

    /// <summary>Watches the effective config dirs for hand edits to the rule
    /// .json files (highlights/triggers/substitutes/gags/shunts/aliases/variables/
    /// classes) and reloads them into the live engines. Created on first use,
    /// re-scoped on every connect (the profile dir changes with the character).
    /// Lives for the process, like the engines it feeds.</summary>
    private RuleFileWatcher? _ruleFileWatcher;

    internal void RescopeRuleFileWatcher()
    {
        if (_ruleFileWatcher is null)
        {
            _ruleFileWatcher = new RuleFileWatcher();
            // Events arrive on a thread-pool thread; engine mutation follows the
            // same rule as the Configuration panels — UI thread only.
            _ruleFileWatcher.RuleFileChanged += name =>
                Avalonia.Threading.Dispatcher.UIThread.Post(() => ReloadRuleFileFromDisk(name));
        }
        _ruleFileWatcher.Rescope(_profileConfigDir(), _configDir);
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
        if (_core() is not { } core) return;

        int count;
        try
        {
            count = RuleFileLiveReload.Reload(
                fileName,
                _profileConfigDir(),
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
            _gameText.AddSystemLine($"[config] {fileName} changed on disk but could not be parsed — keeping current rules ({ex.Message})");
            return;
        }

        // Repaint visible lines for the rule types the render path consults.
        if (fileName is "highlights.json" or "substitutes.json")
            UserHighlights.NotifyRulesChanged();

        _gameText.AddSystemLine($"[config] {fileName} changed on disk — reloaded ({count} entries).");
    }
}
