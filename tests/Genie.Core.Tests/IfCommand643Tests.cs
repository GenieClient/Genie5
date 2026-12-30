using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #643 — Genie 4's <c>#if {condition} {command} [{else command}]</c>,
/// the conditional a trigger, alias or macro action uses. Genie 5 had no such
/// command ("Unknown command: if"). With it comes the <c>\$name</c> escape in
/// command text, which the reported trigger depends on to hold a variable back
/// until the trigger fires.
/// </summary>
public class IfCommand643Tests : IAsyncLifetime
{
    private string    _dir  = "";
    private GenieCore _core = null!;
    private readonly List<string> _lines = new();

    public Task InitializeAsync()
    {
        _dir  = Path.Combine(Path.GetTempPath(), "genie_if643_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        _core.EchoLine += _lines.Add;
        _core.EchoStyledLine += (text, _, _) => _lines.Add(text);   // #echo with a colour
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _core.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private void Run(string command) => _core.Commands.ProcessInput(command);

    private bool Saw(string text) => _lines.Any(l => l.Contains(text, StringComparison.Ordinal));

    // ── the command ──────────────────────────────────────────────────────────

    [Fact]
    public void True_condition_runs_the_command_and_not_the_else()
    {
        Run("#if {(1 = 1)} {#echo YES-BRANCH} {#echo NO-BRANCH}");
        Assert.True(Saw("YES-BRANCH"));
        Assert.False(Saw("NO-BRANCH"));
        Assert.False(Saw("Unknown command"));
    }

    [Fact]
    public void False_condition_runs_the_else()
    {
        Run("#if {(1 = 2)} {#echo YES-BRANCH} {#echo NO-BRANCH}");
        Assert.False(Saw("YES-BRANCH"));
        Assert.True(Saw("NO-BRANCH"));
    }

    [Fact]
    public void False_condition_with_no_else_does_nothing()
    {
        Run("#if {(1 = 2)} {#echo YES-BRANCH}");
        Assert.Empty(_lines);
    }

    [Fact]
    public void A_semicolon_inside_the_braces_belongs_to_the_branch()
    {
        Run("#if {(1 = 2)} {#echo FIRST;#echo SECOND};#echo AFTER");
        Assert.False(Saw("FIRST"));
        Assert.False(Saw("SECOND"));
        Assert.True(Saw("AFTER"));

        _lines.Clear();
        Run("#if {(1 = 1)} {#echo FIRST;#echo SECOND};#echo AFTER");
        Assert.Equal(new[] { "FIRST", "SECOND", "AFTER" },
                     _lines.Where(l => l is "FIRST" or "SECOND" or "AFTER"));
    }

    [Fact]
    public void An_unbraced_command_runs_to_the_end_of_the_line()
    {
        Run("#if {(1 = 1)} #echo hello there friend");
        Assert.True(Saw("hello there friend"));
    }

    [Fact]
    public void The_condition_reads_variables()
    {
        Run("#var hits 5");
        _lines.Clear();
        Run("#if {($hits > 3)} {#echo MANY} {#echo FEW}");
        Assert.True(Saw("MANY"));

        Run("#var hits 2");
        _lines.Clear();
        Run("#if {($hits > 3)} {#echo MANY} {#echo FEW}");
        Assert.True(Saw("FEW"));
    }

    [Fact]
    public void The_condition_compares_text()
    {
        Run("#var calling Paladin");
        _lines.Clear();
        Run("#if {(\"$calling\" = \"Paladin\")} {#echo SMITE} {#echo NOPE}");
        Assert.True(Saw("SMITE"));
    }

    [Fact]
    public void An_undefined_variable_in_the_condition_is_compared_as_text()
    {
        Run("#if {($nosuchvar643 != 1)} {#echo NOT-ONE} {#echo ONE}");
        Assert.False(Saw("bad condition"));
        Assert.True(Saw("NOT-ONE"));
    }

    [Fact]
    public void A_branch_that_is_a_game_command_is_sent()
    {
        // Offline, a game-bound command is echoed as the command line.
        Run("#if {(1 = 1)} {stand}");
        Assert.Contains("stand", _lines);
    }

    [Fact]
    public void A_condition_that_cannot_be_read_says_so_and_counts_as_false()
    {
        Run("#if {(1 = } {#echo YES-BRANCH} {#echo NO-BRANCH}");
        Assert.True(Saw("[if] bad condition"));
        Assert.False(Saw("YES-BRANCH"));
        Assert.True(Saw("NO-BRANCH"));
    }

    [Fact]
    public void Too_few_arguments_shows_the_usage()
    {
        Run("#if {(1 = 1)}");
        Assert.True(Saw("Usage: #if {condition} {command} [{else command}]"));
    }

    // ── the reported trigger ─────────────────────────────────────────────────

    private const string ReportedTrigger =
        @"#trigger {^A good positive attitude} {#if {(\\$stand != 1)} {#echo ;#echo #000000 **** Stand Up ****};#echo ;#echo #000000 **** Yes Message ****} {test}";

    [Fact]
    public void The_reported_trigger_tests_the_variable_when_it_fires()
    {
        Run("#var stand 0");
        Run(ReportedTrigger);
        _lines.Clear();

        _core.Triggers.ProcessLine("A good positive attitude never hurts.");
        Assert.False(Saw("Unknown command"));
        Assert.False(Saw("bad condition"));
        Assert.True(Saw("**** Stand Up ****"));
        Assert.True(Saw("**** Yes Message ****"));

        // The variable changes after the trigger was made: the next firing
        // sees the new value, which is the point of the escape.
        Run("#var stand 1");
        _lines.Clear();
        _core.Triggers.ProcessLine("A good positive attitude never hurts.");
        Assert.False(Saw("**** Stand Up ****"));
        Assert.True(Saw("**** Yes Message ****"));
    }

    [Fact]
    public void The_reported_trigger_made_by_a_script_tests_the_variable_when_it_fires()
    {
        // As reported: the trigger is made by a script's put, with the
        // variable already defined when the script runs.
        Run("#var stand 0");
        var file = Path.Combine(_dir, "if643_probe.cmd");
        File.WriteAllText(file, "put " + ReportedTrigger + "\nexit\n");
        Assert.True(_core.Scripts.TryStartFile(file));
        for (int i = 0; i < 50; i++) _core.Scripts.Tick();
        _lines.Clear();

        _core.Triggers.ProcessLine("A good positive attitude never hurts.");
        Assert.False(Saw("bad condition"));
        Assert.True(Saw("**** Stand Up ****"));

        Run("#var stand 1");
        _lines.Clear();
        _core.Triggers.ProcessLine("A good positive attitude never hurts.");
        Assert.False(Saw("**** Stand Up ****"));
        Assert.True(Saw("**** Yes Message ****"));
    }

    [Fact]
    public void A_trigger_action_with_a_plain_variable_works_too()
    {
        // What the Triggers panel stores when the action is typed there.
        Run("#var stand 0");
        _core.Triggers.AddTrigger("^You nod", "#if {($stand != 1)} {#echo STAND-UP} {#echo ALREADY-UP}");
        _lines.Clear();
        _core.Triggers.ProcessLine("You nod.");
        Assert.True(Saw("STAND-UP"));

        Run("#var stand 1");
        _lines.Clear();
        _core.Triggers.ProcessLine("You nod.");
        Assert.True(Saw("ALREADY-UP"));
    }

    [Fact]
    public void An_alias_made_with_an_escaped_variable_tests_it_when_the_alias_runs()
    {
        // Typed: the #alias line gets one variable pass, so the variable is
        // escaped to keep it out of the stored alias.
        _core.Scripts.Globals["standing"] = "1";
        Run(@"#alias add {su643} {#if {(\$standing = 0)} {#echo GET-UP} {#echo ALREADY-UP}}");
        _lines.Clear();

        Run("su643");
        Assert.True(Saw("ALREADY-UP"));

        _core.Scripts.Globals["standing"] = "0";
        _lines.Clear();
        Run("su643");
        Assert.True(Saw("GET-UP"));
    }

    // ── the escape ───────────────────────────────────────────────────────────

    [Fact]
    public void A_backslash_dollar_that_is_not_a_variable_is_echoed_as_typed()
    {
        Run(@"#echo cost \$5 and gold\$");
        Assert.Contains(@"cost \$5 and gold\$", _lines);
    }

    [Theory]
    [InlineData(@"#echo \$stand",        @"#echo $stand")]        // held back, backslash taken off
    [InlineData(@"#echo \\$stand",       @"#echo \$stand")]       // one backslash per pass
    [InlineData(@"#echo $stand",         @"#echo 0")]             // unescaped: replaced as before
    [InlineData(@"#echo \$stand $stand", @"#echo $stand 0")]
    [InlineData(@"cost \$5 each",        @"cost \$5 each")]       // a regex's literal dollar is untouched
    [InlineData(@"gold\$",               @"gold\$")]
    [InlineData(@"^\$(\d+)",             @"^\$(\d+)")]
    public void Backslash_dollar_holds_a_variable_back_for_one_pass(string text, string expected)
    {
        _core.Scripts.Globals["stand"] = "0";
        Assert.Equal(expected, _core.Scripts.ExpandGlobalVars(text));
    }
}
