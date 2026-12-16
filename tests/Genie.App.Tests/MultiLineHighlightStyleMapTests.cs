using System;
using System.Linq;
using Genie.App.Highlighting;
using Genie.App.ViewModels;
using Genie.Core.Highlights;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// Public #22, Phase 2 — the paint-side contract for multi-line highlights, pinned
/// at the <see cref="DefaultHighlights.BuildStyleMap"/> boundary both renderers
/// consume. A multiline Regex rule sees the line's stamped <c>Context</c> (the
/// preceding lines) joined to the line; only the current-line part of a match is
/// coloured; with the master toggle off, or with no context, it paints as a plain
/// single-line regex; and the <c>with { }</c> clone used by retokenize keeps the
/// context.
/// </summary>
[Collection("highlight-statics")]
public class MultiLineHighlightStyleMapTests
{
    private sealed class EngineSwap : IDisposable
    {
        private readonly HighlightEngine? _previous;
        public HighlightEngine Engine { get; }
        public EngineSwap(bool multiLineOn = true)
        {
            _previous = UserHighlights.Engine;
            Engine = new HighlightEngine { MultiLineEnabled = multiLineOn };
            UserHighlights.Engine = Engine;
        }
        public void Dispose() => UserHighlights.Engine = _previous;
    }

    private static bool[] Painted(DefaultHighlights.StyleMap map) =>
        map.Foreground.Select(b => b is not null).ToArray();

    private const string Prev = "You hear a click.";
    private const string Cur  = "A dart flies toward the ceiling!";

    [Fact]
    public void Cross_line_match_paints_only_its_current_line_part()
    {
        using var swap = new EngineSwap();
        swap.Engine.AddRule(@"click\.\nA dart", "#FF0000", matchType: HighlightMatchType.Regex, multiLine: true);

        var map = DefaultHighlights.BuildStyleMap(Cur, context: new[] { Prev });
        var painted = Painted(map);

        Assert.True(painted.Take("A dart".Length).All(p => p));         // "A dart" coloured
        Assert.True(painted.Skip("A dart".Length).All(p => !p));        // rest of the line untouched
        Assert.Equal(Cur.Length, map.Foreground.Length);                 // map sized to the line, never the buffer
    }

    [Fact]
    public void Without_context_the_rule_paints_as_a_single_line_regex()
    {
        using var swap = new EngineSwap();
        swap.Engine.AddRule(@"click\.\nA dart", "#FF0000", matchType: HighlightMatchType.Regex, multiLine: true);
        swap.Engine.AddRule(@"^A dart",         "#00FF00", matchType: HighlightMatchType.Regex, multiLine: true);

        var map = DefaultHighlights.BuildStyleMap(Cur);                  // no context (pre-rule line)
        var painted = Painted(map);

        Assert.True(painted.Take("A dart".Length).All(p => p));         // the single-line-able rule still paints
        // …and nothing else did (the cross-line rule cannot match one line).
        Assert.True(painted.Skip("A dart".Length).All(p => !p));
    }

    [Fact]
    public void With_the_master_toggle_off_context_is_ignored()
    {
        using var swap = new EngineSwap(multiLineOn: false);
        swap.Engine.AddRule(@"click\.\nA dart", "#FF0000", matchType: HighlightMatchType.Regex, multiLine: true);

        var map = DefaultHighlights.BuildStyleMap(Cur, context: new[] { Prev });
        Assert.True(Painted(map).All(p => !p));
    }

    [Fact]
    public void Match_wholly_in_the_context_paints_nothing_on_this_line()
    {
        using var swap = new EngineSwap();
        swap.Engine.AddRule(@"click", "#FF0000", matchType: HighlightMatchType.Regex, multiLine: true);

        var map = DefaultHighlights.BuildStyleMap(Cur, context: new[] { Prev });
        Assert.True(Painted(map).All(p => !p));
    }

    [Fact]
    public void Plain_rules_are_unaffected_by_context()
    {
        using var swap = new EngineSwap();
        swap.Engine.AddRule("dart", "#FF0000");                          // String rule, no flag

        var with    = Painted(DefaultHighlights.BuildStyleMap(Cur, context: new[] { Prev }));
        var without = Painted(DefaultHighlights.BuildStyleMap(Cur));
        Assert.Equal(without, with);
        Assert.True(with.Skip(2).Take(4).All(p => p));                   // "dart"
    }

    [Fact]
    public void TextLine_clone_keeps_the_context()
    {
        var line = new TextLine(Cur, StreamColor.Main, Context: new[] { Prev });
        var clone = line with { };
        Assert.NotSame(line, clone);
        Assert.Same(line.Context, clone.Context);
        Assert.Equal(new[] { Prev }, clone.Context);
    }
}
