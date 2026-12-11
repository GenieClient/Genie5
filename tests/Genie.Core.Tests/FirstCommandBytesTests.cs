using System;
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
/// The writer for game commands was made with <c>Encoding.UTF8</c>, which has a
/// byte order mark, so the first command of every connection went out as
/// EF BB BF and then the command. Genie 4 sends the command's bytes alone.
/// </summary>
public class FirstCommandBytesTests
{
    /// <summary>Connect to a local listener, send the commands, close, and hand
    /// back every byte the listener received.</summary>
    private static async Task<byte[]> ReceivedAsync(params string[] commands)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var conn = new GameConnection(
                new ConnectionConfig
                {
                    Mode          = ConnectionMode.DevReplay,
                    LichHeadlessHost = "127.0.0.1",
                    LichHeadlessPort = ((IPEndPoint)listener.LocalEndpoint).Port,
                },
                null!, NullLogger<GameConnection>.Instance);

            var accepting = listener.AcceptTcpClientAsync();
            await conn.ConnectAsync();
            using var game = await accepting;
            foreach (var command in commands) await conn.SendCommandAsync(command);
            await conn.DisposeAsync();   // closes the socket, so the read below ends

            using var received = new MemoryStream();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await game.GetStream().CopyToAsync(received, limit.Token);
            return received.ToArray();
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task The_first_command_goes_out_without_a_byte_order_mark()
        => Assert.Equal(Encoding.ASCII.GetBytes("look\r\n"), await ReceivedAsync("look"));

    [Fact]
    public async Task The_commands_after_it_follow_unchanged()
        => Assert.Equal(Encoding.ASCII.GetBytes("look\r\nflags\r\n"), await ReceivedAsync("look", "flags"));

    [Fact]
    public async Task A_character_outside_ASCII_is_still_sent_as_UTF8()
        => Assert.Equal(new byte[] { (byte)'s', (byte)'a', (byte)'y', (byte)' ', (byte)'c', (byte)'a', (byte)'f', 0xC3, 0xA9, 0x0D, 0x0A },
                        await ReceivedAsync("say café"));
}
