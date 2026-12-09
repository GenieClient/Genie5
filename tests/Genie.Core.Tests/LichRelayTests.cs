using System.Linq;
using Genie.Core.Commanding;
using Genie.Core.Connection;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// The Lich relay mode (Genie 4's <c>#lc</c>): which port a Lich started with
/// <c>--genie</c> and the instance flags listens on, the arguments Genie starts
/// it with, and which connects use the mode.
/// </summary>
public class LichRelayTests
{
    [Theory]
    [InlineData("DR",  11024)]
    [InlineData("dr",  11024)]
    [InlineData("DRX", 11124)]
    [InlineData("DRF", 11324)]
    [InlineData("DRT", 11624)]
    [InlineData("GS3", 0)]
    [InlineData("",    0)]
    [InlineData(null,  0)]
    public void Each_instance_has_its_game_port(string? code, int port) =>
        Assert.Equal(port, LichRelay.ListenPort(code));

    [Fact]
    public void A_config_without_a_port_dials_the_instance_port()
    {
        var cfg = new ConnectionConfig { Mode = ConnectionMode.LichRelay, GameCode = "DRX" };
        Assert.Equal(11124, cfg.ResolvedLichRelayPort);
        Assert.Equal(9100, (cfg with { LichRelayPort = 9100 }).ResolvedLichRelayPort);
    }

    [Theory]
    [InlineData("",                        "DR",  "--genie --dragonrealms",            11024)]
    [InlineData("--genie --dragonrealms",  "DR",  "--genie --dragonrealms",            11024)]
    [InlineData("--genie --dragonrealms",  "DRX", "--genie --dragonrealms --platinum", 11124)]
    [InlineData("",                        "DRF", "--genie --fallen",                  11324)]
    [InlineData("--genie --dragonrealms",  "DRF", "--genie --dragonrealms --fallen",   11324)]
    [InlineData("",                        "DRT", "--genie --dragonrealms --test",     11624)]
    [InlineData("--dr",                    "DR",  "--dr --genie",                      11024)]
    [InlineData("--home=C:\\Lich5 --genie", "DR", "--home=C:\\Lich5 --genie --dragonrealms", 11024)]
    public void Genie_adds_the_front_end_and_instance_flags(string lichargs, string code, string expected, int port)
    {
        Assert.True(LichRelay.TryBuildArguments(lichargs, code, out var args, out var listen, out var error), error);
        Assert.Equal(expected, args);
        Assert.Equal(port, listen);
        Assert.Equal(LichRelay.ListenPort(code), listen);
    }

    [Fact]
    public void A_path_with_spaces_comes_back_as_one_argument()
    {
        Assert.True(LichRelay.TryBuildArguments(
            "--temp=\"/Users/me/Application Support/lich/temp\"", "DR", out var args, out _, out var error), error);

        Assert.Equal(
            new[] { "--temp=/Users/me/Application Support/lich/temp", "--genie", "--dragonrealms" },
            LichArgs.Tokenize(args).ToArray());
    }

    [Theory]
    [InlineData("--login {character} --dragonrealms --genie --headless 8000", "--login")]
    [InlineData("--genie --headless=8000", "--headless=8000")]
    [InlineData("--genie --without-frontend", "--without-frontend")]
    [InlineData("--genie --detachable-client=8000", "--detachable-client=8000")]
    [InlineData("-g dr.simutronics.net:11024 --genie", "-g")]
    [InlineData("--game=DR --genie", "--game=DR")]
    [InlineData("--account=me --genie", "--account=me")]
    [InlineData("--gemstone --genie", "--gemstone")]
    public void Arguments_that_make_Lich_log_in_itself_are_refused(string lichargs, string token)
    {
        Assert.False(LichRelay.TryBuildArguments(lichargs, "DR", out var args, out var port, out var error));
        Assert.Equal("", args);
        Assert.Equal(0, port);
        Assert.Contains($"'{token}'", error);
        Assert.Contains("Headless Lich", error);
    }

    [Theory]
    [InlineData("--stormfront")]
    [InlineData("-s")]
    [InlineData("--wizard")]
    [InlineData("--avalon")]
    public void Another_front_end_flag_is_refused(string flag)
    {
        Assert.False(LichRelay.TryBuildArguments($"{flag} --dragonrealms", "DR", out _, out _, out var error));
        Assert.Contains($"'{flag}'", error);
    }

    [Theory]
    [InlineData("--genie --dragonrealms --platinum", "DR")]
    [InlineData("--genie --dragonrealms --test",     "DR")]
    [InlineData("--genie --fallen",                  "DRX")]
    public void Instance_flags_for_another_instance_are_refused(string lichargs, string code)
    {
        Assert.False(LichRelay.TryBuildArguments(lichargs, code, out _, out _, out var error));
        Assert.Contains("different instance", error);
    }

