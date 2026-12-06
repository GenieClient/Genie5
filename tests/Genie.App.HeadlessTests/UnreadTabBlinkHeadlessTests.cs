using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Genie.App.Docking;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// The unread-tab flash must not cost a redraw on every frame, and unread tabs
/// must blink together.
///
/// <para>A background tab that receives text flashes its title until the tab is
/// brought to front (<see cref="TabActivity"/>, the <c>unread</c> rules in
/// App.axaml). The flash was a smooth fade: an Opacity animation with keyframes
/// at 0 / 50 / 100 %, repeating for ever. A fade has a new value on every frame,
/// and every new value is a redraw, so one flashing tab kept the whole window
/// rendering at the display's frame rate for as long as the tab stayed unread —
/// which, for a Combat or Inventory tab during a hunt, is the entire session.
/// Where Genie draws in software (a remote desktop, a VM) that is most of a CPU
/// core per window. And because each title ran its own animation from the
/// moment it went unread, two unread tabs were as far out of step as the time
/// between their first lines.</para>
///
/// <para>The flash is now a two-step blink, bright for half a second and dim
/// for half a second, timed by <see cref="UnreadBlink"/>: one timer for the
/// whole program, read off the wall clock. Every flashing title switches in the
/// same callback, twice a second.</para>
///
/// <para>These go through the real path: the production layout and skins, the
/// three App.axaml rules involved, and lines arriving in streams that sit
/// behind another tab. The clock is set by hand, so nothing here depends on how
/// fast the test machine is; one last test lets the real timer run.</para>
/// </summary>
public class UnreadTabBlinkHeadlessTests
{
    private const double Bright = 1.0;
    private const double Dim    = 0.25;

    private sealed class Harness : IDisposable
    {
        /// <summary>A whole second, so "0.6 s later" is in the dim half.</summary>
        private static readonly DateTime Start = new(2026, 11, 23, 20, 0, 0, DateTimeKind.Utc);

        public Window Main { get; }
        private readonly IRootDock _root;
        private readonly string _dir;
        private readonly Func<DateTime> _realClock = UnreadBlink.Now;
        private DateTime _now = Start.AddSeconds(0.1);      // bright half

        public Harness(bool realClock = false)
        {
            Assert.Equal(0, UnreadBlink.BlinkingCount);     // nothing left over from an earlier test
            if (!realClock) UnreadBlink.Now = () => _now;
            InstallProductionTabStyles();
            _dir = Path.Combine(Path.GetTempPath(), "genie_unread_blink_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
            Main = new Window
            {
                Width = 1400, Height = 900,
                Content = new DockControl { Layout = vm.DockLayout, Factory = vm.DockFactory, InitializeLayout = false },
            };
            Main.Show();
            _root = (IRootDock)vm.DockLayout!;
            Pump(); Pump();
        }

        /// <summary>The three App.axaml rules the flash is made of, moved onto
        /// the application the runner gave this test: the tool header template
        /// (which binds the <c>unread</c> class to IsModified), the rule that
        /// hands an unread title to <see cref="UnreadBlink"/>, and the rule that
        /// says what dim looks like. HeadlessApp builds its own Application and
        /// loads none of them.</summary>
        private static void InstallProductionTabStyles()
        {
            var production = new Genie.App.App();
            production.Initialize();
            var current = Application.Current!;
            foreach (var selector in new[]
                     {
                         "ToolControl",
                         "ToolTabStripItem TextBlock.unread",
                         "ToolTabStripItem TextBlock.unread.dim",
                     })
            {
                var style = production.Styles.OfType<Style>().Single(s => s.Selector?.ToString() == selector);
                production.Styles.Remove(style);
                current.Styles.Add(style);
            }
            if (!current.Resources.ContainsKey("Theme.Warning"))
                current.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Genie.App"))
                { Source = new Uri("avares://Genie5/Themes/ThemePalette.axaml") });
        }

        public void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            Main.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>Sets the clock to this many seconds after the start and lets
        /// the blink's timer handler run, as the timer would.</summary>
        public void At(double seconds)
        {
            _now = Start.AddSeconds(seconds);
            UnreadBlink.Tick();
            Pump();
        }

        private static IDockable? Find(IDockable node, string id)
        {
            if (string.Equals(node.Id, id, StringComparison.OrdinalIgnoreCase)) return node;
            if (node is IDock d && d.VisibleDockables is { } kids)
                foreach (var k in kids)
                    if (Find(k, id) is { } f) return f;
            return null;
        }

