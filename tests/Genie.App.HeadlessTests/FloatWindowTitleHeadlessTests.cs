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
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// A floating window is titled after what it holds and whose it is
/// ("Room — Name-account"). Dock shows a float under a copy of the main
/// window's title, taken when the float opens and never brought up to date, so
/// a float could say "Disconnected" beside a main window that said Connected.
/// </summary>
public class FloatWindowTitleHeadlessTests
{
    [Theory]
    [InlineData(new[] { "Mapper" }, "Tester-acct", "Mapper — Tester-acct")]
    [InlineData(new[] { "Room", "Inventory" }, "Tester-acct", "Room, Inventory — Tester-acct")]
    [InlineData(new[] { "Mapper" }, "", "Mapper — Genie 5")]
    public void The_title_names_what_the_window_holds_and_whose_it_is(string[] holds, string who, string expected)
        => Assert.Equal(expected, GenieDockFactory.FloatTitle(holds, who));

    private sealed class Harness : IDisposable
    {
        public MainWindowViewModel Vm      { get; }
        public GenieDockFactory    Factory { get; }
        public Window              Main    { get; }
        public IRootDock           Root    { get; }
        public string              Dir     { get; }

        public Harness()
        {
            Dir = Path.Combine(Path.GetTempPath(), "genie_float_title_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(Dir, "Config"));
            Vm      = new MainWindowViewModel(startup: null, dataDirectoryOverride: Dir);
            Factory = (GenieDockFactory)Vm.DockFactory!;
            Main    = new Window
            {
                Width = 1400, Height = 900, Title = "Genie 5 — Disconnected",
                Content = new DockControl { Layout = Vm.DockLayout, Factory = Factory, InitializeLayout = false },
            };
            Main.Show();
            Root = (IRootDock)Vm.DockLayout!;
            Pump(); Pump();
        }

        public void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            Main.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }

        private IEnumerable<IDockWindow> Floats => Root.Windows ?? new List<IDockWindow>();

        public IDockable Tool(string id)
        {
            if (FindIn(Root, id) is { } docked) return docked;
            foreach (var w in Floats)
                if (w.Layout is { } layout && FindIn(layout, id) is { } floating) return floating;
            throw new Xunit.Sdk.XunitException($"no dockable '{id}'");
        }

        private static IDockable? FindIn(IDockable node, string id)
        {
            if (string.Equals(node.Id, id, StringComparison.OrdinalIgnoreCase)) return node;
            if (node is IDock d && d.VisibleDockables is { } kids)
                foreach (var k in kids)
                    if (FindIn(k, id) is { } f) return f;
            return null;
        }

        /// <summary>Float a docked window and return the window it floats in.</summary>
        public GenieHostWindow Float(string id)
        {
            Factory.FloatDockable(Tool(id));
            Pump(); Pump();
            var holder = Floats.First(w => w.Layout is { } layout && FindIn(layout, id) is not null);
            return Assert.IsType<GenieHostWindow>(holder.Host);
        }

        public void Dispose()
        {
            foreach (var w in Floats.ToList())
                if (w.Host is Window host) { try { host.Close(); } catch { /* teardown */ } }
            try { Main.Close(); } catch { /* teardown */ }
            try { Directory.Delete(Dir, recursive: true); } catch { /* best effort */ }
        }
    }

    [AvaloniaFact]
    public void A_floated_window_is_titled_after_what_it_holds_and_keeps_that_title()
    {
        using var h = new Harness();
        var what = h.Tool("room").Title;
        var host = h.Float("room");

        // No saved profile and no connection: nobody to name.
        Assert.Equal($"{what} — Genie 5", host.Title);

        // Dock puts the main window's title on a float when it shows it. It does not stick.
        host.Title = h.Main.Title;
        h.Pump();
        Assert.Equal($"{what} — Genie 5", host.Title);
    }

    [AvaloniaFact]
    public void A_floated_window_follows_who_the_main_title_names()
    {
        using var h = new Harness();
        var what = h.Tool("room").Title;
        var host = h.Float("room");
        Assert.Equal($"{what} — Genie 5", host.Title);

        // The only saved profile is who the main title names; the float follows.
        h.Vm.Profiles.Add("TesterDR", "eaccess.play.net", 7900, "acct", "", characterName: "Tester");
        h.Vm.SaveProfiles();
        h.Pump();
        Assert.EndsWith("— Disconnected — Tester-acct", h.Vm.WindowTitle);
        Assert.Equal($"{what} — Tester-acct", host.Title);
    }

    [AvaloniaFact]
    public void A_tab_group_floated_whole_names_every_window_in_it()
    {
        using var h = new Harness();
        var group = (IDock)h.Tool("talk").Owner!;
        var names = group.VisibleDockables!.Select(d => d.Title).ToArray();
        Assert.True(names.Length > 1, "the Talk window should share its tab group: " + string.Join(", ", names));
        h.Factory.FloatDockable(group);
        h.Pump(); h.Pump();
        var holder = (h.Root.Windows ?? new List<IDockWindow>()).First(w => w.Layout is not null);
        var host = Assert.IsType<GenieHostWindow>(holder.Host);
        Assert.Equal(string.Join(", ", names) + " — Genie 5", host.Title);
    }

    [AvaloniaFact]
    public void Two_windows_floated_apart_each_have_their_own_title()
    {
        using var h = new Harness();
        var room      = h.Float("room");
        var inventory = h.Float("backpack");
        Assert.NotSame(room, inventory);
        Assert.Equal($"{h.Tool("room").Title} — Genie 5", room.Title);
        Assert.Equal($"{h.Tool("backpack").Title} — Genie 5", inventory.Title);
    }
}
