using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.Highlighting;
using Genie.App.ViewModels;
using Genie.Core;
using Genie.Core.Events;
using Genie.Core.Highlights;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Public #593 — ignore a leading timestamp when matching triggers,
/// highlights, substitutes and gags (carried over from Genie 4 #168, reported
/// by @hat071af).
///
/// <para>Triggers, substitutes and gags already matched the parsed line
/// before the display layer stamped it (see
/// <see cref="TimestampTriggerHeadlessTests"/> for the trigger half). The gap
/// was highlights: they are resolved at render time against the stamped
/// text, so an anchored rule (<c>^You …</c>, or a BeginsWith rule) silently
/// never fired with timestamps on. The append paths now record the prefix
/// length on the <see cref="TextLine"/> and highlight matching runs against
/// the text after it, with spans shifted back when painted.</para>
///
/// <para>Each engine gets the same anchored pattern with timestamps on and
/// off, so the four contracts stay pinned together.</para>
/// </summary>
[Collection("highlight-statics")]
public class TimestampMatchingHeadlessTests : IAsyncLifetime
{
    private string    _dir  = "";
    private GenieCore _core = null!;

    public Task InitializeAsync()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_ts_match_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _core.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private GameTextViewModel AttachWindow(bool timestamp)
    {
        var gameText = new GameTextViewModel
        {
            Settings = new Genie.Core.Layout.WindowSettings { Timestamp = timestamp },
        };
        gameText.Attach(_core);
        return gameText;
    }

    /// <summary>Raise a main-stream game line the way the parser does, so it
    /// travels the display path (substitutes → gags → stamp → highlights).</summary>
    private void DisplayLine(string line)
    {
        _core.PublishGameEventForTests(new TextEvent("main", line));
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_anchored_trigger_fires_with_timestamps_on_or_off(bool timestamp)
    {
        var sent = new List<string>();
        _core.ScriptOutputLine += sent.Add;
        _core.EchoLine         += sent.Add;
        AttachWindow(timestamp);
        _core.Triggers.AddTrigger("^You feel fully rested", "#echo RESTED");

        _core.InjectParsedLine("You feel fully rested.");

        Assert.Contains(sent, l => l.Contains("RESTED", StringComparison.Ordinal));
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_anchored_substitute_applies_with_timestamps_on_or_off(bool timestamp)
    {
        var gameText = AttachWindow(timestamp);
        _core.Substitutes.AddRule("^You feel", "You truly feel");

        DisplayLine("You feel fully rested.");

        var line = Assert.Single(gameText.Lines);
        Assert.EndsWith("You truly feel fully rested.", line.Text, StringComparison.Ordinal);
        Assert.Equal(timestamp, line.TimestampPrefixLength > 0);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_anchored_gag_applies_with_timestamps_on_or_off(bool timestamp)
    {
        var gameText = AttachWindow(timestamp);
        _core.Gags.AddRule("^You feel fully rested");

        DisplayLine("You feel fully rested.");

        Assert.Empty(gameText.Lines);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_anchored_highlight_paints_the_text_not_the_timestamp(bool timestamp)
    {
        var previous = UserHighlights.Engine;
        var engine   = new HighlightEngine();
        engine.AddRule("^You feel fully rested", "#FF0000",
                       matchType: HighlightMatchType.Regex);
        UserHighlights.Engine = engine;
        try
        {
            var gameText = AttachWindow(timestamp);

            DisplayLine("You feel fully rested.");

            var line = Assert.Single(gameText.Lines);
            Assert.Equal(timestamp, line.TimestampPrefixLength > 0);

            var map = DefaultHighlights.BuildStyleMap(
                line.Text, line.Links, line.BoldSpans, line.PresetSpans, line.Window,
                line.TimestampPrefixLength);

            // The match paints from the first game character, wherever the
            // timestamp pushed it — and the timestamp itself stays unpainted.
            var start = line.Text.IndexOf("You", StringComparison.Ordinal);
            Assert.True(start >= 0);
            for (int i = start; i < start + "You feel fully rested".Length; i++)
                Assert.NotNull(map.Foreground[i]);
            for (int i = 0; i < start; i++)
                Assert.Null(map.Foreground[i]);
        }
        finally
        {
            UserHighlights.Engine = previous;
        }
    }

    [AvaloniaFact]
    public void A_begins_with_highlight_ignores_the_timestamp_in_a_stream_window()
    {
        var previous = UserHighlights.Engine;
        var engine   = new HighlightEngine();
        engine.AddRule("You feel", "#FF0000", matchType: HighlightMatchType.BeginsWith);
        UserHighlights.Engine = engine;
        try
        {
            var buffer = new StreamBuffer("thoughts")
            {
                Settings = new Genie.Core.Layout.WindowSettings { Timestamp = true },
            };
            buffer.Add("You feel fully rested.");

            var line = Assert.Single(buffer.Lines);
            Assert.True(line.TimestampPrefixLength > 0);

            var map = DefaultHighlights.BuildStyleMap(
                line.Text, line.Links, line.BoldSpans, line.PresetSpans, line.Window,
                line.TimestampPrefixLength);

            var start = line.Text.IndexOf("You", StringComparison.Ordinal);
            for (int i = start; i < start + "You feel".Length; i++)
                Assert.NotNull(map.Foreground[i]);
            for (int i = 0; i < start; i++)
                Assert.Null(map.Foreground[i]);
        }
        finally
        {
            UserHighlights.Engine = previous;
        }
    }
}