        /// <summary>A stream tab that sits behind another tab, and its title as
        /// drawn in the tab strip.</summary>
        public (StreamTool tool, TextBlock title) BackgroundTab(string id)
        {
            var tool = (StreamTool)(Find(_root, id) ?? throw new Xunit.Sdk.XunitException($"no '{id}' window"));
            Assert.False(ReferenceEquals((tool.Owner as IDock)?.ActiveDockable, tool),
                $"'{id}' should sit behind another tab in the default layout");
            var title = Main.GetVisualDescendants().OfType<TextBlock>()
                .Single(t => ReferenceEquals(t.DataContext, tool) && t.FindAncestorOfType<ToolTabStripItem>() is not null);
            return (tool, title);
        }

        /// <summary>A line arrives in the stream.</summary>
        public void Line(StreamTool tool, string text)
        {
            tool.Buffer.Add(text);
            Pump();
        }

        /// <summary>The tab-click path.</summary>
        public void BringToFront(StreamTool tool)
        {
            ((IDock)tool.Owner!).ActiveDockable = tool;
            Pump();
        }

        public void Dispose()
        {
            try { Main.Close(); } catch { }
            Pump();
            UnreadBlink.Now = _realClock;
            try { Directory.Delete(_dir, true); } catch { }
        }
    }

    /// <summary>Records every value a title's Opacity changes to, with the step
    /// of the test it happened in.</summary>
    private sealed class OpacityLog
    {
        public readonly List<(int Step, double Value)> Changes = new();
        public int Step;

        public OpacityLog(TextBlock title) =>
            title.PropertyChanged += (_, e) =>
            {
                if (e.Property == Visual.OpacityProperty) Changes.Add((Step, (double)e.NewValue!));
            };
    }

    [AvaloniaFact]
    public void A_line_in_a_background_tab_makes_its_title_blink_bright_then_dim()
    {
        using var h = new Harness();
        var (tool, title) = h.BackgroundTab("thoughts");
        Assert.DoesNotContain("unread", title.Classes);
        Assert.Equal(Bright, title.Opacity);

        h.Line(tool, "a thought arrives");                  // 0.1 s into the second: the bright half

        Assert.True(tool.IsModified);
        Assert.Contains("unread", title.Classes);
        Assert.Equal(Bright, title.Opacity);
        h.At(0.6); Assert.Equal(Dim,    title.Opacity);
        h.At(1.1); Assert.Equal(Bright, title.Opacity);
        h.At(1.6); Assert.Equal(Dim,    title.Opacity);
        h.At(2.1); Assert.Equal(Bright, title.Opacity);
    }

    [AvaloniaFact]
    public void Two_unread_tabs_blink_together_however_far_apart_they_went_unread()
    {
        using var h = new Harness();
        var (thoughts, thoughtsTitle) = h.BackgroundTab("thoughts");
        var (talk,     talkTitle)     = h.BackgroundTab("talk");

        h.Line(thoughts, "first");                          // at 0.1 s
        h.At(0.83);                                         // well into the dim half
        h.Line(talk, "second");                             // goes unread 0.73 s after the other

        // The newcomer joins in step: dim, like the tab already flashing.
        Assert.Equal(Dim, thoughtsTitle.Opacity);
        Assert.Equal(Dim, talkTitle.Opacity);

        foreach (var (seconds, expected) in new[] { (1.05, Bright), (1.55, Dim), (2.05, Bright), (2.55, Dim), (3.05, Bright) })
        {
            h.At(seconds);
            Assert.Equal(expected, thoughtsTitle.Opacity);
            Assert.Equal(expected, talkTitle.Opacity);
        }
    }

    [AvaloniaFact]
    public void Each_title_changes_twice_a_second_and_both_change_in_the_same_callback()
    {
        using var h = new Harness();
        var (thoughts, thoughtsTitle) = h.BackgroundTab("thoughts");
        var (talk,     talkTitle)     = h.BackgroundTab("talk");
        h.Line(thoughts, "first");
        h.At(0.37);
        h.Line(talk, "second");
        var a = new OpacityLog(thoughtsTitle);
        var b = new OpacityLog(talkTitle);

        // Three seconds, with the timer's handler run every 7 ms: far more
        // often than the two times a second it is needed.
        for (int step = 1; 0.37 + step * 0.007 <= 3.37; step++)
        {
            a.Step = b.Step = step;
            h.At(0.37 + step * 0.007);
        }

        // Six switches in three seconds, each to exactly bright or dim.
        Assert.Equal(new[] { Dim, Bright, Dim, Bright, Dim, Bright }, a.Changes.Select(c => c.Value));
        // The other tab did the same thing in the same steps: one redraw for
        // both, not one after the other.
        Assert.Equal(a.Changes, b.Changes);
    }

