using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.Settings;
using Genie.App.ViewModels;
using Genie.Core;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Script Manager ▸ Rename…, and New script… / <c>#edit</c> with a document
/// extension. From the v5.2 walk: New script… with <c>walk52s.txt</c> made
/// <c>walk52s.txt.cmd</c>, and nothing in Genie could rename it.
/// </summary>
public class ScriptManagerRenameHeadlessTests : IAsyncLifetime
{
    private string    _dir     = "";
    private GenieCore _core    = null!;
    private string    _scripts = "";

    public Task InitializeAsync()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_rename_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        _scripts = _core.Scripts.ScriptsDir;
        Directory.CreateDirectory(_scripts);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _core.Scripts.StopAll();
        await _core.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private string Script(string name, string text = "echo hi\n")
    {
        var p = Path.Combine(_scripts, name);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text);
        return p;
    }

    private ScriptsViewModel Manager()
    {
        var vm = new ScriptsViewModel();
        vm.Attach(_core);
        return vm;
    }

    private static string LastLine(ScriptsViewModel vm) => vm.Output.Last().Text;

    private static void Pump()
    {
        for (var i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs();
    }

    // ── Rename… ──────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void Rename_keeps_the_extension_and_selects_the_renamed_script()
    {
        var old = Script("walk52s.txt.cmd");
        var vm = Manager();

        Assert.True(vm.RenameScript(old, "walk52s"));

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(Path.Combine(_scripts, "walk52s.cmd")));
        Assert.Equal("[scripts] renamed walk52s.txt.cmd to walk52s.cmd", LastLine(vm));
        Assert.Equal("walk52s.cmd", vm.SelectedFile?.Name);
        Assert.Contains(vm.Library, n => n.Name == "walk52s.cmd");
        Assert.DoesNotContain(vm.Library, n => n.Name == "walk52s.txt.cmd");
    }

    [AvaloniaFact]
    public void A_typed_supported_extension_changes_the_type()
    {
        var old = Script("loot.cmd");
        var vm = Manager();

        Assert.True(vm.RenameScript(old, "loot.js"));

        Assert.True(File.Exists(Path.Combine(_scripts, "loot.js")));
        Assert.False(File.Exists(old));
    }

    [AvaloniaFact]
    public void A_typed_txt_is_left_off_and_the_line_says_so()
    {
        var old = Script("a.cmd");
        var vm = Manager();

        Assert.True(vm.RenameScript(old, "b.txt"));

        Assert.True(File.Exists(Path.Combine(_scripts, "b.cmd")));
        Assert.Contains("'.txt' is not a script type", LastLine(vm));
    }

    [AvaloniaFact]
    public void A_name_another_script_has_is_refused()
    {
        var a = Script("a.cmd", "A\n");
        var b = Script("b.cmd", "B\n");
        var vm = Manager();

        Assert.False(vm.RenameScript(a, "b"));

        Assert.Equal("A\n", File.ReadAllText(a));
        Assert.Equal("B\n", File.ReadAllText(b));
        Assert.Equal("[scripts] can't rename a.cmd: 'b.cmd' already exists.", LastLine(vm));
    }

    [AvaloniaTheory]
    [InlineData("../escape")]
    [InlineData("sub/inner")]
    [InlineData("bad:name")]
    [InlineData("bad*name")]
    [InlineData("   ")]
    public void An_invalid_name_is_refused(string typed)
    {
        var a = Script("a.cmd");
        var vm = Manager();

        Assert.False(vm.RenameScript(a, typed));

        Assert.True(File.Exists(a));
        Assert.StartsWith("[scripts] can't rename a.cmd:", LastLine(vm));
    }

    [AvaloniaFact]
    public void The_same_name_is_refused_as_unchanged()
    {
        var a = Script("a.cmd");
        var vm = Manager();

        Assert.False(vm.RenameScript(a, "a"));

        Assert.True(File.Exists(a));
        Assert.Equal("[scripts] can't rename a.cmd: 'a.cmd' is already its name.", LastLine(vm));
    }

    [AvaloniaFact]
    public void A_change_of_letter_case_alone_is_allowed()
    {
        var a = Script("hunt.cmd");
        var vm = Manager();

        Assert.True(vm.RenameScript(a, "Hunt"));

        Assert.Contains("Hunt.cmd", Directory.GetFiles(_scripts).Select(Path.GetFileName));
    }

    [AvaloniaFact]
    public void A_running_script_is_refused()
    {
        var path = Script("busy.cmd", "loop:\npause 5\ngoto loop\n");
        Assert.True(_core.Scripts.TryStartFile(path));
        var vm = Manager();

        Assert.False(vm.RenameScript(path, "idle"));

        Assert.True(File.Exists(path));
        Assert.False(File.Exists(Path.Combine(_scripts, "idle.cmd")));
        Assert.Contains("while it is running", LastLine(vm));
    }

    [AvaloniaFact]
    public void A_subfolder_script_stays_in_its_folder()
    {
        var old = Script(Path.Combine("hunting", "old.cmd"));
        var vm = Manager();

        Assert.True(vm.RenameScript(old, "new"));

        Assert.True(File.Exists(Path.Combine(_scripts, "hunting", "new.cmd")));
    }

    [AvaloniaFact]
    public void A_file_outside_the_scripts_folders_is_refused()
    {
        var outside = Path.Combine(_dir, "outside.cmd");
        File.WriteAllText(outside, "echo\n");
        var vm = Manager();

        Assert.False(vm.RenameScript(outside, "moved"));

        Assert.True(File.Exists(outside));
        Assert.Contains("outside the scripts folders", LastLine(vm));
    }

    [AvaloniaFact]
    public void The_menu_flow_fills_in_the_name_and_enter_renames()
    {
        Script("first.cmd");
        var vm = Manager();
        vm.SelectedFile = vm.Library.Single(n => n.Name == "first.cmd");

        vm.RenameCommand.Execute().Subscribe();
        Assert.True(vm.IsRenaming);
        Assert.Equal("first.cmd", vm.RenameText);

        vm.RenameText = "second";
        vm.CommitRenameCommand.Execute().Subscribe();

        Assert.False(vm.IsRenaming);
        Assert.True(File.Exists(Path.Combine(_scripts, "second.cmd")));
        Assert.Equal("second.cmd", vm.SelectedFile?.Name);
    }

    [AvaloniaFact]
    public void Escape_cancels_without_renaming()
    {
        var a = Script("keep.cmd");
        var vm = Manager();
        vm.SelectedFile = vm.Library.Single(n => n.Name == "keep.cmd");

        vm.RenameCommand.Execute().Subscribe();
        vm.RenameText = "gone";
        vm.CancelRenameCommand.Execute().Subscribe();

        Assert.False(vm.IsRenaming);
        Assert.True(File.Exists(a));
    }

    // ── New script… / #edit with a document extension ────────────────────────

    private ScriptingViewModel Scripting(List<string> lines)
    {
        var vm = new ScriptingViewModel(
            core:        () => _core,
            scriptBar:   new ScriptBarViewModel(),
            scripts:     new ScriptsViewModel(),
            display:     () => new DisplaySettings(),
            displayPath: Path.Combine(_dir, "display.json"),
            configDir:   Path.Combine(_dir, "Config"),
            systemLine:  lines.Add,
            openFolder:  (_, _) => { });
        return vm;
    }

    [AvaloniaFact]
    public void New_script_named_walk_txt_creates_walk_cmd_and_says_why()
    {
        var lines = new List<string>();
        var vm = Scripting(lines);

        vm.OpenScriptInEditor("walk52s.txt");
        Pump();

        Assert.True(File.Exists(Path.Combine(_scripts, "walk52s.cmd")));
        Assert.False(File.Exists(Path.Combine(_scripts, "walk52s.txt.cmd")));
        Assert.Contains("[editor] '.txt' is not a script type — using 'walk52s'", lines);
        Assert.Contains("[editor] created 'walk52s.cmd'", lines);
        vm.ScriptEditors.CloseAll();
    }

    [AvaloniaFact]
    public void Walk_txt_opens_an_existing_walk_cmd_instead_of_creating_over_it()
    {
        var existing = Script("walk.cmd", "echo keep me\n");
        var lines = new List<string>();
        var vm = Scripting(lines);

        vm.OpenScriptInEditor("walk.txt");
        Pump();

        Assert.Equal("echo keep me\n", File.ReadAllText(existing));
        Assert.DoesNotContain(lines, l => l.StartsWith("[editor] created"));
        Assert.Contains("[editor] opened 'walk.cmd'", lines);
        vm.ScriptEditors.CloseAll();
    }

    [AvaloniaFact]
    public void Other_dotted_names_are_still_kept_whole()
    {
        var lines = new List<string>();
        var vm = Scripting(lines);

        vm.OpenScriptInEditor("hunt.v2");
        Pump();

        Assert.True(File.Exists(Path.Combine(_scripts, "hunt.v2.cmd")));
        Assert.DoesNotContain(lines, l => l.Contains("is not a script type"));
        vm.ScriptEditors.CloseAll();
    }
}
