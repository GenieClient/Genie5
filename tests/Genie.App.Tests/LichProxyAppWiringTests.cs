using System;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading.Tasks;
using Genie.App;
using Genie.App.ViewModels;
using Genie.Core.Commanding;
using Genie.Core.Connection;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// The App-side wiring of the Lich proxy mode (Genie 4's <c>#lc</c>): which mode
/// <c>#lc</c> / <c>#connect</c> pick, what happens to a Lich Genie started, the
/// startup <c>--mode=genie4</c> flag, and the line a Lich proxy connect prints.
/// </summary>
// A MainWindowViewModel that builds its core (the first command or connect does
// it) points the shared highlight, preset and name engines (UserHighlights.Engine,
// DefaultHighlights.PresetEngine / NameEngine) at that core and does not put them
// back. Outside this collection that swapped an engine under a test that was
// using one, which failed now and then.
[Collection("highlight-statics")]
public class LichProxyAppWiringTests : IDisposable
{
    private readonly string _dir;
    private readonly MainWindowViewModel _vm;

    public LichProxyAppWiringTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_relay_app_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        _vm.Profiles.Add("Direct", "eaccess.play.net", 7900, "acct", "secret", isSimutronics: true,
                         gameCode: "DR", characterName: "Tester");
        _vm.Profiles.Add("NoPassword", "eaccess.play.net", 7900, "acct", "", isSimutronics: true,
                         gameCode: "DR", characterName: "Tester");
        _vm.Profiles.Add("LichProxy", "eaccess.play.net", 7900, "acct", "secret", isSimutronics: true,
                         gameCode: "DRX", characterName: "Tester", mode: ConnectionMode.LichProxy);
        _vm.Profiles.Add("Headless", "127.0.0.1", 8000, "", "", gameCode: "DR", characterName: "Tester",
                         mode: ConnectionMode.LichHeadless);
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
    public void Lc_with_a_direct_profile_logs_in_through_the_proxy()
    {
        var cfg = Resolve(isLich: true, "Direct");
        Assert.Equal(ConnectionMode.LichProxy, cfg.Mode);
        Assert.Equal("acct", cfg.AccountName);
        Assert.Equal("secret", cfg.AccountPassword);
    }

    [Fact]
    public void Lc_with_a_direct_profile_attaches_when_lichargs_log_Lich_in()
    {
        Resolve(isLich: true, "Direct");   // builds the core, which holds lichargs
        _vm.Core!.Config.SetSetting("lichargs", "--login {character} --dragonrealms --genie --headless {port}");

        Assert.Equal(ConnectionMode.LichHeadless, Resolve(isLich: true, "Direct").Mode);
    }

    [Theory]
    [InlineData("NoPassword", true,  ConnectionMode.LichHeadless)]   // nothing to log in with
    [InlineData("Headless",      true,  ConnectionMode.LichHeadless)]
    [InlineData("LichProxy",      true,  ConnectionMode.LichProxy)]
    [InlineData("LichProxy",      false, ConnectionMode.LichProxy)]   // #connect keeps a Lich proxy profile's mode
    [InlineData("Direct",     false, ConnectionMode.DirectSGE)]
    public void Other_profiles_keep_their_mode(string profile, bool isLich, ConnectionMode expected) =>
        Assert.Equal(expected, Resolve(isLich, profile).Mode);