    [AvaloniaFact]
    public void Bringing_the_tab_to_front_ends_the_flash_at_full_brightness()
    {
        using var h = new Harness();
        var (tool, title) = h.BackgroundTab("thoughts");
        h.Line(tool, "a thought arrives");
        h.At(0.6);
        Assert.Equal(Dim, title.Opacity);                   // viewed while dim

        h.BringToFront(tool);

        Assert.False(tool.IsModified);
        Assert.DoesNotContain("unread", title.Classes);
        Assert.DoesNotContain(UnreadBlink.DimClass, title.Classes);
        Assert.Equal(Bright, title.Opacity);
        var log = new OpacityLog(title);
        h.At(1.1); h.At(1.6); h.At(2.1);
        Assert.Empty(log.Changes);
        Assert.Equal(Bright, title.Opacity);
    }

    [AvaloniaFact]
    public void The_timer_runs_only_while_a_tab_is_flashing()
    {
        using var h = new Harness();
        var (thoughts, _) = h.BackgroundTab("thoughts");
        var (talk,     _) = h.BackgroundTab("talk");
        Assert.False(UnreadBlink.IsRunning);

        h.Line(thoughts, "first");
        Assert.Equal(1, UnreadBlink.BlinkingCount);
        Assert.True(UnreadBlink.IsRunning);

        h.Line(talk, "second");
        Assert.Equal(2, UnreadBlink.BlinkingCount);

        h.BringToFront(thoughts);
        Assert.Equal(1, UnreadBlink.BlinkingCount);
        Assert.True(UnreadBlink.IsRunning);                 // Talk is still unread

        h.BringToFront(talk);
        Assert.Equal(0, UnreadBlink.BlinkingCount);
        Assert.False(UnreadBlink.IsRunning);
    }

    [AvaloniaFact]
    public void Closing_the_window_lets_its_flashing_titles_go()
    {
        using var h = new Harness();
        var (tool, _) = h.BackgroundTab("thoughts");
        h.Line(tool, "a thought arrives");
        Assert.Equal(1, UnreadBlink.BlinkingCount);

        h.Main.Close();
        h.Pump();

        Assert.Equal(0, UnreadBlink.BlinkingCount);
        Assert.False(UnreadBlink.IsRunning);
    }

    /// <summary>
    /// Which half a moment belongs to depends on the clock alone: bright in the
    /// first half of every second, dim in the second half. Two Genie windows
    /// are separate programs that share nothing but the system clock, so this
    /// is what makes their tabs blink together.
    /// </summary>
    [AvaloniaTheory]
    [InlineData(0,   false, 500)]
    [InlineData(1,   false, 499)]
    [InlineData(250, false, 250)]
    [InlineData(499, false, 1)]
    [InlineData(500, true,  500)]
    [InlineData(750, true,  250)]
    [InlineData(999, true,  1)]
    public void The_half_is_read_off_the_wall_clock(int millisecond, bool dim, int msUntilNextSwitch)
    {
        foreach (var second in new[]
                 {
                     new DateTime(2026, 11, 23, 20, 0, 0, DateTimeKind.Utc),
                     new DateTime(2026, 11, 23, 20, 0, 1, DateTimeKind.Utc),
                     new DateTime(2031, 2, 28, 23, 59, 59, DateTimeKind.Utc),
                 })
        {
            var time = second.AddMilliseconds(millisecond);
            Assert.Equal(dim, UnreadBlink.IsDimAt(time));
            Assert.Equal(TimeSpan.FromMilliseconds(msUntilNextSwitch), UnreadBlink.UntilNextSwitch(time));
        }
    }

    /// <summary>
    /// The same thing with nothing set by hand: the real clock and the real
    /// timer, for 2.3 seconds. That is four or five switches; the fade this
    /// replaces changed the title about 140 times in the same span.
    /// </summary>
    [AvaloniaFact]
    public void With_the_real_timer_the_title_switches_about_twice_a_second()
    {
        using var h = new Harness(realClock: true);
        var (tool, title) = h.BackgroundTab("thoughts");
        h.Line(tool, "a thought arrives");
        var log = new OpacityLog(title);

        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < 2.3)
        {
            using var slice = new CancellationTokenSource(25);
            Dispatcher.UIThread.MainLoop(slice.Token);
            h.Pump();
        }

        Assert.InRange(log.Changes.Count, 3, 6);
        Assert.All(log.Changes, c => Assert.True(c.Value is Bright or Dim, $"opacity {c.Value} is neither bright nor dim"));
        // Bright and dim alternate: no value is repeated, none skipped.
        for (int i = 1; i < log.Changes.Count; i++)
            Assert.NotEqual(log.Changes[i - 1].Value, log.Changes[i].Value);
    }
}
