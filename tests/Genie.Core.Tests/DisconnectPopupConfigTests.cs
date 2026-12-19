using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genie.Core.Config;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #555 — <c>#config disconnectpopup on|off</c>, the settings.cfg alias
/// of Layout ▸ Disconnect Popup. Off by default, as Genie 4 had no popup. The
/// host applies it on <see cref="ConfigFieldUpdated.DisconnectPopup"/>.
/// </summary>
public class DisconnectPopupConfigTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "genie_dcpopup_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { }
    }

    private GenieConfig NewConfig()
    {
        var lds = new Genie.Core.Runtime.LocalDirectoryService("GenieDcPopupTest", _root);
        lds.UseExplicitRoot(_root);
        return new GenieConfig(lds);
    }

    [Fact]
    public void Defaults_off()
    {
        Assert.False(NewConfig().DisconnectPopup);
    }

    [Theory]
    [InlineData("on", true)]
    [InlineData("true", true)]
    [InlineData("off", false)]
    public void Config_command_sets_it_and_notifies_the_host(string value, bool expected)
    {
        var cfg = NewConfig();
        cfg.DisconnectPopup = !expected;
        var seen = new List<ConfigFieldUpdated>();
        cfg.ConfigChanged += seen.Add;

        cfg.SetSetting("disconnectpopup", value);

        Assert.Equal(expected, cfg.DisconnectPopup);
        Assert.Contains(ConfigFieldUpdated.DisconnectPopup, seen);
    }

    [Fact]
    public void Key_is_saved_listed_and_round_trips()
    {
        var cfg = NewConfig();
        cfg.DisconnectPopup = true;

        Assert.Equal("True", cfg.ToConfigPairs().Single(p => p.Key == "disconnectpopup").Value);
        Assert.Contains(GenieConfig.ConfigCategories,
            c => c.Category == "Window / Input" && c.Keys.Contains("disconnectpopup"));

        cfg.Save();
        var reloaded = NewConfig();
        reloaded.Load();
        Assert.True(reloaded.DisconnectPopup);
    }
}
