using System;
using System.Collections.Generic;
using System.IO;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #560 — after #556 a hyphen between two letters in an unquoted word
/// is text, but a hyphen next to a digit was still subtraction:
/// <c>(tier-2 pouch != 0)</c> failed with "unexpected token at: pouch", and
/// <c>(3-stone ring = 3-carat ring)</c> was true (3 minus a word on each
/// side). Genie 4 reads both as text. Arithmetic like <c>%count-1</c>,
/// <c>10-3</c> and <c>abc-5</c> must stay subtraction.
/// </summary>
public class HyphenDigitConditionTests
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
        var dir = Path.Combine(Path.GetTempPath(), "gc_hyphen560_" + Guid.NewGuid().ToString("N"));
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
    // a word, a hyphen, a number, then another word
    [InlineData("(tier-2 pouch != 0)",                 true)]
    [InlineData("(tier-2 pouch = 0)",                  false)]
    [InlineData("(tier-2 pouch = tier-2 pouch)",       true)]
    [InlineData("(tier-2 pouch = tier-3 pouch)",       false)]
    [InlineData("(a tier-2 pouch != 0)",               true)]
    [InlineData("(tier-2 pouch)",                      true)]
    // letters after the digits
    [InlineData("(tier-2nd pouch = tier-3rd pouch)",   false)]
    [InlineData("(tier-2nd = tier-2nd)",               true)]
    [InlineData("(tier-2nd != 0)",                     true)]
    // a number joined to a word
    [InlineData("(3-stone ring = 3-carat ring)",       false)]
    [InlineData("(3-stone ring = 3-stone ring)",       true)]
    [InlineData("(3-stone ring != 0)",                 true)]
    [InlineData("(a 3-stone ring = a 3-carat ring)",   false)]
    [InlineData("(a 3-stone ring != 0)",               true)]
    [InlineData("(10-sided die = 20-sided die)",       false)]
    [InlineData("(3-stone ring = \"3-stone ring\")",   true)]
    [InlineData("contains(a 3-stone ring, stone)",     true)]
    [InlineData("((tier-2 pouch != 0) && (3-stone ring != 0))", true)]
    public void A_hyphen_next_to_a_digit_in_a_name_is_text(string expr, bool expected)
        => Assert.Equal(expected, ScriptExpression.EvalBool(expr, NewInst()));

    [Theory]
    [InlineData("tier-2 pouch",     "tier-2 pouch")]
    [InlineData("a tier-2 pouch",   "a tier-2 pouch")]
    [InlineData("3-stone ring",     "3-stone ring")]
    [InlineData("a 3-stone ring",   "a 3-stone ring")]
    [InlineData("tier-2nd",         "tier-2nd")]
    [InlineData("3-stone",          "3-stone")]
    public void Its_value_keeps_the_hyphen(string expr, string expected)
        => Assert.Equal(expected, ScriptExpression.Eval(expr, NewInst()));

    [Theory]
    // numbers on both sides
    [InlineData("(10-3 = 7)",          true)]
    [InlineData("(5--3 = 8)",          true)]
    [InlineData("(10 - 3 = 7)",        true)]
    [InlineData("(1.5-0.5 = 1)",       true)]
    // a word minus a number, with no word after it
    [InlineData("(abc-5 = -5)",        true)]
    [InlineData("(abc-5)",             true)]
    [InlineData("(tier-2 = -2)",       true)]
    // a word operator after the number ends the operand
    // (read as text, "abc-1" would not equal -1)
    [InlineData("(abc-1 eq -1)",       true)]
    [InlineData("(abc-1 EQ -1)",       true)]
    [InlineData("(0 or abc-1 eq -1)",  true)]
    [InlineData("(abc-1 eq -1 and 1)", true)]
    // true/false are values next to a number
    [InlineData("(true-1 = 0)",        true)]
    [InlineData("(3-true = 2)",        true)]
    [InlineData("(3-false = 3)",       true)]
    // a function call after the hyphen
    [InlineData("(10-len(\"abc\") = 7)", true)]
    public void Arithmetic_is_unchanged(string expr, bool expected)
        => Assert.Equal(expected, ScriptExpression.EvalBool(expr, NewInst()));

    [Fact]
    public void The_issue_script_finds_the_bag()
    {
        var o = RunFixture(
            "var bag tier-2 pouch\n" +
            "if (%bag != 0) then echo HAS BAG\n" +
            "echo DONE\n");

        Assert.Contains("HAS BAG", o);
        Assert.Contains("DONE", o);
        Assert.DoesNotContain(o, l => l.Contains("bad condition", StringComparison.OrdinalIgnoreCase)
                                   || l.Contains("unexpected", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_script_tells_two_numbered_names_apart()
    {
        var o = RunFixture(
            "var a 3-stone ring\n" +
            "var b 3-carat ring\n" +
            "if (%a = %b) then echo SAME\n" +
            "else echo DIFFERENT\n");

        Assert.Contains("DIFFERENT", o);
        Assert.DoesNotContain("SAME", o);
    }

    [Fact]
    public void A_counter_minus_one_still_subtracts()
    {
        var o = RunFixture(
            "var count 5\n" +
            "if (%count-1 = 4) then echo FOUR\n" +
            "else echo WRONG\n");

        Assert.Contains("FOUR", o);
        Assert.DoesNotContain("WRONG", o);
    }
}
