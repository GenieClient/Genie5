using System;
using System.IO;
using System.Linq;
using Avalonia.Headless.XUnit;
using Genie.App.Settings;
using Genie.App.ViewModels;
using Genie.Core.Profiles;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// <c>#layout load</c> with the names a Genie 4 script uses (public #507).
///
/// <para>Genie 4 loaded a layout by file name and added <c>.layout</c> to a
/// bare one, and <c>default.layout</c> was the layout it started with. Its
/// scripts type <c>#layout load default.layout</c> or
/// <c>#layout load Hunting.layout</c>; Genie 5 looked the name up as typed and
/// answered "not found". Each layout below is told apart by whether it shows
/// the status bar.</para>
/// </summary>
public class LayoutLoadGenie4NamesHeadlessTests : IDisposable
{
    private readonly string _dir;
    private string DataDir => Path.Combine(_dir, "data");

    public LayoutLoadGenie4NamesHeadlessTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_layoutload_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private MainWindowViewModel NewVm() => new(startup: null, dataDirectoryOverride: DataDir);

    private static string LastLine(MainWindowViewModel vm) => vm.GameText.Lines.Last().Text;

    private LayoutStore GlobalLayouts() => new(Path.Combine(DataDir, "Layouts"));

    private static LayoutStore OwnLayouts(MainWindowViewModel vm, ConnectionProfile profile)
        => new(Path.Combine(vm.GetProfileConfigDir(profile), "Layouts"));

    private static ConnectionProfile Connect(MainWindowViewModel vm, string name = "Alpha")
    {
        var profile = vm.Profiles.Add(name + "DR", "h", 1, "acct", "pw", characterName: name);
        vm.ConnectedProfile = profile;
        vm.SetProfileLayoutScope(profile);
        return profile;
    }

    /// <summary>A layout that hides the status bar, so loading it shows.</summary>
    private static SavedLayout Hidden(string name) =>
        new() { Name = name, VisibleTools = { "game-text" }, ShowStatusBar = false, ShowGameText = true };

    /// <summary>A layout that shows the status bar.</summary>
    private static SavedLayout Shown(string name) =>
        new() { Name = name, VisibleTools = { "game-text" }, ShowStatusBar = true, ShowGameText = true };

    [AvaloniaFact]
    public void A_name_with_the_Genie_4_extension_loads_the_layout_of_that_name()
    {
        var vm = NewVm();
        GlobalLayouts().Save(Hidden("Hunting"));
        vm.Display.ShowStatusBar = true;

        vm.HandleLayoutCommand("load Hunting.layout");

        Assert.False(vm.Display.ShowStatusBar);
        Assert.Equal("[layout] loaded 'Hunting' (global)", LastLine(vm));
    }

    [AvaloniaFact]
    public void The_extension_is_matched_in_any_case_and_a_spaced_name_keeps_its_spaces()
    {
        var vm = NewVm();
        GlobalLayouts().Save(Hidden("My Hunt"));
        vm.Display.ShowStatusBar = true;

        vm.HandleLayoutCommand("load My Hunt.LAYOUT");

        Assert.False(vm.Display.ShowStatusBar);
        Assert.Equal("[layout] loaded 'My Hunt' (global)", LastLine(vm));
    }

    [AvaloniaFact]
    public void The_characters_own_layout_is_found_before_the_shared_one()
    {
        var vm      = NewVm();
        var profile = Connect(vm);
        OwnLayouts(vm, profile).Save(Hidden("Hunting"));
        GlobalLayouts().Save(Shown("Hunting"));
        vm.SetProfileLayoutScope(profile);
        vm.Display.ShowStatusBar = true;

        vm.HandleLayoutCommand("load Hunting.layout");

        Assert.False(vm.Display.ShowStatusBar);
        Assert.Equal("[layout] loaded 'Hunting'", LastLine(vm));
    }

    [AvaloniaFact]
    public void A_layout_whose_own_name_ends_in_the_extension_still_loads_as_typed()
    {
        var vm = NewVm();
        GlobalLayouts().Save(Hidden("old.layout"));
        GlobalLayouts().Save(Shown("old"));
        vm.Display.ShowStatusBar = true;

        vm.HandleLayoutCommand("load old.layout");

        Assert.False(vm.Display.ShowStatusBar);
        Assert.Equal("[layout] loaded 'old.layout' (global)", LastLine(vm));
    }

    [AvaloniaFact]
    public void A_layout_the_Genie_4_import_brought_over_is_found_by_its_Genie_4_name()
    {
        var vm = NewVm();
        GlobalLayouts().Save(Hidden(Genie4LayoutConverter.ImportedName("Combat.layout")));
        vm.Display.ShowStatusBar = true;

        vm.HandleLayoutCommand("load Combat.layout");
        Assert.False(vm.Display.ShowStatusBar);
        Assert.Equal("[layout] loaded 'G4 Combat' (global)", LastLine(vm));

        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("load Combat");                  // Genie 4 took the bare name too
        Assert.False(vm.Display.ShowStatusBar);
    }

