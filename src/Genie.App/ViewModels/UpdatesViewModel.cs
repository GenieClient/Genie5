using System.Reactive;
using System.Reactive.Linq;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;

namespace Genie.App.ViewModels;

/// <summary>
/// The Updates glue (core app, maps, plugins, scripts): the Help ▸ Check for
/// Updates dialog launch, the Help ▸ Update Settings checkboxes persisted in
/// update-feeds.json, the background startup check that drives the Help-menu
/// ● badge + status-bar notice strip, and the `#plugin sources / add / update`
/// command-bar verbs. Extracted verbatim from MainWindowViewModel (public
/// #606, no behaviour change). The host supplies context through delegates;
/// the test gate that suppresses the startup check
/// (<c>MainWindowViewModel.StartupUpdateCheckEnabled</c>) stays on the host,
/// which consults it before calling <see cref="CheckInBackground"/>.
/// </summary>
public sealed class UpdatesViewModel : ReactiveObject
{
    private readonly Func<Genie.Core.GenieCore?>   _core;
    private readonly Func<Settings.PathSettings?>  _paths;
    private readonly string                        _configDir;
    private readonly Func<string>                  _pluginsDir;
    private readonly Action<string>                _systemLine;
    private readonly Action                        _refreshPluginList;

    public UpdatesViewModel(
        Func<Genie.Core.GenieCore?>  core,
        Func<Settings.PathSettings?> paths,
        string                       configDir,
        Func<string>                 pluginsDir,
        Action<string>               systemLine,
        Action                       refreshPluginList)
    {
        _core              = core;
        _paths             = paths;
        _configDir         = configDir;
        _pluginsDir        = pluginsDir;
        _systemLine        = systemLine;
        _refreshPluginList = refreshPluginList;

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
            var mapsDir    = _paths()?.MapsDirectory is { Length: > 0 } md
                                 ? md
                                 : Path.Combine(Path.GetDirectoryName(_configDir)!, "Maps");
            var zoneRepo   = _core()?.ZoneRepository ?? new Genie.Core.Mapper.MapZoneRepository();
            var pluginMgr  = _core()?.Plugins;
            // Scripts pull into the repo-scripts target: ScriptDir unless the
            // user set a separate reposcriptdir (issue #221) — the engine
            // resolves from ScriptDir first and falls back to the repo dir, so
            // pulled scripts stay runnable while local edits survive updates.
            // Pre-connect, the shared root.
            var scriptsDir = _core() is { } c
                                 ? c.Config.RepoScriptDir
                                 : Path.Combine(Path.GetDirectoryName(_configDir)!, "Scripts");
            var vm = new UpdatesDialogViewModel(store, mapsDir, _pluginsDir(), scriptsDir, zoneRepo, pluginMgr);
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

        DismissUpdateNoticeCommand = ReactiveCommand.Create(() => { UpdateNotice = ""; });

        this.WhenAnyValue(x => x.UpdatesAvailable)
            .Subscribe(_ => this.RaisePropertyChanged(nameof(HelpMenuHeader)));
    }

    // ── Help menu (Updates) ─────────────────────────────────────────────────
    public ReactiveCommand<Unit, Unit>               ShowUpdatesCommand { get; }
    public Interaction<UpdatesDialogViewModel, Unit> ShowUpdatesDialog  { get; } = new();

    /// <summary>True when a background check found at least one enabled feed with an update available.
    /// Drives the Help-menu badge ("Help ●") so users see availability without opening the dialog.</summary>
    [Reactive] public bool UpdatesAvailable { get; private set; }
    /// <summary>Menu header bound by MainWindow.axaml — appends a bullet when <see cref="UpdatesAvailable"/>.</summary>
    public string HelpMenuHeader => UpdatesAvailable ? "_Help ●" : "_Help";

    // ── Help ▸ Update Settings (per-kind startup-check + auto-apply) ──────────
    // Eight checkboxes persisted in update-feeds.json (FeedConfig.*Policy).
    // Setters write through immediately; _updateTogglesLoading suppresses the
    // write-back while Initialize seeds the initial values from disk.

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
    /// while <see cref="Initialize"/> is seeding the checkboxes from that same file.</summary>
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

