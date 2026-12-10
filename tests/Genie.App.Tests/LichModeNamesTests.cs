using System.Linq;
using Genie.App;
using Genie.App.ViewModels;
using Genie.Core.Connection;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// The two Lich modes carry Lich 5's own names: <c>--login … --headless PORT</c>
/// is a headless Lich with a detachable client, and Genie 4's <c>#lc</c> setup
/// (Lich started with <c>--genie</c> and no <c>--login</c>, "pretending to be"
/// the game host) is the Lich proxy. The stored enum numbers are unchanged, so
/// saved profiles keep their connection. <c>--mode=headless</c> is the headless
/// attach and <c>--mode=proxy</c> (or <c>genie4</c>) the Lich proxy.
/// <c>--mode=proxy</c> meant the headless attach before the rename, so it is
/// refused with a headless-looking <c>--port</c>.
/// </summary>
public class LichModeNamesTests
{
    [Fact]
    public void The_connect_dialog_names_the_modes_as_Lich_does()
    {
        Assert.Equal("Headless Lich (detachable client)", Label(ConnectionMode.LichHeadless));
        Assert.Equal("Lich proxy (Genie 4 style)", Label(ConnectionMode.LichProxy));
        Assert.Equal("Direct (SGE login)", Label(ConnectionMode.DirectSGE));

        static string Label(ConnectionMode mode) =>
            ConnectDialogViewModel.ConnectionModes.Single(m => m.Mode == mode).DisplayName;
    }

    [Theory]
    [InlineData("headless",   ConnectionMode.LichHeadless)]
    [InlineData("detachable", ConnectionMode.LichHeadless)]
    [InlineData("lich",       ConnectionMode.LichHeadless)]   // older spelling
    [InlineData("proxy",      ConnectionMode.LichProxy)]
    [InlineData("lichproxy",  ConnectionMode.LichProxy)]
    [InlineData("genie4",     ConnectionMode.LichProxy)]
    [InlineData("relay",      ConnectionMode.LichProxy)]      // older spelling
    [InlineData("lichrelay",  ConnectionMode.LichProxy)]
    public void Startup_mode_spellings(string spelling, ConnectionMode expected) =>
        Assert.Equal(expected, StartupOptions.Parse(new[] { $"--mode={spelling}" }).Mode);

    /// <summary>They meant the headless attach before the rename; a shortcut
    /// that still names a headless port with them is refused (see
    /// LichProxyAppWiringTests).</summary>
    [Theory]
    [InlineData("proxy")]
    [InlineData("lichproxy")]
    public void Startup_proxy_spellings_are_marked_as_changed(string spelling) =>
        Assert.True(StartupOptions.Parse(new[] { $"--mode={spelling}" }).ModeChangedMeaning);

    /// <summary>Saved profiles store the number. Before the rename 1 was
    /// LichProxy (the headless attach) and 3 was LichRelay (Genie 4's #lc);
    /// they must keep meaning the same connection.</summary>
    [Fact]
    public void Stored_mode_numbers_are_unchanged()
    {
        Assert.Equal(0, (int)ConnectionMode.DirectSGE);
        Assert.Equal(1, (int)ConnectionMode.LichHeadless);
        Assert.Equal(2, (int)ConnectionMode.DevReplay);
        Assert.Equal(3, (int)ConnectionMode.LichProxy);
    }

    [Fact]
    public void A_profile_saved_before_the_rename_keeps_its_connection()
    {
        // Mode is serialized as a number, as ProfileStore writes it.
        var headless = System.Text.Json.JsonSerializer.Deserialize<Genie.Core.Profiles.ConnectionProfile>("{\"Mode\":1}")!;
        var proxy    = System.Text.Json.JsonSerializer.Deserialize<Genie.Core.Profiles.ConnectionProfile>("{\"Mode\":3}")!;
        Assert.Equal(ConnectionMode.LichHeadless, headless.Mode);
        Assert.Equal(ConnectionMode.LichProxy,    proxy.Mode);
    }
}
