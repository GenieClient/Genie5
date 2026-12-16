using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Genie.Core.Commanding;
using Genie.Core.Config;
using Genie.Core.Queue;
using Genie.Core.Runtime;
using Genie.Core.Variables;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #580 — <c>#math &lt;variable&gt; &lt;operation&gt; &lt;number&gt;</c>
/// changes a <c>$</c> variable in place (Genie 4 Core/Command.cs
/// <c>case "math"</c> + Utility.MathCalc). Genie 5 had no <c>math</c> case, so
/// the command fell through to "Unknown command: math" and the variable never
/// changed.
/// </summary>
public class MathCommandTests : IDisposable
{
    private readonly string      _root;
    private readonly GenieConfig _config;

    public MathCommandTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "genie_math_tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        var lds = new LocalDirectoryService("GenieMathTest", _root);
        lds.UseExplicitRoot(_root);
        _config = new GenieConfig(lds);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
        catch { /* best-effort temp cleanup */ }
    }

    private (CommandEngine Engine, VariableEngine Vars, FakeCommandHost Host) NewEngine()
    {
        var host   = new FakeCommandHost();
        var engine = new CommandEngine(_config, new CommandQueue(), new EventQueue(), host);
        var vars   = new VariableEngine(engine);
        engine.Variables = vars;
        return (engine, vars, host);
    }

    // -- Each operation and its aliases ---------------------------------------

    [Theory]
    [InlineData("add", "15")]
    [InlineData("+", "15")]
    [InlineData("subtract", "5")]
    [InlineData("sub", "5")]
    [InlineData("substract", "5")]
    [InlineData("-", "5")]
    [InlineData("set", "5")]
    [InlineData("=", "5")]
    [InlineData("multiply", "50")]
    [InlineData("*", "50")]
    [InlineData("divide", "2")]
    [InlineData("/", "2")]
    [InlineData("modulus", "0")]
    [InlineData("mod", "0")]
    [InlineData("%", "0")]
    [InlineData("ADD", "15")]
    public void Each_operation_changes_the_variable(string op, string expected)
    {
        var (engine, vars, host) = NewEngine();
        vars.Store.Set("counter", "10");

        engine.ProcessInput($"#math counter {op} 5");

        Assert.Equal(expected, vars.Store.Get("counter"));
        Assert.Empty(host.Echoed);
    }

    [Fact]
    public void The_issue_example_adds_one()
    {
        var (engine, vars, host) = NewEngine();
        engine.ProcessInput("#var test.counter 5");
        engine.ProcessInput("#math test.counter add 1");

        Assert.Equal("6", vars.Store.Get("test.counter"));
        Assert.DoesNotContain(host.Echoed, e => e.Contains("Unknown command", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Modulus_keeps_the_remainder()
    {
        var (engine, vars, _) = NewEngine();
        vars.Store.Set("n", "17");
        engine.ProcessInput("#math n mod 5");
        Assert.Equal("2", vars.Store.Get("n"));
    }

    // -- Genie 4's edge rules ---------------------------------------------------

    [Fact]
    public void A_missing_variable_counts_as_zero_and_is_created()
    {
        var (engine, vars, _) = NewEngine();
        engine.ProcessInput("#math newvar add 1");
        Assert.Equal("1", vars.Store.Get("newvar"));
    }

    [Fact]
    public void A_non_numeric_variable_counts_as_zero()
    {
        var (engine, vars, _) = NewEngine();
        vars.Store.Set("word", "hello");
        engine.ProcessInput("#math word add 3");
        Assert.Equal("3", vars.Store.Get("word"));
    }

    [Fact]
    public void A_negative_number_counts_as_zero()
    {
        var (engine, vars, _) = NewEngine();
        vars.Store.Set("x", "7");
        engine.ProcessInput("#math x add -5");
        Assert.Equal("7", vars.Store.Get("x"));
    }

    [Fact]
    public void A_missing_or_non_numeric_number_counts_as_zero()
    {
        var (engine, vars, _) = NewEngine();
        vars.Store.Set("x", "7");
        engine.ProcessInput("#math x set");
        Assert.Equal("0", vars.Store.Get("x"));

        vars.Store.Set("y", "7");
        engine.ProcessInput("#math y add lots");
        Assert.Equal("7", vars.Store.Get("y"));
    }

    [Fact]
    public void Decimals_are_kept_and_read_as_Genie_4_wrote_them()
    {
        var (engine, vars, _) = NewEngine();
        vars.Store.Set("f", "0.1");
        engine.ProcessInput("#math f add 0.2");
        Assert.Equal("0.3", vars.Store.Get("f"));

        vars.Store.Set("h", "5");
        engine.ProcessInput("#math h divide 2");
        Assert.Equal("2.5", vars.Store.Get("h"));
    }

    [Fact]
    public void Zero_mod_anything_stays_zero()
    {
        var (engine, vars, host) = NewEngine();
        vars.Store.Set("z", "0");
        engine.ProcessInput("#math z mod 0");
        Assert.Equal("0", vars.Store.Get("z"));
        Assert.Empty(host.Echoed);
    }

    // -- Errors -------------------------------------------------------------------

    [Fact]
    public void An_unknown_operation_reports_and_leaves_the_variable()
    {
        var (engine, vars, host) = NewEngine();
        vars.Store.Set("x", "4");

        engine.ProcessInput("#math x power 2");

        Assert.Equal("4", vars.Store.Get("x"));
        Assert.Contains("Invalid #math expression: x power 2", host.Echoed);
    }

    [Fact]
    public void A_missing_operation_reports()
    {
        var (engine, vars, host) = NewEngine();
        engine.ProcessInput("#math x");
        Assert.Null(vars.Store.Get("x"));
        Assert.Contains("Invalid #math expression: x", host.Echoed);
    }

    [Fact]
    public void A_bare_math_shows_usage()
    {
        var (engine, _, host) = NewEngine();
        engine.ProcessInput("#math");
        Assert.Contains(host.Echoed, e => e.StartsWith("Usage: #math", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("divide 0")]
    [InlineData("/ 0")]
    [InlineData("mod 0")]
    [InlineData("divide -3")]
    public void Dividing_by_zero_reports_and_leaves_the_variable(string tail)
    {
        // Genie 4 stored Infinity / NaN here; Genie 5 refuses instead.
        var (engine, vars, host) = NewEngine();
        vars.Store.Set("x", "9");

        engine.ProcessInput($"#math x {tail}");

        Assert.Equal("9", vars.Store.Get("x"));
        Assert.Contains(host.Echoed, e => e.StartsWith("Invalid #math expression: x", StringComparison.Ordinal)
                                          && e.Contains("division by 0", StringComparison.Ordinal));
    }

    // -- Where the value is read from and written to ----------------------------

    [Fact]
    public void A_live_global_is_read_and_written_like_var()
    {
        // $name resolves the live global first, so #math must start from it
        // and write back to it (the #var rule, public #340).
        var (engine, vars, host) = NewEngine();
        host.Globals["kills"] = "3";

        engine.ProcessInput("#math kills add 2");

        Assert.Equal("5", host.Globals["kills"]);
        Assert.Equal("5", vars.Store.Get("kills"));
    }

    [Fact]
    public void A_store_only_variable_does_not_create_a_global()
    {
        var (engine, vars, host) = NewEngine();
        vars.Store.Set("count", "1");
        engine.ProcessInput("#math count add 1");
        Assert.Equal("2", vars.Store.Get("count"));
        Assert.False(host.Globals.ContainsKey("count"));
    }

    // -- End to end: the issue's script -------------------------------------------

    [Fact]
    public async System.Threading.Tasks.Task The_issue_script_echoes_six()
    {
        var dir = Path.Combine(_root, "core");
        Directory.CreateDirectory(dir);
        var core = new GenieCore(dataDirectoryOverride: dir, gameThreadOverride: false);
        try
        {
            Directory.CreateDirectory(core.Config.ScriptDir);
            File.WriteAllText(Path.Combine(core.Config.ScriptDir, "mathtest.cmd"),
                "put #var test.counter 5\n" +
                "put #math test.counter add 1\n" +
                "put #math test.counter multiply $test.counter\n" +
                "put #var result $test.counter\n");
            Assert.True(core.Scripts.TryStart("mathtest", Array.Empty<string>()));

            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline
                   && core.Scripts.RunningScriptNames().Contains("mathtest", StringComparer.OrdinalIgnoreCase))
            {
                core.Scripts.Tick();
                Thread.Sleep(10);
            }

            // 5 + 1 = 6, then 6 * $test.counter (6) = 36: the variable in the
            // number was expanded before #math ran.
            Assert.Equal("36", core.Commands.Variables!.Store.Get("test.counter"));
            Assert.Equal("36", core.Commands.Variables!.Store.Get("result"));
        }
        finally
        {
            await core.DisposeAsync();
        }
    }

    /// <summary>ICommandHost double: records Echo lines and holds the live globals.</summary>
    private sealed class FakeCommandHost : ICommandHost
    {
        public List<string> Echoed { get; } = new();
        public IDictionary<string, string> Globals { get; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyDictionary<string, string> GetGlobalVariables()
            => new Dictionary<string, string>(Globals, StringComparer.OrdinalIgnoreCase);
        public string ExpandVariables(string text) => text;

        public void Echo(string text) => Echoed.Add(text);
        public void EchoTo(string text, string? window, string? color) { }
        public void EchoMain(string text, string? color, bool mono) { }
        public void EchoLink(string text, string command, string? window) { }
        public void EchoClear(string? window) { }
        public void WindowCommand(string sub, string window) { }
        public void SetStatusBar(string text, int index) { }
        public void SendToGame(string text, bool userInput = false, string origin = "", string? echoOverride = null) { }
        public void RunScript(string text) { }
        public void InjectParsedLine(string line) { }
        public void StopScript(string? name) { }
        public void StopAllScripts() { }
        public void PauseAllScripts() { }
        public void ResumeAllScripts() { }
        public void PauseScript(string? name) { }
        public void ResumeScript(string? name) { }
        public void SetTraceLevelAll(int level) { }
        public IReadOnlyList<string> RunningScripts() => Array.Empty<string>();
        public void SetGlobalVariable(string name, string value) => Globals[name] = value;
        public void RemoveGlobalVariable(string name) => Globals.Remove(name);
        public string SetLiveAudit(Genie.Core.Diagnostics.AuditMode mode) => string.Empty;
        public void EditScript(string name) { }
        public void LayoutCommand(string args) { }
        public void PluginCommand(string args) { }
        public void ConfigCommand(string args) { }
        public void MapperGoto(string args) { }
        public void MapperCommand(string args) { }
        public void MapperReset() { }
        public void PlaySound(string soundName) { }
        public void Speak(string text, bool urgent = false) { }
        public void TtsCommand(string args) { }
        public void FlashWindow() { }
        public void Connect(ConnectRequest request) { }
    }
}
