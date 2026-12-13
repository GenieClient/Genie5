using System;
using System.IO;
using System.Linq;
using Avalonia.Headless.XUnit;
using Genie.App.Views;
using Genie.Core.Highlights;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Public #494: the Highlights page has Genie 4's Sound box. It shows the
/// sound a rule already has, saves an edit to it, can add or clear one, and
/// the list shows which highlights make a noise. Speak, which the form doesn't
/// show, still survives a save.
/// </summary>
public class HighlightSoundFieldHeadlessTests
{
    private static Hosted<HighlightStringsPanel> Panel(HighlightEngine engine)
    {
        var h = new Hosted<HighlightStringsPanel>(new HighlightStringsPanel());
        h.Panel.Initialize(engine);
        h.Pump();
        return h;
    }

    private static void Select(Hosted<HighlightStringsPanel> h, string pattern)
    {
        h.Grid.SelectedItem = h.Rows<HighlightStringsPanel.HighlightRow>().First(r => r.Pattern == pattern);
        h.Pump();
    }

    [AvaloniaFact]
    public void A_rules_sound_shows_in_the_box_and_the_list()
    {
        var engine = new HighlightEngine();
        engine.AddRule("whispers", "Yellow", soundFile: "chime.wav");
        engine.AddRule("kobold", "Green");
        using var h = Panel(engine);

        var rows = h.Rows<HighlightStringsPanel.HighlightRow>();
        Assert.Equal("chime.wav", rows.Single(r => r.Pattern == "whispers").Sound);
        Assert.Equal("", rows.Single(r => r.Pattern == "kobold").Sound);

        Select(h, "whispers");
        Assert.Equal("chime.wav", h.Text("SoundBox").Text);
        Select(h, "kobold");
        Assert.Equal("", h.Text("SoundBox").Text ?? "");
    }

    [AvaloniaFact]
    public void Editing_the_box_and_saving_changes_the_sound_and_keeps_speak()
    {
        var engine = new HighlightEngine();
        engine.AddRule("whispers", "Yellow", soundFile: "chime.wav", speak: "whisper");
        using var h = Panel(engine);
        Select(h, "whispers");

        h.Text("SoundBox").Text = "  tone.wav ";
        h.ClickButton("Save");

        var rule = engine.Rules.Single(r => r.Pattern == "whispers");
        Assert.Equal("tone.wav", rule.SoundFile);
        Assert.Equal("whisper", rule.Speak);
    }

    [AvaloniaFact]
    public void Clearing_the_box_removes_the_sound()
    {
        var engine = new HighlightEngine();
        engine.AddRule("whispers", "Yellow", soundFile: "chime.wav");
        using var h = Panel(engine);
        Select(h, "whispers");

        h.Text("SoundBox").Text = "";
        h.ClickButton("Save");

        Assert.Equal("", engine.Rules.Single(r => r.Pattern == "whispers").SoundFile);
    }

    [AvaloniaFact]
    public void A_new_highlight_can_have_a_sound_and_the_form_clears_after()
    {
        var engine = new HighlightEngine();
        using var h = Panel(engine);

        h.Text("PatternBox").Text = "fully rested";
        h.Text("SoundBox").Text   = "rested";
        h.ClickButton("Save");
        Assert.Equal("rested", engine.Rules.Single().SoundFile);

        h.ClickButton("Add New");
        Assert.Equal("", h.Text("SoundBox").Text ?? "");
    }

    [AvaloniaFact]
    public void Find_matches_the_sound_name()
    {
        var engine = new HighlightEngine();
        engine.AddRule("whispers", "Yellow", soundFile: "chime.wav");
        engine.AddRule("kobold", "Green");
        using var h = Panel(engine);

        h.SetFilter("chime");

        Assert.Equal("whispers", Assert.Single(h.Rows<HighlightStringsPanel.HighlightRow>()).Pattern);
    }

    // ── What Browse… keeps for a picked file ───────────────────────────────

    private static readonly string Sounds = Path.Combine(Path.GetTempPath(), "genie_snd_" + Guid.NewGuid().ToString("N"), "Sounds");

    [Fact]
    public void A_file_in_the_sounds_folder_is_kept_by_its_name()
        => Assert.Equal("chime.wav", HighlightStringsPanel.RuleSoundName(Path.Combine(Sounds, "chime.wav"), Sounds));

    [Fact]
    public void A_file_in_a_subfolder_is_kept_relative_with_forward_slashes()
        => Assert.Equal("alerts/whisper.wav",
            HighlightStringsPanel.RuleSoundName(Path.Combine(Sounds, "alerts", "whisper.wav"), Sounds));

    [Fact]
    public void A_file_outside_the_sounds_folder_is_kept_by_its_full_path()
    {
        var outside = Path.Combine(Path.GetDirectoryName(Sounds)!, "Other", "bell.wav");
        Assert.Equal(Path.GetFullPath(outside), HighlightStringsPanel.RuleSoundName(outside, Sounds));
    }

    [Fact]
    public void A_sibling_folder_sharing_the_prefix_counts_as_outside()
    {
        var sibling = Sounds + "Extra" + Path.DirectorySeparatorChar + "bell.wav";
        Assert.Equal(Path.GetFullPath(sibling), HighlightStringsPanel.RuleSoundName(sibling, Sounds));
    }

    [Fact]
    public void With_no_sounds_folder_the_full_path_is_kept()
    {
        var p = Path.Combine(Sounds, "chime.wav");
        Assert.Equal(Path.GetFullPath(p), HighlightStringsPanel.RuleSoundName(p, null));
    }
}
