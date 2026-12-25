using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Genie.App.Controls;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// Repainting the scrollback after a rule change goes a slice per dispatcher
/// job, newest first, so a long scrollback does not freeze the window (public
/// #588 item 5). The dispatcher is stood in for by a job queue the test runs.
/// </summary>
public class ScrollbackRetokenizerTests
{
    private sealed class Rig
    {
        public ObservableCollection<TextLine> Lines { get; } = new();
        public Queue<Action> Jobs { get; } = new();
        public ScrollbackRetokenizer Retokenizer { get; }
        public List<int> Replaced { get; } = new();

        public Rig(int lines)
        {
            for (var i = 0; i < lines; i++) Lines.Add(new TextLine($"line {i}", StreamColor.Main));
            Retokenizer = new ScrollbackRetokenizer(Lines, Jobs.Enqueue);
            Lines.CollectionChanged += (_, e) =>
            {
                if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Replace)
                    Replaced.Add(e.NewStartingIndex);
            };
        }

        public void RunOne() => Jobs.Dequeue()();
        public void RunAll() { while (Jobs.Count > 0) RunOne(); }
    }

    [Fact]
    public void Every_line_is_replaced_by_an_equal_new_instance()
    {
        var rig    = new Rig(1234);
        var before = rig.Lines.ToList();

        rig.Retokenizer.Start();
        rig.RunAll();

        Assert.Equal(1234, rig.Replaced.Distinct().Count());
        for (var i = 0; i < before.Count; i++)
        {
            Assert.NotSame(before[i], rig.Lines[i]);
            Assert.Equal(before[i], rig.Lines[i]);
        }
        Assert.False(rig.Retokenizer.IsRunning);
    }

    [Fact]
    public void It_goes_newest_first_and_one_slice_per_job()
    {
        var rig = new Rig(ScrollbackRetokenizer.ChunkSize * 2 + 10);

        rig.Retokenizer.Start();
        Assert.Empty(rig.Replaced);                 // nothing inline: the caller is not held up
        rig.RunOne();

        Assert.Equal(ScrollbackRetokenizer.ChunkSize, rig.Replaced.Count);
        Assert.Equal(rig.Lines.Count - 1, rig.Replaced[0]);
        Assert.Equal(rig.Lines.Count - ScrollbackRetokenizer.ChunkSize, rig.Replaced.Min());
        Assert.True(rig.Retokenizer.IsRunning);
        Assert.Single(rig.Jobs);                    // one job queued at a time

        rig.RunAll();
        Assert.Equal(rig.Lines.Count, rig.Replaced.Distinct().Count());
    }

    [Fact]
    public void Lines_trimmed_and_added_between_slices_lose_no_line()
    {
        var rig      = new Rig(ScrollbackRetokenizer.ChunkSize * 3);
        var original = rig.Lines.ToList();

        rig.Retokenizer.Start();
        rig.RunOne();

        // The game keeps going: lines arrive at the tail, the cap trims the head.
        for (var i = 0; i < 200; i++)
        {
            rig.Lines.Add(new TextLine($"new {i}", StreamColor.Main));
            rig.Lines.RemoveAt(0);
        }
        rig.RunAll();

        // Every original line still in the scrollback is a new instance.
        var survivors = original.Skip(200).ToList();
        for (var i = 0; i < survivors.Count; i++)
            Assert.NotSame(survivors[i], rig.Lines[i]);
    }

    [Fact]
    public void A_second_rule_change_mid_pass_starts_over_without_a_second_job()
    {
        var rig = new Rig(ScrollbackRetokenizer.ChunkSize * 3);

        rig.Retokenizer.Start();
        rig.RunOne();
        var afterFirstSlice = rig.Lines.ToList();

        rig.Retokenizer.Start();                    // rules changed again
        Assert.Single(rig.Jobs);
        rig.RunAll();

        // The slice done under the old rules was done again.
        for (var i = 0; i < afterFirstSlice.Count; i++)
            Assert.NotSame(afterFirstSlice[i], rig.Lines[i]);
    }

    [Fact]
    public void A_cleared_scrollback_ends_the_pass()
    {
        var rig = new Rig(ScrollbackRetokenizer.ChunkSize * 3);
        rig.Retokenizer.Start();
        rig.RunOne();
        rig.Lines.Clear();
        rig.RunAll();
        Assert.False(rig.Retokenizer.IsRunning);

        var empty = new Rig(0);
        empty.Retokenizer.Start();
        Assert.Empty(empty.Jobs);
    }
}
