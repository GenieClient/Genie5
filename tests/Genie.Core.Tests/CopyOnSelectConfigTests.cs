using System;
using System.IO;
using System.Linq;
using Genie.Core.Config;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// <c>#config copyonselect on|off</c> — whether releasing the mouse after a drag
/// in the game window copies the selection (Genie 4's behaviour). On by default.
/// </summary>
public sealed class CopyOnSelectConfigTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "genie_copyonselect_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { }
    }

    private GenieConfig NewConfig()
    {
        var lds = new Genie.Core.Runtime.LocalDirectoryService("GenieCopyOnSelectTest", _root);
        lds.UseExplicitRoot(_root);
        return new GenieConfig(lds);
    }

    [Fact]
    public void It_is_on_by_default()
    {
        Assert.True(NewConfig().CopyOnSelect);
    }

    [Theory]
    [InlineData("off", false)]
    [InlineData("False", false)]
    [InlineData("on", true)]
    [InlineData("True", true)]
    public void The_setting_turns_it_off_and_on(string value, bool expected)
    {
        var cfg = NewConfig();
        cfg.CopyOnSelect = !expected;

        cfg.SetSetting("copyonselect", value);

        Assert.Equal(expected, cfg.CopyOnSelect);
    }

    [Fact]
    public void The_key_is_saved_listed_and_round_trips()
    {
        var cfg = NewConfig();
        cfg.SetSetting("copyonselect", "off");
        Assert.Contains(GenieConfig.ConfigCategories,
            c => c.Category == "Window / Input" && c.Keys.Contains("copyonselect"));
        Assert.Contains(cfg.ToConfigPairs(), p => p.Key == "copyonselect" && p.Value == "False");

        cfg.Save();
        var reloaded = NewConfig();
        reloaded.Load();

        Assert.False(reloaded.CopyOnSelect);
    }

    [Fact]
    public void A_settings_file_without_the_key_leaves_it_on()
    {
        // A settings.cfg written by a build that does not know the key (the
        // official 5.0.0, or this build before the key existed).
        var cfg = NewConfig();
        cfg.Save();
        var path = Directory.EnumerateFiles(_root, "settings.cfg", SearchOption.AllDirectories).Single();
        File.WriteAllLines(path, File.ReadAllLines(path).Where(l => !l.Contains("copyonselect")));

        var reloaded = NewConfig();
        reloaded.Load();

        Assert.True(reloaded.CopyOnSelect);
    }
}
