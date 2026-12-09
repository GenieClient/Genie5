using System;
using System.IO;
using Genie.Core.Connection;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>The Lich hosts on other machines the player has agreed to send the
/// login to (<see cref="LichServerApprovals"/>).</summary>
public class LichServerApprovalsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "genie_lichapprove_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("localhost")]
    [InlineData("::1")]
    [InlineData("")]
    public void This_machine_needs_no_approval(string host) =>
        Assert.True(LichServerApprovals.In(_dir).IsApproved(host));

    [Fact]
    public void Another_machine_needs_one_and_keeps_it()
    {
        var approvals = LichServerApprovals.In(_dir);
        Assert.False(approvals.IsApproved("lichbox.lan"));

        Assert.True(approvals.Approve(" LichBox.LAN. "));

        // Another instance, as after a restart; case and a trailing dot don't matter.
        var again = LichServerApprovals.In(_dir);
        Assert.True(again.IsApproved("lichbox.lan"));
        Assert.True(again.IsApproved("LICHBOX.LAN"));
        Assert.False(again.IsApproved("192.0.2.10"));
        Assert.Equal(new[] { "lichbox.lan" }, File.ReadAllLines(Path.Combine(_dir, LichServerApprovals.FileName)));
    }

    [Fact]
    public void Approving_twice_writes_the_host_once()
    {
        var approvals = LichServerApprovals.In(_dir);
        approvals.Approve("192.0.2.10");
        approvals.Approve("192.0.2.10");
        approvals.Approve("192.0.2.9");
        Assert.Equal(new[] { "192.0.2.10", "192.0.2.9" }, File.ReadAllLines(Path.Combine(_dir, LichServerApprovals.FileName)));
    }

    [Fact]
    public void A_file_that_cannot_be_written_reports_it_and_approves_nothing()
    {
        // The Config "folder" is a file, so nothing can be written under it.
        Directory.CreateDirectory(_dir);
        var blocker = Path.Combine(_dir, "blocker");
        File.WriteAllText(blocker, "");
        var approvals = LichServerApprovals.In(blocker);

        Assert.False(approvals.Approve("lichbox.lan"));
        Assert.False(approvals.IsApproved("lichbox.lan"));
    }
}
