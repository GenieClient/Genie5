using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #553 / #558: two commands that let a script do more on the machine
/// than send game commands. <c>#log &gt;path</c> writes only inside the Logs
/// folder, for every caller; the <c>#plugin</c> forms that add, install, load
/// or switch a plugin are carried out only for a line the player typed.
/// </summary>
public class ScriptSandboxCommandsTests : IAsyncDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gc_sandbox_" + Guid.NewGuid().ToString("N"));
    private readonly GenieCore _core;
    private readonly List<string> _plugin = new();
    private readonly List<string> _echoed = new();

    public ScriptSandboxCommandsTests()
    {
        Directory.CreateDirectory(_dir);
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        _core.PluginCommandRequested += args => { lock (_plugin) _plugin.Add(args); };
        _core.EchoLine += line => { lock (_echoed) _echoed.Add(line); };
    }

    public async ValueTask DisposeAsync()
    {
        await _core.DisposeAsync();
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    private string LogDir => Path.GetFullPath(_core.Config.LogDir);

    private void RunScript(string body)
    {
        Directory.CreateDirectory(_core.Config.ScriptDir);
        File.WriteAllText(Path.Combine(_core.Config.ScriptDir, "sandbox.cmd"), body);
        Assert.True(_core.Scripts.TryStart("sandbox", Array.Empty<string>()));
        for (int i = 0; i < 50; i++) _core.Scripts.Tick();
    }

    private string Echoes => string.Join("\n", _echoed);

    // ── #log ────────────────────────────────────────────────────────────────

    [Fact]
    public void A_plain_name_is_written_in_the_Logs_folder()
    {
        RunScript("put #log >hunt.log killed a rat\n");

        Assert.Equal("killed a rat" + Environment.NewLine, File.ReadAllText(Path.Combine(LogDir, "hunt.log")));
    }

    [Theory]
    [InlineData(@"sub\hunt.log", @"sub\hunt.log")]
    [InlineData("sub/hunt.log", "sub/hunt.log")]
    [InlineData(@"sub\..\hunt.log", "hunt.log")]
    public void A_folder_under_the_Logs_folder_is_fine(string name, string expected)
    {
        // Backslash separates folders only on Windows; elsewhere it is part of
        // the file name, so "..\x" names a file inside the Logs folder.
        if (WindowsOnly(name)) return;
        RunScript($"put #log >{name} a line\n");

        Assert.True(File.Exists(Path.Combine(LogDir, expected)), Echoes);
        Assert.DoesNotContain(_echoed, l => l.Contains("outside the Logs folder"));
    }

    [Fact]
    public void A_full_path_inside_the_Logs_folder_is_fine()
    {
        var path = Path.Combine(LogDir, "full.log");
        RunScript($"put #log >{path} a line\n");

        Assert.True(File.Exists(path), Echoes);
    }

    [Fact]
    public void A_script_cannot_append_to_settings_cfg()
    {
        var settings = Path.Combine(_core.Config.ConfigDir, "settings.cfg");
        Directory.CreateDirectory(_core.Config.ConfigDir);
        File.WriteAllText(settings, "#config {showlinks} {True}" + Environment.NewLine);
        var before = File.ReadAllText(settings);

        RunScript($"put #log >{settings} #config {{lichruby}} {{evil.exe}}\n");

        Assert.Equal(before, File.ReadAllText(settings));
        Assert.Contains(_echoed, l => l.Contains("was not written: it is outside the Logs folder"));
    }

    [Theory]
    [InlineData(@"..\escaped.txt")]
    [InlineData("../escaped.txt")]
    [InlineData(@"sub\..\..\escaped.txt")]
    public void A_name_that_climbs_out_is_refused(string name)
    {
        // Backslash separates folders only on Windows; elsewhere it is part of
        // the file name, so "..\x" names a file inside the Logs folder.
        if (WindowsOnly(name)) return;
        RunScript($"put #log >{name} a line\n");

        Assert.False(File.Exists(Path.GetFullPath(Path.Combine(LogDir, name))));
        Assert.Contains(_echoed, l => l.Contains($"'{name}' was not written: it is outside the Logs folder"));
    }

    [Fact]
    public void A_full_path_elsewhere_is_refused_even_when_typed()
    {
        var elsewhere = Path.Combine(_dir, "elsewhere.txt");
        _core.ProcessInput($"#log >{elsewhere} a line", typed: true);

        Assert.False(File.Exists(elsewhere));
        Assert.Contains(_echoed, l => l.Contains("outside the Logs folder"));
    }

    [Fact]
    public void The_Logs_folder_itself_is_not_a_file_name()
    {
        RunScript($"put #log >{LogDir} a line\n");

        Assert.Contains(_echoed, l => l.Contains("outside the Logs folder"));
    }

    [Fact]
    public void A_script_carries_on_after_a_refused_log()
    {
        RunScript("put #log >..\\x.txt one\nput #log >ok.log two\n");

        Assert.True(File.Exists(Path.Combine(LogDir, "ok.log")), Echoes);
    }

    // ── #plugin ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("add someone/repo")]
    [InlineData("update repo")]
    [InlineData("update")]
    [InlineData("load evil.dll")]
    [InlineData("reload")]
    [InlineData("enable evil")]
    [InlineData("disable spelltimer")]
    [InlineData("unload spelltimer")]
    [InlineData("ADD someone/repo")]
    public void A_script_cannot_change_plugins(string args)
    {
        RunScript($"put #plugin {args}\n");

        Assert.Empty(_plugin);
        var verb = args.Split(' ')[0].ToLowerInvariant();
        Assert.Contains(_echoed, l => l.Contains($"[plugin] #plugin {verb} was not carried out") && l.Contains("This came from a script."));
    }

    [Fact]
    public void The_plural_form_is_held_too()
    {
        RunScript("put #plugins add someone/repo\n");

        Assert.Empty(_plugin);
    }

    [Theory]
    [InlineData("add someone/repo")]
    [InlineData("update repo")]
    [InlineData("load my.dll")]
    public void A_typed_line_goes_through(string args)
    {
        _core.ProcessInput($"#plugin {args}", typed: true);

        Assert.Equal(new[] { args }, _plugin);
    }

    [Fact]
    public void A_link_or_button_is_not_typed()
    {
        _core.ProcessInput("#plugin add someone/repo");   // interactive, not typed

        Assert.Empty(_plugin);
        Assert.Contains(_echoed, l => l.Contains("This came from a command you didn't type."));
    }

    [Theory]
    [InlineData("")]
    [InlineData("list")]
    [InlineData("sources")]
    [InlineData("folder")]
    public void Looking_is_open_to_scripts(string args)
    {
        RunScript($"put #plugin {args}\n".Replace("#plugin \n", "#plugin\n"));

        Assert.Equal(new[] { args }, _plugin);
    }

    /// <summary>A backslash path with <c>..</c> in it: only Windows reads the
    /// backslash as a folder separator.</summary>
    private static bool WindowsOnly(string name) =>
        !OperatingSystem.IsWindows() && name.Contains('\\') && name.Contains("..");
}
