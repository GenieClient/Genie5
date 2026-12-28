using System.Diagnostics;
using System.Security.Cryptography;
using Genie.Core.Plugins;
using Genie.Core.Update.Sources;

namespace Genie.Core.Update.Updaters;

/// <summary>
/// Per-plugin updater. One <see cref="PluginUpdater"/> instance maps to one
/// <see cref="FeedEntry"/> in the plugins section of the feed config. Backed
/// by an <see cref="IReleaseSource"/> (today: <see cref="GithubReleasesSource"/>;
/// later: <c>HttpManifestSource</c> for non-GitHub-hosted plugins).
///
/// <para><b>Update flow.</b> Check is cheap — just hits the source's latest-release
/// endpoint. Apply downloads the asset matching the feed's <see cref="FeedEntry.AssetPattern"/>,
/// SHA256-fingerprints it for the audit log, and (if the plugin is currently
/// loaded) unloads via <see cref="PluginManager.Unload"/> before putting the
/// new DLL in place. Apply reloads a previously loaded DLL once after the
/// write, even if it supplied multiple plugin registrations. When the new DLL
/// does not load, the previous one is put back and reloaded, and Apply fails.</para>
///
/// <para><b>Trust model.</b> HTTPS-only and GitHub-hosts-only: the
/// source's <c>GithubHttp</c> refuses the asset URL, or any redirect hop, that
/// is anything else (dev #46). Two kinds of source (public #582):</para>
/// <list type="bullet">
/// <item>A <b>registry</b> source (<see cref="FeedEntry.IsFromRegistry"/>)
/// installs the release the curated registry pins, not the newest one, and
/// only when the downloaded bytes hash to the registry's SHA-256. The pin is
/// recorded on the feed entry, and <see cref="PluginTrustGate"/> holds the DLL
/// to it at every load.</item>
/// <item>Any other source installs the newest release on the channel, with no
/// promise about its bytes; the SHA-256 is shown for the record only.</item>
/// </list>
/// </summary>
public sealed class PluginUpdater : IUpdater
{
    private readonly FeedEntry        _feed;
    private readonly IReleaseSource   _source;
    private readonly string           _pluginsDir;
    private readonly PluginManager?   _manager;
    private readonly string           _channel;
    private readonly Func<CancellationToken, Task<PluginRegistryEntry?>>? _pin;
    private readonly Action?          _persist;

    public string Name           => _feed.Name;
    public string CurrentVersion => DescribeInstalled();

    /// <summary>
    /// Construct an updater for a single plugin feed.
    /// </summary>
    /// <param name="feed">
    ///   The plugins-list entry this updater represents. Drives
    ///   <see cref="Name"/> and supplies the asset filename to match.</param>
    /// <param name="source">
    ///   The release source the entry's owner/repo resolves to. Passed
    ///   separately so test code can inject a fake without going through
    ///   <see cref="GithubReleasesSource"/>.</param>
    /// <param name="pluginsDir">
    ///   Absolute path to the Plugins folder where DLLs live.</param>
    /// <param name="manager">
    ///   Optional running <see cref="PluginManager"/>. When provided, Apply
    ///   will unload-then-reload the plugin in-place so the user doesn't have
    ///   to restart. When null, Apply just drops the file — the user can
    ///   load it via the Plugins menu or restart.</param>
    /// <param name="channel">Release channel (<c>"stable"</c> or <c>"beta"</c>).</param>
    /// <param name="pin">
    ///   For a registry source: looks up what the curated registry pins for
    ///   this plugin now (null = no longer listed). Without it a registry
    ///   source cannot be checked or installed.</param>
    /// <param name="persist">
    ///   Saves the feed configuration. Called as soon as an install changes
    ///   what the entry records, BEFORE the new DLL is loaded, because the
    ///   load-time check reads the saved record.</param>
    public PluginUpdater(
        FeedEntry      feed,
        IReleaseSource source,
        string         pluginsDir,
        PluginManager? manager = null,
        string         channel = "stable",
        Func<CancellationToken, Task<PluginRegistryEntry?>>? pin = null,
        Action?        persist = null)
    {
        _pin        = pin;
        _persist    = persist;
        _feed       = feed;
        _source     = source;
        _pluginsDir = pluginsDir;
        _manager    = manager;
        _channel    = string.IsNullOrWhiteSpace(channel) ? "stable" : channel;
    }

