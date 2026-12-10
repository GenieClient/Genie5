using System;
using System.IO;
using System.Linq;
using Genie.Core.Config;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// <c>#config historyminlength N</c> — the shortest command the command bar
/// keeps for Up-arrow recall (public #509). 3 by default, Genie 4's fixed value.
/// </summary>
public sealed class HistoryMinLengthConfigTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "genie_historymin_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { }
    }

    private GenieConfig NewConfig()
    {
        var lds = new Genie.Core.Runtime.LocalDirectoryService("GenieHistoryMinTest", _root);
        lds.UseExplicitRoot(_root);
        return new GenieConfig(lds);
    }

    [Fact]
    public void It_is_three_by_default()
    {
        Assert.Equal(3, NewConfig().HistoryMinLength);
        Assert.Equal(3, GenieConfig.DefaultHistoryMinLength);
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("5", 5)]
    public void The_setting_changes_it(string value, int expected)
    {
        var cfg = NewConfig();

        cfg.SetSetting("historyminlength", value);

        Assert.Equal(expected, cfg.HistoryMinLength);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-2")]
    [InlineData("many")]
    [InlineData("")]
    public void A_value_that_is_not_a_length_leaves_it_as_it_was(string value)
    {
        var cfg = NewConfig();
        cfg.SetSetting("historyminlength", "4");

        cfg.SetSetting("historyminlength", value);

        Assert.Equal(4, cfg.HistoryMinLength);
    }

    [Fact]
    public void The_key_is_saved_listed_and_round_trips()
    {
        var cfg = NewConfig();
        cfg.SetSetting("historyminlength", "1");
        Assert.Contains(GenieConfig.ConfigCategories,
            c => c.Category == "Window / Input" && c.Keys.Contains("historyminlength"));
        Assert.Contains(cfg.ToConfigPairs(), p => p.Key == "historyminlength" && p.Value == "1");

        cfg.Save();
        var reloaded = NewConfig();
        reloaded.Load();

        Assert.Equal(1, reloaded.HistoryMinLength);
    }
}
