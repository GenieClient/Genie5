using System;
using System.IO;
using System.Linq;
using Genie.App.ViewModels;
using Genie.Core;
using Genie.Core.Persistence;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// public #651: removing every macro must stick across a restart. A saved
/// macro file with nothing in it is a user who deleted them all (often so the
/// number pad stays a number pad), not a first run, so neither the movement
/// pad nor the numpad operator hotkeys are seeded again.
/// </summary>
public sealed class MacroSeedEmptyFileTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), "g5_macroseed_" + Guid.NewGuid().ToString("N"));

    public MacroSeedEmptyFileTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    private GenieCore NewCore() => new(dataDirectoryOverride: _dir, gameThreadOverride: false);

    [Fact]
    public async System.Threading.Tasks.Task An_empty_saved_macro_file_seeds_nothing()
    {
        File.WriteAllText(Path.Combine(_dir, "macros.json"), "[]");
        await using var core = NewCore();
        core.Macros.Clear();

        MainWindowViewModel.SeedMacroDefaults(core, new PersistenceService(), _dir, _dir,
            single: true, hadAnyMacros: false,
            macroFileExists: MainWindowViewModel.MacroFileExists(_dir));

        Assert.Empty(core.Macros.Rules);
        Assert.Equal("[]", File.ReadAllText(Path.Combine(_dir, "macros.json")).Trim());
    }

    [Fact]
    public async System.Threading.Tasks.Task No_macro_file_at_all_is_a_first_run_and_seeds_the_number_pad()
    {
        await using var core = NewCore();
        core.Macros.Clear();

        MainWindowViewModel.SeedMacroDefaults(core, new PersistenceService(), _dir, _dir,
            single: true, hadAnyMacros: false,
            macroFileExists: MainWindowViewModel.MacroFileExists(_dir));

        Assert.Contains(core.Macros.Rules, r => r.Key == "num8");
        Assert.Contains(core.Macros.Rules, r => r.Key == "num+");
        Assert.True(File.Exists(Path.Combine(_dir, "macros.json")));
    }

    [Fact]
    public void MacroFileExists_sees_an_empty_json_and_a_cfg()
    {
        Assert.False(MainWindowViewModel.MacroFileExists(_dir));
        File.WriteAllText(Path.Combine(_dir, "macros.cfg"), "");
        Assert.True(MainWindowViewModel.MacroFileExists(_dir));
    }
}
