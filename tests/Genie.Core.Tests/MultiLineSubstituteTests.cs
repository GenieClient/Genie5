using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genie.Core.Commanding;
using Genie.Core.Config;
using Genie.Core.Persistence;
using Genie.Core.Queue;
using Genie.Core.Runtime;
using Genie.Core.Substitutes;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #22, Phase 3 — the <c>multiline</c> flag on substitute rules. A flagged
/// rule matches the preceding (displayed) lines joined to the current one and
/// rewrites ONLY the segment of each match that lies on the current line, with
/// <c>$1</c> group references honoured; earlier lines are never touched; the
/// unchanged case returns the same string reference (the display layer's
/// "did anything fire" test).
/// </summary>
public class MultiLineSubstituteTests : IDisposable
{
    private readonly string _root;
    private readonly GenieConfig _config;

    public MultiLineSubstituteTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "genie_mlsub_tests_" + Guid.NewGuid().ToString("N"));
        var lds = new LocalDirectoryService("GenieMultiLineSubTest", _root);
        lds.UseExplicitRoot(_root);
        _config = new GenieConfig(lds);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
        catch { /* best-effort temp cleanup */ }
    }

    private static SubstituteEngine Engine(bool on = true) => new() { MultiLineEnabled = on };

    // ── Engine semantics ────────────────────────────────────────────────────

    [Fact]
    public void Qualifying_previous_line_rewrites_the_current_line_only()
    {
        var e = Engine();
        // Rewrite "You feel dizzy" only when the previous line was the orb pulsing.
        e.AddRule(@"^The orb pulses\.\n^You feel dizzy", "You feel DIZZY (orb!)", multiLine: true);
        Assert.Equal("The orb pulses.", e.Apply("The orb pulses."));            // untouched, buffered
        Assert.Equal("You feel DIZZY (orb!).", e.Apply("You feel dizzy."));    // only the current-line segment
        Assert.Equal("You feel dizzy.", e.Apply("You feel dizzy."));           // orb is two lines back now
    }

    [Fact]
    public void Group_references_work_across_the_join()
    {
        var e = Engine();
        e.AddRule(@"^(\w+) arrives\.\n^(\w+) says", "$2 (after $1) says", multiLine: true);
        e.Apply("Bob arrives.");
        Assert.Equal("Al (after Bob) says hello.", e.Apply("Al says hello."));
    }

    [Fact]
    public void Match_wholly_in_earlier_lines_changes_nothing_and_keeps_the_reference()
    {
        var e = Engine();
        e.AddRule("arrives", "ARRIVES", multiLine: true);
        e.Apply("Bob arrives.");
        var line = "Nothing to see.";
        Assert.Same(line, e.Apply(line));
    }

    [Fact]
    public void Anchors_bind_per_line()
    {
        var e = Engine();
        e.AddRule("^second$", "SECOND", multiLine: true);
        e.Apply("first");
        Assert.Equal("SECOND", e.Apply("second"));
    }

    [Fact]
    public void Rules_chain_on_the_current_line_and_the_ring_holds_displayed_text()
    {
        var e = Engine();
        e.AddRule("north", "NORTH");                                   // plain rule first
        e.AddRule(@"^NORTH\n^then", "THEN", multiLine: true);           // sees the DISPLAYED previous line
        Assert.Equal("NORTH", e.Apply("north"));
        Assert.Equal("THEN south", e.Apply("then south"));
    }

    [Fact]
    public void WholeWord_and_MultiLine_combine()
    {
        var e = Engine();
        e.AddRule(@"take", "TAKE", wholeWord: true, multiLine: true);
        e.Apply("first");
        Assert.Equal("You TAKE a mistake.", e.Apply("You take a mistake."));
    }

    [Fact]
    public void Toggle_off_means_single_line_only_and_no_join()
    {
        var e = Engine(on: false);
        e.AddRule(@"^first\n^second", "X", multiLine: true);
        e.AddRule("^second$", "SECOND", multiLine: true);
        e.Apply("first");
        Assert.Equal("SECOND", e.Apply("second"));
        Assert.Equal(0, e.MultiLineJoins);
    }

    [Fact]
    public void No_multiline_rules_means_no_join()
    {
        var e = Engine();
        e.AddRule("a", "b");
        for (int i = 0; i < 20; i++) e.Apply("a a a");
        Assert.Equal(0, e.MultiLineJoins);
    }

    [Fact]
    public void Ring_is_fed_while_disabled_and_reset_forgets_it()
    {
        var e = Engine();
        e.AddRule(@"^first\n^second", "X", multiLine: true);
        e.Enabled = false;
        e.Apply("first");                        // buffered even though nothing applies
        e.Enabled = true;
        Assert.Equal("X", e.Apply("second"));

        e.Apply("first");
        e.ResetHistory();
        Assert.Equal("second", e.Apply("second"));
    }

    [Fact]
    public void Depth_bounds_the_reach()
    {
        var e = Engine();
        e.MultiLineDepth = 2;
        e.AddRule(@"one\n.*\n.*three", "THREE", multiLine: true);
        e.Apply("one"); e.Apply("two");
        Assert.Equal("three", e.Apply("three"));
        e.MultiLineDepth = 3;
        e.Apply("one"); e.Apply("two");
        Assert.Equal("THREE", e.Apply("three"));
    }

    // ── Command surface ─────────────────────────────────────────────────────

    private (FakeHost host, CommandEngine cmd, SubstituteEngine subs) MakeCmd(bool on = true)
    {
        var host = new FakeHost();
        var cmd  = new CommandEngine(_config, new CommandQueue(), new EventQueue(), host);
        var subs = Engine(on);
        cmd.Substitutes = subs;
        _config.MultiLine = on;
        return (host, cmd, subs);
    }

    [Fact]
    public void Add_and_implicit_forms_accept_both_keywords_in_any_order()
    {
        var (_, cmd, subs) = MakeCmd();
        cmd.ProcessInput("#substitute add {a} {A} multiline");
        cmd.ProcessInput("#substitute add {b} {B} {cls} wholeword multiline");
        cmd.ProcessInput("#substitute add {c} {C} multiline wholeword {cls2}");
        cmd.ProcessInput("#substitute {d} {D} multiline");
        cmd.ProcessInput("#substitute {e} {E} wholeword");           // implicit form used to ignore this
        cmd.ProcessInput("#substitute add {f} {F}");
        var r = subs.Rules.ToDictionary(x => x.Pattern);
        Assert.True(r["a"].MultiLine);  Assert.False(r["a"].WholeWord);
        Assert.True(r["b"].MultiLine);  Assert.True(r["b"].WholeWord);  Assert.Equal("cls",  r["b"].ClassName);
        Assert.True(r["c"].MultiLine);  Assert.True(r["c"].WholeWord);  Assert.Equal("cls2", r["c"].ClassName);
        Assert.True(r["d"].MultiLine);
        Assert.True(r["e"].WholeWord);  Assert.False(r["e"].MultiLine);
        Assert.False(r["f"].MultiLine); Assert.False(r["f"].WholeWord);
    }

    [Fact]
    public void List_shows_both_tags_and_the_hint_echoes_when_off()
    {
        var (host, cmd, _) = MakeCmd(on: false);
        cmd.ProcessInput("#substitute add {a} {A} wholeword multiline");
        Assert.Contains(host.Echoes, e => e.Contains("#config multiline on"));
        host.Echoes.Clear();
        cmd.ProcessInput("#substitute");
        Assert.Contains(host.Echoes, e => e.StartsWith("a → A") && e.Contains("(wholeword)") && e.Contains("(multiline)"));
    }

    // ── Persistence ─────────────────────────────────────────────────────────

    [Fact]
    public void Cfg_save_load_round_trips_both_flags()
    {
        var (_, cmd, subs) = MakeCmd();
        cmd.ProcessInput("#substitute add {^a$} {A} wholeword multiline");
        cmd.ProcessInput("#substitute add {^b$} {B}");
        var lines = CfgFormat.SubstituteLines(subs.Rules).ToList();
        Assert.EndsWith(" wholeword multiline", lines[0]);
        Assert.DoesNotContain("multiline", lines[1]);

        cmd.ProcessInput("#substitute save");
        subs.Clear();
        cmd.ProcessInput("#substitute load");
        var a = subs.Rules.First(r => r.Pattern == "^a$");
        Assert.True(a.MultiLine); Assert.True(a.WholeWord);
        Assert.False(subs.Rules.First(r => r.Pattern == "^b$").MultiLine);
    }

    [Fact]
    public void Json_round_trips_and_older_files_load_as_false()
    {
        var dir = Path.Combine(_root, "json"); Directory.CreateDirectory(dir);
        var svc  = new PersistenceService();
        var path = Path.Combine(dir, "substitutes.json");

        var e = new SubstituteEngine();
        e.AddRule("a", "A", multiLine: true);
        svc.SaveSubstitutes(path, e.Rules);
        Assert.True(svc.LoadSubstitutes(path).Single().MultiLine);

        File.WriteAllText(path, """[{"Pattern":"old","Replacement":"x","IsEnabled":true}]""");
        Assert.False(svc.LoadSubstitutes(path).Single().MultiLine);
    }

    private sealed class FakeHost : ICommandHost
    {
        public List<string> Echoes { get; } = new();
        public Dictionary<string, string> Globals { get; } = new();
        public IReadOnlyDictionary<string, string> GetGlobalVariables() => Globals;
        public string ExpandVariables(string text) => text;
        public void SendToGame(string text, bool userInput = false, string origin = "", string? echoOverride = null) { }
        public void PlaySound(string soundName) { }
        public void Echo(string text) => Echoes.Add(text);
        public void EchoTo(string text, string? window, string? color) => Echoes.Add(text);
        public void EchoMain(string text, string? color, bool mono) => Echoes.Add(text);
        public void EchoLink(string text, string command, string? window) { }
        public void EchoClear(string? window) { }
        public void WindowCommand(string sub, string window) { }
        public void SetStatusBar(string text, int index) { }
        public void RunScript(string text) { }
        public void InjectParsedLine(string line) { }
        public void StopScript(string? name) { }
        public void PauseScript(string? name) { }
        public void ResumeScript(string? name) { }
        public void StopAllScripts() { }
        public void PauseAllScripts() { }
        public void ResumeAllScripts() { }
        public void SetTraceLevelAll(int level) { }
        public IReadOnlyList<string> RunningScripts() => Array.Empty<string>();
        public void SetGlobalVariable(string name, string value) => Globals[name] = value;
        public void RemoveGlobalVariable(string name) => Globals.Remove(name);
        public string SetLiveAudit(Genie.Core.Diagnostics.AuditMode mode) => string.Empty;
        public void EditScript(string name) { }
        public void LayoutCommand(string args) { }
        public void PluginCommand(string args) { }
        public void ConfigCommand(string args) { }
        public void MapperGoto(string args) { }
        public void MapperCommand(string args) { }
        public void MapperReset() { }
        public void Speak(string text, bool urgent = false) { }
        public void TtsCommand(string args) { }
        public void FlashWindow() { }
        public void Connect(ConnectRequest request) { }
    }
}
