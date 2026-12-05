using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// A script has one action per trigger, as in Genie 4.
///
/// Genie 4 keeps a script's actions in a list keyed by the trigger
/// (<c>ClassActionList : SortedList</c> in Script.cs). Registering a trigger
/// that is already there replaces that action, and <c>action remove eval
/// &lt;expr&gt;</c> removes an evaluated action. Scripts written for Genie 4
/// run the same <c>action</c> lines again every time they pass through their
/// set-up code, so an engine that appends instead ends up holding the same
/// action dozens of times: each copy tried against every game line, each
/// running its command again on a match.
/// </summary>
public sealed class ActionOnePerTriggerTests : IDisposable
{
    private readonly string _dir;
    private readonly List<string> _echoed = new();
    private readonly ScriptEngine _engine;

    public ActionOnePerTriggerTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "gc_onepertrigger_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _engine = new ScriptEngine(_dir, new TypeAheadSession(),
                                   sendCommand: _ => { }, echo: l => _echoed.Add(l));
    }

    public void Dispose()
    {
        _engine.StopAll();
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    /// <summary>Keeps the script, and so its actions, alive after the lines
    /// under test have run. DONE marks the point where they have.</summary>
    private const string Park = "echo DONE\n:park\npause 1000\ngoto park\n";

    private void Start(string body)
    {
        File.WriteAllText(Path.Combine(_dir, "t.cmd"), body + Park);
        Assert.True(_engine.TryStart("t", Array.Empty<string>()));
        for (int i = 0; i < 5000 && !Echoed("DONE"); i++) _engine.Tick();
        Assert.True(Echoed("DONE"), "the script did not reach its end");
    }

    /// <summary>Evaluated actions are checked on a game line or a prompt, not
    /// on a bare tick.</summary>
    private void Pump(int rounds = 20)
    {
        for (int i = 0; i < rounds; i++) { _engine.Tick(); _engine.OnPrompt(); }
    }

    private void Line(string text)
    {
        _engine.OnGameLine(text);
        Pump();
    }

    private List<ScriptAction> Actions => _engine.Instances.Single().Actions;

    private bool Echoed(string fragment) =>
        _echoed.Any(l => l.Contains(fragment, StringComparison.Ordinal));

    private int TimesEchoed(string fragment) =>
        _echoed.Count(l => l.Contains(fragment, StringComparison.Ordinal));

    // ── One action per trigger ──────────────────────────────────────────────

    [Fact]
    public void The_same_action_line_run_again_leaves_one_action()
    {
        Start("action var seen 1 when ^HIT\n" +
              "action var seen 1 when ^HIT\n");

        Assert.Single(Actions);
    }

    [Fact]
    public void An_action_registered_fifty_times_runs_its_command_once_for_a_match()
    {
        // What a long-running Genie 4 script does: the same line, every pass.
        Start("var hits 0\n" +
              "var n 0\n" +
              ":again\n" +
              "math n add 1\n" +
              "action math hits add 1 when ^HIT\n" +
              "if %n < 50 then goto again\n" +
              "action echo HITS=%hits when ^SHOW\n");

        Line("HIT");
        Line("SHOW");

        Assert.True(Echoed("HITS=1"), "echoed: " + string.Join(" | ", _echoed));
        Assert.Equal(2, Actions.Count);
    }

    [Fact]
    public void A_second_command_on_the_same_trigger_replaces_the_first()
    {
        Start("action echo FIRST when ^HIT\n" +
              "action echo SECOND when ^HIT\n");

        Line("HIT");

        Assert.True(Echoed("SECOND"));
        Assert.False(Echoed("FIRST"));
        Assert.Single(Actions);
    }

    [Fact]
    public void The_replacement_carries_the_new_label_not_the_old_one()
    {
        // The trigger now belongs to (two), so switching (one) off does nothing to it.
        Start("action (one) echo OLD when ^HIT\n" +
              "action (two) echo NEW when ^HIT\n" +
              "action (one) off\n");

        Line("HIT");

        Assert.True(Echoed("NEW"));
        Assert.False(Echoed("OLD"));
    }

    [Fact]
    public void Switching_the_new_label_off_silences_the_trigger()
    {
        Start("action (one) echo OLD when ^HIT\n" +
              "action (two) echo NEW when ^HIT\n" +
              "action (two) off\n");

        Line("HIT");

        Assert.False(Echoed("NEW"));
        Assert.False(Echoed("OLD"));
    }

    [Fact]
    public void A_replaced_action_keeps_its_place_in_the_order()
    {
        // Two triggers that both match the line. The first one is registered
        // again last; it still runs first.
        Start("action echo A-OLD when ^HIT\n" +
              "action echo B when HIT$\n" +
              "action echo A-NEW when ^HIT\n");

        Line("HIT");

        int a = _echoed.FindIndex(l => l.Contains("A-NEW", StringComparison.Ordinal));
        int b = _echoed.FindIndex(l => l.Contains("B", StringComparison.Ordinal) && !l.Contains("A-", StringComparison.Ordinal));
        Assert.True(a >= 0 && b >= 0, "echoed: " + string.Join(" | ", _echoed));
        Assert.True(a < b, "A-NEW should run before B; echoed: " + string.Join(" | ", _echoed));
        Assert.False(Echoed("A-OLD"));
    }

    [Fact]
    public void The_compiled_pattern_is_kept_when_its_trigger_is_registered_again()
    {
        File.WriteAllText(Path.Combine(_dir, "t.cmd"),
            "action echo ONE when ^HIT\n" +
            "waitfor GO\n" +
            "action echo TWO when ^HIT\n" + Park);
        Assert.True(_engine.TryStart("t", Array.Empty<string>()));
        Pump();
        var before = Actions.Single().CompiledRegex;
        Assert.NotNull(before);

        _engine.OnGameLine("GO");
        for (int i = 0; i < 5000 && !Echoed("DONE"); i++) _engine.Tick();

        Assert.Same(before, Actions.Single().CompiledRegex);
        Assert.Equal("echo TWO", Actions.Single().Command);
    }

    [Fact]
    public void An_evaluated_action_and_a_plain_one_with_the_same_text_share_one_slot()
    {
        // Genie 4 keys the list by the trigger text alone.
        Start("action echo EVAL when eval HIT\n" +
              "action echo PLAIN when HIT\n");

        Line("HIT");

        Assert.Single(Actions);
        Assert.True(Echoed("PLAIN"));
    }

    // ── Evaluated actions ───────────────────────────────────────────────────

    [Fact]
    public void An_evaluated_action_registered_twice_fires_once_when_it_turns_true()
    {
        _engine.Globals["flag"] = "0";
        Start("action echo FIRED when eval ($flag = 1)\n" +
              "action echo FIRED when eval ($flag = 1)\n");
        Pump();

        _engine.Globals["flag"] = "1";
        Pump();

        Assert.Equal(1, TimesEchoed("FIRED"));
        Assert.Single(Actions);
    }

    [Fact]
    public void Action_remove_eval_takes_the_evaluated_action_away()
    {
        _engine.Globals["flag"] = "0";
        Start("action echo FIRED when eval ($flag = 1)\n" +
              "action remove eval ($flag = 1)\n");
        Pump();

        _engine.Globals["flag"] = "1";
        Pump();

        Assert.Empty(Actions);
        Assert.False(Echoed("FIRED"));
    }

    [Fact]
    public void Action_remove_eval_works_with_a_script_variable_in_the_expression()
    {
        Start("var mode 0\n" +
              "action echo FIRED when eval (%mode = 1)\n" +
              "action remove eval (%mode = 1)\n");

        Assert.Empty(Actions);
    }

    [Fact]
    public void Action_remove_eval_is_not_case_sensitive_about_the_word_eval()
    {
        Start("action echo FIRED when eval ($flag = 1)\n" +
              "action remove EVAL ($flag = 1)\n");

        Assert.Empty(Actions);
    }

    [Fact]
    public void Remove_then_register_of_an_evaluated_action_leaves_one()
    {
        // The defensive idiom: unload the trigger, then load it again.
        _engine.Globals["flag"] = "0";
        Start("var n 0\n" +
              ":again\n" +
              "math n add 1\n" +
              "action remove eval ($flag = 1)\n" +
              "action echo FIRED when eval ($flag = 1)\n" +
              "if %n < 20 then goto again\n");
        Pump();

        _engine.Globals["flag"] = "1";
        Pump();

        Assert.Single(Actions);
        Assert.Equal(1, TimesEchoed("FIRED"));
    }

    // ── What must stay as it was ────────────────────────────────────────────

    [Fact]
    public void Different_triggers_all_stay()
    {
        Start("action echo A when ^ONE\n" +
              "action echo B when ^TWO\n" +
              "action echo C when eval ($flag = 1)\n");

        Assert.Equal(3, Actions.Count);
    }

    [Fact]
    public void Triggers_that_differ_only_in_a_variable_s_value_are_different_triggers()
    {
        // The variable is filled in when the action is registered, so these
        // are two triggers although the line of the script is the same.
        Start("var weapon sword\n" +
              "action echo SWORD when ^You swing a %weapon\n" +
              "var weapon mace\n" +
              "action echo MACE when ^You swing a %weapon\n");

        Line("You swing a sword");
        Line("You swing a mace");

        Assert.Equal(2, Actions.Count);
        Assert.True(Echoed("SWORD"));
        Assert.True(Echoed("MACE"));
    }

    [Fact]
    public void Triggers_that_differ_only_in_case_are_different_triggers()
    {
        Start("action echo LOWER when ^hit\n" +
              "action echo UPPER when ^HIT\n");

        Assert.Equal(2, Actions.Count);
    }

    [Fact]
    public void Registering_again_turns_a_switched_off_action_back_on()
    {
        Start("action (grp) echo FIRED when ^HIT\n" +
              "action (grp) off\n" +
              "action (grp) echo FIRED when ^HIT\n");

        Line("HIT");

        Assert.True(Echoed("FIRED"));
    }

    [Fact]
    public void A_label_switched_off_and_on_again_still_works()
    {
        Start("action (grp) echo FIRED when ^HIT\n" +
              "action (grp) off\n" +
              "action (grp) on\n");

        Line("HIT");

        Assert.Equal(1, TimesEchoed("FIRED"));
    }

    [Fact]
    public void Action_remove_still_resolves_a_variable_for_a_plain_trigger()
    {
        Start("var trig ^HIT\n" +
              "action echo FIRED when %trig\n" +
              "action remove %trig\n");

        Line("HIT");

        Assert.Empty(Actions);
        Assert.False(Echoed("FIRED"));
    }

    [Fact]
    public void Action_remove_of_a_trigger_that_is_not_there_changes_nothing()
    {
        Start("action echo FIRED when ^HIT\n" +
              "action remove ^MISS\n" +
              "action remove eval ($nothing = 1)\n");

        Line("HIT");

        Assert.Single(Actions);
        Assert.True(Echoed("FIRED"));
    }

    [Fact]
    public void Action_clear_drops_every_action()
    {
        Start("action echo A when ^ONE\n" +
              "action echo B when eval ($flag = 1)\n" +
              "action clear\n");

        Assert.Empty(Actions);
    }
}
