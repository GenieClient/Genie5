using System;
using System.Collections.Generic;
using System.IO;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Session Insights' loop detector hangs off
/// <see cref="ScriptEngine.LabelEntered"/>, which must fire for every way a
/// script enters a label: fall-through ("passing label"), <c>goto</c>,
/// <c>gosub</c>, and a <c>match</c> jump. Same temp-script harness as
/// <see cref="ScriptFinishedEventTests"/>.
/// </summary>
public class ScriptLabelEnteredTests
{
    private static List<(string Script, string Label)> Run(string body, int ticks = 50,
                                                          Action<ScriptEngine>? between = null)
    {
        var entered = new List<(string, string)>();
        var dir = Path.Combine(Path.GetTempPath(), "gc_label_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "t.cmd"), body);
            var engine = new ScriptEngine(dir, new TypeAheadSession(),
                                          sendCommand: _ => { }, echo: _ => { });
            engine.LabelEntered += (script, label) => entered.Add((script, label));
            engine.TryStart("t", new List<string>());
            for (int i = 0; i < ticks; i++)
            {
                engine.Tick();
                between?.Invoke(engine);
            }
            return entered;
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }

    [Fact]
    public void Fall_through_into_a_label_fires_the_event()
    {
        var entered = Run("echo a\nFALL:\necho b\n");
        Assert.Contains(("t", "FALL"), entered);
    }

    [Fact]
    public void Goto_fires_the_event()
    {
        var entered = Run("goto TARGET\nTARGET:\nexit\n");
        Assert.Contains(("t", "TARGET"), entered);
    }

    [Fact]
    public void Gosub_fires_the_event()
    {
        var entered = Run("gosub SUB\nexit\nSUB:\nreturn\n");
        Assert.Contains(("t", "SUB"), entered);
    }

    [Fact]
    public void Match_jump_fires_the_event()
    {
        var entered = Run(
            "match HIT the sky is blue\nmatchwait 5\nexit\nHIT:\nexit\n",
            between: engine => engine.OnGameLine("the sky is blue today"));
        Assert.Contains(("t", "HIT"), entered);
    }

    [Fact]
    public void A_looping_goto_fires_once_per_entry()
    {
        var entered = Run("TOP:\ngoto TOP\n", ticks: 20);
        var top = entered.FindAll(e => e.Label == "TOP").Count;
        Assert.True(top >= 10, $"expected at least 10 TOP entries, saw {top}");
    }
}
