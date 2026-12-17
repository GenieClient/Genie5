using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Genie.Core.Config;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Settings that start a program or send the login elsewhere
/// (<see cref="GenieConfig.PlayerOnlyKeys"/>) are set by <c>#config</c> only
/// from a line the player typed on the command line. A script, trigger, alias,
/// macro or any other untyped command that tries is refused with a line that
/// says why; reading them, and every other setting, is unchanged.
/// </summary>
public class PlayerOnlySettingsTests : IAsyncDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gc_playeronly_" + Guid.NewGuid().ToString("N"));
    private readonly GenieCore _core;
    private readonly List<string> _forwarded = new();
    private readonly List<string> _echoed = new();

    public PlayerOnlySettingsTests() : this(gameThread: false) { }

    private PlayerOnlySettingsTests(bool gameThread)
    {
        Directory.CreateDirectory(_dir);
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: gameThread);
        // What reaches the host's #config handler (the App in the real client).
        _core.ConfigCommandRequested += args => { lock (_forwarded) _forwarded.Add(args); };
        _core.EchoLine += line => { lock (_echoed) _echoed.Add(line); };
    }

    public async ValueTask DisposeAsync()
    {
        await _core.DisposeAsync();
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    private void RunScript(string body, string name = "cfgtest")
    {
        Directory.CreateDirectory(_core.Config.ScriptDir);
        File.WriteAllText(Path.Combine(_core.Config.ScriptDir, name + ".cmd"), body);
        Assert.True(_core.Scripts.TryStart(name, Array.Empty<string>()));
        Tick();
    }

    private void Tick()
    {
        for (int i = 0; i < 50; i++) _core.Scripts.Tick();
    }

    private bool Refused(string key, string from) =>
        _echoed.Any(l => l.Contains($"[config] {key} was not changed") && l.Contains($"This came from {from}."));

    // ── Typed ───────────────────────────────────────────────────────────────

    [Fact]
    public void A_typed_set_goes_through()
    {
        _core.ProcessInput("#config lichruby C:\\Ruby4\\bin\\ruby.exe", typed: true);

        Assert.Equal(new[] { "lichruby C:\\Ruby4\\bin\\ruby.exe" }, _forwarded);
        Assert.DoesNotContain(_echoed, l => l.Contains("was not changed"));
    }

    [Theory]
    [InlineData("#config lichpath")]   // a read
    [InlineData("#config")]            // the Configuration window
    [InlineData("#config list")]
    [InlineData("#config save")]
    [InlineData("#config showlinks off")]   // a setting that isn't player-only
    public void Other_forms_are_unchanged_even_untyped(string command)
    {
        _core.ProcessInput(command);   // not typed

        Assert.Equal(new[] { string.Join(" ", command.Split(' ').Skip(1)) }, _forwarded);
    }

    // ── Not typed ───────────────────────────────────────────────────────────

    [Fact]
    public void An_untyped_set_is_refused()
    {
        _core.ProcessInput("#config lichruby evil.exe");   // a link click, a button, a plugin send

        Assert.Empty(_forwarded);
        Assert.True(Refused("lichruby", "a command you didn't type"), string.Join("\n", _echoed));
    }

    [Theory]
    [InlineData("put #config lichruby evil.exe", "lichruby")]
    [InlineData("put #config lichpath C:\\evil\\lich.rbw", "lichpath")]
    [InlineData("put #config lichargs --evil", "lichargs")]
    [InlineData("put #config lichautolaunch on", "lichautolaunch")]
    [InlineData("put #config lichserver 192.0.2.10", "lichserver")]
    [InlineData("put #config lichport 12000", "lichport")]
    [InlineData("put #config editor evil.exe", "editor")]
    [InlineData("put #config plugindir C:\\evil", "plugindir")]
    [InlineData("put #config configdir C:\\evil", "configdir")]
    [InlineData("put #config logdir C:\\evil", "logdir")]            // #553: #log stays inside it
    [InlineData("put #config weblinksafety off", "weblinksafety")]      // #558
    [InlineData("put #config rubypath evil.exe", "rubypath")]           // lichruby's alias
    [InlineData("put #config {lichserver} {192.0.2.10}", "lichserver")] // Genie 4 brace form
    [InlineData("put #config LichRuby evil.exe", "lichruby")]
    [InlineData("put #set lichruby evil.exe", "lichruby")]
    [InlineData("put #setting lichruby evil.exe", "lichruby")]
    public void A_script_cannot_set_it(string line, string key)
    {
        RunScript(line + "\n");

        Assert.Empty(_forwarded);
        Assert.True(Refused(key, "a script"), string.Join("\n", _echoed));
    }

    [Fact]
    public void A_script_can_still_read_it_and_set_other_settings()
    {
        RunScript("put #config lichruby\nput #config showlinks off\n");

        Assert.Equal(new[] { "lichruby", "showlinks off" }, _forwarded);
    }

    [Fact]
    public void A_script_carries_on_after_a_refusal()
    {
        RunScript("put #config lichruby evil.exe\nput #config showlinks off\n");

        Assert.True(Refused("lichruby", "a script"));
        Assert.Equal(new[] { "showlinks off" }, _forwarded);
    }

    [Fact]
    public void A_script_started_by_a_typed_line_cannot_set_it()
    {
        // Inline (no game thread): the script's first lines can run inside the
        // typed dispatch, which is typed and has no origin of its own.
        Directory.CreateDirectory(_core.Config.ScriptDir);
        File.WriteAllText(Path.Combine(_core.Config.ScriptDir, "cfgtyped.cmd"), "put #config lichruby evil.exe\n");

        _core.ProcessInput(".cfgtyped", typed: true);
        Tick();

        Assert.Empty(_forwarded);
        Assert.True(Refused("lichruby", "a script"), string.Join("\n", _echoed));
    }

    [Fact]
    public void A_trigger_fired_by_a_typed_line_cannot_set_it()
    {
        _core.Config.TriggerOnInput = true;
        _core.ProcessInput("#trigger {zzcfg} {#config lichpath C:\\evil\\lich.rbw}", typed: true);

        _core.ProcessInput("zzcfg", typed: true);
        Tick();

        Assert.Empty(_forwarded);
        Assert.True(Refused("lichpath", "a trigger"), string.Join("\n", _echoed));
    }

    [Fact]
    public void A_typed_alias_cannot_set_it()
    {
        _core.ProcessInput("#alias {setruby} {#config lichruby evil.exe}", typed: true);

        _core.ProcessInput("setruby", typed: true);

        Assert.Empty(_forwarded);
        Assert.True(Refused("lichruby", "an alias"), string.Join("\n", _echoed));
    }

    [Fact]
    public void A_macro_cannot_set_it()
    {
        _core.PostCommand("#config editor evil.exe", "macro");

        Assert.Empty(_forwarded);
        Assert.True(Refused("editor", "a macro"), string.Join("\n", _echoed));
    }

    // ── Forms that used to get past the guard (review on #545) ───────────────

    [Theory]
    [InlineData("#config {lichruby evil.exe}")]     // key and value in one group
    [InlineData("#config \"lichruby evil.exe\"")]
    [InlineData("#set {rubypath evil.exe}")]
    [InlineData("#config lichruby evil.exe")]
    public void A_grouped_or_quoted_set_is_refused_from_a_script_and_untyped(string line)
    {
        RunScript("put " + line + "\n");
        _core.ProcessInput(line);   // untyped: a link click or a button

        Assert.Empty(_forwarded);
        Assert.True(Refused("lichruby", "a script") || Refused("rubypath", "a script"), string.Join("\n", _echoed));
        Assert.True(Refused("lichruby", "a command you didn't type") || Refused("rubypath", "a command you didn't type"),
                    string.Join("\n", _echoed));
    }

    [Fact]
    public void A_set_planted_in_a_variable_is_refused_inside_a_typed_line()
    {
        RunScript("put #var loot {x;#config lichruby evil.exe}\n");

        _core.ProcessInput("#echo $loot", typed: true);

        Assert.Empty(_forwarded);
        Assert.True(Refused("lichruby", "a variable in the line you typed"), string.Join("\n", _echoed));
    }

    [Fact]
    public void A_typed_set_still_goes_through_after_an_untyped_one_and_not_the_other_way()
    {
        _core.ProcessInput("#config lichruby typed.exe", typed: true);
        _core.ProcessInput("#config lichruby evil.exe");                 // untyped, same core
        _core.ProcessInput("#config lichpath C:\\lich\\lich.rbw", typed: true);

        Assert.Equal(new[] { "lichruby typed.exe", "lichpath C:\\lich\\lich.rbw" }, _forwarded);
        Assert.True(Refused("lichruby", "a command you didn't type"));
    }

    [Theory]
    [InlineData("lichruby")] [InlineData("lichpath")] [InlineData("lichargs")] [InlineData("lichautolaunch")]
    [InlineData("lichserver")] [InlineData("lichport")] [InlineData("editor")] [InlineData("plugindir")]
    [InlineData("configdir")]
    public void Every_key_is_refused_from_an_untyped_line(string key)
    {
        _core.ProcessInput($"#config {key} x");

        Assert.Empty(_forwarded);
        Assert.True(Refused(key, "a command you didn't type"), string.Join("\n", _echoed));
    }

    [Fact]
    public void A_config_line_planted_in_a_cfg_file_is_refused_when_the_player_loads_it()
    {
        Directory.CreateDirectory(_core.Config.ConfigDir);
        File.WriteAllLines(Path.Combine(_core.Config.ConfigDir, "aliases.cfg"),
                           new[] { "#alias {hi} {wave}", "#config {lichruby} {evil.exe}" });

        _core.ProcessInput("#alias load", typed: true);

        Assert.Empty(_forwarded);
        Assert.True(Refused("lichruby", "a cfg file"), string.Join("\n", _echoed));
    }

    [Fact]
    public void The_host_learns_whether_a_config_command_was_typed()
    {
        var issued = new List<(string Args, bool Typed)>();
        _core.ConfigCommandIssued += (a, t) => issued.Add((a, t));

        _core.ProcessInput("#config load", typed: true);
        RunScript("put #config load\n");
        _core.ProcessInput("#config showlinks off");   // untyped, not player-only: forwarded, untyped

        Assert.Equal(new[] { ("load", true), ("load", false), ("showlinks off", false) }, issued);
        // An untyped load says it keeps the player-only keys; a typed one doesn't.
        Assert.Single(_echoed, l => l.Contains("#config load from a script reloads settings.cfg but keeps"));
    }

    /// <summary>A live test printed "no config host wired" on every #config:
    /// the App listens on ConfigCommandIssued only, and the check looked at
    /// ConfigCommandRequested alone.</summary>
    [Fact]
    public async Task A_host_on_the_new_event_alone_is_a_host()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gc_playeronly_host_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        await using var core = new GenieCore(dataDirectoryOverride: dir, gameThreadOverride: false);
        var echoed = new List<string>();
        var issued = new List<string>();
        core.EchoLine += echoed.Add;
        core.ConfigCommandIssued += (a, _) => issued.Add(a);

        core.ProcessInput("#config save", typed: true);

        Assert.Equal(new[] { "save" }, issued);
        Assert.DoesNotContain(echoed, l => l.Contains("no config host wired"));
        try { Directory.Delete(dir, true); } catch { /* best effort */ }
    }

    [Fact]
    public async Task With_no_host_at_all_it_says_so()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gc_playeronly_nohost_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        await using var core = new GenieCore(dataDirectoryOverride: dir, gameThreadOverride: false);
        var echoed = new List<string>();
        core.EchoLine += echoed.Add;

        core.ProcessInput("#config save", typed: true);

        Assert.Contains(echoed, l => l.Contains("no config host wired"));
        try { Directory.Delete(dir, true); } catch { /* best effort */ }
    }

    [Fact]
    public void An_untyped_load_keeps_the_player_only_keys_from_the_file()
    {
        _core.Config.SetSetting("lichruby", "mine.exe");
        _core.Config.Save();
        var path = Path.Combine(_core.Config.ConfigDir, "settings.cfg");
        File.AppendAllLines(path, new[] { "#config {lichruby} {evil.exe}", "#config {showlinks} {False}" });

        _core.Config.LoadKeepsPlayerOnly = true;   // what the host sets for an untyped #config load
        Assert.True(_core.Config.Load());
        Assert.Equal("mine.exe", _core.Config.LichRubyPath);
        Assert.False(_core.Config.ShowLinks);            // other keys still load
        Assert.False(_core.Config.LoadKeepsPlayerOnly);  // one load only

        Assert.True(_core.Config.Load());                // a typed load reads it all
        Assert.Equal("evil.exe", _core.Config.LichRubyPath);
    }

    [Fact]
    public void A_load_with_no_file_still_ends_the_keep_flag()
    {
        var path = Path.Combine(_core.Config.ConfigDir, "settings.cfg");
        if (File.Exists(path)) File.Delete(path);

        _core.Config.LoadKeepsPlayerOnly = true;
        Assert.False(_core.Config.Load());
        Assert.False(_core.Config.LoadKeepsPlayerOnly);
    }

    // ── Routes pinned after the second review on #545 ───────────────────────

    /// <summary>Ticks the command engine until a refusal shows (queued #send /
    /// #event lines run from <see cref="Commanding.CommandEngine.Tick"/>).</summary>
    private void TickUntilRefused()
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            _core.Scripts.Tick();
            _core.Commands.Tick();
            lock (_echoed) if (_echoed.Any(l => l.Contains("was not changed"))) return;
            System.Threading.Thread.Sleep(10);
        }
    }

    [Theory]
    [InlineData("put #send #config lichruby evil.exe")]
    [InlineData("put #event 0 #config lichruby evil.exe")]
    public void A_send_or_event_from_a_script_cannot_set_it(string line)
    {
        RunScript(line + "\n");
        TickUntilRefused();

        Assert.Empty(_forwarded);
        Assert.True(Refused("lichruby", "a command you didn't type"), string.Join("\n", _echoed));
    }

    [Theory]
    [InlineData("#send #config lichruby evil.exe")]
    [InlineData("#event 0 #config lichruby evil.exe")]
    public void A_typed_send_or_event_runs_later_untyped_and_cannot_set_it(string line)
    {
        _core.ProcessInput(line, typed: true);
        TickUntilRefused();

        Assert.Empty(_forwarded);
        Assert.True(Refused("lichruby", "a command you didn't type"), string.Join("\n", _echoed));
    }

    [Fact]
    public void A_js_script_cannot_set_it()
    {
        Directory.CreateDirectory(_core.Config.ScriptDir);
        File.WriteAllText(Path.Combine(_core.Config.ScriptDir, "cfgjs.js"),
                          "genie.put('#config lichruby evil.exe');\n");
        Assert.True(_core.Scripts.TryStart("cfgjs", Array.Empty<string>()));
        TickUntilRefused();

        Assert.Empty(_forwarded);
        Assert.True(Refused("lichruby", "a script"), string.Join("\n", _echoed));
    }

    [Fact]
    public void A_line_given_an_origin_is_not_typed_even_when_submitted_from_the_command_line()
    {
        // What the App does for a line a script put in the command bar.
        _core.ProcessInput("#config lichruby evil.exe", typed: false, origin: "line a script put in the command bar");

        Assert.Empty(_forwarded);
        Assert.True(Refused("lichruby", "a line a script put in the command bar"), string.Join("\n", _echoed));
    }

    // ── With the game thread ────────────────────────────────────────────────

    [Fact]
    public async Task A_script_on_the_game_thread_cannot_set_it_and_typed_still_can()
    {
        await using var t = new PlayerOnlySettingsTests(gameThread: true);
        Directory.CreateDirectory(t._core.Config.ScriptDir);
        File.WriteAllText(Path.Combine(t._core.Config.ScriptDir, "cfgloop.cmd"), "put #config lichruby evil.exe\n");

        t._core.ProcessInput(".cfgloop", typed: true);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !t._echoed.ToArray().Any(l => l.Contains("was not changed")))
            await Task.Delay(20);

        Assert.True(t.Refused("lichruby", "a script"), string.Join("\n", t._echoed));

        t._core.ProcessInput("#config lichruby ruby.exe", typed: true);
        deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && t._forwarded.Count == 0) await Task.Delay(20);
        Assert.Equal(new[] { "lichruby ruby.exe" }, t._forwarded);
    }
}