    /// <summary>Seed the eight Update Settings checkboxes from update-feeds.json,
    /// and point the shared GitHub listings cache (rate-limit budget) at the
    /// data root — called once by the host, at the same constructor position
    /// the inlined code ran at before the #606 extraction.</summary>
    public void Initialize()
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

        // Listings cache + rate-limit deadline, shared by every Genie window
        // (see GithubApiBudget) — keeps re-checks off GitHub's hourly quota.
        Genie.Core.Update.Sources.GithubApiBudget.CacheDirectory =
            Path.Combine(Path.GetDirectoryName(_configDir)!, "Cache", "github");
    }

    // ── Status-bar update notice (non-intrusive strip above the vitals bar) ──

    /// <summary>One-line summary of what the startup check found / auto-applied
    /// (e.g. "Updates available: Core, Scripts" or "Auto-updated Maps (3 files)").
    /// Empty = the notice strip is collapsed. Click opens the Updates dialog;
    /// the × dismisses until the next check finds something new.</summary>
    [Reactive] public string UpdateNotice { get; private set; } = "";

    public ReactiveCommand<Unit, Unit> DismissUpdateNoticeCommand { get; }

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

    /// <summary>Fire-and-forget entry point for the host's startup check.</summary>
    public void CheckInBackground(bool includeCore = true)
        => _ = CheckForUpdatesInBackgroundAsync(includeCore);

    private async Task CheckForUpdatesInBackgroundAsync(bool includeCore = true)
    {
        try
        {
            var store   = new Genie.Core.Update.FeedConfigStore(_configDir);
            var cfg     = store.Load();
            var mapsDir = _paths()?.MapsDirectory is { Length: > 0 } md
                              ? md
                              : Path.Combine(Path.GetDirectoryName(_configDir)!, "Maps");
            var zoneRepo = _core()?.ZoneRepository ?? new Genie.Core.Mapper.MapZoneRepository();
            var pluginMgr = _core()?.Plugins;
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
                            feed, src, _pluginsDir(), pluginMgr, channel,
                            pin:     ct => Genie.Core.Plugins.PluginRegistryClient.Shared.FindAsync(feed.Owner, feed.Repo, ct),
                            persist: () => store.Save(cfg));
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
            var scriptsDir = _core() is { } c
                                 ? c.Config.RepoScriptDir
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
    // PluginSourceParser + FeedConfigStore). The host's #plugin dispatcher routes
    // the feed-management verbs here; the load/unload/enable verbs stay with the
    // host's Plugins-menu glue.

    private Genie.Core.Update.FeedConfigStore PluginFeedStore()
        => new(_configDir);

    public void PluginCmdSources()
    {
        var cfg = PluginFeedStore().Load();
        _systemLine("[plugin] sources:");
        if (cfg.Plugins.Count == 0)
        {
            _systemLine("  (none configured) — try `#plugin add https://github.com/Owner/Repo`");
            return;
        }
        foreach (var f in cfg.Plugins)
        {
            var enabled = f.Enabled ? "on " : "off";
            var src     = string.IsNullOrEmpty(f.Owner) ? f.ManifestUrl : $"{f.Owner}/{f.Repo}";
            var trust   = f.IsFromRegistry ? $"registry, pinned {(f.PinnedVersion.Length > 0 ? f.PinnedVersion : "(not installed)")}" : "unchecked";
            _systemLine($"  [{enabled}] {f.Name}  ({f.Kind} · {src})  asset={f.AssetPattern}  {trust}");
        }
    }

    public async Task PluginCmdAddSourceAsync(string arguments)
    {
        // "#plugin add <source>" or "#plugin add <source> confirm".
        var words     = (arguments ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var confirmed = words.Length > 1 && words[^1].Equals("confirm", StringComparison.OrdinalIgnoreCase);
        var url       = words.Length == 0 ? "" : words[0];
        if (url.Length == 0 || words.Length > (confirmed ? 2 : 1))
        {
            _systemLine("[plugin] usage: #plugin add <github-url-or-owner/repo> [confirm]");
            return;
        }

        if (!Genie.Core.Update.PluginSourceParser.TryParse(url, out var entry, out var err))
        {
            _systemLine($"[plugin] {err}");
            return;
        }

        // Listed in the curated registry, or the user's own choice (public #582)?
        var (fromRegistry, fault) = await Genie.Core.Plugins.PluginRegistryClient.Shared.ClassifyAsync(entry);
        if (!fromRegistry && !confirmed)
        {
            _systemLine($"[plugin] {entry.Owner}/{entry.Repo} is not in the plugin registry"
                        + (fault is null ? "." : $" (the registry could not be read: {fault})."));
            _systemLine("[plugin] A plugin runs inside Genie with full access to what you type, your character's data and your computer, and nothing checks this one. Add it only if you trust its author.");
            _systemLine($"[plugin] To add it anyway: #plugin add {url} confirm");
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
            _systemLine($"[plugin] (replacing existing entry for {entry.Id})");
        }
        cfg.Plugins.Add(entry);

        if (store.Save(cfg))
            _systemLine($"[plugin] added '{entry.Name}' ({entry.Owner}/{entry.Repo}, asset {entry.AssetPattern}"
                        + (fromRegistry ? ", from the plugin registry" : ", unchecked")
                        + $"). Run `#plugin update {entry.Name}` to install.");
        else
            _systemLine($"[plugin] failed to save {store.FilePath}");
    }

    public async Task PluginCmdUpdateAsync(string idOrName)
    {
        var store   = PluginFeedStore();
        var cfg     = store.Load();
        var channel = cfg.Core.Channel;
        var targets = string.IsNullOrWhiteSpace(idOrName)
            ? cfg.Plugins.Where(p => p.Enabled).ToList()
            : cfg.Plugins.Where(p =>
                  p.Enabled &&
                  (p.Id.Equals(idOrName,   StringComparison.OrdinalIgnoreCase) ||
                   p.Name.Equals(idOrName, StringComparison.OrdinalIgnoreCase))).ToList();

        if (targets.Count == 0)
        {
            _systemLine(string.IsNullOrWhiteSpace(idOrName)
                ? "[plugin] no enabled plugin sources to update."
                : $"[plugin] no enabled source matches '{idOrName}'. Try `#plugin sources`.");
            return;
        }

        foreach (var feed in targets)
        {
            await PluginCmdUpdateOneAsync(feed, channel, () => store.Save(cfg));
        }
    }

    private async Task PluginCmdUpdateOneAsync(Genie.Core.Update.FeedEntry feed, string channel, Action persist)
    {
        Genie.Core.Update.Sources.IReleaseSource source;
        switch (feed.Kind.ToLowerInvariant())
        {
            case "github-releases":
                source = new Genie.Core.Update.Sources.GithubReleasesSource(feed.Owner, feed.Repo);
                break;
            default:
                _systemLine($"[plugin] source kind '{feed.Kind}' not supported yet (entry: {feed.Name}).");
                return;
        }

        var updater = new Genie.Core.Update.Updaters.PluginUpdater(
            feed:       feed,
            source:     source,
            pluginsDir: _pluginsDir(),
            manager:    _core()!.Plugins,
            channel:    channel,
            pin:        ct => Genie.Core.Plugins.PluginRegistryClient.Shared.FindAsync(feed.Owner, feed.Repo, ct),
            persist:    persist);

        var progress = new Progress<Genie.Core.Update.UpdateProgress>(p =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                _systemLine($"[plugin:{feed.Name}] {p.Item} — {p.Status}")));

        try
        {
            var check = await updater.CheckAsync();
            if (check.Failed)
            {
                _systemLine($"[plugin:{feed.Name}] check failed: {check.LatestVersion}");
                return;
            }
            if (!check.UpdateAvailable)
            {
                _systemLine($"[plugin:{feed.Name}] up to date ({check.LatestVersion}).");
                return;
            }

            _systemLine($"[plugin:{feed.Name}] update available: {updater.CurrentVersion} → {check.LatestVersion}");
            var result = await updater.ApplyAsync(progress);
            _systemLine($"[plugin:{feed.Name}] {result.Summary}");
            foreach (var e in result.Errors) _systemLine($"[plugin:{feed.Name}] ERROR: {e}");
            _refreshPluginList();
        }
        catch (Exception ex)
        {
            _systemLine($"[plugin:{feed.Name}] FAILED: {ex.Message}");
        }
    }
}