    [Fact]
    public void A_game_that_is_not_DragonRealms_is_refused()
    {
        Assert.False(LichRelay.TryBuildArguments("", "GS3", out _, out _, out var error));
        Assert.Contains("'GS3'", error);
    }

    [Fact]
    public void An_unterminated_quote_is_refused()
    {
        Assert.False(LichRelay.TryBuildArguments("--temp=\"/a b", "DR", out _, out _, out var error));
        Assert.Contains("#config lichargs", error);
    }

    [Fact]
    public void Lich_reads_fallen_before_platinum_and_test()
    {
        Assert.Equal(11324, LichRelay.ListenPortFor(new[] { "--dragonrealms", "--platinum", "--fallen" }));
        Assert.Equal(11124, LichRelay.ListenPortFor(new[] { "--dragonrealms", "--platinum", "--test" }));
        Assert.Equal(0,     LichRelay.ListenPortFor(new[] { "--genie" }));
        // Lich matches the instance flags exactly, case included.
        Assert.Equal(0,     LichRelay.ListenPortFor(new[] { "--DragonRealms" }));
    }

    [Fact]
    public void The_modes_group_by_login_and_by_Lich()
    {
        Assert.True(ConnectionMode.DirectSGE.LogsInWithSge());
        Assert.True(ConnectionMode.LichRelay.LogsInWithSge());
        Assert.False(ConnectionMode.LichProxy.LogsInWithSge());
        Assert.False(ConnectionMode.DevReplay.LogsInWithSge());

        Assert.True(ConnectionMode.LichProxy.GoesThroughLich());
        Assert.True(ConnectionMode.LichRelay.GoesThroughLich());
        Assert.False(ConnectionMode.DirectSGE.GoesThroughLich());
    }

    [Fact]
    public void Existing_profile_mode_numbers_keep_their_meaning()
    {
        // Profiles store the mode as a number.
        Assert.Equal(0, (int)ConnectionMode.DirectSGE);
        Assert.Equal(1, (int)ConnectionMode.LichProxy);
        Assert.Equal(2, (int)ConnectionMode.DevReplay);
        Assert.Equal(3, (int)ConnectionMode.LichRelay);
    }

    [Theory]
    [InlineData(ConnectionMode.DirectSGE, false, true,  ConnectionMode.DirectSGE)]   // #connect
    [InlineData(ConnectionMode.DirectSGE, true,  true,  ConnectionMode.LichRelay)]   // Genie 4's #lc <profile>
    [InlineData(ConnectionMode.DirectSGE, true,  false, ConnectionMode.LichProxy)]   // nothing to log in with
    [InlineData(ConnectionMode.LichProxy, true,  false, ConnectionMode.LichProxy)]
    [InlineData(ConnectionMode.LichRelay, true,  true,  ConnectionMode.LichRelay)]
    [InlineData(ConnectionMode.LichRelay, false, true,  ConnectionMode.LichRelay)]
    public void Lc_with_a_profile_logs_in_and_relays_when_it_has_the_credentials(
        ConnectionMode profileMode, bool isLich, bool hasPassword, ConnectionMode expected) =>
        Assert.Equal(expected, ConnectRequest.ModeForProfile(profileMode, isLich, hasPassword));

    [Fact]
    public void Lc_with_credentials_logs_in_and_relays_through_Lich()
    {
        Assert.Equal(ConnectionMode.LichRelay, ConnectRequest.ModeForCredentials(isLich: true));
        Assert.Equal(ConnectionMode.DirectSGE, ConnectRequest.ModeForCredentials(isLich: false));
    }

    [Fact]
    public void A_relay_launch_plan_waits_on_the_instance_port_with_the_instance_flags()
    {
        var cfg = new ConnectionConfig { Mode = ConnectionMode.LichRelay, GameCode = "DRF", CharacterName = "Tester" };
        Assert.True(LichLaunchPlan.TryCreate(cfg, "--home={character}", out var plan, out var error), error);
        Assert.Equal(new LichLaunchPlan("127.0.0.1", 11324, "--home=Tester --genie --fallen"), plan);
    }

    [Fact]
    public void A_proxy_launch_plan_is_lichargs_on_the_proxy_port()
    {
        var cfg = new ConnectionConfig { Mode = ConnectionMode.LichProxy, LichProxyHost = "127.0.0.2", LichProxyPort = 8123, CharacterName = "Tester" };
        Assert.True(LichLaunchPlan.TryCreate(cfg, "--login {character} --genie --headless {port}", out var plan, out var error), error);
        Assert.Equal(new LichLaunchPlan("127.0.0.2", 8123, "--login Tester --genie --headless 8123"), plan);
    }

