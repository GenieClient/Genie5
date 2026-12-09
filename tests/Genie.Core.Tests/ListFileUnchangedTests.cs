using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genie.Core.Aliases;
using Genie.Core.Classes;
using Genie.Core.Commanding;
using Genie.Core.Config;
using Genie.Core.Gags;
using Genie.Core.Highlights;
using Genie.Core.Macros;
using Genie.Core.Persistence;
using Genie.Core.Presets;
using Genie.Core.Queue;
using Genie.Core.Runtime;
using Genie.Core.Shunts;
using Genie.Core.Substitutes;
using Genie.Core.Triggers;
using Genie.Core.Variables;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// A typed save (<c>#save all</c>, <c>#trigger save</c> and the rest) leaves a
/// list alone when the character's folder already holds it. The folder keeps
/// such a list as <c>.json</c>; a <c>.cfg</c> written beside it is the one that
/// loads from then on, and a <c>.cfg</c> line has no place for Enabled, case
/// sensitivity or a highlight's windows. So a rule switched off in the
/// Configuration window came back switched on at the next connect, after a
/// script's <c>put #save all</c>.
/// </summary>
public class ListFileUnchangedTests : IDisposable
{
    private readonly string _root;
    private readonly GenieConfig _config;
    private readonly Host _host = new();
    private readonly CommandEngine _cmd;
    private readonly HighlightEngine _highlights = new();
    private readonly AliasEngine _aliases = new();
    private readonly MacroEngine _macros = new();
    private readonly ClassEngine _classes = new();
    private readonly GagEngine _gags = new();
    private readonly SubstituteEngine _subs = new();
    private readonly ShuntEngine _shunts = new();
    private readonly NameHighlightEngine _names = new();
    private readonly PresetEngine _presets = new();
    private readonly VariableEngine _vars = new();
    private readonly TriggerEngineFinal _triggers;
    private readonly PersistenceService _p = new();

