using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genie.Core.Commanding;
using Genie.Core.Config;
using Genie.Core.Highlights;
using Genie.Core.Persistence;
using Genie.Core.Presets;
using Genie.Core.Queue;
using Genie.Core.Runtime;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #534: the Genie 4 import, <c>#names save</c> and <c>#preset save</c>
/// write <c>names.cfg</c> / <c>presets.cfg</c>, and the connect load read only
/// the <c>.json</c> files, so those names and colours were gone after a
/// restart. They now load as the other nine rule types do: a folder's
/// <c>.json</c>, with a coexisting <c>.cfg</c> replayed over it, then the
/// character's over the shared. Saves write the character's own entries.
/// </summary>
public sealed class NamesPresetsCfgLoadTests : IDisposable
{
    private readonly string _root;
    private readonly GenieConfig _config;
    private readonly Host _host = new();
    private readonly CommandEngine _cmd;
    private readonly NameHighlightEngine _names = new();
    private readonly PresetEngine _presets = new();
    private readonly PersistenceService _p = new();

    public NamesPresetsCfgLoadTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "genie_534_" + Guid.NewGuid().ToString("N"));
        var lds = new LocalDirectoryService("Genie534Test", _root);
        lds.UseExplicitRoot(_root);
        _config = new GenieConfig(lds);
        _config.ApplyCharacterProfile("Tester", "acct");
        Directory.CreateDirectory(_config.ConfigDir);
        Directory.CreateDirectory(_config.ConfigProfileDir);
        _cmd = new CommandEngine(_config, new CommandQueue(), new EventQueue(), _host)
        {
            Names   = _names,
            Presets = _presets,
        };
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); } catch { }
    }

    private string Mine(string file)   => Path.Combine(_config.ConfigProfileDir, file);
    private string Shared(string file) => Path.Combine(_config.ConfigDir, file);

    /// <summary>A fresh window connecting the character: what is on disk only.</summary>
    private (NameHighlightEngine Names, PresetEngine Presets) Restart()
    {
        var names   = new NameHighlightEngine();
        var presets = new PresetEngine();
        LayeredRuleLoad.LoadNames(names, _p, _config.ConfigDir, _config.ConfigProfileDir);
        LayeredRuleLoad.LoadPresets(presets, _p, _config.ConfigDir, _config.ConfigProfileDir);
        return (names, presets);
    }

    // ── The issue's steps ────────────────────────────────────────────────

    [Fact]
    public void A_name_saved_with_names_save_is_there_after_a_restart()
    {
        _cmd.ProcessInput("#names add Bob Green");
        _cmd.ProcessInput("#names save");
        Assert.True(File.Exists(Mine("names.cfg")));
        Assert.False(File.Exists(Mine("names.json")));

        var (names, _) = Restart();

        var bob = names.Get("Bob");
        Assert.NotNull(bob);
        Assert.Equal("Green", bob!.ForegroundColor);
        Assert.Equal(RuleScope.Character, bob.Scope);
    }

    [Fact]
    public void A_colour_saved_with_preset_save_is_there_after_a_restart()
    {
        _cmd.ProcessInput("#preset speech Red");
        _cmd.ProcessInput("#preset save");

        var (_, presets) = Restart();

        Assert.Equal("Red", presets.Get("speech")!.ForegroundColor);
    }

    // ── Folder resolution, as for the other rule types ───────────────────

    [Fact]
    public void A_names_cfg_replaces_the_folders_names_json()
    {
        _p.SaveNames(Mine("names.json"), new[] { new NameRule("Old", "Blue") });
        File.WriteAllLines(Mine("names.cfg"), new[] { "#names add {New} {Gold} {}" });

        var (names, _) = Restart();

        Assert.Null(names.Get("Old"));
        Assert.Equal("Gold", names.Get("New")!.ForegroundColor);
    }

    [Fact]
    public void A_names_cfg_in_the_shared_folder_loads_as_shared()
    {
        // A Genie 4 import with the shared folder as its target.
        File.WriteAllLines(Shared("names.cfg"), new[] { "#names add {Ada} {Purple} {}" });

        var (names, _) = Restart();

        Assert.Equal(RuleScope.Global, names.Get("Ada")!.Scope);
        Assert.NotNull(names.Match("Ada waves."));
    }

    [Fact]
    public void The_characters_names_cfg_wins_over_a_shared_name()
    {
        _p.SaveNames(Shared("names.json"), new[] { new NameRule("Ada", "Purple") });
        File.WriteAllLines(Mine("names.cfg"), new[] { "#names add {Ada} {Gold} {}" });

        var (names, _) = Restart();

        Assert.Equal("Gold", names.Get("Ada")!.ForegroundColor);
        Assert.Equal(RuleScope.Character, names.Get("Ada")!.Scope);
    }

    [Fact]
    public void A_presets_cfg_overrides_the_json_id_by_id_and_keeps_the_highlight_line()
    {
        _p.SavePresets(Mine("presets.json"), new[]
        {
            new PresetRule { Id = "speech",   ForegroundColor = "Blue",  HighlightLine = true },
            new PresetRule { Id = "whispers", ForegroundColor = "Teal" },
        });
        File.WriteAllLines(Mine("presets.cfg"), new[] { "#preset {speech} {Red} {}" });

        var (_, presets) = Restart();

        var speech = presets.Get("speech")!;
        Assert.Equal(("Red", true, RuleScope.Character),
                     (speech.ForegroundColor, speech.HighlightLine, speech.Scope));
        Assert.Equal("Teal", presets.Get("whispers")!.ForegroundColor);
    }

    [Fact]
    public void A_shared_presets_cfg_loads_as_shared_and_leaves_the_rest_stock()
    {
        var stock = new PresetEngine().Get("thoughts")!.ForegroundColor;
        File.WriteAllLines(Shared("presets.cfg"), new[] { "#preset {speech} {Red} {}" });

        var (_, presets) = Restart();

        Assert.Equal(("Red", RuleScope.Global),
                     (presets.Get("speech")!.ForegroundColor, presets.Get("speech")!.Scope));
        Assert.Equal(stock, presets.Get("thoughts")!.ForegroundColor);
    }

    [Fact]
    public void An_unknown_preset_id_in_the_cfg_is_skipped()
    {
        File.WriteAllLines(Mine("presets.cfg"), new[] { "#preset {nosuchpreset} {Red} {}", "#preset {speech} {Red} {}" });

        var (_, presets) = Restart();

        Assert.Null(presets.Get("nosuchpreset"));
        Assert.Equal("Red", presets.Get("speech")!.ForegroundColor);
    }

    // ── Saves and loads with a shared layer ──────────────────────────────

    [Fact]
    public void Names_save_writes_only_the_characters_own_names()
    {
        _p.SaveNames(Shared("names.json"), new[] { new NameRule("Shared", "Purple") });
        LayeredRuleLoad.LoadNames(_names, _p, _config.ConfigDir, _config.ConfigProfileDir);
        _cmd.ProcessInput("#names add Mine Green");

        _cmd.ProcessInput("#names save");

        var lines = File.ReadAllLines(Mine("names.cfg"));
        Assert.Contains(lines, l => l.Contains("Mine"));
        Assert.DoesNotContain(lines, l => l.Contains("Shared"));
        var (names, _) = Restart();
        Assert.Equal(RuleScope.Global, names.Get("Shared")!.Scope);   // not turned into the character's
    }

    [Fact]
    public void Names_load_keeps_the_shared_names_it_does_not_replace()
    {
        _p.SaveNames(Shared("names.json"), new[] { new NameRule("Shared", "Purple") });
        File.WriteAllLines(Mine("names.cfg"), new[] { "#names add {Mine} {Green} {}" });
        LayeredRuleLoad.LoadNames(_names, _p, _config.ConfigDir, _config.ConfigProfileDir);

        _cmd.ProcessInput("#names load");

        Assert.Equal(RuleScope.Global, _names.Get("Shared")!.Scope);
        Assert.Equal("Green", _names.Get("Mine")!.ForegroundColor);
    }

    [Fact]
    public void Preset_save_leaves_a_shared_colour_out_of_the_characters_file()
    {
        _p.SavePresets(Shared("presets.json"), new[] { new PresetRule { Id = "speech", ForegroundColor = "Red" } });
        LayeredRuleLoad.LoadPresets(_presets, _p, _config.ConfigDir, _config.ConfigProfileDir);
        Assert.Equal(RuleScope.Global, _presets.Get("speech")!.Scope);

        _cmd.ProcessInput("#preset whispers Blue");

        _cmd.ProcessInput("#preset save");

        var lines = File.ReadAllLines(Mine("presets.cfg"));
        Assert.Contains(lines, l => l.Contains("whispers") && l.Contains("Blue"));
        Assert.DoesNotContain(lines, l => l.Contains("speech"));
        Assert.DoesNotContain(lines, l => l.Contains("thoughts"));   // stock colours aren't the character's either
    }

    /// <summary>Records what the engine echoes.</summary>
    private sealed class Host : ICommandHost
    {
        public List<string> Echoed { get; } = new();
                private readonly Dictionary<string, string> _globals = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyDictionary<string, string> GetGlobalVariables() => _globals;
        public string ExpandVariables(string text) => text;

        public void Echo(string text) => Echoed.Add(text);
        public void EchoTo(string text, string? window, string? color) { }
        public void EchoMain(string text, string? color, bool mono) { }
        public void EchoLink(string text, string command, string? window) { }
        public void EchoClear(string? window) { }
        public void WindowCommand(string sub, string window) { }
        public void SetStatusBar(string text, int index) { }
        public void SendToGame(string text, bool userInput = false, string origin = "", string? echoOverride = null) { }
        public void RunScript(string text) { }
        public void InjectParsedLine(string line) { }
        public void StopScript(string? name) { }
        public void StopAllScripts() { }
        public void PauseAllScripts() { }
        public void ResumeAllScripts() { }
        public void PauseScript(string? name) { }
        public void ResumeScript(string? name) { }
        public void SetTraceLevelAll(int level) { }
        public IReadOnlyList<string> RunningScripts() => Array.Empty<string>();
        public void SetGlobalVariable(string name, string value) => _globals[name] = value;
        public void RemoveGlobalVariable(string name) => _globals.Remove(name);
        public string SetLiveAudit(Genie.Core.Diagnostics.AuditMode mode) => string.Empty;
        public void EditScript(string name) { }
        public void LayoutCommand(string args) { }
        public void PluginCommand(string args) { }
        public void ConfigCommand(string args) { }
        public void MapperGoto(string args) { }
        public void MapperCommand(string args) { }
        public void MapperReset() { }
        public void PlaySound(string soundName) { }
        public void Speak(string text, bool urgent = false) { }
        public void TtsCommand(string args) { }
        public void FlashWindow() { }
        public void Connect(ConnectRequest request) { }
    }
}