    [Fact]
    public void A_relay_launch_plan_refuses_proxy_lichargs()
    {
        var cfg = new ConnectionConfig { Mode = ConnectionMode.LichRelay, GameCode = "DR", CharacterName = "Tester" };
        Assert.False(LichLaunchPlan.TryCreate(cfg, "--login {character} --headless {port}", out _, out var error));
        Assert.Contains("'--login'", error);
    }

    [Theory]
    [InlineData(ConnectionMode.LichProxy, false, OwnedLichAction.Reattach)]
    [InlineData(ConnectionMode.LichProxy, true,  OwnedLichAction.Reattach)]
    [InlineData(ConnectionMode.LichRelay, true,  OwnedLichAction.Use)]       // never got its key
    [InlineData(ConnectionMode.LichRelay, false, OwnedLichAction.Replace)]   // had its session
    public void An_owned_relay_Lich_is_never_reattached(ConnectionMode mode, bool listening, OwnedLichAction expected) =>
        Assert.Equal(expected, LichLaunchPlan.ForOwnedLich(mode, listening));

    [Fact]
    public void A_relay_launch_plan_refuses_a_lichport_Lich_will_not_listen_on()
    {
        var cfg = new ConnectionConfig { Mode = ConnectionMode.LichRelay, GameCode = "DRX", LichRelayPort = 11024 };
        Assert.False(LichLaunchPlan.TryCreate(cfg, "--genie --dragonrealms", out _, out var error));
        Assert.Contains("lichport is 11024", error);
        Assert.Contains("listens on 11124", error);

        // The instance's own port, given explicitly, is fine.
        Assert.True(LichLaunchPlan.TryCreate(cfg with { LichRelayPort = 11124 }, "", out var plan, out error), error);
        Assert.Equal(11124, plan.Port);
    }

    [Fact]
    public void A_relay_launch_plan_refuses_a_lichserver_on_another_machine()
    {
        var cfg = new ConnectionConfig { Mode = ConnectionMode.LichRelay, GameCode = "DR", LichRelayHost = "192.0.2.10" };
        Assert.False(LichLaunchPlan.TryCreate(cfg, "", out _, out var error));
        Assert.Contains("192.0.2.10", error);
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("localhost", true)]
    [InlineData("::1", true)]
    [InlineData("192.0.2.10", false)]
    [InlineData("lich.example", false)]
    public void Only_loopback_is_probed(string host, bool loopback) =>
        Assert.Equal(loopback, LichRelay.IsLoopback(host));

    [Theory]
    [InlineData("--login {character} --dragonrealms --genie --headless {port}", ConnectionMode.LichProxy)]   // the wiki's proxy lichargs
    [InlineData("--genie --headless=8000",                    ConnectionMode.LichProxy)]
    [InlineData("--without-frontend --detachable-client=8000", ConnectionMode.LichProxy)]
    [InlineData("--genie --dragonrealms",                     ConnectionMode.LichRelay)]   // Genie 4's
    [InlineData("",                                           ConnectionMode.LichRelay)]
    [InlineData(null,                                         ConnectionMode.LichRelay)]
    public void Lc_with_a_direct_profile_attaches_when_lichargs_log_Lich_in(string? lichargs, ConnectionMode expected) =>
        Assert.Equal(expected, ConnectRequest.ModeForProfile(ConnectionMode.DirectSGE, isLich: true, hasPassword: true, lichargs));

    [Fact]
    public void The_lichargs_guard_only_changes_lc_with_a_direct_profile()
    {
        const string proxyArgs = "--login {character} --headless {port}";
        Assert.Equal(ConnectionMode.DirectSGE, ConnectRequest.ModeForProfile(ConnectionMode.DirectSGE, false, true, proxyArgs));
        Assert.Equal(ConnectionMode.LichRelay, ConnectRequest.ModeForProfile(ConnectionMode.LichRelay, true, true, proxyArgs));
    }

    [Theory]
    [InlineData("--login X", true)]
    [InlineData("--headless 8000", true)]
    [InlineData("--detachable-client=0 --without-frontend", true)]
    [InlineData("--genie --dragonrealms --home=C:\\Lich5", false)]
    [InlineData("--temp=\"/a b", false)]   // unterminated: the relay path reports it
    [InlineData("", false)]
    public void Lichargs_for_a_Lich_that_logs_in_itself_are_recognised(string lichargs, bool selfLogin) =>
        Assert.Equal(selfLogin, LichRelay.MakesLichLogIn(lichargs));
}
