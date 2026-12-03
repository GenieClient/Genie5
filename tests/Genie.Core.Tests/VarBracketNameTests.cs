using System;
using System.Collections.Generic;
using System.IO;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Genie 4 parity (Script.cs ParseVariable): a variable can be stored under a
/// name that holds brackets, <c>var direction(1) south</c>, and is read back
/// by that name. Genie 4's candidate name runs to the next space, so it finds
/// "direction(1)"; Genie 5 ended the name at the bracket, found no
/// "direction", and left <c>%direction(1)</c> in the line as written. A script
/// that keeps its steps this way sent that text to the game.
///
/// A list read comes first, as in Genie 4: with <c>list</c> defined and a
/// whole number between the brackets, <c>%list(1)</c> is the element.
///
/// Every expected value here is what Genie 4's own two functions return for
/// the same line and variables.
///
/// Square brackets make a name the same way (<c>var sq[1] east</c>); they
/// never index a list. And a line that begins with such a name and " = " is
/// an assignment, as a line that begins with a plain name is.
/// </summary>
public class VarBracketNameTests
{
    private static (List<string> echoed, List<string> sent) Run(
        string body, Action<ScriptEngine>? before = null)
    {
        var echoed = new List<string>();
        var sent = new List<string>();
        var dir = Path.Combine(Path.GetTempPath(), "gc_vbracket_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "t.cmd"), body);
            var engine = new ScriptEngine(dir, new TypeAheadSession(),
                                          sendCommand: c => sent.Add(c), echo: l => echoed.Add(l));
            before?.Invoke(engine);
            engine.TryStart("t", new List<string>());
            for (int i = 0; i < 200; i++) engine.Tick();
            return (echoed, sent);
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }

    private static List<string> Echo(string body) => Run(body).echoed;

    [Fact]
    public void A_name_with_a_number_in_brackets_is_read_back()
    {
        var o = Echo(
            "var direction(1) south\n" +
            "echo [%direction(1)]\n" +
            "exit\n");
        Assert.Contains("[south]", o);
    }

    [Fact]
    public void The_number_can_come_from_a_variable_when_stored_and_when_read()
    {
        var o = Echo(
            "var moves 2\n" +
            "var direction(%moves) east\n" +
            "var reverse(%moves) west\n" +
            "echo [%direction(%moves)][%reverse(%moves)][%direction(2)]\n" +
            "exit\n");
        Assert.Contains("[east][west][east]", o);
    }

    [Fact]
    public void It_reaches_the_game_as_its_value()
    {
        var (_, sent) = Run(
            "var direction(1) south\n" +
            "put %direction(1)\n" +
            "exit\n");
        Assert.Contains("south", sent);
        Assert.DoesNotContain("%direction(1)", sent);
    }

    [Fact]
    public void A_word_in_the_brackets_works_the_same()
    {
        var o = Echo(
            "var room kitchen\n" +
            "var priorexit(%room) north|east\n" +
            "echo [%priorexit(%room)][x%priorexit(kitchen)y][\"%priorexit(kitchen)\"]\n" +
            "exit\n");
        Assert.Contains("[north|east][xnorth|easty][\"north|east\"]", o);
    }

    [Fact]
    public void A_name_nobody_stored_stays_as_written()
    {
        var o = Echo(
            "echo [%direction(1)][%priorexit(kitchen)]\n" +
            "exit\n");
        Assert.Contains("[%direction(1)][%priorexit(kitchen)]", o);
    }

    [Fact]
    public void A_list_element_wins_over_a_stored_name()
    {
        var o = Echo(
            "var list a|b|c\n" +
            "var list(1) STORED\n" +
            "var list(9) STORED\n" +
            "echo [%list(1)][%list(9)]\n" +
            "exit\n");
        Assert.Contains("[b][]", o);
    }

    [Fact]
    public void With_no_whole_number_in_the_brackets_the_stored_name_wins()
    {
        var o = Echo(
            "var list a|b|c\n" +
            "var list(x) STORED\n" +
            "echo [%list(x)][%list(y)]\n" +
            "exit\n");
        Assert.Contains("[STORED][a|b|c(y)]", o);
    }

    [Fact]
    public void A_group_after_a_prefix_variable_is_still_pattern_text()
    {
        // The case VarParenGroupAfterNameTests guards, with bracketed names
        // stored beside it.
        var o = Echo(
            "var IA (?<!x )\n" +
            "var MW a|gladius\n" +
            "var IA(1) no\n" +
            "var other(a|gladius) no\n" +
            "if matchre(\"a gladius\", \"\\b%IA(%MW)\\b\") then echo CAP=[$1]\n" +
            "exit\n");
        Assert.Contains("CAP=[a]", o);
    }

    [Fact]
    public void The_name_may_go_on_after_the_brackets()
    {
        var o = Echo(
            "var skill(3).rate 7\n" +
            "var grid(1)(2) x\n" +
            "var direction(1) south\n" +
            "echo [%skill(3).rate][%grid(1)(2)][%direction(1)ward][%direction(1).x]\n" +
            "exit\n");
        Assert.Contains("[7][x][southward][south.x]", o);
    }

    [Fact]
    public void A_bracketed_name_is_not_indexed_as_a_list()
    {
        // Genie 4 looks for a list index only at the first bracket of the word.
        var o = Echo(
            "var grid(1) a|b|c\n" +
            "echo [%grid(1)(2)]\n" +
            "exit\n");
        Assert.Contains("[a|b|c(2)]", o);
    }

    [Fact]
    public void Length_counts_the_elements_of_a_bracketed_name()
    {
        var o = Echo(
            "var direction(1) a|b\n" +
            "echo [%direction(1).length]\n" +
            "exit\n");
        Assert.Contains("[2]", o);
    }

    [Fact]
    public void Math_eval_and_unvar_use_the_same_name()
    {
        var o = Echo(
            "math hits(2) add 5\n" +
            "math hits(2) add 1\n" +
            "eval seen(north) toupper(\"yes\")\n" +
            "echo [%hits(2)][%seen(north)]\n" +
            "unvar hits(2)\n" +
            "echo after [%hits(2)]\n" +
            "exit\n");
        Assert.Contains("[6][YES]", o);
        Assert.Contains("after [%hits(2)]", o);
    }

    [Fact]
    public void A_condition_reads_it()
    {
        var o = Echo(
            "var direction(1) south\n" +
            "var reverse(1) north\n" +
            "if (\"%direction(1)\" = \"south\") then echo IS_SOUTH\n" +
            "if (\"%reverse(0)\" != \"south\") then echo NOT_BACK\n" +
            "if matchre(\"%direction(1)\", \"^sou\") then echo MATCHES\n" +
            "exit\n");
        Assert.Contains("IS_SOUTH", o);
        Assert.Contains("NOT_BACK", o);
        Assert.Contains("MATCHES", o);
    }

    [Fact]
    public void A_global_stored_under_a_bracketed_name_is_read_back()
    {
        var (o, _) = Run(
            "echo [$gdir(1)][$glist(1)][$nobody(1)]\n" +
            "exit\n",
            e =>
            {
                e.Globals["gdir(1)"] = "west";
                e.Globals["glist"] = "a|b";
                e.Globals["glist(1)"] = "STORED";
            });
        Assert.Contains("[west][b][$nobody(1)]", o);
    }

    [Fact]
    public void Past_the_end_of_a_global_list_a_stored_name_is_read()
    {
        // Genie 4, Globals.cs ParseVariable: past the end of a $global list it
        // goes on to look for a stored name. A %local answers empty there
        // (A_list_element_wins_over_a_stored_name).
        var (o, _) = Run(
            "echo [$glist(1)][$glist(9)][$glist(-1)]\n" +
            "exit\n",
            e =>
            {
                e.Globals["glist"] = "a|b";
                e.Globals["glist(1)"] = "IN";
                e.Globals["glist(9)"] = "PAST";
                e.Globals["glist(-1)"] = "BEFORE";
            });
        Assert.Contains("[b][PAST][BEFORE]", o);
    }

    [Fact]
    public void Square_brackets_make_a_name_too()
    {
        var o = Echo(
            "var sq[1] east\n" +
            "var n 2\n" +
            "var sq[%n] west\n" +
            "var grid(1)[2] x\n" +
            "echo [%sq[1]][%sq[%n]][%grid(1)[2]][%sq[3]]\n" +
            "exit\n");
        Assert.Contains("[east][west][x][%sq[3]]", o);
    }

    [Fact]
    public void Square_brackets_never_index_a_list()
    {
        var o = Echo(
            "var list a|b|c\n" +
            "echo [%list[1]]\n" +
            "var list[1] STORED\n" +
            "echo [%list[1]]\n" +
            "exit\n");
        Assert.Contains("[a|b|c[1]]", o);
        Assert.Contains("[STORED]", o);
    }

    [Fact]
    public void A_name_with_square_brackets_can_be_the_list()
    {
        // Genie 4 looks for a list index at the first round bracket of the word.
        var o = Echo(
            "var route[1] north|south\n" +
            "echo [%route[1](1)][%route[1](9)][%route[1](x)][%route[2](0)]\n" +
            "exit\n");
        Assert.Contains("[south][][north|south(x)][%route[2](0)]", o);
    }

    [Fact]
    public void A_character_class_after_a_variable_is_still_pattern_text()
    {
        var o = Echo(
            "var pre gl\n" +
            "var other[a-z] no\n" +
            "if matchre(\"gladius\", \"^%pre[a-z]dius$\") then echo CLASS_OK\n" +
            "exit\n");
        Assert.Contains("CLASS_OK", o);
    }

    [Fact]
    public void A_line_that_begins_with_a_bracketed_name_and_an_equals_sign_assigns()
    {
        var (o, sent) = Run(
            "var direction(1) south\n" +
            "%direction(1) = west\n" +
            "var moves 2\n" +
            "%direction(%moves) = east\n" +
            "%sq[1] = up\n" +
            "echo [%direction(1)][%direction(2)][%sq[1]]\n" +
            "exit\n");
        Assert.Contains("[west][east][up]", o);
        Assert.Empty(sent);              // nothing of it reaches the game
    }

    [Fact]
    public void Without_the_equals_sign_such_a_line_is_still_a_command()
    {
        // `%verbs(1) my sword` sends a list element with words after it, so a
        // bracketed name is taken for an assignment only with " = ".
        var (_, sent) = Run(
            "var verbs hide|get\n" +
            "%verbs(1) my sword\n" +
            "exit\n");
        Assert.Contains("get my sword", sent);
    }

    [Fact]
    public void A_gosub_argument_followed_by_brackets_is_untouched()
    {
        var o = Echo(
            "var 1(2) no\n" +
            "gosub SHOW first second\n" +
            "exit\n" +
            "SHOW:\n" +
            "echo [$1(2)][$2]\n" +
            "return\n");
        Assert.Contains("[first(2)][second]", o);
    }

    [Fact]
    public void A_room_walk_that_keeps_its_steps_in_bracketed_names()
    {
        // The shape of a house-search script: each step's direction and the
        // way back are stored by step number, the exits tried by room name.
        var o = Echo(
            "var moves 0\n" +
            "var room kitchen\n" +
            "STEP:\n" +
            "var priorgrab %moves\n" +
            "math moves add 1\n" +
            "if ((\"%reverse(%priorgrab)\" != \"south\") && !matchre(\"%priorexit(%room)\",\"south\")) then\n" +
            "{\n" +
            "var direction(%moves) south\n" +
            "var reverse(%moves) north\n" +
            "var priorexit(%room) south|%priorexit(%room)\n" +
            "}\n" +
            "else\n" +
            "{\n" +
            "var direction(%moves) %reverse(%priorgrab)\n" +
            "var reverse(%moves) %direction(%priorgrab)\n" +
            "}\n" +
            "echo go %direction(%moves)\n" +
            "if (%moves < 2) then goto STEP\n" +
            "BACK:\n" +
            "echo go %reverse(%moves)\n" +
            "math moves subtract 1\n" +
            "if (%moves > 0) then goto BACK\n" +
            "echo [%priorexit(kitchen)]\n" +
            "exit\n");
        // Step 1 goes south. Step 2 finds south already tried from the
        // kitchen and turns back north; then both steps are walked back.
        Assert.Equal(new[] { "go south", "go north", "go south", "go north" },
                     o.FindAll(l => l.StartsWith("go ")));
        Assert.Contains("[south|%priorexit(kitchen)]", o);
    }
}
