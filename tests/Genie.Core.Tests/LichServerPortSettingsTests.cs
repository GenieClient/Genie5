using System;
using System.IO;
using System.Threading.Tasks;
using Genie.Core.Config;
using Genie.Core.Connection;
using Genie.Core.Import;
using Genie.Core.Runtime;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Genie 4's <c>lichserver</c> / <c>lichport</c>: where a Lich started the Genie 4
/// way waits for the game key. They apply to the "Lich proxy (Genie 4 style)" mode
/// (<see cref="ConnectionMode.LichProxy"/>), the one that sends Lich a key, and
/// never to a headless Lich, which a port alone can't make work with that Lich.
/// </summary>
public class LichServerPortSettingsTests : IDisposable
{
    private readonly string _root;

    public LichServerPortSettingsTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "genie_lichserver_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort */ }
    }

    private GenieConfig NewConfig(string? dir = null)
    {
        dir ??= Path.Combine(_root, Guid.NewGuid().ToString("N"));
        var lds = new LocalDirectoryService("GenieLichServerTest", dir);
        lds.UseExplicitRoot(dir);
        return new GenieConfig(lds);
    }

    [Fact]
    public void The_defaults_are_loopback_and_the_instance_port()
    {
        var cfg = NewConfig();
        Assert.Equal("127.0.0.1", cfg.LichServer);
        Assert.Equal(0, cfg.LichPort);
        Assert.Equal("127.0.0.1", cfg.GetSetting("lichserver"));
        Assert.Equal("0", cfg.GetSetting("lichport"));
    }

    [Fact]
    public void Both_keys_set_read_and_reset()
    {
        var cfg = NewConfig();
        cfg.SetSetting("lichserver", "lichbox.local");
        cfg.SetSetting("lichport", "11124");
        Assert.Equal("lichbox.local", cfg.GetSetting("lichserver"));
        Assert.Equal("11124", cfg.GetSetting("lichport"));

        cfg.SetSetting("lichserver", "\"\"");   // #config lichserver "" resets
        cfg.SetSetting("lichport", "0");
        Assert.Equal("127.0.0.1", cfg.LichServer);
        Assert.Equal(0, cfg.LichPort);
    }

    [Theory]
    [InlineData("lichport", "abc", "lichport takes a port")]
    [InlineData("lichport", "70000", "lichport takes a port")]
    [InlineData("lichport", "-1", "lichport takes a port")]
    [InlineData("lichserver", "localhost:11024", "put the port in #config lichport")]
    [InlineData("lichserver", "9000", "looks like a port")]
    public void A_bad_value_says_what_the_key_takes(string key, string value, string message)
    {
        var cfg = NewConfig();
        var ex = Assert.Throws<ArgumentException>(() => cfg.SetSetting(key, value));
        Assert.Contains(message, ex.Message);
        Assert.Equal("127.0.0.1", cfg.LichServer);
        Assert.Equal(0, cfg.LichPort);
    }

    [Fact]
    public void An_IPv6_address_is_a_host()
    {
        var cfg = NewConfig();
        cfg.SetSetting("lichserver", "::1");
        Assert.Equal("::1", cfg.LichServer);
    }

    [Fact]
    public void They_are_listed_under_Lich_and_survive_a_save()
    {
        Assert.Contains(GenieConfig.ConfigCategories, c => c.Category == "Lich"
            && Array.IndexOf(c.Keys, "lichserver") >= 0 && Array.IndexOf(c.Keys, "lichport") >= 0);

        var dir = Path.Combine(_root, "saved");
        var cfg = NewConfig(dir);
        cfg.SetSetting("lichserver", "10.0.0.5");
        cfg.SetSetting("lichport", "12000");
        cfg.Save();

        var again = NewConfig(dir);
        Assert.True(again.Load());
        Assert.Equal("10.0.0.5", again.LichServer);
        Assert.Equal(12000, again.LichPort);
    }

    [Fact]
    public void A_Genie4_settings_file_keeps_the_per_instance_port_but_its_server()
    {
        // Genie 4 writes both lines for everyone; 11024 is only Prime's port.
        var cfg = NewConfig();
        Directory.CreateDirectory(cfg.ConfigDir);
        var file = Path.Combine(cfg.ConfigDir, "g4.cfg");
        File.WriteAllLines(file, new[] { "#config {lichserver} {localhost}", "#config {lichport} {11024}" });

        Assert.True(cfg.Load(file));
        Assert.Equal("localhost", cfg.LichServer);
        Assert.Equal(0, cfg.LichPort);
    }

    [Fact]
    public void A_Genie5_settings_file_keeps_an_explicit_11024()
    {
        var dir = Path.Combine(_root, "g5");
        var cfg = NewConfig(dir);
        cfg.SetSetting("lichport", "11024");
        cfg.Save();
        var again = NewConfig(dir);
        Assert.True(again.Load());
        Assert.Equal(11024, again.LichPort);
    }

    [Theory]
    [InlineData("11024", 0)]      // Genie 4's default: each instance's own port
    [InlineData("11124", 11124)]  // chosen: kept
    public void A_Genie4_import_carries_both_keys(string g4Port, int expected)
    {
        var path = Path.Combine(_root, "settings.cfg");
        File.WriteAllLines(path, new[] { "#config {lichserver} {localhost}", $"#config {{lichport}} {{{g4Port}}}" });
        var cfg = NewConfig();

        var r = Genie4Importer.ImportSettings(path, cfg, ImportMode.Merge);

        Assert.Equal(2, r.Imported);
        Assert.Equal(0, r.Skipped);
        Assert.Equal("localhost", cfg.LichServer);
        Assert.Equal(expected, cfg.LichPort);
    }

    [Fact]
    public void A_Genie4_import_does_not_carry_a_lichserver_on_another_machine()
    {
        var path = Path.Combine(_root, "remote.cfg");
        File.WriteAllLines(path, new[] { "#config {lichserver} {192.168.1.20}", "#config {lichport} {11024}" });
        var cfg = NewConfig();

        var r = Genie4Importer.ImportSettings(path, cfg, ImportMode.Merge);

        Assert.Equal(1, r.Imported);   // lichport
        Assert.Equal(1, r.Skipped);
        var skip = Assert.Single(r.Skips);
        Assert.Contains("another machine (192.168.1.20)", skip.Reason);
        Assert.Contains("#config lichserver 192.168.1.20", skip.Reason);
        Assert.Equal("127.0.0.1", cfg.LichServer);
    }

    [Fact]
    public void A_Genie4_settings_file_does_not_set_a_lichserver_on_another_machine()
    {
        var cfg = NewConfig();
        Directory.CreateDirectory(cfg.ConfigDir);
        var file = Path.Combine(cfg.ConfigDir, "g4remote.cfg");
        File.WriteAllLines(file, new[] { "#config {lichserver} {lichbox.lan}" });

        Assert.True(cfg.Load(file));
        Assert.Equal("127.0.0.1", cfg.LichServer);
        var notice = Assert.Single(cfg.LoadNotices);
        Assert.Contains("g4remote.cfg: 'lichserver' is another machine (lichbox.lan)", notice);
        Assert.Contains("not taken from a Genie 4 settings file", notice);
        Assert.Contains("'#config lichserver lichbox.lan'", notice);

        // A load with nothing to say clears it.
        File.WriteAllLines(file, new[] { "#config {lichserver} {localhost}" });
        Assert.True(cfg.Load(file));
        Assert.Empty(cfg.LoadNotices);
    }

    [Fact]
    public void A_lichserver_on_another_machine_set_in_Genie5_is_kept()
    {
        var dir = Path.Combine(_root, "remote5");
        var cfg = NewConfig(dir);
        cfg.SetSetting("lichserver", "lichbox.lan");
        cfg.Save();

        var again = NewConfig(dir);
        Assert.True(again.Load());
        Assert.Equal("lichbox.lan", again.LichServer);
        Assert.Empty(again.LoadNotices);
    }

    [Fact]
    public async Task The_proxy_endpoint_comes_from_the_keys_and_the_headless_endpoint_is_untouched()
    {
        var dir = Path.Combine(_root, "core");
        Directory.CreateDirectory(dir);
        await using var core = new GenieCore(dataDirectoryOverride: dir, gameThreadOverride: false);

        var lichProxy = new ConnectionConfig { Mode = ConnectionMode.LichProxy, GameCode = "DRX" };
        var headless = new ConnectionConfig { Mode = ConnectionMode.LichHeadless, LichHeadlessHost = "127.0.0.1", LichHeadlessPort = 8000 };

        // Defaults: loopback, the instance's port.
        var r0 = core.WithLichSettings(lichProxy);
        Assert.Equal("127.0.0.1", r0.LichServerHost);
        Assert.Equal(11124, r0.ResolvedLichServerPort);

        // Genie 4's localhost dials Lich's own address; lichport overrides the port.
        core.Config.SetSetting("lichserver", "localhost");
        core.Config.SetSetting("lichport", "12345");
        var r1 = core.WithLichSettings(lichProxy);
        Assert.Equal("127.0.0.1", r1.LichServerHost);
        Assert.Equal(12345, r1.ResolvedLichServerPort);
        Assert.Equal(r1, core.WithLichSettings(r1));   // applying twice changes nothing

        core.Config.SetSetting("lichserver", "10.0.0.5");
        Assert.Equal("10.0.0.5", core.WithLichSettings(lichProxy).LichServerHost);

        // A host chosen for this connect wins over the setting, 127.0.0.1 too
        // (--mode=genie4 --host=127.0.0.1).
        Assert.Equal("127.0.0.1", core.WithLichSettings(lichProxy with { LichServerHost = "127.0.0.1" }).ResolvedLichServerHost);
        Assert.Equal("10.0.0.9", core.WithLichSettings(lichProxy with { LichServerHost = "10.0.0.9" }).ResolvedLichServerHost);

        // Read once: the App fills the endpoint, prints and waits from it, then
        // GenieCore.ConnectAsync fills it again. A lichserver or lichport changed
        // in between (during the auto-launch wait) must not move the connect.
        core.Config.SetSetting("lichserver", "");
        core.Config.SetSetting("lichport", "0");
        var shown = core.WithLichSettings(lichProxy);
        Assert.Equal("127.0.0.1", shown.ResolvedLichServerHost);
        Assert.Equal(11124, shown.ResolvedLichServerPort);
        core.Config.SetSetting("lichserver", "10.0.0.5");
        core.Config.SetSetting("lichport", "12000");
        var dialled = core.WithLichSettings(shown);
        Assert.Equal("127.0.0.1", dialled.ResolvedLichServerHost);
        Assert.Equal(11124, dialled.ResolvedLichServerPort);

        // A headless Lich keeps its own endpoint.
        Assert.Same(headless, core.WithLichSettings(headless));
    }
}
