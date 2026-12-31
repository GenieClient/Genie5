using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Genie.Core.Connection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// The connection-layer hardening pass (public #585): a send racing a
/// teardown, login replies that could not be read, and stopping a Lich whose
/// process id has been reused.
/// </summary>
public class ConnectionHardening585Tests
{
    private static GameConnection Replay(int port) => new(
        new ConnectionConfig
        {
            Mode = ConnectionMode.DevReplay,
            LichHeadlessHost = "127.0.0.1",
            LichHeadlessPort = port,
            MaxReconnectAttempts = 0,
        },
        new SgeAuthClient(NullLogger<SgeAuthClient>.Instance),
        NullLogger<GameConnection>.Instance);

    // ── 1. a send racing the teardown ────────────────────────────────────────

    [Fact]
    public async Task A_send_racing_a_disconnect_fails_cleanly_or_reaches_the_wire()
    {
        // A .js script sends from its own thread while the connection is torn
        // down. Each send must either complete or fail as a plain "link is gone"
        // error. Before the fix the writer was nulled and disposed with no gate:
        // a NullReferenceException in the sender, or "stream is in use" thrown
        // out of the teardown.
        for (int round = 0; round < 200; round++)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            try
            {
                var conn = Replay(port);
                var accept = listener.AcceptTcpClientAsync();
                await conn.ConnectAsync();
                using var server = await accept;

                using var stop = new CancellationTokenSource();
                Exception? unexpected = null;
                var senders = new Task[3];
                for (int i = 0; i < senders.Length; i++)
                    senders[i] = Task.Run(async () =>
                    {
                        while (!stop.IsCancellationRequested)
                        {
                            try { await conn.SendCommandAsync("look"); }
                            catch (NotConnectedException) { }
                            catch (IOException) { }
                            catch (ObjectDisposedException) { }
                            catch (Exception ex) { unexpected ??= ex; return; }
                        }
                    });

                await Task.Delay(1);
                var teardown = await Record.ExceptionAsync(() => conn.DisconnectAsync());
                stop.Cancel();
                await Task.WhenAll(senders);

                Assert.True(teardown is null, $"round {round}: teardown threw {teardown}");
                Assert.True(unexpected is null, $"round {round}: a send threw {unexpected}");
                await conn.DisposeAsync();
            }
            finally
            {
                listener.Stop();
            }
        }
    }

    [Fact]
    public async Task A_send_with_no_link_is_a_NotConnectedException()
    {
        var conn = Replay(port: 1);
        // Still an InvalidOperationException, as it always was.
        var ex = await Assert.ThrowsAsync<NotConnectedException>(() => conn.SendCommandAsync("look"));
        Assert.IsAssignableFrom<InvalidOperationException>(ex);
        await conn.DisposeAsync();
        await Assert.ThrowsAsync<NotConnectedException>(() => conn.SendCommandAsync("look"));
    }

    // ── 6. a login reply that could not be read is not a refusal ─────────────

    [Fact]
    public void A_refused_login_is_not_retryable()
    {
        var ex = Assert.Throws<SgeAuthException>(
            () => SgeAuthClient.ParseLoginResponse("L\t\tPROBLEM 3"));
        Assert.False(ex.Retryable);
    }

    [Theory]
    [InlineData("L\tOK\tGAME=STORM\tGAMECODE=DR")]                       // cut before the host
    [InlineData("L\tOK\tGAMEHOST=dr.simutronics.net\tGAMEPORT=11024")]   // cut before the key
    [InlineData("L")]
    public void A_truncated_login_reply_is_retryable(string reply)
    {
        var ex = Assert.Throws<SgeAuthException>(() => SgeAuthClient.ParseLoginResponse(reply));
        Assert.True(ex.Retryable);
    }

    [Fact]
    public void An_unreadable_login_reply_does_not_echo_the_game_key()
    {
        // No GAMEPORT, so the parse fails, and the message is shown to the player.
        var ex = Assert.Throws<SgeAuthException>(
            () => SgeAuthClient.ParseLoginResponse("L\tOK\tKEY=s3cr3tkey\tGAMEHOST=dr.simutronics.net"));
        Assert.DoesNotContain("s3cr3tkey", ex.Message);
    }

    [Fact]
    public async Task A_truncated_login_reply_is_tried_again_and_a_refusal_is_not()
    {
        // The plaintext login server cuts the first L reply short, then answers
        // in full. The connect loop must come back for the second one.
        using var game = new Listener();
        await using var sge = new ScriptedSge(
            "L\tOK\tGAME=STORM\n",
            $"L\tOK\tGAME=STORM\tGAMEHOST=127.0.0.1\tGAMEPORT={game.Port}\tKEY=k\n");
        var conn = new GameConnection(Config(sge.Port, retries: 2),
            new SgeAuthClient(NullLogger<SgeAuthClient>.Instance), NullLogger<GameConnection>.Instance);
        await conn.ConnectAsync();
        Assert.Equal(2, sge.Logins);
        await conn.DisposeAsync();

        // A refusal stops at once, whatever the retry budget.
        await using var refusing = new ScriptedSge("L\t\tPROBLEM 3\n", "L\t\tPROBLEM 3\n");
        var refused = new GameConnection(Config(refusing.Port, retries: 2),
            new SgeAuthClient(NullLogger<SgeAuthClient>.Instance), NullLogger<GameConnection>.Instance);
        var ex = await Assert.ThrowsAsync<SgeAuthException>(() => refused.ConnectAsync());
        Assert.False(ex.Retryable);
        Assert.Equal(1, refusing.Logins);
        await refused.DisposeAsync();
    }

    [Fact]
    public async Task A_character_not_on_the_account_is_tried_once()
    {
        // public #663: the name will not appear by retrying, and each retry
        // would send the account and password to the login server again.
        await using var sge = new ScriptedSge("L\tOK\n", "L\tOK\n", "L\tOK\n");
        var cfg  = Config(sge.Port, retries: 3) with { CharacterName = "Nobody" };
        var conn = new GameConnection(cfg,
            new SgeAuthClient(NullLogger<SgeAuthClient>.Instance), NullLogger<GameConnection>.Instance);
        var ex = await Assert.ThrowsAsync<SgeAuthException>(() => conn.ConnectAsync());
        Assert.False(ex.Retryable);
        Assert.Contains("Character 'Nobody' not found", ex.Message);
        Assert.Contains("Tester", ex.Message);
        Assert.Equal(1, sge.Connections);
        await conn.DisposeAsync();
    }

    private static ConnectionConfig Config(int sgePort, int retries) => new()
    {
        Mode                 = ConnectionMode.DirectSGE,
        SgeHost              = "127.0.0.1",
        SgePort              = sgePort,
        UseTls               = false,
        AccountName          = "acct",
        AccountPassword      = "secret",
        CharacterName        = "Tester",
        GameCode             = "DR",
        MaxReconnectAttempts = retries,
        ReconnectDelayMs     = 10,
        ConnectTimeoutMs     = 10_000,
        ServerActivityTimeoutMs = 0,
    };

    /// <summary>A game-server stand-in that accepts and holds connections.</summary>
    private sealed class Listener : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _cts = new();
        public Listener()
        {
            _listener.Start();
            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var c = await _listener.AcceptTcpClientAsync(_cts.Token);
                        _cts.Token.Register(c.Dispose);
                    }
                }
                catch { }
            });
        }
        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public void Dispose() { _cts.Cancel(); _listener.Stop(); _cts.Dispose(); }
    }

    /// <summary>A plaintext eAccess stand-in. Each login (one connection) gets
    /// the next of <c>loginReplies</c> as its answer to <c>L</c>.</summary>
    private sealed class ScriptedSge : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _serving;
        private int _logins;

        public ScriptedSge(params string[] loginReplies)
        {
            _listener.Start();
            _serving = ServeAsync(loginReplies, _cts.Token);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public int Logins => Volatile.Read(ref _logins);
        public int Connections => Volatile.Read(ref _connections);
        private int _connections;

        private async Task ServeAsync(string[] loginReplies, CancellationToken ct)
        {
            try
            {
                foreach (var reply in loginReplies)
                {
                    using var client = await _listener.AcceptTcpClientAsync(ct);
                    Interlocked.Increment(ref _connections);
                    var s = client.GetStream();
                    async Task Say(string text) => await s.WriteAsync(Encoding.ASCII.GetBytes(text), ct);
                    bool done = false;
                    while (!done)
                    {
                        var line = await ReadLineAsync(s, ct);
                        if (line is null) break;
                        switch (line.Length > 0 ? line[0] : ' ')
                        {
                            case 'K':
                                var key = new byte[33];
                                Array.Fill(key, (byte)0x40);
                                key[32] = (byte)'\n';
                                await s.WriteAsync(key, ct);
                                break;
                            case 'A': await Say("A\tACCT\tKEY\tsessionkey\tTester\n"); break;
                            case 'M': await Say("M\tDR\tDragonRealms\n"); break;
                            case 'G': await Say("G\tDragonRealms\tNORMAL\t0\t\n"); break;
                            case 'C': await Say("C\t1\t1\t0\t0\tW_ACCT_000\tTester\n"); break;
                            case 'L':
                                Interlocked.Increment(ref _logins);
                                await Say(reply);
                                done = true;
                                break;
                        }
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
        }

        private static async Task<string?> ReadLineAsync(NetworkStream s, CancellationToken ct)
        {
            var sb  = new StringBuilder();
            var one = new byte[1];
            while (true)
            {
                var n = await s.ReadAsync(one, ct);
                if (n == 0) return sb.Length > 0 ? sb.ToString() : null;
                if (one[0] == (byte)'\n') return sb.ToString().TrimEnd('\r');
                sb.Append((char)one[0]);
            }
        }

        public async ValueTask DisposeAsync()
        {
            _cts.Cancel();
            _listener.Stop();
            try { await _serving; } catch { }
            _cts.Dispose();
        }
    }

    // ── 7. stopping Lich by a reused process id ──────────────────────────────

    [Fact]
    public void TryStop_leaves_a_process_alone_when_its_start_time_is_not_the_recorded_one()
    {
        // Stands in for an unrelated program that got Lich's old process id.
        using var proc = StartLongLivedProcess();
        Assert.NotNull(proc);
        try
        {
            var lichStarted = proc!.StartTime.ToUniversalTime() - TimeSpan.FromMinutes(10);

            var ok = LichLauncher.TryStop(proc.Id, lichStarted, out var message);

            Assert.True(ok);
            Assert.Contains("left alone", message);
            Assert.False(proc.HasExited);
        }
        finally
        {
            try { proc!.Kill(entireProcessTree: true); } catch { }
        }
    }

    [Fact]
    public void TryStop_kills_the_process_whose_start_time_matches()
    {
        using var proc = StartLongLivedProcess();
        Assert.NotNull(proc);

        var ok = LichLauncher.TryStop(proc!.Id, proc.StartTime.ToUniversalTime(), out var message);

        Assert.True(ok);
        Assert.Contains("stopped", message);
        proc.WaitForExit(5_000);
        Assert.True(proc.HasExited);
    }

    private static Process? StartLongLivedProcess()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return Process.Start(new ProcessStartInfo
            {
                FileName        = "cmd.exe",
                Arguments       = "/c ping -n 30 127.0.0.1 >nul",
                UseShellExecute = false,
                CreateNoWindow  = true,
            });

        return Process.Start(new ProcessStartInfo
        {
            FileName        = "/bin/sh",
            Arguments       = "-c \"sleep 30\"",
            UseShellExecute = false,
            CreateNoWindow  = true,
        });
    }
}