    [Fact]
    public void Lc_with_credentials_goes_through_the_proxy_and_connect_logs_in_directly()
    {
        var lc = Resolve(isLich: true, "acct", "secret", "Tester", "DRF");
        Assert.Equal(ConnectionMode.LichProxy, lc.Mode);
        Assert.Equal("secret", lc.AccountPassword);
        Assert.Equal(11324, lc.ResolvedLichServerPort);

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

    // ── A plan made while Genie's own Lich listened (second review on #552) ─

    private static bool Listening(string host, int port) => true;

    [Fact]
    public void Switching_character_plans_the_new_Lich_proxy_with_its_flags()
    {
        // Character A's Lich proxy, started by Genie, is still listening (its
        // login failed). Connecting character B stops it, so the new launch
        // needs --genie and the instance flag, not the attach plan's bare args.
        using var lich = StartStandIn();
        try
        {
            Own(lich, MainWindowViewModel.OwnedLichLaunchKey("A", 11024));
            var cfg = new ConnectionConfig { Mode = ConnectionMode.LichProxy, GameCode = "DR", CharacterName = "B" };

            var action = _vm.PlanLichLaunch(cfg, "", out var plan, out var key, out var error, isListening: Listening);

            Assert.Equal(OwnedLichAction.Use, action);
            Assert.Equal(new LichLaunchPlan("127.0.0.1", 11024, "--genie --dragonrealms"), plan);
            Assert.Equal(MainWindowViewModel.OwnedLichLaunchKey("B", 11024), key);
            Assert.True(lich.WaitForExit(5000));
            Assert.Null(OwnedPid());
            Assert.Equal("", error);
        }
        finally { if (!lich.HasExited) lich.Kill(); }
    }

    [Fact]
    public void Switching_character_to_a_headless_Lich_with_lichargs_that_cannot_launch_it_says_so()
    {
        using var lich = StartStandIn();
        try
        {
            var port = FreePort();
            Own(lich, MainWindowViewModel.OwnedLichLaunchKey("A", port));
            var cfg = new ConnectionConfig
            {
                Mode = ConnectionMode.LichHeadless, LichHeadlessHost = "127.0.0.1", LichHeadlessPort = port, CharacterName = "B",
            };

            var action = _vm.PlanLichLaunch(cfg, "--genie --dragonrealms", out _, out _, out var error, isListening: Listening);

            Assert.Null(action);
            Assert.Contains("don't make Lich log in", error);
        }
        finally { if (!lich.HasExited) lich.Kill(); }
    }

    [Fact]
    public void Stopping_Genies_Lich_on_another_port_keeps_the_attach_plan()
    {
        // Mahtra's case on #552: Genie's Lich proxy for A is still up on 11024;
        // the player starts --login B --headless 8000 by hand and connects B's
        // headless profile, with lichargs set for the Lich proxy. Stopping A's
        // Lich changes nothing on B's port, so B's Lich is attached to.
        using var lich = StartStandIn();
        try
        {
            var port = FreePort();
            Own(lich, MainWindowViewModel.OwnedLichLaunchKey("A", 11024));
            var cfg = new ConnectionConfig
            {
                Mode = ConnectionMode.LichHeadless, LichHeadlessHost = "127.0.0.1", LichHeadlessPort = port, CharacterName = "B",
            };

            var action = _vm.PlanLichLaunch(cfg, "--genie --dragonrealms", out var plan, out _, out var error, isListening: Listening);

            Assert.Equal(OwnedLichAction.Use, action);
            Assert.Equal(new LichLaunchPlan("127.0.0.1", port, "--genie --dragonrealms"), plan);
            Assert.Equal("", error);
            Assert.True(lich.WaitForExit(5000));   // A's Lich is still stopped: another character
        }
        finally { if (!lich.HasExited) lich.Kill(); }
    }

    [Fact]
    public void OwnedLichLaunchPort_reads_the_key()
    {
        Assert.Equal(11024, MainWindowViewModel.OwnedLichLaunchPort(MainWindowViewModel.OwnedLichLaunchKey("A", 11024)));
        Assert.Null(MainWindowViewModel.OwnedLichLaunchPort(null));
        Assert.Null(MainWindowViewModel.OwnedLichLaunchPort("no port"));
    }

    [Fact]
    public void The_same_character_keeps_the_attach_plan()
    {
        using var lich = StartStandIn();
        try
        {
            var port = FreePort();
            Own(lich, MainWindowViewModel.OwnedLichLaunchKey("B", port));
            var cfg = new ConnectionConfig
            {
                Mode = ConnectionMode.LichHeadless, LichHeadlessHost = "127.0.0.1", LichHeadlessPort = port, CharacterName = "B",
            };

            var action = _vm.PlanLichLaunch(cfg, "", out var plan, out _, out var error, isListening: Listening);

            Assert.Equal(OwnedLichAction.Reattach, action);
            Assert.Equal(new LichLaunchPlan("127.0.0.1", port, ""), plan);
            Assert.False(lich.HasExited);
        }
        finally { if (!lich.HasExited) lich.Kill(); }
    }

    [Fact]
    public void An_owned_Lich_proxy_that_stopped_listening_is_replaced()
    {
        using var lich = StartStandIn();
        try
        {
            var plan = new LichLaunchPlan("127.0.0.1", FreePort(), "--genie --dragonrealms");
            Own(lich, MainWindowViewModel.OwnedLichLaunchKey("Tester", plan.Port));

            var action = _vm.PrepareOwnedLich(ConnectionMode.LichProxy, "Tester", plan, out _);

            Assert.Equal(OwnedLichAction.Replace, action);
            Assert.True(lich.WaitForExit(5000));
            Assert.Null(OwnedPid());
        }
        finally { if (!lich.HasExited) lich.Kill(); }
    }

    [Fact]
    public void An_owned_Lich_proxy_still_waiting_is_used()
    {
        using var lich = StartStandIn();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var plan = new LichLaunchPlan("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, "--genie --dragonrealms");
            Own(lich, MainWindowViewModel.OwnedLichLaunchKey("Tester", plan.Port));

            Assert.Equal(OwnedLichAction.Use, _vm.PrepareOwnedLich(ConnectionMode.LichProxy, "Tester", plan, out _));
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
    public void An_owned_headless_Lich_is_reattached_to()
    {
        using var lich = StartStandIn();
        try
        {
            var plan = new LichLaunchPlan("127.0.0.1", FreePort(), "--login Tester --headless 8000");
            Own(lich, MainWindowViewModel.OwnedLichLaunchKey("Tester", plan.Port));

            Assert.Equal(OwnedLichAction.Reattach, _vm.PrepareOwnedLich(ConnectionMode.LichHeadless, "Tester", plan, out _));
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

            Assert.Equal(OwnedLichAction.Use, _vm.PrepareOwnedLich(ConnectionMode.LichProxy, "Tester", plan, out var key));
            Assert.True(lich.WaitForExit(5000));
            Assert.Equal(MainWindowViewModel.OwnedLichLaunchKey("Tester", plan.Port), key);
        }
        finally { if (!lich.HasExited) lich.Kill(); }
    }

    // ── --mode=proxy / genie4 at startup ────────────────────────────────────

    /// <summary>--mode=proxy / lichproxy now mean the Lich proxy, as Lich uses the
    /// word. Before the rename they attached to a headless Lich, so a shortcut
    /// that still names a port a Lich proxy doesn't listen on is refused: Monil's
    /// case, a Direct profile with a password and --port=8000, would otherwise
    /// log in and send the game key into a headless Lich's client.</summary>
    [Theory]
    [InlineData("proxy")]
    [InlineData("lichproxy")]
    [InlineData("Proxy")]
    public void Startup_mode_proxy_with_a_headless_port_is_refused(string spelling)
    {
        var o = StartupOptions.Parse(new[] { "--profile=Direct", $"--mode={spelling}", "--port=8000" });

        Assert.Equal(ConnectionMode.LichProxy, o.Mode);
        Assert.True(o.ModeChangedMeaning);
        var (cfg, _) = _vm.ResolveStartupConfig(o);

        Assert.Null(cfg);
        Assert.Contains($"not connecting. --mode={spelling} is the Lich proxy", _vm.ConnectionStatus);
        Assert.Contains("--port is 8000", _vm.ConnectionStatus);
        Assert.Contains("--mode=headless", _vm.ConnectionStatus);
        Assert.Contains("--mode=genie4", _vm.ConnectionStatus);
    }

    [Theory]
    [InlineData("--mode=proxy")]
    [InlineData("--mode=proxy", "--port=11024")]    // the instance's game port
    [InlineData("--mode=lichproxy", "--host=127.0.0.1")]
    [InlineData("--mode=genie4", "--port=8000")]    // the unambiguous spelling takes any port
    public void Startup_mode_proxy_is_the_Lich_proxy(params string[] flags)
    {
        var (cfg, _) = _vm.ResolveStartupConfig(StartupOptions.Parse(new[] { "--profile=Direct" }.Concat(flags).ToArray()));

        Assert.Equal(ConnectionMode.LichProxy, cfg!.Mode);
        Assert.Equal("secret", cfg.AccountPassword);
    }

    /// <summary>Hand test on #552: the message only reached the title bar. A
    /// shortcut that didn't connect says why in the game window too, for every
    /// startup refusal.</summary>
    [Theory]
    [InlineData(new[] { "--profile=Direct", "--mode=proxy", "--port=8000" }, "not connecting. --mode=proxy is the Lich proxy")]
    [InlineData(new[] { "--mode=lichproxy", "--host=127.0.0.1" }, "--mode=lichproxy is the Lich proxy, which logs in with Genie")]
    [InlineData(new[] { "--profile=Nobody" }, "Startup: no profile named 'Nobody'")]
    [InlineData(new[] { "--mode=genie4", "--host=127.0.0.1" }, "--mode=genie4 is the Lich proxy")]
    public async Task A_startup_refusal_shows_in_the_game_window(string[] args, string text)
    {
        var dir = Path.Combine(_dir, "startup-refusal");
        Directory.CreateDirectory(dir);
        var vm = new MainWindowViewModel(startup: StartupOptions.Parse(args), dataDirectoryOverride: dir);
        vm.Profiles.Add("Direct", "eaccess.play.net", 7900, "acct", "secret", isSimutronics: true,
                        gameCode: "DR", characterName: "Tester");

        await vm.RunStartupConnectAsync();

        Assert.Contains(vm.GameText.Lines, l => l.Text.Contains(text));
        Assert.Contains(text, vm.ConnectionStatus);
        Assert.Null(vm.ConnectedProfile);
        if (vm.Core is { } core) await core.DisposeAsync();
    }

    [Fact]
    public void Startup_mode_proxy_without_a_profile_is_refused_too()
    {
        var (cfg, _) = _vm.ResolveStartupConfig(StartupOptions.Parse(new[] { "--mode=proxy", "--host=127.0.0.1", "--port=8000" }));

        Assert.Null(cfg);
        Assert.Contains("--mode=proxy is the Lich proxy, which logs in with Genie", _vm.ConnectionStatus);
        Assert.Contains("--mode=headless", _vm.ConnectionStatus);
    }

    [Theory]
    [InlineData("relay")]
    [InlineData("lichrelay")]
    [InlineData("genie4")]
    public void The_startup_flag_names_the_Lich_proxy(string spelling) =>
        Assert.Equal(ConnectionMode.LichProxy, StartupOptions.Parse(new[] { $"--mode={spelling}" }).Mode);

    [Fact]
    public void Startup_proxy_uses_a_direct_profile_and_takes_host_and_port_for_Lich()
    {
        var o = StartupOptions.Parse(new[] { "--profile=Direct", "--mode=genie4", "--host=127.0.0.2", "--port=12000" });

        var (cfg, profile) = _vm.ResolveStartupConfig(o);

        Assert.Equal("Direct", profile?.Name);
        Assert.Equal(ConnectionMode.LichProxy, cfg!.Mode);
        Assert.Equal("secret", cfg.AccountPassword);
        Assert.Equal("127.0.0.2", cfg.LichServerHost);
        Assert.Equal(12000, cfg.ResolvedLichServerPort);
        Assert.Equal("eaccess.play.net", cfg.SgeHost);
    }

    [Fact]
    public void Startup_proxy_without_a_profile_does_not_connect()
    {
        var (cfg, _) = _vm.ResolveStartupConfig(StartupOptions.Parse(new[] { "--mode=genie4", "--host=127.0.0.1" }));

        Assert.Null(cfg);
        Assert.Contains("--mode=genie4", _vm.ConnectionStatus);
    }

    [Fact]
    public void Startup_proxy_profile_without_a_password_names_the_profile()
    {
        _vm.Profiles.Add("LichProxyNoPassword", "eaccess.play.net", 7900, "acct", "", isSimutronics: true,
                         gameCode: "DR", characterName: "Tester", mode: ConnectionMode.LichProxy);

        var (cfg, _) = _vm.ResolveStartupConfig(StartupOptions.Parse(new[] { "--profile=LichProxyNoPassword" }));

        Assert.Null(cfg);
        Assert.Contains("profile 'LichProxyNoPassword'", _vm.ConnectionStatus);
        Assert.Contains("saved password", _vm.ConnectionStatus);
        Assert.DoesNotContain("--mode=genie4", _vm.ConnectionStatus);
    }

    [Fact]
    public void Startup_proxy_with_an_unknown_profile_says_so()
    {
        var (cfg, _) = _vm.ResolveStartupConfig(StartupOptions.Parse(new[] { "--profile=Nobody", "--mode=genie4", "--host=127.0.0.1" }));

        Assert.Null(cfg);
        Assert.Equal("Startup: no profile named 'Nobody'", _vm.ConnectionStatus);
    }

    [Fact]
    public void Startup_host_127_0_0_1_wins_over_a_remote_lichserver()
    {
        Resolve(isLich: true, "Direct");   // builds the core
        _vm.Core!.Config.SetSetting("lichserver", "192.0.2.10");

        var (cfg, _) = _vm.ResolveStartupConfig(
            StartupOptions.Parse(new[] { "--profile=Direct", "--mode=genie4", "--host=127.0.0.1" }));
        var filled = _vm.Core.WithLichSettings(cfg!);

        Assert.Equal("127.0.0.1", filled.ResolvedLichServerHost);

        // Without --host the setting applies.
        (cfg, _) = _vm.ResolveStartupConfig(StartupOptions.Parse(new[] { "--profile=Direct", "--mode=genie4" }));
        Assert.Equal("192.0.2.10", _vm.Core.WithLichSettings(cfg!).ResolvedLichServerHost);
    }

    [Fact]
    public void Startup_direct_on_a_Lich_proxy_profile_logs_in_directly()
    {
        var (cfg, _) = _vm.ResolveStartupConfig(StartupOptions.Parse(new[] { "--profile=LichProxy", "--mode=direct" }));
        Assert.Equal(ConnectionMode.DirectSGE, cfg!.Mode);
    }

    // ── A lichserver on another machine ─────────────────────────────────────

    private static ConnectionConfig ProxyTo(string host) =>
        new() { Mode = ConnectionMode.LichProxy, GameCode = "DR", LichServerHost = host };

    private bool LastLineSays(string text) =>
        _vm.GameText.Lines.Count > 0 && _vm.GameText.Lines.Last().Text.Contains(text);

    [Fact]
    public async Task A_proxy_to_this_machine_is_never_asked_about()
    {
        Resolve(isLich: true, "Direct");
        var asked = 0;
        using var _ = _vm.ConfirmRemoteLichServer.RegisterHandler(ctx => { asked++; ctx.SetOutput(false); });

        Assert.True(await _vm.ApproveLichServerAsync(ProxyTo("127.0.0.1")));
        Assert.True(await _vm.ApproveLichServerAsync(ProxyTo("localhost")));
        Assert.True(await _vm.ApproveLichServerAsync(ProxyTo("")));
        // Another mode with a remote lichserver too, so only the mode check passes it.
        Assert.True(await _vm.ApproveLichServerAsync(new ConnectionConfig
            { Mode = ConnectionMode.LichHeadless, LichHeadlessHost = "192.0.2.10", LichServerHost = "192.0.2.10" }));
        Assert.True(await _vm.ApproveLichServerAsync(new ConnectionConfig
            { Mode = ConnectionMode.DirectSGE, LichServerHost = "192.0.2.10" }));
        Assert.Equal(0, asked);
    }

    [Fact]
    public async Task Only_one_question_is_open_at_a_time()
    {
        Resolve(isLich: true, "Direct");
        var answer = new TaskCompletionSource<bool>();
        var asked = 0;
        using var _ = _vm.ConfirmRemoteLichServer.RegisterHandler(async ctx => { asked++; ctx.SetOutput(await answer.Task); });

        var first = _vm.ApproveLichServerAsync(ProxyTo("192.0.2.10"));
        // A second connect while the first question is open (#lc in a loop) is refused, not asked.
        var second = _vm.ApproveLichServerAsync(ProxyTo("192.0.2.11"));
        Assert.Same(second, await Task.WhenAny(second, Task.Delay(5000)));   // answered at once, not queued
        Assert.False(await second);
        Assert.True(LastLineSays("not connecting: lichserver is another machine (192.0.2.11)"));
        Assert.Equal(1, asked);

        answer.SetResult(true);
        Assert.True(await first);
        // Closed again, so the next connect asks.
        var next = new TaskCompletionSource<bool>(); next.SetResult(false);
        answer = next;
        Assert.False(await _vm.ApproveLichServerAsync(ProxyTo("192.0.2.12")));
        Assert.Equal(2, asked);
    }

    [Fact]
    public async Task A_yes_that_cannot_be_saved_says_so_and_still_connects()
    {
        Resolve(isLich: true, "Direct");
        // A folder where the approvals file should be: writing it fails.
        Directory.CreateDirectory(Path.Combine(_vm.Core!.Config.ConfigDir, LichServerApprovals.FileName));
        var asked = 0;
        using var _ = _vm.ConfirmRemoteLichServer.RegisterHandler(ctx => { asked++; ctx.SetOutput(true); });

        Assert.True(await _vm.ApproveLichServerAsync(ProxyTo("192.0.2.10")));
        Assert.True(LastLineSays("couldn't save the approval for 192.0.2.10; Genie will ask again after it restarts."));

        // The connect it was given for checks again (ReplaceSessionAsync, then
        // ConnectAsync): remembered for this run, so not asked twice.
        Assert.True(await _vm.ApproveLichServerAsync(ProxyTo("192.0.2.10")));
        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task A_refused_connect_request_is_asked_before_the_session_is_replaced()
    {
        Resolve(isLich: true, "Direct");
        _vm.Core!.Config.SetSetting("lichserver", "192.0.2.10");
        var manualDisconnect = typeof(MainWindowViewModel).GetField("_manualDisconnect", BindingFlags.Instance | BindingFlags.NonPublic)!;
        manualDisconnect.SetValue(_vm, false);

        // #lc Direct, nobody to answer: refused before ReplaceSessionAsync touches the session.
        await _vm.HandleConnectRequest(new ConnectRequest(new[] { "Direct" }, IsLich: true));

        Assert.Contains(_vm.GameText.Lines, l => l.Text.Contains("not connecting: lichserver is another machine (192.0.2.10)"));
        Assert.False((bool)manualDisconnect.GetValue(_vm)!);   // the replace never started
        Assert.Null(_vm.ConnectedProfile);
    }

    [Fact]
    public async Task A_yes_goes_on_to_connect()
    {
        var dir = Path.Combine(_dir, "yes");
        Directory.CreateDirectory(dir);
        var vm = new MainWindowViewModel(
            startup: StartupOptions.Parse(new[] { "--profile=Local", "--mode=genie4", "--host=192.0.2.10" }),
            dataDirectoryOverride: dir);
        // SGE on a closed local port, so the login fails at once and nothing leaves the machine.
        vm.Profiles.Add("Local", "127.0.0.1", FreePort(), "acct", "secret", isSimutronics: true,
                        gameCode: "DR", characterName: "Tester");
        using var _ = vm.ConfirmRemoteLichServer.RegisterHandler(ctx => ctx.SetOutput(true));

        var run = vm.RunStartupConnectAsync();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !vm.GameText.Lines.Any(l => l.Text.Contains("UNENCRYPTED to another machine")))
            await Task.Delay(20);

        // Past the question: the connect line for that machine, so the connect went ahead.
        Assert.Contains(vm.GameText.Lines, l => l.Text.Contains("UNENCRYPTED to another machine, 192.0.2.10:11024"));
        Assert.DoesNotContain(vm.GameText.Lines, l => l.Text.Contains("not connecting"));
        Assert.True(LichServerApprovals.In(vm.Core!.Config.ConfigDir).IsApproved("192.0.2.10"));
    }

    [Fact]
    public void Setting_lichargs_with_lost_braces_says_how_to_keep_them()
    {
        Resolve(isLich: true, "Direct");
        // What #config lichargs --genie --login {Character} --headless {port} reaches the handler as.
        typeof(MainWindowViewModel).GetMethod("HandleConfigCommand", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(_vm, new object[] { "lichargs --genie --dragonrealms --login Character --headless port" });

        Assert.True(LastLineSays("#config lichargs {--genie --dragonrealms --login {character} --headless {port}}"));
    }

    [Fact]
    public void Config_load_prints_what_it_left_out()
    {
        Resolve(isLich: true, "Direct");
        var cfg = _vm.Core!.Config;
        File.WriteAllLines(Path.Combine(cfg.ConfigDir, "settings.cfg"), new[] { "#config {lichserver} {lichbox.lan}" });

        typeof(MainWindowViewModel).GetMethod("HandleConfigCommand", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(_vm, new object[] { "load" });

        Assert.Contains(_vm.GameText.Lines, l => l.Text.Contains("settings.cfg: 'lichserver' is another machine (lichbox.lan)"));
    }

    [Fact]
    public async Task A_remote_lichserver_nobody_confirms_is_refused()
    {
        Resolve(isLich: true, "Direct");

        // No window registered a handler: the unattended case.
        Assert.False(await _vm.ApproveLichServerAsync(ProxyTo("192.0.2.10")));
        Assert.True(LastLineSays("not connecting: lichserver is another machine (192.0.2.10)"));
    }

    [Fact]
    public async Task A_remote_lichserver_the_player_refuses_is_asked_about_again()
    {
        Resolve(isLich: true, "Direct");
        var asked = 0;
        using var _ = _vm.ConfirmRemoteLichServer.RegisterHandler(ctx => { asked++; ctx.SetOutput(false); });

        Assert.False(await _vm.ApproveLichServerAsync(ProxyTo("192.0.2.10")));
        Assert.False(await _vm.ApproveLichServerAsync(ProxyTo("192.0.2.10")));
        Assert.Equal(2, asked);
    }

    [Fact]
    public async Task A_remote_lichserver_the_player_confirms_is_remembered()
    {
        Resolve(isLich: true, "Direct");
        LichServerQuestion? question = null;
        using (_vm.ConfirmRemoteLichServer.RegisterHandler(ctx => { question = ctx.Input; ctx.SetOutput(true); }))
            Assert.True(await _vm.ApproveLichServerAsync(ProxyTo("LichBox.LAN")));

        Assert.Equal("LichBox.LAN", question!.Host);
        Assert.Equal(11024, question.Port);
        Assert.Contains("unencrypted", question.Text);

        // Remembered, without a handler, in another case, and on disk.
        Assert.True(await _vm.ApproveLichServerAsync(ProxyTo("lichbox.lan")));
        Assert.True(File.Exists(Path.Combine(_vm.Core!.Config.ConfigDir, LichServerApprovals.FileName)));
        // Another host still asks.
        Assert.False(await _vm.ApproveLichServerAsync(ProxyTo("192.0.2.11")));
    }

    [Fact]
    public async Task A_connect_to_a_remote_lichserver_stops_before_logging_in_when_nobody_confirms()
    {
        var dir = Path.Combine(_dir, "startup");
        Directory.CreateDirectory(dir);
        var vm = new MainWindowViewModel(
            startup: StartupOptions.Parse(new[] { "--profile=Direct", "--mode=genie4", "--host=192.0.2.10" }),
            dataDirectoryOverride: dir);
        vm.Profiles.Add("Direct", "eaccess.play.net", 7900, "acct", "secret", isSimutronics: true,
                        gameCode: "DR", characterName: "Tester");

        await vm.RunStartupConnectAsync();

        Assert.Contains(vm.GameText.Lines, l => l.Text.Contains("not connecting: lichserver is another machine (192.0.2.10)"));
        Assert.Null(vm.ConnectedProfile);   // set only once the connect goes ahead
        Assert.DoesNotContain(vm.GameText.Lines, l => l.Text.Contains("logging in with Genie"));
    }

    [Fact]
    public void A_Genie4_settings_file_with_a_remote_lichserver_says_why_at_startup()
    {
        var dir = Path.Combine(_dir, "g4");
        Directory.CreateDirectory(Path.Combine(dir, "Config"));
        File.WriteAllLines(Path.Combine(dir, "Config", "settings.cfg"), new[] { "#config {lichserver} {lichbox.lan}" });
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: dir);
        vm.Profiles.Add("Direct", "eaccess.play.net", 7900, "acct", "secret", isSimutronics: true,
                        gameCode: "DR", characterName: "Tester");

        var (cfg, _, error) = vm.ResolveConnectRequest(new ConnectRequest(new[] { "Direct" }, IsLich: true));

        Assert.True(cfg is not null, error);
        Assert.Equal("127.0.0.1", vm.Core!.Config.LichServer);
        Assert.Contains(vm.GameText.Lines, l => l.Text.Contains("settings.cfg: 'lichserver' is another machine (lichbox.lan)")
                                              && l.Text.Contains("#config lichserver lichbox.lan"));
    }

    // ── The connect line ────────────────────────────────────────────────────

    [Fact]
    public void A_proxy_to_this_machine_names_the_endpoint()
    {
        var line = MainWindowViewModel.LichProxyConnectLine(
            new ConnectionConfig { Mode = ConnectionMode.LichProxy, GameCode = "DR" });
        Assert.Equal("[lich] logging in with Genie, then handing the game to Lich at 127.0.0.1:11024.", line);
    }

    [Fact]
    public void A_proxy_to_another_machine_says_the_login_leaves_it_unencrypted()
    {
        var line = MainWindowViewModel.LichProxyConnectLine(
            new ConnectionConfig { Mode = ConnectionMode.LichProxy, GameCode = "DR", LichServerHost = "192.0.2.10" });
        Assert.Contains("UNENCRYPTED to another machine", line);
        Assert.Contains("192.0.2.10:11024", line);
        Assert.Contains("#config lichserver 127.0.0.1", line);
    }
}
