using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genie.Core.Commanding;
using Genie.Core.Config;
using Genie.Core.Gags;
using Genie.Core.Persistence;
using Genie.Core.Queue;
using Genie.Core.Rules;
using Genie.Core.Runtime;
using Genie.Core.Triggers;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #22 — per-rule opt-in <c>multiline</c> matching (Phase 1: triggers +
/// gags, the shared <see cref="LineRing"/>, the master toggle and the depth knob).
/// A flagged rule runs against the last N lines joined with newlines; only a
/// match that touches the CURRENT line counts (anti-refire); <c>^</c>/<c>$</c>
/// anchor per line. The master toggle defaults OFF.
/// </summary>
public class MultiLineRulesTests : IDisposable
{
    private readonly string _root;
    private readonly GenieConfig _config;

    public MultiLineRulesTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "genie_multiline_tests_" + Guid.NewGuid().ToString("N"));
        var lds = new LocalDirectoryService("GenieMultiLineTest", _root);
        lds.UseExplicitRoot(_root);
        _config = new GenieConfig(lds);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
        catch { /* best-effort temp cleanup */ }
    }

    private (FakeCommandHost host, CommandEngine cmd, TriggerEngineFinal trig, GagEngine gags) Make(bool multiLineOn = true)
    {
        var host = new FakeCommandHost();
        var cmd  = new CommandEngine(_config, new CommandQueue(), new EventQueue(), host);
        var trig = new TriggerEngineFinal(host, cmd) { MultiLineEnabled = multiLineOn };
        var gags = new GagEngine { MultiLineEnabled = multiLineOn };
        cmd.Triggers = trig;
        cmd.Gags     = gags;
        _config.MultiLine = multiLineOn;
        return (host, cmd, trig, gags);
    }

    // ── LineRing ────────────────────────────────────────────────────────────

    [Fact]
    public void Ring_keeps_the_newest_lines_oldest_first()
    {
        var ring = new LineRing(3);
        foreach (var l in new[] { "a", "b", "c", "d", "e" }) ring.Push(l);
        Assert.Equal(3, ring.Count);
        Assert.Equal(new[] { "c", "d", "e" }, Enumerable.Range(0, 3).Select(ring.At));
        var joined = ring.Join(out var tail);
        Assert.Equal("c\nd\ne", joined);
        Assert.Equal(4, tail);
        Assert.Equal("e", joined[tail..]);
    }

    [Fact]
    public void Ring_resize_keeps_the_newest_lines()
    {
        var ring = new LineRing(5);
        foreach (var l in new[] { "1", "2", "3", "4", "5", "6" }) ring.Push(l);
        ring.Depth = 3;                       // shrink → keep 4,5,6
        Assert.Equal(new[] { "4", "5", "6" }, Enumerable.Range(0, ring.Count).Select(ring.At));
        ring.Depth = 10;                      // grow → same content, room for more
        ring.Push("7");
        Assert.Equal(new[] { "4", "5", "6", "7" }, Enumerable.Range(0, ring.Count).Select(ring.At));
        Assert.Equal(2, new LineRing(0).Depth);   // clamped low
        Assert.Equal(50, new LineRing(999).Depth); // clamped high
    }

    [Fact]
    public void JoinNewest_and_NewestToArray_take_from_the_tail()
    {
        var ring = new LineRing(4);
        foreach (var l in new[] { "a", "b", "c", "d", "e" }) ring.Push(l);   // holds b c d e
        Assert.Equal("d\ne", ring.JoinNewest(2));
        Assert.Equal("e",    ring.JoinNewest(1));
        Assert.Equal("b\nc\nd\ne", ring.JoinNewest(99));                    // clamped to Count
        Assert.Equal("", ring.JoinNewest(0));
        Assert.Equal(new[] { "c", "d", "e" }, ring.NewestToArray(3));
        Assert.Empty(ring.NewestToArray(0));
        Assert.Empty(new LineRing(3).NewestToArray(2));
    }

    [Fact]
    public void IntersectsTail_counts_only_matches_touching_the_current_line()
    {
        // joined = "abc\nxyz", tail starts at 4
        Assert.False(LineRing.IntersectsTail(0, 3, 4));   // wholly earlier
        Assert.True (LineRing.IntersectsTail(2, 3, 4));   // spans the join
        Assert.True (LineRing.IntersectsTail(4, 3, 4));   // wholly in the tail
        Assert.False(LineRing.IntersectsTail(3, 0, 4));   // zero-width before the tail
        Assert.True (LineRing.IntersectsTail(4, 0, 4));   // zero-width at the tail start
    }

    // ── Triggers ────────────────────────────────────────────────────────────

    [Fact]
    public void MultiLine_trigger_fires_once_when_the_pattern_spans_two_lines()
    {
        var (host, _, trig, _) = Make();
        trig.AddTrigger(@"^You hear a click\.\n^A dart flies", "echo TRAP", multiLine: true);
        trig.ProcessLine("You hear a click.");
        Assert.Empty(host.GameCommands);
        trig.ProcessLine("A dart flies out of the wall!");
        Assert.Equal(new[] { "echo TRAP" }, host.GameCommands);
    }

    [Fact]
    public void MultiLine_trigger_does_not_refire_on_later_lines()
    {
        var (host, _, trig, _) = Make();
        trig.AddTrigger(@"click\.\n^A dart", "echo TRAP", multiLine: true);
        trig.ProcessLine("You hear a click.");
        trig.ProcessLine("A dart flies out of the wall!");
        trig.ProcessLine("You dodge.");
        trig.ProcessLine("The dart shatters.");
        Assert.Single(host.GameCommands);   // the matched text is still in the buffer — no refire
    }

    [Fact]
    public void Match_wholly_inside_earlier_lines_is_ignored()
    {
        var (host, _, trig, _) = Make();
        trig.ProcessLine("alpha");
        trig.ProcessLine("beta");
        // Rule added AFTER the lines arrived: the buffer already holds "alpha\nbeta".
        trig.AddTrigger(@"alpha\nbeta", "echo X", multiLine: true);
        trig.ProcessLine("gamma");
        Assert.Empty(host.GameCommands);
    }

    [Fact]
    public void Anchors_bind_per_line_inside_the_buffer()
    {
        var (host, _, trig, _) = Make();
        trig.AddTrigger(@"^second$", "echo anchored", multiLine: true);
        trig.ProcessLine("first");
        trig.ProcessLine("second");
        Assert.Equal(new[] { "echo anchored" }, host.GameCommands);
    }

    [Fact]
    public void Literal_hint_in_an_earlier_line_does_not_veto_the_match()
    {
        // The safety pre-filter's literal hint comes from the pattern's leading
        // literal ("Roundtime") which lives only in the EARLIER line.
        var (host, _, trig, _) = Make();
        trig.AddTrigger(@"Roundtime: 5.*\n^>", "echo rt", multiLine: true);
        trig.ProcessLine("Roundtime: 5 sec.");
        trig.ProcessLine(">");
        Assert.Equal(new[] { "echo rt" }, host.GameCommands);
    }

    [Fact]
    public void Depth_bounds_how_far_back_a_pattern_can_reach()
    {
        var (host, _, trig, _) = Make();
        trig.MultiLineDepth = 2;    // clamps to the minimum: buffer = previous + current
        trig.AddTrigger(@"one\n.*\n.*three", "echo far", multiLine: true);
        trig.ProcessLine("one");
        trig.ProcessLine("two");
        trig.ProcessLine("three");
        Assert.Empty(host.GameCommands);          // "one" already fell off

        trig.MultiLineDepth = 3;
        trig.ProcessLine("one");
        trig.ProcessLine("two");
        trig.ProcessLine("three");
        Assert.Equal(new[] { "echo far" }, host.GameCommands);
    }

    [Fact]
    public void Rule_without_the_flag_is_unchanged_on_the_same_input()
    {
        var (host, _, trig, _) = Make();
        trig.AddTrigger(@"click\.\n^A dart", "echo TRAP");   // no multiline
        trig.ProcessLine("You hear a click.");
        trig.ProcessLine("A dart flies out of the wall!");
        Assert.Empty(host.GameCommands);
        Assert.Equal(0, trig.MultiLineJoins);
    }

    [Fact]
    public void No_multiline_rules_means_no_join_is_ever_built()
    {
        var (_, _, trig, _) = Make();
        trig.AddTrigger("a", "echo a");
        trig.AddTrigger("b", "echo b", matchAll: true);
        for (int i = 0; i < 50; i++) trig.ProcessLine("a b a b");
        Assert.Equal(0, trig.MultiLineJoins);
    }

    [Fact]
    public void Join_is_built_once_per_line_and_shared_by_all_multiline_rules()
    {
        var (_, _, trig, _) = Make();
        trig.AddTrigger("x\ny", "echo 1", multiLine: true);
        trig.AddTrigger("y$",   "echo 2", multiLine: true);
        trig.AddTrigger("z",    "echo 3", multiLine: true);
        trig.ProcessLine("x");
        trig.ProcessLine("y");
        Assert.Equal(2, trig.MultiLineJoins);   // one join per ProcessLine
    }

    [Fact]
    public void MatchAll_plus_MultiLine_fires_per_intersecting_match()
    {
        var (host, _, trig, _) = Make();
        trig.AddTrigger(@"(\w+) arrives", "stare $1", matchAll: true, multiLine: true);
        trig.ProcessLine("Bob arrives.");                // 1 match, in the tail
        trig.ProcessLine("Al arrives. Cy arrives.");     // Bob is now earlier → skipped; Al + Cy fire
        Assert.Equal(new[] { "stare Bob", "stare Al", "stare Cy" }, host.GameCommands);
    }

    [Fact]
    public void Captures_spanning_the_join_have_their_newline_flattened()
    {
        var (host, _, trig, _) = Make();
        trig.AddTrigger(@"(You hear.*\nA dart)", "echo [$1]", multiLine: true);
        trig.ProcessLine("You hear a click.");
        trig.ProcessLine("A dart flies!");
        Assert.Equal(new[] { "echo [You hear a click. A dart]" }, host.GameCommands);
    }

    [Fact]
    public void Speak_star_speaks_the_current_line_not_the_buffer()
    {
        var (host, _, trig, _) = Make();
        trig.AddTrigger(@"click\.\n^A dart", "echo x", speak: "*", multiLine: true);
        trig.ProcessLine("You hear a click.");
        trig.ProcessLine("A dart flies!");
        Assert.Equal(new[] { "A dart flies!" }, host.Spoken);
    }

    // ── Master toggle ───────────────────────────────────────────────────────

    [Fact]
    public void Master_toggle_defaults_off_in_config_and_engines()
    {
        Assert.False(new GenieConfig(new LocalDirectoryService("GenieMultiLineDefault", _root)).MultiLine);
        Assert.Equal(LineRing.DefaultDepth, _config.MultiLineDepth);
        Assert.Equal(20, LineRing.DefaultDepth);
        Assert.False(new TriggerEngineFinal().MultiLineEnabled);
        Assert.False(new GagEngine().MultiLineEnabled);
    }

    [Fact]
    public void With_the_toggle_off_a_flagged_rule_matches_single_line_only_and_builds_no_join()
    {
        var (host, _, trig, _) = Make(multiLineOn: false);
        trig.AddTrigger(@"click\.\n^A dart", "echo TRAP", multiLine: true);
        trig.AddTrigger(@"^A dart", "echo single", multiLine: true);
        trig.ProcessLine("You hear a click.");
        trig.ProcessLine("A dart flies!");
        Assert.Equal(new[] { "echo single" }, host.GameCommands);   // cross-line rule silent
        Assert.Equal(0, trig.MultiLineJoins);
    }

    [Fact]
    public void Turning_the_toggle_on_resets_history_so_a_half_fed_pattern_cannot_complete()
    {
        var (host, _, trig, _) = Make(multiLineOn: false);
        trig.AddTrigger(@"click\.\n^A dart", "echo TRAP", multiLine: true);
        trig.ProcessLine("You hear a click.");
        trig.MultiLineEnabled = true;
        trig.ProcessLine("A dart flies!");
        Assert.Empty(host.GameCommands);
        // …but from here on it works normally.
        trig.ProcessLine("You hear a click.");
        trig.ProcessLine("A dart flies!");
        Assert.Single(host.GameCommands);
    }

    [Fact]
    public void ResetHistory_forgets_buffered_lines()
    {
        var (host, _, trig, _) = Make();
        trig.AddTrigger(@"click\.\n^A dart", "echo TRAP", multiLine: true);
        trig.ProcessLine("You hear a click.");
        trig.ResetHistory();
        trig.ProcessLine("A dart flies!");
        Assert.Empty(host.GameCommands);
    }

    [Fact]
    public void Config_multiline_and_multilinedepth_round_trip_and_clamp()
    {
        _config.SetSetting("multiline", "on", showException: false);
        Assert.True(_config.MultiLine);
        _config.SetSetting("multilinedepth", "500", showException: false);
        Assert.Equal(50, _config.MultiLineDepth);
        _config.SetSetting("multilinedepth", "1", showException: false);
        Assert.Equal(2, _config.MultiLineDepth);
        _config.SetSetting("multilinedepth", "7", showException: false);
        Assert.Equal(7, _config.MultiLineDepth);
        _config.SetSetting("multiline", "off", showException: false);
        Assert.False(_config.MultiLine);
    }

    // ── Gags ────────────────────────────────────────────────────────────────

    [Fact]
    public void MultiLine_gag_hides_the_current_line_when_a_match_touches_it()
    {
        var (_, _, _, gags) = Make();
        gags.AddRule(@"^\[Wind\]\n^The breeze", multiLine: true);
        Assert.False(gags.ShouldGag("[Wind]"));                 // first line shown
        Assert.True (gags.ShouldGag("The breeze picks up."));   // second line hidden
        Assert.False(gags.ShouldGag("The breeze picks up."));   // no refire: [Wind] is two lines back now
    }

    [Fact]
    public void Gag_ring_is_fed_even_by_gagged_lines()
    {
        var (_, _, _, gags) = Make();
        gags.AddRule("^noise$");                                 // single-line gag
        gags.AddRule(@"^noise\n^after", multiLine: true);
        Assert.True (gags.ShouldGag("noise"));                   // gagged, but still buffered
        Assert.True (gags.ShouldGag("after the noise"));          // the multiline rule sees it
    }

    [Fact]
    public void Gag_with_toggle_off_matches_single_line_only()
    {
        var (_, _, _, gags) = Make(multiLineOn: false);
        gags.AddRule(@"^\[Wind\]\n^The breeze", multiLine: true);
        gags.ShouldGag("[Wind]");
        Assert.False(gags.ShouldGag("The breeze picks up."));
        Assert.Equal(0, gags.MultiLineJoins);
    }

    // ── Command surface ─────────────────────────────────────────────────────

    [Fact]
    public void Trigger_add_accepts_the_multiline_keyword_alone_and_with_other_flags()
    {
        var (_, cmd, trig, _) = Make();
        cmd.ProcessInput("#trigger add {a\\nb} {echo ab} multiline");
        cmd.ProcessInput("#trigger add {c} {echo c} {cls} eval multiline matchall");
        cmd.ProcessInput("#trigger add {d} {echo d}");
        var a = trig.Triggers.First(t => t.Pattern == "a\\nb");
        var c = trig.Triggers.First(t => t.Pattern == "c");
        var d = trig.Triggers.First(t => t.Pattern == "d");
        Assert.True(a.MultiLine);
        Assert.True(c.MultiLine); Assert.True(c.Eval); Assert.True(c.MatchAll); Assert.Equal("cls", c.ClassName);
        Assert.False(d.MultiLine);
    }

    [Fact]
    public void Trigger_when_form_is_unaffected()
    {
        var (_, cmd, trig, _) = Make();
        cmd.ProcessInput("#action {stand} when {You stumble}");
        Assert.False(trig.Triggers.Single().MultiLine);
    }

    [Fact]
    public void Gag_add_and_implicit_forms_accept_multiline_without_eating_the_class_slot()
    {
        var (_, cmd, _, gags) = Make();
        cmd.ProcessInput("#gag add {p1} multiline");
        cmd.ProcessInput("#gag add {p2} {cls} multiline");
        cmd.ProcessInput("#gag {p3} multiline");
        cmd.ProcessInput("#gag {p4} {cls2}");
        cmd.ProcessInput("#gag {p5}");
        var r = gags.Rules.ToDictionary(x => x.Pattern);
        Assert.True (r["p1"].MultiLine); Assert.Equal("",     r["p1"].ClassName);
        Assert.True (r["p2"].MultiLine); Assert.Equal("cls",  r["p2"].ClassName);
        Assert.True (r["p3"].MultiLine); Assert.Equal("",     r["p3"].ClassName);   // NOT class "multiline"
        Assert.False(r["p4"].MultiLine); Assert.Equal("cls2", r["p4"].ClassName);
        Assert.False(r["p5"].MultiLine);
    }

    [Fact]
    public void List_shows_the_multiline_tag()
    {
        var (host, cmd, _, _) = Make();
        cmd.ProcessInput("#trigger add {a} {echo a} multiline");
        cmd.ProcessInput("#gag add {g} multiline");
        host.Echoes.Clear();
        cmd.ProcessInput("#trigger");
        Assert.Contains(host.Echoes, e => e.Contains("a → echo a") && e.Contains("(multiline)"));
        host.Echoes.Clear();
        cmd.ProcessInput("#gag");
        Assert.Contains(host.Echoes, e => e.StartsWith("g") && e.Contains("(multiline)"));
    }

    [Fact]
    public void Adding_a_flagged_rule_while_the_toggle_is_off_echoes_the_hint()
    {
        var (host, cmd, _, _) = Make(multiLineOn: false);
        cmd.ProcessInput("#trigger add {a} {echo a} multiline");
        Assert.Contains(host.Echoes, e => e.Contains("#config multiline on"));
        host.Echoes.Clear();
        cmd.ProcessInput("#gag add {g} multiline");
        Assert.Contains(host.Echoes, e => e.Contains("#config multiline on"));
        host.Echoes.Clear();
        cmd.ProcessInput("#trigger add {b} {echo b}");           // unflagged: no hint
        Assert.DoesNotContain(host.Echoes, e => e.Contains("#config multiline on"));
    }

    [Fact]
    public void Hint_is_not_echoed_when_the_toggle_is_on()
    {
        var (host, cmd, _, _) = Make(multiLineOn: true);
        cmd.ProcessInput("#trigger add {a} {echo a} multiline");
        Assert.DoesNotContain(host.Echoes, e => e.Contains("#config multiline on"));
    }

    // ── Persistence ─────────────────────────────────────────────────────────

    [Fact]
    public void Cfg_save_then_load_round_trips_multiline_for_triggers_and_gags()
    {
        var (_, cmd, trig, gags) = Make();
        cmd.ProcessInput("#trigger add {^a$} {look} multiline");
        cmd.ProcessInput("#trigger add {^b$} {look}");
        cmd.ProcessInput("#gag add {^g$} multiline");
        cmd.ProcessInput("#gag add {^h$}");
        cmd.ProcessInput("#trigger save");
        cmd.ProcessInput("#gag save");

        trig.Clear(); gags.Clear();
        cmd.ProcessInput("#trigger load");
        cmd.ProcessInput("#gag load");

        Assert.True (trig.Triggers.First(t => t.Pattern == "^a$").MultiLine);
        Assert.False(trig.Triggers.First(t => t.Pattern == "^b$").MultiLine);
        Assert.True (gags.Rules.First(r => r.Pattern == "^g$").MultiLine);
        Assert.False(gags.Rules.First(r => r.Pattern == "^h$").MultiLine);
    }

    [Fact]
    public void CfgFormat_emits_the_keyword_only_for_flagged_rules()
    {
        var trig = new TriggerEngineFinal();
        trig.AddTrigger("a", "x", multiLine: true);
        trig.AddTrigger("b", "y");
        var lines = CfgFormat.TriggerLines(trig.Triggers).ToList();
        Assert.EndsWith(" multiline", lines[0]);
        Assert.DoesNotContain("multiline", lines[1]);

        var gags = new GagEngine();
        gags.AddRule("g", multiLine: true);
        gags.AddRule("h");
        var glines = CfgFormat.GagLines(gags.Rules).ToList();
        Assert.EndsWith(" multiline", glines[0]);
        Assert.DoesNotContain("multiline", glines[1]);
    }

    [Fact]
    public void Json_round_trips_and_older_files_without_the_field_load_as_false()
    {
        var dir = Path.Combine(_root, "json"); Directory.CreateDirectory(dir);
        var svc = new PersistenceService();

        var trig = new TriggerEngineFinal();
        trig.AddTrigger("a", "x", multiLine: true);
        var tpath = Path.Combine(dir, "triggers.json");
        svc.SaveTriggers(tpath, trig.Triggers);
        Assert.True(svc.LoadTriggers(tpath).Single().MultiLine);

        var gags = new GagEngine();
        gags.AddRule("g", multiLine: true);
        var gpath = Path.Combine(dir, "gags.json");
        svc.SaveGags(gpath, gags.Rules);
        Assert.True(svc.LoadGags(gpath).Single().MultiLine);

        // Pre-#22 files carry no MultiLine field at all.
        File.WriteAllText(tpath, """[{"Pattern":"old","Action":"x","IsEnabled":true}]""");
        File.WriteAllText(gpath, """[{"Pattern":"old","IsEnabled":true}]""");
        Assert.False(svc.LoadTriggers(tpath).Single().MultiLine);
        Assert.False(svc.LoadGags(gpath).Single().MultiLine);
    }

    /// <summary>Records dispatched game commands, echoes and TTS.</summary>
    private sealed class FakeCommandHost : ICommandHost
    {
        public List<string> GameCommands { get; } = new();
        public List<string> Echoes       { get; } = new();
        public List<string> Spoken       { get; } = new();
        public Dictionary<string, string> Globals { get; } = new();

        public IReadOnlyDictionary<string, string> GetGlobalVariables() => Globals;
        public string ExpandVariables(string text) => text;

        public void SendToGame(string text, bool userInput = false, string origin = "", string? echoOverride = null)
            => GameCommands.Add(text);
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
        public void Speak(string text, bool urgent = false) => Spoken.Add(text);
        public void TtsCommand(string args) { }
        public void FlashWindow() { }
        public void Connect(ConnectRequest request) { }
    }
}
