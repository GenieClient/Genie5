using System;
using System.IO;
using System.Linq;
using Genie.App.ViewModels;
using Genie.Core.Layout;
using Genie.Core.Persistence;
using Genie.Core.Presets;
using Genie.Core.Profiles;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// Public #534: names.cfg and presets.cfg load at connect now, so a
/// Configuration save must rewrite one that already exists, as the panels do
/// for the other rule types. Otherwise the old <c>.cfg</c> would undo the edit
/// at the next connect. A folder without one gets none.
/// </summary>
public sealed class ConfigurationNamesPresetsCfgTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;
    private readonly ProfileStore _profiles = new();

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private ConfigurationViewModel Open() =>
        new(null, _root, _profiles, null, new WindowSettingsStore(),
            profileDirResolver: _ => _root);

    private string File_(string name) => Path.Combine(_root, name);

    [Fact]
    public void The_draft_shows_a_name_that_is_only_in_names_cfg()
    {
        File.WriteAllLines(File_("names.cfg"), new[] { "#names add {Bob} {Green} {}" });

        Assert.Equal("Green", Open().NameHighlightEngine!.Get("Bob")?.ForegroundColor);
    }

    [Fact]
    public void Saving_names_rewrites_an_existing_names_cfg()
    {
        File.WriteAllLines(File_("names.cfg"), new[] { "#names add {Bob} {Green} {}" });
        var vm = Open();

        vm.NameHighlightEngine!.Remove("Bob");
        vm.NameHighlightEngine!.Add("Ada", "Gold");
        vm.OnNamesChanged();

        var lines = File.ReadAllLines(File_("names.cfg"));
        Assert.Contains(lines, l => l.Contains("Ada") && l.Contains("Gold"));
        Assert.DoesNotContain(lines, l => l.Contains("Bob"));
        Assert.Equal("Gold", Open().NameHighlightEngine!.Get("Ada")?.ForegroundColor);   // a reopen agrees
        Assert.Null(Open().NameHighlightEngine!.Get("Bob"));
    }

    [Fact]
    public void Saving_presets_rewrites_an_existing_presets_cfg()
    {
        File.WriteAllLines(File_("presets.cfg"), new[] { "#preset {speech} {Red} {}" });
        var vm = Open();
        Assert.Equal("Red", vm.PresetEngine!.Get("speech")!.ForegroundColor);

        vm.PresetEngine!.Apply(new PresetRule { Id = "speech", ForegroundColor = "Purple" });
        vm.OnPresetsChanged();

        Assert.Contains(File.ReadAllLines(File_("presets.cfg")), l => l.Contains("speech") && l.Contains("Purple"));
        Assert.Equal("Purple", Open().PresetEngine!.Get("speech")!.ForegroundColor);
    }

    [Fact]
    public void A_folder_without_a_cfg_gets_none()
    {
        var vm = Open();
        vm.NameHighlightEngine!.Add("Ada", "Gold");
        vm.OnNamesChanged();
        vm.PresetEngine!.Apply(new PresetRule { Id = "speech", ForegroundColor = "Purple" });
        vm.OnPresetsChanged();

        Assert.False(File.Exists(File_("names.cfg")));
        Assert.False(File.Exists(File_("presets.cfg")));
        Assert.True(File.Exists(File_("names.json")));
    }
}
