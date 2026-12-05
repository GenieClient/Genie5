using System.Collections.Concurrent;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using ReactiveUI;

namespace Genie.App.ViewModels;

/// <summary>
/// One queue to the UI thread. What is posted runs there in the order it was
/// posted, whichever source it came from.
///
/// <para>An <c>ObserveOn</c> per source gives every source a queue of its own,
/// and a UI thread that is behind empties one before the next: game text,
/// echoes and stream text each stayed in order, but not with each other
/// (public #452).</para>
/// </summary>
public sealed class UiQueue
{
    private readonly IScheduler _ui;
    private readonly ConcurrentQueue<Action> _waiting = new();
    private int _count;     // posted and not yet run

    public UiQueue(IScheduler? ui = null) => _ui = ui ?? RxApp.MainThreadScheduler;

    public void Post(Action run)
    {
        _waiting.Enqueue(run);
        if (Interlocked.Increment(ref _count) == 1) _ui.Schedule(RunNext);
    }

    // One item per turn, as ObserveOn does, so the UI thread can do other work
    // in between. An item that throws does not end the queue: the next is
    // scheduled first, and the exception goes on to whoever ran the turn.
    private void RunNext()
    {
        if (!_waiting.TryDequeue(out var run)) return;
        try { run(); }
        finally
        {
            if (Interlocked.Decrement(ref _count) > 0) _ui.Schedule(RunNext);
        }
    }
}

public static class UiQueueExtensions
{
    /// <summary><paramref name="source"/> on the UI thread, in turn with
    /// everything else that goes through <paramref name="queue"/>. Use it in
    /// place of <c>ObserveOn(RxApp.MainThreadScheduler)</c> for sources whose
    /// lines land in the same window.</summary>
    public static IObservable<T> InTurn<T>(this IObservable<T> source, UiQueue queue) =>
        Observable.Create<T>(observer => source.Subscribe(
            x  => queue.Post(() => observer.OnNext(x)),
            ex => queue.Post(() => observer.OnError(ex)),
            () => queue.Post(observer.OnCompleted)));
}
