using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Genie.Core.Connection;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// #453 + #454 end to end: a real core on a real (replay) connection, running
/// the scripts from the two reports across a close. The unit tests beside this
/// one drive the engine and the tracker directly; this pins the order in which
/// a live connection delivers its last events.
/// </summary>
public class ScriptAcrossCloseEndToEndTests
{
    private static int FreeTcpPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static async Task WaitFor(Func<bool> done, int ms = 30000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(ms);
        while (!done() && DateTime.UtcNow < deadline) await Task.Delay(15);
    }

    /// <summary>Connect a real core to a DevReplay server that holds the socket
    /// open, run <paramref name="script"/>, close the link once it has sent
    /// <c>quit</c>, and return everything the script echoed.</summary>
    private static async Task<List<string>> EchoedAcrossACloseAsync(string script)
    {
        var dir = Path.Combine(Path.GetTempPath(), "gc_connclose_e2e_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var replay = Path.Combine(dir, "replay.xml");
        File.WriteAllText(replay, "<settingsInfo/>\n");

        var port = FreeTcpPort();
        await using var server = new DevReplayServer(replay, port: port, speed: 0.0, hangAfterStream: true);
        server.Start();
        try
        {
            await using var core = new GenieCore(dataDirectoryOverride: dir, gameThreadOverride: false);
            var echoed = new List<string>();
            var sent   = new List<string>();
            core.ScriptOutputLine += l => { lock (echoed) echoed.Add(l); };
            using var sub = core.SentCommands.Subscribe(c => { lock (sent) sent.Add(c); });

            await core.ConnectAsync(new ConnectionConfig
            {
                Mode          = ConnectionMode.DevReplay,
                LichHeadlessHost = "127.0.0.1",
                LichHeadlessPort = port,
            });
            await WaitFor(() => core.Scripts.Globals.TryGetValue("connected", out var c) && c == "1");

            Directory.CreateDirectory(core.Config.ScriptDir);
            File.WriteAllText(Path.Combine(core.Config.ScriptDir, "leave.cmd"), script);
            core.Scripts.TryStart("leave", new List<string>());
            await WaitFor(() => { lock (sent) return sent.Contains("quit"); });

            await core.DisconnectAsync();
            await WaitFor(() => !core.Scripts.AnyRunning, ms: 10000);

            Assert.False(core.Scripts.AnyRunning, "the script is still running after the close");
            lock (echoed) return new List<string>(echoed);
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }

    [Fact]
    public async Task Quit_then_exit_runs_on_past_the_close()
    {
        var echoed = await EchoedAcrossACloseAsync(
            "put quit\n" +
            "put exit\n" +
            "echo AFTER QUIT\n");

        Assert.Contains(echoed, l => l.Contains("AFTER QUIT"));
    }

    [Fact]
    public async Task Matchre_on_connection_closed_fires_at_the_close()
    {
        var echoed = await EchoedAcrossACloseAsync(
            "matchre GOT Connection closed\\.\n" +
            "put quit\n" +
            "matchwait 8\n" +
            "echo NO LINE CAME\n" +
            "exit\n" +
            "GOT:\n" +
            "echo LINE CAME\n");

        Assert.Contains(echoed, l => l.Contains("LINE CAME") && !l.Contains("NO LINE"));
        Assert.DoesNotContain(echoed, l => l.Contains("NO LINE CAME"));
    }
}
