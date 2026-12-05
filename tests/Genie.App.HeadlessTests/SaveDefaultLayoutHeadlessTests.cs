using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.Settings;
using Genie.App.ViewModels;
using Genie.Core.Profiles;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Layout ▸ Save Default Layout.
///
/// <para>Genie 4's Layout menu had Save Default Layout under Save Layout As:
/// one click wrote the layout Genie started with. In Genie 5 the same took
/// Save Layout As, then Manage Layouts, then Set as Default, and Save Layout
/// As on its own left the startup layout as it was. The item saves what is on
/// screen for the connected profile and makes it that profile's default.</para>
/// </summary>
public class SaveDefaultLayoutHeadlessTests : IDisposable
{
    private readonly string _dir;
    private string DataDir => Path.Combine(_dir, "data");

    public SaveDefaultLayoutHeadlessTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_savedefault_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private MainWindowViewModel NewVm() => new(startup: null, dataDirectoryOverride: DataDir);

    /// <summary>Stand a saved profile in as the connected one, as a connect does.</summary>
    private static ConnectionProfile Connect(MainWindowViewModel vm, string name = "Alpha")
    {
        var profile = vm.Profiles.Add(name + "DR", "h", 1, "acct", "pw", characterName: name);
        vm.ConnectedProfile = profile;
        vm.SetProfileLayoutScope(profile);
        return profile;
    }

    /// <summary>Run Save Default Layout as the menu does, answering the question
    /// it asks when no profile is connected with <paramref name="answer"/>.
    /// Returns the questions asked.</summary>
    private static List<LayoutOverwriteQuestion> SaveDefault(MainWindowViewModel vm, bool answer = true)
    {
        var asked = new List<LayoutOverwriteQuestion>();
        using var confirm = vm.ConfirmLayoutOverwrite.RegisterHandler(ctx =>
        {
            asked.Add(ctx.Input);
            ctx.SetOutput(answer);
        });
        vm.SaveDefaultLayoutCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();
        return asked;
    }

    /// <summary>Open Manage Layouts as the menu does and do <paramref name="there"/> in it.</summary>
    private static void ManageLayouts(MainWindowViewModel vm, Action<ManageLayoutsViewModel> there)
    {
        using var dialog = vm.ShowManageLayoutsDialog.RegisterHandler(ctx =>
        {
            there(ctx.Input);
            ctx.SetOutput(Unit.Default);
        });
        vm.ManageLayoutsCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Select(ManageLayoutsViewModel manage, string name) =>
        manage.Selected = manage.Entries.First(e => e.Name == name);

    private static string LastLine(MainWindowViewModel vm) => vm.GameText.Lines.Last().Text;

    private static LayoutStore OwnLayouts(MainWindowViewModel vm, ConnectionProfile profile)
        => new(Path.Combine(vm.GetProfileConfigDir(profile), "Layouts"));

    private LayoutStore GlobalLayouts() => new(Path.Combine(DataDir, "Layouts"));

    private ConnectionProfile ProfileOnDisk(string name)
    {
        var store = new ProfileStore();
        store.Load(Path.Combine(DataDir, "Config", "profiles.json"));
        return store.Profiles.Single(p => p.Name == name);
    }

    // ── a connected profile ──────────────────────────────────────────────────

    [AvaloniaFact]
    public void With_nothing_of_its_own_the_character_gets_a_layout_named_Default()
    {
        var vm = NewVm();
        var profile = Connect(vm);

        SaveDefault(vm);

        Assert.Equal("Default", profile.DefaultLayoutName);
        Assert.NotNull(OwnLayouts(vm, profile).Load("Default"));
        Assert.Equal("Default", ProfileOnDisk("AlphaDR").DefaultLayoutName);
        Assert.Equal("[layout] saved 'Default' as this profile's default.", LastLine(vm));
    }

    [AvaloniaFact]
    public void The_layout_on_screen_keeps_its_name_and_becomes_the_default()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save hunting");
        Assert.Equal("", profile.DefaultLayoutName);      // saving alone sets no default

        SaveDefault(vm);

        Assert.Equal("hunting", profile.DefaultLayoutName);
        Assert.Equal("hunting", ProfileOnDisk("AlphaDR").DefaultLayoutName);
        Assert.Equal(new[] { "hunting" }, OwnLayouts(vm, profile).List().ToArray());
    }

