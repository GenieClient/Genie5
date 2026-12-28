using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Linq;
using Avalonia.Threading;
using Genie.App.Services;
using Genie.Core.Mapper;
using Genie.Core.Plugins;
using Genie.Core.Update;
using Genie.Core.Update.Sources;
using Genie.Core.Update.Updaters;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;

namespace Genie.App.ViewModels;

/// <summary>
/// Which tab an Add Source request came from. Drives the Add Source dialog's
/// title/header and whether the third-party-code acknowledgment is required
/// (Plugins and Scripts — both are executable content; Maps is pure data).
/// </summary>
public enum AddSourceKind { Maps, Plugins, Scripts }

/// <summary>
/// Backs the Updates dialog. Four tabs:
///
///   - <b>Core</b>: placeholder for Phase 4. Shows the installed Genie.App
///     assembly version + the selected channel; no live update path yet
///     (Velopack integration lands in Phase 4).
///   - <b>Maps</b>: one <see cref="UpdateFeedRow"/> per github-contents
///     feed. Per-row Check uses <see cref="MapsUpdater.CheckAsync"/>,
///     Update calls <see cref="MapsUpdater.ApplyAsync"/> on a single-source
///     updater so each row operates independently — same code path the
///     File → Update Maps menu uses.
///   - <b>Plugins</b>: one row per github-releases feed. Per-row Check
///     and Update use <see cref="PluginUpdater"/> wired against the live
///     <see cref="PluginManager"/> so installs hot-swap without restart.
///   - <b>Scripts</b>: one row per github-tree feed. Per-row Check and
///     Update use <see cref="ScriptsUpdater"/> — git-pull semantics into
///     the Scripts directory, mirroring the repo's subfolders.
///
/// All persistence goes through <see cref="FeedConfigStore"/> at
/// <c>{ConfigDir}/update-feeds.json</c>.
/// </summary>
public sealed class UpdatesDialogViewModel : ReactiveObject
{
    private readonly FeedConfigStore     _store;
    private readonly string              _mapsDir;
    private readonly string              _pluginsDir;
    private readonly string              _scriptsDir;
    private readonly MapZoneRepository   _zoneRepo;
    private readonly PluginManager?      _pluginManager;
    private          FeedConfig          _config;

    // ── Core tab (Velopack-backed) ─────────────────────────────────────────

    /// <summary>Friendly version string ("5.0.0-alpha.3.2") read via
    /// <see cref="Genie.Core.GenieCore.HostVersionString"/> — sourced from the
    /// csproj's <c>&lt;InformationalVersion&gt;</c>, NOT the assembly version
    /// (which is pinned at <c>5.0.0.0</c> for strong-name binding stability
    /// across point releases). Distinct from
    /// <see cref="CoreAppUpdater.CurrentVersion"/> which reflects Velopack's
    /// install manifest (only meaningful when launched from a vpk install).</summary>
    public string CoreInstalledVersion { get; }

    /// <summary>Latest release available on the selected channel, or a state message
    /// ("Up to date", "(dev build)", an error). Drives the Core tab's status line.</summary>
    [Reactive] public string CoreLatestVersion { get; private set; } = "(not checked yet)";

    /// <summary>True after a successful Check that found a newer release — gates the Update button.</summary>
    [Reactive] public bool   CoreUpdateAvailable { get; private set; }

    /// <summary>True when the last Core check could not complete (offline,
    /// GitHub rate limit) — the status line then shows the reason in the
    /// warning colour instead of the success green.</summary>
    [Reactive] public bool   CoreCheckFailed     { get; private set; }

    /// <summary>True while a Check or Update is in flight on the Core tab.</summary>
    [Reactive] public bool   CoreIsBusy          { get; private set; }

    /// <summary>True when running from a Velopack install — when false, Update is disabled with a friendly message.</summary>
    [Reactive] public bool   CoreCanUpdate       { get; private set; }

