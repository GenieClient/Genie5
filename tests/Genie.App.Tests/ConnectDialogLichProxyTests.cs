using System;
using System.Linq;
using Genie.App.ViewModels;
using Genie.Core.Connection;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// The Connect dialog's "Lich proxy (Genie 4 style)" mode (Genie 4's <c>#lc</c>):
/// it asks for the credentials like a direct login and connects in
/// <see cref="ConnectionMode.LichProxy"/>.
/// </summary>
public class ConnectDialogLichProxyTests
{
    private static ConnectionModeOption Option(ConnectionMode mode) =>
        ConnectDialogViewModel.ConnectionModes.Single(m => m.Mode == mode);

    [Fact]
    public void The_mode_is_offered_after_the_two_existing_ones()
    {
        Assert.Equal(
            new[] { ConnectionMode.DirectSGE, ConnectionMode.LichHeadless, ConnectionMode.LichProxy },
            ConnectDialogViewModel.ConnectionModes.Select(m => m.Mode).ToArray());
    }

    [Fact]
    public void It_shows_the_credentials_and_the_Lich_hint_but_not_the_headless_fields()
    {
        var vm = new ConnectDialogViewModel { SelectedMode = Option(ConnectionMode.LichProxy) };

        Assert.True(vm.IsDirectMode);
        Assert.True(vm.IsLichProxyMode);
        Assert.False(vm.IsHeadlessMode);

        vm.SelectedMode = Option(ConnectionMode.DirectSGE);
        Assert.True(vm.IsDirectMode);
        Assert.False(vm.IsLichProxyMode);
    }

    [Fact]
    public void Connect_needs_the_credentials_and_builds_a_Lich_proxy_config()
    {
        var vm = new ConnectDialogViewModel { SelectedMode = Option(ConnectionMode.LichProxy) };

        bool? canOk = null;
        using (vm.OkCommand.CanExecute.Subscribe(v => canOk = v))
            Assert.False(canOk);

        vm.Account   = "acct";
        vm.Password  = "secret";
        vm.AvailableCharacters.Add("Tester");
        vm.Character = "Tester";
        vm.Instance  = ConnectDialogViewModel.Instances.Single(i => i.GameCode == "DRX");

        using (vm.OkCommand.CanExecute.Subscribe(v => canOk = v))
            Assert.True(canOk);

        ConnectResult? result = null;
        vm.OkCommand.Execute().Subscribe(r => result = r);

        Assert.NotNull(result);
        var cfg = result!.Config;
        Assert.Equal(ConnectionMode.LichProxy, cfg.Mode);
        Assert.Equal("acct", cfg.AccountName);
        Assert.Equal("secret", cfg.AccountPassword);
        Assert.Equal("Tester", cfg.CharacterName);
        Assert.Equal("DRX", cfg.GameCode);
        Assert.Equal("", cfg.LichServerHost);               // left to #config lichserver
        Assert.Equal("127.0.0.1", cfg.ResolvedLichServerHost);
        Assert.Equal(11124, cfg.ResolvedLichServerPort);
    }

    [Fact]
    public void A_direct_connect_stays_direct()
    {
        var vm = new ConnectDialogViewModel
        {
            SelectedMode = Option(ConnectionMode.DirectSGE),
            Account = "acct", Password = "secret",
        };
        vm.AvailableCharacters.Add("Tester");
        vm.Character = "Tester";

        ConnectResult? result = null;
        vm.OkCommand.Execute().Subscribe(r => result = r);

        Assert.Equal(ConnectionMode.DirectSGE, result!.Config.Mode);
    }
}
