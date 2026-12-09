using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Genie.App.Controls;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Copy on select, as Genie 4 does it: releasing the mouse after dragging over
/// game text puts the selection on the clipboard. Driven with real pointer
/// input through a control tree mirroring the App.axaml game-text template
/// (ScrollViewer → ItemsControl with <see cref="LineSelection"/> → one
/// SelectableTextBlock per line). Unlike Genie 4 the highlight stays, and a
/// "copied N chars to clipboard" notice is published for a short while.
/// </summary>
public class CopyOnSelectHeadlessTests
{
    private sealed class Switch : ICopyOnSelectSwitch
    {
        public bool CopyOnSelect { get; set; }
    }

    private sealed class Harness : IDisposable
    {
        public GameTextViewModel Vm { get; } = new();
        public ItemsControl Ic  { get; }
        public Window       Win { get; }

        public Harness(object? copySwitch = null)
        {
            for (var i = 0; i < 6; i++) Vm.AddSystemLine($"line {i} of the game text");

            Ic = new ItemsControl
            {
                FontSize     = 13,
                // The headless platform draws no glyphs, so text alone has no
                // area a press can land on. A transparent background gives each
                // line the hit area its drawn text has in the real window.
                ItemTemplate = new FuncDataTemplate<TextLine>((l, _) =>
                    new SelectableTextBlock { Text = l?.Text, Background = Brushes.Transparent }),
            };
            LineSelection.SetEnabled(Ic, true);
            if (copySwitch is not null) LineSelection.SetCopyOnSelectSwitch(Ic, copySwitch);
            Ic.ItemsSource = Vm.Lines;

            Win = new Window
            {
                Width = 400, Height = 300,
                Content = new ScrollViewer { Content = Ic },
            };
            Win.Show();
            Pump();
        }

        public void Pump()
        {
            Win.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Win.UpdateLayout();
        }

        private SelectableTextBlock Block(int line)
        {
            var c = Ic.ContainerFromIndex(line);
            Assert.True(c is not null, $"no container for line {line}");
            return c as SelectableTextBlock
                   ?? c!.GetVisualDescendants().OfType<SelectableTextBlock>().First();
        }

        /// <summary>Window position of the left edge of a line's text.</summary>
        public Point StartOf(int line)
        {
            var b = Block(line);
            return b.TranslatePoint(new Point(0, b.Bounds.Height / 2), Win)!.Value;
        }

        /// <summary>Window position past the right end of a line's text.</summary>
        public Point EndOf(int line)
        {
            var b = Block(line);
            return b.TranslatePoint(new Point(b.Bounds.Width - 1, b.Bounds.Height / 2), Win)!.Value;
        }

        /// <summary>Press, move in two steps (as a hand does), release.</summary>
        public void Drag(Point from, Point to)
        {
            Win.MouseDown(from, MouseButton.Left);
            Win.MouseMove(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2), RawInputModifiers.LeftMouseButton);
            Win.MouseMove(to, RawInputModifiers.LeftMouseButton);
            Win.MouseUp(to, MouseButton.Left);
            Pump();
        }

        public void Click(Point at)
        {
            Win.MouseDown(at, MouseButton.Left);
            Win.MouseUp(at, MouseButton.Left);
            Pump();
        }

        public async Task<string?> ClipboardAsync()
        {
            Pump();   // let the copy started on release finish
            return await Win.Clipboard!.TryGetTextAsync();
        }

        public bool HasHighlight =>
            Ic.GetVisualDescendants().OfType<SelectableTextBlock>()
              .Any(b => b.SelectionStart != b.SelectionEnd);

