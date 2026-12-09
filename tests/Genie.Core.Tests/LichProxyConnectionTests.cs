using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Genie.Core.Connection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// A <see cref="ConnectionMode.LichProxy"/> connect logs in through SGE like a
/// direct one and sends the game key and FE line to the Lich port instead of
/// the game. Lich (in Genie 4's mode) reads exactly those two lines and then
/// sends its own handshake to the game.
/// </summary>
public class LichProxyConnectionTests
{
    private const string GameKey = "relaykey0123456789";

    /// <summary>A plaintext eAccess (7900) stand-in: answers K, A, M, G, C and L
    /// the way <see cref="SgeAuthClient"/> expects, handing out
    /// <see cref="GameKey"/> for <paramref name="gameHost"/>:<paramref name="gamePort"/>.</summary>
    private sealed class FakeSge : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _serving;
        private int _connections;

        public FakeSge(string gameHost, int gamePort)
        {
            _listener.Start();
            _serving = ServeAsync(gameHost, gamePort, _cts.Token);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public int Connections => Volatile.Read(ref _connections);
        public List<string> Requests { get; } = new();

        private async Task ServeAsync(string gameHost, int gamePort, CancellationToken ct)
        {
            try
            {
                using var client = await _listener.AcceptTcpClientAsync(ct);
                Interlocked.Increment(ref _connections);
                var s = client.GetStream();
                async Task Say(string text) => await s.WriteAsync(Encoding.ASCII.GetBytes(text), ct);

                while (!ct.IsCancellationRequested)
                {
                    var line = await ReadLineAsync(s, ct);
                    if (line is null) return;
                    lock (Requests) Requests.Add(line.Length > 0 ? line[..1] : line);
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
                            await Say($"L\tOK\tGAME=STORM\tGAMECODE=DR\tGAMEHOST={gameHost}\tGAMEPORT={gamePort}\tKEY={GameKey}\n");
                            return;
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
        }

        public async ValueTask DisposeAsync()
        {
            _cts.Cancel();
            _listener.Stop();
            try { await _serving; } catch { }
            _cts.Dispose();
        }
    }

    /// <summary>Stands in for Lich (or the game): takes one client and records
    /// the first two lines it sends.</summary>
    private sealed class FirstLines : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _cts = new();
        private readonly TaskCompletionSource<(string Key, string Fe)> _lines =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Task _serving;

        public FirstLines()
        {
            _listener.Start();
            _serving = ServeAsync(_cts.Token);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public Task<(string Key, string Fe)> Lines => _lines.Task;

        private async Task ServeAsync(CancellationToken ct)
        {
            try
            {
                using var client = await _listener.AcceptTcpClientAsync(ct);
                var s = client.GetStream();
                var key = await ReadLineAsync(s, ct) ?? "";
                var fe  = await ReadLineAsync(s, ct) ?? "";
                _lines.TrySetResult((key, fe));
                // Hold the link open until the test is done with it.
                await Task.Delay(Timeout.Infinite, ct);
            }
            catch (Exception ex) { _lines.TrySetException(ex); }
        }

        public async ValueTask DisposeAsync()
        {
            _cts.Cancel();
            _listener.Stop();
            try { await _serving; } catch { }
            _cts.Dispose();
        }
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

    private static ConnectionConfig Config(ConnectionMode mode, int sgePort, int lichPort) => new()
    {
        Mode                 = mode,
        SgeHost              = "127.0.0.1",
        SgePort              = sgePort,
        UseTls               = false,
        AccountName          = "acct",
        AccountPassword      = "secret",
        CharacterName        = "Tester",
        GameCode             = "DR",
        LichHeadlessHost        = "127.0.0.1",
        LichServerPort        = lichPort,
        MaxReconnectAttempts = 0,
        ConnectTimeoutMs     = 10_000,
    };

    private static GameConnection Connection(ConnectionConfig cfg) =>
        new(cfg, new SgeAuthClient(NullLogger<SgeAuthClient>.Instance), NullLogger<GameConnection>.Instance);

    [Fact]
    public async Task The_key_and_FE_line_go_to_Lich_and_not_to_the_game()
    {
        await using var game = new FirstLines();   // must never be dialled
        await using var lich = new FirstLines();
        await using var sge  = new FakeSge("127.0.0.1", game.Port);

        var conn = Connection(Config(ConnectionMode.LichProxy, sge.Port, lich.Port));
        await conn.ConnectAsync();
        try
        {
            var (key, fe) = await lich.Lines.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(GameKey, key);
            Assert.StartsWith("FE:GENIE ", fe);
            Assert.Contains("/XML", fe);

            Assert.False(game.Lines.IsCompleted);
            Assert.Equal("127.0.0.1", conn.ResolvedGameHost);
            Assert.Equal(lich.Port, conn.ResolvedGamePort);
            lock (sge.Requests) Assert.Equal(new[] { "K", "A", "M", "G", "C", "L" }, sge.Requests);
        }
        finally
        {
            await conn.DisconnectAsync();
        }
    }

    [Fact]
    public async Task A_direct_login_still_goes_to_the_game()
    {
        await using var game = new FirstLines();
        await using var sge  = new FakeSge("127.0.0.1", game.Port);

        var conn = Connection(Config(ConnectionMode.DirectSGE, sge.Port, lichPort: 0));
        await conn.ConnectAsync();
        try
        {
            var (key, _) = await game.Lines.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(GameKey, key);
            Assert.Equal(game.Port, conn.ResolvedGamePort);
        }
        finally
        {
            await conn.DisconnectAsync();
        }
    }

    [Fact]
    public async Task Without_a_listening_Lich_no_login_is_spent()
    {
        // A port that was just free: nothing listens on it.
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var deadPort = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        await using var sge = new FakeSge("127.0.0.1", 1);
        var conn = Connection(Config(ConnectionMode.LichProxy, sge.Port, deadPort));

        var ex = await Assert.ThrowsAsync<SgeAuthException>(() => conn.ConnectAsync());
        Assert.Contains($"isn't listening on 127.0.0.1:{deadPort}", ex.Message);
        Assert.Contains("--genie --dragonrealms", ex.Message);
        await Task.Delay(100);
        Assert.Equal(0, sge.Connections);
    }

    [Fact]
    public async Task Wizard_mode_is_refused_through_Lich()
    {
        await using var lich = new FirstLines();
        await using var sge  = new FakeSge("127.0.0.1", 1);
        var cfg = Config(ConnectionMode.LichProxy, sge.Port, lich.Port) with { ClientMode = GameClientMode.Wizard };

        var ex = await Assert.ThrowsAsync<SgeAuthException>(() => Connection(cfg).ConnectAsync());
        Assert.Contains("Wizard", ex.Message);
        Assert.Equal(0, sge.Connections);
    }
}
