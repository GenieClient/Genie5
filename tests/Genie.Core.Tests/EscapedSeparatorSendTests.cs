using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Genie.Core;
using Genie.Core.Commanding;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #648: in Genie 4 a <c>\;</c> is an escaped, literal semicolon — the
/// separator split skips it (<c>Utility.SafeSplit</c>) and the send sink drops
/// the backslash (<c>Command.SendTextToGame</c>). The cleric RECITE block
/// depends on both:
/// <c>put recite Phelim, give me strength…\;Chadatru, guide my sword…</c>
/// must reach DragonRealms as ONE line with plain semicolons. Genie 5's script
/// <c>put</c> split on every <c>;</c>, so it sent <c>recite Phelim…\</c> and
/// then each clause as its own command ("Please rephrase that command."); typed
/// at the command line it stayed one line but kept the backslashes.
/// </summary>
public class EscapedSeparatorSendTests
{
    // ── Script engine: the put splitter ─────────────────────────────────────

    private static List<string> ScriptSends(string body)
    {
        var sent = new List<string>();
        var dir = Path.Combine(Path.GetTempPath(), "gc_escsep_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "t.cmd"), body);
            var engine = new ScriptEngine(dir, new TypeAheadSession(),
                                          sendCommand: sent.Add, echo: _ => { });
            Assert.True(engine.TryStart("t", new List<string>()));
            for (int i = 0; i < 40 && engine.RunningScriptNames().Any(); i++)
            {
                engine.Tick();
                engine.OnPrompt();
            }
            return sent;
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }

    [Fact]
    public void A_put_does_not_split_on_an_escaped_semicolon()
    {
        var sent = ScriptSends("put recite One\\;Two\\;Three\n");
        Assert.Equal(new[] { "recite One\\;Two\\;Three" }, sent);
    }

    [Fact]
    public void A_put_still_splits_on_a_bare_semicolon()
    {
        var sent = ScriptSends("put recite One\\;Two;look\n");
        Assert.Equal(new[] { "recite One\\;Two", "look" }, sent);
    }

    [Fact]
    public void A_double_backslash_does_not_escape_the_separator()
    {
        var sent = ScriptSends("put say a\\\\;look\n");
        Assert.Equal(new[] { "say a\\\\", "look" }, sent);
    }

    // ── Send sink: the backslash is dropped ─────────────────────────────────

    [Theory]
    [InlineData("recite One\\;Two", "recite One;Two")]
    [InlineData("say a\\\\;b", "say a\\\\;b")]       // \\ is a literal backslash, not an escape
    [InlineData("look \\@home", "look @home")]        // the existing #348 escape still works
    [InlineData("say C:\\path", "say C:\\path")]      // other backslashes are left alone
    public void Unescape_resolves_escaped_separators(string input, string expected) =>
        Assert.Equal(expected, CommandBarDirective.Unescape(input, ';'));

    // ── End to end through GenieCore ────────────────────────────────────────

    public sealed class ThroughCore : IAsyncLifetime
    {
        private string    _dir  = "";
        private GenieCore _core = null!;

        public Task InitializeAsync()
        {
            _dir = Path.Combine(Path.GetTempPath(), "genie_escsep_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
            return Task.CompletedTask;
        }

        public async Task DisposeAsync()
        {
            await _core.DisposeAsync();
            try { Directory.Delete(_dir, recursive: true); } catch { }
        }

        private string? LastCommand =>
            _core.Scripts.Globals.TryGetValue("lastcommand", out var v) ? v : null;

        private void RunToEnd(string name, string body)
        {
            Directory.CreateDirectory(_core.Config.ScriptDir);
            File.WriteAllText(Path.Combine(_core.Config.ScriptDir, name + ".cmd"), body);
            Assert.True(_core.Scripts.TryStart(name, Array.Empty<string>()));
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline &&
                   _core.Scripts.RunningScriptNames().Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                _core.Scripts.Tick();
                Thread.Sleep(10);
            }
        }

        [Fact]
        public void A_script_recite_reaches_the_game_as_one_line_with_plain_semicolons()
        {
            RunToEnd("recite",
                "put recite Phelim, give me strength for my righteous vengeance\\;" +
                "Chadatru, guide my sword to swing in justice\\;" +
                "May the Tamsine's realms never know their evil ways again\n");

            Assert.Equal(
                "recite Phelim, give me strength for my righteous vengeance;" +
                "Chadatru, guide my sword to swing in justice;" +
                "May the Tamsine's realms never know their evil ways again",
                LastCommand);
        }

        [Fact]
        public void A_typed_recite_drops_the_backslashes()
        {
            _core.Commands.ProcessInput("recite One\\;Two\\;Three", typed: true);
            Assert.Equal("recite One;Two;Three", LastCommand);
        }
    }
}
