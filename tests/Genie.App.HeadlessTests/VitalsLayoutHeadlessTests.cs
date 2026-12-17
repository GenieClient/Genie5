using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Core;
using Genie.App.Docking;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Public #462 — shrinking the Vitals window made the bars cover their labels.
/// The theme gives a ProgressBar a 200 px minimum width, so in a narrow window
/// the bar was wider than its cell, and a stretched control wider than its cell
/// is centred on it: the bar slid left over Health / Mana / … These tests render
/// the production VitalsTool template at several widths: every label is whole
/// and left of its bar, and only the bars get shorter.
/// </summary>
public class VitalsLayoutHeadlessTests
{
    private static Genie.App.App? _app;

    private static void EnsureProductionTemplates()
    {
        _app ??= Build();
        static Genie.App.App Build() { var a = new Genie.App.App(); a.Initialize(); return a; }
        var cur = Application.Current!;
        if (!cur.DataTemplates.OfType<Avalonia.Markup.Xaml.Templates.DataTemplate>().Any(t => t.DataType == typeof(VitalsTool)))
            foreach (var t in _app.DataTemplates) cur.DataTemplates.Add(t);
        if (!cur.Resources.ContainsKey("Theme.PanelBg"))
            cur.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Genie.App"))
            {
                Source = new Uri("avares://Genie5/Themes/ThemePalette.axaml")
            });
    }

    private static readonly string[] Labels = { "Health", "Mana", "Spirit", "Stamina", "Conc" };

    private sealed record Row(TextBlock Label, ProgressBar Bar, Rect LabelBox, Rect BarBox);

    private static Row[] Render(double width, out Window window)
    {
        EnsureProductionTemplates();
        var vm = new VitalsViewModel();
        window = new Window
        {
            Width = width, Height = 300,
            Content = new ContentControl { Content = new VitalsTool(vm) },
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var w = window;
        var blocks = window.GetVisualDescendants().OfType<TextBlock>().ToList();
        var bars   = window.GetVisualDescendants().OfType<ProgressBar>().ToList();
        Assert.Equal(5, bars.Count);
        return Labels.Select((text, i) =>
        {
            var label = blocks.First(b => b.Text == text);
            var bar   = bars[i];
            return new Row(label, bar, BoxIn(label, w), BoxIn(bar, w));
        }).ToArray();
    }

    private static Rect BoxIn(Visual v, Visual root)
    {
        var at = v.TranslatePoint(new Point(0, 0), root) ?? throw new InvalidOperationException("not in the window");
        return new Rect(at, v.Bounds.Size);
    }

    [AvaloniaTheory]
    [InlineData(120)]
    [InlineData(180)]
    [InlineData(260)]
    [InlineData(500)]
    public void Each_label_is_whole_and_its_bar_starts_to_its_right(double width)
    {
        var rows = Render(width, out var window);
        try
        {
            foreach (var r in rows)
            {
                // Whole: arranged at the width it asked for.
                Assert.True(r.LabelBox.Width >= r.Label.DesiredSize.Width - r.Label.Margin.Right - 0.5,
                    $"{r.Label.Text} clipped at {width}: {r.LabelBox.Width} < {r.Label.DesiredSize.Width}");
                // Not covered: the bar begins after the label and a gap.
                Assert.True(r.BarBox.Left >= r.LabelBox.Right + 4,
                    $"{r.Label.Text} bar at {r.BarBox.Left} overlaps its label ending at {r.LabelBox.Right} (width {width})");
                // And it stays inside the window.
                Assert.True(r.BarBox.Right <= width + 0.5, $"{r.Label.Text} bar runs past the window at {width}");
            }
            // The bars line up in one column.
            Assert.Single(rows.Select(r => Math.Round(r.BarBox.Left)).Distinct());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Only_the_bars_get_shorter_in_a_narrower_window()
    {
        var wide   = Render(500, out var w1); w1.Close();
        var narrow = Render(140, out var w2); w2.Close();

        for (int i = 0; i < wide.Length; i++)
        {
            Assert.Equal(wide[i].LabelBox.Width, narrow[i].LabelBox.Width, 1);
            Assert.Equal(wide[i].BarBox.Left,    narrow[i].BarBox.Left,    1);
            Assert.True(narrow[i].BarBox.Width < wide[i].BarBox.Width,
                $"{wide[i].Label.Text} bar did not shrink: {narrow[i].BarBox.Width} vs {wide[i].BarBox.Width}");
        }
    }
    [AvaloniaFact]
    public void In_windowed_mode_the_bars_still_fill_the_window()
    {
        // The MDI host measures its content with an unbounded width (see the
        // Room template). With no minimum width a bar must still be arranged
        // across the window, not shrink to nothing.
        EnsureProductionTemplates();
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "genie_vitalsmdi_" + Guid.NewGuid().ToString("N"))).FullName;
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: dir);
        var dock = new DockControl { Layout = vm.DockLayout, Factory = vm.DockFactory, InitializeLayout = false };
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.DockLayout)) dock.Layout = vm.DockLayout;
        };
        var main = new Window { Width = 1200, Height = 800, Content = dock };
        main.Show();
        void Pump() { for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); main.UpdateLayout(); } }
        try
        {
            Pump();
            ((GenieDockFactory)vm.DockFactory!).SetToolVisibility("vitals", true);
            vm.ToggleWindowedModeCommand.Execute().Subscribe();
            Pump();
            Assert.True(vm.Display.WindowedMode);

            var window = main.GetVisualDescendants().OfType<MdiDocumentWindow>()
                .Single(w => (w.DataContext as IDockable)?.Id == "vitals");
            var bars = window.GetVisualDescendants().OfType<ProgressBar>().ToList();
            Assert.Equal(5, bars.Count);
            var label = window.GetVisualDescendants().OfType<TextBlock>().First(b => b.Text == "Stamina");
            foreach (var bar in bars)
            {
                Assert.True(bar.Bounds.Width > 40, $"bar is {bar.Bounds.Width} wide in a {window.Bounds.Width} px window");
                var left = bar.TranslatePoint(new Point(0, 0), window)!.Value.X;
                Assert.True(left >= label.TranslatePoint(new Point(label.Bounds.Width, 0), window)!.Value.X + 4);
                Assert.True(left + bar.Bounds.Width <= window.Bounds.Width + 0.5);
            }
        }
        finally
        {
            main.Close();
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
