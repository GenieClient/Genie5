using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Dock.Avalonia.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm.Controls;
using Genie.App.Controls;
using Genie.App.Docking;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// The UI half of the resource-leak pass (public #588): the shared scroll-hold
/// trim, and views that listen to a long-lived model only while they are in a
/// window. The lifetime tests follow <see cref="FindInWindowLifetimeHeadlessTests"/>:
/// build the view, take it out, force a collection, and the view must be gone.
/// </summary>
public class ResourceLeaks588HeadlessTests
{
    private static Window NewWindow()
    {
        var win = new Window { Width = 400, Height = 300 };
        win.Show();
        Pump(win);
        return win;
    }

    private static void Pump(Window win)
    {
        for (var i = 0; i < 3; i++)
        {
            win.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static void CollectGarbage()
    {
        for (var i = 0; i < 3; i++)
        {
            // A removed control stays referenced by the renderer until the
            // next frame is drawn, so draw one before asking the collector.
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        GC.Collect();
    }

    private static TextLine Line(int i) => new($"line {i}", StreamColor.Main);

    // ── 2. the scroll-hold trim, asked for during a change ───────────────────

    [AvaloniaFact]
    public void A_trim_asked_for_during_a_change_runs_after_it_instead_of_throwing()
    {
        var lines = new ScrollbackCollection<TextLine>();
        for (var i = 0; i < 10; i++) lines.Add(Line(i));

        // Two listeners, as in the app (the ItemsControl and the auto-scroll):
        // that is when the collection refuses a change made inside the event.
        lines.CollectionChanged += (_, _) => { };
        var asked = 0;
        lines.CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Add) return;
            asked++;
            lines.TrimTo(() => 5);      // the view reports "back at the bottom"
            lines.TrimTo(() => 5);      // asked twice: still one queued pass
        };

        var ex = Record.Exception(() => lines.Add(Line(10)));

        Assert.Null(ex);
        Assert.Equal(1, asked);
        Assert.Equal(11, lines.Count);  // not yet: the change was still in flight
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(5, lines.Count);
        Assert.Equal("line 6", lines[0].Text);
    }

    [AvaloniaFact]
    public void A_trim_outside_a_change_runs_at_once_and_reads_the_cap_each_time()
    {
        var lines = new ScrollbackCollection<TextLine>();
        for (var i = 0; i < 10; i++) lines.Add(Line(i));

        lines.TrimTo(() => 20);
        Assert.Equal(10, lines.Count);
        lines.TrimTo(() => 4);
        Assert.Equal(4, lines.Count);
        Assert.False(lines.IsNotifying);
    }

    [AvaloniaTheory]
    [InlineData("stream")]
    [InlineData("rawxml")]
    [InlineData("plugin")]
    public void A_view_released_inside_a_change_does_not_throw_in_any_text_window(string kind)
    {
        // The three windows that had no guard at all. Each is filled past its
        // cap while held, then released from inside a change notification.
        IScrollHoldSink sink;
        ObservableCollection<TextLine> lines;
        Action<string> add;
        switch (kind)
        {
            case "stream":
            {
                var vm = new StreamBuffer("thoughts");
                (sink, lines, add) = (vm, vm.Lines, t => vm.Add(t));
                break;
            }
            case "rawxml":
            {
                var vm = new RawXmlViewModel();
                (sink, lines, add) = (vm, vm.Lines, t => vm.Lines.Add(new TextLine(t, StreamColor.Main)));
                break;
            }
            default:
            {
                var vm = new PluginWindowViewModel("Probe");
                (sink, lines, add) = (vm, vm.Lines, t => vm.AppendLine(t));
                break;
            }
        }

        lines.CollectionChanged += (_, _) => { };
        var release = false;
        lines.CollectionChanged += (_, e) =>
        {
            if (release && e.Action == NotifyCollectionChangedAction.Add) sink.ViewHeld = false;
        };

        sink.ViewHeld = true;
        for (var i = 0; i < 6000; i++) add($"line {i}");
        var held = lines.Count;

        release = true;
        var ex = Record.Exception(() => add("the line that releases the hold"));
        Assert.Null(ex);

        Dispatcher.UIThread.RunJobs();
        Assert.True(lines.Count <= held, $"{kind}: {lines.Count} lines after the release, {held} before");
    }

    // ── 4. views listen only while they are in a window ──────────────────────

    private static ScrollViewer NewLinesView(ObservableCollection<TextLine> lines, IScrollHoldSink? sink = null)
    {
        var sv = new ScrollViewer
        {
            Width = 300, Height = 200,
            Content = new ItemsControl
            {
                ItemsSource  = lines,
                ItemTemplate = new FuncDataTemplate<TextLine>((l, _) =>
                    new Border { Height = 20, Child = new TextBlock { Text = l?.Text } }),
            },
        };
        AutoScrollBehavior.SetItemsSource(sv, lines);
        if (sink is not null) AutoScrollBehavior.SetTrimHoldSink(sv, sink);
        return sv;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ShowThenDiscard(Window win, Func<Control> build)
    {
        var view = build();
        win.Content = view;
        Pump(win);
        win.Content = null;          // what a layout load does to the old view
        Pump(win);
        return new WeakReference(view);
    }

    [AvaloniaFact]
    public void A_discarded_text_view_is_not_kept_alive_by_its_line_buffer()
    {
        var lines = new ObservableCollection<TextLine>();   // lives on, as the view-model does
        for (var i = 0; i < 30; i++) lines.Add(Line(i));
        var win = NewWindow();

        var view = ShowThenDiscard(win, () => NewLinesView(lines));
        lines.Add(Line(99));         // the buffer keeps filling after the panel is gone
        CollectGarbage();

        Assert.False(view.IsAlive);
        GC.KeepAlive(lines);
    }

    [AvaloniaFact]
    public void A_text_view_listens_only_while_shown_and_catches_up_when_shown_again()
    {
        var lines = new ObservableCollection<TextLine>();
        for (var i = 0; i < 30; i++) lines.Add(Line(i));
        var win = NewWindow();
        var sv  = NewLinesView(lines);
        var state = (AutoScrollState)sv.Tag!;

        Assert.False(state.IsListening);     // built, not shown yet
        win.Content = sv;
        Pump(win);
        Assert.True(state.IsListening);
        Assert.True(sv.Offset.Y > 0);        // followed to the newest line

        win.Content = null;
        Pump(win);
        Assert.False(state.IsListening);
        for (var i = 0; i < 30; i++) lines.Add(Line(100 + i));

        win.Content = sv;
        Pump(win);
        Assert.True(state.IsListening);
        var max = sv.Extent.Height - sv.Viewport.Height;
        Assert.True(sv.Offset.Y >= max - 1, $"offset {sv.Offset.Y}, end {max}");
    }

    [AvaloniaFact]
    public void A_burst_of_lines_queues_one_scroll()
    {
        var lines = new ObservableCollection<TextLine>();
        for (var i = 0; i < 30; i++) lines.Add(Line(i));
        var win = NewWindow();
        var sv  = NewLinesView(lines);
        win.Content = sv;
        Pump(win);

        var scrolls = 0;
        sv.ScrollChanged += (_, e) => { if (e.OffsetDelta.Y != 0) scrolls++; };
        for (var i = 0; i < 40; i++) lines.Add(Line(100 + i));
        Pump(win);

        var max = sv.Extent.Height - sv.Viewport.Height;
        Assert.True(sv.Offset.Y >= max - 1, $"offset {sv.Offset.Y}, end {max}");
        Assert.True(scrolls <= 3, $"{scrolls} offset moves for one burst of 40 lines");
    }

    private sealed class Sink : IScrollHoldSink
    {
        public bool ViewHeld { get; set; }
    }

    [AvaloniaFact]
    public void A_swapped_out_buffer_is_no_longer_held()
    {
        var lines = new ObservableCollection<TextLine>();
        for (var i = 0; i < 30; i++) lines.Add(Line(i));
        var first  = new Sink();
        var second = new Sink();
        var win = NewWindow();
        var sv  = NewLinesView(lines, first);
        win.Content = sv;
        Pump(win);

        AutoScrollBehavior.SetPaused(sv, true);
        Assert.True(first.ViewHeld);

        AutoScrollBehavior.SetTrimHoldSink(sv, second);
        Assert.False(first.ViewHeld);        // it used to stay held for good
        Assert.True(second.ViewHeld);
    }

    [AvaloniaFact]
    public void A_discarded_frame_is_not_kept_alive_by_its_dock()
    {
        // The dock model outlives every frame built over it.
        var dock = new ToolDock { VisibleDockables = new ObservableCollection<IDockable>() };
        dock.VisibleDockables.Add(new Tool { Id = "probe", Title = "Probe" });
        var win = NewWindow();

        var frame = ShowThenDiscard(win, () =>
        {
            var chrome = new ToolChromeControl { DataContext = dock };
            DockedTitleBar.SetEnabled(chrome, true);
            return chrome;
        });
        dock.VisibleDockables.Add(new Tool { Id = "probe2", Title = "Probe 2" });
        CollectGarbage();

        Assert.False(frame.IsAlive);
        GC.KeepAlive(dock);
    }
}
