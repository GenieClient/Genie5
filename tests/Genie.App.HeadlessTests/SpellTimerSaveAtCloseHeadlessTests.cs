using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.ViewModels;
using Genie.Core.Events;
using Genie.Core.Extensions.Builtin;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// The program ends when the main window closes, and nothing disposes the core
/// on the way out. <c>MainWindow.OnClosed</c> tells the view model, which tells
/// the built-ins, so the Spell Timer writes a spell it could not write when it
/// first saw it (#531). The real window cannot be built in this harness, so the
/// test makes the window's call itself.
/// </summary>
public class SpellTimerSaveAtCloseHeadlessTests : IDisposable
{
    private readonly string _dir;

    public SpellTimerSaveAtCloseHeadlessTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_spelltimerclose_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private static void Refresh(ScriptEngine engine, params string[] lines)
    {
        engine.OnGameEvent(new ClearStreamEvent("percWindow"));
        foreach (var l in lines) engine.OnGameEvent(new TextEvent("percWindow", l));
        engine.Extensions.DispatchPrompt();
    }

    [AvaloniaFact]
    public async Task When_the_main_window_has_closed_the_spells_that_could_not_be_written_are_written()
    {
        // No game thread: the lines below go through the engine on this thread.
        Directory.CreateDirectory(Path.Combine(_dir, "Config"));
        File.WriteAllText(Path.Combine(_dir, "Config", "settings.cfg"), "#config {gamethread} {False}\n");
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        // The first typed command builds the core.
        vm.Command.CommandText = "#echo hello";
        vm.Command.SubmitCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();
        var core = Assert.IsType<Genie.Core.GenieCore>(vm.Core);

        try
        {
            core.Scripts.OnGameEvent(new AppEvent("Tester", "DR", ""));
            Refresh(core.Scripts, "Khri Silence  (5 roisaen)");
            var file = Directory.EnumerateFiles(_dir, "spelltimer-seen-tester.cfg", SearchOption.AllDirectories).Single();

            // The next write fails, and the list is left alone for 30 seconds.
            var temp = SpellTimerExtension.SeenTempFile(file);
            Directory.CreateDirectory(temp);
            Refresh(core.Scripts, "Khri Silence  (4 roisaen)", "Khri Hasten  (3 roisaen)");
            Directory.Delete(temp);
            Refresh(core.Scripts, "Khri Silence  (3 roisaen)", "Khri Hasten  (2 roisaen)");
            Assert.DoesNotContain("seen {Khri Hasten}", File.ReadAllLines(file));

            vm.OnMainWindowClosed();

            Assert.Contains("seen {Khri Hasten}", File.ReadAllLines(file));
        }
        finally
        {
            try { await core.DisposeAsync(); } catch { }
        }
    }
}
