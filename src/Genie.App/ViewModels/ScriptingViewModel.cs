using System.Reactive;
using Genie.App.Diagnostics;
using Genie.App.Settings;
using Genie.Core;
using ReactiveUI;

namespace Genie.App.ViewModels;

/// <summary>
/// The Script Bar / Script Manager glue extracted verbatim from
/// <see cref="MainWindowViewModel"/> (public #606, no behaviour change): the
/// Scripts menu commands, the script-editor subsystem (built-in editor windows,
/// the external-editor ladder, <c>#edit</c> create-on-missing — public #243),
/// command-bar script-name Tab completion, and the per-connect fan-in that
/// routes every edit request (Script Bar pencil, Script Manager, <c>#edit</c>)
/// to one handler.
/// <para>
/// Deliberately NOT here: the Script Bar's position/visibility commands and the
/// <c>ShowScriptBarTop</c>/<c>ShowScriptBarBottom</c> slot flags — the headless
/// suites exercise those directly on <see cref="MainWindowViewModel"/> (and one
/// asserts the literal AXAML binding text), so they stay on the host under the
/// issue's "tests pass unchanged" rule. The <c>#script explorer</c> dock-panel
/// handler also stays with the host's window-management glue.
/// </para>
/// </summary>
public sealed class ScriptingViewModel : ReactiveObject
{
    private readonly Func<GenieCore?>        _core;
    private readonly ScriptBarViewModel      _scriptBar;
    private readonly ScriptsViewModel        _scripts;
    private readonly Func<DisplaySettings>   _display;
    private readonly string                  _displayPath;
    private readonly string                  _configDir;
    private readonly Action<string>          _systemLine;
    private readonly Action<string, string>  _openFolder;

    public ScriptingViewModel(
        Func<GenieCore?>       core,
        ScriptBarViewModel     scriptBar,
        ScriptsViewModel       scripts,
        Func<DisplaySettings>  display,
        string                 displayPath,
        string                 configDir,
        Action<string>         systemLine,
        Action<string, string> openFolder)
    {
        _core        = core;
        _scriptBar   = scriptBar;
        _scripts     = scripts;
        _display     = display;
        _displayPath = displayPath;
        _configDir   = configDir;
        _systemLine  = systemLine;
        _openFolder  = openFolder;

        // ── Scripts menu (Genie 4 parity) ───────────────────────────────────
        // All routes through #-verbs the CommandEngine already handles via
        // ICommandHost. Going through ProcessInput keeps the audit trail
        // identical to a typed command, which matters for the alias / trigger
        // pipeline and the Game-window echo.
        ListRunningScriptsCommand = ReactiveCommand.Create(() => _core()?.PostCommand("#scripts"));
        PauseAllScriptsCommand    = ReactiveCommand.Create(() => _core()?.PostCommand("#pauseall"));
        ResumeAllScriptsCommand   = ReactiveCommand.Create(() => _core()?.PostCommand("#resumeall"));
        AbortAllScriptsCommand    = ReactiveCommand.Create(() => _core()?.PostCommand("#stopall"));
        TraceAllScriptsCommand    = ReactiveCommand.Create<string>(level => _core()?.PostCommand($"#traceall {level ?? "0"}"));

        OpenScriptsFolderCommand = ReactiveCommand.Create(() =>
        {
            // Open the SAME folder the script engine actually loads from —
            // Core's resolved ScriptDir — so the menu and the engine never
            // disagree (issue #37). This also honors a per-profile data root
            // and portable mode automatically, since Core's ScriptDir tracks
            // the active data root. Pre-connect, fall back to the shared root
            // next to the config dir.
            var scriptsDir = _core() is { } liveCore
                                 ? liveCore.Config.ScriptDir
                                 : Path.Combine(Path.GetDirectoryName(_configDir)!, "Scripts");
            _openFolder(scriptsDir, "OpenScriptsFolder");
        });
    }

