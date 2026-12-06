using System;
using System.Collections.Generic;
using System.IO;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #448. The built-in Spell Timer sets <c>$SpellTimer.&lt;Spell&gt;.active</c>
/// / <c>.duration</c> the first time a spell shows in Active Spells. Genie 4's
/// plugin kept them in the saved variables, so a script's first
/// <c>if ($SpellTimer.SwirlingWinds.duration = 0) then …</c> was true for a
/// spell that is down. Here the name stayed literal until the spell had been
/// seen, so the test was never true. An unset Spell Timer variable reads 0.
/// </summary>
public class SpellTimerUnseenSpellVarTests
{
    private static List<string> Run(string body, IDictionary<string, string>? globals = null)
    {
        var echoed = new List<string>();
        var dir = Path.Combine(Path.GetTempPath(), "gc_stunseen_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "t.cmd"), body);
            var engine = new ScriptEngine(dir, new TypeAheadSession(),
                                          sendCommand: _ => { }, echo: l => echoed.Add(l));
            if (globals is not null)
                foreach (var (k, v) in globals) engine.Globals[k] = v;
            engine.TryStart("t", new List<string>());
            for (int i = 0; i < 300; i++) engine.Tick();
            return echoed;
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }

    [Theory]
    [InlineData("duration")]
    [InlineData("active")]
    [InlineData("charge")]
    public void AnUnseenSpell_ReadsZero_SoTheIsItDownTestIsTrue(string field)
    {
        var echoed = Run(
            $"if ($SpellTimer.SwirlingWinds.{field} = 0) then echo DOWN\n" +
            "echo done\n");

        Assert.Contains(echoed, l => l.Contains("DOWN"));
    }

    [Fact]
    public void AnUnseenSpell_SubstitutesAsZeroInText()
    {
        var echoed = Run("echo left=$SpellTimer.SwirlingWinds.duration.\n");

        Assert.Contains(echoed, l => l.Contains("left=0."));
    }

    [Fact]
    public void APublishedValue_Wins()
    {
        var echoed = Run(
            "if ($SpellTimer.SwirlingWinds.duration = 0) then echo DOWN\n" +
            "echo left=$SpellTimer.SwirlingWinds.duration\n",
            new Dictionary<string, string> { ["SpellTimer.SwirlingWinds.duration"] = "12" });

        Assert.DoesNotContain(echoed, l => l.Contains("DOWN"));
        Assert.Contains(echoed, l => l.Contains("left=12"));
    }

    [Theory]
    [InlineData("$SpellTimer.SwirlingWinds.remaining")]   // not a Spell Timer field
    [InlineData("$SpellTimer.SwirlingWinds")]             // no field
    [InlineData("$SpellTimer.duration")]                  // no spell
    [InlineData("$Skill.Evasion.duration")]               // another family
    public void OtherUndefinedNames_StayLiteral(string name)
    {
        var echoed = Run($"echo [{name}]\n");

        Assert.Contains(echoed, l => l.Contains($"[{name}]"));
    }

    [Fact]
    public void ALongerUndefinedName_IsNotCutShortAtTheField()
    {
        // "durationleft" is not a Spell Timer field; the shrink search must not
        // answer 0 for the "duration" inside it.
        var echoed = Run("echo [$SpellTimer.SwirlingWinds.durationleft]\n");

        Assert.Contains(echoed, l => l.Contains("[$SpellTimer.SwirlingWinds.durationleft]"));
    }
}
