using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Genie.Plugins;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #581 — plugins hear about variable changes made through
/// <c>#var</c>, <c>#tvar</c>, <c>#math</c>, <c>#unvar</c> and <c>#untvar</c>,
/// as Genie 4's <c>VariableChanged</c> told them about <c>#var</c>,
/// <c>#tvar</c> and <c>#math</c>. Only a real change is reported, with the
/// name (no <c>$</c>) and the new value, empty when the variable was removed.
/// </summary>
public class PluginVariableChangedTests : IAsyncDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gc_pluginvar_" + Guid.NewGuid().ToString("N"));
    private readonly GenieCore _core;
    private readonly Recorder _plugin = new();

    public PluginVariableChangedTests()
    {
        Directory.CreateDirectory(_dir);
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        Assert.True(_core.Plugins.Register(_plugin));
    }

    public async ValueTask DisposeAsync()
    {
        await _core.DisposeAsync();
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    private sealed class Recorder : IGeniePlugin
    {
        public List<(string Name, string Value)> Changes { get; } = new();
        public string Id => "test.recorder";
        public string Name => "Recorder";
        public string Version => "1.0";
        public string Author => "tests";
        public string Description => "";
        public string MinHostVersion => "";
        public bool Enabled { get; set; } = true;
        public void Initialize(IPluginHost host) { }
        public void Shutdown() { }
        public string? OnGameText(string text, string stream) => text;
        public string? OnInput(string input) => input;
        public void OnXml(string xml) { }
        public void OnCommandSent(string command) { }
        public void OnPrompt() { }
        public void OnVariableChanged(string name, string value)
        {
            if (name != "connected") Changes.Add((name, value));
        }
    }

    private (string, string)[] Changes => _plugin.Changes.ToArray();

    [Fact]
    public void Var_sets_are_reported_with_the_name_and_value()
    {
        _core.ProcessInput("#var target rat");
        _core.ProcessInput("#var set target goblin");
        _core.ProcessInput("#var add target troll");

        Assert.Equal(new[] { ("target", "rat"), ("target", "goblin"), ("target", "troll") }, Changes);
    }

    [Fact]
    public void Setting_the_same_value_again_is_not_reported()
    {
        _core.ProcessInput("#var target rat");
        _core.ProcessInput("#var target rat");
        _core.ProcessInput("#var target rat");

        Assert.Single(Changes);
    }

    [Fact]
    public void Math_is_reported()
    {
        _core.ProcessInput("#var kills 1");
        _core.ProcessInput("#math kills add 2");
        _core.ProcessInput("#math kills add 0");   // no change

        Assert.Equal(new[] { ("kills", "1"), ("kills", "3") }, Changes);
    }

    [Fact]
    public void Tvar_and_untvar_are_reported()
    {
        _core.ProcessInput("#tvar hunting 1");
        _core.ProcessInput("#tvar hunting 1");
        _core.ProcessInput("#untvar hunting");

        Assert.Equal(new[] { ("hunting", "1"), ("hunting", "") }, Changes);
    }

    [Fact]
    public void Unvar_reports_an_empty_value_and_nothing_for_a_missing_name()
    {
        _core.ProcessInput("#var target rat");
        _core.ProcessInput("#unvar target");
        _core.ProcessInput("#unvar target");
        _core.ProcessInput("#var remove nosuchvar");

        Assert.Equal(new[] { ("target", "rat"), ("target", "") }, Changes);
    }

    [Fact]
    public void A_script_put_is_reported_too()
    {
        Directory.CreateDirectory(_core.Config.ScriptDir);
        File.WriteAllText(Path.Combine(_core.Config.ScriptDir, "pv.cmd"),
            "put #var mode hunt\nput #var mode hunt\nput #math count add 5\n");
        Assert.True(_core.Scripts.TryStart("pv", Array.Empty<string>()));
        for (int i = 0; i < 50; i++) _core.Scripts.Tick();

        Assert.Equal(new[] { ("mode", "hunt"), ("count", "5") }, Changes);
    }

    [Fact]
    public void A_disabled_plugin_hears_nothing()
    {
        _plugin.Enabled = false;
        _core.ProcessInput("#var target rat");

        Assert.Empty(Changes);
    }
}
