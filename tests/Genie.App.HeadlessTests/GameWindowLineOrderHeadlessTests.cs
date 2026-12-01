using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.ViewModels;
using Genie.Core;
using Genie.Core.Events;
using Genie.Core.Layout;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Public #452: the game window showed a script's commands together and the
/// game's replies after them. The core raises them in the right order, but
/// game text, prompts and echoes each had a queue of their own to the UI
/// thread, and a UI thread that was behind emptied one queue before the next.
/// So did the stream windows, for the lines they copy into the game window.
///
/// <para>Each test raises its lines from a second thread while the UI thread
/// waits, which is what the game thread does to a busy window.</para>
/// </summary>
public class GameWindowLineOrderHeadlessTests : IAsyncLifetime
{
    private string    _dir  = "";
    private GenieCore _core = null!;

    public Task InitializeAsync()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_order_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _core.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private GameTextViewModel Window()
    {
        var window = new GameTextViewModel();
        window.Attach(_core);
        return window;
    }

    /// <summary>Runs <paramref name="raise"/> on a thread of its own while the
    /// UI thread (this one) waits, then lets the UI thread catch up.
    /// <c>Task.Run(..).Wait()</c> will not do: it may run the work on the
    /// waiting thread.</summary>
    private static void WhileTheUiThreadIsBusy(Action raise)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { raise(); } catch (Exception ex) { failure = ex; } });
        thread.Start();
        thread.Join();
        Assert.Null(failure);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>The stream windows wired to <paramref name="window"/>, with
    /// Combat set to "Also show in Main window".</summary>
    private StreamTabsViewModel StreamWindows(GameTextViewModel window)
    {
        var store = new WindowSettingsStore();
        store.Register("combat", "combat");
        store.Get("combat").EchoToMain = true;
        var tabs = new StreamTabsViewModel();
        tabs.Combat.Settings = store.Get("combat");
        tabs.Attach(_core, window, _ => true, store);
        return tabs;
    }

    private void GameLine(string text, string stream = "main")
        => _core.PublishGameEventForTests(new TextEvent(stream, text));
    private void Prompt()              => _core.PublishGameEventForTests(new PromptEvent(DateTimeOffset.Now));

    private static string[] Shown(GameTextViewModel window)
        => window.Lines.Select(l => l.Text.Trim()).ToArray();

    [AvaloniaFact]
    public void Echoes_and_game_text_are_shown_in_the_order_they_were_raised()
    {
        var window = Window();

        WhileTheUiThreadIsBusy(() =>
        {
            for (int i = 1; i <= 3; i++)
            {
                _core.Commands.ProcessInput($"#echo command {i}", interactive: false);
                GameLine($"reply {i}");
            }
        });

        Assert.Equal(
            new[] { "command 1", "reply 1", "command 2", "reply 2", "command 3", "reply 3" },
            Shown(window));
    }

    [AvaloniaFact]
    public void A_prompt_stays_behind_the_text_it_followed()
    {
        var window = Window();

        WhileTheUiThreadIsBusy(() =>
        {
            for (int i = 1; i <= 2; i++)
            {
                _core.Commands.ProcessInput($"#echo command {i}", interactive: false);
                GameLine($"reply {i}");
                Prompt();
            }
        });

        Assert.Equal(
            new[] { "command 1", "reply 1", ">", "command 2", "reply 2", ">" },
            Shown(window));
    }

    /// <summary>The case in the report: a script that waits for each reply
    /// before it sends the next command. The replies come on the main stream,
    /// or on the combat stream with "Also show in Main window" on, which is
    /// where the replies to a fight's commands come.</summary>
    [AvaloniaTheory]
    [InlineData("main")]
    [InlineData("combat")]
    public void A_scripts_commands_are_shown_between_the_replies_it_waited_for(string stream)
    {
        Directory.CreateDirectory(_core.Config.ScriptDir);
        File.WriteAllText(Path.Combine(_core.Config.ScriptDir, "order.cmd"),
            "put command 1\n" +
            "waitfor reply 1\n" +
            "put command 2\n" +
            "waitfor reply 2\n" +
            "put command 3\n" +
            "waitfor reply 3\n");
        var sent = 0;
        _core.ScriptOutputLine += line =>
        {
            if (line.StartsWith("command ", StringComparison.Ordinal)) Interlocked.Increment(ref sent);
        };
        var window = Window();
        var tabs   = StreamWindows(window);

        WhileTheUiThreadIsBusy(() =>
        {
            Assert.True(_core.Scripts.TryStart("order", Array.Empty<string>()));
            for (int i = 1; i <= 3; i++)
            {
                for (int tick = 0; tick < 200 && Volatile.Read(ref sent) < i; tick++)
                {
                    _core.Scripts.Tick();
                    if (Volatile.Read(ref sent) < i) Thread.Sleep(5);
                }
                Assert.Equal(i, Volatile.Read(ref sent));      // command i is out, the script waits

                GameLine($"reply {i}", stream);
                _core.Scripts.OnGameLine($"reply {i}");
                Prompt();
                _core.Scripts.OnPrompt();
            }
        });

        Assert.Equal(
            new[] { "command 1", "reply 1", "command 2", "reply 2", "command 3", "reply 3" },
            Shown(window).Where(l => l.StartsWith("command ", StringComparison.Ordinal)
                                  || l.StartsWith("reply ", StringComparison.Ordinal)).ToArray());
        if (stream == "combat")
            Assert.Equal(new[] { "reply 1", "reply 2", "reply 3" },
                         tabs.Combat.Lines.Select(l => l.Text.Trim()).ToArray());
    }
}
