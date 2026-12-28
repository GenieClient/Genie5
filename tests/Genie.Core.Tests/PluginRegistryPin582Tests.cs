extern alias updated;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Genie.Core.Plugins;
using Genie.Core.Update;
using Genie.Core.Update.Sources;
using Genie.Core.Update.Updaters;
using Genie.TestPlugin;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// A plugin installed from the curated registry is held to the registry's
/// SHA-256 every time it loads; a DLL no source names loads as it always has
/// (public #582).
/// </summary>
public sealed class PluginRegistryPin582Tests : IAsyncLifetime
{
    private const string Dll = "Palette.dll";

    private readonly string _dir = Directory.CreateTempSubdirectory().FullName;
    private readonly GenieCore _core;
    private readonly List<string> _log = new();
    private readonly List<FeedEntry> _feeds = new();
    private readonly string _target;

    private static readonly byte[] Reviewed = File.ReadAllBytes(typeof(PalettePlugin).Assembly.Location);
    private static readonly byte[] Other =
        File.ReadAllBytes(typeof(updated::Genie.TestPlugin.PalettePlugin).Assembly.Location);

    public PluginRegistryPin582Tests()
    {
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        _core.EchoLine += _log.Add;
        _core.Plugins.Trust = new PluginTrustGate(() => _feeds).Evaluate;
        _target = Path.Combine(_dir, Dll);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _core.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private FeedEntry RegistryFeed(string? pinnedSha = null) => new()
    {
        Id = "author/palette", Name = "Palette", Kind = "github-releases",
        Owner = "author", Repo = "Palette", AssetPattern = Dll,
        Source = FeedEntry.SourceRegistry,
        PinnedVersion = pinnedSha is null ? "" : "v1.0.0",
        PinnedSha256 = pinnedSha ?? "",
        InstalledFile = pinnedSha is null ? "" : Dll,
    };

    private static FeedEntry CommunityFeed() => new()
    {
        Id = "author/palette", Name = "Palette", Kind = "github-releases",
        Owner = "author", Repo = "Palette", AssetPattern = Dll,
        Source = FeedEntry.SourceCommunity,
    };

    private bool Loaded => _core.Plugins.Plugins.Any(p => p.Id.StartsWith("test.palette", StringComparison.Ordinal));

    // ── at load ────────────────────────────────────────────────────────────

    [Fact]
    public void A_registry_plugin_whose_bytes_match_the_pin_loads_and_is_verified()
    {
        File.WriteAllBytes(_target, Reviewed);
        _feeds.Add(RegistryFeed(Sha(Reviewed)));

        Assert.True(_core.Plugins.LoadFile(_target));

        Assert.All(_core.Plugins.PluginsFromFile(_target), p => Assert.True(_core.Plugins.IsVerified(p.Id)));
        Assert.Contains(_log, line => line.Contains("verified against the plugin registry"));
    }

    [Fact]
    public void A_registry_plugin_whose_bytes_do_not_match_the_pin_is_refused_with_a_log_line()
    {
        File.WriteAllBytes(_target, Other);                 // swapped after install
        _feeds.Add(RegistryFeed(Sha(Reviewed)));

        Assert.False(_core.Plugins.LoadFile(_target));

        Assert.False(Loaded);
        var line = Assert.Single(_log, l => l.StartsWith("[plugin] refused 'Palette.dll'", StringComparison.Ordinal));
        Assert.Contains("not the file the plugin registry pinned", line);
        Assert.Contains(Sha(Reviewed)[..12], line);
    }

    [Fact]
    public void A_registry_plugin_with_no_hash_on_record_is_refused()
    {
        File.WriteAllBytes(_target, Reviewed);
        _feeds.Add(RegistryFeed(pinnedSha: null));          // claims the registry, records nothing

        Assert.False(_core.Plugins.LoadFile(_target));

        Assert.False(Loaded);
        Assert.Contains(_log, l => l.StartsWith("[plugin] refused", StringComparison.Ordinal)
                                   && l.Contains("no hash on record"));
    }

    [Fact]
    public void A_refused_plugin_is_skipped_by_the_folder_scan_and_the_others_still_load()
    {
        File.WriteAllBytes(_target, Other);
        _feeds.Add(RegistryFeed(Sha(Reviewed)));
        var own = Path.Combine(_dir, "Mine.dll");
        File.WriteAllBytes(own, Reviewed);

        _core.Plugins.DiscoverAndLoad(_dir);

        Assert.True(_core.Plugins.IsFileLoaded(own));
        Assert.False(_core.Plugins.IsFileLoaded(_target));
        Assert.Contains(_log, l => l.StartsWith("[plugin] refused 'Palette.dll'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_dll_no_source_names_loads_as_before_and_is_not_called_verified()
    {
        var own = Path.Combine(_dir, "MyDevBuild.dll");
        File.WriteAllBytes(own, Reviewed);
        _feeds.Add(RegistryFeed(Sha(Other)));               // a registry source for a different file

        Assert.True(_core.Plugins.LoadFile(own));

        Assert.All(_core.Plugins.PluginsFromFile(own), p => Assert.False(_core.Plugins.IsVerified(p.Id)));
        Assert.DoesNotContain(_log, l => l.Contains("refused") || l.Contains("verified"));
    }

    [Fact]
    public void A_community_plugin_loads_whatever_its_bytes_and_is_not_called_verified()
    {
        File.WriteAllBytes(_target, Other);
        _feeds.Add(CommunityFeed());

        Assert.True(_core.Plugins.LoadFile(_target));

        Assert.All(_core.Plugins.PluginsFromFile(_target), p => Assert.False(_core.Plugins.IsVerified(p.Id)));
    }

    [Fact]
    public void A_source_written_before_this_check_existed_counts_as_community()
    {
        File.WriteAllBytes(_target, Reviewed);
        // What update-feeds.json held before 5.3: none of the new fields.
        var old = JsonSerializer.Deserialize<FeedEntry>(
            """{"Id":"author/palette","Name":"Palette","Kind":"github-releases","Owner":"author","Repo":"Palette","AssetPattern":"Palette.dll","Enabled":true}""")!;
        _feeds.Add(old);

        Assert.False(old.IsFromRegistry);
        Assert.True(_core.Plugins.LoadFile(_target));
    }

    [Fact]
    public void With_no_gate_wired_everything_loads_as_before()
    {
        _core.Plugins.Trust = null;
        File.WriteAllBytes(_target, Other);
        _feeds.Add(RegistryFeed(Sha(Reviewed)));

        Assert.True(_core.Plugins.LoadFile(_target));
    }

    [Fact]
    public void Sources_that_cannot_be_read_refuse_rather_than_load_unchecked()
    {
        File.WriteAllBytes(_target, Reviewed);
        _core.Plugins.Trust = new PluginTrustGate(() => throw new IOException("disk went away")).Evaluate;

        Assert.False(_core.Plugins.LoadFile(_target));
        Assert.Contains(_log, l => l.StartsWith("[plugin] refused", StringComparison.Ordinal)
                                   && l.Contains("could not be read"));
    }

    // ── at install ─────────────────────────────────────────────────────────

    private sealed class Releases(byte[] bytes) : IReleaseSource
    {
        public readonly List<string> Asked = new();
        public string Description => "author/Palette";

        public Task<ReleaseInfo?> GetLatestReleaseAsync(string channel = "stable", CancellationToken ct = default)
        {
            Asked.Add("latest");
            return Task.FromResult<ReleaseInfo?>(Release("v9.9.9"));
        }

        public Task<ReleaseInfo?> GetReleaseByTagAsync(string tag, CancellationToken ct = default)
        {
            Asked.Add(tag);
            return Task.FromResult(tag == "v1.0.0" ? Release(tag) : null);
        }

        public Task<byte[]> DownloadAssetAsync(ReleaseAsset asset, CancellationToken ct = default)
            => Task.FromResult(bytes);

        private static ReleaseInfo Release(string tag)
            => new(tag, null, null, DateTimeOffset.UnixEpoch, false, [new ReleaseAsset(Dll, "", 0, null)]);
    }

    private PluginUpdater Updater(FeedEntry feed, Releases releases, PluginRegistryEntry? pinned, Action? persist = null)
        => new(feed, releases, _dir, _core.Plugins, "stable",
               pin: _ => Task.FromResult(pinned), persist: persist);

    private static PluginRegistryEntry Pin(byte[] bytes, string version = "v1.0.0")
        => new("author", "Palette", "Palette", Dll, version, Sha(bytes));

    [Fact]
    public async Task Install_takes_the_pinned_release_records_the_hash_and_loads_verified()
    {
        var feed = RegistryFeed();
        _feeds.Add(feed);
        var releases = new Releases(Reviewed);
        var saves = 0;

        var result = await Updater(feed, releases, Pin(Reviewed), () => saves++).ApplyAsync();

        Assert.True(result.Succeeded, result.Summary);
        Assert.Contains("Matches the plugin registry", result.Summary);
        Assert.Equal(new[] { "v1.0.0" }, releases.Asked);                 // not the newest release
        Assert.Equal(Sha(Reviewed), feed.PinnedSha256);
        Assert.Equal("v1.0.0", feed.PinnedVersion);
        Assert.Equal(Dll, feed.InstalledFile);
        Assert.True(saves > 0, "the pin was not saved before the load");
        Assert.All(_core.Plugins.PluginsFromFile(_target), p => Assert.True(_core.Plugins.IsVerified(p.Id)));
        Assert.True(Loaded);
    }

    [Fact]
    public async Task Install_refuses_a_download_that_is_not_the_pinned_file_and_writes_nothing()
    {
        var feed = RegistryFeed();
        _feeds.Add(feed);

        var result = await Updater(feed, new Releases(Other), Pin(Reviewed)).ApplyAsync();

        Assert.False(result.Succeeded);
        Assert.Contains("not the file the plugin registry pinned", result.Summary);
        Assert.False(File.Exists(_target));
        Assert.Equal("", feed.PinnedSha256);
        Assert.False(Loaded);
    }

    [Fact]
    public async Task Install_refuses_a_plugin_the_registry_no_longer_lists()
    {
        var feed = RegistryFeed();
        _feeds.Add(feed);

        var result = await Updater(feed, new Releases(Reviewed), pinned: null).ApplyAsync();

        Assert.False(result.Succeeded);
        Assert.Contains("no longer in the plugin registry", result.Summary);
        Assert.False(File.Exists(_target));
    }

    [Fact]
    public async Task Install_fails_when_the_pinned_release_is_gone()
    {
        var feed = RegistryFeed();
        _feeds.Add(feed);

        var result = await Updater(feed, new Releases(Reviewed), Pin(Reviewed, "v2.0.0")).ApplyAsync();

        Assert.False(result.Succeeded);
        Assert.Contains("has no release v2.0.0", result.Summary);
        Assert.False(File.Exists(_target));
    }

    [Fact]
    public async Task A_registry_plugin_is_up_to_date_on_the_pinned_release_whatever_is_newest_upstream()
    {
        var feed = RegistryFeed();
        _feeds.Add(feed);
        var releases = new Releases(Reviewed);
        var updater = Updater(feed, releases, Pin(Reviewed));

        Assert.True((await updater.CheckAsync()).UpdateAvailable);          // not installed yet
        Assert.True((await updater.ApplyAsync()).Succeeded);
        var check = await updater.CheckAsync();

        Assert.False(check.UpdateAvailable);
        Assert.Equal("v1.0.0", check.LatestVersion);
        Assert.DoesNotContain("latest", releases.Asked);
    }

    [Fact]
    public async Task A_moved_pin_is_offered_and_installing_it_replaces_the_record()
    {
        var feed = RegistryFeed();
        _feeds.Add(feed);
        Assert.True((await Updater(feed, new Releases(Reviewed), Pin(Reviewed)).ApplyAsync()).Succeeded);

        var moved = Updater(feed, new Releases(Other), Pin(Other));
        Assert.True((await moved.CheckAsync()).UpdateAvailable);
        var result = await moved.ApplyAsync();

        Assert.True(result.Succeeded, result.Summary);
        Assert.Equal(Sha(Other), feed.PinnedSha256);
        Assert.All(_core.Plugins.PluginsFromFile(_target), p => Assert.True(_core.Plugins.IsVerified(p.Id)));
    }

    [Fact]
    public async Task A_community_install_takes_the_newest_release_and_promises_nothing()
    {
        var feed = CommunityFeed();
        _feeds.Add(feed);
        var releases = new Releases(Other);

        var result = await Updater(feed, releases, pinned: null).ApplyAsync();

        Assert.True(result.Succeeded, result.Summary);
        Assert.Equal(new[] { "latest" }, releases.Asked);
        Assert.Equal("", feed.PinnedSha256);
        Assert.Equal(Dll, feed.InstalledFile);
        Assert.DoesNotContain("registry", result.Summary);
        Assert.All(_core.Plugins.PluginsFromFile(_target), p => Assert.False(_core.Plugins.IsVerified(p.Id)));
    }

    // ── the registry file ──────────────────────────────────────────────────

    private const string Sha1 = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [Fact]
    public void The_registry_file_gives_a_pinned_release_for_each_plugin()
    {
        var registry = PluginRegistry.Parse($$"""
            { "version": 1, "plugins": [
              { "owner": "Author", "repo": "Palette", "name": "Palette HUD", "assetPattern": "Palette.dll",
                "release": { "version": "v1.0.0", "sha256": "{{Sha1.ToUpperInvariant()}}" } } ] }
            """);

        var entry = registry.Find("author", "palette");

        Assert.NotNull(entry);
        Assert.Equal("v1.0.0", entry!.Version);
        Assert.Equal(Sha1, entry.Sha256);
        Assert.Equal("Palette HUD", entry.Name);
        Assert.Null(registry.Find("author", "other"));
    }

    [Fact]
    public void A_listing_without_a_usable_hash_is_not_a_pin()
    {
        var registry = PluginRegistry.Parse("""
            { "version": 1, "plugins": [
              { "owner": "a", "repo": "NoRelease" },
              { "owner": "a", "repo": "ShortHash", "release": { "version": "v1", "sha256": "abc123" } },
              { "owner": "a", "repo": "NoTag", "release": { "sha256": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef" } } ] }
            """);

        Assert.Empty(registry.Entries);
    }

    [Fact]
    public async Task A_new_source_is_marked_registry_or_community_by_the_listing()
    {
        var client = new PluginRegistryClient(_ => Task.FromResult<string?>($$"""
            { "version": 1, "plugins": [
              { "owner": "author", "repo": "Palette", "name": "Palette HUD", "assetPattern": "PaletteHud.dll",
                "release": { "version": "v1.0.0", "sha256": "{{Sha1}}" } } ] }
            """));
        Assert.True(PluginSourceParser.TryParse("author/Palette", out var listed, out _));
        Assert.True(PluginSourceParser.TryParse("someone/Else", out var unlisted, out _));

        Assert.Equal((true, null), await client.ClassifyAsync(listed));
        Assert.Equal((false, null), await client.ClassifyAsync(unlisted));

        Assert.True(listed.IsFromRegistry);
        Assert.Equal("PaletteHud.dll", listed.AssetPattern);
        Assert.Equal(FeedEntry.SourceCommunity, unlisted.Source);
    }

    [Fact]
    public async Task No_registry_at_all_makes_every_source_a_community_one()
    {
        var client = new PluginRegistryClient(_ => Task.FromResult<string?>(null));
        Assert.True(PluginSourceParser.TryParse("author/Palette", out var entry, out _));

        Assert.Equal((false, null), await client.ClassifyAsync(entry));
        Assert.Equal(FeedEntry.SourceCommunity, entry.Source);
    }

    [Fact]
    public async Task A_registry_that_cannot_be_read_is_reported_and_the_source_is_not_called_registry()
    {
        var client = new PluginRegistryClient(_ => throw new System.Net.Http.HttpRequestException("offline"));
        Assert.True(PluginSourceParser.TryParse("author/Palette", out var entry, out _));

        var (fromRegistry, fault) = await client.ClassifyAsync(entry);

        Assert.False(fromRegistry);
        Assert.Equal("offline", fault);
        Assert.False(entry.IsFromRegistry);
    }
}
