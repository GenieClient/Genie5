using System;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using Genie.App;
using Genie.App.ViewModels;
using Genie.Core;
using Genie.Core.Commanding;
using Genie.Core.Connection;
using Genie.Core.Profiles;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// App-side wiring for <c>#config lichserver</c> / <c>lichport</c>: the #config
/// error report, the cold / startup / <c>#connect</c> endpoint resolution, and the
/// Connect dialog (which must not pin the default into a saved profile).
/// </summary>
public class LichEndpointWiringTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), "genie_lichwire_" + Guid.NewGuid().ToString("N"));

    public LichEndpointWiringTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    // Rooted at _dir so the core's settings.cfg never touches the real AppData.
    private ConnectionProfile Root(string name = "root") => new() { Name = name, DataDirectory = _dir };

    private MainWindowViewModel NewVm(StartupOptions? startup = null)
        => new(startup, dataDirectoryOverride: _dir);

    private MainWindowViewModel NewVmWithCore(StartupOptions? startup = null)
    {
        var vm = NewVm(startup);
        vm.EnsureCoreBuilt(Root());
        Assert.NotNull(vm.Core);
        return vm;
    }

    private static string LastLine(MainWindowViewModel vm) => vm.GameText.Lines[^1].Text;

    private ConnectionProfile AddLichProfile(MainWindowViewModel vm, string name, string host = "", int port = 0)
    {
        var p = vm.Profiles.Add(name, host, port, "", "", mode: ConnectionMode.LichProxy);
        p.DataDirectory = _dir;
        return p;
    }

    // ── #config ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("abc")]
    [InlineData("70000")]
    [InlineData("-1")]
    public void Config_reports_the_range_error_for_a_bad_lichport(string value)
    {
        var vm = NewVmWithCore();

        vm.HandleConfigCommand($"lichport {value}");

        Assert.Contains("1 to 65535", LastLine(vm));
        Assert.DoesNotContain("Unknown setting", LastLine(vm));
        Assert.Equal(0, vm.Core!.Config.LichPort);
    }

    [Fact]
    public void Config_still_reports_an_unknown_key_as_unknown()
    {
        var vm = NewVmWithCore();

        vm.HandleConfigCommand("nosuchsetting 1");

        Assert.Contains("Unknown setting 'nosuchsetting'", LastLine(vm));
    }

    [Fact]
    public void Config_saves_a_valid_lichport()
    {
        var vm = NewVmWithCore();

        vm.HandleConfigCommand("lichport 9100");

        Assert.Contains("(saved)", LastLine(vm));
        Assert.Equal(9100, vm.Core!.Config.LichPort);
    }

    // ── Endpoint resolution outside the dialog ─────────────────────────────────

    [Fact]
    public void Defaults_before_the_core_exists_come_from_the_saved_settings()
    {
        var first = NewVmWithCore();
        first.HandleConfigCommand("lichserver 10.1.2.3");
        first.HandleConfigCommand("lichport 9100");

        var cold = NewVm();
        Assert.Null(cold.Core);

        Assert.Equal(("10.1.2.3", 9100), cold.LichEndpointDefaultsFor(Root()));
    }

    [Fact]
    public void Defaults_before_the_core_exists_use_the_data_override_when_the_profile_names_no_folder()
    {
        var first = NewVmWithCore();
        first.HandleConfigCommand("lichport 9100");

        var cold = NewVm();

        Assert.Equal(9100, cold.LichEndpointDefaultsFor(null).Port);
        Assert.Equal(9100, cold.LichEndpointDefaultsFor(new ConnectionProfile { Name = "NoFolder" }).Port);
    }

    [Fact]
    public void Defaults_before_the_core_exists_are_read_once_per_root()
    {
        var first = NewVmWithCore();
        first.HandleConfigCommand("lichport 9100");
        var cold = NewVm();
        Assert.Equal(9100, cold.LichEndpointDefaultsFor(Root()).Port);

        first.HandleConfigCommand("lichport 9200");

        // Served from the first read, not the file.
        Assert.Equal(9100, cold.LichEndpointDefaultsFor(Root()).Port);
        Assert.Equal(9100, cold.LichEndpointDefaultsFor(null).Port);
    }

    [Fact]
    public void A_profile_without_a_saved_endpoint_follows_lichserver_and_lichport()
    {
        var vm = NewVmWithCore();
        vm.HandleConfigCommand("lichserver 10.1.2.3");
        vm.HandleConfigCommand("lichport 9100");
        var profile = AddLichProfile(vm, "NoEndpoint");

        var cfg = vm.ConfigFromProfile(profile);

        Assert.Equal("10.1.2.3", cfg.LichProxyHost);
        Assert.Equal(9100, cfg.LichProxyPort);
    }

    [Fact]
    public void A_profile_with_a_saved_endpoint_keeps_it()
    {
        var vm = NewVmWithCore();
        vm.HandleConfigCommand("lichserver 10.1.2.3");
        vm.HandleConfigCommand("lichport 9100");
        var profile = AddLichProfile(vm, "Pinned", host: "192.168.0.9", port: 8123);

        var cfg = vm.ConfigFromProfile(profile);

        Assert.Equal("192.168.0.9", cfg.LichProxyHost);
        Assert.Equal(8123, cfg.LichProxyPort);
    }

    [Fact]
    public void Startup_host_only_takes_its_port_from_lichport()
    {
        var vm = NewVmWithCore(new StartupOptions { Host = "10.9.9.9" });
        vm.HandleConfigCommand("lichport 9100");

        var (cfg, _) = vm.ResolveStartupConfig(vm.Startup!);

        Assert.NotNull(cfg);
        Assert.Equal("10.9.9.9", cfg!.LichProxyHost);
        Assert.Equal(9100, cfg.LichProxyPort);
    }

    [Fact]
    public void Startup_profile_without_an_endpoint_uses_the_configured_defaults()
    {
        var vm = NewVmWithCore(new StartupOptions { Profile = "NoEndpoint" });
        vm.HandleConfigCommand("lichserver 10.1.2.3");
        vm.HandleConfigCommand("lichport 9100");
        AddLichProfile(vm, "NoEndpoint");

        var (cfg, profile) = vm.ResolveStartupConfig(vm.Startup!);

        Assert.NotNull(profile);
        Assert.Equal(("10.1.2.3", 9100), (cfg!.LichProxyHost, cfg.LichProxyPort));
    }

    [Fact]
    public void Startup_port_override_beats_lichport_but_host_still_defaults()
    {
        var vm = NewVmWithCore(new StartupOptions { Host = "", Port = 7000, Mode = ConnectionMode.LichProxy });
        vm.HandleConfigCommand("lichserver 10.1.2.3");

        var (cfg, _) = vm.ResolveStartupConfig(vm.Startup!);

        Assert.Equal(("10.1.2.3", 7000), (cfg!.LichProxyHost, cfg.LichProxyPort));
    }

    [Fact]
    public void Connect_by_profile_name_uses_the_configured_defaults()
    {
        var vm = NewVmWithCore();
        vm.HandleConfigCommand("lichport 9100");
        AddLichProfile(vm, "NoEndpoint");

        var (cfg, profile) = vm.ResolveConnectRequest(new ConnectRequest(new[] { "NoEndpoint" }, IsLich: true));

        Assert.NotNull(profile);
        Assert.Equal(ConnectionMode.LichProxy, cfg!.Mode);
        Assert.Equal(9100, cfg.LichProxyPort);
    }

    [Fact]
    public void Explicit_lich_connect_uses_the_configured_defaults()
    {
        var vm = NewVmWithCore();
        vm.HandleConfigCommand("lichserver 10.1.2.3");
        vm.HandleConfigCommand("lichport 9100");

        var (cfg, profile) = vm.ResolveConnectRequest(
            new ConnectRequest(new[] { "acct", "pw", "Char", "DR" }, IsLich: true));

        Assert.Null(profile);
        Assert.Equal(ConnectionMode.LichProxy, cfg!.Mode);
        Assert.Equal(("10.1.2.3", 9100), (cfg.LichProxyHost, cfg.LichProxyPort));
    }

    // ── Connect dialog ─────────────────────────────────────────────────────────

    private static ConnectDialogViewModel NewDialog(
        ProfileStore? store = null, (string Host, int Port)? defaults = null, ConnectionConfig? last = null)
    {
        var d = defaults ?? ("10.1.2.3", 9100);
        var vm = new ConnectDialogViewModel(store, onStoreChanged: null, lastConnection: last,
                                            lichDefaultsFor: _ => d);
        vm.SelectedMode = ConnectDialogViewModel.ConnectionModes.Single(m => m.Mode == ConnectionMode.LichProxy);
        return vm;
    }

    [Fact]
    public void Dialog_leaves_host_and_port_empty_and_shows_the_defaults_as_hints()
    {
        var dlg = NewDialog();

        Assert.Equal("", dlg.LichHost);
        Assert.Equal("", dlg.LichPort);
        Assert.Equal("10.1.2.3", dlg.LichHostHint);
        Assert.Equal("9100", dlg.LichPortHint);
    }

    [Fact]
    public void Dialog_connects_with_the_defaults_while_the_fields_are_empty()
    {
        var dlg = NewDialog();

        var result = dlg.OkCommand.Execute().Wait();

        Assert.Equal(("10.1.2.3", 9100), (result!.Config.LichProxyHost, result.Config.LichProxyPort));
    }

    [Fact]
    public void Dialog_saves_an_empty_endpoint_so_the_profile_keeps_following_the_defaults()
    {
        var store = new ProfileStore();
        var dlg = NewDialog(store);
        dlg.ProfileName = "Mine";

        dlg.SaveProfileCommand.Execute().Wait();

        var saved = Assert.Single(store.Profiles);
        Assert.Equal("", saved.Host);
        Assert.Equal(0, saved.Port);
    }

    [Fact]
    public void Dialog_saves_a_typed_endpoint_as_typed()
    {
        var store = new ProfileStore();
        var dlg = NewDialog(store);
        dlg.ProfileName = "Mine";
        dlg.LichHost = " 192.168.0.9 ";
        dlg.LichPort = "8123";

        dlg.SaveProfileCommand.Execute().Wait();

        var saved = Assert.Single(store.Profiles);
        Assert.Equal("192.168.0.9", saved.Host);
        Assert.Equal(8123, saved.Port);
    }

    [Fact]
    public void Dialog_shows_a_saved_profiles_endpoint_and_empty_for_one_saved_without()
    {
        var store = new ProfileStore();
        var pinned = store.Add("Pinned", "192.168.0.9", 8123, "", "", mode: ConnectionMode.LichProxy);
        var open   = store.Add("Open", "", 0, "", "", mode: ConnectionMode.LichProxy);
        var dlg = NewDialog(store);

        dlg.SelectedProfile = pinned;
        Assert.Equal(("192.168.0.9", "8123"), (dlg.LichHost, dlg.LichPort));

        dlg.SelectedProfile = open;
        Assert.Equal(("", ""), (dlg.LichHost, dlg.LichPort));
    }

    [Fact]
    public void Dialog_restores_a_default_endpoint_from_the_last_connect_as_empty()
    {
        var last = new ConnectionConfig
        {
            Mode = ConnectionMode.LichProxy, LichProxyHost = "10.1.2.3", LichProxyPort = 9100,
        };

        var dlg = NewDialog(last: last);

        Assert.Equal(("", ""), (dlg.LichHost, dlg.LichPort));
    }

    [Fact]
    public void Dialog_restores_a_non_default_endpoint_from_the_last_connect()
    {
        var last = new ConnectionConfig
        {
            Mode = ConnectionMode.LichProxy, LichProxyHost = "192.168.0.9", LichProxyPort = 8123,
        };

        var dlg = NewDialog(last: last);

        Assert.Equal(("192.168.0.9", "8123"), (dlg.LichHost, dlg.LichPort));
    }

    [Fact]
    public void Dialog_shows_empty_when_the_last_connect_used_a_default_that_has_since_changed()
    {
        // Connected while the default was 8000, then `#config lichport 9100`: the dialog's
        // defaults are now 10.1.2.3:9100, and the old 8000 must not come back as typed.
        var vm = NewVmWithCore();
        var profile = AddLichProfile(vm, "NoEndpoint");
        var last = vm.ConfigFromProfile(profile);
        Assert.Equal(8000, last.LichProxyPort);

        var dlg = NewDialog(last: last);

        Assert.Equal(("", ""), (dlg.LichHost, dlg.LichPort));
        Assert.Equal("9100", dlg.LichPortHint);
    }

    [Fact]
    public void Dialog_remembers_that_an_untyped_endpoint_was_the_default()
    {
        var typed = NewDialog();
        typed.LichPort = "8123";
        var typedCfg = typed.OkCommand.Execute().Wait()!.Config;
        var untypedCfg = NewDialog().OkCommand.Execute().Wait()!.Config;

        Assert.False(typedCfg.LichProxyPortIsDefault);
        Assert.True(typedCfg.LichProxyHostIsDefault);
        Assert.True(untypedCfg.LichProxyPortIsDefault);
    }

    [Fact]
    public void Dialog_does_not_pin_the_builtin_endpoint_after_a_direct_connect()
    {
        // A direct connect carries ConnectionConfig's built-in 127.0.0.1:8000, which differs
        // from the configured default — reopening must not show it as a typed endpoint.
        var last = new ConnectionConfig
        {
            Mode = ConnectionMode.DirectSGE, AccountName = "acct", AccountPassword = "pw", CharacterName = "Char",
        };

        var dlg = NewDialog(last: last);

        Assert.Equal(("", ""), (dlg.LichHost, dlg.LichPort));
    }

    [Fact]
    public void Main_window_hands_the_live_endpoint_defaults_to_the_dialog()
    {
        var vm = NewVmWithCore();
        vm.HandleConfigCommand("lichserver 10.1.2.3");
        vm.HandleConfigCommand("lichport 9100");

        var dlg = vm.CreateConnectDialogViewModel();

        Assert.Equal(("10.1.2.3", "9100"), (dlg.LichHostHint, dlg.LichPortHint));
    }

    [Fact]
    public void Dialog_xaml_binds_the_host_and_port_watermarks_to_the_hints()
    {
        var xaml = ConnectDialogXaml();

        Assert.Matches(@"Text=""\{Binding LichHost\}""\s+Watermark=""\{Binding LichHostHint\}""", xaml);
        Assert.Matches(@"Text=""\{Binding LichPort\}""\s+Watermark=""\{Binding LichPortHint\}""", xaml);
    }

    private static string ConnectDialogXaml()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "src", "Genie.App", "Views", "ConnectDialog.axaml");
            if (File.Exists(candidate)) return File.ReadAllText(candidate);
        }
        throw new FileNotFoundException("Could not locate src/Genie.App/Views/ConnectDialog.axaml.");
    }

    [Fact]
    public void Lich_connect_notice_names_the_host_and_port()
    {
        var cfg = new ConnectionConfig { Mode = ConnectionMode.LichProxy, LichProxyHost = "10.1.2.3", LichProxyPort = 9100 };

        Assert.Equal("[lich] connecting to 10.1.2.3:9100", MainWindowViewModel.LichConnectNotice(cfg));
    }

    [Theory]
    [InlineData("8123", true)]
    [InlineData("abc", false)]
    [InlineData("70000", false)]
    public void Dialog_accepts_an_empty_or_valid_port_only(string port, bool allowed)
    {
        var dlg = NewDialog();
        dlg.LichPort = port;

        Assert.Equal(allowed, dlg.OkCommand.CanExecute.FirstAsync().Wait());
    }

    [Fact]
    public void Dialog_can_connect_with_an_empty_host_and_port()
    {
        var dlg = NewDialog();

        Assert.Equal("", dlg.LichHost);
        Assert.Equal("", dlg.LichPort);
        Assert.True(dlg.OkCommand.CanExecute.FirstAsync().Wait());
    }

    [Fact]
    public void Dialog_can_save_with_an_empty_host_and_port_once_named()
    {
        var dlg = NewDialog(new ProfileStore());
        Assert.False(dlg.SaveProfileCommand.CanExecute.FirstAsync().Wait());   // no name yet

        dlg.ProfileName = "Mine";

        Assert.Equal(("", ""), (dlg.LichHost, dlg.LichPort));
        Assert.True(dlg.SaveProfileCommand.CanExecute.FirstAsync().Wait());
    }

    [Fact]
    public void Dialog_cannot_save_or_connect_with_a_bad_port_even_when_the_host_is_empty()
    {
        var dlg = NewDialog(new ProfileStore());
        dlg.ProfileName = "Mine";
        dlg.LichPort = "70000";

        Assert.False(dlg.OkCommand.CanExecute.FirstAsync().Wait());
        Assert.False(dlg.SaveProfileCommand.CanExecute.FirstAsync().Wait());
    }

    [Fact]
    public void Lich_connect_to_a_direct_profile_dials_the_configured_endpoint()
    {
        var vm = NewVmWithCore();
        vm.HandleConfigCommand("lichserver 10.1.2.3");
        vm.HandleConfigCommand("lichport 9100");
        var direct = vm.Profiles.Add("Direct", "eaccess.play.net", 7900, "acct", "pw", mode: ConnectionMode.DirectSGE);
        direct.DataDirectory = _dir;

        var (cfg, profile) = vm.ResolveConnectRequest(new ConnectRequest(new[] { "Direct" }, IsLich: true));

        Assert.Same(direct, profile);
        Assert.Equal(ConnectionMode.LichProxy, cfg!.Mode);
        Assert.Equal(("10.1.2.3", 9100), (cfg.LichProxyHost, cfg.LichProxyPort));
        Assert.True(cfg.LichProxyHostIsDefault);
        Assert.True(cfg.LichProxyPortIsDefault);
    }

    [Fact]
    public void Dialog_does_not_offer_to_save_when_an_empty_endpoint_matches_the_saved_profile()
    {
        var store = new ProfileStore();
        store.Add("Open", "", 0, "", "", mode: ConnectionMode.LichProxy);
        var dlg = NewDialog(store);
        dlg.ProfileName = "Open";

        Assert.False(dlg.EnteredCredentialsDifferFromStored());

        dlg.LichPort = "8123";
        Assert.True(dlg.EnteredCredentialsDifferFromStored());
    }
}
