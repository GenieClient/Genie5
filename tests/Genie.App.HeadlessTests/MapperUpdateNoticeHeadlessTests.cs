using System;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.ViewModels;
using Genie.Core;
using Genie.Core.Update.Sources;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Public #423, the app half: Maps ▸ Update from Official Repo… writes its
/// start and result lines into the game window, as Genie 4 echoed them.
/// The mapper-side lines are pinned in Genie.App.Tests' MapperUpdateNoticeTests.
/// </summary>
public class MapperUpdateNoticeHeadlessTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "genie_updatenotice_" + Guid.NewGuid().ToString("N"));

    public MapperUpdateNoticeHeadlessTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private sealed class OneZoneSource : IFileListSource
    {
        private static readonly byte[] Zone = Encoding.UTF8.GetBytes(
            "<zone name=\"Test\" id=\"1\"><node id=\"1\" name=\"[Test Room]\"><position x=\"20\" y=\"20\" z=\"0\" /></node></zone>");
        public string Description => "fake/maps";
        public Task<FileListInfo> GetFileListAsync(CancellationToken ct = default) =>
            Task.FromResult(new FileListInfo(Description,
                new[] { new FileEntry("Map1_Test.xml", "mem://Map1_Test.xml", null, Zone.Length) }.ToList()));
        public Task<byte[]> DownloadFileAsync(FileEntry file, CancellationToken ct = default) => Task.FromResult(Zone);
    }

    [AvaloniaFact]
    public async Task Update_maps_writes_its_start_and_result_in_the_game_window()
    {
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        // Before a connect the window has no core, and the menu item is off.
        // A core in the test folder gives the mapper its zone store; the
        // window's own wiring of the mapper's lines is what is under test.
        await using var core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        vm.Mapper.Attach(core);
        vm.Mapper.MapsDirectory = Path.Combine(_dir, "Maps");
        vm.Mapper.MapsSourcesOverride = () => new IFileListSource[] { new OneZoneSource() };

        await vm.Mapper.UpdateMapsCommand.Execute();
        Dispatcher.UIThread.RunJobs();

        var text = vm.GameText.Lines.Select(l => l.Text).ToList();
        Assert.Contains(text, t => t.StartsWith("[mapper] Updating maps in "));
        Assert.Contains(text, t => t.StartsWith("[mapper] Maps updated. Updated 1 zone(s)"));
    }
}