    [AvaloniaFact]
    public void A_native_layout_wins_over_an_imported_one_of_the_same_Genie_4_name()
    {
        var vm = NewVm();
        GlobalLayouts().Save(Hidden("Combat"));
        GlobalLayouts().Save(Shown("G4 Combat"));
        vm.Display.ShowStatusBar = true;

        vm.HandleLayoutCommand("load Combat.layout");

        Assert.False(vm.Display.ShowStatusBar);
    }

    [AvaloniaFact]
    public void Default_loads_the_connected_characters_default_layout()
    {
        var vm      = NewVm();
        var profile = Connect(vm);
        OwnLayouts(vm, profile).Save(Hidden("Mine"));
        GlobalLayouts().Save(Shown("Everyone"));
        vm.SetProfileLayoutScope(profile);
        profile.DefaultLayoutName      = "Mine";
        vm.Display.GlobalDefaultLayout = "Everyone";
        vm.Display.ShowStatusBar       = true;

        vm.HandleLayoutCommand("load default.layout");

        Assert.False(vm.Display.ShowStatusBar);
        Assert.Equal("[layout] loaded 'Mine'", LastLine(vm));
    }

    [AvaloniaFact]
    public void Default_for_a_character_without_one_loads_the_global_default()
    {
        var vm = NewVm();
        Connect(vm);
        GlobalLayouts().Save(Hidden("Everyone"));
        vm.Display.GlobalDefaultLayout = "Everyone";
        vm.Display.ShowStatusBar       = true;

        vm.HandleLayoutCommand("load default");

        Assert.False(vm.Display.ShowStatusBar);
        Assert.Equal("[layout] loaded 'Everyone' (global)", LastLine(vm));
    }

    [AvaloniaFact]
    public void A_global_default_the_user_set_is_loaded_before_an_imported_Genie_4_default()
    {
        var vm = NewVm();
        GlobalLayouts().Save(Hidden("Everyone"));
        GlobalLayouts().Save(Shown(Genie4LayoutConverter.ImportedName("default.layout")));
        vm.Display.GlobalDefaultLayout = "Everyone";
        vm.Display.ShowStatusBar       = true;

        vm.HandleLayoutCommand("load default.layout");

        Assert.False(vm.Display.ShowStatusBar);
        Assert.Equal("[layout] loaded 'Everyone' (global)", LastLine(vm));
    }

    [AvaloniaFact]
    public void A_layout_named_Default_is_still_the_one_that_name_loads()
    {
        var vm = NewVm();
        GlobalLayouts().Save(Hidden("Default"));
        GlobalLayouts().Save(Shown("Everyone"));
        vm.Display.GlobalDefaultLayout = "Everyone";
        vm.Display.ShowStatusBar       = true;

        vm.HandleLayoutCommand("load Default.layout");

        Assert.False(vm.Display.ShowStatusBar);
        Assert.Equal("[layout] loaded 'Default' (global)", LastLine(vm));
    }

    [AvaloniaFact]
    public void With_no_default_set_the_imported_Genie_4_default_is_loaded_before_the_shipped_one()
    {
        var vm = NewVm();
        Assert.Equal(LayoutStore.ShippedDefaultLayoutName, vm.Display.GlobalDefaultLayout);
        GlobalLayouts().Save(Hidden(Genie4LayoutConverter.ImportedName("default.layout")));
        vm.Display.ShowStatusBar = true;

        vm.HandleLayoutCommand("load default.layout");

        Assert.False(vm.Display.ShowStatusBar);
        Assert.Equal("[layout] loaded 'G4 default' (global)", LastLine(vm));
    }

    [AvaloniaFact]
    public void On_a_fresh_install_default_loads_the_shipped_default()
    {
        var vm = NewVm();

        vm.HandleLayoutCommand("load default.layout");

        Assert.Equal($"[layout] loaded '{LayoutStore.ShippedDefaultLayoutName}' (global)", LastLine(vm));
    }

    [AvaloniaFact]
    public void With_no_default_at_all_default_answers_not_found()
    {
        var vm = NewVm();
        vm.Display.GlobalDefaultLayout = "";

        vm.HandleLayoutCommand("load default.layout");

        Assert.Equal("[layout] not found: 'default.layout'", LastLine(vm));
    }

    [AvaloniaFact]
    public void A_name_that_is_nowhere_still_answers_not_found_as_typed()
    {
        var vm = NewVm();

        vm.HandleLayoutCommand("load Nowhere.layout");
        Assert.Equal("[layout] not found: 'Nowhere.layout'", LastLine(vm));

        vm.HandleLayoutCommand("load .layout");
        Assert.Equal("[layout] not found: '.layout'", LastLine(vm));
    }
}
