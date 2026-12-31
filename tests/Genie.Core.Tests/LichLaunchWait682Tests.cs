using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Genie.Core.Config;
using Genie.Core.Connection;
using Genie.Core.Runtime;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #682: Genie stopped a Lich that needed more than the 8-second
/// default to open its port, and a Lich that exited at once still used up the
/// whole wait. The default is now 15, the launcher never waits less, and it
/// stops waiting a few seconds after the launched process exits.
/// </summary>
public class LichLaunchWait682Tests
{
    [Fact]
    public void The_default_start_wait_is_fifteen_seconds()
    {
        var root = Path.Combine(Path.GetTempPath(), "gc_lich682cfg_" + Guid.NewGuid().ToString("N"));
        try
        {
            var lds = new LocalDirectoryService("GenieLich682", root);
            lds.UseExplicitRoot(root);
            Assert.Equal(15, new GenieConfig(lds).LichStartPause);
        }
        finally { try { Directory.Delete(root, true); } catch { /* best effort */ } }
        Assert.Equal(15, LichLauncher.MinStartPauseSeconds);
    }

    /// <summary>The dotnet host, run on a file that isn't an app: it prints an
    /// error and exits straight away, on every OS the tests run on.</summary>
    private static string? DotnetHost()
    {
        var root = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        var exe  = Path.Combine(root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        return File.Exists(exe) ? exe : null;
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    [Fact]
    public async Task A_Lich_that_exits_at_once_ends_the_wait_early_and_says_so()
    {
        var host = DotnetHost();
        if (host is null) return;   // no dotnet host beside the runtime: nothing to launch

        var dir = Path.Combine(Path.GetTempPath(), "gc_lich682_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var script = Path.Combine(dir, "lich.rbw");
            File.WriteAllText(script, "# not an app");

            var sw = Stopwatch.StartNew();
            var r = await LichLauncher.EnsureRunningAsync(
                "127.0.0.1", FreePort(), host, script, "", startPauseSeconds: 60);
            sw.Stop();

            Assert.Equal(LichLaunchOutcome.Failed, r.Outcome);
            Assert.Contains("exited", r.Message);
            Assert.Contains("before opening", r.Message);
            // Well under the 60-second limit: exit + the short grace.
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(LichLauncher.ExitGraceSeconds + 10),
                        $"waited {sw.Elapsed}");
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }
}
