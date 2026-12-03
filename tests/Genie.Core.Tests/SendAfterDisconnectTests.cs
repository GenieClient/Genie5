using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// A script paces its game commands on the prompt that answers each one. A
/// command the connection closed on (<c>quit</c>) is never answered, and the
/// next game command waited for that prompt for ever: a script that sent
/// <c>quit</c> and <c>exit</c> never reached its <c>#connect</c>. Genie 4 does
/// not hold a script's commands at all, and shows one sent with no connection
/// in brackets without sending it.
/// </summary>
public class SendAfterDisconnectTests : IDisposable
{
    private readonly string _dir;
    private readonly List<string> _echoed = new();
    private readonly List<string> _sent = new();
    private readonly ScriptEngine _engine;

    public SendAfterDisconnectTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "gc_sendoffline_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _engine = new ScriptEngine(_dir, new TypeAheadSession(),
                                   sendCommand: c => _sent.Add(c), echo: l => _echoed.Add(l));
    }

    public void Dispose()
    {
        _engine.StopAll();
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    private void Start(string body)
    {
        File.WriteAllText(Path.Combine(_dir, "t.cmd"), body);
        Assert.True(_engine.TryStart("t", Array.Empty<string>()));
    }

    private void Pump(int ticks = 20)
    {
        for (int i = 0; i < ticks; i++) _engine.Tick();
    }

    private const string QuitThenMore =
        "put quit\n" +
        "put exit\n" +
        "put look\n" +
        "echo AFTER QUIT\n";

    [Fact]
    public void While_connected_the_next_command_still_waits_for_the_prompt()
    {
        _engine.OnConnectionState(true);
        Start(QuitThenMore);
        Pump();
        Assert.Equal(new[] { "quit" }, _sent);
        Assert.DoesNotContain("AFTER QUIT", _echoed);

        _engine.OnPrompt();
        Pump();
        Assert.Equal(new[] { "quit", "exit" }, _sent);
    }

    [Fact]
    public void A_script_goes_on_after_the_connection_closed_on_its_quit()
    {
        _engine.OnConnectionState(true);
        Start(QuitThenMore);
        Pump();
        Assert.Equal(new[] { "quit" }, _sent);          // held at `put exit`: no prompt yet

        _engine.OnConnectionState(false);               // the game closed the connection
        Pump();

        Assert.Contains("AFTER QUIT", _echoed);         // stood at `put exit` for ever
        Assert.Equal(new[] { "quit", "exit", "look" }, _sent);   // handed on; the host drops them
    }

    [Fact]
    public void Commands_sent_with_no_connection_are_not_owed_a_prompt_after_the_next_connect()
    {
        _engine.OnConnectionState(false);
        Start(
            "put one\n" +
            "put two\n" +
            "waitfor CONNECTED\n" +
            "put three\n" +
            "put four\n" +
            "echo DONE\n");
        Pump();
        Assert.Equal(new[] { "one", "two" }, _sent);

        _engine.OnConnectionState(true);
        _engine.OnGameLine("CONNECTED");
        Pump();
        Assert.Equal(new[] { "one", "two", "three" }, _sent);   // paced again: four waits for three's prompt

        _engine.OnPrompt();
        Pump();
        Assert.Equal("four", _sent.Last());
        Assert.Contains("DONE", _echoed);
    }

    [Fact]
    public void A_command_in_flight_when_the_link_dropped_does_not_hold_the_first_one_after_the_reconnect()
    {
        _engine.OnConnectionState(true);
        Start(
            "put one\n" +
            "waitfor BACK\n" +
            "put two\n" +
            "echo DONE\n");
        Pump();
        Assert.Equal(new[] { "one" }, _sent);            // its prompt never comes: the link drops

        _engine.OnConnectionState(false);
        _engine.OnConnectionState(true);
        _engine.OnGameLine("BACK");
        Pump();

        Assert.Equal(new[] { "one", "two" }, _sent);
        Assert.Contains("DONE", _echoed);
    }
}