    public ListFileUnchangedTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "genie_listunchanged_tests_" + Guid.NewGuid().ToString("N"));
        var lds = new LocalDirectoryService("GenieListUnchangedTest", _root);
        lds.UseExplicitRoot(_root);
        _config = new GenieConfig(lds);
        _cmd = new CommandEngine(_config, new CommandQueue(), new EventQueue(), _host);
        _triggers = new TriggerEngineFinal(_host, _cmd);
        _cmd.Highlights = _highlights;
        _cmd.Aliases = _aliases;
        _cmd.Macros = _macros;
        _cmd.Classes = _classes;
        _cmd.Gags = _gags;
        _cmd.Substitutes = _subs;
        _cmd.Shunts = _shunts;
        _cmd.Names = _names;
        _cmd.Presets = _presets;
        _cmd.Variables = _vars;
        _cmd.Triggers = _triggers;
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
        catch { /* best-effort temp cleanup */ }
    }

    private string Mine(string file) => Path.Combine(_config.ConfigProfileDir, file);
    private string Shared(string file) => Path.Combine(_config.ConfigDir, file);

    private string[] Files(string dir) => Directory.Exists(dir)
        ? Directory.GetFiles(dir).Select(f => Path.GetFileName(f)).OrderBy(n => n).ToArray()
        : Array.Empty<string>();

    private List<string> Said(Action act)
    {
        _host.Echoed.Clear();
        act();
        return _host.Echoed.ToList();
    }

    /// <summary>A shared Config folder and the character's own, loaded as at a
    /// connect.</summary>
    private void Connect()
    {
        _config.ApplyCharacterProfile("Tester", "acct");
        LayeredRuleLoad.ApplyLayered(
            LayeredRuleLoad.BuildEffectiveScope(_config.ConfigDir, _p),
            LayeredRuleLoad.BuildEffectiveScope(_config.ConfigProfileDir, _p),
            highlights: _highlights, triggers: _triggers, substitutes: _subs, gags: _gags,
            aliases: _aliases, macros: _macros, classes: _classes, variables: _vars.Store,
            shunts: _shunts);
    }

    private void SharedHighlight(string pattern, string colour)
    {
        var e = new HighlightEngine();
        e.AddRule(pattern, colour);
        Directory.CreateDirectory(_config.ConfigDir);
        _p.SaveHighlights(Shared("highlights.json"), e.Rules);
    }

    /// <summary>The character's folder as a connect would read it.</summary>
    private LayeredRuleLoad.EffectiveScope Folder() =>
        LayeredRuleLoad.BuildEffectiveScope(_config.ConfigProfileDir, _p);

    [Fact]
    public void A_list_with_nothing_of_the_characters_own_gets_no_file()
    {
        SharedHighlight("everyone", "red");
        Connect();
        var before = Files(_config.ConfigProfileDir);

        var said = Said(() =>
        {
            foreach (var list in new[] { "highlight", "alias", "class", "trigger", "macro", "substitute", "gag", "shunt" })
                _cmd.ProcessInput($"#{list} save");
        });

        Assert.Equal(before, Files(_config.ConfigProfileDir));
        Assert.Equal(8, said.Count(l => l.EndsWith(" Saved")));
    }

    [Fact]
    public void A_list_the_folder_already_holds_as_json_gets_no_second_file()
    {
        _config.ApplyCharacterProfile("Tester", "acct");
        var e = new MacroEngine();
        e.Add("F2", "look");
        _p.SaveMacros(Mine("macros.json"), e.Rules);
        Connect();

        _cmd.ProcessInput("#macro save");
        Assert.False(File.Exists(Mine("macros.cfg")));

        // A macro made since is something to save.
        _cmd.ProcessInput("#macro add {F3} {exp}");
        _cmd.ProcessInput("#macro save");
        var saved = File.ReadAllText(Mine("macros.cfg"));
        Assert.Contains("F2", saved);
        Assert.Contains("F3", saved);
    }

    [Fact]
    public void A_rule_switched_off_in_the_folder_stays_off_after_a_save()
    {
        _config.ApplyCharacterProfile("Tester", "acct");
        var t = new TriggerEngineFinal();
        t.AddTrigger("savetest", "#echo fired", isEnabled: false);
        _p.SaveTriggers(Mine("triggers.json"), t.Triggers);
        var h = new HighlightEngine();
        h.AddRule("in one window", "blue", caseSensitive: true, windows: new[] { "experience" });
        _p.SaveHighlights(Mine("highlights.json"), h.Rules);
        Connect();
        Assert.False(_triggers.Triggers.Single().IsEnabled);

        _cmd.ProcessInput("#save all");

        Assert.False(File.Exists(Mine("triggers.cfg")));
        Assert.False(File.Exists(Mine("highlights.cfg")));
        var next = Folder();
        Assert.False(next.Triggers.Triggers.Single().IsEnabled);
        var rule = next.Highlights.Rules.Single();
        Assert.True(rule.CaseSensitive);
        Assert.Equal(new[] { "experience" }, rule.Windows);
    }

    [Fact]
    public void A_save_all_makes_no_file_in_a_folder_that_holds_its_lists_as_json()
    {
        _config.ApplyCharacterProfile("Tester", "acct");
        var m = new MacroEngine();
        m.Add("F2", "look");
        _p.SaveMacros(Mine("macros.json"), m.Rules);
        var a = new AliasEngine();
        a.AddAlias("k", "kick", isEnabled: false);
        _p.SaveAliases(Mine("aliases.json"), a.Aliases);
        var g = new GagEngine();
        g.AddRule("noise", isEnabled: false);
        _p.SaveGags(Mine("gags.json"), g.Rules);
        Connect();
        var before = Files(_config.ConfigProfileDir);

        _cmd.ProcessInput("#save vars aliases classes triggers macros subs gags highlights shunts");

        Assert.Equal(before, Files(_config.ConfigProfileDir));
    }

    [Fact]
    public void A_list_that_has_a_cfg_is_still_written()
    {
        _config.ApplyCharacterProfile("Tester", "acct");
        Directory.CreateDirectory(_config.ConfigProfileDir);
        File.WriteAllText(Mine("aliases.cfg"), "#alias add {k} {kick}\n");
        Connect();

        _cmd.ProcessInput("#alias remove {k}");
        _cmd.ProcessInput("#alias save");

        // Removing the last entry sticks: the file is there, and empty.
        Assert.True(File.Exists(Mine("aliases.cfg")));
        Assert.DoesNotContain("kick", File.ReadAllText(Mine("aliases.cfg")));
    }

    [Fact]
    public void With_one_folder_a_rule_switched_off_stays_off_after_a_save()
    {
        // No character folder: the shared Config is the only layer, as for a
        // session that is not connected or has no account name.
        Directory.CreateDirectory(_config.ConfigDir);
        var t = new TriggerEngineFinal();
        t.AddTrigger("savetest", "#echo fired", isEnabled: false);
        _p.SaveTriggers(Shared("triggers.json"), t.Triggers);
        LayeredRuleLoad.ApplyLayered(LayeredRuleLoad.BuildEffectiveScope(_config.ConfigDir, _p), null,
                                     triggers: _triggers);
        Assert.False(_triggers.Triggers.Single().IsEnabled);

        _cmd.ProcessInput("#save all");

        Assert.False(File.Exists(Shared("triggers.cfg")));
        var next = LayeredRuleLoad.BuildEffectiveScope(_config.ConfigDir, _p);
        Assert.False(next.Triggers.Triggers.Single().IsEnabled);
    }

    [Fact]
    public void With_one_folder_a_list_the_folder_does_not_hold_is_written_as_before()
    {
        Directory.CreateDirectory(_config.ConfigDir);

        // A rule made by a typed command is in no file yet.
        _cmd.ProcessInput("#alias add {k} {kick}");
        _cmd.ProcessInput("#alias save");

        Assert.Contains("kick", File.ReadAllText(Path.Combine(_config.ConfigProfileDir, "aliases.cfg")));
    }

    [Fact]
    public void With_one_folder_an_empty_list_gets_no_file()
    {
        Directory.CreateDirectory(_config.ConfigDir);

        var said = Said(() => _cmd.ProcessInput("#save all"));

        Assert.Contains("Gags Saved", said);
        foreach (var list in new[] { "aliases", "gags", "highlights", "macros", "shunts", "substitutes", "triggers" })
            Assert.False(File.Exists(Shared(list + ".cfg")), list + ".cfg");

        // An empty .cfg is not harmless. The Configuration window rewrites a
        // .cfg that exists beside the .json it saves, and the .cfg is the one
        // that loads. So a gag made there afterwards, switched off:
        var g = new GagEngine();
        g.AddRule("noise", isEnabled: false);
        _p.SaveGags(Shared("gags.json"), g.Rules);
        if (File.Exists(Shared("gags.cfg")))
            ConfigPersistence.WriteLines(Shared("gags.cfg"), CfgFormat.GagLines(g.Rules));

        Assert.False(LayeredRuleLoad.BuildEffectiveScope(_config.ConfigDir, _p).Gags.Rules.Single().IsEnabled);
    }

    [Fact]
    public void With_one_folder_a_list_emptied_by_a_typed_command_is_still_written()
    {
        Directory.CreateDirectory(_config.ConfigDir);
        var g = new GagEngine();
        g.AddRule("noise");
        _p.SaveGags(Shared("gags.json"), g.Rules);
        LayeredRuleLoad.ApplyLayered(LayeredRuleLoad.BuildEffectiveScope(_config.ConfigDir, _p), null, gags: _gags);

        _cmd.ProcessInput("#gag clear");
        _cmd.ProcessInput("#save all");

        // Without the empty .cfg the gag would be back from the .json.
        Assert.Empty(LayeredRuleLoad.BuildEffectiveScope(_config.ConfigDir, _p).Gags.Rules);
    }

    // ── A .cfg that is already there (public #460, the two cases left) ───────
    // A .cfg beside a .json is the one that loads, and its lines hold no
    // switch, no case sensitivity and no windows. Those now come from the
    // .json, for each rule the two files describe alike.

    /// <summary>One switched-off, case-sensitive rule of every kind, saved as
    /// the Configuration window saves it: the .json, and the .cfg beside it.</summary>
    private void SeedOffRulesInBothFiles()
    {
        _config.ApplyCharacterProfile("Tester", "acct");
        Directory.CreateDirectory(_config.ConfigProfileDir);

        var t = new TriggerEngineFinal();
        t.AddTrigger("savetest", "#echo fired", caseSensitive: true, isEnabled: false);
        _p.SaveTriggers(Mine("triggers.json"), t.Triggers);
        File.WriteAllLines(Mine("triggers.cfg"), CfgFormat.TriggerLines(t.Triggers));

        var h = new HighlightEngine();
        h.AddRule("gold", "Yellow", caseSensitive: true, isEnabled: false, windows: new[] { "combat" });
        _p.SaveHighlights(Mine("highlights.json"), h.Rules);
        File.WriteAllLines(Mine("highlights.cfg"), CfgFormat.HighlightLines(h.Rules));

        var s = new SubstituteEngine();
        s.AddRule("colour", "color", caseSensitive: true, isEnabled: false);
        _p.SaveSubstitutes(Mine("substitutes.json"), s.Rules);
        File.WriteAllLines(Mine("substitutes.cfg"), CfgFormat.SubstituteLines(s.Rules));

        var g = new GagEngine();
        g.AddRule("noise", caseSensitive: true, isEnabled: false);
        _p.SaveGags(Mine("gags.json"), g.Rules);
        File.WriteAllLines(Mine("gags.cfg"), CfgFormat.GagLines(g.Rules));

        var sh = new ShuntEngine();
        sh.AddRule("whispers", "talk", caseSensitive: true, isEnabled: false);
        _p.SaveShunts(Mine("shunts.json"), sh.Rules);
        File.WriteAllLines(Mine("shunts.cfg"), CfgFormat.ShuntLines(sh.Rules));

        var a = new AliasEngine();
        a.AddAlias("l", "look", isEnabled: false);
        _p.SaveAliases(Mine("aliases.json"), a.Aliases);
        File.WriteAllLines(Mine("aliases.cfg"), CfgFormat.AliasLines(a.Aliases));
    }

    [Fact]
    public void A_cfg_beside_a_json_loads_with_the_switch_case_and_windows_the_json_holds()
    {
        SeedOffRulesInBothFiles();

        var f = Folder();

        var t = f.Triggers.Triggers.Single();
        Assert.False(t.IsEnabled);
        Assert.True(t.CaseSensitive);

        var h = f.Highlights.Rules.Single();
        Assert.False(h.IsEnabled);
        Assert.True(h.CaseSensitive);
        Assert.Equal(new[] { "combat" }, h.Windows);

        var s = f.Substitutes.Rules.Single();
        Assert.False(s.IsEnabled);
        Assert.True(s.CaseSensitive);

        var g = f.Gags.Rules.Single();
        Assert.False(g.IsEnabled);
        Assert.True(g.CaseSensitive);

        var sh = f.Shunts.Rules.Single();
        Assert.False(sh.IsEnabled);
        Assert.True(sh.CaseSensitive);

        Assert.False(f.Aliases.Aliases.Single().IsEnabled);
    }

    [Fact]
    public void A_trigger_typed_before_the_save_is_on_and_the_one_switched_off_stays_off()
    {
        _config.ApplyCharacterProfile("Tester", "acct");
        Directory.CreateDirectory(_config.ConfigProfileDir);
        var e = new TriggerEngineFinal();
        e.AddTrigger("savetest", "#echo fired", isEnabled: false);
        _p.SaveTriggers(Mine("triggers.json"), e.Triggers);
        Connect();

        _cmd.ProcessInput("#trigger add {another} {#echo two}");
        _cmd.ProcessInput("#save all");

        // The typed trigger is something to save, so there is a .cfg now.
        Assert.True(File.Exists(Mine("triggers.cfg")));
        var loaded = Folder().Triggers.Triggers;
        Assert.Equal(new[] { "savetest", "another" }, loaded.Select(t => t.Pattern));
        Assert.False(loaded[0].IsEnabled);
        Assert.True(loaded[1].IsEnabled);
    }

    [Fact]
    public void A_typed_load_in_a_session_keeps_them_too()
    {
        SeedOffRulesInBothFiles();
        Connect();

        foreach (var list in new[] { "trigger", "highlight", "substitute", "gag", "shunt", "alias" })
            _cmd.ProcessInput($"#{list} load");

        Assert.False(_triggers.Triggers.Single().IsEnabled);
        Assert.True(_triggers.Triggers.Single().CaseSensitive);
        Assert.False(_highlights.Rules.Single().IsEnabled);
        Assert.Equal(new[] { "combat" }, _highlights.Rules.Single().Windows);
        Assert.False(_subs.Rules.Single().IsEnabled);
        Assert.False(_gags.Rules.Single().IsEnabled);
        Assert.False(_shunts.Rules.Single().IsEnabled);
        Assert.False(_aliases.Aliases.Single().IsEnabled);
    }

    [Fact]
    public void A_rule_typed_again_with_another_action_is_a_new_rule_and_loads_switched_on()
    {
        _config.ApplyCharacterProfile("Tester", "acct");
        Directory.CreateDirectory(_config.ConfigProfileDir);
        var e = new TriggerEngineFinal();
        e.AddTrigger("savetest", "#echo fired", caseSensitive: true, isEnabled: false);
        _p.SaveTriggers(Mine("triggers.json"), e.Triggers);
        File.WriteAllLines(Mine("triggers.cfg"), new[] { "#trigger add {savetest} {#echo something else}" });

        var t = Folder().Triggers.Triggers.Single();

        Assert.True(t.IsEnabled);
        Assert.False(t.CaseSensitive);
        Assert.Equal("#echo something else", t.Action);
    }

    [Fact]
    public void The_cfg_still_decides_which_rules_there_are_and_their_order()
    {
        _config.ApplyCharacterProfile("Tester", "acct");
        Directory.CreateDirectory(_config.ConfigProfileDir);
        var e = new TriggerEngineFinal();
        e.AddTrigger("one", "#echo 1");
        e.AddTrigger("two", "#echo 2", caseSensitive: true);
        e.AddTrigger("three", "#echo 3", isEnabled: false);
        e.AddTrigger("dropped", "#echo gone", isEnabled: false);
        _p.SaveTriggers(Mine("triggers.json"), e.Triggers);
        File.WriteAllLines(Mine("triggers.cfg"), new[]
        {
            "#trigger add {three} {#echo 3}",
            "#trigger add {new} {#echo n}",
            "#trigger add {two} {#echo 2}",
            "#trigger add {one} {#echo 1}",
        });

        var loaded = Folder().Triggers.Triggers;

        // "dropped" is in the .json only: the .cfg left it out, so it is gone.
        Assert.Equal(new[] { "three", "new", "two", "one" }, loaded.Select(t => t.Pattern));
        Assert.Equal(new[] { false, true, true, true }, loaded.Select(t => t.IsEnabled));
        Assert.Equal(new[] { false, false, true, false }, loaded.Select(t => t.CaseSensitive));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json at all {")]
    [InlineData("[]")]
    public void With_no_json_to_go_by_the_cfg_loads_as_its_lines_give_it(string? json)
    {
        _config.ApplyCharacterProfile("Tester", "acct");
        Directory.CreateDirectory(_config.ConfigProfileDir);
        if (json is not null)
        {
            File.WriteAllText(Mine("triggers.json"), json);
            File.WriteAllText(Mine("highlights.json"), json);
            File.WriteAllText(Mine("aliases.json"), json);
        }
        File.WriteAllLines(Mine("triggers.cfg"), new[] { "#trigger add {savetest} {#echo fired}" });
        File.WriteAllLines(Mine("highlights.cfg"), new[] { "#highlight add {gold} {Yellow} {} {String} {} {} {}" });
        File.WriteAllLines(Mine("aliases.cfg"), new[] { "#alias add {l} {look}" });

        var f = Folder();

        Assert.True(f.Triggers.Triggers.Single().IsEnabled);
        Assert.True(f.Highlights.Rules.Single().IsEnabled);
        Assert.Empty(f.Highlights.Rules.Single().Windows);
        Assert.True(f.Aliases.Aliases.Single().IsEnabled);
    }

    [Fact]
    public void An_alias_load_leaves_an_alias_the_file_did_not_name_as_it_is()
    {
        _config.ApplyCharacterProfile("Tester", "acct");
        Directory.CreateDirectory(_config.ConfigProfileDir);
        var e = new AliasEngine();
        e.AddAlias("l", "look", isEnabled: false);
        e.AddAlias("typed", "exp", isEnabled: false);
        _p.SaveAliases(Mine("aliases.json"), e.Aliases);
        File.WriteAllLines(Mine("aliases.cfg"), new[] { "#alias add {l} {look}" });

        // In the session under the same name and expansion as the .json's
        // switched-off entry, but not something this load made.
        _aliases.AddAlias("typed", "exp");
        _cmd.ProcessInput("#alias load");

        Assert.False(_aliases.Aliases.Single(a => a.Name == "l").IsEnabled);
        Assert.True(_aliases.Aliases.Single(a => a.Name == "typed").IsEnabled);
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
