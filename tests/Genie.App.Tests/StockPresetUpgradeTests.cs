using System;
using System.IO;
using System.Linq;
using Genie.App.Settings;
using Genie.Core.Persistence;
using Genie.Core.Presets;
using Xunit;

namespace Genie.App.Tests;

/// <summary>#406 review — saved presets still holding Genie 5's old stock vitals
/// colours are reset to the current defaults; chosen colours and unreadable files
/// are left alone; character folders without a saved profile are covered.</summary>
public class StockPresetUpgradeTests
{
    private static string TempDataRoot()
        => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "genie_upgrade_" + Guid.NewGuid().ToString("N"))).FullName;

    private static void Save(string dir, params PresetRule[] rules)
    {
        Directory.CreateDirectory(dir);
        new PersistenceService().SavePresets(Path.Combine(dir, "presets.json"), rules);
    }

    private static PresetPersistenceModel Read(string dir, string id)
        => new PersistenceService().LoadPresets(Path.Combine(dir, "presets.json")).Single(m => m.Id == id);

    [Fact]
    public void Old_stock_vitals_get_the_current_defaults_and_chosen_colours_stay()
    {
        var config = Path.Combine(TempDataRoot(), "Config");
        Save(config,
            new PresetRule { Id = "concentration", ForegroundColor = "White",  BackgroundColor = "#000040" },
            new PresetRule { Id = "mana",          ForegroundColor = "Aqua",   BackgroundColor = "#000040" },
            new PresetRule { Id = "health",        ForegroundColor = "#FF00FF", BackgroundColor = "#400000" },   // chosen
            new PresetRule { Id = "speech",        ForegroundColor = "Lime" });

        StockPresetUpgrade.Run(StockPresetUpgrade.ConfigDirs(config, Array.Empty<string>()),
            StockPresetUpgrade.OldVitals, StockPresetUpgrade.CurrentStock);

        var stock = new PresetEngine();
        Assert.Equal(stock.GetForeground("concentration"), Read(config, "concentration").ForegroundColor);
        Assert.Equal(stock.GetBackground("concentration"), Read(config, "concentration").BackgroundColor);
        Assert.Equal(stock.GetForeground("mana"),          Read(config, "mana").ForegroundColor);
        Assert.Equal("#FF00FF", Read(config, "health").ForegroundColor);
        Assert.Equal("Lime",    Read(config, "speech").ForegroundColor);
    }

    [Fact]
    public void Character_folder_without_a_saved_profile_is_upgraded()
    {
        var root   = TempDataRoot();
        var config = Path.Combine(root, "Config");
        Directory.CreateDirectory(config);
        var unsaved = Path.Combine(root, "Profiles", "Kzin-ACCOUNT");   // reached with #connect, never saved
        Save(unsaved, new PresetRule { Id = "concentration", ForegroundColor = "White", BackgroundColor = "#000040" });

        StockPresetUpgrade.Run(StockPresetUpgrade.ConfigDirs(config, Array.Empty<string>()),
            StockPresetUpgrade.OldVitals, StockPresetUpgrade.CurrentStock);

        Assert.Equal(new PresetEngine().GetForeground("concentration"), Read(unsaved, "concentration").ForegroundColor);
    }

    [Fact]
    public void Old_stock_roundtime_gets_the_current_default()
    {
        // Aqua on #00004B under the countdown bar's white label (#418 review).
        var config = Path.Combine(TempDataRoot(), "Config");
        Save(config, new PresetRule { Id = "roundtime", ForegroundColor = "Aqua", BackgroundColor = "#00004B" });

        StockPresetUpgrade.Run(StockPresetUpgrade.ConfigDirs(config, Array.Empty<string>()),
            StockPresetUpgrade.OldRoundtime, StockPresetUpgrade.CurrentStock);

        Assert.Equal("MediumBlue", Read(config, "roundtime").ForegroundColor);
        Assert.Equal("",           Read(config, "roundtime").BackgroundColor);
    }

    [Fact]
    public void Unreadable_presets_file_is_not_rewritten()
    {
        var config = Path.Combine(TempDataRoot(), "Config");
        Directory.CreateDirectory(config);
        var path = Path.Combine(config, "presets.json");
        const string broken = "[ { \"Id\": \"concentration\", \"ForegroundColor\": \"White\" }, ]x";
        File.WriteAllText(path, broken);

        StockPresetUpgrade.Run(StockPresetUpgrade.ConfigDirs(config, Array.Empty<string>()),
            StockPresetUpgrade.OldVitals, StockPresetUpgrade.CurrentStock);

        Assert.Equal(broken, File.ReadAllText(path));
    }

    // ── #461: a saved vitals background was the track; it moves to <bar>.track ──

    [Fact]
    public void Saved_vitals_tracks_move_to_the_track_presets()
    {
        var root   = TempDataRoot();
        var config = Path.Combine(root, "Config");
        Save(config,
            new PresetRule { Id = "health",  ForegroundColor = "Red",     BackgroundColor = "#401010" },
            new PresetRule { Id = "mana",    ForegroundColor = "Navy" },                                   // no track
            new PresetRule { Id = "castbar", ForegroundColor = "Magenta", BackgroundColor = "#221122" });  // not a vitals bar
        var unsaved = Path.Combine(root, "Profiles", "Kzin-ACCOUNT");
        Save(unsaved, new PresetRule { Id = "Spirit", ForegroundColor = "Purple", BackgroundColor = "#F4DADA" });

        var files = StockPresetUpgrade.MoveVitalsTracks(StockPresetUpgrade.ConfigDirs(config, Array.Empty<string>()));

        Assert.Equal(2, files);
        Assert.Equal("Red",     Read(config, "health").ForegroundColor);
        Assert.Equal("",        Read(config, "health").BackgroundColor);          // no label colour appears
        Assert.Equal("#401010", Read(config, "health.track").ForegroundColor);
        Assert.Equal("#221122", Read(config, "castbar").BackgroundColor);
        Assert.DoesNotContain(new PersistenceService().LoadPresets(Path.Combine(config, "presets.json")),
            m => m.Id == "mana.track");
        Assert.Equal("",        Read(unsaved, "Spirit").BackgroundColor);
        Assert.Equal("#F4DADA", Read(unsaved, "spirit.track").ForegroundColor);
    }

    [Fact]
    public void A_track_preset_that_already_has_a_colour_is_kept()
    {
        var config = Path.Combine(TempDataRoot(), "Config");
        Save(config,
            new PresetRule { Id = "health",        ForegroundColor = "Red",    BackgroundColor = "#401010" },
            new PresetRule { Id = "health.track",  ForegroundColor = "#222222" },
            new PresetRule { Id = "stamina",       ForegroundColor = "Green",  BackgroundColor = "#004000" },
            new PresetRule { Id = "stamina.track", ForegroundColor = "Default" });

        StockPresetUpgrade.MoveVitalsTracks(StockPresetUpgrade.ConfigDirs(config, Array.Empty<string>()));

        Assert.Equal("#222222", Read(config, "health.track").ForegroundColor);
        Assert.Equal("",        Read(config, "health").BackgroundColor);
        Assert.Equal("#004000", Read(config, "stamina.track").ForegroundColor);
    }

    [Fact]
    public void Moving_tracks_leaves_an_unreadable_file_and_a_file_with_none_alone()
    {
        var root   = TempDataRoot();
        var config = Path.Combine(root, "Config");
        Save(config, new PresetRule { Id = "health", ForegroundColor = "Maroon" });
        var before = File.ReadAllText(Path.Combine(config, "presets.json"));
        var broken = Path.Combine(root, "Profiles", "Broken-ACCOUNT");
        Directory.CreateDirectory(broken);
        File.WriteAllText(Path.Combine(broken, "presets.json"), "[ { broken");

        var files = StockPresetUpgrade.MoveVitalsTracks(StockPresetUpgrade.ConfigDirs(config, Array.Empty<string>()));

        Assert.Equal(0, files);
        Assert.Equal(before, File.ReadAllText(Path.Combine(config, "presets.json")));
        Assert.Equal("[ { broken", File.ReadAllText(Path.Combine(broken, "presets.json")));
    }
}
