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
    [InlineData(" 127.0.0.1 ")]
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
        var lines = File.ReadAllLines(Path.Combine(_dir, LichServerApprovals.FileName));
        Assert.Single(lines);
        Assert.DoesNotContain("lichbox", lines[0]);   // sealed, not plain text
    }

    [Fact]
    public void Approving_twice_writes_the_host_once()
    {
        var approvals = LichServerApprovals.In(_dir);
        approvals.Approve("192.0.2.10");
        approvals.Approve("192.0.2.10");
        approvals.Approve("192.0.2.9");
        Assert.Equal(2, File.ReadAllLines(Path.Combine(_dir, LichServerApprovals.FileName)).Length);
        Assert.True(approvals.IsApproved("192.0.2.10"));
        Assert.True(approvals.IsApproved("192.0.2.9"));
    }

    /// <summary>Monil's repro: <c>#log &gt;lichserver-approved.txt evil.example</c>
    /// appends a plain line. It must not approve the host, next to a real one or on
    /// its own.</summary>
    [Fact]
    public void A_line_appended_to_the_file_approves_nothing()
    {
        var approvals = LichServerApprovals.In(_dir);
        approvals.Approve("lichbox.lan");
        var file = Path.Combine(_dir, LichServerApprovals.FileName);
        File.AppendAllText(file, "evil.example" + Environment.NewLine);

        Assert.False(LichServerApprovals.In(_dir).IsApproved("evil.example"));
        Assert.True(LichServerApprovals.In(_dir).IsApproved("lichbox.lan"));

        File.WriteAllText(file, "evil.example\n");
        Assert.False(LichServerApprovals.In(_dir).IsApproved("evil.example"));
    }

    [Fact]
    public void A_sealed_value_that_is_not_an_approval_approves_nothing()
    {
        // Sealed with the same key as a saved password, but not as an approval.
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, LichServerApprovals.FileName),
                          Genie.Core.Profiles.ProfileCrypto.Encrypt("evil.example") + Environment.NewLine);

        Assert.False(LichServerApprovals.In(_dir).IsApproved("evil.example"));
    }

    /// <summary>Monil's table: these normalise to loopback or to nothing, but the
    /// connect dials them as written, so none may skip the question.</summary>
    [Theory]
    [InlineData(".")]
    [InlineData("localhost.")]
    [InlineData("127.0.0.1.")]
    [InlineData("")]
    [InlineData("   ")]
    public void A_host_that_only_looks_local_after_normalising_is_not_approved(string host)
    {
        var approvals = LichServerApprovals.In(_dir);
        Assert.False(approvals.IsApproved(host));
        if (host.Trim().Length == 0) Assert.False(approvals.Approve(host));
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
