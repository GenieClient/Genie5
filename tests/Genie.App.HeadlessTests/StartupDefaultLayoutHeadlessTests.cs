using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.Docking;
using Genie.App.Settings;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// The layout Genie starts in (public #505).
///
/// <para>Genie 4 opened in its default layout when the main window loaded,
/// before any connection. Genie 5 always built its tabbed layout and applied a
/// default only on connect, so a windowed default came up tabbed until then.
/// The global default layout, when the user has set one, is now applied as
/// Genie starts; its window size and floating windows follow when the window
/// opens.</para>
/// </summary>
public class StartupDefaultLayoutHeadlessTests : IDisposable
{
    private readonly string _dir;
    private string DataDir => Path.Combine(_dir, "data");

    public StartupDefaultLayoutHeadlessTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_startuplayout_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private MainWindowViewModel NewVm() => new(startup: null, dataDirectoryOverride: DataDir);

    private LayoutStore GlobalLayouts() => new(Path.Combine(DataDir, "Layouts"));

    private static GenieDockFactory Factory(MainWindowViewModel vm) => (GenieDockFactory)vm.DockFactory!;

    /// <summary>A session that saves what is on screen as the shared layout
    /// <paramref name="name"/> and makes it the global default.</summary>
    private void SaveGlobalDefault(string name, Action<MainWindowViewModel> arrange)
    {
        var vm = NewVm();
        arrange(vm);
        vm.HandleLayoutCommand($"save global {name}");
        vm.HandleLayoutCommand($"default {name}");
        Assert.Equal(name, vm.Display.GlobalDefaultLayout);
    }

    /// <summary>The window-geometry calls a view-model makes, as the window
    /// would receive them.</summary>
    private static List<(double W, double H, int X, int Y, bool Max)> WatchGeometry(MainWindowViewModel vm)
    {
        var calls = new List<(double, double, int, int, bool)>();
        vm.ApplyWindowGeometry = (w, h, x, y, max) => calls.Add((w, h, x, y, max));
        return calls;
    }

    [AvaloniaFact]
    public void Genie_starts_in_the_global_default_layout()
    {
        SaveGlobalDefault("Hunting", vm =>
        {
            vm.Display.ShowStatusBar = false;
            Factory(vm).SetToolVisibility("room", false);
        });

        var next = NewVm();

        Assert.False(next.Display.ShowStatusBar);
        Assert.False(Factory(next).IsToolVisible("room"));
        Assert.True(Factory(next).IsToolVisible("game-text"));
        Assert.False(next.RoomVisible);                         // the Window menu agrees
    }

    [AvaloniaFact]
    public void A_windowed_default_comes_up_windowed()
    {
        SaveGlobalDefault("Windows", vm =>
        {
            vm.ToggleWindowedModeCommand.Execute().Subscribe();
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.Display.WindowedMode);
        });

        var next = NewVm();