    // ── Scripts menu (Genie 4 parity) ───────────────────────────────────────
    // Routes through ICommandHost methods on the live core. None of these
    // commands take parameters; the parameterised one (TraceAllScripts)
    // takes an integer-as-string from the menu CommandParameter.
    public ReactiveCommand<Unit, Unit>   ListRunningScriptsCommand { get; }
    public ReactiveCommand<Unit, Unit>   PauseAllScriptsCommand    { get; }
    public ReactiveCommand<Unit, Unit>   ResumeAllScriptsCommand   { get; }
    public ReactiveCommand<Unit, Unit>   AbortAllScriptsCommand    { get; }
    public ReactiveCommand<string, Unit> TraceAllScriptsCommand    { get; }
    public ReactiveCommand<Unit, Unit>   OpenScriptsFolderCommand  { get; }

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
            ScriptEditors.Notice += line => _systemLine(line);
            return _editRouter = new Genie.App.ScriptEditing.ScriptEditRouter(
                useExternal:  () => _core()?.Config?.ExternalEditor == true,
                openBuiltIn:  path => ScriptEditors.Open(path),
                openExternal: path => LaunchExternalEditor(path));
        }
    }

    /// <summary>Per-connect wiring, called by the host right after the panel
    /// VMs attach to the new core (same position the inline block held).</summary>
    public void OnCoreAttached(GenieCore core)
    {
        // Edit-in-editor requests come from three places, all routed to the
        // same handler: the Script Bar's pencil button (per-running-script),
        // the Script Manager, and the `#edit <name>` meta-command (from the
        // command bar). All open the built-in script editor, or the external
        // editor ladder with `#config externaleditor on` (public #243) — the
        // App owns that choice, so every source fans in here.
        _scriptBar.EditScript          += OpenScriptInEditor;
        _scripts.EditScriptRequested   += OpenScriptInEditor;
        // Exact-path variant for subfolder scripts / running rows — the
        // name-based OpenScriptInEditor rejects path separators by design.
        _scripts.EditFileRequested     += path => OpenScriptPath(path, "ScriptManager.EditFile");
        // "Edit in external editor" always takes the external ladder,
        // whatever #config externaleditor says.
        _scripts.EditExternalRequested += path =>
        {
            try
            {
                var used = LaunchExternalEditor(path);
                _systemLine($"[editor] opened '{Path.GetFileName(path)}' in {used}");
            }
            catch (Exception ex)
            {
                ErrorLog.Log("ScriptManager.EditExternal", ex);
                _systemLine($"[editor] failed to open '{path}': {ex.Message}");
            }
        };
        core.EditScriptRequested       += name =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => OpenScriptInEditor(name));

        // Script Manager panel: folder-open reuses the menu command's logic
        // (issue #37 pathing).
        _scripts.OpenFolderRequested   += () => OpenScriptsFolderCommand.Execute().Subscribe();

        // Editor strip at the bottom of the panel: shows which rung of the
        // LaunchExternalEditor ladder Edit will use, and lets the user set /
        // clear the Display-settings override (the same value the Display
        // Settings dialog's text box edits).
        _scripts.ResolveEditorDescription = () =>
        {
            if (!string.IsNullOrWhiteSpace(_display().EditorPath))
                return _display().EditorPath;
            var cfgEditor = _core()?.Config?.Editor;
            if (!string.IsNullOrWhiteSpace(cfgEditor))
                return $"{cfgEditor}  (#config editor)";
            return OperatingSystem.IsWindows() ? "OS default (notepad)" : "OS default";
        };
        _scripts.EditorPathChanged = path =>
        {
            _display().EditorPath = path ?? string.Empty;
            try { _display().Save(_displayPath); }
            catch (Exception ex) { ErrorLog.Log("ScriptManager.SetEditor", ex); }
        };
        _scripts.RefreshEditorDisplay();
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
    public string LaunchExternalEditor(string file)
    {
        // Normalize once so every rung — custom/config candidates and the OS
        // default — passes the editor the same absolute path.
        var fullPath = System.IO.Path.GetFullPath(file);

        // 1) explicit GUI override, then 2) the #config editor value.
        foreach (var candidate in new[] { _display().EditorPath, _core()?.Config?.Editor })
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
                ErrorLog.Log($"LaunchExternalEditor({candidate})", ex);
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
        var core = _core();
        if (core is null || string.IsNullOrWhiteSpace(name)) return;

        var dir = core.Scripts.ScriptsDir;
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
        {
            _systemLine($"[editor] scripts directory not found: '{dir}'");
            return;
        }

        name = name.Trim();

        // Script names are bare basenames living directly under ScriptsDir.
        // Reject anything that could escape it (path separators, `..`, or a
        // rooted/drive-qualified path) before we ever touch the filesystem.
        if (!Genie.App.ScriptEditing.ScriptEditRouter.IsValidName(name))
        {
            _systemLine($"[editor] invalid script name: '{name}'");
            return;
        }

        // Did the user type an explicit supported extension (e.g. `foo.js`)?
        var typedExt = Path.GetExtension(name);
        var hasSupportedExt =
            SupportedScriptExtensions.Contains(typedExt, StringComparer.OrdinalIgnoreCase);
        var baseName = hasSupportedExt ? Path.GetFileNameWithoutExtension(name) : name;

        // Locate an existing file, exactly as a start of this name would.
        var candidate = Genie.App.ScriptEditing.ScriptEditRouter.ResolveExisting(core.Scripts, name);

        // A document extension (`walk.txt`) is not part of the script's name:
        // kept, it created `walk.txt.cmd`, which only runs as `.walk.txt`. Drop
        // it and say so — and open `walk.cmd` if that already exists rather
        // than creating over it.
        string? droppedExt = null;
        if (candidate is null && !hasSupportedExt)
        {
            var stripped = Genie.App.ScriptEditing.ScriptFileNames
                .StripDocumentExtension(baseName, out droppedExt);
            if (droppedExt is not null)
            {
                baseName  = stripped;
                candidate = Genie.App.ScriptEditing.ScriptEditRouter.ResolveExisting(core.Scripts, baseName);
                _systemLine($"[editor] '{droppedExt}' is not a script type — using '{baseName}'");
            }
        }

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
                _systemLine($"[editor] created '{Path.GetFileName(candidate)}'");
            }
            catch (Exception ex)
            {
                ErrorLog.Log("OpenScriptInEditor.Create", ex);
                _systemLine(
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
            _systemLine(route == Genie.App.ScriptEditing.ScriptEditRoute.External
                ? $"[editor] opened '{Path.GetFileName(path)}' in the external editor"
                : $"[editor] opened '{Path.GetFileName(path)}'");
        }
        catch (Exception ex)
        {
            ErrorLog.Log(logContext, ex);
            _systemLine($"[editor] failed to open '{Path.GetFileName(path)}': {ex.Message}");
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
        var core = _core();
        if (core is null) return Array.Empty<string>();
        var dir = core.Scripts.ScriptsDir;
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
}
