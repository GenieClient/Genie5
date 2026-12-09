using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reactive.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.ViewModels;
using Genie.Core.Connection;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// The window title says whose window it is also when the character is not in
/// the game, as Genie 4's title did ("DR: Name [Not connected]"): it names who
/// the Connect dialog would open on, which is the last connection made in the
/// window, or the only saved profile.
/// </summary>
public class WindowTitleIdentityHeadlessTests : IDisposable
{
    private readonly string _dir;

    public WindowTitleIdentityHeadlessTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_title_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Theory]
    [InlineData("Disconnected", "Tester-acct", "Disconnected — Tester-acct")]
    [InlineData("Disconnected", "", "Disconnected")]
    [InlineData("Connected — Tester-acct", "Tester-acct", "Connected — Tester-acct")]
    [InlineData("Connection failed", "Tester-acct", "Connection failed — Tester-acct")]
    [InlineData("Reconnecting (attempt 2)…", "Tester-acct", "Reconnecting (attempt 2)… — Tester-acct")]
    [InlineData("Connection failed", "", "Connection failed")]
    // Not a status of this window's connection: the name would read as the profile that failed.
    [InlineData("Startup: no profile named 'Foo'", "Tester-acct", "Startup: no profile named 'Foo'")]
    [InlineData("Some other status", "Tester-acct", "Some other status")]
    public void Only_a_status_of_the_windows_own_connection_gains_the_name(string status, string who, string expected)
        => Assert.Equal(expected, MainWindowViewModel.StatusForTitle(status, who));

    /// <summary>Accepts connections and answers every line with a prompt.</summary>
    private sealed class FakeGame : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        public int Port { get; }

        public FakeGame()
        {
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(AcceptAsync);
        }

        private static string Prompt()
            => $"<prompt time=\"{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}\">&gt;</prompt>\n";

        private async Task AcceptAsync()
        {
            try
            {
                while (true)
                {
                    var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                    _ = Task.Run(() => ServeAsync(client));
                }
            }
            catch { }
        }

        private async Task ServeAsync(TcpClient client)
        {
            try
            {
                using (client)
                {
                    await using var stream = client.GetStream();
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    async Task Say(string text) => await stream.WriteAsync(Encoding.UTF8.GetBytes(text), _stop.Token);
                    await Say("<settingsInfo/>\n" + Prompt());
                    while (await reader.ReadLineAsync(_stop.Token) is { } line)
                        if (line.Trim().Length > 0) await Say("Okay.\n" + Prompt());
                }
            }
            catch { }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
        }
    }

    private static void PumpUntil(Func<bool> done, string what, int seconds = 20)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (!done() && DateTime.UtcNow < end)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(20);
        }
        Dispatcher.UIThread.RunJobs();
        Assert.True(done(), "timed out waiting for: " + what);
    }

    [AvaloniaFact]
    public async Task A_window_that_is_not_connected_still_names_its_character_and_follows_the_next_one()
    {
        using var game = new FakeGame();
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        Assert.EndsWith("— Disconnected", vm.WindowTitle);   // nobody yet: no name

        ConnectionConfig For(string character, string account) => new()
        {
            Mode          = ConnectionMode.LichHeadless,
            LichHeadlessHost = "127.0.0.1",
            LichHeadlessPort = game.Port,
            CharacterName = character,
            AccountName   = account,
            GameCode      = "DR",
        };
        var next = For("Tester", "acct");
        // No profile is saved anywhere in this test: the connects are by typed credentials.
        Assert.Empty(vm.Profiles.Profiles);
        vm.ShowConnectDialog.RegisterHandler(ctx => ctx.SetOutput(new ConnectResult(next, null)));

        vm.ConnectCommand.Execute().Subscribe();
        PumpUntil(() => vm.IsConnected, "the first connect");
        try
        {
            Assert.Contains("— Connected — Tester-acct", vm.WindowTitle);

            vm.DisconnectCommand.Execute().Subscribe();
            PumpUntil(() => !vm.IsConnected && vm.WindowTitle.Contains("Disconnected"), "the disconnect");
            Assert.Contains("— Disconnected — Tester-acct", vm.WindowTitle);

            // Another character of the same account, in the same window.
            next = For("Second", "acct");
            vm.ConnectCommand.Execute().Subscribe();
            PumpUntil(() => vm.IsConnected, "the second connect");
            Assert.Contains("— Connected — Second-acct", vm.WindowTitle);
            Assert.DoesNotContain("Tester", vm.WindowTitle);

            vm.DisconnectCommand.Execute().Subscribe();
            PumpUntil(() => !vm.IsConnected && vm.WindowTitle.Contains("Disconnected"), "the second disconnect");
            Assert.Contains("— Disconnected — Second-acct", vm.WindowTitle);
            Assert.DoesNotContain("Tester", vm.WindowTitle);
        }
        finally
        {
            if (vm.Core is { } core)
                try { await core.DisposeAsync(); } catch { }
        }
    }

    [AvaloniaFact]
    public void A_window_that_has_not_connected_names_who_the_Connect_dialog_opens_on()
    {
        var shared = Path.Combine(_dir, "Config");
        Directory.CreateDirectory(shared);
        var file = Path.Combine(shared, "profiles.json");

        // No saved profile and no profile file: the dialog opens blank, the title
        // names nobody, and a save of the empty list does not change that.
        var none = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        Assert.Empty(none.Profiles.Profiles);
        Assert.Equal("", none.DefaultConnectionIdentity());
        Assert.Null(new ConnectDialogViewModel(none.Profiles, none.SaveProfiles, none.LastConnectionConfig).SelectedProfile);
        Assert.EndsWith("— Disconnected", none.WindowTitle);
        none.SaveProfiles();
        Assert.EndsWith("— Disconnected", none.WindowTitle);

        // One saved profile: the dialog opens on it, and the title names it.
        var setup = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        setup.Profiles.Add("TesterDR", "eaccess.play.net", 7900, "acct", "", characterName: "Tester");
        Assert.True(setup.Profiles.Save(file));

        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        ConnectDialogViewModel Dialog() => new(vm.Profiles, vm.SaveProfiles, vm.LastConnectionConfig);
        Assert.Equal("TesterDR", Dialog().SelectedProfile?.Name);
        Assert.EndsWith("— Disconnected — Tester-acct", vm.WindowTitle);

        // Two saved profiles: the dialog opens blank, and the title names nobody.
        setup.Profiles.Add("SecondDR", "eaccess.play.net", 7900, "acct", "", characterName: "Second");
        Assert.True(setup.Profiles.Save(file));
        var two = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        Assert.Null(new ConnectDialogViewModel(two.Profiles, two.SaveProfiles, two.LastConnectionConfig).SelectedProfile);
        Assert.EndsWith("— Disconnected", two.WindowTitle);
    }

    [AvaloniaFact]
    public void A_refresh_brings_the_title_in_line_with_what_another_window_saved()
    {
        var shared = Path.Combine(_dir, "Config");
        Directory.CreateDirectory(shared);
        var file = Path.Combine(shared, "profiles.json");
        var other = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        var vm    = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        Assert.EndsWith("— Disconnected", vm.WindowTitle);

        // Another window saves the first profile: it is the only one, so it is named.
        var only = other.Profiles.Add("TesterDR", "eaccess.play.net", 7900, "acct", "", characterName: "Tester");
        Assert.True(other.Profiles.Save(file));
        vm.RefreshProfiles();
        Assert.EndsWith("— Disconnected — Tester-acct", vm.WindowTitle);

        // And deletes it again. This window never connected on it.
        other.Profiles.Remove(only.Id);
        Assert.True(other.Profiles.Save(file));
        vm.RefreshProfiles();
        Assert.EndsWith("— Disconnected", vm.WindowTitle);
    }

    [AvaloniaFact]
    public async Task A_start_up_error_is_not_given_the_saved_profiles_name()
    {
        var shared = Path.Combine(_dir, "Config");
        Directory.CreateDirectory(shared);
        var setup = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        setup.Profiles.Add("TesterDR", "eaccess.play.net", 7900, "acct", "", characterName: "Tester");
        Assert.True(setup.Profiles.Save(Path.Combine(shared, "profiles.json")));

        // Started for a profile that is not saved, with one other profile saved.
        var vm = new MainWindowViewModel(startup: new StartupOptions { Profile = "Foo" }, dataDirectoryOverride: _dir);
        Assert.EndsWith("— Disconnected — Tester-acct", vm.WindowTitle);

        await vm.RunStartupConnectAsync();
        Dispatcher.UIThread.RunJobs();

        Assert.EndsWith("— Startup: no profile named 'Foo'", vm.WindowTitle);
        Assert.DoesNotContain("Tester", vm.WindowTitle);
    }
}