    public async Task<UpdateCheckResult> CheckAsync(CancellationToken ct = default)
    {
        if (_feed.IsFromRegistry) return await CheckRegistryAsync(ct);

        ReleaseInfo? latest;
        try
        {
            latest = await _source.GetLatestReleaseAsync(_channel, ct);
        }
        catch (Exception ex)
        {
            return UpdateCheckFailure.ToResult(ex);
        }

        if (latest is null)
        {
            return new UpdateCheckResult(
                UpdateAvailable: false,
                LatestVersion:   "(no releases)",
                Notes:           null);
        }

        var installed = ResolveInstalledVersion();
        var newer     = installed is null || VersionComparer.IsNewer(latest.Version, installed);

        return new UpdateCheckResult(
            UpdateAvailable: newer,
            LatestVersion:   latest.Version,
            Notes:           latest.Notes);
    }

    /// <summary>
    /// A registry source is up to date when the installed DLL is the one the
    /// registry pins now, whatever the author has released since: a newer
    /// release that nobody has reviewed is not offered.
    /// </summary>
    private async Task<UpdateCheckResult> CheckRegistryAsync(CancellationToken ct)
    {
        PluginRegistryEntry? pinned;
        try { pinned = await ResolvePinAsync(ct); }
        catch (Exception ex) { return UpdateCheckFailure.ToResult(ex); }

        if (pinned is null)
            return new UpdateCheckResult(false, "(no longer in the plugin registry)", null);

        var assetName = ResolveAssetName(_feed.AssetPattern);
        var installed = InstalledPath(assetName) is { } path && File.Exists(path);
        var current   = installed
            && string.Equals(_feed.PinnedSha256, pinned.Sha256, StringComparison.OrdinalIgnoreCase);
        return new UpdateCheckResult(
            UpdateAvailable: !current,
            LatestVersion:   pinned.Version,
            Notes:           null);
    }

    private Task<PluginRegistryEntry?> ResolvePinAsync(CancellationToken ct)
        => _pin is null
            ? throw new InvalidOperationException("The plugin registry is not available to this updater.")
            : _pin(ct);

