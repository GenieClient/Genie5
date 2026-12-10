using System;
using System.Collections.Generic;
using System.IO;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// A hyphen that joins two unquoted words is part of the text, as in Genie 4.
/// Game text is full of such words ("multi-strapped carryall", "wolf-hide
/// pouch"), and a script that keeps one in a variable and tests it unquoted,
/// as in `if (%bag != 0)`, used to get subtraction: both halves counted as 0,
/// so the test read "0 != 0" and failed without a warning. A minus sign next
/// to a number, a word operator or a function call, and between true and
/// false, is read as before.
/// </summary>
public class HyphenatedWordConditionTests
{
    private static ScriptInstance NewInst()
    {
        var inst = new ScriptInstance();
        inst.DollarStack.Push(new string[10]);
        return inst;
    }

    private static List<string> RunFixture(string body)
    {
        var echoed = new List<string>();
        var dir = Path.Combine(Path.GetTempPath(), "gc_hyphen_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "t.cmd"), body);
            var engine = new ScriptEngine(dir, new TypeAheadSession(),
                                          sendCommand: _ => { }, echo: l => echoed.Add(l));
            engine.TryStart("t", new List<string>());
            for (int i = 0; i < 200; i++) engine.Tick();
            return echoed;
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }

    [Theory]
    // the name against a number or another word
    [InlineData("(multi-strapped carryall != 0)",                        true)]
    [InlineData("(multi-strapped carryall = 0)",                         false)]
    [InlineData("(multi-strapped carryall = backpack)",                  false)]
    [InlineData("(multi-strapped carryall != NULL)",                     true)]
    // two names: each used to count as 0, so any two were "equal"
    [InlineData("(multi-strapped carryall = wolf-hide pouch)",           false)]
    [InlineData("(multi-strapped carryall != wolf-hide pouch)",          true)]
    [InlineData("(multi-strapped carryall = multi-strapped carryall)",   true)]
    [InlineData("(multi-strapped carryall = \"multi-strapped carryall\")", true)]
    // the hyphen in a later word, and more than one
    [InlineData("(steel double-headed hammer != 0)",                     true)]
    [InlineData("(jack-in-the-box = jack-in-the-box)",                   true)]
    [InlineData("(jack-in-the-box != 0)",                                true)]
    // inside a larger condition
    [InlineData("((wolf-hide pouch != 0) && (held = held))",             true)]
    [InlineData("(wolf-hide pouch = 0) || (wolf-hide pouch = NULL)",     false)]
    [InlineData("!(wolf-hide pouch = 0)",                                true)]
    // as a function argument
    [InlineData("contains(multi-strapped carryall, strapped)",           true)]
    [InlineData("startswith(wolf-hide pouch, wolf-hide)",                true)]
    // and/or inside a hyphenated word are text
    [InlineData("(ball-and-chain != 0)",                                 true)]
    [InlineData("(ball-and-chain = ball-and-chain)",                     true)]
    // true/false joined to another word are part of the name
    [InlineData("(a false-bottomed chest != 0)",                         true)]
    [InlineData("(a false-bottomed chest = a false-bottomed trunk)",     false)]
    [InlineData("(false-bottomed chest != 0)",                           true)]
    [InlineData("(false-bottomed chest = false-bottomed trunk)",         false)]
    [InlineData("(true-blue dye = true-blue cloak)",                     false)]
    [InlineData("(True-Smith Fiona = True-Smith Aldo)",                  false)]
    [InlineData("(a tried-and-true compass != 0)",                       true)]
    [InlineData("(a tried-and-true compass = a tried-and-true charm)",   false)]
    [InlineData("(a never-false charm != 0)",                            true)]
    [InlineData("(a too-true-to-life portrait = a too-true-to-life bust)", false)]
    // alone it is true, as any other bare word is
    [InlineData("(wolf-hide pouch)",                                     true)]
    [InlineData("(backpack)",                                            true)]
    public void A_hyphenated_word_is_text(string expr, bool expected)
        => Assert.Equal(expected, ScriptExpression.EvalBool(expr, NewInst()));

    [Theory]
    [InlineData("tolower(Multi-Strapped Carryall)", "multi-strapped carryall")]
    [InlineData("wolf-hide pouch",                  "wolf-hide pouch")]
    [InlineData("wolf-hide",                        "wolf-hide")]
    // with true/false in the name, in every place
    [InlineData("a false-bottomed chest",           "a false-bottomed chest")]
    [InlineData("false-bottomed chest",             "false-bottomed chest")]
    [InlineData("some true-blue dye",               "some true-blue dye")]
    [InlineData("true-blue",                        "true-blue")]
    [InlineData("True-Smith Fiona",                 "True-Smith Fiona")]
    [InlineData("a tried-and-true compass",         "a tried-and-true compass")]
    [InlineData("tried-and-true",                   "tried-and-true")]
    [InlineData("a never-FALSE charm",              "a never-FALSE charm")]
    [InlineData("a too-true-to-life portrait",      "a too-true-to-life portrait")]
    [InlineData("a true-false quiz",                "a true-false quiz")]
    // the other characters a bare word may hold, on either side of the hyphen
    [InlineData("wolf_hide-pouch",                  "wolf_hide-pouch")]
    [InlineData("a wolf.hide-pouch",                "a wolf.hide-pouch")]
    [InlineData("a cat's-paw",                      "a cat's-paw")]
    [InlineData("true-false_x",                     "true-false_x")]
    [InlineData("true-false.x",                     "true-false.x")]
    [InlineData("len(wolf-hide)",                   "9")]
    public void Its_value_keeps_the_hyphen(string expr, string expected)
        => Assert.Equal(expected, ScriptExpression.EvalString(expr, NewInst()));

    [Theory]
    // numbers, a function result and a bracket still subtract, with or
    // without spaces
    [InlineData("(10 - 3 > 5)",            true)]
    [InlineData("(10-3 > 5)",              true)]
    [InlineData("(10-9 > 5)",              false)]
    [InlineData("(5--3 = 8)",              true)]
    [InlineData("(-1 < 0)",                true)]
    [InlineData("(len(\"abc\")-1 = 2)",    true)]
    [InlineData("((2 + 3)-1 = 4)",         true)]
    [InlineData("(1.5-0.5 = 1)",           true)]
    public void Subtraction_is_unchanged(string expr, bool expected)
        => Assert.Equal(expected, ScriptExpression.EvalBool(expr, NewInst()));

    [Theory]
    [InlineData("10-3",       "7")]
    [InlineData("2*3-1",      "5")]
    [InlineData("len(\"abc\")-1", "2")]
    [InlineData("abc-",       "0")]
    [InlineData("true-false", "1")]
    [InlineData("false-true", "-1")]
    public void Subtraction_value_is_unchanged(string expr, string expected)
        => Assert.Equal(expected, ScriptExpression.EvalString(expr, NewInst()));

    [Fact]
    public void A_script_finds_the_bag_it_stored()
    {
        // The shape that failed: the bag's name comes from the game, 0 means
        // "none found".
        var o = RunFixture(
            "var bag 0\n" +
            "var bag multi-strapped carryall\n" +
            "if (%bag != 0) then echo FOUND\n" +
            "if (%bag = 0) then echo NONE\n");

        Assert.Contains("FOUND", o);
        Assert.DoesNotContain("NONE", o);
        Assert.DoesNotContain(o, l => l.Contains("bad condition"));
    }

    [Fact]
    public void A_script_tells_two_hyphenated_names_apart()
    {
        var o = RunFixture(
            "var held gilt-edged dagger\n" +
            "var wanted double-headed hammer\n" +
            "if (%held = %wanted) then echo SAME\n" +
            "else echo DIFFERENT\n");

        Assert.Contains("DIFFERENT", o);
        Assert.DoesNotContain("SAME", o);
    }

    [Fact]
    public void Eval_keeps_the_name()
    {
        var o = RunFixture(
            "var bag Multi-Strapped Carryall\n" +
            "eval low tolower(%bag)\n" +
            "echo [%low]\n");

        Assert.Contains("[multi-strapped carryall]", o);
    }

    [Theory]
    // true and false count as 1 and 0: a minus between one and a number, a
    // function call or the other still subtracts
    [InlineData("(true-1 = 0)",                true)]
    [InlineData("(true-len(\"abc\") = -2)",    true)]
    [InlineData("(true-true = 0)",             true)]
    [InlineData("(true-false = 1)",            true)]
    [InlineData("(false-true = -1)",           true)]
    [InlineData("(TRUE-False = 1)",            true)]
    [InlineData("(false-TRUE = -1)",           true)]
    [InlineData("(true-false-1 = 0)",          true)]
    // a number after the hyphen, or a function call, is an operand
    [InlineData("(abc-5 = -5)",                true)]
    [InlineData("(abc-len(\"abc\") = -3)",     true)]
    [InlineData("(abc-len (\"abc\") = -3)",    true)]
    // the word operators keep working right before a negative number
    [InlineData("(not-1)",                     false)]
    [InlineData("(not -1)",                    false)]
    [InlineData("(-1 eq-1)",                   true)]
    [InlineData("(-1 eq-2)",                   false)]
    [InlineData("(0 or-1)",                    true)]
    [InlineData("(1 and-1)",                   true)]
    [InlineData("(0 and-1)",                   false)]
    // and before a word: the hyphen does not make them part of it
    [InlineData("(abc and-def)",               false)]
    [InlineData("(abc AND-def)",               false)]
    [InlineData("(abc eq-def)",                false)]
    [InlineData("(abc EQ-def)",                false)]
    [InlineData("(and-abc = 0)",               true)]
    [InlineData("(or-abc = 0)",                true)]
    [InlineData("(OR-abc = 0)",                true)]
    public void Keywords_numbers_and_calls_next_to_a_minus_are_unchanged(string expr, bool expected)
        => Assert.Equal(expected, ScriptExpression.EvalBool(expr, NewInst()));

    [Theory]
    // `not` after a word was a bad condition before and still is
    [InlineData("(abc not-def)")]
    [InlineData("(abc NOT-def)")]
    public void Not_after_a_word_is_still_refused(string expr)
        => Assert.ThrowsAny<Exception>(() => ScriptExpression.EvalBool(expr, NewInst()));

    [Fact]
    public void A_script_finds_a_bag_with_false_in_its_name()
    {
        var o = RunFixture(
            "var bag a false-bottomed chest\n" +
            "if (%bag != 0) then echo FOUND\n" +
            "else echo MISSING\n" +
            "eval saved %bag\n" +
            "echo [%saved]\n");

        Assert.Contains("FOUND", o);
        Assert.DoesNotContain("MISSING", o);
        Assert.Contains("[a false-bottomed chest]", o);
    }

    [Fact]
    public void A_script_finds_a_bag_with_true_after_the_hyphen()
    {
        var o = RunFixture(
            "var bag a tried-and-true compass\n" +
            "if (%bag != 0) then echo FOUND\n" +
            "else echo MISSING\n" +
            "eval saved %bag\n" +
            "echo [%saved]\n");

        Assert.Contains("FOUND", o);
        Assert.DoesNotContain("MISSING", o);
        Assert.Contains("[a tried-and-true compass]", o);
    }

    [Fact]
    public void A_script_finds_a_bag_whose_name_begins_with_false()
    {
        var o = RunFixture(
            "var bag false-bottomed chest\n" +
            "if (%bag != 0) then echo FOUND\n" +
            "else echo MISSING\n" +
            "eval saved %bag\n" +
            "echo [%saved]\n");

        Assert.Contains("FOUND", o);
        Assert.DoesNotContain("MISSING", o);
        Assert.Contains("[false-bottomed chest]", o);
    }

    [Fact]
    public void Evalmath_on_two_true_false_variables_still_subtracts()
    {
        var o = RunFixture(
            "var a true\n" +
            "var b false\n" +
            "evalmath n %a-%b\n" +
            "evalmath m %b-%a\n" +
            "echo [%n] [%m]\n");

        Assert.Contains("[1] [-1]", o);
    }

    [Fact]
    public void Two_word_variables_subtract_with_spaces_around_the_minus()
    {
        // without spaces the two words and the hyphen are one phrase
        var o = RunFixture(
            "var l none\n" +
            "var r none\n" +
            "if (%l - %r = 0) then echo ZERO\n" +
            "eval joined %l-%r\n" +
            "echo [%joined]\n");

        Assert.Contains("ZERO", o);
        Assert.Contains("[none-none]", o);
    }

    [Fact]
    public void Evalmath_on_a_true_false_variable_still_subtracts()
    {
        var o = RunFixture(
            "var flag true\n" +
            "evalmath a %flag-2\n" +
            "evalmath b %flag-len(\"abc\")\n" +
            "echo [%a] [%b]\n");

        Assert.Contains("[-1] [-2]", o);
    }

    [Fact]
    public void Word_operators_before_a_negative_number_still_work_in_a_script()
    {
        var o = RunFixture(
            "var n -1\n" +
            "if (not%n) then echo NOT_TRUE\n" +
            "else echo NOT_FALSE\n" +
            "if (%n eq%n) then echo EQ_TRUE\n" +
            "else echo EQ_FALSE\n");

        Assert.Contains("NOT_FALSE", o);
        Assert.Contains("EQ_TRUE", o);
        Assert.DoesNotContain(o, l => l.Contains("bad condition"));
    }

    [Fact]
    public void Evalmath_still_subtracts()
    {
        var o = RunFixture(
            "var a 10\n" +
            "var b 3\n" +
            "evalmath c %a-%b\n" +
            "echo [%c]\n");

        Assert.Contains("[7]", o);
    }
}
