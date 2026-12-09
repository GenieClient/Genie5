using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Genie.Core.Connection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Disconnecting while the server resets the socket. On Windows the pending
/// read can then fail with ConnectionReset instead of being cancelled, and that
/// failure used to escape <see cref="GameConnection.DisconnectAsync"/> (and so
/// <c>GenieCore.DisposeAsync</c>). It made a SpellTimer test fail on the
/// Windows CI leg about one run in five.
/// </summary>
public class GameConnectionShutdownTests
{
    [Fact]
    public async Task A_disconnect_while_the_server_resets_the_socket_does_not_throw()
    {
        // A race: each round is one chance for the reset to land while the read
        // is being cancelled. On Windows without the fix, a run of 1000 rounds
        // failed about one time in three (3 of 10 runs); with it, 0 of 10. On
        // Linux the read is cancelled cleanly and this passes either way.
        for (int round = 0; round < 1000; round++)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            try
            {
                var conn = new GameConnection(
                    new ConnectionConfig
                    {
                        Mode = ConnectionMode.DevReplay,
                        LichHeadlessHost = "127.0.0.1",
                        LichHeadlessPort = port,
                        MaxReconnectAttempts = 0,
                    },
                    new SgeAuthClient(NullLogger<SgeAuthClient>.Instance),
                    NullLogger<GameConnection>.Instance);

                var accept = listener.AcceptTcpClientAsync();
                await conn.ConnectAsync();
                using var server = await accept;
                await server.GetStream().WriteAsync(Encoding.ASCII.GetBytes("<prompt>&gt;</prompt>\n"));

                // Start the disconnect, then reset the socket (a close with
                // linger 0 sends a reset rather than a FIN) while the cancelled
                // read is still unwinding.
                server.Client.LingerState = new LingerOption(true, 0);
                var disconnect = conn.DisconnectAsync();
                server.Client.Close();

                var ex = await Record.ExceptionAsync(() => disconnect);
                Assert.True(ex is null, $"round {round}: {ex}");
                await conn.DisposeAsync();
            }
            finally
            {
                listener.Stop();
            }
        }
    }
}
