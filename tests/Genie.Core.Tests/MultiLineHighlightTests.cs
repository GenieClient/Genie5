using System;
using System.IO;
using System.Linq;
using Genie.Core.Commanding;
using Genie.Core.Config;
using Genie.Core.Highlights;
using Genie.Core.Persistence;
using Genie.Core.Queue;
using Genie.Core.Runtime;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #22, Phase 2 — the <c>multiline</c> flag on highlight rules (Core side).
/// A multiline Regex rule matches the joined buffer and reports only the spans
/// that fall on the CURRENT line, clipped and re-based; the flag is refused for
/// non-Regex match types at the command bar; and it round-trips through cfg /
/// JSON / the list. The paint-side contract lives in the App tests.
/// </summary>
public class MultiLineHighlightTests : IDisposable
{
    private readonly string _root;
    private readonly GenieConfig _config;

    public MultiLineHighlightTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "genie_mlhl_tests_" + Guid.NewGuid().ToString("N"));
        var lds = new LocalDirectoryService("GenieMultiLineHlTest", _root);
        lds.UseExplicitRoot(_root);
        _config = new GenieConfig(lds);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
        catch { /* best-effort temp cleanup */ }
    }

    private static (string joined, int tail) Join(params string[] lines)
    {
        var joined = string.Join('\n', lines);
        return (joined, joined.Length - lines[^1].Length);
    }

    // ── GetMatchPositionsIn ─────────────────────────────────────────────────

    [Fact]
    public void Span_crossing_the_join_is_clipped_to_the_current_line()
    {
        var rule = new HighlightRule(@"click\.\nA dart", "Red", matchType: HighlightMatchType.Regex, multiLine: true);
        var (joined, tail) = Join("You hear a click.", "A dart flies!");
        var spans = rule.GetMatchPositionsIn(joined, tail).ToList();
        Assert.Single(spans);
        Assert.Equal((0, "A dart".Length), spans[0]);     // re-based to the current line
    }

    [Fact]
    public void Match_wholly_in_the_current_line_is_reported_in_line_offsets()
    {
        var rule = new HighlightRule(@"^A (dart)", "Red", matchType: HighlightMatchType.Regex, multiLine: true);
        var (joined, tail) = Join("first", "A dart flies!");
        var spans = rule.GetMatchPositionsIn(joined, tail).ToList();
        Assert.Equal(new[] { (0, "A dart".Length) }, spans);
    }

    [Fact]
    public void Match_wholly_in_earlier_lines_is_not_reported()
    {
        var rule = new HighlightRule(@"click", "Red", matchType: HighlightMatchType.Regex, multiLine: true);
        var (joined, tail) = Join("You hear a click.", "A dart flies!");
        Assert.Empty(rule.GetMatchPositionsIn(joined, tail));
    }

    [Fact]
    public void Anchors_bind_per_line()
    {
        var rule = new HighlightRule(@"^flies!$", "Red", matchType: HighlightMatchType.Regex, multiLine: true);
        var (joined, tail) = Join("A dart", "flies!");
        Assert.Equal(new[] { (0, 6) }, rule.GetMatchPositionsIn(joined, tail).ToList());
        // Without the flag the same pattern is compiled single-line: ^ is the buffer start.
        var plain = new HighlightRule(@"^flies!$", "Red", matchType: HighlightMatchType.Regex);
        Assert.Empty(plain.GetMatchPositionsIn(joined, tail));
    }

    [Fact]
    public void Hint_only_in_an_earlier_line_does_not_veto()
    {
        var rule = new HighlightRule(@"Roundtime.*\n^(>)", "Red", matchType: HighlightMatchType.Regex, multiLine: true);
        var (joined, tail) = Join("Roundtime: 5 sec.", ">");
        Assert.Equal(new[] { (0, 1) }, rule.GetMatchPositionsIn(joined, tail).ToList());
    }

    [Fact]
    public void Non_regex_rule_falls_back_to_single_line_spans()
    {
        var rule = new HighlightRule("dart", "Red", matchType: HighlightMatchType.String, multiLine: true);
        var (joined, tail) = Join("dart earlier", "A dart flies!");
        Assert.Equal(new[] { (2, 4) }, rule.GetMatchPositionsIn(joined, tail).ToList());
    }

    // ── Engine ──────────────────────────────────────────────────────────────

    [Fact]
    public void Engine_reports_multiline_rules_and_defaults_off()
    {
        var engine = new HighlightEngine();
        Assert.False(engine.MultiLineEnabled);
        Assert.False(engine.HasMultiLineRules);
        engine.AddRule("x", "Red", matchType: HighlightMatchType.String, multiLine: true);   // non-regex: doesn't count
        Assert.False(engine.HasMultiLineRules);
        engine.AddRule("y", "Red", matchType: HighlightMatchType.Regex, multiLine: true);
        Assert.True(engine.HasMultiLineRules);
        engine.RemoveRule("y");
        Assert.False(engine.HasMultiLineRules);
        engine.MultiLineDepth = 999;
        Assert.Equal(50, engine.MultiLineDepth);
    }

    // ── Command surface ─────────────────────────────────────────────────────

    private (FakeHost host, CommandEngine cmd, HighlightEngine hl) MakeCmd(bool multiLineOn = true)
    {
        var host = new FakeHost();
        var cmd  = new CommandEngine(_config, new CommandQueue(), new EventQueue(), host);
        var hl   = new HighlightEngine { MultiLineEnabled = multiLineOn };
        cmd.Highlights = hl;
        _config.MultiLine = multiLineOn;
        return (host, cmd, hl);
    }

    [Fact]
    public void Add_accepts_multiline_for_regex_and_keeps_the_windows_slot_clean()
    {
        var (_, cmd, hl) = MakeCmd();
        cmd.ProcessInput("#highlight add {a\\nb} red {} regex {} {} {} {} multiline");
        cmd.ProcessInput("#highlight add {c} red {} regex multiline");
        cmd.ProcessInput("#highlight add {d} red {} regex {cls} {} {} {room} multiline");
        cmd.ProcessInput("#highlight add {e} red");
        var r = hl.Rules.ToDictionary(x => x.Pattern);
        Assert.True(r["a\\nb"].MultiLine); Assert.Empty(r["a\\nb"].Windows);
        Assert.True(r["c"].MultiLine);
        Assert.True(r["d"].MultiLine);     Assert.Equal(new[] { "room" }, r["d"].Windows);
        Assert.False(r["e"].MultiLine);
    }

    [Fact]
    public void Implicit_form_accepts_multiline()
    {
        var (_, cmd, hl) = MakeCmd();
        cmd.ProcessInput("#highlight {p} red {} regex multiline");
        Assert.True(hl.Rules.Single().MultiLine);
    }

    [Fact]
    public void Multiline_is_refused_for_non_regex_match_types()
    {
        var (host, cmd, hl) = MakeCmd();
        cmd.ProcessInput("#highlight add {p} red {} string multiline");
        cmd.ProcessInput("#highlight add {q} red multiline");   // default match type = string
        Assert.Empty(hl.Rules);
        Assert.Equal(2, host.Echoes.Count(e => e.Contains("multiline needs the Regex match type")));
    }

    [Fact]
    public void List_shows_the_tag_and_hint_echoes_when_toggle_off()
    {
        var (host, cmd, _) = MakeCmd(multiLineOn: false);
        cmd.ProcessInput("#highlight add {a} red {} regex multiline");
        Assert.Contains(host.Echoes, e => e.Contains("#config multiline on"));
        host.Echoes.Clear();
        cmd.ProcessInput("#highlight");
        Assert.Contains(host.Echoes, e => e.StartsWith("a → red") && e.Contains("(multiline)"));
    }

    // ── Persistence ─────────────────────────────────────────────────────────

    [Fact]
    public void Cfg_line_carries_the_keyword_and_replays_without_hitting_the_windows_slot()
    {
        var (_, cmd, hl) = MakeCmd();
        cmd.ProcessInput("#highlight add {^a$} red {} regex multiline");
        cmd.ProcessInput("#highlight add {^b$} red {} regex");
        var lines = CfgFormat.HighlightLines(hl.Rules).ToList();
        Assert.EndsWith(" multiline", lines[0]);
        Assert.DoesNotContain("multiline", lines[1]);

        cmd.ProcessInput("#highlight save");
        hl.Clear();
        cmd.ProcessInput("#highlight load");
        var a = hl.Rules.First(r => r.Pattern == "^a$");
        Assert.True(a.MultiLine);
        Assert.Empty(a.Windows);                          // the keyword did not become a window id
        Assert.False(hl.Rules.First(r => r.Pattern == "^b$").MultiLine);
    }

    [Fact]
    public void Json_round_trips_and_older_files_load_as_false()
    {
        var dir = Path.Combine(_root, "json"); Directory.CreateDirectory(dir);
        var svc = new PersistenceService();
        var path = Path.Combine(dir, "highlights.json");

        var engine = new HighlightEngine();
        engine.AddRule("a", "Red", matchType: HighlightMatchType.Regex, multiLine: true);
        svc.SaveHighlights(path, engine.Rules);
        Assert.True(svc.LoadHighlights(path).Single().MultiLine);

        File.WriteAllText(path, """[{"Pattern":"old","ForegroundColor":"Red","MatchType":"Regex","IsEnabled":true}]""");
        Assert.False(svc.LoadHighlights(path).Single().MultiLine);
    }

    private sealed class FakeHost : ICommandHost
    {
        public System.Collections.Generic.List<string> Echoes { get; } = new();
        public System.Collections.Generic.Dictionary<string, string> Globals { get; } = new();
        public System.Collections.Generic.IReadOnlyDictionary<string, string> GetGlobalVariables() => Globals;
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
        public System.Collections.Generic.IReadOnlyList<string> RunningScripts() => Array.Empty<string>();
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
