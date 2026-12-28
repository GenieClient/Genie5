extern alias newerhost;
extern alias updated;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Genie.Core.Update;
using Genie.Core.Update.Sources;
using Genie.Core.Update.Updaters;
using Genie.TestPlugin;
using Xunit;

namespace Genie.Core.Tests;

public sealed class PluginUpdateIdentityTests : IAsyncLifetime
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
        var previous = _core.Plugins.Plugins.Where(p => p != _unrelated).ToArray();
        await Updater(Path.GetFileName(_target)).ApplyAsync();
        Assert.All(previous, p => Assert.DoesNotContain(p, _core.Plugins.Plugins));
        Assert.Contains(_unrelated, _core.Plugins.Plugins);
    }

    [Fact]
    public async Task ApplyReloadsEveryRegistrationFromTheTargetFileAndKeepsTheOtherPlugin()
    {
        Assert.True(_core.Plugins.LoadFile(_target));
        var loaded = _core.Plugins.Plugins.Where(p => p != _unrelated).ToArray();
        Assert.Equal(2, loaded.Length);
        loaded[0].Enabled = false;

        var result = await _updater.ApplyAsync();

        Assert.True(result.Succeeded, result.Summary);
        Assert.Contains("(reloaded)", result.Summary);
        Assert.Contains(_unrelated, _core.Plugins.Plugins);
        Assert.Equal("4.0.0", _updater.CurrentVersion);
        foreach (var previous in loaded)
        {
            var current = _core.Plugins.Plugins.Single(p => p.Id == previous.Id);
            Assert.NotSame(previous, current);
            Assert.Equal(previous.Enabled, current.Enabled);
            Assert.Equal("Original palette", Message(previous));
            Assert.Equal("Replacement palette and accent colours", Message(current));
            Assert.Equal(_dir, Path.GetDirectoryName(current.GetType().Assembly.Location));
            Assert.True(File.Exists(current.GetType().Assembly.Location));
        }
    }

    [Fact]
    public async Task FailedWriteKeepsTheInstalledDllAndItsRunningPlugins()
    {
        Assert.True(_core.Plugins.LoadFile(_target));
        var previous = _core.Plugins.Plugins.ToArray();
        var bytes = File.ReadAllBytes(_target);
        var attributes = File.GetAttributes(_target);
        try
        {
            File.SetAttributes(_target, attributes | FileAttributes.ReadOnly);
            var asset = Path.GetFileName(_target);
            var updater = new PluginUpdater(new FeedEntry { AssetPattern = asset }, new Release(asset), _dir, _core.Plugins);
            var result = await updater.ApplyAsync();
            Assert.False(result.Succeeded);
            Assert.EndsWith(" failed: The installed file is read-only.", result.Summary);
            Assert.Equal([result.Summary], result.Errors);
            Assert.Equal(previous, _core.Plugins.Plugins.ToArray());
            Assert.Equal(bytes, File.ReadAllBytes(_target));
        }
        finally { File.SetAttributes(_target, attributes); }
    }

    [Fact]
    public async Task FeedCasingKeepsTheOriginalInstalledFilename()
    {
        var name = Path.GetFileName(_target);
        var updater = new PluginUpdater(new FeedEntry { AssetPattern = name.ToLowerInvariant() },
            new Release(name), _dir, _core.Plugins);
        Assert.True(_core.Plugins.LoadFile(_target));
        Assert.Equal("3.0.0", updater.CurrentVersion);
        Assert.Contains("(reloaded)", (await updater.ApplyAsync()).Summary);
        Assert.Single(Directory.EnumerateFiles(_dir, "*.dll"));
    }

    [Fact]
    public async Task UpdateWithNothingInstalledWritesTheReleaseSpelling()
    {
        var plugins = Path.Combine(_dir, "Plugins");   // not made yet
        var name = Path.GetFileName(_target);
        var updater = new PluginUpdater(new FeedEntry { AssetPattern = name.ToLowerInvariant() },
            new Release(name), plugins, _core.Plugins);
        var result = await updater.ApplyAsync();
        Assert.True(result.Succeeded, result.Summary);
        var installed = Path.Combine(plugins, name);
        Assert.Equal([installed], Directory.EnumerateFiles(plugins));
        Assert.Equal("4.0.0.0", FileVersionInfo.GetVersionInfo(installed).FileVersion);
    }

    [Fact]
    public async Task AFirstInstallLoadsThePluginRightAway()
    {
        // Public #650: only a replace reloaded, so a fresh install stayed inactive
        // until #plugin load or a restart, despite "no restart needed".
        var plugins = Path.Combine(_dir, "Plugins");
        var name = Path.GetFileName(_target);
        var updater = new PluginUpdater(new FeedEntry { AssetPattern = name },
            new Release(name), plugins, _core.Plugins);

        var result = await updater.ApplyAsync();

        Assert.True(result.Succeeded, result.Summary);
        Assert.Contains("(loaded)", result.Summary);
        var installed = Path.Combine(plugins, name);
        Assert.True(_core.Plugins.IsFileLoaded(installed));
        Assert.Equal("4.0.0", updater.CurrentVersion);
    }

    [Fact]
    public async Task AnInstalledFileNothingWasLoadedFromIsLoadedAfterTheUpdate()
    {
        Assert.False(_core.Plugins.IsFileLoaded(_target));

        var result = await _updater.ApplyAsync();

        Assert.True(result.Succeeded, result.Summary);
        Assert.Contains("(loaded)", result.Summary);
        Assert.True(_core.Plugins.IsFileLoaded(_target));
        Assert.Contains(_unrelated, _core.Plugins.Plugins);
    }

    [Fact]
    public async Task UpdateKeepsTheInstalledFilesMode()
    {
        if (OperatingSystem.IsWindows()) return;   // no Unix file modes there
        const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        File.SetUnixFileMode(_target, mode);
        Assert.True((await _updater.ApplyAsync()).Succeeded);
        Assert.Equal(mode, File.GetUnixFileMode(_target));
    }

    [Fact]
    public async Task AReplaceRefusedAfterTheUnloadReloadsThePlugins()
    {
        // Only Windows lets an open handle stop the replace; elsewhere it cannot fail here.
        if (!OperatingSystem.IsWindows()) return;
        Assert.True(_core.Plugins.LoadFile(_target));
        var previous = _core.Plugins.Plugins.Where(p => p != _unrelated).ToArray();
        previous[0].Enabled = false;
        using (new FileStream(_target, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var result = await _updater.ApplyAsync();
            Assert.False(result.Succeeded);
            Assert.DoesNotContain("Could not reload", result.Summary);
            Assert.Equal([_target], Directory.EnumerateFiles(_dir));
        }
        foreach (var plugin in previous)
            Assert.Equal(plugin.Enabled, _core.Plugins.Plugins.Single(p => p.Id == plugin.Id).Enabled);
    }

    [Fact]
    public async Task WhenTheReloadFailsTooTheLineSaysSo()
    {
        // Only Windows lets an open handle stop the replace and the reload.
        if (!OperatingSystem.IsWindows()) return;
        Assert.True(_core.Plugins.LoadFile(_target));
        using (new FileStream(_target, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var result = await _updater.ApplyAsync();
            Assert.False(result.Succeeded);
            Assert.EndsWith(" Could not reload the original plugin.", result.Summary);
        }
    }

    [Fact]
    public void UnloadingOnePluginOfADllLeavesTheOthersContextInUse()
    {
        Assert.True(_core.Plugins.LoadFile(_target));
        var second = _core.Plugins.Plugins.Single(p => p.Id == "test.palette.second");
        Assert.True(_core.Plugins.Unload("test.palette"));
        // A context that is being unloaded refuses every later load, the other plugin's included.
        AssemblyLoadContext.GetLoadContext(second.GetType().Assembly)!.LoadFromAssemblyPath(typeof(Assert).Assembly.Location);
    }

    [Fact]
    public async Task UpdateOfAnUnloadedDllLeavesOnlyTheDll()
    {
        var result = await _updater.ApplyAsync();
        Assert.True(result.Succeeded, result.Summary);
        // Since public #650 the update loads it, so the version is the plugin's, not the file's.
        Assert.Equal("4.0.0", _updater.CurrentVersion);
        Assert.Equal([_target], Directory.EnumerateFiles(_dir));
    }

    [Fact]
    public void LoadingThePluginsFolderSweepsImagesNothingHolds()
    {
        var plugins = Directory.CreateDirectory(Path.Combine(_dir, "Plugins")).FullName;
        string Image(string name)
        {
            var path = Path.Combine(plugins, name + ".plugin-image");
            File.Copy(_target, path);
            return path;
        }
        var left = Image("left");
        var held = Image("held");
        // An update's backup: mapped by the old context, which Windows will not delete.
        var oldContext = new AssemblyLoadContext(null, isCollectible: true);
        oldContext.LoadFromAssemblyPath(Image("backup"));
        File.Copy(_target, Path.Combine(plugins, "Palette.dll"));
        // As PluginLoadContext holds the copy it loaded, in this Genie or another.
        using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            _core.Plugins.DiscoverAndLoad(plugins);
            Assert.False(File.Exists(left));
            Assert.True(File.Exists(held));
            Assert.Equal(3, _core.Plugins.Plugins.Count);
        }
        oldContext.Unload();
    }

    [Fact]
    public async Task WhileTheOldPluginIsReferencedTheReloadRunsFromACopyBesideTheDll()
    {
        Assert.True(_core.Plugins.LoadFile(_target));
        var old = _core.Plugins.Plugins.Where(p => p != _unrelated).ToArray();
        Assert.True((await _updater.ApplyAsync()).Succeeded);
        // Windows keeps the old DLL while it is mapped; under a name of ours the next start sweeps it.
        Assert.All(Directory.EnumerateFiles(_dir), f => Assert.True(f == _target || f.EndsWith(".plugin-image"), f));
        var location = _core.Plugins.Plugins.Single(p => p.Id == old[0].Id).GetType().Assembly.Location;
        Assert.Equal(_dir, Path.GetDirectoryName(location));
        Assert.EndsWith(".plugin-image", location);
        // The context that was handed the old image is let go at once.
        Assert.Single(AssemblyLoadContext.All, c => c.Name == $"plugin:{Path.GetFileNameWithoutExtension(_target)}");
        foreach (var plugin in old) _core.Plugins.Unload(plugin.Id);
        // Windows keeps the copy while it is mapped; the next start sweeps it.
        if (!OperatingSystem.IsWindows()) Assert.False(File.Exists(location));
        GC.KeepAlive(old);
    }

    [Fact]
    public void ADllThatIsNotAnAssemblyFailsToLoadAsBefore()
    {
        var native = Path.Combine(_dir, "Native.dll");
        File.WriteAllText(native, "not an assembly");
        var probe = new AssemblyLoadContext(null, isCollectible: true);
        var expected = Assert.Throws<BadImageFormatException>(() => probe.LoadFromAssemblyPath(native)).Message;
        probe.Unload();
        var lines = new List<string>();
        _core.EchoLine += lines.Add;
        Assert.False(_core.Plugins.LoadFile(native));
        Assert.Contains($"[plugin] failed to load 'Native.dll': {expected}", lines);
        Assert.DoesNotContain(AssemblyLoadContext.All, c => c.Name == "plugin:Native");
    }

    [Fact]
    public void APluginLoadedFromTheFolderRunsFromItsDll()
    {
        Assert.True(_core.Plugins.LoadFile(_target));
        Assert.All(_core.Plugins.Plugins.Where(p => p != _unrelated),
            p => Assert.Equal(_target, p.GetType().Assembly.Location));
    }

    [Fact]
    public async Task UpdateDoesNotGuessBetweenTwoSpellingsWhereCaseMatters()
    {
        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()) return;   // one file there
        var name = Path.GetFileName(_target);
        File.Copy(_target, Path.Combine(_dir, name.ToLowerInvariant()));
        var result = await Updater(name.ToUpperInvariant()).ApplyAsync();
        Assert.Equal($"Cannot select a unique file in the Plugins folder for '{name.ToUpperInvariant()}'.", result.Summary);
        Assert.Equal([result.Summary], result.Errors);
        Assert.Equal(2, Directory.EnumerateFiles(_dir).Count());
    }

    [Fact]
    public async Task AnUpdateWhoseDllDoesNotLoadPutsThePreviousOneBack()
    {
        Assert.True(_core.Plugins.LoadFile(_target));
        var old = _core.Plugins.Plugins.Where(p => p != _unrelated).ToArray();
        old[0].Enabled = false;
        var previous = old.Select(p => (p.Id, p.Enabled)).ToArray();
        var bytes = File.ReadAllBytes(_target);
        var asset = Path.GetFileName(_target);
        var result = await Updater(asset, "not an assembly"u8.ToArray()).ApplyAsync();
        Assert.False(result.Succeeded);
        Assert.Equal($"{asset} 2.0.0 did not load; the previous version was put back and reloaded.", result.Summary);
        Assert.Equal([result.Summary], result.Errors);
        ThePreviousVersionRuns(previous, bytes);
        if (!OperatingSystem.IsWindows()) Assert.Equal([_target], Directory.EnumerateFiles(_dir));
        GC.KeepAlive(old);   // the old DLL stays mapped, as it does right after a real unload
    }

    [Fact]
    public async Task AnUpdateTheHostTurnsDownPutsThePreviousOneBack()
    {
        Assert.True(_core.Plugins.LoadFile(_target));
        _core.Plugins.Plugins.First(p => p != _unrelated).Enabled = false;
        var previous = _core.Plugins.Plugins.Where(p => p != _unrelated).Select(p => (p.Id, p.Enabled)).ToArray();
        var bytes = File.ReadAllBytes(_target);
        var lines = new List<string>();
        _core.EchoLine += lines.Add;
        var asset = Path.GetFileName(_target);
        var newer = File.ReadAllBytes(typeof(newerhost::Genie.TestPlugin.PalettePlugin).Assembly.Location);
        var result = await Updater(asset, newer).ApplyAsync();
        Assert.Contains(lines, line => line.StartsWith("[plugin] test.palette: needs host >= 999.0.0"));
        Assert.False(result.Succeeded);
        Assert.Equal($"{asset} 2.0.0 did not load; the previous version was put back and reloaded.", result.Summary);
        ThePreviousVersionRuns(previous, bytes);
        if (!OperatingSystem.IsWindows()) Assert.Equal([_target], Directory.EnumerateFiles(_dir));
    }

    [Fact]
    public async Task WhenThePreviousVersionCannotBePutBackOrLoadedTheLineSaysSo()
    {
        Assert.True(_core.Plugins.LoadFile(_target));
        var bytes = File.ReadAllBytes(_target);
        var held = new List<FileStream>();
        UpdateApplyResult result;
        try
        {
            // The new DLL and the backup held from the reload on. Windows then refuses
            // the loads and the renames; elsewhere only the loads, as the lock is .NET's own.
            result = await _updater.ApplyAsync(new Steps(step =>
            {
                if (step.Status != "reloading") return;
                foreach (var file in Directory.EnumerateFiles(_dir))
                    held.Add(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None));
            }));
        }
        finally { held.ForEach(file => file.Dispose()); }
        Assert.Equal(2, held.Count);
        Assert.False(result.Succeeded);
        if (!OperatingSystem.IsWindows())
        {
            Assert.EndsWith("; the previous version was put back but did not load either.", result.Summary);
            Assert.Equal(bytes, File.ReadAllBytes(_target));
            return;
        }
        var where = Regex.Match(result.Summary,
            @"; the previous version could not be put back\. It is '(\w+\.\w+\.plugin-image)' in the Plugins folder until plugins are next loaded \(Reload Plugins, or another Genie window starting\): copy it elsewhere before then to keep it\.$");
        Assert.True(where.Success, result.Summary);
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(_dir, where.Groups[1].Value)));
    }

    // Public #559: the second rename of the put-back refused (another program
    // holds the backup without sharing delete). The plugin's own name is free
    // by then, and a copy only needs to read the backup.
    [Fact]
    public async Task WhenTheBackupCannotBeRenamedItIsCopiedBack()
    {
        Assert.True(_core.Plugins.LoadFile(_target));
        _core.Plugins.Plugins.First(p => p != _unrelated).Enabled = false;
        var previous = _core.Plugins.Plugins.Where(p => p != _unrelated).Select(p => (p.Id, p.Enabled)).ToArray();
        var bytes = File.ReadAllBytes(_target);
        var asset = Path.GetFileName(_target);
        FileStream? held = null;
        UpdateApplyResult result;
        try
        {
            result = await Updater(asset, "not an assembly"u8.ToArray()).ApplyAsync(new Steps(step =>
            {
                if (step.Status != "reloading") return;
                var backup = Directory.EnumerateFiles(_dir).Single(f => f != _target);
                held = new FileStream(backup, FileMode.Open, FileAccess.Read, FileShare.Read);
            }));
        }
        finally { held?.Dispose(); }
        Assert.NotNull(held);
        Assert.Equal($"{asset} 2.0.0 did not load; the previous version was put back and reloaded.", result.Summary);
        ThePreviousVersionRuns(previous, bytes);
    }

    // Public #559: the put-back refused outright (the new DLL held). The backup
    // is named for the sweep, so a copy is kept under a name the sweep and the
    // loader leave alone, and the line names it.
    [Fact]
    public async Task WhenThePreviousVersionCannotBePutBackACopyIsKeptAndNamed()
    {
        if (!OperatingSystem.IsWindows()) return;   // .NET's own lock does not stop a rename elsewhere
        Assert.True(_core.Plugins.LoadFile(_target));
        var bytes = File.ReadAllBytes(_target);
        var asset = Path.GetFileName(_target);
        FileStream? held = null;
        UpdateApplyResult result;
        try
        {
            result = await Updater(asset, "not an assembly"u8.ToArray()).ApplyAsync(new Steps(step =>
            {
                if (step.Status != "reloading") return;
                held = new FileStream(_target, FileMode.Open, FileAccess.Read, FileShare.Read);
            }));
        }
        finally { held?.Dispose(); }
        Assert.False(result.Succeeded);
        Assert.Equal(
            $"{asset} 2.0.0 did not load; the previous version could not be put back. " +
            $"A copy is kept as '{asset}.previous' in the Plugins folder: rename it to '{asset}' to restore it.",
            result.Summary);
        var kept = _target + ".previous";
        Assert.Equal(bytes, File.ReadAllBytes(kept));

        // Reload Plugins: the sweep and the loader leave the copy alone.
        _core.Plugins.DiscoverAndLoad(_dir);
        Assert.Equal(bytes, File.ReadAllBytes(kept));

        // Renamed as the line says, it is the previous version again.
        File.Delete(_target);
        File.Move(kept, _target);
        Assert.Equal(bytes, File.ReadAllBytes(_target));
    }

    [Fact]
    public async Task AnUpdateThatDoesNotLoadWithNoPreviousDllSaysOnlyThat()
    {
        if (OperatingSystem.IsWindows()) return;   // a loaded DLL cannot be deleted there
        Assert.True(_core.Plugins.LoadFile(_target));
        File.Delete(_target);
        var asset = Path.GetFileName(_target);
        var result = await Updater(asset, "not an assembly"u8.ToArray()).ApplyAsync();
        Assert.Equal($"{asset} 2.0.0 did not load.", result.Summary);
        Assert.Equal("not an assembly", File.ReadAllText(_target));
    }

    [Fact]
    public async Task AStagedFileAnotherGenieSweepsFailsTheUpdateAndKeepsThePlugins()
    {
        Assert.True(_core.Plugins.LoadFile(_target));
        _core.Plugins.Plugins.First(p => p != _unrelated).Enabled = false;
        var previous = _core.Plugins.Plugins.Where(p => p != _unrelated).Select(p => (p.Id, p.Enabled)).ToArray();
        var bytes = File.ReadAllBytes(_target);
        var staged = new List<string>();
        var result = await _updater.ApplyAsync(new Steps(step =>
        {
            if (step.Status != "unloading") return;
            // Written and not yet in place; a Genie starting now sweeps it.
            staged.AddRange(Directory.EnumerateFiles(_dir).Where(f => f != _target));
            foreach (var file in staged) new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None, 1, FileOptions.DeleteOnClose).Dispose();
        }));
        Assert.EndsWith(".plugin-image", Assert.Single(staged));
        Assert.False(result.Succeeded);
        Assert.StartsWith($"Write to '{_target}' failed: ", result.Summary);
        Assert.DoesNotContain("Could not reload", result.Summary);
        ThePreviousVersionRuns(previous, bytes);
    }

    [Fact]
    public async Task UpdateReportsEachStep()
    {
        Assert.True(_core.Plugins.LoadFile(_target));
        var asset = Path.GetFileName(_target);
        var updater = new PluginUpdater(new FeedEntry { Name = "Palette", AssetPattern = asset },
            new Release(asset), _dir, _core.Plugins);
        var steps = new List<UpdateProgress>();
        await updater.ApplyAsync(new Steps(steps.Add));
        Assert.Equal(
        [
            new(0, 1, "Palette", "checking", true), new(0, 1, asset, "downloading", true),
            new(0, 1, asset, "writing", true), new(0, 1, "Palette", "unloading", true),
            new(1, 1, "Palette", "reloading", true),
        ], steps);
    }

    [Fact]
    public async Task AnAssetNameOutsideThePluginsFolderIsRefusedWithTheReason()
    {
        var result = await Updater("../Evil.dll").ApplyAsync();
        Assert.False(result.Succeeded);
        Assert.Equal("Refused '../Evil.dll': a plugin asset must be a plain filename in the Plugins folder.", result.Summary);
    }

    private static string Message(Genie.Plugins.IGeniePlugin plugin)
    {
        using var reader = new StreamReader(plugin.GetType().Assembly.GetManifestResourceStream("message.txt")!);
        return reader.ReadToEnd().Trim();
    }

    private PluginUpdater Updater(string asset, byte[]? bytes = null) =>
        new(new FeedEntry { AssetPattern = asset }, new Release(asset, bytes), _dir, _core.Plugins);

    // The DLL as it was, its plugins running the old code with their Enabled states,
    // and beside it only files the next start sweeps.
    private void ThePreviousVersionRuns((string Id, bool Enabled)[] previous, byte[] bytes)
    {
        Assert.Equal(bytes, File.ReadAllBytes(_target));
        Assert.Equal("3.0.0", _updater.CurrentVersion);
        foreach (var (id, enabled) in previous)
        {
            var plugin = _core.Plugins.Plugins.Single(p => p.Id == id);
            Assert.Equal(enabled, plugin.Enabled);
            Assert.Equal("Original palette", Message(plugin));
        }
        Assert.All(Directory.EnumerateFiles(_dir), f => Assert.True(f == _target || f.EndsWith(".plugin-image"), f));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    // xunit 2 calls this, not IAsyncDisposable. Windows keeps an unloaded
    // plugin's DLL mapped until its context is collected.
    public async Task DisposeAsync()
    {
        await _core.DisposeAsync();
        for (var attempt = 0; ; attempt++)
        {
            try { Directory.Delete(_dir, recursive: true); return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 3) return;   // stays in the temp folder
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
    }

    private sealed class Steps(Action<UpdateProgress> report) : IProgress<UpdateProgress>
    {
        public void Report(UpdateProgress value) => report(value);
    }

    private sealed class Release(string name, byte[]? bytes = null) : IReleaseSource
    {
        public string Description => "Test release";
        public Task<ReleaseInfo?> GetLatestReleaseAsync(string channel = "stable", CancellationToken ct = default)
            => Task.FromResult<ReleaseInfo?>(new("2.0.0", null, null, DateTimeOffset.UnixEpoch, false,
                [new ReleaseAsset(name, "", 0, null)]));
        public Task<byte[]> DownloadAssetAsync(ReleaseAsset asset, CancellationToken ct = default)
            => bytes is not null ? Task.FromResult(bytes)
                : File.ReadAllBytesAsync(typeof(updated::Genie.TestPlugin.PalettePlugin).Assembly.Location, ct);
    }
}
