using System;
using System.Collections.Generic;
using System.Linq;
using Genie.Core.Events;
using Genie.Core.Parser;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #678 — DR's login banner opens bold on one line and closes it at the
/// start of the next (<c>&lt;pushBold/&gt;text\n&lt;popBold/&gt;</c>). The span
/// was only recorded at the pop, after the bold line had already been emitted,
/// so the line carried no bold at all.
/// </summary>
public class BoldAcrossLinesTests
{
    private sealed class Collector : IObserver<GameEvent>
    {
        private readonly List<GameEvent> _sink;
        public Collector(List<GameEvent> sink) => _sink = sink;
        public void OnNext(GameEvent e) => _sink.Add(e);
        public void OnError(Exception error) { }
        public void OnCompleted() { }
    }

    private static List<TextEvent> Feed(params string[] chunks)
    {
        var parser = new DrXmlParser(NullLogger<DrXmlParser>.Instance);
        var events = new List<GameEvent>();
        using var _ = parser.GameEvents.Subscribe(new Collector(events));
        foreach (var chunk in chunks) parser.Feed(chunk);
        return events.OfType<TextEvent>().ToList();
    }

    private static string? Bolded(TextEvent e)
    {
        if (e.BoldSpans is null) return null;
        var span = Assert.Single(e.BoldSpans);
        return e.Text.Substring(span.Start, span.Length);
    }

    private const string Banner =
        "<output class=\"mono\"/>\n" +
        "<pushBold/>    ****IMPORTANT!****\n" +
        "<popBold/>          Closing your front end does NOT necessarily drop\n" +
        "          your character from the game!  Type QUIT or EXIT!\n" +
        "<pushBold/>    ****IMPORTANT!****\n" +
        "\n" +
        "<popBold/><pushBold/>Login Tip:\n" +
        "<popBold/>    REGISTER CHECK tells you if your items are registered or not.\n" +
        "<output class=\"\"/>\n" +
        "<prompt time=\"1798475431\">&gt;</prompt>\n";

    [Fact]
    public void Login_banner_bolds_the_lines_closed_on_the_next_line()
    {
        var text = Feed(Banner);

        var banners = text.Where(e => e.Text.Contains("IMPORTANT")).ToList();
        Assert.Equal(2, banners.Count);
        Assert.All(banners, e => Assert.Equal("    ****IMPORTANT!****", Bolded(e)));

        Assert.Equal("Login Tip:", Bolded(text.Single(e => e.Text.Contains("Login Tip"))));
    }

    [Fact]
    public void Lines_after_the_pop_are_not_bold()
    {
        var text = Feed(Banner);

        Assert.Null(text.Single(e => e.Text.Contains("Closing your front end")).BoldSpans);
        Assert.Null(text.Single(e => e.Text.Contains("Type QUIT")).BoldSpans);
        Assert.Null(text.Single(e => e.Text.Contains("REGISTER CHECK")).BoldSpans);
    }

    [Fact]
    public void Bold_open_over_several_lines_bolds_each_one()
    {
        var text = Feed("plain <pushBold/>one\ntwo\nthr<popBold/>ee\n");

        Assert.Equal("one", Bolded(text[0]));
        Assert.Equal("two", Bolded(text[1]));
        Assert.Equal("thr", Bolded(text[2]));
    }

    [Fact]
    public void Bold_split_across_feed_chunks_still_bolds_the_line()
    {
        var text = Feed("<pushBold/>Login", " Tip:\n", "<popBold/>next\n");

        Assert.Equal("Login Tip:", Bolded(text[0]));
        Assert.Null(text[1].BoldSpans);
    }

    [Fact]
    public void Same_line_bold_is_unchanged()
    {
        var text = Feed("You see <pushBold/>a goblin<popBold/> here.\n");
        Assert.Equal("a goblin", Bolded(text.Single()));
    }

    [Fact]
    public void A_lost_pop_does_not_bold_past_the_next_prompt()
    {
        var text = Feed(
            "<pushBold/>bold line\n" +
            "<prompt time=\"1798475431\">&gt;</prompt>\n" +
            "after the prompt\n");

        Assert.Equal("bold line", Bolded(text.Single(e => e.Text == "bold line")));
        Assert.Null(text.Single(e => e.Text == "after the prompt").BoldSpans);
    }
}
