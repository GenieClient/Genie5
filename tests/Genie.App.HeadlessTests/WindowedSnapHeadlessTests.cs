using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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
/// Public #492 — in windowed mode, a window dragged or resized with the mouse
/// snaps to the workspace edges and to the window beside it, as in Genie 4.
/// Driven through the real title bar and resize grip.
/// </summary>
public class WindowedSnapHeadlessTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "genie_mdisnap_" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private sealed class Rig : IDisposable
    {
        public MainWindowViewModel Vm { get; }
        public Window Main { get; }

        public Rig(string dataDir)
        {
            Vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: dataDir);
            var dock = new DockControl { Layout = Vm.DockLayout, Factory = Vm.DockFactory, InitializeLayout = false };
            ((INotifyPropertyChanged)Vm).PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainWindowViewModel.DockLayout)) dock.Layout = Vm.DockLayout;
            };
            Main = new Window { Width = 1400, Height = 900, Content = dock };
            Main.Show();
            Pump();
            Vm.ToggleWindowedModeCommand.Execute().Subscribe();
            Pump();
            Assert.True(Vm.Display.WindowedMode);

            // Just two windows: Game and Room.
            var f = (GenieDockFactory)Vm.DockFactory!;
            foreach (var id in f.OpenPanelIds().Where(i => i is not ("game-text" or "room")).ToList())
                f.SetToolVisibility(id, false);
            Pump();
        }

        public void Pump()
        {
            for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); Main.UpdateLayout(); }
        }

        public MdiDocumentWindow WindowFor(string id) =>
            Main.GetVisualDescendants().OfType<MdiDocumentWindow>()
                .Single(w => (w.DataContext as IDockable)?.Id == id);

        public IMdiDocument Doc(string id) => (IMdiDocument)WindowFor(id).DataContext!;

        public MdiLayoutPanel Panel => Main.GetVisualDescendants().OfType<MdiLayoutPanel>().First();

        public void Place(string id, double x, double y, double w, double h)
        {
            var d = Doc(id);
            d.MdiState  = MdiWindowState.Normal;
            d.MdiBounds = new DockRect(x, y, w, h);
            Panel.InvalidateArrange();
            Pump();
        }

        public Rect Bounds(string id)
        {
            var b = Doc(id).MdiBounds;
            return new Rect(b.X, b.Y, b.Width, b.Height);
        }

        /// <summary>A point in the main window's coordinates.</summary>
        private Point InMain(Control c, Point local) =>
            c.TranslatePoint(local, Main) ?? throw new InvalidOperationException("not in the window");

        /// <summary>Drag the window by the empty part of its title bar.</summary>
        public void Move(string id, double dx, double dy)
        {
            var w      = WindowFor(id);
            var header = w.GetVisualDescendants().OfType<Control>().First(c => c.Name == "PART_Header");
            var handle = w.GetVisualDescendants().OfType<Control>().First(c => c.Name == "PART_DragHandle");
            var start  = InMain(handle, new Point(handle.Bounds.Width + 20, header.Bounds.Height / 2));
            Drag(start, dx, dy);
        }

        /// <summary>Drag the window's right-edge resize grip.</summary>
        public void ResizeRight(string id, double dx)
        {
            var grip  = WindowFor(id).GetVisualDescendants().OfType<Control>().First(c => c.Name == "PART_ResizeRight");
            var start = InMain(grip, new Point(grip.Bounds.Width / 2, grip.Bounds.Height / 2));
            Drag(start, dx, 0);
        }

        private void Drag(Point start, double dx, double dy)
        {
            Main.MouseDown(start, MouseButton.Left);
            Main.MouseMove(start + new Point(dx / 2, dy / 2));
            Main.MouseMove(start + new Point(dx, dy));
            Main.MouseUp(start + new Point(dx, dy), MouseButton.Left);
            Pump();
        }

        public void Dispose() => Main.Close();
    }

    [AvaloniaFact]
    public void The_windowed_workspace_uses_the_snapping_layout_manager()
    {
        using var rig = new Rig(_dir);
        Assert.Same(GenieMdiLayoutManager.Instance, rig.Panel.LayoutManager);

        // And it stays, even if the classic one is put back.
        rig.Panel.LayoutManager = Dock.Avalonia.Mdi.ClassicMdiLayoutManager.Instance;
        Assert.Same(GenieMdiLayoutManager.Instance, rig.Panel.LayoutManager);
    }

    [AvaloniaFact]
    public void A_window_dragged_near_the_workspace_edge_snaps_to_it()
    {
        using var rig = new Rig(_dir);
        rig.Place("room", 900, 500, 250, 200);
        rig.Place("game-text", 100, 100, 300, 200);

        rig.Move("game-text", -90, -92);   // left at 10, top at 8

        Assert.Equal(new Rect(0, 0, 300, 200), rig.Bounds("game-text"));
    }

    [AvaloniaFact]
    public void A_window_dragged_beside_another_snaps_flush_against_it()
    {
        using var rig = new Rig(_dir);
        rig.Place("room", 700, 100, 250, 300);
        rig.Place("game-text", 300, 200, 300, 200);    // right edge 600

        rig.Move("game-text", 90, 0);                  // right edge 690: 10 px short

        Assert.Equal(new Rect(400, 200, 300, 200), rig.Bounds("game-text"));
    }

    [AvaloniaFact]
    public void A_window_dragged_clear_of_everything_stops_where_it_is_let_go()
    {
        using var rig = new Rig(_dir);
        rig.Place("room", 900, 100, 250, 300);
        rig.Place("game-text", 300, 200, 300, 200);

        rig.Move("game-text", 40, 30);

        Assert.Equal(new Rect(340, 230, 300, 200), rig.Bounds("game-text"));
    }

    [AvaloniaFact]
    public void Resizing_the_right_edge_snaps_it_to_the_neighbour()
    {
        using var rig = new Rig(_dir);
        rig.Place("room", 700, 100, 250, 300);
        rig.Place("game-text", 300, 200, 300, 200);    // right edge 600

        rig.ResizeRight("game-text", 88);              // 688: 12 px short

        Assert.Equal(new Rect(300, 200, 400, 200), rig.Bounds("game-text"));
    }
}
