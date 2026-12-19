using System;
using System.Collections.Generic;
using System.IO;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #579 — every way Genie 4 scripts write an else, and an else-if chain.
///
/// <para>Genie 4 splits these apart when it loads a script (Script.cs,
/// <c>AddLine</c>): a line that starts with <c>}</c> becomes <c>}</c> plus the
/// rest, and <c>else &lt;stmt&gt;</c> becomes <c>else</c> plus the statement.
/// At run time an <c>else</c> skips the next statement or block when the if was
/// true. So <c>} else {</c> is a close, an else and an open, and
/// <c>else if …</c> is an else whose body is the whole if that follows — an
/// else-if chain.</para>
///
/// <para>Genie 5 only knew <c>}</c> alone on a line: <c>} else {</c> was sent to
/// the game and its braces were miscounted. A bare <c>else</c> covered only the
/// lines indented further than it, so an <c>if</c> on the next line at the same
/// indent was not part of it and the final <c>else</c> of a chain ran after an
/// earlier branch had already matched.</para>
/// </summary>
public class ScriptElseLayoutTests
{
    private sealed record Run(List<string> Echoed, List<string> Sent);

    private static Run RunFixture(string body, params string[] args)
    {
        var echoed = new List<string>();
        var sent   = new List<string>();
        var dir = Path.Combine(Path.GetTempPath(), "gc_else_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "t.cmd"), body);
            var engine = new ScriptEngine(dir, new TypeAheadSession(),
                                          sendCommand: sent.Add, echo: l => echoed.Add(l));
            engine.TryStart("t", new List<string>(args));
            for (int i = 0; i < 200; i++) engine.Tick();
            return new Run(echoed.FindAll(l => l.StartsWith("T:")), sent);
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }

    // ── The issue's first example: `} else {` ────────────────────────────

    private const string BraceElseBrace =
        "if (\"%1\" = \"TEST\") then {\n" +
        "    echo T:ok\n" +
        "} else {\n" +
        "    echo T:fail\n" +
        "}\n" +
        "echo T:done\n";

    [Fact]
    public void Brace_else_brace_runs_the_true_branch_only()
    {
        var r = RunFixture(BraceElseBrace, "TEST");

        Assert.Equal(new[] { "T:ok", "T:done" }, r.Echoed);
        Assert.Empty(r.Sent);
    }

    [Fact]
    public void Brace_else_brace_runs_the_else_branch_only()
    {
        var r = RunFixture(BraceElseBrace, "OTHER");

        Assert.Equal(new[] { "T:fail", "T:done" }, r.Echoed);
        Assert.Empty(r.Sent);
    }

    // ── Three-way chains, one per layout (the issue's table) ──────────────

    public static IEnumerable<object[]> Chains => new[]
    {
        // `} else if X then {` and `} else {` on the closing line.
        new object[] { "same line",
            "if contains(\"%1\", \"aug\") then {\n" +
            "    echo T:aug\n" +
            "} else if contains(\"%1\", \"sor\") then {\n" +
            "    echo T:sor\n" +
            "} else {\n" +
            "    echo T:else\n" +
            "}\n" +
            "echo T:done\n" },

        // `}` then `else if X then {` on the next line.
        new object[] { "else if on its own line",
            "if contains(\"%1\", \"aug\") then {\n" +
            "    echo T:aug\n" +
            "}\n" +
            "else if contains(\"%1\", \"sor\") then {\n" +
            "    echo T:sor\n" +
            "}\n" +
            "else {\n" +
            "    echo T:else\n" +
            "}\n" +
            "echo T:done\n" },

        // `}`, `else`, then `if X then {` — the if is the else's statement.
        new object[] { "else and if on separate lines",
            "if contains(\"%1\", \"aug\") then {\n" +
            "    echo T:aug\n" +
            "}\n" +
            "else\n" +
            "if contains(\"%1\", \"sor\") then {\n" +
            "    echo T:sor\n" +
            "}\n" +
            "else\n" +
            "{\n" +
            "    echo T:else\n" +
            "}\n" +
            "echo T:done\n" },

        // `elseif` — already worked; kept so it stays working.
        new object[] { "elseif",
            "if contains(\"%1\", \"aug\") then {\n" +
            "    echo T:aug\n" +
            "}\n" +
            "elseif contains(\"%1\", \"sor\") then {\n" +
            "    echo T:sor\n" +
            "}\n" +
            "else {\n" +
            "    echo T:else\n" +
            "}\n" +
            "echo T:done\n" },

        // Nothing indented: the bodies sit at the same indent as the braces.
        new object[] { "same line, no indent",
            "if contains(\"%1\", \"aug\") then {\n" +
            "echo T:aug\n" +
            "} else if contains(\"%1\", \"sor\") then {\n" +
            "echo T:sor\n" +
            "} else {\n" +
            "echo T:else\n" +
            "}\n" +
            "echo T:done\n" },

        // Genie 5's indent blocks, with `else if`.
        new object[] { "indent blocks",
            "if contains(\"%1\", \"aug\") then\n" +
            "    echo T:aug\n" +
            "else if contains(\"%1\", \"sor\") then\n" +
            "    echo T:sor\n" +
            "else\n" +
            "    echo T:else\n" +
            "echo T:done\n" },

        // `elseif` with indent blocks: a true branch falls onto the elseif
        // line, which used to test its own condition (and could run the else).
        new object[] { "elseif with indent blocks",
            "if contains(\"%1\", \"aug\") then\n" +
            "    echo T:aug\n" +
            "elseif contains(\"%1\", \"sor\") then\n" +
            "    echo T:sor\n" +
            "else\n" +
            "    echo T:else\n" +
            "echo T:done\n" },

        // One-line bodies.
        new object[] { "inline bodies",
            "if contains(\"%1\", \"aug\") then echo T:aug\n" +
            "else if contains(\"%1\", \"sor\") then echo T:sor\n" +
            "else echo T:else\n" +
            "echo T:done\n" },
    };

    [Theory]
    [MemberData(nameof(Chains))]
    public void The_first_branch_runs_alone(string layout, string script)
    {
        var r = RunFixture(script, "augmentation");

        Assert.True(new[] { "T:aug", "T:done" }.AsSpan().SequenceEqual(r.Echoed.ToArray()),
            $"{layout}: {string.Join(", ", r.Echoed)}");
        Assert.Empty(r.Sent);
    }

    [Theory]
    [MemberData(nameof(Chains))]
    public void The_middle_branch_runs_alone(string layout, string script)
    {
        var r = RunFixture(script, "sorcery");

        Assert.True(new[] { "T:sor", "T:done" }.AsSpan().SequenceEqual(r.Echoed.ToArray()),
            $"{layout}: {string.Join(", ", r.Echoed)}");
        Assert.Empty(r.Sent);
    }

    [Theory]
    [MemberData(nameof(Chains))]
    public void The_final_else_runs_when_nothing_matched(string layout, string script)
    {
        var r = RunFixture(script, "utility");

        Assert.True(new[] { "T:else", "T:done" }.AsSpan().SequenceEqual(r.Echoed.ToArray()),
            $"{layout}: {string.Join(", ", r.Echoed)}");
        Assert.Empty(r.Sent);
    }

    // ── A bare else's statement on the next line ─────────────────────────

    [Theory]
    [InlineData("yes", new[] { "T:then", "T:after" })]
    [InlineData("no",  new[] { "T:else", "T:after" })]
    public void A_bare_else_runs_the_statement_on_the_next_line(string arg, string[] expected)
    {
        // Genie 4: the statement after a bare `else` is its body, whatever its
        // indent. Genie 5 gave it an empty body and ran the line every time.
        var r = RunFixture(
            "if (\"%1\" = \"yes\") then echo T:then\n" +
            "else\n" +
            "echo T:else\n" +
            "echo T:after\n", arg);

        Assert.Equal(expected, r.Echoed);
    }

    [Theory]
    [InlineData("yes", new[] { "T:then", "T:more", "T:after" })]
    [InlineData("no",  new[] { "T:else", "T:after" })]
    public void An_indented_else_body_still_covers_all_its_lines(string arg, string[] expected)
    {
        // Genie 5's indent blocks are kept: lines indented under a bare else
        // are all its body.
        var r = RunFixture(
            "if (\"%1\" = \"yes\") then\n" +
            "    echo T:then\n" +
            "    echo T:more\n" +
            "else\n" +
            "    echo T:else\n" +
            "echo T:after\n", arg);

        Assert.Equal(expected, r.Echoed);
    }

    // ── Nesting ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("1", "1", new[] { "T:11", "T:done" })]
    [InlineData("1", "2", new[] { "T:1x", "T:done" })]
    [InlineData("2", "1", new[] { "T:2", "T:done" })]
    public void A_brace_else_brace_inside_another_block_pairs_its_braces(string a, string b, string[] expected)
    {
        var r = RunFixture(
            "if (%1 = 1) then {\n" +
            "    if (%2 = 1) then {\n" +
            "        echo T:11\n" +
            "    } else {\n" +
            "        echo T:1x\n" +
            "    }\n" +
            "} else {\n" +
            "    echo T:2\n" +
            "}\n" +
            "echo T:done\n", a, b);

        Assert.Equal(expected, r.Echoed);
        Assert.Empty(r.Sent);
    }

    [Fact]
    public void A_close_brace_before_another_statement_is_split_too()
    {
        // Genie 4 splits any `} <text>`, not only `} else`.
        var r = RunFixture(
            "if (1 = 1) then {\n" +
            "    echo T:in\n" +
            "} echo T:after\n" +
            "echo T:done\n");

        Assert.Equal(new[] { "T:in", "T:after", "T:done" }, r.Echoed);
        Assert.Empty(r.Sent);
    }

    [Theory]
    [InlineData("yes", new[] { "T:then", "T:after" })]
    [InlineData("no",  new[] { "T:else", "T:after" })]
    public void An_if_then_runs_the_statement_on_the_next_line(string arg, string[] expected)
    {
        // Same rule for a `then` with nothing after it: in Genie 4 the next
        // statement is the body. mm_train, NewClimb and swimhaven use this
        // with a goto or return, which used to run every time.
        var r = RunFixture(
            "if (\"%1\" = \"yes\") then\n" +
            "echo T:then\n" +
            "else\n" +
            "echo T:else\n" +
            "echo T:after\n", arg);

        Assert.Equal(expected, r.Echoed);
    }
}
