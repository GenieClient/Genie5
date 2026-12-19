using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reactive;
using System.Reactive.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.Settings;
using Genie.App.ViewModels;
using Genie.Core;
using Genie.Core.Connection;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Public #555: the "Disconnected" popup is off by default, as Genie 4 had
/// none (the timestamped <c>disconnected</c> line still prints), and
/// <c>#config disconnectpopup on|off</c> drives the same setting as
/// Layout ▸ Disconnect Popup, both ways.
/// </summary>
public class DisconnectPopupHeadlessTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), "genie_dcpopup_h_" + Guid.NewGuid().ToString("N"));

    private readonly bool _links       = Highlighting.DefaultHighlights.LinksEnabled;
    private readonly bool _monsterBold = Highlighting.DefaultHighlights.MonsterBoldEnabled;

    public DisconnectPopupHeadlessTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        Highlighting.DefaultHighlights.LinksEnabled       = _links;
        Highlighting.DefaultHighlights.MonsterBoldEnabled = _monsterBold;
        try { Directory.Delete(_dir, true); } catch { }
    }

    private static int FreeTcpPort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private (DevReplayServer server, ConnectionConfig cfg) Server(string name)
    {
        var replay = Path.Combine(_dir, name + ".xml");
        File.WriteAllText(replay, "<settingsInfo/>\n");
        var port   = FreeTcpPort();
        var server = new DevReplayServer(replay, port: port, speed: 0.0, hangAfterStream: true);
        server.Start();
        return (server, new ConnectionConfig
        {
            Mode          = ConnectionMode.DevReplay,
            LichHeadlessHost = "127.0.0.1",
            LichHeadlessPort = port,
            CharacterName = name,
        });
    }

    private static async Task Settle()
    {
        for (int i = 0; i < 20; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(25);
        }
    }

    private static int DisconnectedMarkers(MainWindowViewModel vm)
        => vm.GameText.Lines.Count(l => l.Text.EndsWith("disconnected", StringComparison.Ordinal));

    /// <summary>Connect, let the server go away, and count the popups.</summary>
    private async Task<int> EndASession(MainWindowViewModel vm, Action? whileConnected = null)
    {
        var (server, cfg) = Server("Alpha" + Guid.NewGuid().ToString("N")[..6]);
        int popups = 0;
        using var h = vm.ShowDisconnectNotice.RegisterHandler(ctx => { popups++; ctx.SetOutput(Unit.Default); });

        await vm.ReplaceSessionAsync(cfg, profile: null);
        await Settle();
        Assert.True(vm.IsConnected);
        whileConnected?.Invoke();
        await Settle();

        await server.DisposeAsync();
        await Settle();
        await Task.Delay(500);
        await Settle();
        Assert.False(vm.IsConnected);
        return popups;
    }

    [Fact]
    public void Fresh_display_settings_have_the_popup_off()
    {
        Assert.False(new DisplaySettings().ShowDisconnectPopup);
    }

    [Fact]
    public void A_display_json_with_the_popup_on_keeps_it()
    {
        var path = Path.Combine(_dir, "display.json");
        new DisplaySettings { ShowDisconnectPopup = true }.Save(path);
        Assert.True(DisplaySettings.Load(path).ShowDisconnectPopup);
    }

    [AvaloniaFact]
    public async Task By_default_a_session_end_prints_the_line_and_opens_no_popup()
    {
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);

        Assert.Equal(0, await EndASession(vm));
        Assert.Equal(1, DisconnectedMarkers(vm));
    }

    [AvaloniaFact]
    public async Task Config_command_turns_the_popup_on_and_the_menu_follows()
    {
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);

        var popups = await EndASession(vm, () => vm.Core!.Config.SetSetting("disconnectpopup", "on"));

        Assert.True(vm.Display.ShowDisconnectPopup);
        Assert.Contains(vm.GameText.Lines, l => l.Text == "[layout] disconnect popup on");
        Assert.Equal(1, popups);
        Assert.Equal(1, DisconnectedMarkers(vm));
    }

    [AvaloniaFact]
    public async Task Menu_toggle_is_reported_by_the_config_key()
    {
        var (server, cfg) = Server("Beta");
        await using var _ = server;
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        await vm.ReplaceSessionAsync(cfg, profile: null);
        await Settle();
        Assert.False(vm.Core!.Config.DisconnectPopup);

        await vm.ToggleDisconnectPopupCommand.Execute();
        await Settle();

        Assert.True(vm.Display.ShowDisconnectPopup);
        Assert.True(vm.Core!.Config.DisconnectPopup);
    }

    [AvaloniaFact]
    public async Task The_menu_setting_wins_over_a_stale_config_file_at_connect()
    {
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        vm.Display.ShowDisconnectPopup = true;      // as if ticked before any session
        var (server, cfg) = Server("Gamma");
        await using var _ = server;

        await vm.ReplaceSessionAsync(cfg, profile: null);
        await Settle();

        Assert.True(vm.Core!.Config.DisconnectPopup);
    }
}
