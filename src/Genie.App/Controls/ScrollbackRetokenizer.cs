using System;
using System.Collections.Generic;
using Avalonia.Threading;
using Genie.App.ViewModels;

namespace Genie.App.Controls;

/// <summary>
/// Repaints a window's scrollback after the highlight rules change, a slice at
/// a time.
///
/// <para>Each line is replaced by a copy of itself: the collection raises a
/// Replace, the view re-binds the line, and its inlines are built again against
/// the current rules. Doing every line in one pass froze the window for
/// seconds on a long scrollback, on every highlight or substitute Apply and
/// every rule-file reload (2026-08-31 stability review). So it goes
/// <see cref="ChunkSize"/> lines per dispatcher job, newest first: the text on
/// screen is right at once, and input and drawing run between the slices.</para>
/// </summary>
public sealed class ScrollbackRetokenizer
{
    /// <summary>Lines repainted per dispatcher job.</summary>
    public const int ChunkSize = 500;

    private readonly IList<TextLine> _lines;
    private readonly Action<Action>  _post;

    // Lines [0, _remaining) are still to do. New lines land at the tail, already
    // built with the current rules. A trim takes lines off the head, which only
    // ever moves done lines down into this range, never an undone line out of
    // it: at worst a few lines are repainted twice.
    private int  _remaining;
    private bool _queued;

    public ScrollbackRetokenizer(IList<TextLine> lines, Action<Action>? post = null)
    {
        _lines = lines;
        _post  = post ?? (job => Dispatcher.UIThread.Post(job, DispatcherPriority.Background));
    }

    /// <summary>True while a pass still has lines to repaint.</summary>
    public bool IsRunning => _queued;

    /// <summary>Start a pass over everything now in the scrollback. A pass
    /// already under way starts over from the newest line: the rules changed
    /// again, so what it has done is stale.</summary>
    public void Start()
    {
        _remaining = _lines.Count;
        if (_queued || _remaining == 0) return;
        _queued = true;
        _post(RunChunk);
    }

    private void RunChunk()
    {
        _queued = false;
        _remaining = Math.Min(_remaining, _lines.Count);   // cleared or trimmed meanwhile

        var from = Math.Max(0, _remaining - ChunkSize);
        for (var i = _remaining - 1; i >= from; i--)
        {
            // `with { }` clones the record: a NEW instance, so the Replace
            // fires, that keeps Links, BoldSpans, PresetSpans, Mono and Window.
            _lines[i] = _lines[i] with { };
        }
        _remaining = from;

        if (_remaining == 0) return;
        _queued = true;
        _post(RunChunk);
    }
}
