using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Genie.App.ViewModels;
using Genie.Core;
using Genie.Core.Update.Sources;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// Update / Repair Maps said nothing: the result sat in
/// <see cref="MapperViewModel.UpdateSummary"/>, which no view shows (public
/// #423). Genie 4 echoed a line when the update started and another with the
/// result. These pin the lines the mapper raises for the game window.
/// </summary>
public class MapperUpdateNoticeTests : IAsyncLifetime
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "genie_app_tests_" + Guid.NewGuid().ToString("N"));
    private GenieCore _core = null!;
    private MapperViewModel _mapper = null!;
    private readonly List<string> _notices = new();

    public Task InitializeAsync()
    {
        Directory.CreateDirectory(_dir);
        _core   = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        _mapper = new MapperViewModel { MapsDirectory = Path.Combine(_dir, "Maps") };
        _mapper.Attach(_core);
        _mapper.Notice = line => { lock (_notices) _notices.Add(line); };
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _core.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private static string ZoneXml(string name) =>
        $"<zone name=\"{name}\" id=\"1\">" +
        "<node id=\"1\" name=\"[Test Room]\"><position x=\"20\" y=\"20\" z=\"0\" /></node>" +
        "</zone>";

    private sealed class FakeSource : IFileListSource
    {
        private readonly Dictionary<string, byte[]> _files;
        private readonly bool _listingFails;
        public FakeSource(bool listingFails, params (string Name, string Content)[] files)
        {
            _listingFails = listingFails;
            _files = files.ToDictionary(f => f.Name, f => Encoding.UTF8.GetBytes(f.Content));
        }
        public string Description => "fake/maps";
        public Task<FileListInfo> GetFileListAsync(CancellationToken ct = default) =>
            _listingFails
                ? throw new InvalidOperationException("repository unreachable")
                : Task.FromResult(new FileListInfo(Description,
                    _files.Select(kv => new FileEntry(kv.Key, "mem://" + kv.Key, null, kv.Value.Length)).ToList()));
        public Task<byte[]> DownloadFileAsync(FileEntry file, CancellationToken ct = default)
            => Task.FromResult(_files[file.Name]);
    }

    private string[] Notices() { lock (_notices) return _notices.ToArray(); }

    private async Task<string[]> WaitForNotices(int count)
    {
        for (int i = 0; i < 100 && Notices().Length < count; i++) await Task.Delay(20);
        return Notices();
    }

    [Fact]
    public async Task An_update_announces_its_start_and_its_result()
    {
        _mapper.MapsSourcesOverride = () => new IFileListSource[]
            { new FakeSource(false, ("Map1_Test.xml", ZoneXml("Test"))) };

        await _mapper.UpdateMapsCommand.Execute();

        var lines = await WaitForNotices(2);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("[mapper] Updating maps in ", lines[0]);
        Assert.StartsWith("[mapper] Maps updated. Updated 1 zone(s)", lines[1]);
    }

    [Fact]
    public async Task A_repair_says_it_is_a_repair()
    {
        _mapper.MapsSourcesOverride = () => new IFileListSource[]
            { new FakeSource(false, ("Map1_Test.xml", ZoneXml("Test"))) };

        await _mapper.RepairMapsCommand.Execute();

        var lines = await WaitForNotices(2);
        Assert.StartsWith("[mapper] Repairing maps in ", lines[0]);
        Assert.StartsWith("[mapper] Maps repaired. ", lines[1]);
    }

    [Fact]
    public async Task An_unreachable_repository_is_reported_not_passed_off_as_current()
    {
        _mapper.MapsSourcesOverride = () => new IFileListSource[] { new FakeSource(true) };

        await _mapper.UpdateMapsCommand.Execute();

        var lines = await WaitForNotices(3);
        Assert.StartsWith("[mapper] Maps not updated: nothing was written. Updated 0 zone(s)", lines[1]);
        Assert.Contains("repository unreachable", lines[2]);
    }

    [Fact]
    public async Task A_partly_failed_update_says_it_updated_with_errors()
    {
        _mapper.MapsSourcesOverride = () => new IFileListSource[]
        {
            new FakeSource(false, ("Map1_Test.xml", ZoneXml("Test"))),
            new FakeSource(true),
        };

        await _mapper.UpdateMapsCommand.Execute();

        var lines = await WaitForNotices(3);
        Assert.StartsWith("[mapper] Maps updated with errors. Updated 1 zone(s)", lines[1]);
        Assert.Contains("repository unreachable", lines[2]);
    }

    [Fact]
    public async Task A_repair_that_writes_nothing_says_the_maps_were_not_repaired()
    {
        _mapper.MapsSourcesOverride = () => new IFileListSource[] { new FakeSource(true) };

        await _mapper.RepairMapsCommand.Execute();

        var lines = await WaitForNotices(3);
        Assert.StartsWith("[mapper] Maps not repaired: nothing was written. ", lines[1]);
    }

    [Fact]
    public async Task At_most_three_errors_are_listed_and_the_rest_counted()
    {
        _mapper.MapsSourcesOverride = () => Enumerable.Range(0, 5)
            .Select(_ => (IFileListSource)new FakeSource(true)).ToArray();

        await _mapper.UpdateMapsCommand.Execute();

        var lines = await WaitForNotices(6);
        Assert.Equal(1 + 1 + MapperViewModel.MaxNoticeErrors + 1, lines.Length);
        Assert.Equal("[mapper]   …and 2 more.", lines[^1]);
    }

    [Fact]
    public async Task An_update_that_throws_is_reported_as_failed()
    {
        // A file where the Maps folder should be: creating the folder throws.
        var blocked = Path.Combine(_dir, "blocked");
        File.WriteAllText(blocked, "not a folder");
        _mapper.MapsDirectory = blocked;
        _mapper.MapsSourcesOverride = () => new IFileListSource[] { new FakeSource(false) };

        await Assert.ThrowsAnyAsync<Exception>(async () => await _mapper.UpdateMapsCommand.Execute());

        var lines = await WaitForNotices(2);
        Assert.StartsWith("[mapper] Updating maps in ", lines[0]);
        Assert.StartsWith("[mapper] Map update failed: ", lines[^1]);
    }

    [Fact]
    public async Task A_repair_that_throws_is_reported_as_failed()
    {
        var blocked = Path.Combine(_dir, "blocked");
        File.WriteAllText(blocked, "not a folder");
        _mapper.MapsDirectory = blocked;
        _mapper.MapsSourcesOverride = () => new IFileListSource[] { new FakeSource(false) };

        await Assert.ThrowsAnyAsync<Exception>(async () => await _mapper.RepairMapsCommand.Execute());

        var lines = await WaitForNotices(2);
        Assert.StartsWith("[mapper] Repairing maps in ", lines[0]);
        Assert.StartsWith("[mapper] Map repair failed: ", lines[^1]);
        Assert.DoesNotContain(lines, l => l.StartsWith("[mapper] Maps repaired"));
    }
}
