using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Subjects;
using System.Threading;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// <see cref="UiQueue"/> is the one way to the UI thread for the game text,
/// echoes and stream text shown in the game window (public #452). These tests
/// hold the scheduler back, as a busy UI thread does, and then let it run.
/// </summary>
public class UiQueueTests
{
    /// <summary>Runs nothing until told to.</summary>
    private sealed class HeldScheduler : LocalScheduler
    {
        private readonly Queue<Action> _due = new();

        public override IDisposable Schedule<TState>(TState state, TimeSpan dueTime,
                                                     Func<IScheduler, TState, IDisposable> action)
        {
            _due.Enqueue(() => action(this, state));
            return Disposable.Empty;
        }

        /// <summary>Runs what is due, and what that schedules. Returns what was thrown.</summary>
        public List<Exception> RunAll()
        {
            var thrown = new List<Exception>();
            while (_due.Count > 0)
            {
                try { _due.Dequeue()(); }
                catch (Exception ex) { thrown.Add(ex); }
            }
            return thrown;
        }
    }

    [Fact]
    public void Sources_that_share_a_queue_arrive_in_the_order_they_were_raised()
    {
        var ui    = new HeldScheduler();
        var queue = new UiQueue(ui);
        var text  = new Subject<string>();
        var echo  = new Subject<string>();
        var seen  = new List<string>();
        text.InTurn(queue).Subscribe(seen.Add);
        echo.InTurn(queue).Subscribe(seen.Add);

        echo.OnNext("command 1");
        text.OnNext("reply 1a");
        text.OnNext("reply 1b");
        text.OnNext("reply 1c");
        echo.OnNext("command 2");
        text.OnNext("reply 2");

        Assert.Empty(seen);                     // nothing before the UI thread's turn
        Assert.Empty(ui.RunAll());
        Assert.Equal(new[] { "command 1", "reply 1a", "reply 1b", "reply 1c", "command 2", "reply 2" }, seen);
    }

    [Fact]
    public void A_handler_that_throws_ends_its_own_source_and_no_other()
    {
        var ui     = new HeldScheduler();
        var queue  = new UiQueue(ui);
        var broken = new Subject<string>();
        var sound  = new Subject<string>();
        var calls  = 0;
        var seen   = new List<string>();
        broken.InTurn(queue).Subscribe(_ => { calls++; throw new InvalidOperationException("handler"); });
        sound.InTurn(queue).Subscribe(seen.Add);

        broken.OnNext("a");
        sound.OnNext("one");
        broken.OnNext("b");
        sound.OnNext("two");
        var thrown = ui.RunAll();

        Assert.Equal("handler", Assert.Single(thrown).Message);   // it reaches whoever ran the turn
        Assert.Equal(1, calls);                                   // that source is finished
        Assert.Equal(new[] { "one", "two" }, seen);               // the queue is not
    }

    [Fact]
    public void Something_posted_from_inside_an_item_runs_after_it()
    {
        var queue = new UiQueue(Scheduler.Immediate);
        var seen  = new List<string>();

        queue.Post(() =>
        {
            seen.Add("first begins");
            queue.Post(() => seen.Add("second"));
            seen.Add("first ends");
        });

        Assert.Equal(new[] { "first begins", "first ends", "second" }, seen);
    }

    [Fact]
    public void Posts_from_several_threads_all_run_and_each_threads_stay_in_order()
    {
        const int threads = 4, each = 2000;
        using var ui   = new EventLoopScheduler();
        var queue      = new UiQueue(ui);
        var seen       = new List<(int Thread, int Item)>();
        using var done = new CountdownEvent(threads * each);

        var workers = Enumerable.Range(0, threads).Select(t => new Thread(() =>
        {
            for (int i = 0; i < each; i++)
            {
                var item = (t, i);
                queue.Post(() => { seen.Add(item); done.Signal(); });   // seen: the queue's thread only
            }
        })).ToList();
        workers.ForEach(w => w.Start());
        workers.ForEach(w => w.Join());

        Assert.True(done.Wait(TimeSpan.FromSeconds(30)));
        Assert.Equal(threads * each, seen.Count);
        for (int t = 0; t < threads; t++)
            Assert.Equal(Enumerable.Range(0, each), seen.Where(s => s.Thread == t).Select(s => s.Item));
    }
}
