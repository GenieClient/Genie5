using System;
using System.Collections.Generic;
using System.IO;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// #561: a bare word with a period in it that is not a number, such as a
/// variable holding `.cax`, was read as a number. The parse failed, the line
/// printed "bad condition … The input string '.' was not in a correct
/// format" and the condition was treated as false. Genie 4 never failed on
/// one. It is now text, while a plain decimal is still a number.
/// </summary>
public class PeriodWordConditionTests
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
        var dir = Path.Combine(Path.GetTempPath(), "gc_period_" + Guid.NewGuid().ToString("N"));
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
    // the report: a leading period
    [InlineData("(.cax != 0)",            true)]
    [InlineData("(.cax = 0)",             false)]
    [InlineData(".cax != 0",              true)]
    [InlineData("(.cax = .cax)",          true)]
    [InlineData("(.cax = .res)",          false)]
    [InlineData("(.cax = \".cax\")",      true)]
    [InlineData("(.cax != \"\")",         true)]
    [InlineData("(.cax.foo != 0)",        true)]
    // a period alone, or more than one
    [InlineData("(. != 0)",               true)]
    [InlineData("(... = ...)",            true)]
    // a number followed by more than a decimal part
    [InlineData("(5.1.0 = 5.1.0)",        true)]
    [InlineData("(5.1.0 = 5.1.1)",        false)]
    [InlineData("(5.1.0 != 0)",           true)]
    [InlineData("(3.cax != 0)",           true)]
    // inside a larger condition
    [InlineData("((.cax != 0) && (1 = 1))", true)]
    [InlineData("((.cax = 0) || (1 = 2))",  false)]
    public void A_word_with_a_period_is_text(string expr, bool expected)
        => Assert.Equal(expected, ScriptExpression.EvalBool(expr, NewInst()));

    [Theory]
    [InlineData(".cax",                ".cax")]
    [InlineData("5.1.0",               "5.1.0")]
    [InlineData(".cax spell",          ".cax spell")]
    [InlineData("tolower(.CAX)",       ".cax")]
    [InlineData("len(.cax)",           "4")]
    public void Its_value_keeps_the_period(string expr, string expected)
        => Assert.Equal(expected, ScriptExpression.EvalString(expr, NewInst()));

    [Theory]
    // plain decimals, with or without a leading digit, are still numbers
    [InlineData("(1.5 = 1.50)",   true)]
    [InlineData("(.5 = 0.5)",     true)]
    [InlineData("(.5 > 0.4)",     true)]
    [InlineData("(5. = 5)",       true)]
    [InlineData("(1.5-0.5 = 1)",  true)]
    [InlineData("(10-3 > 5)",     true)]
    [InlineData("(2.5 * 2 = 5)",  true)]
    public void A_plain_decimal_is_still_a_number(string expr, bool expected)
        => Assert.Equal(expected, ScriptExpression.EvalBool(expr, NewInst()));

    [Fact]
    public void A_script_with_a_period_value_takes_the_true_branch()
    {
        // The shape in the report: a script that keeps a command in a variable.
        var o = RunFixture(
            "var magicloop .cax\n" +
            "if (%magicloop != 0) then echo LOOPING\n" +
            "if (%magicloop = 0) then echo NONE\n");

        Assert.Contains("LOOPING", o);
        Assert.DoesNotContain("NONE", o);
        Assert.DoesNotContain(o, l => l.Contains("bad condition"));
    }
}
