using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Genie.App.Controls;
using Genie.App.Docking;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// The Find bar's glue (<see cref="FindInWindow"/>) ties a window's view to the
/// tool's <see cref="FindInWindowModel"/>. The model outlives every view built
/// for it: each <c>#layout load</c>, float or re-dock throws the views away and
/// builds new ones. The glue used to leave its handlers on the model for good,
/// so every discarded find box kept its whole discarded layout, with every line
/// of text in it, in memory. A script that loads a layout each time it starts
/// grew a session by more than 100 MB a time.
///
/// <para>These pin the rule that fixes it, a view listens to its model only
/// while it is in a window, and that the bar still works there.</para>
/// </summary>
public class FindInWindowLifetimeHeadlessTests
{
    private static readonly string[] Lines = { "alpha one", "beta two", "gamma three", "beta four" };

    private static FindInWindowModel NewModel() => new(() => Lines);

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

    private static ScrollViewer NewLinesView() => new()
    {
        Content = new ItemsControl
        {
            ItemsSource  = Lines,
            ItemTemplate = new FuncDataTemplate<string>((s, _) => new SelectableTextBlock { Text = s }),
        },
    };

    private static SelectableTextBlock LineBlock(ScrollViewer sv, int line)
    {
        var items = sv.GetVisualDescendants().OfType<ItemsControl>().First();
        return items.ContainerFromIndex(line)!.GetVisualDescendants().OfType<SelectableTextBlock>().First();
    }

    // ── A discarded view is let go ───────────────────────────────────────────
    // Each helper shows a view and takes it out again in a frame of its own, so
    // no local of the test keeps the view alive for the collector.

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
    public void A_discarded_find_box_is_not_kept_alive_by_its_model()
    {
        var model = NewModel();
        var win   = NewWindow();

        var box = ShowThenDiscard(win, () =>
        {
            var b = new TextBox();
            FindInWindow.SetBoxModel(b, model);
            return b;
        });
        CollectGarbage();

        Assert.False(box.IsAlive);
        GC.KeepAlive(model);
        GC.KeepAlive(win);
    }

    [AvaloniaFact]
    public void A_discarded_text_view_is_not_kept_alive_by_its_model()
    {
        var model = NewModel();
        var win   = NewWindow();

        var view = ShowThenDiscard(win, () =>
        {
            var sv = NewLinesView();
            FindInWindow.SetScrollModel(sv, model);
            return sv;
        });
        CollectGarbage();

        Assert.False(view.IsAlive);
        GC.KeepAlive(model);
        GC.KeepAlive(win);
    }

    [AvaloniaFact]
    public void A_discarded_layout_goes_with_its_find_box()
    {
        // The find box sits deep inside a window's chrome. Held, it holds its
        // parents, and so the whole layout the window was part of.
        var model = NewModel();
        var win   = NewWindow();

        var layout = ShowThenDiscard(win, () =>
        {
            var box = new TextBox();
            FindInWindow.SetBoxModel(box, model);
            var sv = NewLinesView();
            FindInWindow.SetScrollModel(sv, model);
            var chrome = new DockPanel();
            DockPanel.SetDock(box, Avalonia.Controls.Dock.Top);
            chrome.Children.Add(box);
            chrome.Children.Add(sv);
            return new Border { Child = new Border { Child = chrome } };
        });
        CollectGarbage();

        Assert.False(layout.IsAlive);
        GC.KeepAlive(model);
        GC.KeepAlive(win);
    }

    [AvaloniaFact]
    public void A_discarded_text_view_no_longer_answers_a_jump()
    {
        var model = NewModel();
        var win   = NewWindow();
        var old   = NewLinesView();
        FindInWindow.SetScrollModel(old, model);
        win.Content = old;
        Pump(win);
        var oldLine = LineBlock(old, 3);

        win.Content = null;                 // the layout is replaced
        Pump(win);
        model.IsOpen   = true;
        model.FindText = "four";            // line 3, column 5
        Pump(win);

        Assert.Equal(0, oldLine.SelectionStart);
        Assert.Equal(0, oldLine.SelectionEnd);
    }

    // ── The bar still works in a window ──────────────────────────────────────

    [AvaloniaFact]
    public void Opening_the_bar_puts_the_cursor_in_the_find_box()
    {
        var model = NewModel();
        var win   = NewWindow();
        var box   = new TextBox();
        FindInWindow.SetBoxModel(box, model);
        win.Content = box;
        Pump(win);

        model.IsOpen = true;
        Pump(win);

        Assert.True(box.IsFocused);
    }

    [AvaloniaFact]
    public void A_find_box_put_back_in_a_window_works_again()
    {
        // Dock takes a view out of the tree and puts the same one back when a
        // window is moved; the hook has to come back with it.
        var model = NewModel();
        var win   = NewWindow();
        var box   = new TextBox();
        FindInWindow.SetBoxModel(box, model);
        win.Content = box;
        Pump(win);
        win.Content = null;
        Pump(win);
        win.Content = box;
        Pump(win);

        model.IsOpen = true;
        Pump(win);

        Assert.True(box.IsFocused);
    }

    [AvaloniaFact]
    public void A_jump_selects_the_match_in_the_window()
    {
        var model = NewModel();
        var win   = NewWindow();
        var sv    = NewLinesView();
        FindInWindow.SetScrollModel(sv, model);
        win.Content = sv;
        Pump(win);

        model.IsOpen   = true;
        model.FindText = "four";            // line 3, column 5
        Pump(win);

        var line = LineBlock(sv, 3);
        Assert.Equal(5, line.SelectionStart);
        Assert.Equal(9, line.SelectionEnd);
    }

    private static void Press(TextBox box, Key key, KeyModifiers modifiers = KeyModifiers.None) =>
        box.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent  = InputElement.KeyDownEvent,
            Key          = key,
            KeyModifiers = modifiers,
        });

    [AvaloniaFact]
    public void The_keys_in_the_find_box_walk_the_matches_and_close_the_bar()
    {
        var model = NewModel();
        var win   = NewWindow();
        var box   = new TextBox();
        FindInWindow.SetBoxModel(box, model);
        win.Content = box;
        Pump(win);
        model.IsOpen   = true;
        model.FindText = "beta";            // lines 1 and 3
        Assert.Equal("2 of 2", model.Status);

        Press(box, Key.Enter);
        Assert.Equal("1 of 2", model.Status);

        Press(box, Key.Enter, KeyModifiers.Shift);
        Assert.Equal("2 of 2", model.Status);

        Press(box, Key.Escape);
        Assert.False(model.IsOpen);
    }

    [AvaloniaFact]
    public void A_find_box_given_another_model_stops_driving_the_first()
    {
        var first  = NewModel();
        var second = NewModel();
        var win    = NewWindow();
        var box    = new TextBox();
        FindInWindow.SetBoxModel(box, first);
        win.Content = box;
        Pump(win);
        foreach (var m in new[] { first, second })
        {
            m.IsOpen   = true;
            m.FindText = "beta";
        }

        FindInWindow.SetBoxModel(box, second);
        Press(box, Key.Enter);

        Assert.Equal("1 of 2", second.Status);
        Assert.Equal("2 of 2", first.Status);
    }
}
