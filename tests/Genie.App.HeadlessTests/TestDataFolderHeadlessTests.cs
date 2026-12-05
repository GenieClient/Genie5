using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// The data folder a test hands to <see cref="MainWindowViewModel"/> is the
/// core's folder too. It reached the view model's own paths only: the core a
/// test built looked up the real per-user Genie5 folder, read the settings.cfg
/// there, and could write beside it. (Maps and Plugins are shared resources and
/// still resolve against the shared root, as they do for a profile's own data
/// folder.)
/// </summary>
public class TestDataFolderHeadlessTests : IDisposable
{
    private readonly string _dir;

    public TestDataFolderHeadlessTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_testdatafolder_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [AvaloniaFact]
    public async Task The_core_a_test_builds_uses_the_tests_data_folder()
    {
        // A setting only this folder has.
        Directory.CreateDirectory(Path.Combine(_dir, "Config"));
        File.WriteAllText(Path.Combine(_dir, "Config", "settings.cfg"), "#config {prompt} {only-in-the-test-folder}\n");
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);

        // The first typed command builds the core.
        vm.Command.CommandText = "#echo hello";
        vm.Command.SubmitCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();

        var core = Assert.IsType<Genie.Core.GenieCore>(vm.Core);
        try
        {
            var root = Path.GetFullPath(_dir);
            Assert.StartsWith(root, Path.GetFullPath(core.Config.ConfigDir));
            Assert.StartsWith(root, Path.GetFullPath(core.Config.LogDir));
            Assert.Equal("only-in-the-test-folder", core.Config.GetSetting("prompt"));
        }
        finally
        {
            try { await core.DisposeAsync(); } catch { }
        }
    }
}
