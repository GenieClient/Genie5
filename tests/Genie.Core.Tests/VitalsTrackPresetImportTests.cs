using System;
using System.IO;
using Genie.Core.Import;
using Genie.Core.Presets;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #461. In Genie 4 a vitals preset's background was the bar's track and
/// border. In Genie 5 it colours the bar's label text and the track has its own
/// preset (<c>health.track</c> …), so an imported Genie 4 track is moved there
/// rather than turning into a label colour.
/// </summary>
public class VitalsTrackPresetImportTests
{
    private static PresetEngine Import(params string[] lines)
    {
        var path = Path.Combine(Path.GetTempPath(), "gc_vtrack_" + Guid.NewGuid().ToString("N") + ".cfg");
        File.WriteAllLines(path, lines);
        try
        {
            var engine = new PresetEngine();
            Genie4Importer.ImportPresets(path, engine, ImportMode.Merge);
            return engine;
        }
        finally { try { File.Delete(path); } catch { /* best effort */ } }
    }

    [Fact]
    public void StockTrackPresets_HaveNoColour()
    {
        var engine = new PresetEngine();

        Assert.All(VitalsPresets.All, id =>
        {
            Assert.Equal("Default", engine.GetForeground(VitalsPresets.TrackOf(id)));
            Assert.Equal("", engine.GetBackground(id));
        });
    }

    [Fact]
    public void AGenie4VitalsBackground_BecomesTheTrackPreset()
    {
        var engine = Import("#preset {health} {Red, #400000}");

        Assert.Equal("Red",     engine.GetForeground("health"));
        Assert.Equal("",        engine.GetBackground("health"));
        Assert.Equal("#400000", engine.GetForeground("health.track"));
    }

    [Fact]
    public void AVitalsPresetWithNoBackground_LeavesTheTrackAlone()
    {
        var engine = Import("#preset {mana} {Aqua}");

        Assert.Equal("Aqua",    engine.GetForeground("mana"));
        Assert.Equal("Default", engine.GetForeground("mana.track"));
    }

    [Fact]
    public void OtherPresets_KeepTheirBackground()
    {
        var engine = Import("#preset {castbar} {Magenta, #221122}");

        Assert.Equal("#221122", engine.GetBackground("castbar"));
    }

    [Theory]
    [InlineData("health", true)]
    [InlineData("Concentration", true)]
    [InlineData("health.track", false)]
    [InlineData("castbar", false)]
    [InlineData(null, false)]
    public void IsVital_NamesOnlyTheFiveBars(string? id, bool expected) =>
        Assert.Equal(expected, VitalsPresets.IsVital(id));

    [Theory]
    [InlineData("", "Default")]
    [InlineData(null, "Default")]
    [InlineData(" #401010 ", "#401010")]
    public void TrackValue_StoresNoTrackAsDefault(string? colour, string expected) =>
        Assert.Equal(expected, VitalsPresets.TrackValue(colour));

    [Theory]
    [InlineData("Default", "")]
    [InlineData("default", "")]
    [InlineData("#401010", "#401010")]
    public void TrackColour_ReadsDefaultAsNone(string stored, string expected) =>
        Assert.Equal(expected, VitalsPresets.TrackColour(stored));
}
