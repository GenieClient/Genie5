using System;
using System.IO;
using System.Text;
using Genie.Core.Connection;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// The hosts-file line lich-5 adds while it waits for a front end in Genie 4's
/// mode (<c>Lich.modify_hosts</c>: copy to <c>hosts.bak</c>, append
/// <c>"\r\n127.0.0.1\t\tdr.simutronics.net"</c>). A hard kill skips the
/// <c>at_exit</c> that puts the copy back; <see cref="LichHostsFile"/> does it,
/// and only for exactly that edit.
/// </summary>
public class LichHostsFileTests : IDisposable
{
    private const string Original = "127.0.0.1\tlocalhost\r\n::1\tlocalhost\r\n";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "genie_hosts_" + Guid.NewGuid().ToString("N"));
    private readonly string _hosts;

    public LichHostsFileTests()
    {
        Directory.CreateDirectory(_dir);
        _hosts = Path.Combine(_dir, "hosts");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private void LichEdited(string appended)
    {
        File.WriteAllText(_hosts + ".bak", Original);
        File.WriteAllText(_hosts, Original + appended);
    }

    [Theory]
    [InlineData("\r\n127.0.0.1\t\tdr.simutronics.net")]     // as written
    [InlineData("\r\r\n127.0.0.1\t\tdr.simutronics.net")]   // Ruby text mode on Windows
    [InlineData("\n127.0.0.1\t\tdr.simutronics.net\n")]
    public void Lichs_own_edit_is_put_back(string appended)
    {
        LichEdited(appended);

        Assert.True(LichHostsFile.TryRestoreLeftover(_hosts, out var message));
        Assert.Equal(Original, File.ReadAllText(_hosts));
        Assert.False(File.Exists(_hosts + ".bak"));
        Assert.Contains("restored", message);
    }

    [Fact]
    public void A_file_changed_otherwise_is_left_alone()
    {
        LichEdited("\r\n127.0.0.1\t\tdr.simutronics.net\r\n10.0.0.5\tnas\r\n");

        Assert.False(LichHostsFile.TryRestoreLeftover(_hosts, out var message));
        Assert.Equal("", message);
        Assert.Contains("nas", File.ReadAllText(_hosts));
        Assert.True(File.Exists(_hosts + ".bak"));
    }

    [Fact]
    public void Another_hosts_line_is_left_alone()
    {
        LichEdited("\r\n127.0.0.1\t\tstorm.gs4.game.play.net");
        Assert.False(LichHostsFile.TryRestoreLeftover(_hosts, out _));
        Assert.Contains("storm.gs4", File.ReadAllText(_hosts));
    }

    [Fact]
    public void Without_a_backup_nothing_happens()
    {
        File.WriteAllText(_hosts, Original + "\r\n127.0.0.1\t\tdr.simutronics.net");
        Assert.False(LichHostsFile.TryRestoreLeftover(_hosts, out var message));
        Assert.Equal("", message);
        Assert.Contains("dr.simutronics.net", File.ReadAllText(_hosts));
    }

    [Fact]
    public void An_already_restored_file_is_not_touched()
    {
        File.WriteAllText(_hosts + ".bak", Original);
        File.WriteAllText(_hosts, Original);
        Assert.False(LichHostsFile.TryRestoreLeftover(_hosts, out _));
        Assert.True(File.Exists(_hosts + ".bak"));
    }

    [Fact]
    public void A_missing_path_is_a_no_op()
    {
        Assert.False(LichHostsFile.TryRestoreLeftover(null, out var m1));
        Assert.False(LichHostsFile.TryRestoreLeftover(Path.Combine(_dir, "nope"), out var m2));
        Assert.Equal("", m1 + m2);
    }
}
