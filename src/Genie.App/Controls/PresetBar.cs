using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;
using Genie.App.Highlighting;

namespace Genie.App.Controls;

/// <summary>
/// Colours a <see cref="ProgressBar"/> from a Genie 4 preset (public #406), the
/// way Genie 4 coloured its vitals bars (<c>FormMain.cs</c>:
/// <c>ComponentBarsHealth.ForegroundColor = PresetList["health"].FgColor</c>,
/// <c>BackgroundColor</c> and <c>BorderColor</c> = <c>BgColor</c>):
/// the preset's foreground is the fill, its background the track and border.
/// <code>&lt;ProgressBar ctl:PresetBar.Preset="castbar" … /&gt;</code>
///
/// <para><b>Vitals bars (public #461).</b> For health, mana, stamina, spirit and
/// concentration the preset's background colours the bar's <i>label text</i>
/// instead (<see cref="LabelProperty"/> on the label's TextBlock), so a light
/// fill can carry a dark label. Their track and border come from the bar's own
/// track preset (<c>health.track</c> …, its foreground).</para>
///
/// <para>A colour the preset doesn't set (<c>Default</c>, or no background) is
/// left to the control's own style, so a bar with no track colour shows the
/// normal track and a label with no colour keeps the one its view gives it.
/// Bars and labels repaint live whenever presets change
/// (<see cref="UserHighlights.RulesChanged"/>).</para>
/// </summary>
public static class PresetBar
{
    public static readonly AttachedProperty<string?> PresetProperty =
        AvaloniaProperty.RegisterAttached<ProgressBar, string?>("Preset", typeof(PresetBar));

    public static string? GetPreset(ProgressBar bar) => bar.GetValue(PresetProperty);
    public static void SetPreset(ProgressBar bar, string? value) => bar.SetValue(PresetProperty, value);

    /// <summary>On a bar's label: the vitals preset whose background colours the
    /// text. <code>&lt;TextBlock ctl:PresetBar.Label="health" … /&gt;</code></summary>
    public static readonly AttachedProperty<string?> LabelProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, string?>("Label", typeof(PresetBar));

    public static string? GetLabel(TextBlock label) => label.GetValue(LabelProperty);
    public static void SetLabel(TextBlock label, string? value) => label.SetValue(LabelProperty, value);

    // Bars currently in a visual tree. Only those are held, so a closed panel's
    // bars can be collected.
    private static readonly HashSet<ProgressBar> Live = new();
    // Labels in a visual tree, each with the override now on its Foreground
    // (null = none: the view's own colour shows).
    private static readonly Dictionary<TextBlock, IDisposable?> LiveLabels = new();

    static PresetBar()
    {
        PresetProperty.Changed.AddClassHandler<ProgressBar>(OnPresetChanged);
        LabelProperty.Changed.AddClassHandler<TextBlock>(OnLabelChanged);
        UserHighlights.RulesChanged += OnRulesChanged;
    }

    private static void OnLabelChanged(TextBlock label, AvaloniaPropertyChangedEventArgs e)
    {
        label.AttachedToVisualTree   -= OnLabelAttached;
        label.DetachedFromVisualTree -= OnLabelDetached;
        if (e.NewValue is string { Length: > 0 })
        {
            label.AttachedToVisualTree   += OnLabelAttached;
            label.DetachedFromVisualTree += OnLabelDetached;
            if (label.IsAttachedToVisualTree()) ApplyLabel(label);
        }
        else Release(label);
    }

    private static void OnLabelAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBlock label) ApplyLabel(label);
    }

    private static void OnLabelDetached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBlock label) Release(label);
    }

    private static void Release(TextBlock label)
    {
        if (LiveLabels.Remove(label, out var held)) held?.Dispose();
    }

    /// <summary>Colour <paramref name="label"/> from its preset's background now.
    /// The colour is laid over the view's own Foreground rather than replacing
    /// it, so a preset with no background gives the view's colour back (a theme
    /// resource keeps following the theme).</summary>
    public static void ApplyLabel(TextBlock label)
    {
        Release(label);
        var id    = GetLabel(label);
        var brush = string.IsNullOrEmpty(id) ? null : DefaultHighlights.PresetBackground(id);
        LiveLabels[label] = brush is null
            ? null
            : label.SetValue(TextBlock.ForegroundProperty, brush, Avalonia.Data.BindingPriority.Animation);
    }

    private static void OnPresetChanged(ProgressBar bar, AvaloniaPropertyChangedEventArgs e)
    {
        bar.AttachedToVisualTree   -= OnAttached;
        bar.DetachedFromVisualTree -= OnDetached;
        if (e.NewValue is string { Length: > 0 })
        {
            bar.AttachedToVisualTree   += OnAttached;
            bar.DetachedFromVisualTree += OnDetached;
            if (bar.IsAttachedToVisualTree()) Live.Add(bar);
        }
        else Live.Remove(bar);
        Apply(bar);
    }

    private static void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is not ProgressBar bar) return;
        Live.Add(bar);
        Apply(bar);   // presets may have changed while it was detached
    }

    private static void OnDetached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is ProgressBar bar) Live.Remove(bar);
    }

    private static void OnRulesChanged()
    {
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Post(OnRulesChanged); return; }
        foreach (var bar in Live.ToArray()) Apply(bar);
        foreach (var label in LiveLabels.Keys.ToArray()) ApplyLabel(label);
    }

    /// <summary>Paint <paramref name="bar"/> from its preset now.</summary>
    public static void Apply(ProgressBar bar)
    {
        var id = GetPreset(bar);
        var fill  = string.IsNullOrEmpty(id) ? null : DefaultHighlights.PresetForeground(id);
        // A vitals bar's background is its label colour (#461); its track is
        // the foreground of its own track preset.
        var track = string.IsNullOrEmpty(id) ? null
                  : Genie.Core.VitalsPresets.IsVital(id)
                        ? DefaultHighlights.PresetForeground(Genie.Core.VitalsPresets.TrackOf(id))
                        : DefaultHighlights.PresetBackground(id);

        if (fill is null) bar.ClearValue(TemplatedControl.ForegroundProperty);
        else              bar.Foreground = fill;

        if (track is null)
        {
            bar.ClearValue(TemplatedControl.BackgroundProperty);
            bar.ClearValue(TemplatedControl.BorderBrushProperty);
        }
        else
        {
            bar.Background  = track;
            bar.BorderBrush = track;
        }
    }

    private static bool IsAttachedToVisualTree(this Visual v) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualRoot(v) is not null;
}
