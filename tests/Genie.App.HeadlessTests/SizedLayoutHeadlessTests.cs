using System;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.Settings;
using Genie.App.ViewModels;
using Genie.Core.Profiles;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Public #493 — sized layouts, as in Genie 4. Layout ▸ Save Sized Default
/// Layout saves the arrangement as the default for the main window's current
/// size ("Default 1920x1017"); that layout then loads by itself at startup, on
/// connect and on maximise when the window is that size, and #layout load
/// tries a layout's sized version first.
/// </summary>
public class SizedLayoutHeadlessTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "genie_sized_" + Guid.NewGuid().ToString("N"))).FullName;
    private string DataDir => Path.Combine(_dir, "data");

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    /// <summary>A window of <paramref name="w"/> by <paramref name="h"/>, as the
    /// view reports it.</summary>
    private MainWindowViewModel NewVm(int w = 1920, int h = 1017)
    {
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: DataDir);
        Resize(vm, w, h);
        return vm;
    }

    private static void Resize(MainWindowViewModel vm, double w, double h, bool maximized = false)
        => vm.CaptureWindowGeometry = () => (w, h, 10, 10, maximized);

    private static ConnectionProfile Connect(MainWindowViewModel vm, string name = "Alpha")
    {
        var profile = vm.Profiles.Add(name + "DR", "h", 1, "acct", "pw", characterName: name);
        vm.ConnectedProfile = profile;
        vm.SetProfileLayoutScope(profile);
        return profile;
    }

    private static string LastLine(MainWindowViewModel vm) => vm.GameText.Lines.Last().Text;

    private LayoutStore GlobalLayouts() => new(Path.Combine(DataDir, "Layouts"));

    private static LayoutStore OwnLayouts(MainWindowViewModel vm, ConnectionProfile profile)
        => new(Path.Combine(vm.GetProfileConfigDir(profile), "Layouts"));

    // ── Names ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Default", 1920, 1017, "Default 1920x1017")]
    [InlineData("Hunting Camp", 1366, 728, "Hunting Camp 1366x728")]
    [InlineData("Default 1920x1017", 2560, 1377, "Default 2560x1377")]
    public void The_size_goes_after_the_layouts_name(string baseName, int w, int h, string expected)
        => Assert.Equal(expected, SizedLayoutNames.Name(baseName, w, h));

    [Theory]
    [InlineData("Default 1920x1017", "Default", true)]
    [InlineData("Hunting Camp 800x600", "Hunting Camp", true)]
    [InlineData("Default", "Default", false)]
    [InlineData("1920x1017", "1920x1017", false)]
    [InlineData("Room2x3", "Room2x3", false)]
    public void A_sized_name_gives_back_its_plain_name(string name, string baseName, bool sized)
    {
        Assert.Equal(baseName, SizedLayoutNames.BaseName(name));
        Assert.Equal(sized, SizedLayoutNames.IsSized(name));
    }

    // ── Saving ──────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void With_no_profile_it_saves_the_global_default_for_this_size_and_leaves_the_default_alone()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("savedefault global");
        var plainDefault = vm.Display.GlobalDefaultLayout;

        vm.HandleLayoutCommand("savesized");

        Assert.Equal($"{plainDefault} 1920x1017", Assert.Single(GlobalLayouts().List(), n => SizedLayoutNames.IsSized(n)));
        Assert.Equal(plainDefault, vm.Display.GlobalDefaultLayout);
        Assert.Equal($"[layout] saved '{plainDefault} 1920x1017' for all characters. It loads by itself when Genie's window is 1920x1017.",
            LastLine(vm));
    }

    [AvaloniaFact]
    public void With_no_default_at_all_it_is_named_after_Default()
    {
        var vm = NewVm(1366, 728);
        vm.Display.GlobalDefaultLayout = "";
        vm.SaveSizedDefaultLayoutForAllCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Default 1366x728", GlobalLayouts().List());
    }

    [AvaloniaFact]
    public void For_a_character_it_goes_to_the_profile_under_its_own_defaults_name()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save profile Hunting");
        vm.HandleLayoutCommand("default Hunting");

        vm.SaveSizedDefaultLayoutForCharacterCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();

        Assert.Contains("Hunting 1920x1017", OwnLayouts(vm, profile).List());
        Assert.Equal("Hunting", profile.DefaultLayoutName);
        Assert.Equal("[layout] saved 'Hunting 1920x1017' for this character. It loads by itself when Genie's window is 1920x1017.",
            LastLine(vm));
    }

    [AvaloniaFact]
    public void For_a_character_with_no_profile_connected_nothing_is_saved()
    {
        var vm = NewVm();
        var before = GlobalLayouts().List().ToList();
        vm.HandleLayoutCommand("savesized profile");
        Assert.Equal(before, GlobalLayouts().List());
        Assert.StartsWith("[layout] no saved profile is connected", LastLine(vm));
    }

    [AvaloniaFact]
    public void Without_a_window_nothing_is_saved()
    {
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: DataDir);
        var before = GlobalLayouts().List().ToList();
        vm.HandleLayoutCommand("savesized global");
        Assert.Equal(before, GlobalLayouts().List());
        Assert.Equal("[layout] the window's size isn't known yet, so no sized layout was saved.", LastLine(vm));
    }

    [AvaloniaFact]
    public void A_bad_word_shows_the_usage()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("savesized everywhere");
        Assert.Equal("[layout] usage: #layout savesized [global|profile]", LastLine(vm));
    }

    [AvaloniaFact]
    public void Save_Default_Layout_with_a_sized_layout_on_screen_saves_the_plain_default()
    {
        // The sized one stands in for its plain one: saving the default must
        // not make "Default 1920x1017" the default, or the next sized save
        // would be "Default 1920x1017 1920x1017".
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("savedefault profile");
        var plain = profile.DefaultLayoutName;
        vm.HandleLayoutCommand("savesized profile");

        vm.HandleLayoutCommand("savedefault profile");

        Assert.Equal(plain, profile.DefaultLayoutName);
    }

    // ── Loading ─────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void On_connect_the_characters_sized_default_wins_at_its_size_only()
    {
        var vm = NewVm();
        Connect(vm);
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("savedefault profile");
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("savesized profile");
        vm.SaveProfiles();

        var atSize = ConnectAgain(1920, 1017, statusBar: true);
        Assert.False(atSize.Display.ShowStatusBar);

        var otherSize = ConnectAgain(1280, 800, statusBar: false);
        Assert.True(otherSize.Display.ShowStatusBar);
    }

    [AvaloniaFact]
    public void On_connect_the_global_sized_default_applies_to_a_character_without_its_own()
    {
        var vm = NewVm();
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("savesized global");
        Connect(vm);
        vm.SaveProfiles();

        var next = ConnectAgain(1920, 1017, statusBar: true);
        Assert.False(next.Display.ShowStatusBar);
    }

    private MainWindowViewModel ConnectAgain(int w, int h, bool statusBar)
    {
        var next = NewVm(w, h);
        next.Display.ShowStatusBar = statusBar;
        var profile = next.Profiles.Profiles.Single(p => p.Name == "AlphaDR");
        next.ConnectedProfile = profile;
        next.SetProfileLayoutScope(profile);
        next.ApplyDefaultLayoutForConnect(profile);
        return next;
    }

    [AvaloniaFact]
    public void At_startup_the_sized_default_loads_when_the_window_is_that_size()
    {
        var vm = NewVm();
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("savedefault global");
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("savesized global");

        var next = NewVm();
        next.FinishStartupLayout();
        Assert.True(next.Display.ShowStatusBar);           // the plain default first
        Assert.True(next.ApplySizedLayoutForWindow());     // then, once the window is open, the sized one
        Assert.False(next.Display.ShowStatusBar);
        Assert.EndsWith("1920x1017', saved for this window size.", LastLine(next));

        // Asked again, it is already the layout on screen.
        Assert.False(next.ApplySizedLayoutForWindow());
    }

    [AvaloniaFact]
    public void At_another_size_nothing_changes()
    {
        var vm = NewVm();
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("savesized global");

        var next = NewVm(1280, 800);
        next.Display.ShowStatusBar = true;
        Assert.False(next.ApplySizedLayoutForWindow());
        Assert.True(next.Display.ShowStatusBar);
    }

    [AvaloniaFact]
    public void Maximising_loads_the_sized_version_of_the_layout_on_screen()
    {
        var vm = NewVm(1280, 800);
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("save global Hunting");
        Resize(vm, 2560, 1377);
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("save global Hunting 2560x1377");
        vm.HandleLayoutCommand("load Hunting 2560x1377");
        Resize(vm, 1280, 800);
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("save global Hunting");   // Hunting on screen at the small size

        Resize(vm, 2560, 1377, maximized: true);
        Assert.True(vm.ApplySizedLayoutForWindow());
        Assert.False(vm.Display.ShowStatusBar);
    }

    [AvaloniaFact]
    public void Layout_load_by_name_tries_the_sized_version_first()
    {
        var vm = NewVm();
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("save global Hunting");
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("save global Hunting 1920x1017");
        vm.Display.ShowStatusBar = true;

        vm.HandleLayoutCommand("load Hunting");
        Assert.False(vm.Display.ShowStatusBar);
        Assert.Equal("[layout] loaded 'Hunting 1920x1017' (global), saved for this window size", LastLine(vm));

        Resize(vm, 1280, 800);
        vm.HandleLayoutCommand("load Hunting");
        Assert.True(vm.Display.ShowStatusBar);
        Assert.Equal("[layout] loaded 'Hunting' (global)", LastLine(vm));

        // The sized one by its own name loads as it is.
        Resize(vm, 1920, 1017);
        vm.HandleLayoutCommand("load Hunting 1920x1017");
        Assert.Equal("[layout] loaded 'Hunting 1920x1017' (global)", LastLine(vm));
    }
}
