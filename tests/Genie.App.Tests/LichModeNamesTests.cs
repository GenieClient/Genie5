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
/// the game host) is the Lich proxy. The stored enum values and the older
/// <c>--mode</c> spellings are unchanged, so profiles and shortcuts keep working.
/// </summary>
public class LichModeNamesTests
{
    [Fact]
    public void The_connect_dialog_names_the_modes_as_Lich_does()
    {
        Assert.Equal("Headless Lich (detachable client)", Label(ConnectionMode.LichProxy));
        Assert.Equal("Lich proxy (Genie 4 style)", Label(ConnectionMode.LichRelay));
        Assert.Equal("Direct (SGE login)", Label(ConnectionMode.DirectSGE));

        static string Label(ConnectionMode mode) =>
            ConnectDialogViewModel.ConnectionModes.Single(m => m.Mode == mode).DisplayName;
    }

    [Theory]
    [InlineData("headless",   ConnectionMode.LichProxy)]
    [InlineData("detachable", ConnectionMode.LichProxy)]
    [InlineData("proxy",      ConnectionMode.LichProxy)]   // older spelling, kept
    [InlineData("lichproxy",  ConnectionMode.LichProxy)]
    [InlineData("lich",       ConnectionMode.LichProxy)]
    [InlineData("genie4",     ConnectionMode.LichRelay)]
    [InlineData("relay",      ConnectionMode.LichRelay)]
    [InlineData("lichrelay",  ConnectionMode.LichRelay)]
    public void Startup_mode_spellings(string spelling, ConnectionMode expected) =>
        Assert.Equal(expected, StartupOptions.Parse(new[] { $"--mode={spelling}" }).Mode);

    [Fact]
    public void Stored_mode_numbers_are_unchanged()
    {
        Assert.Equal(1, (int)ConnectionMode.LichProxy);
        Assert.Equal(3, (int)ConnectionMode.LichRelay);
    }
}
