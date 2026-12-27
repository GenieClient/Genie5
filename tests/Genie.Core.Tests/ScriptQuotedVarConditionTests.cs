using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #645: a variable whose VALUE contains a double quote broke the
/// condition it was substituted into. <c>if (matchre("$roomdesc", "Ylono"))</c>
/// in a room whose description quotes a banner ("Best Repairs in Elanthia!")
/// failed with "bad condition … missing ')' after matchre(" and was treated as
/// false, because the line was substituted first and the value's quotes were
/// then read as the end of the string literal.
///
/// The fix treats a value substituted inside a quoted literal as data: its
/// quotes stay part of the string. A value outside quotes is untouched.
/// </summary>
public class ScriptQuotedVarConditionTests
{
    private const string Desc =
        "Feeble light from an ancient lantern does little to lessen the shadows. " +
        "Ylono huddles behind a rickety wooden table.  A smoke-stained banner hung " +
        "from the rafters proudly proclaims, \"Best Repairs in Elanthia!\"";

    private static List<string> Run(string body, IDictionary<string, string> globals)
    {
        var echoed = new List<string>();
        var dir = Path.Combine(Path.GetTempPath(), "gc_qvar_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "t.cmd"), body);
            var engine = new ScriptEngine(dir, new TypeAheadSession(),
                                          sendCommand: _ => { }, echo: l => echoed.Add(l));
            foreach (var kv in globals) engine.Globals[kv.Key] = kv.Value;
            Assert.True(engine.TryStart("t", new List<string>()));
            for (int i = 0; i < 40 && engine.RunningScriptNames().Any(); i++)
                engine.Tick();
            return echoed;
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }

    private static void AssertNoBadCondition(List<string> echoed) =>
        Assert.False(echoed.Any(l => l.Contains("bad condition") || l.Contains("missing 'then'")), string.Join(" | ", echoed));

    [Fact]
    public void Matchre_on_a_value_with_quotes_matches()
    {
        var o = Run("if (matchre(\"$roomdesc\", \"Ylono\")) then echo yes\nelse echo no\n",
                    new Dictionary<string, string> { ["roomdesc"] = Desc });
        AssertNoBadCondition(o);
        Assert.Contains("yes", o);
        Assert.DoesNotContain("no", o);
    }

    [Fact]
    public void The_quotes_in_the_value_are_matchable_data()
    {
        // `.` stands for each quote: the value reaches the regex with its quotes
        // intact, the closing one at the very end.
        var o = Run("if matchre(\"$roomdesc\", \"proclaims, .Best Repairs in Elanthia!.$\") then echo yes\nelse echo no\n",
                    new Dictionary<string, string> { ["roomdesc"] = Desc });
        AssertNoBadCondition(o);
        Assert.Contains("yes", o);
    }

    [Fact]
    public void An_odd_number_of_quotes_still_finds_then()
    {
        // One quote in the value: the quote-aware then-scanner used to read the
        // rest of the line, `then` included, as string content.
        var o = Run("if contains(\"$x\", \"hello\") then echo yes\nelse echo no\n",
                    new Dictionary<string, string> { ["x"] = "Renucci says, \"hello there" });
        AssertNoBadCondition(o);
        Assert.Contains("yes", o);
    }

    [Fact]
    public void Equality_with_a_quoted_value_compares_whole_text()
    {
        var o = Run("if (\"$x\" = \"$y\") then echo same\nelse echo diff\n",
                    new Dictionary<string, string> { ["x"] = "a \"b\" c", ["y"] = "a \"b\" c" });
        AssertNoBadCondition(o);
        Assert.Contains("same", o);
    }

    [Fact]
    public void The_then_branch_still_sees_the_raw_value()
    {
        var o = Run("if matchre(\"$roomdesc\", \"Ylono\") then echo $roomdesc\n",
                    new Dictionary<string, string> { ["roomdesc"] = Desc });
        AssertNoBadCondition(o);
        Assert.Contains(Desc, o);
    }

    [Fact]
    public void While_and_local_vars_are_covered_too()
    {
        var o = Run("var n 0\nwhile (contains(\"$x\", \"hi\") && %n < 2) then {\n  echo loop\n  math n add 1\n}\necho done\n",
                    new Dictionary<string, string> { ["x"] = "say \"hi\"" });
        AssertNoBadCondition(o);
        Assert.Equal(2, o.Count(l => l == "loop"));
        Assert.Contains("done", o);
    }
}