    [AvaloniaFact]
    public void What_is_on_screen_now_is_what_gets_saved()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save hunting");
        var before = OwnLayouts(vm, profile).Load("hunting")!.ShowStatusBar;

        vm.Display.ShowStatusBar = !before;
        SaveDefault(vm);

        Assert.Equal(!before, OwnLayouts(vm, profile).Load("hunting")!.ShowStatusBar);
    }

    [AvaloniaFact]
    public void A_different_layout_loaded_becomes_the_default_and_the_old_one_is_left_alone()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save first");
        SaveDefault(vm);
        var first = File.ReadAllText(Path.Combine(vm.GetProfileConfigDir(profile), "Layouts", "first.json"));

        vm.Display.ShowStatusBar = !vm.Display.ShowStatusBar;
        vm.HandleLayoutCommand("save second");
        SaveDefault(vm);

        Assert.Equal("second", profile.DefaultLayoutName);
        Assert.Equal(first, File.ReadAllText(Path.Combine(vm.GetProfileConfigDir(profile), "Layouts", "first.json")));
    }

    [AvaloniaFact]
    public void With_no_layout_loaded_the_current_default_is_saved_over()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save hunting");
        SaveDefault(vm);
        var before = OwnLayouts(vm, profile).Load("hunting")!.ShowStatusBar;

        vm.ResetLayoutCommand.Execute().Subscribe();     // nothing counts as loaded now
        Dispatcher.UIThread.RunJobs();
        vm.Display.ShowStatusBar = !before;
        SaveDefault(vm);

        Assert.Equal("hunting", profile.DefaultLayoutName);
        Assert.Equal(!before, OwnLayouts(vm, profile).Load("hunting")!.ShowStatusBar);
        Assert.Equal(new[] { "hunting" }, OwnLayouts(vm, profile).List().ToArray());
    }

    [AvaloniaFact]
    public void A_shipped_layouts_name_is_not_reused()
    {
        // Saving the character's arrangement as "Shadowveil" would hide the
        // built-in behind something that is not Shadowveil.
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("load Shadowveil");

        SaveDefault(vm);

        Assert.Equal("Default", profile.DefaultLayoutName);
        Assert.Equal(new[] { "Default" }, OwnLayouts(vm, profile).List().ToArray());
    }

    [AvaloniaFact]
    public void A_shared_layout_is_copied_to_the_character_and_the_shared_one_stays()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("save global shared one");     // before any profile is connected
        var shared = File.ReadAllText(Path.Combine(DataDir, "Layouts", "shared one.json"));
        var profile = Connect(vm);
        vm.HandleLayoutCommand("load shared one");
        vm.Display.ShowStatusBar = !vm.Display.ShowStatusBar;

        SaveDefault(vm);

        Assert.Equal("shared one", profile.DefaultLayoutName);
        Assert.NotNull(OwnLayouts(vm, profile).Load("shared one"));
        Assert.Equal(shared, File.ReadAllText(Path.Combine(DataDir, "Layouts", "shared one.json")));
        Assert.Equal(LayoutStore.ShippedDefaultLayoutName, vm.Display.GlobalDefaultLayout);
    }

    [AvaloniaFact]
    public void Each_character_gets_its_own_default()
    {
        var vm = NewVm();
        var alpha = Connect(vm, "Alpha");
        vm.HandleLayoutCommand("save alpha layout");
        SaveDefault(vm);

        var bravo = Connect(vm, "Bravo");
        vm.HandleLayoutCommand("save bravo layout");
        SaveDefault(vm);

        Assert.Equal("alpha layout", ProfileOnDisk("AlphaDR").DefaultLayoutName);
        Assert.Equal("bravo layout", ProfileOnDisk("BravoDR").DefaultLayoutName);
        Assert.Equal(new[] { "alpha layout" }, OwnLayouts(vm, alpha).List().ToArray());
        Assert.Equal(new[] { "bravo layout" }, OwnLayouts(vm, bravo).List().ToArray());
    }

    [AvaloniaFact]
    public void Save_Layout_As_then_suggests_the_default_layouts_name()
    {
        var vm = NewVm();
        Connect(vm);
        SaveDefault(vm);

        LayoutSavePrompt? seen = null;
        using var handler = vm.ShowLayoutSavePrompt.RegisterHandler(ctx => { seen = ctx.Input; ctx.SetOutput(null); });
        vm.SaveLayoutAsCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Default", seen!.DefaultName);
    }

    [AvaloniaFact]
    public void The_load_menu_lists_the_new_layout()
    {
        var vm = NewVm();
        Connect(vm);

        SaveDefault(vm);

        Assert.Contains(vm.SavedLayouts, i => i.Name == "Default" && i.Scope == LayoutScope.Profile);
    }

    // ── no saved profile connected ───────────────────────────────────────────

    [AvaloniaFact]
    public void With_no_profile_connected_it_becomes_the_global_default()
    {
        var vm = NewVm();

        SaveDefault(vm);

        Assert.Equal("Default", vm.Display.GlobalDefaultLayout);
        Assert.NotNull(GlobalLayouts().Load("Default"));
        Assert.Contains("\"GlobalDefaultLayout\": \"Default\"",
                        File.ReadAllText(Path.Combine(DataDir, "Config", "display.json")));
        Assert.Equal("[layout] no profile connected — saved 'Default' as the global default.", LastLine(vm));
    }

    [AvaloniaFact]
    public void With_no_profile_connected_a_loaded_shared_layout_keeps_its_name()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("save global shared one");

        SaveDefault(vm);

        Assert.Equal("shared one", vm.Display.GlobalDefaultLayout);
        Assert.Equal(new[] { "shared one" }, GlobalLayouts().List().ToArray());
    }

    [AvaloniaFact]
    public void With_no_profile_connected_the_menu_asks_first()
    {
        var vm = NewVm();

        var asked = SaveDefault(vm);

        var question = Assert.Single(asked);
        Assert.Equal("Save Default Layout", question.Title);
        Assert.Contains("no saved profile", question.Text);
        Assert.Contains("global default", question.Text);
        Assert.Equal("Default", vm.Display.GlobalDefaultLayout);
    }

    [AvaloniaFact]
    public void Answering_no_saves_nothing()
    {
        var vm = NewVm();
        var defaultBefore = vm.Display.GlobalDefaultLayout;
        var linesBefore   = vm.GameText.Lines.Count;

        SaveDefault(vm, answer: false);

        Assert.Equal(defaultBefore, vm.Display.GlobalDefaultLayout);
        Assert.Null(GlobalLayouts().Load("Default"));
        Assert.Equal(linesBefore, vm.GameText.Lines.Count);
    }

    [AvaloniaFact]
    public void With_a_profile_connected_the_menu_does_not_ask()
    {
        var vm = NewVm();
        Connect(vm);

        Assert.Empty(SaveDefault(vm));
    }

    [AvaloniaFact]
    public void The_typed_command_does_not_ask()
    {
        var vm = NewVm();
        var asked = 0;
        using var confirm = vm.ConfirmLayoutOverwrite.RegisterHandler(ctx => { asked++; ctx.SetOutput(false); });

        vm.HandleLayoutCommand("savedefault");

        Assert.Equal(0, asked);
        Assert.Equal("Default", vm.Display.GlobalDefaultLayout);
    }

    // ── a layout that is already named Default, or is gone ───────────────────

    [AvaloniaFact]
    public void A_layout_already_named_Default_is_left_alone()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        // The character's own "Default", saved some other time: not loaded, not the default.
        OwnLayouts(vm, profile).Save(new SavedLayout { Name = "Default", VisibleTools = { "room" } });
        var before = File.ReadAllText(Path.Combine(vm.GetProfileConfigDir(profile), "Layouts", "Default.json"));

        SaveDefault(vm);

        Assert.Equal("Default 2", profile.DefaultLayoutName);
        Assert.NotNull(OwnLayouts(vm, profile).Load("Default 2"));
        Assert.Equal(before, File.ReadAllText(Path.Combine(vm.GetProfileConfigDir(profile), "Layouts", "Default.json")));
        Assert.Equal("[layout] saved 'Default 2' as this profile's default.", LastLine(vm));
    }

    [AvaloniaFact]
    public void A_shared_layout_already_named_Default_is_left_alone()
    {
        var vm = NewVm();
        GlobalLayouts().Save(new SavedLayout { Name = "Default", VisibleTools = { "room" } });
        var before = File.ReadAllText(Path.Combine(DataDir, "Layouts", "Default.json"));

        SaveDefault(vm);

        Assert.Equal("Default 2", vm.Display.GlobalDefaultLayout);
        Assert.Equal(before, File.ReadAllText(Path.Combine(DataDir, "Layouts", "Default.json")));
    }

    [AvaloniaFact]
    public void Its_own_Default_is_saved_over_the_second_time()
    {
        var vm = NewVm();
        var profile = Connect(vm);

        SaveDefault(vm);
        SaveDefault(vm);

        Assert.Equal("Default", profile.DefaultLayoutName);
        Assert.Equal(new[] { "Default" }, OwnLayouts(vm, profile).List().ToArray());
    }

    [AvaloniaFact]
    public void A_layout_deleted_with_the_typed_command_is_not_written_back()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save profile hunting");     // on screen, and named
        vm.HandleLayoutCommand("delete hunting");

        SaveDefault(vm);

        Assert.Equal("Default", profile.DefaultLayoutName);
        Assert.Null(OwnLayouts(vm, profile).Load("hunting"));
    }

    [AvaloniaFact]
    public void A_layout_deleted_in_Manage_Layouts_is_not_written_back()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save profile hunting");
        ManageLayouts(vm, manage =>
        {
            Select(manage, "hunting");
            manage.DeleteCommand.Execute().Subscribe();
        });

        SaveDefault(vm);

        Assert.Equal("Default", profile.DefaultLayoutName);
        Assert.Null(OwnLayouts(vm, profile).Load("hunting"));
    }

    [AvaloniaFact]
    public void A_layout_renamed_in_Manage_Layouts_is_not_written_back_under_the_old_name()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save profile hunting");
        ManageLayouts(vm, manage =>
        {
            Select(manage, "hunting");
            manage.Rename("camp");
        });

        SaveDefault(vm);

        Assert.Null(OwnLayouts(vm, profile).Load("hunting"));
        Assert.NotNull(OwnLayouts(vm, profile).Load("camp"));
    }

    [AvaloniaFact]
    public void A_layout_another_window_deleted_is_not_written_back()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save profile hunting");
        OwnLayouts(vm, profile).Delete("hunting");          // not through this window

        SaveDefault(vm);

        Assert.Equal("Default", profile.DefaultLayoutName);
        Assert.Null(OwnLayouts(vm, profile).Load("hunting"));
    }

    [AvaloniaFact]
    public void A_layout_from_outside_the_stores_keeps_its_name()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        var elsewhere = vm.CaptureCurrentLayout();
        elsewhere.Name = "from a file";
        vm.ApplyLayout(elsewhere);                          // in no store, as a file from elsewhere is

        SaveDefault(vm);

        Assert.Equal("from a file", profile.DefaultLayoutName);
    }

    [AvaloniaFact]
    public void A_window_that_has_disconnected_still_saves_to_its_profile_without_asking()
    {
        var vm = NewVm();
        var profile = Connect(vm);                          // the profile stays set after a disconnect

        Assert.Empty(SaveDefault(vm));

        Assert.Equal("Default", profile.DefaultLayoutName);
        Assert.NotEqual("Default", vm.Display.GlobalDefaultLayout);
    }

    [AvaloniaFact]
    public void Closing_Manage_Layouts_with_nothing_changed_keeps_the_loaded_name()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save profile hunting");
        ManageLayouts(vm, _ => { });

        SaveDefault(vm);

        Assert.Equal("hunting", profile.DefaultLayoutName);
    }

    // ── the typed command and the menu ───────────────────────────────────────

    [AvaloniaFact]
    public void The_typed_command_does_the_same()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save hunting");

        vm.HandleLayoutCommand("savedefault");

        Assert.Equal("hunting", profile.DefaultLayoutName);
        Assert.Equal("[layout] saved 'hunting' as this profile's default.", LastLine(vm));
    }

    [AvaloniaFact]
    public void The_usage_line_names_the_typed_command()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("no-such-subcommand");

        Assert.Contains("savedefault", LastLine(vm));
    }

    /// <summary>The item sits right under Save Layout As, where Genie 4 had it.</summary>
    [Fact]
    public void The_Layout_menu_has_the_item_under_Save_Layout_As()
    {
        var xaml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "MainWindow.axaml"));

        var headers = Regex.Matches(xaml, @"<MenuItem Header=""([^""]+)""").Select(m => m.Groups[1].Value).ToList();
        var saveAs = headers.IndexOf("_Save Layout As...");
        Assert.True(saveAs >= 0, "Save Layout As not found in MainWindow.axaml");
        Assert.Equal("Save _Default Layout", headers[saveAs + 1]);
        Assert.Matches(new Regex(@"Header=""Save _Default Layout""\s+Command=""\{Binding SaveDefaultLayoutCommand\}"""), xaml);
    }
}
