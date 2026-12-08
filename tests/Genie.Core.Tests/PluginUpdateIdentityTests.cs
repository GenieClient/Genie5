using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Genie.Core.Update;
using Genie.Core.Update.Sources;
using Genie.Core.Update.Updaters;
using Genie.TestPlugin;
using Xunit;

namespace Genie.Core.Tests;

public sealed class PluginUpdateIdentityTests : IAsyncDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory().FullName;
    private readonly GenieCore _core;
    private readonly PalettePlugin _unrelated = new("test.unrelated", "0.5.0");
    private readonly string _target;
    private readonly PluginUpdater _updater;

    public PluginUpdateIdentityTests()
    {
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        _core.Plugins.Register(_unrelated);
        var feed = new FeedEntry { AssetPattern = "Palette-{os}.dll" };
        var asset = PluginUpdater.ResolveAssetName(feed.AssetPattern);
        _target = Path.Combine(_dir, asset);
        File.Copy(typeof(PalettePlugin).Assembly.Location, _target);
        _updater = new PluginUpdater(feed, new Release(asset), _dir, _core.Plugins);
    }

    [Fact]
    public async Task AnUnloadedDllUsesItsFileVersionWithAnotherPluginRegistered()
    {
        Assert.Equal(FileVersionInfo.GetVersionInfo(_target).FileVersion, _updater.CurrentVersion);
        Assert.True((await _updater.CheckAsync()).UpdateAvailable);
        File.Delete(_target);
        Assert.Equal("(not installed)", _updater.CurrentVersion);
    }

    [Fact]
    public async Task LoadedTargetUsesItsDeclaredVersion()
    {
        Assert.True(_core.Plugins.LoadFile(_target));
        Assert.Equal("3.0.0", _updater.CurrentVersion);
        Assert.False((await _updater.CheckAsync()).UpdateAvailable);
    }

    [Fact]
    public void FeedCasingStillFindsTheInstalledDll()
    {
        var name = Path.GetFileName(_target);
        var updater = new PluginUpdater(new FeedEntry { AssetPattern = name.ToLowerInvariant() },
            new Release(name), _dir, _core.Plugins);
        Assert.True(_core.Plugins.LoadFile(_target));
        Assert.Equal("3.0.0", updater.CurrentVersion);
    }

    [Fact]
    public void APluginFromAnotherDllIsNotReadAsTheTarget()
    {
        var other = Path.Combine(_dir, "Other.dll");
        File.Copy(typeof(PalettePlugin).Assembly.Location, other);
        Assert.True(_core.Plugins.LoadFile(other));
        Assert.Equal(FileVersionInfo.GetVersionInfo(_target).FileVersion, _updater.CurrentVersion);
        File.Delete(_target);
        Assert.Equal("(not installed)", _updater.CurrentVersion);
    }

    [Fact]
    public void EachSpellingIsItsOwnFileWhereCaseMatters()
    {
        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()) return;   // paths match ignoring case there
        var name = Path.GetFileName(_target);
        var other = Path.Combine(_dir, name.ToLowerInvariant());
        File.Copy(typeof(PalettePlugin).Assembly.Location, other);
        Assert.True(_core.Plugins.LoadFile(_target));
        Assert.Equal("3.0.0", _updater.CurrentVersion);
        Assert.Equal(FileVersionInfo.GetVersionInfo(other).FileVersion, Updater(name.ToLowerInvariant()).CurrentVersion);
        Assert.Equal("(not installed)", Updater(name.ToUpperInvariant()).CurrentVersion);
    }

    [Fact]
    public async Task UpdateUnloadsOnlyAPluginFromItsOwnDll()
    {
        Assert.True(_core.Plugins.LoadFile(_target));
        var previous = _core.Plugins.Plugins.Single(p => p != _unrelated);
        await Updater(Path.GetFileName(_target)).ApplyAsync();
        Assert.DoesNotContain(previous, _core.Plugins.Plugins);
        Assert.Contains(_unrelated, _core.Plugins.Plugins);
    }

    private PluginUpdater Updater(string asset) =>
        new(new FeedEntry { AssetPattern = asset }, new Release(asset), _dir, _core.Plugins);

    public async ValueTask DisposeAsync()
    {
        await _core.DisposeAsync();
        Directory.Delete(_dir, recursive: true);
    }

    private sealed class Release(string name) : IReleaseSource
    {
        public string Description => "Test release";
        public Task<ReleaseInfo?> GetLatestReleaseAsync(string channel = "stable", CancellationToken ct = default)
            => Task.FromResult<ReleaseInfo?>(new("2.0.0", null, null, DateTimeOffset.UnixEpoch, false,
                [new ReleaseAsset(name, "", 0, null)]));
        public Task<byte[]> DownloadAssetAsync(ReleaseAsset asset, CancellationToken ct = default)
            => File.ReadAllBytesAsync(typeof(PalettePlugin).Assembly.Location, ct);
    }
}
