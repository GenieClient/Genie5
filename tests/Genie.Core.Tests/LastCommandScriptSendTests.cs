using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Genie.Core;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #577 — <c>$lastcommand</c> is the last line sent to the game, whoever
/// sent it. Genie 4 sets it in <c>Game.SendText</c>, which every outgoing line
/// goes through, a script <c>put</c> included. Genie 5 has two send sinks:
/// <c>SendToGame</c> (typed, macros, triggers, aliases) and the delegate the
/// script engine gets, and only the first set it. So a trigger's
/// <c>#send 5 $lastcommand</c> after a web retried the player's last typed
/// command instead of the one the script had just sent.
/// </summary>
public class LastCommandScriptSendTests : IAsyncLifetime
{
    private string    _dir  = "";
    private GenieCore _core = null!;

    public Task InitializeAsync()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_lastcmd_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _core.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private string? LastCommand =>
        _core.Scripts.Globals.TryGetValue("lastcommand", out var v) ? v : null;

    private void RunScript(string name, string body)
    {
        Directory.CreateDirectory(_core.Config.ScriptDir);
        File.WriteAllText(Path.Combine(_core.Config.ScriptDir, name + ".cmd"), body);
        Assert.True(_core.Scripts.TryStart(name, Array.Empty<string>()), $"script {name} did not start");
    }

    private bool IsRunning(string name) =>
        _core.Scripts.RunningScriptNames().Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>Tick the engine until the named script has finished.</summary>
    private void RunToEnd(string name)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline && IsRunning(name))
        {
            _core.Scripts.Tick();
            Thread.Sleep(10);
        }
        Assert.False(IsRunning(name), $"script {name} did not finish");
    }

    [Fact]
    public void A_typed_command_sets_lastcommand()
    {
        _core.Commands.ProcessInput("look");

        Assert.Equal("look", LastCommand);
    }

    [Fact]
    public void A_script_put_sets_lastcommand()
    {
        _core.Commands.ProcessInput("look");
        RunScript("pick", "put get my pick\n");
        RunToEnd("pick");

        Assert.Equal("get my pick", LastCommand);
    }

    [Fact]
    public void A_typed_command_after_a_script_put_sets_it_again()
    {
        RunScript("pick", "put get my pick\n");
        RunToEnd("pick");
        _core.Commands.ProcessInput("stow my pick");

        Assert.Equal("stow my pick", LastCommand);
    }

    [Fact]
    public void A_script_line_that_stays_local_leaves_lastcommand_alone()
    {
        // mycommandchar lines never reach the game (Genie 4 gates lastcommand
        // on the same check), whether typed or sent by a script.
        _core.Config.MyCommandChar = '~';
        _core.Commands.ProcessInput("look");
        RunScript("reply", "put ~armband\n");
        RunToEnd("reply");

        Assert.Equal("look", LastCommand);
    }

    [Fact]
    public void A_script_command_bar_directive_leaves_lastcommand_alone()
    {
        _core.Commands.ProcessInput("look");
        RunScript("bar", "put look @\n");
        RunToEnd("bar");

        Assert.Equal("look", LastCommand);
    }
}
