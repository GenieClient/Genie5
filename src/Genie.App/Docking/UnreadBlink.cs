using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Genie.App.Docking;

/// <summary>
/// The one blink every unread tab title shares.
///
/// <para>A background tab that receives text flashes its title until the tab is
/// brought to front (<see cref="TabActivity"/>): bright for half a second, dim
/// for half a second. This class keeps time for it with one timer for the
/// whole program and gives each flashing title the <c>dim</c> class during the
/// dim half. App.axaml decides what bright and dim look like.</para>
///
/// <para>One timer, not an animation per title: every title switches in the
/// same callback, so the tabs blink together and the window is redrawn twice a
/// second however many are flashing. A running animation is ticked on every
/// frame, held value or not.</para>
///
/// <para>The half is read off the system clock (bright in the first half of
/// each second), so separate Genie windows blink together too.</para>
///
/// <para><see cref="EnabledProperty"/> is set by the App.axaml rule for an
/// unread tab title, the way <see cref="BannerChrome"/> is handed its chromes.
/// The timer runs only while a title is flashing. UI thread only.</para>
/// </summary>
public static class UnreadBlink
{
    /// <summary>How long a flashing title stays bright, and then dim.</summary>
    public static readonly TimeSpan HalfPeriod = TimeSpan.FromMilliseconds(500);

    /// <summary>The class a flashing title carries during the dim half.</summary>
    public const string DimClass = "dim";

    /// <summary>Attached marker; App.axaml sets it on an unread tab title. While
    /// it is set and the title is on screen, the title takes part in the blink.</summary>
    public static readonly AttachedProperty<bool> EnabledProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Enabled", typeof(UnreadBlink));

    public static void SetEnabled(Control c, bool value) => c.SetValue(EnabledProperty, value);
    public static bool GetEnabled(Control c) => c.GetValue(EnabledProperty);

    /// <summary>The clock the blink is read off. Tests replace it.</summary>
    internal static Func<DateTime> Now = () => DateTime.UtcNow;

    /// <summary>The timer fires this long after a switch is due, so that it
    /// lands in the new half rather than on its edge.</summary>
    private static readonly TimeSpan Slack = TimeSpan.FromMilliseconds(2);

    private static readonly List<Control> Blinking = new();
    private static DispatcherTimer? _timer;
    private static bool _dim;

    /// <summary>Titles flashing right now.</summary>
    internal static int BlinkingCount => Blinking.Count;

    /// <summary>Whether the timer is running. It should be exactly when
    /// <see cref="BlinkingCount"/> is not zero.</summary>
    internal static bool IsRunning => _timer is { IsEnabled: true };

    static UnreadBlink()
    {
        EnabledProperty.Changed.AddClassHandler<Control>((c, e) =>
        {
            if (e.NewValue is true)
            {
                c.AttachedToVisualTree   += OnAttached;
                c.DetachedFromVisualTree += OnDetached;
                if (c.IsAttachedToVisualTree()) Join(c);
            }
            else
            {
                c.AttachedToVisualTree   -= OnAttached;
                c.DetachedFromVisualTree -= OnDetached;
                Leave(c);
            }
        });
    }

    /// <summary>True in the dim half: the second half of each second.</summary>
    internal static bool IsDimAt(DateTime time) => time.Ticks / HalfPeriod.Ticks % 2 == 1;

    /// <summary>Time left until the blink next switches.</summary>
    internal static TimeSpan UntilNextSwitch(DateTime time) =>
        TimeSpan.FromTicks(HalfPeriod.Ticks - time.Ticks % HalfPeriod.Ticks);

    private static void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is Control c && GetEnabled(c)) Join(c);
    }

    private static void OnDetached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is Control c) Leave(c);
    }

    /// <summary>A closed window keeps its controls: nothing detaches them, so
    /// nothing else would take its titles out of the blink.</summary>
    private static void OnWindowClosed(object? sender, EventArgs e)
    {
        if (sender is not TopLevel closed) return;
        closed.Closed -= OnWindowClosed;
        foreach (var c in Blinking.ToArray())
            if (ReferenceEquals(TopLevel.GetTopLevel(c), closed))
                Leave(c);
    }

    private static void Join(Control c)
    {
        if (Blinking.Contains(c)) return;
        Blinking.Add(c);
        if (TopLevel.GetTopLevel(c) is { } window)
        {
            window.Closed -= OnWindowClosed;    // once per window, however many of its titles flash
            window.Closed += OnWindowClosed;
        }
        Tick();                             // bring the shared half up to date, and arm the timer
        c.Classes.Set(DimClass, _dim);      // the newcomer starts in step with the others
    }

    private static void Leave(Control c)
    {
        if (!Blinking.Remove(c)) return;
        c.Classes.Set(DimClass, false);
        if (Blinking.Count == 0) StopTimer();
    }

    /// <summary>What the timer does: puts every flashing title in the half the
    /// clock says it is, and arms the timer for the next switch. Calling it
    /// more often changes nothing.</summary>
    internal static void Tick()
    {
        var now = Now();
        var dim = IsDimAt(now);
        if (dim != _dim)
        {
            _dim = dim;
            foreach (var c in Blinking.ToArray())
                c.Classes.Set(DimClass, dim);
        }

        if (Blinking.Count == 0)
        {
            StopTimer();
            return;
        }
        _timer ??= CreateTimer();
        _timer.Interval = UntilNextSwitch(now) + Slack;
        if (!_timer.IsEnabled) _timer.Start();
    }

    private static DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer();
        timer.Tick += (_, _) => Tick();
        return timer;
    }

    /// <summary>The timer is made when the first title starts flashing and
    /// dropped when the last one stops, not kept: a timer belongs to the
    /// dispatcher it was made on, and nothing should tick while nothing flashes.</summary>
    private static void StopTimer()
    {
        _timer?.Stop();
        _timer = null;
    }
}
