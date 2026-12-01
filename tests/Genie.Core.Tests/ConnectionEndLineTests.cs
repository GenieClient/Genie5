using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Genie.Core;
using Genie.Core.Events;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Genie 4 printed <c>[HH:mm] Connection closed.</c> when a connection ended
/// (<c>[HH:mm] Connection lost. (reason)</c> for a broken link) and scripts
/// could match it. Scripts written for it log out like this:
/// <code>
/// matchre RETURN ^\[\d+\:\d+\] Connection closed\.
/// put quit
/// put exit
/// matchwait 5
/// exit
/// </code>
/// Genie 5 gave scripts no line at all, so such a routine ended the script
/// when its timeout ran out.
/// </summary>
public class ConnectionEndLineTests : IAsyncLifetime
{
    private string    _dir  = "";
    private GenieCore _core = null!;
    private readonly List<string> _finished = new();

    public Task InitializeAsync()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_connend_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        _core.Scripts.ScriptFinished += name => { lock (_finished) _finished.Add(name); };
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _core.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private void RunScript(string name, string body)
    {
        Directory.CreateDirectory(_core.Config.ScriptDir);
        File.WriteAllText(Path.Combine(_core.Config.ScriptDir, name + ".cmd"), body);
        Assert.True(_core.Scripts.TryStart(name, Array.Empty<string>()), $"script {name} did not start");
    }

    private bool Finished(string name) { lock (_finished) return _finished.Contains(name); }

    /// <summary>Tick until the script has ended, for at most <paramref name="seconds"/>.</summary>
    private bool Ends(string name, double seconds = 3)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            if (Finished(name)) return true;
            _core.Scripts.Tick();
            Thread.Sleep(10);
        }
        return Finished(name);
    }

    private static ConnectionEvent Up   => new(ConnectionEventKind.Connected);
    private static ConnectionEvent Down => new(ConnectionEventKind.Disconnected);

    // A script that ends only when the line it waits for has come.
    private static string WaitsFor(string pattern) =>
        $"matchre GOT {pattern}\nmatchwait\nGOT:\nexit\n";

    [Fact]
    public void A_clean_close_gives_scripts_the_Genie_4_line()
    {
        _core.TrackConnection(Up);
        RunScript("closed", WaitsFor(@"^\[\d\d:\d\d\] Connection closed\.$"));
        Assert.False(Ends("closed", 0.2));

        _core.TrackConnection(Down);

        Assert.True(Ends("closed"));
        Assert.Equal("0", _core.Scripts.Globals["connected"]);
    }

    [Fact]
    public void A_broken_link_gives_the_lost_line_with_its_reason_and_no_closed_line()
    {
        _core.TrackConnection(Up);
        RunScript("lost", WaitsFor(@"^\[\d\d:\d\d\] Connection lost\. \(no data from the server\)$"));
        RunScript("closed", WaitsFor(@"Connection closed\."));

        _core.TrackConnection(new ConnectionEvent(ConnectionEventKind.Error, Message: "no data from the server"));
        _core.TrackConnection(Down);            // the Disconnected that follows an Error

        Assert.True(Ends("lost"));
        Assert.False(Ends("closed", 0.2));
    }

    [Fact]
    public void Nothing_is_said_when_no_connection_was_up()
    {
        RunScript("closed", WaitsFor(@"Connection (closed|lost)\."));

        _core.TrackConnection(Down);
        _core.TrackConnection(new ConnectionEvent(ConnectionEventKind.Error, Message: "refused"));

        Assert.False(Ends("closed", 0.2));
    }

    [Fact]
    public void A_Genie_4_logout_routine_returns_instead_of_running_out_its_timeout()
    {
        _core.TrackConnection(Up);
        RunScript("returned", WaitsFor("^LOGOUT RETURNED$"));
        RunScript("timeout",  WaitsFor("^LOGOUT TIMEOUT$"));
        RunScript("logout",
            "gosub QUIT\n" +
            "put #parse LOGOUT RETURNED\n" +
            "exit\n" +
            "QUIT:\n" +
            @"matchre RETURN ^\[\d+\:\d+\] Connection closed\." + "\n" +
            "put quit\n" +
            "put exit\n" +
            "matchwait 5\n" +
            "put #parse LOGOUT TIMEOUT\n" +
            "exit\n" +
            "RETURN:\n" +
            "return\n");
        Assert.False(Ends("logout", 0.2));      // quit is out, `put exit` waits for its prompt

        _core.TrackConnection(Down);            // the game closes the connection

        Assert.True(Ends("logout", 2));         // well inside the 5 seconds
        Assert.True(Ends("returned"));
        Assert.False(Finished("timeout"));
    }
}
