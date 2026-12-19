using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// A line whose first word isn't a script command is sent to the game as it
/// stands. Genie 4 refused to load such a script ("Unknown script command"),
/// so a line like that is almost always a typo or a construct Genie 5 doesn't
/// know (public #579's <c>} else {</c>). Genie 5 keeps sending it, so a script
/// that relies on it keeps working, and now warns once per line naming it.
/// </summary>
public class ScriptUnknownCommandWarningTests : IDisposable
{
    private readonly string _dir;
    private readonly List<string> _echoed = new();
    private readonly List<string> _sent   = new();
    private readonly ScriptEngine _engine;
    private bool _suppressed;

    public ScriptUnknownCommandWarningTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "gc_unknowncmd_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _engine = new ScriptEngine(_dir, new TypeAheadSession(),
                                   sendCommand: c => _sent.Add(c), echo: l => _echoed.Add(l));
        _engine.OnConnectionState(false);   // offline: no prompt owed between sends
        _engine.WarningsSuppressed = () => _suppressed;
    }

    public void Dispose()
    {
        _engine.StopAll();
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    private void Run(string body)
    {
        File.WriteAllText(Path.Combine(_dir, "s.cmd"), body);
        Assert.True(_engine.TryStart("s", Array.Empty<string>()));
        for (int i = 0; i < 200; i++) _engine.Tick();
    }

    private string[] Warnings => _echoed.Where(l => l.Contains("is not a script command")).ToArray();

    [Fact]
    public void The_line_still_goes_to_the_game_and_a_warning_names_it()
    {
        Run("mif $Athletics.LearningRate > 33 then\necho after\n");

        Assert.Contains("mif $Athletics.LearningRate > 33 then", _sent);
        var w = Assert.Single(Warnings);
        Assert.Contains("[script] s:1 'mif' is not a script command", w);
        Assert.Contains("mif $Athletics.LearningRate > 33 then", w);
        Assert.Contains(_echoed, l => l.Contains("after"));   // the script carries on
    }

    [Fact]
    public void A_line_run_many_times_warns_once()
    {
        Run("var n 0\n:top\nbob\nmath n add 1\nif %n < 5 then goto top\n");

        Assert.Equal(5, _sent.Count(c => c == "bob"));
        Assert.Single(Warnings);
    }

    [Fact]
    public void Each_unknown_line_gets_its_own_warning()
    {
        Run("bob\nweave\nbob\n");

        Assert.Equal(3, Warnings.Length);
        Assert.Contains(Warnings, w => w.Contains("s:1 'bob'"));
        Assert.Contains(Warnings, w => w.Contains("s:2 'weave'"));
        Assert.Contains(Warnings, w => w.Contains("s:3 'bob'"));
    }

    [Theory]
    [InlineData("put look")]
    [InlineData("send look")]
    [InlineData("move north")]
    [InlineData("echo hi")]
    [InlineData("var x 1")]
    [InlineData("pause 0")]
    public void Script_commands_are_not_warned_about(string line)
    {
        Run(line + "\n");

        Assert.Empty(Warnings);
    }

    [Fact]
    public void A_bare_slash_command_is_not_warned_about()
    {
        Run("/sort inventory\n");

        Assert.Empty(Warnings);
    }

    [Fact]
    public void Ignorescriptwarnings_silences_it()
    {
        _suppressed = true;
        Run("bob\n");

        Assert.Contains("bob", _sent);
        Assert.Empty(Warnings);
    }

    [Fact]
    public void An_action_body_warns_once()
    {
        Run("action wave when ^Someone arrives\n:wait\npause 1000\ngoto wait\n");

        _engine.OnGameLine("Someone arrives.");
        for (int i = 0; i < 20; i++) _engine.Tick();
        _engine.OnGameLine("Someone arrives.");
        for (int i = 0; i < 20; i++) _engine.Tick();

        Assert.Equal(2, _sent.Count(c => c == "wave"));
        Assert.Single(Warnings);
    }

    [Theory]
    [InlineData("debuglevel 5")]
    [InlineData("DebugLevel 5")]
    public void Debuglevel_is_Genie_4s_name_for_debug(string line)
    {
        Run(line + "\n");

        Assert.Empty(_sent);
        Assert.Empty(Warnings);
    }
}
