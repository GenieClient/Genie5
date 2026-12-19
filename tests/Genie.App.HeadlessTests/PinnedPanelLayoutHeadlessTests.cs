using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Genie.App.Docking;
using Genie.App.Settings;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Public #578 — a panel pinned to an edge of the main window (the side tab
/// that slides out over the layout) must survive Save Layout and a restart.
///
/// <para>Pinning moves the panel out of its group into one of the root's four
/// pinned lists, outside the dock tree the layout snapshot walks, so a saved
/// layout used to drop it: every other change came back, the side tabs didn't.
/// Each test saves from one window, goes through the layout's JSON, and loads
/// into a fresh one — the restart the reporter did.</para>
/// </summary>
public class PinnedPanelLayoutHeadlessTests
{
    private sealed class Harness : IDisposable
    {
        public MainWindowViewModel Vm      { get; }
        public GenieDockFactory    Factory { get; }
        public Window              Main    { get; }
        private readonly string _dir;

        public Harness()
        {
            _dir = Path.Combine(Path.GetTempPath(), "genie_pinned_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            Vm      = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
            Factory = (GenieDockFactory)Vm.DockFactory!;
            var dock = new DockControl { Factory = Factory, InitializeLayout = false };
            dock.Bind(DockControl.LayoutProperty,
                new Avalonia.Data.Binding(nameof(MainWindowViewModel.DockLayout)) { Source = Vm });
            Main = new Window { Width = 1200, Height = 800, Content = dock };
            Main.Show();
            Pump();
        }

        public IRootDock Root => (IRootDock)Vm.DockLayout!;

        public void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            Main.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>The live panel with this id, docked or pinned.</summary>
        public IDockable Panel(string id) =>
            Find(Root, id)
            ?? PinnedOn(Root).SelectMany(p => p.Panels).FirstOrDefault(d => d.Id == id)
            ?? throw new InvalidOperationException($"{id} is not in the layout");

        /// <summary>Move the panel's group to <paramref name="side"/> and pin
        /// it there, the way the reporter did: drag it to the right edge, click
        /// pin.</summary>
        public void PinTo(string id, Alignment side)
        {
            var panel = Panel(id);
            ((IToolDock)panel.Owner!).Alignment = side;
            Factory.PinDockable(panel);
            Pump();
        }

        public SavedLayout SaveThroughDisk() =>
            SavedLayout.FromJson(Vm.CaptureCurrentLayout().ToJson())!;

        public void Dispose()
        {
            Main.Close();
            try { Directory.Delete(_dir, recursive: true); } catch { }
        }
    }

    private static IDockable? Find(IDockable node, string id)
    {
        if (node.Id == id && node is not IDock) return node;
        if (node is IDock { VisibleDockables: { } kids })
            foreach (var k in kids)
                if (Find(k, id) is { } hit) return hit;
        return null;
    }

    private static IEnumerable<(Alignment Side, IList<IDockable> Panels)> PinnedOn(IRootDock root)
    {
        if (root.LeftPinnedDockables   is { } l) yield return (Alignment.Left,   l);
        if (root.RightPinnedDockables  is { } r) yield return (Alignment.Right,  r);
        if (root.TopPinnedDockables    is { } t) yield return (Alignment.Top,    t);
        if (root.BottomPinnedDockables is { } b) yield return (Alignment.Bottom, b);
    }

    private static Alignment? SideOf(IRootDock root, string id) =>
        PinnedOn(root).Where(p => p.Panels.Any(d => d.Id == id))
                      .Select(p => (Alignment?)p.Side).FirstOrDefault();

    [AvaloniaFact]
    public void PinnedPanels_AreInTheSavedLayout()
    {
        using var h = new Harness();
        h.PinTo("room", Alignment.Right);

        var saved = h.SaveThroughDisk();

        var room = Assert.Single(saved.PinnedPanels);
        Assert.Equal("room", room.Id);
        Assert.Equal("Right", room.Side);
    }

    [AvaloniaFact]
    public void PinnedPanels_ComeBackOnTheirEdge_AfterARestart()
    {
        SavedLayout saved;
        using (var before = new Harness())
        {
            before.PinTo("room", Alignment.Right);
            before.PinTo("backpack", Alignment.Left);
            saved = before.SaveThroughDisk();
        }

        using var after = new Harness();
        after.Vm.ApplyLayout(saved);
        after.Pump();

        Assert.Equal(Alignment.Right, SideOf(after.Root, "room"));
        Assert.Equal(Alignment.Left,  SideOf(after.Root, "backpack"));
        // Pinned, not also docked: one instance, in one place.
        Assert.Null(Find(after.Root, "room"));
        Assert.Null(Find(after.Root, "backpack"));
    }

    [AvaloniaFact]
    public void ARestoredPinnedPanel_Unpins_IntoAGroupOnItsEdge()
    {
        SavedLayout saved;
        using (var before = new Harness())
        {
            before.PinTo("room", Alignment.Right);
            saved = before.SaveThroughDisk();
        }

        using var after = new Harness();
        after.Vm.ApplyLayout(saved);
        after.Pump();

        var room = after.Panel("room");
        after.Factory.PinDockable(room);   // the pin button again: unpin
        after.Pump();

        Assert.Null(SideOf(after.Root, "room"));
        Assert.Same(room, Find(after.Root, "room"));
        Assert.True(after.Factory.IsToolVisible("room"));
        Assert.Equal(Alignment.Right, Assert.IsAssignableFrom<IToolDock>(room.Owner).Alignment);
    }