    /// <summary>Bound to the channel ComboBox. Persisted on change to <see cref="CoreFeed.Channel"/>.</summary>
    [Reactive] public string CoreChannel { get; set; } = "stable";

    /// <summary>0–100 fill for the Core progress bar. Driven by the
    /// <see cref="UpdateProgress"/> stream during an update.</summary>
    [Reactive] public double CoreProgress { get; private set; }

    /// <summary>True when the current phase has no measurable fraction (the
    /// delta-reconstruction tail, verify, restart) — the bar renders as a
    /// marquee instead of a fill so it never looks frozen.</summary>
    [Reactive] public bool   CoreProgressIndeterminate { get; private set; }

    /// <summary>Gates the progress bar's visibility — shown only while an
    /// update is actually running, hidden at rest.</summary>
    [Reactive] public bool   CoreProgressActive { get; private set; }

    /// <summary>The current phase label ("Downloading", "Applying patch",
    /// "Verifying", "Restarting") shown beside the bar.</summary>
    [Reactive] public string CoreProgressPhase { get; private set; } = "";

    public IReadOnlyList<string> AvailableChannels { get; } = new[] { "stable", "beta" };

    public ReactiveCommand<Unit, Unit> CheckCoreCommand  { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> UpdateCoreCommand { get; private set; } = null!;

    /// <summary>
    ///   The Velopack platform channel resolved at construction time
    ///   (e.g. "linux", "osx", "osx-x64", or "(default / win)" on Windows).
    ///   Surfaces on the Core tab so the user / Jason can confirm at a
    ///   glance that a Mac/Linux install is reading the right RELEASES file.
    /// </summary>
    [Reactive] public string CorePlatformChannel { get; private set; } = "(default / win)";

    private CoreAppUpdater _coreUpdater = null!;

    // ── Maps + Plugins + Scripts tabs ──────────────────────────────────────

    public ObservableCollection<UpdateFeedRow> MapsFeeds    { get; } = new();
    public ObservableCollection<UpdateFeedRow> PluginsFeeds { get; } = new();
    public ObservableCollection<UpdateFeedRow> ScriptsFeeds { get; } = new();

    // ── Global / footer ────────────────────────────────────────────────────

    [Reactive] public string Status  { get; private set; } = "";
    [Reactive] public bool   IsBusy  { get; private set; }

    public ReactiveCommand<Unit, Unit>                       CheckAllCommand           { get; }
    public ReactiveCommand<Unit, Unit>                       AddMapsSourceCommand      { get; }
    public ReactiveCommand<Unit, Unit>                       AddPluginsSourceCommand   { get; }
    public ReactiveCommand<Unit, Unit>                       AddScriptsSourceCommand   { get; }

    /// <summary>
    /// Code-behind handler shows the Add Source dialog. The kind selects the
    /// dialog's title/header and whether the third-party-code acknowledgment
    /// appears (Plugins and Scripts — both are executable content).
    /// </summary>
    public Interaction<AddSourceKind, FeedEntry?>            ShowAddSourceDialog       { get; } = new();

    /// <summary>Code-behind shows the per-file chooser for a Scripts row; null result = cancelled.</summary>
    public Interaction<ScriptFilesRequest, ScriptFilesResult?> ShowScriptFilesDialog   { get; } = new();

    /// <summary>Designer ctor.</summary>
    public UpdatesDialogViewModel() : this(
        new FeedConfigStore(Path.GetTempPath()),
        Path.GetTempPath(),
        Path.GetTempPath(),
        Path.GetTempPath(),
        new MapZoneRepository(),
        null) { }

    public UpdatesDialogViewModel(
        FeedConfigStore      store,
        string               mapsDir,
        string               pluginsDir,
        string               scriptsDir,
        MapZoneRepository    zoneRepo,
        PluginManager?       pluginManager)
    {
        _store         = store;
        _mapsDir       = mapsDir;
        _pluginsDir    = pluginsDir;
        _scriptsDir    = scriptsDir;
        _zoneRepo      = zoneRepo;
        _pluginManager = pluginManager;

        _config = _store.Load();
        CoreChannel          = string.IsNullOrWhiteSpace(_config.Core.Channel) ? "stable" : _config.Core.Channel;
        CoreInstalledVersion = Genie.Core.GenieCore.HostVersionString;

        RebuildCoreUpdater();
        CoreLatestVersion = CoreCanUpdate
            ? "(not checked yet)"
            : "(dev build — install via Velopack-built installer to enable in-app updates)";

        // Channel change: persist immediately AND rebuild the CoreAppUpdater
        // since prerelease=true/false is baked into Velopack's GithubSource
        // at construction time, not switched on the fly.
        this.WhenAnyValue(x => x.CoreChannel)
            .Skip(1)
            .Subscribe(v =>
            {
                _config.Core.Channel = v;
                _store.Save(_config);
                RebuildCoreUpdater();
                CoreLatestVersion   = "(not checked yet)";
                CoreUpdateAvailable = false;
                CoreCheckFailed     = false;
            });

        RefreshRows();

        var notBusy     = this.WhenAnyValue(x => x.IsBusy).Select(b => !b);
        var coreNotBusy = this.WhenAnyValue(x => x.CoreIsBusy).Select(b => !b);
        var canUpdate   = this.WhenAnyValue(
            x => x.CoreIsBusy, x => x.CoreUpdateAvailable, x => x.CoreCanUpdate,
            (busy, avail, can) => !busy && avail && can);

        CheckAllCommand         = ReactiveCommand.CreateFromTask(CheckAllAsync,    notBusy);
        AddMapsSourceCommand    = ReactiveCommand.CreateFromTask(AddMapsAsync,     notBusy);
        AddPluginsSourceCommand = ReactiveCommand.CreateFromTask(AddPluginsAsync,  notBusy);
        AddScriptsSourceCommand = ReactiveCommand.CreateFromTask(AddScriptsAsync,  notBusy);
        CheckCoreCommand        = ReactiveCommand.CreateFromTask(CheckCoreAsync,   coreNotBusy);
        UpdateCoreCommand       = ReactiveCommand.CreateFromTask(UpdateCoreAsync,  canUpdate);
    }

    private void RebuildCoreUpdater()
    {
        var url = $"https://github.com/{_config.Core.Owner}/{_config.Core.Repo}";
        // The dialog is the one place a downgrade may be offered: the user
        // reads what Check found and clicks Update. See ChannelDowngradePolicy.
        _coreUpdater        = new CoreAppUpdater(url, _config.Core.Channel, allowChannelDowngrade: true);
        CoreCanUpdate       = _coreUpdater.IsInstalled;
        CorePlatformChannel = _coreUpdater.PlatformChannel;
    }

    private async Task CheckCoreAsync()
    {
        CoreIsBusy = true;
        try
        {
            var r = await _coreUpdater.CheckAsync();
            CoreUpdateAvailable = r.UpdateAvailable;
            CoreCheckFailed     = r.Failed;
            if (r.Failed)
            {
                // The check never got an answer (offline, GitHub rate limit).
                // "Core is up to date." here would be a guess — say it failed.
                CoreLatestVersion = r.LatestVersion;
                Status            = "Core check failed — see the Core tab.";
                return;
            }
            // Leaving the beta channel: the stable release on offer is OLDER
            // than the installed pre-release. Say so before the user clicks —
            // "update available" would be misleading for a roll-back (#455).
            var downgrade = r.UpdateAvailable && _coreUpdater.PendingIsDowngrade;
            CoreLatestVersion   = downgrade
                ? $"{r.LatestVersion} is the latest stable release. You have {_coreUpdater.CurrentVersion}, " +
                  $"a newer pre-release. Update and Restart replaces it with {r.LatestVersion}."
                : r.UpdateAvailable
                    ? $"{r.LatestVersion} (you have {_coreUpdater.CurrentVersion})"
                    : r.LatestVersion;
            Status = downgrade
                ? $"Core: {r.LatestVersion} (stable) can replace the installed pre-release."
                : r.UpdateAvailable
                    ? $"Core update available: {r.LatestVersion}"
                    : "Core is up to date.";
        }
        catch (Exception ex)
        {
            CoreCheckFailed = true;
            Status = $"Core check failed: {ex.Message}";
        }
        finally { CoreIsBusy = false; }
    }

    private async Task UpdateCoreAsync()
    {
        CoreIsBusy         = true;
        CoreProgressActive = true;
        try
        {
            var progress = new Progress<UpdateProgress>(p =>
                Dispatcher.UIThread.Post(() =>
                {
                    CoreProgressPhase         = p.Item;
                    CoreProgressIndeterminate = p.Indeterminate || p.Total <= 0;
                    CoreProgress              = p.Total > 0
                        ? Math.Clamp(p.Current * 100.0 / p.Total, 0, 100)
                        : 0;
                    Status = $"Core: {p.Item} — {p.Status}";
                }));
            var r = await _coreUpdater.ApplyAsync(progress);
            Status = r.Summary;
            // On success Velopack should be relaunching the app — execution past
            // this point is rare. We leave the flag set so the UI doesn't allow
            // another download race in the brief window before exit.
        }
        catch (Exception ex) { Status = $"Core update failed: {ex.Message}"; }
        finally
        {
            CoreIsBusy         = false;
            CoreProgressActive = false;
        }
    }

    // ── Row construction ───────────────────────────────────────────────────

    private void RefreshRows()
    {
        MapsFeeds.Clear();
        foreach (var f in _config.Maps)
            MapsFeeds.Add(BuildMapsRow(f));

        PluginsFeeds.Clear();
        foreach (var f in _config.Plugins)
            PluginsFeeds.Add(BuildPluginsRow(f));

        ScriptsFeeds.Clear();
        foreach (var f in _config.Scripts)
            ScriptsFeeds.Add(BuildScriptsRow(f));
    }

    private UpdateFeedRow BuildMapsRow(FeedEntry feed) =>
        new(feed,
            check:  (f, ct)         => CheckOneAsync(f,  Kind.Maps,    ct),
            apply:  (f, prog, ct)   => ApplyOneAsync(f,  Kind.Maps,    prog, ct),
            toggle: (f, on)         => ToggleFeed(f, on),
            remove: f               => RemoveFeed(f, Kind.Maps),
            saveMapFolders: SaveMapFolders);

    /// <summary>A Maps row's Festivals / Quests checkbox flipped — the row
    /// already wrote the flag onto its <see cref="FeedEntry"/>; persist it.</summary>
    private void SaveMapFolders(FeedEntry feed)
    {
        _store.Save(_config);
        var on = new List<string>(2);
        if (feed.IncludeFestivalMaps) on.Add("festival");
        if (feed.IncludeQuestMaps)    on.Add("quest");
        Status = on.Count == 0
            ? $"'{feed.Name}' pulls the root folder only."
            : $"'{feed.Name}' also pulls its {string.Join(" and ", on)} maps on the next Update.";
    }

    private UpdateFeedRow BuildPluginsRow(FeedEntry feed) =>
        new(feed,
            check:  (f, ct)         => CheckOneAsync(f,  Kind.Plugins, ct),
            apply:  (f, prog, ct)   => ApplyOneAsync(f,  Kind.Plugins, prog, ct),
            toggle: (f, on)         => ToggleFeed(f, on),
            remove: f               => RemoveFeed(f, Kind.Plugins));

    private UpdateFeedRow BuildScriptsRow(FeedEntry feed) =>
        new(feed,
            check:  (f, ct)         => CheckOneAsync(f,  Kind.Scripts, ct),
            apply:  (f, prog, ct)   => ApplyOneAsync(f,  Kind.Scripts, prog, ct),
            toggle: (f, on)         => ToggleFeed(f, on),
            remove: f               => RemoveFeed(f, Kind.Scripts),
            chooseFiles: ChooseScriptFilesAsync);

    /// <summary>
    /// "Files…" flow for a Scripts row: list what differs (ignored files
    /// included, flagged), let the user tick which to update and which to
    /// ignore permanently, persist the ignore list, then pull only the ticked
    /// files. Returns the row's new status line.
    /// </summary>
    private async Task<string> ChooseScriptFilesAsync(FeedEntry feed, IProgress<UpdateProgress>? progress)
    {
        try
        {
            var lister = (ScriptsUpdater)BuildUpdater(feed, Kind.Scripts);
            var (files, errors) = await lister.ListChangesAsync();
            if (files.Count == 0 && feed.IgnoredFiles.Count == 0)
                return errors.Count > 0 ? $"Check failed: {errors[0]}" : "Up to date — no files to choose.";

            var result = await ShowScriptFilesDialog.Handle(new ScriptFilesRequest(feed.Name, files));
            if (result is null) return "File selection cancelled.";

            // Keep ignores for files not in the listing (currently identical
            // upstream) so they stay ignored if upstream changes them later.
            var listed = files.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            feed.IgnoredFiles = feed.IgnoredFiles.Where(n => !listed.Contains(n))
                                    .Concat(result.Ignored)
                                    .Distinct(StringComparer.OrdinalIgnoreCase)
                                    .ToList();
            _store.Save(_config);

            if (result.UpdateNow.Count == 0)
                return $"Ignore list saved ({feed.IgnoredFiles.Count} file(s) ignored).";

            // Fresh updater so the ctor picks up the just-saved ignore list.
            var u = (ScriptsUpdater)BuildUpdater(feed, Kind.Scripts);
            var r = await u.ApplySelectedAsync(result.UpdateNow, progress);
            feed.LastChecked = DateTimeOffset.UtcNow;
            _store.Save(_config);
            return $"{r.Summary} {feed.IgnoredFiles.Count} file(s) ignored.";
        }
        catch (Exception ex)
        {
            return $"Update failed: {ex.Message}";
        }
    }

    // ── Per-feed Check / Apply (dispatched by Kind) ────────────────────────

    private enum Kind { Maps, Plugins, Scripts }

    private async Task<(string Status, string? Details)> CheckOneAsync(FeedEntry feed, Kind kind, CancellationToken ct)
    {
        try
        {
            IUpdater u = BuildUpdater(feed, kind);
            var r = await u.CheckAsync(ct);
            feed.LastChecked = DateTimeOffset.UtcNow;
            _store.Save(_config);
            if (r.Failed) return ($"Check failed: {r.LatestVersion}", null);
            var status = r.UpdateAvailable
                ? $"Update available: {u.CurrentVersion} → {r.LatestVersion}"
                : $"Up to date ({u.CurrentVersion}).";
            return (status, FormatChanges(r.Changes, r.Notes));
        }
        catch (Exception ex)
        {
            return ($"Check failed: {ex.Message}", null);
        }
    }

    /// <summary>Most file names listed per section in the hover text before
    /// collapsing to "…and N more" — keeps the tooltip on-screen for a first
    /// pull of a large repo (hundreds of "new" files).</summary>
    private const int MaxChangesListed = 40;

    /// <summary>
    /// Build the status line's hover text: changed files, then new files,
    /// each alphabetised, plus any per-source listing errors. Null when there
    /// is nothing to show so the tooltip stays hidden.
    /// </summary>
    internal static string? FormatChanges(IReadOnlyList<UpdateChange>? changes, string? notes)
    {
        var sb = new System.Text.StringBuilder();

        void Section(string title, IEnumerable<UpdateChange> items)
        {
            var names = items.Select(c => c.Name)
                             .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                             .ToList();
            if (names.Count == 0) return;
            if (sb.Length > 0) sb.AppendLine();
            sb.AppendLine($"{title} ({names.Count}):");
            foreach (var n in names.Take(MaxChangesListed))
                sb.AppendLine($"  {n}");
            if (names.Count > MaxChangesListed)
                sb.AppendLine($"  …and {names.Count - MaxChangesListed} more");
        }

        if (changes is { Count: > 0 })
        {
            Section("Changed", changes.Where(c => !c.IsNew));
            Section("New",     changes.Where(c =>  c.IsNew));
        }
        if (!string.IsNullOrWhiteSpace(notes))
        {
            if (sb.Length > 0) sb.AppendLine();
            sb.AppendLine(notes);
        }

        return sb.Length == 0 ? null : sb.ToString().TrimEnd();
    }

    private async Task<string> ApplyOneAsync(
        FeedEntry                  feed,
        Kind                       kind,
        IProgress<UpdateProgress>? progress,
        CancellationToken          ct)
    {
        try
        {
            IUpdater u = BuildUpdater(feed, kind);
            var r = await u.ApplyAsync(progress, ct);
            feed.LastChecked = DateTimeOffset.UtcNow;
            _store.Save(_config);
            return r.Summary;
        }
        catch (Exception ex)
        {
            return $"Update failed: {ex.Message}";
        }
    }

    private IUpdater BuildUpdater(FeedEntry feed, Kind kind)
    {
        if (kind == Kind.Maps)
        {
            // One MapsUpdater per row: the feed's root folder plus any
            // festival / quest subfolder the row opted into (root first, so
            // a zone copied to the root for an event wins over the subfolder
            // copy). CheckAsync uses the source's blob-sha skip optimization,
            // so re-checking is cheap even with many feeds.
            return new MapsUpdater(_zoneRepo, _mapsDir, MapsFeedSources.Create(feed));
        }
        else if (kind == Kind.Scripts)
        {
            // Same single-source-per-row shape as Maps; the tree source sees
            // the whole repo (subfolders included) in one API call.
            return new ScriptsUpdater(
                _scriptsDir,
                new[] { MakeScriptsSource(feed) },
                feed.IgnoredFiles);
        }
        else
        {
            return new PluginUpdater(
                feed:       feed,
                source:     MakeReleaseSource(feed),
                pluginsDir: _pluginsDir,
                manager:    _pluginManager,
                channel:    _config.Core.Channel,
                pin:        ct => Genie.Core.Plugins.PluginRegistryClient.Shared.FindAsync(feed.Owner, feed.Repo, ct),
                persist:    () => _store.Save(_config));
        }
    }

    /// <summary>
    /// Scripts sources are github-tree (recursive) by default; a hand-edited
    /// github-contents entry still works for flat single-folder repos.
    /// </summary>
    internal static IFileListSource MakeScriptsSource(FeedEntry feed) =>
        feed.Kind.ToLowerInvariant() switch
        {
            "github-tree"     => new GithubTreeSource(feed.Owner, feed.Repo, feed.Path, feed.Extension),
            "github-contents" => new GithubContentsSource(feed.Owner, feed.Repo, feed.Path,
                                     string.IsNullOrEmpty(feed.Extension) ? null : feed.Extension),
            _ => throw new NotSupportedException($"Scripts source kind '{feed.Kind}' is not supported yet."),
        };

    private static IReleaseSource MakeReleaseSource(FeedEntry feed) =>
        feed.Kind.Equals("github-releases", StringComparison.OrdinalIgnoreCase)
            ? new GithubReleasesSource(feed.Owner, feed.Repo)
            : throw new NotSupportedException($"Plugin source kind '{feed.Kind}' is not supported yet.");

    // ── Toggle / Remove ────────────────────────────────────────────────────

    private void ToggleFeed(FeedEntry feed, bool on)
    {
        feed.Enabled = on;
        _store.Save(_config);
        Status = $"'{feed.Name}' {(on ? "enabled" : "disabled")}.";
    }

    private void RemoveFeed(FeedEntry feed, Kind kind)
    {
        var list = kind switch
        {
            Kind.Maps    => _config.Maps,
            Kind.Scripts => _config.Scripts,
            _            => _config.Plugins,
        };
        list.Remove(feed);
        _store.Save(_config);
        RefreshRows();
        Status = $"Removed '{feed.Name}'.";
    }

    // ── Add Source flow ────────────────────────────────────────────────────

    private async Task AddMapsAsync()
    {
        var entry = await ShowAddSourceDialog.Handle(AddSourceKind.Maps);
        if (entry is null) return;
        // Re-tag the parsed entry as a maps-kind contents source. The
        // PluginSourceParser produces a github-releases plugin entry by
        // default — flip to github-contents + .xml filter for maps.
        entry.Kind         = "github-contents";
        entry.Extension    = ".xml";
        entry.AssetPattern = "";
        DedupeAdd(_config.Maps, entry);
        _store.Save(_config);
        RefreshRows();
        Status = $"Added Maps source '{entry.Name}' ({entry.Owner}/{entry.Repo}).";
    }

    private async Task AddPluginsAsync()
    {
        var entry = await ShowAddSourceDialog.Handle(AddSourceKind.Plugins);
        if (entry is null) return;
        // Listed in the curated registry, or the user's own choice? Decided
        // here, once, and held to at every load (public #582).
        var (fromRegistry, fault) = await Genie.Core.Plugins.PluginRegistryClient.Shared.ClassifyAsync(entry);
        DedupeAdd(_config.Plugins, entry);
        _store.Save(_config);
        RefreshRows();
        Status = fromRegistry
            ? $"Added '{entry.Name}' ({entry.Owner}/{entry.Repo}) from the plugin registry: Update installs the reviewed release, and it is checked each time it loads."
            : $"Added plugin source '{entry.Name}' ({entry.Owner}/{entry.Repo}), not in the plugin registry"
              + (fault is null ? "" : " (the registry could not be read)")
              + ": it runs on your say-so, unchecked. Use Update to install.";
    }

    private async Task AddScriptsAsync()
    {
        var entry = await ShowAddSourceDialog.Handle(AddSourceKind.Scripts);
        if (entry is null) return;
        // Re-tag the parsed entry as a scripts-kind tree source. The
        // PluginSourceParser produces a github-releases plugin entry by
        // default — flip to github-tree + the script extensions.
        entry.Kind         = "github-tree";
        entry.Extension    = ".cmd,.js,.inc";
        entry.AssetPattern = "";
        DedupeAdd(_config.Scripts, entry);
        _store.Save(_config);
        RefreshRows();
        Status = $"Added scripts source '{entry.Name}' ({entry.Owner}/{entry.Repo}). Use Update to pull.";
    }

    private static void DedupeAdd(List<FeedEntry> list, FeedEntry entry)
    {
        var existing = list.FirstOrDefault(e =>
            e.Id.Equals(entry.Id, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) list.Remove(existing);
        list.Add(entry);
    }

    // ── Check All ──────────────────────────────────────────────────────────

    private async Task CheckAllAsync()
    {
        IsBusy = true;
        try
        {
            var rows = MapsFeeds.Concat(PluginsFeeds).Concat(ScriptsFeeds).Where(r => r.Enabled).ToList();
            int   done   = 0;
            foreach (var row in rows)
            {
                done++;
                Status = $"Checking {done}/{rows.Count}: {row.Name}…";
                await Dispatcher.UIThread.InvokeAsync(() => row.CheckCommand.Execute().Subscribe());
            }
            Status = $"Checked {rows.Count} enabled source(s).";
        }
        finally { IsBusy = false; }
    }
}
