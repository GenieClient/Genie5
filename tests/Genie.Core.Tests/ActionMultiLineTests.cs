using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genie.Core.Config;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// <c>action multiline … when</c> (public #22): a script action whose regex is
/// tried against the recent game lines joined with newlines, so one pattern can
/// match a block the game sends across several lines. It shares the rule
/// engines' master toggle (<c>#config multiline</c>, off by default) and depth
/// (<c>#config multilinedepth</c>), and their rules: <c>^</c>/<c>$</c> are per
/// line, a match must reach into the newest line (so it fires once, not again on
/// every later line), and a capture that spans lines reads with spaces.
/// </summary>
public sealed class ActionMultiLineTests : IDisposable
{
    private readonly string _dir;
    private readonly List<string> _echoed = new();
    private readonly ScriptEngine _engine;
    private readonly GenieConfig _config;

    public ActionMultiLineTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "gc_actionmulti_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        var lds = new Genie.Core.Runtime.LocalDirectoryService("GenieActionMultiTest", _dir);
        lds.UseExplicitRoot(_dir);
        _config = new GenieConfig(lds) { MultiLine = true };
        _engine = new ScriptEngine(_dir, new TypeAheadSession(),
                                   sendCommand: _ => { }, echo: l => _echoed.Add(l))
        { Config = _config };
    }

    public void Dispose()
    {
        _engine.StopAll();
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    private const string Park = "echo DONE\n:park\npause 1000\ngoto park\n";

    private void Start(string body)
    {
        File.WriteAllText(Path.Combine(_dir, "t.cmd"), body + Park);
        Assert.True(_engine.TryStart("t", Array.Empty<string>()));
        for (int i = 0; i < 5000 && !Echoed("DONE"); i++) _engine.Tick();
        Assert.True(Echoed("DONE"), "the script did not reach its end");
    }

    private void Line(string text)
    {
        _engine.OnGameLine(text);
        for (int i = 0; i < 20; i++) _engine.Tick();
    }

    private bool Echoed(string fragment) =>
        _echoed.Any(l => l.Contains(fragment, StringComparison.Ordinal));

    private int TimesEchoed(string fragment) =>
        _echoed.Count(l => l.Contains(fragment, StringComparison.Ordinal));

    private ScriptAction OnlyAction => _engine.Instances.Single().Actions.Single();

    [Fact]
    public void The_multiline_keyword_flags_the_action_and_does_not_reach_the_command()
    {
        Start("action multiline echo HIT when ^A\\nB\n");

        Assert.True(OnlyAction.MultiLine);
        Assert.Equal("echo HIT", OnlyAction.Command);
        Assert.True(OnlyAction.CompiledRegex!.Options.HasFlag(System.Text.RegularExpressions.RegexOptions.Multiline));
    }

    [Fact]
    public void The_keyword_may_come_before_or_after_add_and_after_a_label()
    {
        Start("action (blk) add multiline echo ONE when ^One$\\n^Two$\n" +
              "action (blk) multiline instant echo TWO when ^Three$\\n^Four$\n");

        var acts = _engine.Instances.Single().Actions;
        Assert.Equal(2, acts.Count);
        Assert.All(acts, a => { Assert.True(a.MultiLine); Assert.Equal("blk", a.Label); });
        Assert.Equal("echo ONE", acts[0].Command);
        Assert.Equal("echo TWO", acts[1].Command);
    }

    [Fact]
    public void A_pattern_spanning_two_lines_fires_on_the_second()
    {
        Start("action multiline echo SPAN when ^You also see a (\\w+)\\.\\nObvious paths\n");

        Line("You also see a lantern.");
        Assert.False(Echoed("SPAN"));
        Line("Obvious paths: north.");
        Assert.True(Echoed("SPAN"));
    }

    [Fact]
    public void A_match_fires_once_not_again_on_each_later_line()
    {
        Start("action multiline echo SPAN when ^First\\nSecond$\n");

        Line("First");
        Line("Second");
        Line("Third");
        Line("Fourth");
        Assert.Equal(1, TimesEchoed("SPAN"));
    }

    [Fact]
    public void Lines_between_are_matched_and_captures_read_with_spaces()
    {
        Start("action multiline echo GOT [$1] when ^Sigils:\\n(.+)\\n(.+)$\n");

        Line("Sigils:");
        Line("alpha");
        Line("beta");
        Assert.True(Echoed("GOT [alpha]"));
        Assert.DoesNotContain(_echoed, l => l.Contains('\n'));
    }

    [Fact]
    public void A_capture_that_spans_lines_has_no_newline_in_it()
    {
        // `.` never crosses a newline; a capture that should is written [\s\S].
        Start("action multiline echo GOT [$1] when ^Begin ([\\s\\S]+?) end$\n");

        Line("Begin one");
        Line("two end");
        Assert.True(Echoed("GOT [one two]"));
    }

    [Fact]
    public void Caret_and_dollar_still_mean_one_line()
    {
        // Without per-line anchors `^two` could never match inside the join.
        Start("action multiline echo ANCHORED when ^two$\n");

        Line("one");
        Line("two");
        Assert.True(Echoed("ANCHORED"));
    }

    [Fact]
    public void An_ordinary_action_still_sees_one_line()
    {
        Start("action echo PLAIN when one\\ntwo\n");

        Line("one");
        Line("two");
        Assert.False(Echoed("PLAIN"));
    }

    [Fact]
    public void With_the_master_toggle_off_it_matches_one_line_at_a_time_and_says_so_once()
    {
        _config.MultiLine = false;
        Start("action multiline echo SPAN when ^A\\nB$\n" +
              "action multiline echo SOLO when ^C$\n" +
              "action multiline echo SPAN when ^A\\nB$\n");

        Line("A");
        Line("B");
        Line("C");
        Assert.False(Echoed("SPAN"));
        Assert.True(Echoed("SOLO"));
        Assert.Equal(1, TimesEchoed("#config multiline on"));
    }

    [Fact]
    public void Lines_from_before_the_script_started_count_as_context()
    {
        Line("Before");
        Start("action multiline echo SPAN when ^Before\\nAfter$\n");

        Line("After");
        Assert.True(Echoed("SPAN"));
    }

    [Fact]
    public void Depth_limits_how_far_back_a_pattern_reaches()
    {
        _config.MultiLineDepth = 2;   // the newest line and the one before it
        Start("action multiline echo NEAR when ^a\\nb$\n" +
              "action multiline echo FAR when ^a\\nb\\nc$\n");

        Line("a");
        Line("b");
        Line("c");
        Assert.True(Echoed("NEAR"));
        Assert.False(Echoed("FAR"));
    }

    [Fact]
    public void Re_registering_without_the_keyword_recompiles_without_multiline()
    {
        Start("action multiline echo X when ^Q$\n" +
              "action echo X when ^Q$\n");

        Assert.False(OnlyAction.MultiLine);
        Assert.False(OnlyAction.CompiledRegex!.Options.HasFlag(System.Text.RegularExpressions.RegexOptions.Multiline));
    }

    [Fact]
    public void Multiline_on_an_eval_action_is_dropped()
    {
        Start("var n 0\naction multiline echo EV when eval %n > 0\n");

        Assert.False(OnlyAction.MultiLine);
        Assert.True(OnlyAction.IsEval);
    }
}