    [AvaloniaFact]
    public void TheSlideOutSize_RoundTrips()
    {
        SavedLayout saved;
        using (var before = new Harness())
        {
            before.PinTo("room", Alignment.Right);
            before.Panel("room").SetPinnedBounds(0, 0, 333, 444);
            saved = before.SaveThroughDisk();
        }

        var entry = Assert.Single(saved.PinnedPanels);
        Assert.Equal(333, entry.Width);
        Assert.Equal(444, entry.Height);

        using var after = new Harness();
        after.Vm.ApplyLayout(saved);
        after.Pump();

        after.Panel("room").GetPinnedBounds(out _, out _, out var w, out var hgt);
        Assert.Equal(333, w);
        Assert.Equal(444, hgt);
    }

    [AvaloniaFact]
    public void ALayoutSavedBeforePinnedPanels_LoadsWithNothingPinned()
    {
        string json;
        using (var before = new Harness())
        {
            before.PinTo("room", Alignment.Right);
            json = before.Vm.CaptureCurrentLayout().ToJson();
        }
        // What a 5.0 layout file looks like: no PinnedPanels key at all.
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        Assert.True(node.Remove(nameof(SavedLayout.PinnedPanels)));
        var old = SavedLayout.FromJson(node.ToJsonString())!;
        Assert.Empty(old.PinnedPanels);

        using var after = new Harness();
        after.Vm.ApplyLayout(old);
        after.Pump();

        Assert.Empty(PinnedOn(after.Root).SelectMany(p => p.Panels));
    }

    [AvaloniaFact]
    public void APanelTheTreeAlreadyShows_StaysDocked()
    {
        using var h = new Harness();
        var saved = h.SaveThroughDisk();   // room docked
        saved.PinnedPanels.Add(new PinnedPanelSnapshot { Id = "room", Side = "Right" });

        h.Vm.ApplyLayout(saved);
        h.Pump();

        Assert.Null(SideOf(h.Root, "room"));
        Assert.NotNull(Find(h.Root, "room"));
    }

    [AvaloniaFact]
    public void AnUnknownPinnedId_IsSkipped()
    {
        using var h = new Harness();
        h.PinTo("room", Alignment.Right);
        var saved = h.SaveThroughDisk();
        saved.PinnedPanels.Insert(0, new PinnedPanelSnapshot { Id = "no-such-window", Side = "Left" });

        using var after = new Harness();
        after.Vm.ApplyLayout(saved);
        after.Pump();

        Assert.Equal(Alignment.Right, SideOf(after.Root, "room"));
        Assert.DoesNotContain(PinnedOn(after.Root).SelectMany(p => p.Panels), d => d.Id == "no-such-window");
    }

    // ── The Window menu and a side tab ────────────────────────────────────
    // The menu ticks from IsToolVisible and toggles through SetToolVisibility.
    // A pinned panel used to read as closed, and choosing it docked a second
    // copy of the same panel while the side tab still held the first.

    [AvaloniaFact]
    public void APinnedPanel_IsTickedInTheWindowMenu()
    {
        using var h = new Harness();
        h.PinTo("room", Alignment.Right);
        h.Vm.RefreshVisibilityBools();

        Assert.True(h.Factory.IsToolVisible("room"));
        Assert.True(h.Vm.RoomVisible);
        Assert.Contains("room", h.Factory.OpenPanelIds());
    }

    [AvaloniaFact]
    public void ShowingAPinnedPanel_LeavesItAsASideTab()
    {
        using var h = new Harness();
        h.PinTo("room", Alignment.Right);

        h.Factory.SetToolVisibility("room", true);
        h.Factory.ShowToolFloating("room");
        h.Pump();

        Assert.Equal(Alignment.Right, SideOf(h.Root, "room"));
        Assert.Null(Find(h.Root, "room"));
        Assert.False(h.Factory.IsToolFloating("room"));
    }

    [AvaloniaFact]
    public void ChoosingAPinnedPanelInTheMenu_ClosesIt_AndChoosingItAgainBringsItBackOnItsEdge()
    {
        using var h = new Harness();
        h.PinTo("room", Alignment.Right);
        var room = h.Panel("room");

        h.Vm.ToggleRoomCommand.Execute().Subscribe();   // ticked → close
        h.Pump();

        Assert.Null(SideOf(h.Root, "room"));
        Assert.Null(Find(h.Root, "room"));
        Assert.False(h.Factory.IsToolVisible("room"));
        Assert.False(h.Vm.RoomVisible);

        h.Vm.ToggleRoomCommand.Execute().Subscribe();   // closed → open
        h.Pump();

        Assert.Same(room, Find(h.Root, "room"));
        Assert.Null(SideOf(h.Root, "room"));
        Assert.True(h.Vm.RoomVisible);
        Assert.Equal(Alignment.Right, Assert.IsAssignableFrom<IToolDock>(room.Owner).Alignment);
    }

    [AvaloniaFact]
    public void ALayoutFileWithANamelessPinnedPanel_IsRefused()
    {
        using var h = new Harness();
        var saved = h.SaveThroughDisk();
        saved.PinnedPanels.Add(new PinnedPanelSnapshot { Id = null, Side = "Right" });

        var windows = new HashSet<string>(h.Factory.ToolIds, StringComparer.OrdinalIgnoreCase);
        Assert.Equal("a pinned window has no name", LayoutFile.Problem(saved, windows));
    }
}