        Assert.True(next.Display.WindowedMode);
        Assert.True(Factory(next).IsToolVisible("game-text"));
    }

    [AvaloniaFact]
    public void Without_a_global_default_Genie_starts_in_the_built_in_layout()
    {
        var vm = NewVm();

        Assert.Equal(LayoutStore.ShippedDefaultLayoutName, vm.Display.GlobalDefaultLayout);
        Assert.False(vm.Display.WindowedMode);
        Assert.True(Factory(vm).IsToolVisible("room"));
        Assert.True(Factory(vm).PendingMapperFloat);            // the first-run floating Mapper
    }

    [AvaloniaFact]
    public void An_empty_global_default_starts_in_the_built_in_layout()
    {
        var first = NewVm();
        first.Display.GlobalDefaultLayout = "";
        first.Display.Save(Path.Combine(DataDir, "Config", "display.json"));

        var next = NewVm();

        Assert.Equal("", next.Display.GlobalDefaultLayout);
        Assert.False(next.Display.WindowedMode);
        Assert.True(Factory(next).IsToolVisible("room"));
    }

    [AvaloniaFact]
    public void A_global_default_whose_file_is_gone_starts_in_the_built_in_layout()
    {
        SaveGlobalDefault("Hunting", vm => Factory(vm).SetToolVisibility("room", false));
        Assert.True(GlobalLayouts().Delete("Hunting"));

        var next = NewVm();

        Assert.True(Factory(next).IsToolVisible("room"));
        var geometry = WatchGeometry(next);
        next.FinishStartupLayout();
        Assert.Empty(geometry);
    }

    [AvaloniaFact]
    public void A_global_default_that_cannot_be_read_starts_in_the_built_in_layout()
    {
        SaveGlobalDefault("Hunting", vm => Factory(vm).SetToolVisibility("room", false));
        var file = Directory.GetFiles(Path.Combine(DataDir, "Layouts"), "Hunting*").Single();
        File.WriteAllText(file, "{ this is not a layout");

        var next = NewVm();

        Assert.True(Factory(next).IsToolVisible("room"));
        Assert.False(next.Display.WindowedMode);
    }

    [AvaloniaFact]
    public void The_window_size_waits_for_the_window_and_is_applied_once()
    {
        SaveGlobalDefault("Hunting", vm =>
            vm.CaptureWindowGeometry = () => (1000, 700, 50, 60, false));

        var next = NewVm();
        var geometry = WatchGeometry(next);                     // the window bridges this as it opens
        Assert.Empty(geometry);

        next.FinishStartupLayout();
        Assert.Equal(new[] { (1000d, 700d, 50, 60, false) }, geometry.ToArray());

        next.FinishStartupLayout();                             // a second call does nothing
        Assert.Single(geometry);
    }

    [AvaloniaFact]
    public void A_layout_applied_before_the_window_opens_takes_over_from_the_startup_one()
    {
        SaveGlobalDefault("Hunting", vm =>
            vm.CaptureWindowGeometry = () => (1000, 700, 50, 60, false));

        var next = NewVm();
        var geometry = WatchGeometry(next);
        // As a command-line connect to a profile with a layout of its own does.
        next.ApplyLayout(new SavedLayout { Name = "Other", VisibleTools = { "game-text" } }, from: null);
        Assert.Empty(geometry);                                 // "Other" records no window size

        next.FinishStartupLayout();

        Assert.Empty(geometry);
    }

    [AvaloniaFact]
    public void A_character_without_a_layout_of_its_own_keeps_the_layout_Genie_started_in()
    {
        SaveGlobalDefault("Windows", vm =>
        {
            vm.ToggleWindowedModeCommand.Execute().Subscribe();
            Dispatcher.UIThread.RunJobs();
        });

        var next = NewVm();
        var profile = next.Profiles.Add("AlphaDR", "h", 1, "acct", "pw", characterName: "Alpha");
        next.ConnectedProfile = profile;
        next.SetProfileLayoutScope(profile);
        next.ApplyDefaultLayoutForConnect(profile);

        Assert.True(next.Display.WindowedMode);
    }

    [AvaloniaFact]
    public void Save_Default_Layout_after_a_start_saves_over_the_layout_Genie_started_in()
    {
        SaveGlobalDefault("Hunting", vm => vm.Display.ShowStatusBar = false);

        var next = NewVm();
        next.Display.ShowStatusBar = true;
        using var confirm = next.ConfirmLayoutOverwrite.RegisterHandler(ctx => ctx.SetOutput(true));
        next.SaveDefaultLayoutCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Hunting", next.Display.GlobalDefaultLayout);
        Assert.Equal(new[] { "Hunting" }, GlobalLayouts().List().Where(n => !GlobalLayouts().IsBuiltIn(n)).ToArray());
        Assert.True(GlobalLayouts().Load("Hunting")!.ShowStatusBar);
    }
}
