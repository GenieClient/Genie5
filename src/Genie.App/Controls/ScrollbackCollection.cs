using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Avalonia.Threading;

namespace Genie.App.Controls;

/// <summary>
/// The line list behind a scrolling text window (Game, a stream window, Raw
/// XML, a plugin window), with the one trim they all share.
///
/// <para>An <see cref="ObservableCollection{T}"/> refuses a change made while it
/// is still raising <c>CollectionChanged</c>, and the scroll-hold catch-up trim
/// can be asked for from inside exactly that (the view reports it is back at
/// the bottom while a line is being added). This collection knows when it is
/// notifying, so <see cref="TrimTo"/> defers itself instead of throwing. The
/// Game window used to recognise the case by the exception's message text,
/// which is translated on a localised .NET, and the other three windows had no
/// guard at all (2026-08-31 stability review).</para>
/// </summary>
public sealed class ScrollbackCollection<T> : ObservableCollection<T>
{
    private int  _notifying;
    private bool _trimQueued;

    /// <summary>True while a <c>CollectionChanged</c> is being raised.</summary>
    public bool IsNotifying => _notifying > 0;

    protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        _notifying++;
        try { base.OnCollectionChanged(e); }
        finally { _notifying--; }
    }

    /// <summary>
    /// Drop the oldest items until no more than <paramref name="cap"/> remain.
    /// Called during a change notification, it runs once that change has
    /// finished instead: one queued pass, however many times it is asked.
    /// <paramref name="cap"/> is read when the trim runs, so a cap that moved in
    /// the meantime (the view was held again) is honoured.
    /// </summary>
    public void TrimTo(Func<int> cap)
    {
        if (Count <= cap()) return;

        if (_notifying > 0)
        {
            if (_trimQueued) return;
            _trimQueued = true;
            Dispatcher.UIThread.Post(() =>
            {
                _trimQueued = false;
                TrimTo(cap);
            });
            return;
        }

        while (Count > cap())
            RemoveAt(0);
    }
}
