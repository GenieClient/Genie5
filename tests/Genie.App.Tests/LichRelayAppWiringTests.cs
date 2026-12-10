using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Genie.App;
using Genie.App.ViewModels;
using Genie.Core.Commanding;
using Genie.Core.Connection;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// The App-side wiring of the Lich relay mode (Genie 4's <c>#lc</c>): which mode
/// <c>#lc</c> / <c>#connect</c> pick, what happens to a Lich Genie started, the
/// startup <c>--mode=relay</c> flag, and the line a relay connect prints.
/// </summary>
// A MainWindowViewModel that builds its core (the first command or connect does
// it) points the shared highlight, preset and name engines (UserHighlights.Engine,
// DefaultHighlights.PresetEngine / NameEngine) at that core and does not put them
// back. Outside this collection that swapped an engine under a test that was
// using one, which failed now and then.
[Collection("highlight-statics")]
public class LichRelayAppWiringTests : IDisposable
{
    private readonly string _dir;
    private readonly MainWindowViewModel _vm;

    public LichRelayAppWiringTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_relay_app_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        _vm.Profiles.Add("Direct", "eaccess.play.net", 7900, "acct", "secret", isSimutronics: true,
                         gameCode: "DR", characterName: "Tester");
        _vm.Profiles.Add("NoPassword", "eaccess.play.net", 7900, "acct", "", isSimutronics: true,
                         gameCode: "DR", characterName: "Tester");
        _vm.Profiles.Add("Relay", "eaccess.play.net", 7900, "acct", "secret", isSimutronics: true,
                         gameCode: "DRX", characterName: "Tester", mode: ConnectionMode.LichRelay);
        _vm.Profiles.Add("Proxy", "127.0.0.1", 8000, "", "", gameCode: "DR", characterName: "Tester",
                         mode: ConnectionMode.LichProxy);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private ConnectionConfig Resolve(bool isLich, params string[] args)
    {
        var (cfg, _, error) = _vm.ResolveConnectRequest(new ConnectRequest(args, isLich));
        Assert.True(cfg is not null, error);
        return cfg!;
    }

    // ── #lc / #connect ──────────────────────────────────────────────────────

    [Fact]
    public void Lc_with_a_direct_profile_logs_in_and_relays()
    {
        var cfg = Resolve(isLich: true, "Direct");
        Assert.Equal(ConnectionMode.LichRelay, cfg.Mode);
        Assert.Equal("acct", cfg.AccountName);
        Assert.Equal("secret", cfg.AccountPassword);
    }

    [Fact]
    public void Lc_with_a_direct_profile_attaches_when_lichargs_log_Lich_in()
    {
        Resolve(isLich: true, "Direct");   // builds the core, which holds lichargs
        _vm.Core!.Config.SetSetting("lichargs", "--login {character} --dragonrealms --genie --headless {port}");

        Assert.Equal(ConnectionMode.LichProxy, Resolve(isLich: true, "Direct").Mode);
    }

    [Theory]
    [InlineData("NoPassword", true,  ConnectionMode.LichProxy)]   // nothing to log in with
    [InlineData("Proxy",      true,  ConnectionMode.LichProxy)]
    [InlineData("Relay",      true,  ConnectionMode.LichRelay)]
    [InlineData("Relay",      false, ConnectionMode.LichRelay)]   // #connect keeps a relay profile's mode
    [InlineData("Direct",     false, ConnectionMode.DirectSGE)]
    public void Other_profiles_keep_their_mode(string profile, bool isLich, ConnectionMode expected) =>
        Assert.Equal(expected, Resolve(isLich, profile).Mode);

    [Fact]
    public void Lc_with_credentials_relays_and_connect_logs_in_directly()
    {
        var lc = Resolve(isLich: true, "acct", "secret", "Tester", "DRF");
        Assert.Equal(ConnectionMode.LichRelay, lc.Mode);
        Assert.Equal("secret", lc.AccountPassword);
        Assert.Equal(11324, lc.ResolvedLichRelayPort);

        Assert.Equal(ConnectionMode.DirectSGE, Resolve(isLich: false, "acct", "secret", "Tester", "DR").Mode);
    }

    [Fact]
    public void An_unknown_profile_or_bad_arity_says_why()
    {
        var (cfg, _, error) = _vm.ResolveConnectRequest(new ConnectRequest(new[] { "Nobody" }, IsLich: true));
        Assert.Null(cfg);
        Assert.Contains("no profile named 'Nobody'", error);

        (cfg, _, error) = _vm.ResolveConnectRequest(new ConnectRequest(new[] { "a", "b" }, IsLich: true));
        Assert.Null(cfg);
        Assert.Contains("usage", error);
    }

    // ── A Lich Genie started ────────────────────────────────────────────────

    /// <summary>A process that stays up until stopped, standing in for Lich.</summary>
    private static Process StartStandIn()
    {
        var psi = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("powershell", "-NoProfile -Command Start-Sleep -Seconds 60")
            : new ProcessStartInfo("sleep", "60");
        psi.UseShellExecute = false;
        psi.CreateNoWindow  = true;
        return Process.Start(psi)!;
    }

    private void Own(Process p, string key)
    {
        var t = typeof(MainWindowViewModel);
        const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
        t.GetField("_ownedLichProcessId", f)!.SetValue(_vm, (int?)p.Id);
        t.GetField("_ownedLichLaunchKey", f)!.SetValue(_vm, key);
    }