    public async Task<UpdateApplyResult> ApplyAsync(
        IProgress<UpdateProgress>? progress = null,
        CancellationToken          ct       = default)
    {
        var errors = new List<string>();

        // A registry source installs the release the registry pins, and only
        // that one (public #582).
        PluginRegistryEntry? pinned = null;
        if (_feed.IsFromRegistry)
        {
            try { pinned = await ResolvePinAsync(ct); }
            catch (Exception ex)
            {
                var message = $"Couldn't read the plugin registry: {ex.Message} Nothing was installed.";
                return new UpdateApplyResult(false, message, new[] { message });
            }
            if (pinned is null)
            {
                var message = $"'{_feed.Name}' is no longer in the plugin registry. Nothing was installed. " +
                              "To keep using it as a plugin you vouch for yourself, remove this source and add it again.";
                return new UpdateApplyResult(false, message, new[] { message });
            }
        }

        ReleaseInfo? latest;
        try
        {
            // Each plugin step is a discrete, unmeasured operation (the asset
            // download doesn't stream a percent), so every beat is reported
            // indeterminate — a marquee bar rather than a 0%-then-100% jump.
            progress?.Report(new UpdateProgress(0, 1, _feed.Name, "checking", Indeterminate: true));
            latest = pinned is null
                ? await _source.GetLatestReleaseAsync(_channel, ct)
                : await _source.GetReleaseByTagAsync(pinned.Version, ct);
        }
        catch (Exception ex)
        {
            return new UpdateApplyResult(false, $"Couldn't reach {_source.Description}: {ex.Message}", new[] { ex.Message });
        }

        if (latest is null)
            return new UpdateApplyResult(false,
                pinned is null
                    ? $"{_source.Description} has no releases on the {_channel} channel."
                    : $"{_source.Description} has no release {pinned.Version}, the one the plugin registry pins. Nothing was installed.",
                Array.Empty<string>());

        var assetName = ResolveAssetName(_feed.AssetPattern);
        var asset     = latest.Assets.FirstOrDefault(a =>
            string.Equals(a.Name, assetName, StringComparison.OrdinalIgnoreCase));
        if (asset is null)
            return new UpdateApplyResult(false,
                $"Release {latest.Version} on {_source.Description} has no asset matching '{assetName}'.",
                Array.Empty<string>());

        byte[] bytes;
        try
        {
            progress?.Report(new UpdateProgress(0, 1, asset.Name, "downloading", Indeterminate: true));
            bytes = await _source.DownloadAssetAsync(asset, ct);
        }
        catch (Exception ex)
        {
            return new UpdateApplyResult(false, $"Download failed: {ex.Message}", new[] { ex.Message });
        }

        var sha256   = ComputeSha256(bytes);

        // Before anything is written: these are not the bytes that were
        // reviewed. No way to go on from here, by design.
        if (pinned is not null && !string.Equals(sha256, pinned.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            var refusal = $"Refused '{asset.Name}' {latest.Version}: it is not the file the plugin registry pinned " +
                          $"(expected SHA-256 {pinned.Sha256[..12]}…, downloaded {sha256[..12]}…). Nothing was installed.";
            return new UpdateApplyResult(false, refusal, new[] { refusal });
        }

        // The asset name comes from the remote release. This routine writes the file
        // and then LOADS it, so a name that escapes the Plugins folder is arbitrary
        // code at an attacker-chosen path, not just a stray write.
        if (!FeedPath.TryResolveUnder(_pluginsDir, asset.Name, allowSubdirectories: false, out var releasePath))
        {
            var refusal = $"Refused '{asset.Name}': a plugin asset must be a plain filename in the Plugins folder.";
            return new UpdateApplyResult(false, refusal, new[] { refusal });
        }

        var localPath = InstalledPath(assetName, releasePath);
        if (localPath is null)
        {
            var refusal = $"Cannot select a unique file in the Plugins folder for '{asset.Name}'.";
            return new UpdateApplyResult(false, refusal, new[] { refusal });
        }

        // Named for the sweep, so a staged file a kill left behind goes at the next start.
        var staged = Path.Combine(_pluginsDir, Path.GetRandomFileName() + PluginLoadContext.ImageSuffix);
        var backup = Path.Combine(_pluginsDir, Path.GetRandomFileName() + PluginLoadContext.ImageSuffix);
        var loaded = _manager?.PluginsFromFile(localPath).ToDictionary(p => p.Id, p => p.Enabled,
            StringComparer.OrdinalIgnoreCase) ?? new();
        var wasLoaded = false;
        bool Reload()
        {
            if (!_manager!.LoadFile(localPath)) return false;   // only called once something was unloaded
            foreach (var plugin in _manager.PluginsFromFile(localPath))
                if (loaded.TryGetValue(plugin.Id, out var enabled)) plugin.Enabled = enabled;
            return true;
        }

        try
        {
            Directory.CreateDirectory(_pluginsDir);
            if (File.Exists(localPath) && File.GetAttributes(localPath).HasFlag(FileAttributes.ReadOnly))
                throw new IOException("The installed file is read-only.");

            progress?.Report(new UpdateProgress(0, 1, asset.Name, "writing", Indeterminate: true));
            File.WriteAllBytes(staged, bytes);
            if (!OperatingSystem.IsWindows() && File.Exists(localPath))
                File.SetUnixFileMode(staged, File.GetUnixFileMode(localPath));

            if (loaded.Count > 0)
            {
                progress?.Report(new UpdateProgress(0, 1, _feed.Name, "unloading", Indeterminate: true));
                foreach (var id in loaded.Keys)
                    wasLoaded |= _manager!.Unload(id);
            }
            // Windows will not overwrite a DLL that is still mapped, here or in another
            // Genie, but lets it be renamed: File.Replace moves it to the backup name.
            if (File.Exists(localPath)) File.Replace(staged, localPath, backup, ignoreMetadataErrors: true);
            else File.Move(staged, localPath);
        }
        catch (Exception ex)
        {
            var message = $"Write to '{localPath}' failed: {ex.Message}";
            // A replace that stopped halfway leaves the old DLL under the backup name only.
            if (!File.Exists(localPath) && File.Exists(backup) && !PutBack(backup, localPath))
                message += " " + KeptPreviousNote(backup, localPath);
            if (wasLoaded && !Reload()) message += " Could not reload the original plugin.";
            return new UpdateApplyResult(false, message, new[] { message });
        }
        finally { TryDelete(staged); }

        // The new file is in place. Record what it is before it is loaded: the
        // load-time check reads the saved record, and would refuse a registry
        // DLL that still had the last version's hash against it.
        var before = (_feed.InstalledFile, _feed.PinnedVersion, _feed.PinnedSha256);
        Record(Path.GetFileName(localPath), pinned?.Version ?? "", pinned?.Sha256 ?? "");

        if (wasLoaded)
        {
            progress?.Report(new UpdateProgress(1, 1, _feed.Name, "reloading", Indeterminate: true));
            if (!Reload())
            {
                var failure = $"{asset.Name} {latest.Version} did not load";
                // Two renames: right after the unload Windows still has the old DLL
                // mapped, and a mapped file can be renamed.
                var rejected = Path.Combine(_pluginsDir, Path.GetRandomFileName() + PluginLoadContext.ImageSuffix);
                if (!File.Exists(backup)) failure += ".";
                else if (TryMove(localPath, rejected) && PutBack(backup, localPath))
                {
                    TryDelete(rejected);
                    Record(before.InstalledFile, before.PinnedVersion, before.PinnedSha256);
                    failure += Reload()
                        ? "; the previous version was put back and reloaded."
                        : "; the previous version was put back but did not load either.";
                }
                else failure += "; the previous version could not be put back. " + KeptPreviousNote(backup, localPath);
                return new UpdateApplyResult(false, failure, new[] { failure });
            }
        }
        // Windows refuses while the old image is mapped; the next start sweeps it.
        TryDelete(backup);

        // A first install (or a file nothing was loaded from) goes live now, as
        // startup would load it — the dialog promises "no restart needed".
        // Before public #650 only a replace reloaded, so a fresh install sat
        // inactive until #plugin load or a restart.
        var freshLoad = false;
        if (!wasLoaded && _manager is not null && !_manager.IsFileLoaded(localPath))
        {
            progress?.Report(new UpdateProgress(1, 1, _feed.Name, "loading", Indeterminate: true));
            freshLoad = _manager.LoadFile(localPath);
            if (!freshLoad)
            {
                var failure = $"Installed {asset.Name} {latest.Version}, but it did not load. SHA256 {sha256[..16]}…";
                return new UpdateApplyResult(false, failure, new[] { failure });
            }
        }

        var summary = wasLoaded
            ? $"Updated {asset.Name} to {latest.Version} (reloaded). SHA256 {sha256[..16]}…"
            : freshLoad
                ? $"Installed {asset.Name} {latest.Version} (loaded). SHA256 {sha256[..16]}…"
                : $"Installed {asset.Name} {latest.Version}. SHA256 {sha256[..16]}…";
        if (pinned is not null) summary += " Matches the plugin registry.";

        return new UpdateApplyResult(
            Succeeded: errors.Count == 0,
            Summary:   summary,
            Errors:    errors);
    }

    // ── helpers ───────────────────────────────────────────────────────────

    /// <summary>Write what is installed onto the feed entry and save it. A
    /// save that fails is not fatal here: for a registry plugin the load that
    /// follows then refuses the DLL, which is the safe way to be wrong.</summary>
    private void Record(string installedFile, string pinnedVersion, string pinnedSha256)
    {
        _feed.InstalledFile = installedFile;
        _feed.PinnedVersion = _feed.IsFromRegistry ? pinnedVersion : "";
        _feed.PinnedSha256  = _feed.IsFromRegistry ? pinnedSha256  : "";
        try { _persist?.Invoke(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static bool TryMove(string from, string to)
    {
        try { File.Move(from, to); return true; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static bool TryCopy(string from, string to, bool overwrite)
    {
        try { File.Copy(from, to, overwrite); return true; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Put the previous DLL back under the plugin's own name, which is free.
    /// A rename can be refused while another program holds the backup without
    /// sharing delete; a copy only needs to read it (public #559).
    /// </summary>
    private static bool PutBack(string backup, string localPath)
        => TryMove(backup, localPath) || TryCopy(backup, localPath, overwrite: false);

    /// <summary>
    /// The previous DLL could not be put back: keep a copy as
    /// <c>&lt;plugin&gt;.dll.previous</c>, a name neither the image sweep
    /// (<c>*.plugin-image</c>) nor the loader (<c>*.dll</c>) touches, and say
    /// where it is (public #559). The backup itself is named for the sweep, so
    /// the next plugin load (Reload Plugins, or another Genie window starting)
    /// deletes it once nothing holds it.
    /// </summary>
    private static string KeptPreviousNote(string backup, string localPath)
    {
        var kept = localPath + ".previous";
        var name = Path.GetFileName(localPath);
        return TryCopy(backup, kept, overwrite: true)
            ? $"A copy is kept as '{Path.GetFileName(kept)}' in the Plugins folder: rename it to '{name}' to restore it."
            : $"It is '{Path.GetFileName(backup)}' in the Plugins folder until plugins are next loaded (Reload Plugins, or another Genie window starting): copy it elsewhere before then to keep it.";
    }

    /// <summary>
    /// Resolve the asset filename to match in the release. Today the only
    /// supported placeholders are <c>{os}</c> and <c>{arch}</c>; managed-only
    /// plugins (the common case for now) pass a literal filename like
    /// <c>Plugin_EXPTrackerV5.dll</c> and skip placeholders entirely.
    /// </summary>
    public static string ResolveAssetName(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return "";
        var os = OperatingSystem.IsWindows() ? "win"
               : OperatingSystem.IsMacOS()   ? "osx"
               : OperatingSystem.IsLinux()   ? "linux"
               : "any";
        var arch = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture switch
        {
            System.Runtime.InteropServices.Architecture.X64   => "x64",
            System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
            System.Runtime.InteropServices.Architecture.X86   => "x86",
            _ => "any",
        };
        return pattern
            .Replace("{os}",   os,   StringComparison.OrdinalIgnoreCase)
            .Replace("{arch}", arch, StringComparison.OrdinalIgnoreCase);
    }

    // Apply saves the release asset's spelling, which can differ in case from
    // the feed's. Prefer an exact file; never guess between two spellings. With
    // none installed, Apply writes the release's spelling (newPath).
    private string? InstalledPath(string configuredName, string? newPath = null)
    {
        if (!FeedPath.TryResolveUnder(_pluginsDir, configuredName, allowSubdirectories: false, out var configured))
            return null;
        if (File.Exists(configured)) return configured;

        var destination = newPath ?? configured;
        if (!Directory.Exists(_pluginsDir)) return destination;

        try
        {
            var matches = Directory.EnumerateFiles(_pluginsDir)
                .Where(path => string.Equals(Path.GetFileName(path), configuredName, StringComparison.OrdinalIgnoreCase))
                .Take(2).ToArray();
            return matches.Length switch { 0 => destination, 1 => matches[0], _ => null };
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Best-effort installed-version lookup for the feed's DLL: the declared
    /// <see cref="Genie.Plugins.IGeniePlugin.Version"/> of a plugin loaded from
    /// it, else the DLL's FileVersionInfo. Null when the feed's name is not a
    /// plain file name, when no such DLL is in the Plugins folder, or when two
    /// spellings of it are there and neither matches the feed exactly.
    /// </summary>
    private string? ResolveInstalledVersion()
    {
        var assetName = ResolveAssetName(_feed.AssetPattern);
        var localPath = InstalledPath(assetName);
        if (localPath is null) return null;

        // Loaded plugin (most authoritative — Version is what the plugin
        // declares in its own Id metadata, not the assembly version).
        if (File.Exists(localPath))
        {
            var loaded = _manager?.PluginsFromFile(localPath).FirstOrDefault();
            if (loaded is not null) return loaded.Version;

            // The file is installed but unloaded.
            try
            {
                var fvi = FileVersionInfo.GetVersionInfo(localPath);
                return fvi.FileVersion ?? fvi.ProductVersion;
            }
            catch { /* fall through */ }
        }

        return null;
    }

    private string DescribeInstalled()
    {
        var v = ResolveInstalledVersion();
        return v ?? "(not installed)";
    }

    private static string ComputeSha256(byte[] bytes)
    {
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
