using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// The App's <c>#config</c> handler, where the key is finally read: an untyped
/// command (<see cref="Genie.Core.GenieCore.ConfigCommandIssued"/> with
/// <c>typed: false</c>) can't set a player-only key there, and its
/// <c>#config load</c> leaves them as they are. The core refuses these first;
/// this is the second line.
/// </summary>
// Building a core installs process-wide highlight statics.
[Collection("highlight-statics")]
public class PlayerOnlyConfigHandlerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "genie_playeronly_app_" + Guid.NewGuid().ToString("N"));
    private readonly MainWindowViewModel _vm;

    public PlayerOnlyConfigHandlerTests()
    {
        Directory.CreateDirectory(_dir);
        _vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
        typeof(MainWindowViewModel).GetMethod("EnsureCoreBuilt", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(_vm, new object?[] { null, false });
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    private void Handle(string args, bool typed)
    {
        var t = typeof(MainWindowViewModel);
        t.GetField("_configCommandTyped", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(_vm, typed);
        try { t.GetMethod("HandleConfigCommand", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_vm, new object[] { args }); }
        finally { t.GetField("_configCommandTyped", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(_vm, true); }
    }

    [Fact]
    public void An_untyped_set_of_a_player_only_key_is_refused_and_a_typed_one_goes_through()
    {
        Handle("lichruby evil.exe", typed: false);
        Assert.Equal("", _vm.Core!.Config.LichRubyPath);
        Assert.Contains(_vm.GameText.Lines, l => l.Text.Contains("[config] lichruby was not changed"));

        Handle("lichruby mine.exe", typed: true);
        Assert.Equal("mine.exe", _vm.Core.Config.LichRubyPath);

        Handle("showlinks off", typed: false);   // not player-only
        Assert.False(_vm.Core.Config.ShowLinks);
    }

    [Fact]
    public void An_untyped_load_keeps_the_player_only_keys()
    {
        var config = _vm.Core!.Config;
        Handle("lichruby mine.exe", typed: true);   // saves settings.cfg
        File.AppendAllLines(Path.Combine(config.ConfigDir, "settings.cfg"), new[] { "#config {lichruby} {evil.exe}" });

        Handle("load", typed: false);
        Assert.Equal("mine.exe", config.LichRubyPath);

        Handle("load", typed: true);
        Assert.Equal("evil.exe", config.LichRubyPath);
    }
}