    private int? OwnedPid() =>
        (int?)typeof(MainWindowViewModel).GetField("_ownedLichProcessId", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_vm);

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    [Fact]
    public void An_owned_relay_Lich_that_stopped_listening_is_replaced()
    {
        using var lich = StartStandIn();
        try
        {
            var plan = new LichLaunchPlan("127.0.0.1", FreePort(), "--genie --dragonrealms");
            Own(lich, MainWindowViewModel.OwnedLichLaunchKey("Tester", plan.Port));

            var action = _vm.PrepareOwnedLich(ConnectionMode.LichRelay, "Tester", plan, out _);

            Assert.Equal(OwnedLichAction.Replace, action);
            Assert.True(lich.WaitForExit(5000));
            Assert.Null(OwnedPid());
        }
        finally { if (!lich.HasExited) lich.Kill(); }
    }

    [Fact]
    public void An_owned_relay_Lich_still_waiting_is_used()
    {
        using var lich = StartStandIn();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var plan = new LichLaunchPlan("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "--genie --dragonrealms");
            Own(lich, MainWindowViewModel.OwnedLichLaunchKey("Tester", plan.Port));

            Assert.Equal(OwnedLichAction.Use, _vm.PrepareOwnedLich(ConnectionMode.LichRelay, "Tester", plan, out _));
            Assert.False(lich.HasExited);
            Assert.Equal(lich.Id, OwnedPid());
        }
        finally
        {
            listener.Stop();
            if (!lich.HasExited) lich.Kill();
        }
    }

    [Fact]
    public void An_owned_proxy_Lich_is_reattached_to()
    {
        using var lich = StartStandIn();
        try
        {
            var plan = new LichLaunchPlan("127.0.0.1", FreePort(), "--login Tester --headless 8000");
            Own(lich, MainWindowViewModel.OwnedLichLaunchKey("Tester", plan.Port));

            Assert.Equal(OwnedLichAction.Reattach, _vm.PrepareOwnedLich(ConnectionMode.LichProxy, "Tester", plan, out _));
            Assert.False(lich.HasExited);
        }
        finally { if (!lich.HasExited) lich.Kill(); }
    }

    [Fact]
    public void An_owned_Lich_for_another_character_is_stopped()
    {
        using var lich = StartStandIn();
        try
        {
            var plan = new LichLaunchPlan("127.0.0.1", FreePort(), "--genie --dragonrealms");
            Own(lich, MainWindowViewModel.OwnedLichLaunchKey("Someone", plan.Port));

            Assert.Equal(OwnedLichAction.Use, _vm.PrepareOwnedLich(ConnectionMode.LichRelay, "Tester", plan, out var key));
            Assert.True(lich.WaitForExit(5000));
            Assert.Equal(MainWindowViewModel.OwnedLichLaunchKey("Tester", plan.Port), key);
        }
        finally { if (!lich.HasExited) lich.Kill(); }
    }

    // ── --mode=relay at startup ─────────────────────────────────────────────

    [Theory]
    [InlineData("relay")]
    [InlineData("lichrelay")]
    [InlineData("genie4")]
    public void The_startup_flag_names_the_relay(string spelling) =>
        Assert.Equal(ConnectionMode.LichRelay, StartupOptions.Parse(new[] { $"--mode={spelling}" }).Mode);

    [Fact]
    public void Startup_relay_uses_a_direct_profile_and_takes_host_and_port_for_Lich()
    {
        var o = StartupOptions.Parse(new[] { "--profile=Direct", "--mode=relay", "--host=127.0.0.2", "--port=12000" });

        var (cfg, profile) = _vm.ResolveStartupConfig(o);

        Assert.Equal("Direct", profile?.Name);
        Assert.Equal(ConnectionMode.LichRelay, cfg!.Mode);
        Assert.Equal("secret", cfg.AccountPassword);
        Assert.Equal("127.0.0.2", cfg.LichRelayHost);
        Assert.Equal(12000, cfg.ResolvedLichRelayPort);
        Assert.Equal("eaccess.play.net", cfg.SgeHost);
    }

    [Fact]
    public void Startup_relay_without_a_profile_does_not_connect()
    {
        var (cfg, _) = _vm.ResolveStartupConfig(StartupOptions.Parse(new[] { "--mode=relay", "--host=127.0.0.1" }));

        Assert.Null(cfg);
        Assert.Contains("--mode=relay", _vm.ConnectionStatus);
    }

    [Fact]
    public void Startup_direct_on_a_relay_profile_logs_in_directly()
    {
        var (cfg, _) = _vm.ResolveStartupConfig(StartupOptions.Parse(new[] { "--profile=Relay", "--mode=direct" }));
        Assert.Equal(ConnectionMode.DirectSGE, cfg!.Mode);
    }

    // ── The connect line ────────────────────────────────────────────────────

    [Fact]
    public void A_relay_to_this_machine_names_the_endpoint()
    {
        var line = MainWindowViewModel.LichRelayConnectLine(
            new ConnectionConfig { Mode = ConnectionMode.LichRelay, GameCode = "DR" });
        Assert.Equal("[lich] logging in with Genie, then handing the game to Lich at 127.0.0.1:11024.", line);
    }

    [Fact]
    public void A_relay_to_another_machine_says_the_login_leaves_it_unencrypted()
    {
        var line = MainWindowViewModel.LichRelayConnectLine(
            new ConnectionConfig { Mode = ConnectionMode.LichRelay, GameCode = "DR", LichRelayHost = "192.0.2.10" });
        Assert.Contains("UNENCRYPTED to another machine", line);
        Assert.Contains("192.0.2.10:11024", line);
        Assert.Contains("#config lichserver 127.0.0.1", line);
    }
}
