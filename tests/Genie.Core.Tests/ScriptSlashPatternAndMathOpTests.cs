using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// public #655: a Genie 4 slash-delimited regex (<c>/…/</c>, <c>/…/i</c>) in
/// <c>matchre</c>, <c>waitforre</c> and <c>action … when</c> loses its slashes,
/// and <c>/i</c> means ignore case.
/// public #657: script <c>math</c> and <c>counter</c> take every Genie 4
/// operator spelling, and an unknown operator warns instead of doing nothing.
/// </summary>
public sealed class ScriptSlashPatternAndMathOpTests : IDisposable
{
    private readonly string _dir;
    private readonly List<string> _echoed = new();
    private readonly ScriptEngine _engine;

    public ScriptSlashPatternAndMathOpTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "gc_slashmath_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _engine = new ScriptEngine(_dir, new TypeAheadSession(),
                                   sendCommand: _ => { }, echo: l => _echoed.Add(l));
    }

    public void Dispose()
    {
        _engine.StopAll();
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    private const string Park = "echo DONE\n:park\npause 1000\ngoto park\n";

    private void Start(string body, bool park = true)
    {
        File.WriteAllText(Path.Combine(_dir, "t.cmd"), body + (park ? Park : ""));
        Assert.True(_engine.TryStart("t", Array.Empty<string>()));
        Pump(200);
    }

    private void Pump(int rounds = 20)
    {
        for (int i = 0; i < rounds; i++) { _engine.Tick(); _engine.OnPrompt(); }
    }

    private void Line(string text) { _engine.OnGameLine(text); Pump(); }

    private bool Echoed(string fragment) =>
        _echoed.Any(l => l.Contains(fragment, StringComparison.Ordinal));

    // ── #655 helper ────────────────────────────────────────────────────────

    [Theory]
    [InlineData("/a|b|c/", "a|b|c")]
    [InlineData("/You see/i", "(?i)You see")]
    [InlineData("/^Obvious (paths|exits)/", "^Obvious (paths|exits)")]
    [InlineData("^plain$", "^plain$")]
    [InlineData("/leading only", "leading only")]
    [InlineData("trailing only/", "trailing only")]
    [InlineData("a/b", "a/b")]
    [InlineData("", "")]
    public void NormalizeSlashPattern_follows_Genie_4(string input, string expected) =>
        Assert.Equal(expected, ScriptEngine.NormalizeSlashPattern(input));

    // ── #655 in scripts ────────────────────────────────────────────────────

    [Fact]
    public void Matchre_with_slashes_matches_every_alternative()
    {
        Start("matchre HIT /alpha|beta|gamma/\nmatchwait\n:HIT\necho GOT $0\n", park: false);
        Line("you notice gamma here");
        Assert.True(Echoed("GOT gamma"));
    }

    [Fact]
    public void Matchre_slash_i_ignores_case()
    {
        Start("matchre HIT /obvious paths/i\nmatchwait\n:HIT\necho GOT IT\n", park: false);
        Line("Obvious paths: north.");
        Assert.True(Echoed("GOT IT"));
    }

    [Fact]
    public void Waitforre_with_slashes_resumes()
    {
        Start("waitforre /Obvious (paths|exits)/\necho RESUMED\n", park: false);
        Assert.False(Echoed("RESUMED"));
        Line("Obvious exits: none.");
        Assert.True(Echoed("RESUMED"));
    }

    [Fact]
    public void Action_with_slash_i_fires_case_insensitively()
    {
        Start("action echo FIRED when /you see a goblin/i\n");
        Line("You see a goblin.");
        Assert.True(Echoed("FIRED"));
    }

    [Fact]
    public void Action_remove_with_slashes_removes_the_slash_action()
    {
        Start("action echo FIRED when /goblin/\naction remove /goblin/\n");
        Assert.Empty(_engine.Instances.Single().Actions);
    }

    // ── #657 ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("sub 3", "7")]
    [InlineData("substract 3", "7")]
    [InlineData("- 3", "7")]
    [InlineData("+ 1", "11")]
    [InlineData("* 2", "20")]
    [InlineData("/ 4", "2.5")]
    [InlineData("mod 3", "1")]
    [InlineData("= 4", "4")]
    [InlineData("subtract 3", "7")]
    public void Math_accepts_every_Genie_4_operator(string opAndArg, string expected)
    {
        Start($"var n 10\nmath n {opAndArg}\necho N=%n\n");
        Assert.True(Echoed($"N={expected}"), string.Join(" | ", _echoed));
    }

    [Fact]
    public void Math_issue_example_prints_8()
    {
        Start("var n 10\nmath n sub 3\nmath n + 1\necho N=%n\n");
        Assert.True(Echoed("N=8"), string.Join(" | ", _echoed));
    }

    [Fact]
    public void Counter_accepts_short_forms()
    {
        Start("counter set 5\ncounter sub 2\necho C=%c\n");
        Assert.True(Echoed("C=3"), string.Join(" | ", _echoed));
    }

    [Fact]
    public void Math_with_an_unknown_operator_warns_and_keeps_the_value()
    {
        Start("var n 10\nmath n frobnicate 3\necho N=%n\n");
        Assert.True(Echoed("unknown operator 'frobnicate'"));
        Assert.True(Echoed("N=10"));
    }
}
