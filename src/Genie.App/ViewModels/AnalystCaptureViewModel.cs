using System.Reactive;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Genie.App.Diagnostics;
using Genie.App.Settings;
using Genie.Core.Capture;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;

namespace Genie.App.ViewModels;

/// <summary>
/// The Analyst Capture feature (the Analyst menu): redacted, analyst-readable
/// session captures — enable gate with a one-time explainer, recipe and manual
/// captures, and the capture/recipe folder pickers. Extracted verbatim from
/// MainWindowViewModel (public #606, no behaviour change); the host owns the
/// instance as <c>Capture</c> and supplies its context through delegates, so
/// this file has no reference back to the main view-model. The host also calls
/// <see cref="StopCapture"/> on disconnect and <see cref="OnScriptFinished"/>
/// from its per-connect script hook.
/// </summary>
public sealed class AnalystCaptureViewModel : ReactiveObject
{
    // ── Host context (all supplied by MainWindowViewModel) ────────────────────
    private readonly Func<Genie.Core.GenieCore?> _core;
    private readonly Func<bool>                  _isConnected;
    private readonly Action<string>              _systemLine;        // GameText.AddSystemLine
    private readonly Func<string?>               _profileCharacter;  // ConnectedProfile?.CharacterName
    private readonly Func<string?>               _characterGuild;
    private readonly Func<string?>               _connectionMode;    // LastConnectionConfig?.Mode
    private readonly Func<PathSettings>          _paths;
    private readonly Action<string>              _savePaths;         // arg = ErrorLog tag
    private readonly Action<string, string>      _openFolder;        // (dir, logTag)
    private readonly string                      _builtinRecipesDir;

    // ── State ─────────────────────────────────────────────────────────────────
    private AnalystCapture? _analystCapture;

    /// <summary>The script a recipe capture started, so the ScriptFinished hook
    /// can close exactly that capture. Null for manual captures.</summary>
    private string? _activeCaptureScript;

    /// <summary>True once the one-time "what Analyst Capture does" explainer has
    /// been accepted this session.</summary>
    private bool _captureExplained;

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

    public AnalystCaptureViewModel(
        Func<Genie.Core.GenieCore?> core,
        Func<bool>                  isConnected,
        Action<string>              systemLine,
        Func<string?>               profileCharacter,
        Func<string?>               characterGuild,
        Func<string?>               connectionMode,
        Func<PathSettings>          paths,
        Action<string>              savePaths,
        Action<string, string>      openFolder,
        string                      builtinRecipesDir)
    {
        _core              = core;
        _isConnected       = isConnected;
        _systemLine        = systemLine;
        _profileCharacter  = profileCharacter;
        _characterGuild    = characterGuild;
        _connectionMode    = connectionMode;
        _paths             = paths;
        _savePaths         = savePaths;
        _openFolder        = openFolder;
        _builtinRecipesDir = builtinRecipesDir;

        ToggleAnalystCaptureCommand = ReactiveCommand.CreateFromTask(ToggleAnalystCaptureAsync);
        RunRecipeCommand            = ReactiveCommand.CreateFromTask<RecipeMenuItem>(item => RunRecipeAsync(item.Recipe));
        StartManualCaptureCommand   = ReactiveCommand.CreateFromTask(StartManualCaptureAsync);
        StopCaptureCommand          = ReactiveCommand.Create(() => StopCapture("stopped by user"));
        OpenCaptureFolderCommand    = ReactiveCommand.Create(OpenCaptureFolder);
        SetCaptureFolderCommand     = ReactiveCommand.CreateFromTask(async () => { await SetCaptureFolderAsync(); });
        SetRecipeFolderCommand      = ReactiveCommand.CreateFromTask(SetRecipeFolderAsync);

        // A command with no ThrownExceptions subscriber takes the process down
        // when its body throws. Every one here is logged and reported instead.
        Observe(ToggleAnalystCaptureCommand, nameof(ToggleAnalystCaptureCommand));
        Observe(RunRecipeCommand,            nameof(RunRecipeCommand));
        Observe(StartManualCaptureCommand,   nameof(StartManualCaptureCommand));
        Observe(StopCaptureCommand,          nameof(StopCaptureCommand));
        Observe(OpenCaptureFolderCommand,    nameof(OpenCaptureFolderCommand));
        Observe(SetCaptureFolderCommand,     nameof(SetCaptureFolderCommand));
        Observe(SetRecipeFolderCommand,      nameof(SetRecipeFolderCommand));
        RefreshRecipes();
    }

