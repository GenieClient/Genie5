using System;
using System.Collections.Generic;
using System.IO;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #683: a variable holding a Lich-style id such as `#149975753`
/// reached the condition parser as `(#149975753 != 0)`, which failed on the
/// `#` with "bad condition … unexpected '#'" and counted as false. Genie 4
/// splits a condition on its separators only and compares anything else as
/// text, so the id is a string and `!= 0` is true.
/// </summary>
public class HashTokenConditionTests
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
        var dir = Path.Combine(Path.GetTempPath(), "gc_hash_" + Guid.NewGuid().ToString("N"));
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
    // the report
    [InlineData("(#149975753 != 0)",              true)]
    [InlineData("(#149975753 = 0)",               false)]
    [InlineData("#149975753 != 0",                true)]
    [InlineData("(#149975753 = #149975753)",      true)]
    [InlineData("(#149975753 = #1)",              false)]
    [InlineData("(#149975753 = \"#149975753\")",  true)]
    [InlineData("(#149975753 != \"\")",           true)]
    // other punctuation Genie 4 never split on
    [InlineData("(@home = @home)",                true)]
    [InlineData("(~x != 0)",                      true)]
    [InlineData("(# = #)",                        true)]
    // inside a larger condition
    [InlineData("((#12 != 0) && (1 = 1))",        true)]
    [InlineData("((#12 = 0) || (1 = 2))",         false)]
    public void A_hash_id_is_text(string expr, bool expected)
        => Assert.Equal(expected, ScriptExpression.EvalBool(expr, NewInst()));

    [Theory]
    [InlineData("#149975753",         "#149975753")]
    [InlineData("tolower(#ABC)",      "#abc")]
    [InlineData("len(#123)",          "4")]
    public void Its_value_keeps_the_hash(string expr, string expected)
        => Assert.Equal(expected, ScriptExpression.EvalString(expr, NewInst()));

    [Theory]
    [InlineData("(1 = 1) & (2 = 2)")]
    [InlineData("(1 = 1) , (2 = 2)")]
    public void Stray_separators_are_still_an_error(string expr)
        => Assert.ThrowsAny<Exception>(() => ScriptExpression.Eval(expr, NewInst()));

    [Fact]
    public void A_script_with_a_hash_id_takes_the_true_branch()
    {
        var o = RunFixture(
            "var enemy #149975753\n" +
            "if (%enemy != 0) then echo TARGET\n" +
            "if (%enemy = 0) then echo NONE\n");

        Assert.Contains("TARGET", o);
        Assert.DoesNotContain("NONE", o);
        Assert.DoesNotContain(o, l => l.Contains("bad condition"));
    }
}
