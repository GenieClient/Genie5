using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// The command line is the one place that marks input as typed, so a setting
/// that starts a program (<c>lichruby</c>) is set from there and not from a
/// script, end to end through the App's <c>#config</c> handler.
/// </summary>
// Building a view model installs process-wide highlight statics; run apart
// from the other classes that do.
[Collection("highlight-statics")]
public class PlayerOnlySettingsHeadlessTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "genie_playeronly_" + Guid.NewGuid().ToString("N"));

    public PlayerOnlySettingsHeadlessTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private static async Task Type(MainWindowViewModel vm, string line, Func<bool> done)
    {
        vm.Command.CommandText = line;
        vm.Command.SubmitCommand.Execute().Subscribe();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        do
        {
            Dispatcher.UIThread.RunJobs();
            if (done()) return;
            await Task.Delay(20);
        } while (DateTime.UtcNow < deadline);
    }

    [AvaloniaFact]
    public async Task Typed_on_the_command_line_it_is_set_and_from_a_script_it_is_not()
    {
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);

        await Type(vm, "#config lichruby typed-ruby.exe", () => vm.Core?.Config.LichRubyPath == "typed-ruby.exe");
        var core = Assert.IsType<Genie.Core.GenieCore>(vm.Core);
        try
        {
            Assert.Equal("typed-ruby.exe", core.Config.LichRubyPath);

            Directory.CreateDirectory(core.Config.ScriptDir);
            File.WriteAllText(Path.Combine(core.Config.ScriptDir, "setruby.cmd"), "put #config lichruby script-ruby.exe\n");
            await Type(vm, ".setruby",
                () => vm.GameText.Lines.Any(l => l.Text.Contains("lichruby was not changed")));

            Assert.Equal("typed-ruby.exe", core.Config.LichRubyPath);
            Assert.Contains(vm.GameText.Lines, l => l.Text.Contains("This came from a script."));
        }
        finally
        {
            try { await core.DisposeAsync(); } catch { }
        }
    }
}