    private void Observe(IHandleObservableErrors command, string name)
        => command.ThrownExceptions.Subscribe(ex =>
        {
            ErrorLog.Log(name, ex);
            _systemLine($"[analyst] {ex.Message}");
        });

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
        AddFrom(_paths().CaptureRecipeDirectory);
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
        _systemLine("[analyst] capture enabled — run a recipe or Start Manual Capture from the Analyst menu.");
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
            _systemLine($"[analyst] recipe script not found: {recipe.Cmd}");
            return;
        }

        if (!StartCapture(dir, recipe, Path.GetFileNameWithoutExtension(cmdPath))) return;
        if (!_core()!.Scripts.TryStartFile(cmdPath))
            StopCapture("recipe failed to start");
    }

    /// <summary>Start a manual (recipe-less) capture; the user drives the game and
    /// stops it via Analyst → Stop Capture.</summary>
    private async Task StartManualCaptureAsync()
    {
        if (!EnsureCaptureReady()) return;
        var dir = await EnsureCaptureFolderAsync();
        if (dir is null) return;
        if (!StartCapture(dir, recipe: null, activeScript: null)) return;
        _systemLine("[analyst] manual capture started — stop it via Analyst → Stop Capture.");
    }

    /// <summary>Guard shared by the capture entry points: feature on + connected.</summary>
    private bool EnsureCaptureReady()
    {
        if (!AnalystCaptureEnabled)
        {
            _systemLine("[analyst] enable Analyst Capture first (Analyst menu).");
            return false;
        }
        if (_core() is null || !_isConnected())
        {
            _systemLine("[analyst] connect first — capture needs a live session.");
            return false;
        }
        return true;
    }

    /// <summary>(Re)create the capture for <paramref name="dir"/> and start it on
    /// the current core's streams. Recreated per start since the dir is user-chosen.
    /// False when the folder cannot be written (read-only, locked by a sync
    /// client, full): the reason is shown and nothing is capturing.</summary>
    private bool StartCapture(string dir, CaptureRecipe? recipe, string? activeScript)
    {
        var core = _core()!;
        var name = !string.IsNullOrWhiteSpace(core.State.CharacterName)
            ? core.State.CharacterName
            : _profileCharacter() ?? "unknown";

        var guild = _characterGuild();
        var meta = new Dictionary<string, string?>
        {
            ["guild"]          = string.IsNullOrWhiteSpace(guild) ? null : guild,
            ["connectionMode"] = _connectionMode(),
        };

        _analystCapture?.Dispose();
        _analystCapture = null;
        try
        {
            var capture = new AnalystCapture(dir,
                m => Avalonia.Threading.Dispatcher.UIThread.Post(() => _systemLine(m)));
            capture.Start(core.RawXmlStream, core.GameEvents, name, DateTime.UtcNow, recipe,
                extraMeta: meta, sentCommands: core.SentCommands);
            _analystCapture = capture;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                      or NotSupportedException or System.Security.SecurityException)
        {
            ErrorLog.Log("StartCapture", ex);
            _activeCaptureScript = null;
            IsCapturing = false;
            _systemLine($"[analyst] cannot write to {dir}: {ex.Message}");
            return false;
        }

        _activeCaptureScript = activeScript;
        IsCapturing = true;
        return true;
    }

    /// <summary>Stop the active capture (if any), writing its meta sidecar. Also
    /// called by the host when the session disconnects or errors.</summary>
    public void StopCapture(string reason)
    {
        if (!IsCapturing && _analystCapture is null) return;
        _analystCapture?.Stop();
        _activeCaptureScript = null;
        IsCapturing = false;
        _systemLine($"[analyst] capture stopped ({reason}).");
    }

    /// <summary>Host hook for the per-connect ScriptFinished subscription: when a
    /// recipe's `.cmd` finishes, close the capture it opened so the meta/timings
    /// land without the user clicking Stop. Manual captures (no active capture
    /// script) are unaffected — they stop on demand.</summary>
    public void OnScriptFinished(string name)
    {
        if (IsCapturing && _activeCaptureScript is { } s &&
            string.Equals(s, name, StringComparison.OrdinalIgnoreCase))
            StopCapture("recipe complete");
    }

    /// <summary>Resolve the capture output dir, prompting for one if unset
    /// ("user-picked"). Returns null if the user cancels.</summary>
    private async Task<string?> EnsureCaptureFolderAsync()
    {
        var dir = _paths().CaptureOutputDirectory;
        if (!string.IsNullOrWhiteSpace(dir))
        {
            try { Directory.CreateDirectory(dir); return dir; }
            catch (Exception ex) { ErrorLog.Log("EnsureCaptureFolder", ex); }
        }
        return await SetCaptureFolderAsync();
    }

    /// <summary>Folder picker for the capture output dir. Persists + returns the
    /// chosen path (null on cancel).</summary>
    private async Task<string?> SetCaptureFolderAsync()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return null;
        if (desktop.MainWindow?.StorageProvider is not { } sp) return null;

        IStorageFolder? start = null;
        var current = _paths().CaptureOutputDirectory;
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

        _paths().CaptureOutputDirectory = path;
        _savePaths("SaveCaptureFolder");
        _systemLine($"[analyst] capture folder: {path}");
        return path;
    }

    /// <summary>Folder picker for an extra user-recipe dir; reloads the recipe list.</summary>
    private async Task SetRecipeFolderAsync()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return;
        if (desktop.MainWindow?.StorageProvider is not { } sp) return;

        IStorageFolder? start = null;
        var current = _paths().CaptureRecipeDirectory;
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

        _paths().CaptureRecipeDirectory = path;
        _savePaths("SaveRecipeFolder");
        RefreshRecipes();
        _systemLine($"[analyst] recipe folder: {path} ({CaptureRecipes.Count} recipe(s) total).");
    }

    /// <summary>Open the capture output dir in the OS file browser (creates it if
    /// needed).</summary>
    private void OpenCaptureFolder()
    {
        var dir = _paths().CaptureOutputDirectory;
        if (string.IsNullOrWhiteSpace(dir))
        {
            _systemLine("[analyst] no capture folder set — use Analyst → Set Capture Folder first.");
            return;
        }
        _openFolder(dir, "OpenCaptureFolder");
    }
}
