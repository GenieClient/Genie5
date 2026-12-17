using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using Genie.App.Highlighting;
using Genie.App.Theming;
using Genie.Core.Events;
using Genie.Core.Presets;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// Public #554 — the stock game-text preset colours (Silver room descriptions,
/// Lime speech, Cyan thoughts, …) were picked for a dark panel and are pale on
/// the Light and Solarized Light themes. A theme now gives those presets
/// colours of its own, which paint a preset only while it is still at its stock
/// colour: a colour the player chose is never replaced, and nothing is written
/// to presets.json, so a profile already on a light theme reads well at once.
/// </summary>
[Collection("highlight-statics")]
public class LightThemeTextPresetTests
{
    private static Color? C(IBrush? b) => (b as ISolidColorBrush)?.Color;

    private sealed class Rig : IDisposable
    {
        private readonly PresetEngine? _prevEngine = DefaultHighlights.PresetEngine;
        private readonly IReadOnlyDictionary<string, string>? _prevTheme = DefaultHighlights.ThemeTextColours;
        public PresetEngine Presets { get; } = new();
        public Rig(Theme theme)
        {
            DefaultHighlights.PresetEngine = Presets;
            DefaultHighlights.ThemeTextColours = ThemeService.TextColours(theme);
        }
        public void Dispose()
        {
            DefaultHighlights.PresetEngine = _prevEngine;
            DefaultHighlights.ThemeTextColours = _prevTheme;
        }
    }

    private static readonly string[] TextPresets =
        { "roomdesc", "roomname", "speech", "whispers", "thoughts", "creatures", "familiar", "link", "url" };

    public static IEnumerable<object[]> LightThemes() =>
        new[] { BuiltInThemes.Light, BuiltInThemes.SolarizedLight }.Select(t => new object[] { t.Name });

    public static IEnumerable<object[]> DarkThemes() =>
        BuiltInThemes.All.Where(t => !t.BaseVariant.Equals("Light", StringComparison.OrdinalIgnoreCase))
                         .Select(t => new object[] { t.Name });

    private static Theme ByName(string name) => BuiltInThemes.All.Single(t => t.Name == name);

    // ── WCAG contrast ───────────────────────────────────────────────────────

    private static double Luminance(Color c)
    {
        static double Ch(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
    }

    private static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    [Theory]
    [MemberData(nameof(LightThemes))]
    public void A_light_theme_colours_every_text_preset_readably(string themeName)
    {
        var theme   = ByName(themeName);
        var colours = ThemeService.TextColours(theme);

        Assert.Equal(TextPresets.OrderBy(x => x), colours.Keys.OrderBy(x => x));
        foreach (var panelKey in new[] { ThemeKeys.PanelBg, ThemeKeys.PanelBgDeep })
        {
            var panel = Color.Parse(theme.Get(panelKey)!);
            foreach (var (preset, hex) in colours)
                Assert.True(Contrast(Color.Parse(hex), panel) >= 4.5,
                    $"{themeName} {preset} {hex} on {panelKey} is {Contrast(Color.Parse(hex), panel):F1}:1");
        }
    }

    [Theory]
    [MemberData(nameof(DarkThemes))]
    public void A_dark_theme_keeps_the_stock_colours(string themeName)
    {
        Assert.Empty(ThemeService.TextColours(ByName(themeName)));
    }

    // ── Which colour a preset paints with ───────────────────────────────────

    [Theory]
    [InlineData("roomdesc", "roomDesc")]
    [InlineData("roomname", "roomName")]
    [InlineData("speech",   "speech")]
    [InlineData("whispers", "whisper")]
    [InlineData("thoughts", "thought")]
    public void A_preset_at_stock_paints_with_the_light_themes_colour(string preset, string spanId)
    {
        using var rig = new Rig(BuiltInThemes.Light);
        const string text = "A quiet stretch of road.";

        var map = DefaultHighlights.BuildStyleMap(text, presetSpans: new[] { new PresetSpan(0, text.Length, spanId) });

        var expected = Color.Parse(BuiltInThemes.Light.Get(ThemeKeys.TextPresetKeys.Single(k => k.PresetId == preset).Key)!);
        Assert.All(map.Foreground, b => Assert.Equal(expected, C(b)));
    }

    [Fact]
    public void A_colour_the_player_chose_is_kept()
    {
        using var rig = new Rig(BuiltInThemes.Light);
        rig.Presets.Apply(new PresetRule { Id = "roomdesc", ForegroundColor = "#123456" });

        Assert.Equal("#123456", DefaultHighlights.ThemedForeground(rig.Presets, "roomdesc"));
    }

    [Fact]
    public void The_stock_colour_written_as_hex_counts_as_stock()
    {
        using var rig = new Rig(BuiltInThemes.Light);
        rig.Presets.Apply(new PresetRule { Id = "roomdesc", ForegroundColor = "#C0C0C0" });   // Silver

        Assert.Equal("#505050", DefaultHighlights.ThemedForeground(rig.Presets, "roomdesc"));
    }

    [Fact]
    public void Default_stays_the_text_colour()
    {
        using var rig = new Rig(BuiltInThemes.Light);
        rig.Presets.Apply(new PresetRule { Id = "speech", ForegroundColor = "Default" });

        Assert.Equal("Default", DefaultHighlights.ThemedForeground(rig.Presets, "speech"));
    }

    [Fact]
    public void Back_on_a_dark_theme_the_stock_colour_returns()
    {
        using var rig = new Rig(BuiltInThemes.Dark);

        Assert.Equal("Silver", DefaultHighlights.ThemedForeground(rig.Presets, "roomdesc"));
        Assert.Equal(Colors.Lime, C(DefaultHighlights.PresetForeground("speech")));
    }

    [Fact]
    public void Links_and_creatures_follow_the_theme()
    {
        using var rig = new Rig(BuiltInThemes.SolarizedLight);

        Assert.Equal(Color.Parse("#1E5FA8"), C(DefaultHighlights.LinkForeground(isUrl: false)));
        Assert.Equal(Color.Parse("#22706A"), C(DefaultHighlights.LinkForeground(isUrl: true)));
        Assert.Equal(Color.Parse("#7A5C00"), C(DefaultHighlights.CreaturesPresetBrush));
    }

    [Fact]
    public void Presets_outside_the_nine_are_untouched()
    {
        using var rig = new Rig(BuiltInThemes.Light);

        Assert.Equal("Maroon", DefaultHighlights.ThemedForeground(rig.Presets, "health"));
        Assert.Equal("Yellow", DefaultHighlights.ThemedForeground(rig.Presets, "inputuser"));
    }

    [Fact]
    public void A_custom_theme_without_the_keys_changes_nothing()
    {
        var custom = BuiltInThemes.Light.Clone("Mine");
        foreach (var (key, _) in ThemeKeys.TextPresetKeys) custom.Colors.Remove(key);
        using var rig = new Rig(custom);

        Assert.Equal("Silver", DefaultHighlights.ThemedForeground(rig.Presets, "roomdesc"));
    }
}