        public void Dispose()
        {
            try { Win.Close(); } catch { /* teardown */ }
        }
    }

    private const string ThreeLines =
        "line 1 of the game text\nline 2 of the game text\nline 3 of the game text";

    [AvaloniaFact]
    public async Task Releasing_the_mouse_after_a_drag_copies_the_selection()
    {
        using var h = new Harness();
        await h.Win.Clipboard!.SetTextAsync("what was there before");

        h.Drag(h.StartOf(1), h.EndOf(3));

        Assert.Equal(ThreeLines, await h.ClipboardAsync());
    }

    [AvaloniaFact]
    public async Task The_highlight_stays_after_the_copy()
    {
        using var h = new Harness();

        h.Drag(h.StartOf(1), h.EndOf(3));
        await h.ClipboardAsync();

        // Genie 4 cleared the selection on mouse-up; here it stays visible and
        // is still what Ctrl+C and the window menu's Copy act on.
        Assert.True(h.HasHighlight);
        Assert.Equal(ThreeLines, LineSelection.GetSelectedText(h.Ic));
    }

    [AvaloniaFact]
    public async Task A_notice_says_how_much_was_copied()
    {
        using var h = new Harness();
        Assert.Null(LineSelection.GetCopyNotice(h.Ic));

        h.Drag(h.StartOf(1), h.EndOf(3));
        await h.ClipboardAsync();

        Assert.Equal($"copied {ThreeLines.Length} chars to clipboard", LineSelection.GetCopyNotice(h.Ic));
    }

    [AvaloniaFact]
    public async Task The_notice_goes_away_by_itself_and_the_highlight_does_not()
    {
        using var h = new Harness();
        h.Drag(h.StartOf(1), h.EndOf(3));
        await h.ClipboardAsync();
        Assert.NotNull(LineSelection.GetCopyNotice(h.Ic));

        var deadline = DateTime.UtcNow + LineSelection.CopyNoticeDuration + TimeSpan.FromSeconds(3);
        while (LineSelection.GetCopyNotice(h.Ic) is not null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Null(LineSelection.GetCopyNotice(h.Ic));
        Assert.True(h.HasHighlight);
    }

    [AvaloniaFact]
    public async Task A_click_without_a_drag_copies_nothing()
    {
        using var h = new Harness();
        await h.Win.Clipboard!.SetTextAsync("what was there before");

        h.Click(h.StartOf(2));

        Assert.Equal("what was there before", await h.ClipboardAsync());
        Assert.Null(LineSelection.GetCopyNotice(h.Ic));
    }

    [AvaloniaFact]
    public async Task Switched_off_a_drag_still_selects_but_copies_nothing()
    {
        var sw = new Switch { CopyOnSelect = false };
        using var h = new Harness(sw);
        await h.Win.Clipboard!.SetTextAsync("what was there before");

        h.Drag(h.StartOf(1), h.EndOf(3));

        Assert.Equal("what was there before", await h.ClipboardAsync());
        Assert.Null(LineSelection.GetCopyNotice(h.Ic));
        Assert.Equal(ThreeLines, LineSelection.GetSelectedText(h.Ic));   // Ctrl+C still has it
    }

    [AvaloniaFact]
    public async Task The_switch_is_asked_at_each_release()
    {
        var sw = new Switch { CopyOnSelect = false };
        using var h = new Harness(sw);
        await h.Win.Clipboard!.SetTextAsync("what was there before");
        h.Drag(h.StartOf(1), h.EndOf(3));
        Assert.Equal("what was there before", await h.ClipboardAsync());

        sw.CopyOnSelect = true;                 // #config copyonselect on, mid-session
        h.Drag(h.StartOf(4), h.EndOf(4));

        Assert.Equal("line 4 of the game text", await h.ClipboardAsync());
    }

    [AvaloniaFact]
    public async Task A_second_drag_replaces_what_the_first_one_copied()
    {
        using var h = new Harness();
        h.Drag(h.StartOf(1), h.EndOf(3));
        Assert.Equal(ThreeLines, await h.ClipboardAsync());

        h.Drag(h.StartOf(5), h.EndOf(5));

        Assert.Equal("line 5 of the game text", await h.ClipboardAsync());
        Assert.Equal("copied 23 chars to clipboard", LineSelection.GetCopyNotice(h.Ic));
    }
}
