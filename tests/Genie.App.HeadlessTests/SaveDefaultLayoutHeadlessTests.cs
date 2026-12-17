using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.Docking;
using Genie.App.Settings;
using Genie.App.ViewModels;
using Genie.Core.Profiles;
using ReactiveUI;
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

    /// <summary>The name Save Layout As opens with; the dialog is then cancelled.</summary>
    private static string SaveAsSuggests(MainWindowViewModel vm)
    {
        LayoutSavePrompt? seen = null;
        using var handler = vm.ShowLayoutSavePrompt.RegisterHandler(ctx => { seen = ctx.Input; ctx.SetOutput(null); });
        vm.SaveLayoutAsCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();
        return seen!.DefaultName;
    }

    private static LayoutStore OwnLayouts(MainWindowViewModel vm, ConnectionProfile profile)
        => new(Path.Combine(vm.GetProfileConfigDir(profile), "Layouts"));

    private LayoutStore GlobalLayouts() => new(Path.Combine(DataDir, "Layouts"));

    private ConnectionProfile ProfileOnDisk(string name)
    {
        var store = new ProfileStore();
        store.Load(Path.Combine(DataDir, "Config", "profiles.json"));
        return store.Profiles.Single(p => p.Name == name);
    }

    [AvaloniaTheory]
    [InlineData("Camp", "Camp")]
    [InlineData("HUNTING", "HUNTING")]
    [InlineData("Camp/Home", "Camp_Home")]
    public void Renaming_the_loaded_default_keeps_the_new_name_through_save_and_reconnect(string rename, string stored)
    {
        var vm = NewVm();
        Connect(vm);
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("save profile Hunting");
        vm.HandleLayoutCommand("default Hunting");

        var next = NextConnect("AlphaDR", statusBar: true, out var profile);
        Assert.False(next.Display.ShowStatusBar);
        Assert.Equal("Hunting", SaveAsSuggests(next));
        ManageLayouts(next, manage =>
        {
            Select(manage, "Hunting");
            manage.Rename(rename);
        });
        Assert.Equal(stored, ProfileOnDisk("AlphaDR").DefaultLayoutName);
        var suggested = SaveAsSuggests(next);
        next.Display.ShowStatusBar = true;
        SaveDefault(next);

        Assert.Equal($"[layout] saved '{stored}' as this profile's default.", LastLine(next));
        Assert.Equal(stored, suggested);
        Assert.Equal(stored, Assert.Single(OwnLayouts(next, profile).List()));
        var reopened = NextConnect("AlphaDR", statusBar: false, out var again);
        Assert.Equal(stored, again.DefaultLayoutName);
        Assert.True(reopened.Display.ShowStatusBar);
    }

    [AvaloniaTheory]
    [InlineData(LayoutScope.Profile, LayoutScope.Profile, "Camp")]
    [InlineData(LayoutScope.Profile, LayoutScope.Global, "Hunting")]
    [InlineData(LayoutScope.Global, LayoutScope.Profile, "Hunting")]
    [InlineData(LayoutScope.Global, LayoutScope.Global, "Camp")]
    public void Only_a_rename_in_the_loaded_layouts_own_store_changes_the_name(LayoutScope loaded, LayoutScope renamed, string expected)
    {
        var vm = NewVm();
        TwoLayoutsNamedHunting(vm, out var profile);
        LoadFromMenu(vm, "Hunting", loaded);
        DeleteOrRename(vm, "Hunting", renamed, rename: true);
        Assert.Equal(expected, SaveAsSuggests(vm));

        vm.HandleLayoutCommand("savedefault");

        Assert.Equal(expected, profile.DefaultLayoutName);
        Assert.Equal(loaded == LayoutScope.Global, OwnLayouts(vm, profile).Load(expected)!.ShowStatusBar);
        Assert.True(GlobalLayouts().Load(renamed == LayoutScope.Global ? "Camp" : "Hunting")!.ShowStatusBar);
    }

    [AvaloniaFact]
    public void Two_renames_in_one_dialog_follow_the_stored_name_and_a_refused_rename_changes_nothing()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("save global Taken");
        vm.HandleLayoutCommand("save global A/B");
        ManageLayouts(vm, manage =>
        {
            Select(manage, "Taken");
            manage.Rename("Elsewhere");
            Select(manage, "A_B");
            manage.Rename("Camp");
            Select(manage, "Camp");
            manage.Rename("Town");
            Select(manage, "Town");
            manage.Rename("Elsewhere");
            Assert.Contains("already exists", manage.Status);
        });
        Assert.Equal("Town", SaveAsSuggests(vm));
        SaveDefault(vm);
        Assert.Equal("Town", vm.Display.GlobalDefaultLayout);
        Assert.Equal(new[] { "Elsewhere", "Town" }, GlobalLayouts().List().ToArray());
    }

    [AvaloniaFact]
    public void A_rename_in_another_window_still_leaves_the_renamed_file_alone()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("save profile Hunting");
        vm.SaveProfiles();
        DeleteOrRename(OtherWindow(profile), "Hunting", LayoutScope.Profile, rename: true);
        vm.Display.ShowStatusBar = true;
        SaveDefault(vm);

        Assert.Equal("Default", profile.DefaultLayoutName);
        Assert.False(OwnLayouts(vm, profile).Load("Camp")!.ShowStatusBar);
        Assert.True(OwnLayouts(vm, profile).Load("Default")!.ShowStatusBar);
    }

    [AvaloniaFact]
    public void Renaming_a_shared_layout_to_a_profile_name_preserves_the_profiles_file()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("save global Hunting");
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save profile Camp");
        var file = Path.Combine(OwnLayouts(vm, profile).Folder, "Camp.json");
        var before = File.ReadAllText(file);
        LoadFromMenu(vm, "Hunting", LayoutScope.Global);
        DeleteOrRename(vm, "Hunting", LayoutScope.Global, rename: true);
        SaveDefault(vm);

        Assert.Equal("Camp 2", profile.DefaultLayoutName);
        Assert.Equal(before, File.ReadAllText(file));
    }

    [AvaloniaFact]
    public void Renaming_a_different_file_in_the_same_folder_keeps_the_loaded_name()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save profile Hunting");
        vm.HandleLayoutCommand("save profile Town");
        DeleteOrRename(vm, "Hunting", LayoutScope.Profile, rename: true);
        Assert.Equal("Town", SaveAsSuggests(vm));
        SaveDefault(vm);
        Assert.Equal("Town", profile.DefaultLayoutName);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_profile_layout_with_a_shipped_name_does_not_overwrite_another_default(bool rename)
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("save profile Town");
        vm.HandleLayoutCommand("default Town");
        var own = OwnLayouts(vm, profile);
        var town = Path.Combine(own.Folder, "Town.json");
        var before = File.ReadAllText(town);
        if (rename)
        {
            vm.HandleLayoutCommand("save profile Hunting");
            ManageLayouts(vm, manage =>
            {
                Select(manage, "Hunting");
                manage.Rename("Shadowveil");
            });
        }
        else
        {
            vm.HandleLayoutCommand("save profile Shadowveil");
        }
        Assert.False(own.Load("Shadowveil")!.ShowStatusBar);
        vm.Display.ShowStatusBar = true;
        SaveDefault(vm);

        Assert.Equal(before, File.ReadAllText(town));
        Assert.Equal("Shadowveil", profile.DefaultLayoutName);
        Assert.True(own.Load("Shadowveil")!.ShowStatusBar);
    }

    [Fact]
    public void A_different_spelling_must_open_the_same_file()
    {
        // Exercise both sorts of folder even on a machine with only one.
        Assert.True(LayoutStore.MatchesUserFile("hunting", "Hunting", true, ["Hunting"]));
        Assert.False(LayoutStore.MatchesUserFile("hunting", "Hunting", false, ["Hunting"]));
        Assert.False(LayoutStore.MatchesUserFile("hunting", "Hunting", true, ["Hunting", "hunting"]));
        Assert.False(LayoutStore.MatchesUserFile("Town", "Hunting", true, ["Hunting"]));
        Assert.True(LayoutStore.MatchesUserFile("Hunting", "Hunting", true, ["Hunting", "hunting"]));
    }

    [AvaloniaTheory]
    [InlineData("load hunting")]
    [InlineData("save profile hunting")]
    public void A_typed_name_in_another_case_follows_the_file_where_case_is_ignored(string command)
    {
        var vm = NewVm();
        var profile = Connect(vm);
        var own = OwnLayouts(vm, profile);
        vm.HandleLayoutCommand("save profile Hunting");
        if (!own.HasUserCopy("hunting")) return;
        vm.HandleLayoutCommand("save profile Town");
        vm.HandleLayoutCommand(command);
        DeleteOrRename(vm, "Hunting", LayoutScope.Profile, rename: true);

        Assert.Equal("Camp", SaveAsSuggests(vm));
        SaveDefault(vm);
        Assert.Equal("Camp", profile.DefaultLayoutName);
    }

    [AvaloniaFact]
    public void Files_that_differ_only_in_case_stay_distinct_where_the_folder_allows_both()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        var own = OwnLayouts(vm, profile);
        vm.HandleLayoutCommand("save profile Hunting");
        if (own.HasUserCopy("hunting")) return;
        vm.HandleLayoutCommand("save profile hunting");
        DeleteOrRename(vm, "Hunting", LayoutScope.Profile, rename: true);

        Assert.Equal("hunting", SaveAsSuggests(vm));
        SaveDefault(vm);
        Assert.Equal("hunting", profile.DefaultLayoutName);
    }

    [AvaloniaFact]
    public void A_shipped_layout_on_its_own_does_not_gain_a_user_copy_on_global_save()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("load Shadowveil");
        SaveDefault(vm);

        Assert.Equal("Default", vm.Display.GlobalDefaultLayout);
        Assert.False(GlobalLayouts().HasUserCopy("Shadowveil"));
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
    public void With_no_profile_connected_Save_Layout_As_then_suggests_the_global_defaults_name()
    {
        var vm = NewVm();

        SaveDefault(vm);

        Assert.Equal("Default", SaveAsSuggests(vm));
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

    // ── a layout browsed from a file ─────────────────────────────────────────
    // A file loaded with Load Layout ▸ Browse is in no store. A stored layout
    // of its name is another layout, and this save does not ask, so it must
    // not go over that one.

    /// <summary>What is on screen, written to a file outside the stores with
    /// the status bar switched as given.</summary>
    private string FileElsewhere(MainWindowViewModel vm, string fileName, bool statusBar)
    {
        var dir = Path.Combine(_dir, "somewhere else");
        Directory.CreateDirectory(dir);
        var layout = vm.CaptureCurrentLayout();
        layout.ShowStatusBar = statusBar;
        var path = Path.Combine(dir, fileName);
        File.WriteAllText(path, layout.ToJson());
        return path;
    }

    [AvaloniaFact]
    public async Task A_browsed_file_does_not_replace_a_stored_layout_of_its_name()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("save Hunting");
        var storedFile = Path.Combine(vm.GetProfileConfigDir(profile), "Layouts", "Hunting.json");
        var stored = File.ReadAllText(storedFile);

        Assert.True(await vm.LoadLayoutFromFileAsync(FileElsewhere(vm, "Hunting.json", statusBar: false)));
        Assert.Empty(SaveDefault(vm));

        Assert.Equal("Hunting 2", profile.DefaultLayoutName);
        Assert.Equal(stored, File.ReadAllText(storedFile));
        Assert.False(OwnLayouts(vm, profile).Load("Hunting 2")!.ShowStatusBar);   // the browsed arrangement
        Assert.Equal("[layout] saved 'Hunting 2' as this profile's default.", LastLine(vm));
    }

    [AvaloniaFact]
    public async Task The_typed_command_after_a_browse_leaves_the_stored_layout_alone_too()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save Hunting");
        var storedFile = Path.Combine(vm.GetProfileConfigDir(profile), "Layouts", "Hunting.json");
        var stored = File.ReadAllText(storedFile);

        Assert.True(await vm.LoadLayoutFromFileAsync(FileElsewhere(vm, "Hunting.json", statusBar: false)));
        vm.HandleLayoutCommand("savedefault");

        Assert.Equal("Hunting 2", profile.DefaultLayoutName);
        Assert.Equal(stored, File.ReadAllText(storedFile));
    }

    [AvaloniaFact]
    public async Task A_browsed_file_with_a_name_no_layout_has_is_saved_under_it()
    {
        var vm = NewVm();
        var profile = Connect(vm);

        Assert.True(await vm.LoadLayoutFromFileAsync(FileElsewhere(vm, "camp.json", statusBar: false)));
        SaveDefault(vm);

        Assert.Equal("camp", profile.DefaultLayoutName);
        Assert.Equal(new[] { "camp" }, OwnLayouts(vm, profile).List().ToArray());
    }

    [AvaloniaFact]
    public async Task The_second_save_after_a_browse_goes_over_the_layout_the_first_made()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save Hunting");
        Assert.True(await vm.LoadLayoutFromFileAsync(FileElsewhere(vm, "Hunting.json", statusBar: false)));
        SaveDefault(vm);

        vm.Display.ShowStatusBar = true;
        SaveDefault(vm);

        Assert.Equal("Hunting 2", profile.DefaultLayoutName);
        Assert.True(OwnLayouts(vm, profile).Load("Hunting 2")!.ShowStatusBar);
        Assert.Equal(new[] { "Hunting", "Hunting 2" }, OwnLayouts(vm, profile).List().OrderBy(n => n).ToArray());
    }

    [AvaloniaFact]
    public async Task With_no_profile_connected_a_browsed_file_leaves_the_shared_layout_of_its_name_alone()
    {
        var vm = NewVm();
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("save global Hunting");
        var storedFile = Path.Combine(DataDir, "Layouts", "Hunting.json");
        var stored = File.ReadAllText(storedFile);

        Assert.True(await vm.LoadLayoutFromFileAsync(FileElsewhere(vm, "Hunting.json", statusBar: false)));
        Assert.Single(SaveDefault(vm));                     // no saved profile: the menu asks first

        Assert.Equal("Hunting 2", vm.Display.GlobalDefaultLayout);
        Assert.Equal(stored, File.ReadAllText(storedFile));
        Assert.False(GlobalLayouts().Load("Hunting 2")!.ShowStatusBar);
    }

    [AvaloniaFact]
    public async Task With_no_profile_connected_the_second_save_after_a_browse_goes_over_the_shared_layout_the_first_made()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("save global Hunting");
        Assert.True(await vm.LoadLayoutFromFileAsync(FileElsewhere(vm, "Hunting.json", statusBar: false)));
        SaveDefault(vm);
        Assert.Equal("Hunting 2", vm.Display.GlobalDefaultLayout);

        vm.Display.ShowStatusBar = true;
        SaveDefault(vm);

        Assert.Equal("Hunting 2", vm.Display.GlobalDefaultLayout);
        Assert.True(GlobalLayouts().Load("Hunting 2")!.ShowStatusBar);
        Assert.Equal(new[] { "Hunting", "Hunting 2" }, GlobalLayouts().List().ToArray());
        Assert.Equal("Hunting 2", SaveAsSuggests(vm));
    }

    [AvaloniaFact]
    public async Task A_file_browsed_from_the_profiles_own_Layouts_folder_is_that_layout()
    {
        // The file dialog opens in this folder. The file picked there is the
        // stored layout itself, not another one of its name.
        var vm = NewVm();
        var profile = Connect(vm);
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("save Hunting");
        var storedFile = Path.Combine(vm.GetProfileConfigDir(profile), "Layouts", "Hunting.json");

        Assert.True(await vm.LoadLayoutFromFileAsync(storedFile));
        vm.Display.ShowStatusBar = false;
        SaveDefault(vm);

        Assert.Equal("Hunting", profile.DefaultLayoutName);
        Assert.Equal(new[] { "Hunting" }, OwnLayouts(vm, profile).List().ToArray());
        Assert.False(OwnLayouts(vm, profile).Load("Hunting")!.ShowStatusBar);
    }

    [AvaloniaFact]
    public async Task A_file_beside_the_stored_one_with_nearly_its_name_does_not_replace_it()
    {
        // " Hunting .json" in the same folder: the store would write that name
        // to Hunting.json, but it is not the stored layout.
        var vm = NewVm();
        var profile = Connect(vm);
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("save Hunting");
        var folder = Path.Combine(vm.GetProfileConfigDir(profile), "Layouts");
        var storedFile = Path.Combine(folder, "Hunting.json");
        var stored = File.ReadAllText(storedFile);
        var beside = Path.Combine(folder, " Hunting .json");
        File.Copy(FileElsewhere(vm, "other.json", statusBar: false), beside);

        Assert.True(await vm.LoadLayoutFromFileAsync(beside));
        SaveDefault(vm);

        Assert.Equal(stored, File.ReadAllText(storedFile));
        Assert.NotEqual("Hunting", profile.DefaultLayoutName.Trim());
    }

    [AvaloniaFact]
    public async Task A_browsed_file_named_like_a_shipped_layout_does_not_use_that_name()
    {
        var vm = NewVm();
        var profile = Connect(vm);

        Assert.True(await vm.LoadLayoutFromFileAsync(FileElsewhere(vm, "Shadowveil.json", statusBar: false)));
        SaveDefault(vm);

        Assert.Equal("Default", profile.DefaultLayoutName);
    }

    [AvaloniaFact]
    public async Task Save_Layout_As_after_a_browse_offers_the_files_name_and_asks_before_replacing()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save Hunting");
        var storedFile = Path.Combine(vm.GetProfileConfigDir(profile), "Layouts", "Hunting.json");
        var stored = File.ReadAllText(storedFile);
        Assert.True(await vm.LoadLayoutFromFileAsync(FileElsewhere(vm, "Hunting.json", statusBar: false)));

        // OK on the name the dialog opens with, then No to the question, then Cancel.
        var prompts   = new List<LayoutSavePrompt>();
        var questions = new List<string>();
        using var dialog = vm.ShowLayoutSavePrompt.RegisterHandler(ctx =>
        {
            prompts.Add(ctx.Input);
            ctx.SetOutput(prompts.Count == 1 ? new LayoutSaveResult(ctx.Input.DefaultName, LayoutScope.Profile) : null);
        });
        using var confirm = vm.ConfirmLayoutOverwrite.RegisterHandler(ctx =>
        {
            questions.Add(ctx.Input.Text);
            ctx.SetOutput(false);
        });
        vm.SaveLayoutAsCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Hunting", prompts[0].DefaultName);
        Assert.Equal(new[] { "The profile layout 'Hunting' already exists. Replace it?" }, questions);
        Assert.Equal(stored, File.ReadAllText(storedFile));
    }

    // ── a browsed file of many entries, then this save ───────────────────────
    // What a file puts on screen, this save stores, and the next connect builds
    // it from the store with no check.

    private const string EmptyGroup = """{"Kind":"tooldock","Children":[]}""";
    private const string Splitter   = """{"Kind":"splitter"}""";

    /// <summary>A file outside the stores, with the status bar on: the Room and
    /// game windows in one group, then <paramref name="count"/> more entries
    /// beside the group.</summary>
    private string FileOfEntries(string fileName, string filler, int count)
    {
        var dir = Path.Combine(_dir, "somewhere else");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, fileName);
        File.WriteAllText(path,
            """{"ShowStatusBar":true,"DockTree":{"Kind":"proportional","Children":[{"Kind":"tooldock","Children":[{"Kind":"leaf","Id":"room"},{"Kind":"leaf","Id":"game-text"}]}"""
            + string.Concat(Enumerable.Repeat("," + filler, count))
            + "]}}");
        return path;
    }

    private static int Entries(DockNodeSnapshot? node)
        => node is null ? 0 : 1 + (node.Children?.Sum(Entries) ?? 0);

    private static string[] OpenPanels(MainWindowViewModel vm)
        => ((GenieDockFactory)vm.DockFactory!).OpenPanelIds().OrderBy(id => id).ToArray();

    [AvaloniaTheory]
    [InlineData(EmptyGroup)]
    [InlineData(Splitter)]
    public async Task A_file_at_the_entry_limit_saved_as_the_default_is_what_the_next_connect_gets(string filler)
    {
        const int limit = GenieDockFactory.MaxTreeNodes;
        var vm = NewVm();
        var profile = Connect(vm);
        var file = FileOfEntries("camp.json", filler, limit - 4);      // the root, the group, its two windows
        Assert.True(await vm.LoadLayoutFromFileAsync(file), LastLine(vm));

        SaveDefault(vm);

        Assert.Equal("camp", profile.DefaultLayoutName);
        Assert.Equal(limit, Entries(OwnLayouts(vm, profile).Load("camp")!.DockTree));

        // The next session: a new window on the same data, connected on the profile.
        var next = NewVm();
        var again = next.Profiles.Profiles.Single(p => p.Name == profile.Name);
        next.ConnectedProfile = again;
        next.SetProfileLayoutScope(again);
        next.ApplyDefaultLayoutForConnect(again);

        Assert.Equal(new[] { "game-text", "room" }, OpenPanels(next));
        // Saved again from there it has not grown, and it is still a file Browse takes.
        SaveDefault(next);
        Assert.Equal("camp", again.DefaultLayoutName);
        Assert.Equal(new[] { "camp" }, OwnLayouts(next, again).List().ToArray());
        Assert.Equal(limit, Entries(OwnLayouts(next, again).Load("camp")!.DockTree));
        var stored = Path.Combine(next.GetProfileConfigDir(again), "Layouts", "camp.json");
        Assert.True(await next.LoadLayoutFromFileAsync(stored), LastLine(next));
    }

    [AvaloniaTheory]
    [InlineData(EmptyGroup)]
    [InlineData(Splitter)]
    public async Task After_a_file_over_the_entry_limit_the_save_stores_what_was_on_screen(string filler)
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("save Hunting");
        var panels = OpenPanels(vm);
        var entries = Entries(vm.CaptureCurrentLayout().DockTree);

        Assert.False(await vm.LoadLayoutFromFileAsync(FileOfEntries("camp.json", filler, GenieDockFactory.MaxTreeNodes)));
        SaveDefault(vm);

        // Under the name it had, and nothing of the file.
        Assert.Equal("Hunting", profile.DefaultLayoutName);
        Assert.Equal(new[] { "Hunting" }, OwnLayouts(vm, profile).List().ToArray());
        var stored = OwnLayouts(vm, profile).Load("Hunting")!;
        Assert.Equal(entries, Entries(stored.DockTree));
        Assert.False(stored.ShowStatusBar);
        Assert.Equal(panels, OpenPanels(vm));
    }

    // ── a shared layout with the name of one of the profile's own ────────────
    // The Load Layout menu lists both. The window knew the loaded layout by its
    // name only, so with the shared "Hunting" on screen this save went over the
    // profile's "Hunting" and asked nothing.

    /// <summary>A shared "Hunting" with the status bar on, and one of the
    /// profile's own with it off, which is left on screen. Returns the
    /// profile's file.</summary>
    private static string TwoLayoutsNamedHunting(MainWindowViewModel vm, out ConnectionProfile profile)
    {
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("save global Hunting");        // before any profile is connected
        profile = Connect(vm);
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("save profile Hunting");
        return Path.Combine(vm.GetProfileConfigDir(profile), "Layouts", "Hunting.json");
    }

    private static void LoadFromMenu(MainWindowViewModel vm, string name, LayoutScope scope)
    {
        vm.RefreshLayoutListCommand.Execute().Subscribe();
        var entry = vm.SavedLayouts.First(i => i.Name == name && i.Scope == scope);
        vm.LoadLayoutCommand.Execute(entry).Subscribe();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void A_shared_layout_from_the_menu_does_not_replace_the_profiles_own_of_its_name()
    {
        var vm = NewVm();
        var ownFile = TwoLayoutsNamedHunting(vm, out var profile);
        var own = File.ReadAllText(ownFile);
        LoadFromMenu(vm, "Hunting", LayoutScope.Global);

        var asked = SaveDefault(vm);

        Assert.Empty(asked);
        Assert.Equal(own, File.ReadAllText(ownFile));
        Assert.Equal("Hunting 2", profile.DefaultLayoutName);
        Assert.True(OwnLayouts(vm, profile).Load("Hunting 2")!.ShowStatusBar);     // the shared arrangement
        Assert.Equal("[layout] saved 'Hunting 2' as this profile's default.", LastLine(vm));
    }

    [AvaloniaFact]
    public async Task The_shared_sets_own_file_browsed_does_not_replace_the_profiles_own_of_its_name()
    {
        // Load Layout ▸ Browse can pick the shared set's own Hunting.json. That
        // is the shared layout, as from the menu, and not the profile's.
        var vm = NewVm();
        var ownFile = TwoLayoutsNamedHunting(vm, out var profile);
        var own = File.ReadAllText(ownFile);

        Assert.True(await vm.LoadLayoutFromFileAsync(Path.Combine(DataDir, "Layouts", "Hunting.json")));
        var asked = SaveDefault(vm);

        Assert.Empty(asked);
        Assert.Equal(own, File.ReadAllText(ownFile));
        Assert.Equal("Hunting 2", profile.DefaultLayoutName);
        Assert.True(OwnLayouts(vm, profile).Load("Hunting 2")!.ShowStatusBar);     // the shared arrangement
    }

    [AvaloniaFact]
    public void The_second_save_goes_over_the_copy_the_first_made()
    {
        var vm = NewVm();
        TwoLayoutsNamedHunting(vm, out var profile);
        LoadFromMenu(vm, "Hunting", LayoutScope.Global);

        SaveDefault(vm);
        vm.Display.ShowStatusBar = false;                      // rearranged since the first save
        SaveDefault(vm);

        Assert.Equal("Hunting 2", profile.DefaultLayoutName);
        Assert.False(OwnLayouts(vm, profile).Load("Hunting 2")!.ShowStatusBar);
        Assert.Null(OwnLayouts(vm, profile).Load("Hunting 3"));
    }

    [AvaloniaFact]
    public void The_profiles_own_layout_from_the_menu_is_saved_over_as_before()
    {
        var vm = NewVm();
        TwoLayoutsNamedHunting(vm, out var profile);
        LoadFromMenu(vm, "Hunting", LayoutScope.Profile);
        vm.Display.ShowStatusBar = true;

        SaveDefault(vm);

        Assert.Equal("Hunting", profile.DefaultLayoutName);
        Assert.True(OwnLayouts(vm, profile).Load("Hunting")!.ShowStatusBar);
        Assert.Null(OwnLayouts(vm, profile).Load("Hunting 2"));
    }

    [AvaloniaFact]
    public void The_typed_load_takes_the_profiles_own_and_the_save_goes_over_it_and_not_the_shared_one()
    {
        var vm = NewVm();
        TwoLayoutsNamedHunting(vm, out var profile);
        var sharedFile = Path.Combine(DataDir, "Layouts", "Hunting.json");
        var shared = File.ReadAllText(sharedFile);
        vm.ResetLayoutCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.Display.ShowStatusBar);

        vm.HandleLayoutCommand("load Hunting");
        Assert.False(vm.Display.ShowStatusBar);                // the profile's own
        Assert.Equal("[layout] loaded 'Hunting'", LastLine(vm));
        vm.Display.ShowStatusBar = true;
        SaveDefault(vm);

        Assert.Equal("Hunting", profile.DefaultLayoutName);
        Assert.Equal(new[] { "Hunting" }, OwnLayouts(vm, profile).List().ToArray());
        Assert.True(OwnLayouts(vm, profile).Load("Hunting")!.ShowStatusBar);
        Assert.Equal(shared, File.ReadAllText(sharedFile));
    }

    [AvaloniaFact]
    public void A_layout_saved_to_the_shared_set_does_not_replace_the_profiles_own_of_its_name()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("save profile Hunting");
        var ownFile = Path.Combine(vm.GetProfileConfigDir(profile), "Layouts", "Hunting.json");
        var own = File.ReadAllText(ownFile);
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("save global Hunting");         // what is on screen is now the shared one

        SaveDefault(vm);

        Assert.Equal(own, File.ReadAllText(ownFile));
        Assert.Equal("Hunting 2", profile.DefaultLayoutName);
    }

    [AvaloniaFact]
    public void Save_Layout_As_to_the_shared_set_does_not_replace_the_profiles_own_of_its_name()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("save profile Hunting");
        var ownFile = Path.Combine(vm.GetProfileConfigDir(profile), "Layouts", "Hunting.json");
        var own = File.ReadAllText(ownFile);
        vm.Display.ShowStatusBar = true;
        SaveLayoutAs(vm, "Hunting", LayoutScope.Global);        // the menu's way to the shared set
        Assert.True(GlobalLayouts().Load("Hunting")!.ShowStatusBar);

        SaveDefault(vm);

        Assert.Equal(own, File.ReadAllText(ownFile));
        Assert.Equal("Hunting 2", profile.DefaultLayoutName);
        Assert.True(OwnLayouts(vm, profile).Load("Hunting 2")!.ShowStatusBar);
    }

    [AvaloniaFact]
    public void The_profiles_layout_deleted_while_on_screen_is_not_written_back_for_a_shared_namesake()
    {
        var vm = NewVm();
        var ownFile = TwoLayoutsNamedHunting(vm, out var profile);     // the profile's own is on screen
        vm.HandleLayoutCommand("delete Hunting");                      // the profile's own goes first
        Assert.False(File.Exists(ownFile));

        SaveDefault(vm);

        Assert.Equal("Default", profile.DefaultLayoutName);
        Assert.False(File.Exists(ownFile));
        Assert.NotNull(GlobalLayouts().Load("Hunting"));
    }

    [AvaloniaFact]
    public void A_layout_from_the_last_profiles_store_does_not_replace_the_next_profiles_namesake()
    {
        var vm = NewVm();
        Connect(vm, "Alpha");
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("save profile Hunting");        // Alpha's, and on screen
        var beta = vm.Profiles.Add("BetaDR", "h", 1, "acct", "pw", characterName: "Beta");
        var betaLayouts = OwnLayouts(vm, beta);
        var betas = vm.CaptureCurrentLayout();
        betas.Name = "Hunting";
        betas.ShowStatusBar = false;
        betaLayouts.Save(betas);
        var betaFile = Path.Combine(betaLayouts.Folder, "Hunting.json");
        var before = File.ReadAllText(betaFile);
        vm.ConnectedProfile = beta;                            // the window moves to Beta,
        vm.SetProfileLayoutScope(beta);                        // and Alpha's layout is still on screen

        SaveDefault(vm);

        Assert.Equal(before, File.ReadAllText(betaFile));
        Assert.Equal("Default", beta.DefaultLayoutName);
    }

    [AvaloniaTheory]
    [InlineData("a trailing separator")]
    [InlineData("a step up and back")]
    public void A_store_made_for_the_same_folder_spelled_another_way_is_the_same_store(string spelling)
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save profile Hunting");
        var folder = Path.Combine(vm.GetProfileConfigDir(profile), "Layouts");
        var same = new LayoutStore(spelling == "a trailing separator"
            ? folder + Path.DirectorySeparatorChar
            : Path.Combine(folder, "..", "Layouts"));
        vm.ApplyLayout(same.Load("Hunting")!, same);

        SaveDefault(vm);

        Assert.Equal("Hunting", profile.DefaultLayoutName);
        Assert.Equal(new[] { "Hunting" }, OwnLayouts(vm, profile).List().ToArray());
    }

    [AvaloniaFact]
    public void A_shared_layout_is_copied_to_a_profile_that_has_none_of_its_name()
    {
        // No namesake in the profile: the save makes the profile's own under
        // the shared layout's name, as it did, and leaves the shared one alone.
        var vm = NewVm();
        vm.HandleLayoutCommand("save global Hunting");
        var shared = File.ReadAllText(Path.Combine(DataDir, "Layouts", "Hunting.json"));
        var profile = Connect(vm);
        LoadFromMenu(vm, "Hunting", LayoutScope.Global);

        SaveDefault(vm);

        Assert.Equal("Hunting", profile.DefaultLayoutName);
        Assert.NotNull(OwnLayouts(vm, profile).Load("Hunting"));
        Assert.Equal(shared, File.ReadAllText(Path.Combine(DataDir, "Layouts", "Hunting.json")));
    }

    // ── the layout on screen has left its store ──────────────────────────────
    // Deleted or renamed elsewhere, it is no stored layout any
    // more. That is not "none loaded": what is on screen did not come from the
    // current default, so the save must not go over that one either.

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_layout_deleted_while_on_screen_does_not_go_over_the_profiles_default(bool sharedNamesake)
    {
        var vm = NewVm();
        ConnectionProfile profile;
        if (sharedNamesake)
            TwoLayoutsNamedHunting(vm, out profile);
        else
        {
            profile = Connect(vm);
            vm.Display.ShowStatusBar = false;
            vm.HandleLayoutCommand("save profile Hunting");
        }
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("save profile Town");
        vm.HandleLayoutCommand("default Town");
        Assert.Equal("Town", profile.DefaultLayoutName);
        var townFile = Path.Combine(vm.GetProfileConfigDir(profile), "Layouts", "Town.json");
        var town = File.ReadAllText(townFile);
        LoadFromMenu(vm, "Hunting", LayoutScope.Profile);      // on screen, status bar off
        vm.HandleLayoutCommand("delete Hunting");              // the profile's own

        SaveDefault(vm);

        Assert.Equal(town, File.ReadAllText(townFile));
        Assert.Equal("Default", profile.DefaultLayoutName);
        Assert.False(OwnLayouts(vm, profile).Load("Default")!.ShowStatusBar);     // what was on screen
        Assert.Null(OwnLayouts(vm, profile).Load("Hunting"));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_shared_layout_deleted_or_renamed_while_on_screen_does_not_go_over_the_profiles_default(bool rename)
    {
        var vm = NewVm();
        var ownFile = TwoLayoutsNamedHunting(vm, out var profile);
        vm.HandleLayoutCommand("default Hunting");             // the profile's own is its default
        Assert.Equal("Hunting", profile.DefaultLayoutName);
        var own = File.ReadAllText(ownFile);
        LoadFromMenu(vm, "Hunting", LayoutScope.Global);       // on screen, status bar on
        ManageLayouts(vm, manage =>
        {
            manage.Selected = manage.Entries.First(e => e.Name == "Hunting" && e.Scope == LayoutScope.Global);
            if (rename) manage.Rename("Camp");
            else manage.DeleteCommand.Execute().Subscribe();
        });
        Assert.Null(GlobalLayouts().Load("Hunting"));

        SaveDefault(vm);

        Assert.Equal(own, File.ReadAllText(ownFile));
        Assert.Equal(rename ? "Camp" : "Default", profile.DefaultLayoutName);
        Assert.True(OwnLayouts(vm, profile).Load(profile.DefaultLayoutName)!.ShowStatusBar);      // the shared arrangement
    }

    [AvaloniaFact]
    public void The_default_made_after_a_layout_left_its_store_is_saved_over_after_a_reset()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save profile Hunting");
        vm.HandleLayoutCommand("delete Hunting");
        SaveDefault(vm);                                       // a new one for what was on screen
        Assert.Equal("Default", profile.DefaultLayoutName);

        vm.ResetLayoutCommand.Execute().Subscribe();           // nothing loaded: the default is saved over
        Dispatcher.UIThread.RunJobs();
        vm.Display.ShowStatusBar = false;
        SaveDefault(vm);

        Assert.Equal("Default", profile.DefaultLayoutName);
        Assert.Equal(new[] { "Default" }, OwnLayouts(vm, profile).List().ToArray());
        Assert.False(OwnLayouts(vm, profile).Load("Default")!.ShowStatusBar);
        Assert.Equal("[layout] saved 'Default' as this profile's default.", LastLine(vm));
    }

    [AvaloniaTheory]
    [InlineData("the Load Layout menu", "Camp")]
    [InlineData("Save Layout As", "Camp")]
    [InlineData("a shipped layout loaded", "Town")]     // nothing of the profile's loaded: the default
    public void After_the_layout_on_screen_left_its_store_the_next_one_loaded_or_saved_is_what_the_save_goes_to(string next, string saved)
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("save profile Town");
        vm.HandleLayoutCommand("default Town");
        if (next == "the Load Layout menu") vm.HandleLayoutCommand("save profile Camp");
        vm.HandleLayoutCommand("save profile Hunting");        // on screen
        vm.HandleLayoutCommand("delete Hunting");
        Assert.StartsWith("Layout ", SaveAsSuggests(vm));      // seen to be gone

        if (next == "the Load Layout menu") LoadFromMenu(vm, "Camp", LayoutScope.Profile);
        else if (next == "Save Layout As") SaveLayoutAs(vm, "Camp");
        else vm.HandleLayoutCommand("load Shadowveil");
        vm.Display.ShowStatusBar = true;
        SaveDefault(vm);

        Assert.Equal(saved, profile.DefaultLayoutName);
        Assert.True(OwnLayouts(vm, profile).Load(saved)!.ShowStatusBar);
        Assert.Equal(new[] { saved, "Town" }.Distinct().ToArray(), OwnLayouts(vm, profile).List().ToArray());
    }

    // ── the default a connect applies ────────────────────────────────────────
    // It is then the loaded layout, from the store it was read from.

    /// <summary>A new window on the same data, connected on the saved profile
    /// as a connect applies the default layout. The status bar is as given
    /// before the connect.</summary>
    private MainWindowViewModel NextConnect(string profileName, bool statusBar, out ConnectionProfile profile)
    {
        var next = NewVm();
        next.Display.ShowStatusBar = statusBar;
        profile = next.Profiles.Profiles.Single(p => p.Name == profileName);
        next.ConnectedProfile = profile;
        next.SetProfileLayoutScope(profile);
        next.ApplyDefaultLayoutForConnect(profile);
        return next;
    }

    [AvaloniaFact]
    public void A_profile_default_that_only_the_shared_set_holds_is_applied_at_connect()
    {
        // The Connect dialog's Layout picker offers the shared layouts too.
        var vm = NewVm();
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("save global Hunting");
        var sharedFile = Path.Combine(DataDir, "Layouts", "Hunting.json");
        var shared = File.ReadAllText(sharedFile);
        Connect(vm).DefaultLayoutName = "Hunting";
        vm.SaveProfiles();

        var next = NextConnect("AlphaDR", statusBar: false, out var profile);

        Assert.True(next.Display.ShowStatusBar);                // the shared arrangement
        Assert.Equal("Hunting", SaveAsSuggests(next));
        SaveDefault(next);
        Assert.Equal("Hunting", profile.DefaultLayoutName);
        Assert.True(OwnLayouts(next, profile).Load("Hunting")!.ShowStatusBar);     // copied to the profile
        Assert.Equal(shared, File.ReadAllText(sharedFile));
    }

    [AvaloniaFact]
    public void The_global_default_at_connect_is_the_shared_layout_and_not_the_profiles_namesake()
    {
        var vm = NewVm();
        vm.Display.ShowStatusBar = true;
        vm.HandleLayoutCommand("save global Hunting");
        vm.HandleLayoutCommand("default Hunting");              // no profile yet: the global default
        var profile = Connect(vm);
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("save profile Hunting");         // not the profile's default
        vm.SaveProfiles();
        var ownFile = Path.Combine(vm.GetProfileConfigDir(profile), "Layouts", "Hunting.json");
        var own = File.ReadAllText(ownFile);

        var next = NextConnect("AlphaDR", statusBar: false, out var again);

        Assert.True(next.Display.ShowStatusBar);                // the shared arrangement
        Assert.Equal("Hunting", SaveAsSuggests(next));
        Assert.Empty(SaveDefault(next));
        Assert.Equal(own, File.ReadAllText(ownFile));
        Assert.Equal("Hunting 2", again.DefaultLayoutName);
        Assert.True(OwnLayouts(next, again).Load("Hunting 2")!.ShowStatusBar);
    }

    [AvaloniaFact]
    public void The_profiles_own_default_at_connect_is_saved_over_and_the_shared_namesake_left_alone()
    {
        var vm = NewVm();
        TwoLayoutsNamedHunting(vm, out _);
        vm.HandleLayoutCommand("default Hunting");              // the profile's own
        var sharedFile = Path.Combine(DataDir, "Layouts", "Hunting.json");
        var shared = File.ReadAllText(sharedFile);

        var next = NextConnect("AlphaDR", statusBar: true, out var profile);

        Assert.False(next.Display.ShowStatusBar);               // the profile's arrangement
        next.Display.ShowStatusBar = true;
        Assert.Empty(SaveDefault(next));
        Assert.Equal("Hunting", profile.DefaultLayoutName);
        Assert.Equal(new[] { "Hunting" }, OwnLayouts(next, profile).List().ToArray());
        Assert.True(OwnLayouts(next, profile).Load("Hunting")!.ShowStatusBar);
        Assert.Equal(shared, File.ReadAllText(sharedFile));
    }

    [AvaloniaFact]
    public void With_no_saved_profile_the_global_default_at_connect_is_saved_over()
    {
        var vm = NewVm();
        vm.Display.ShowStatusBar = false;
        vm.HandleLayoutCommand("save global Hunting");
        vm.HandleLayoutCommand("default Hunting");

        var next = NewVm();                                     // a connect on typed credentials
        next.Display.ShowStatusBar = true;
        next.SetProfileLayoutScope(null);
        next.ApplyDefaultLayoutForConnect(null);

        Assert.False(next.Display.ShowStatusBar);               // the shared arrangement
        next.Display.ShowStatusBar = true;
        Assert.Single(SaveDefault(next));                       // no saved profile: the menu asks first
        Assert.Equal("Hunting", next.Display.GlobalDefaultLayout);
        Assert.Equal(new[] { "Hunting" }, GlobalLayouts().List().ToArray());
        Assert.True(GlobalLayouts().Load("Hunting")!.ShowStatusBar);
    }

    // ── each way onto the screen, then gone from its store ───────────────────
    // Each way a layout comes on screen remembers the store it came from. With
    // none remembered, the save would write it back under its old name.

    /// <summary>Save Layout As, answered with <paramref name="name"/> in the profile's set
    /// or the one given.</summary>
    private static void SaveLayoutAs(MainWindowViewModel vm, string name, LayoutScope scope = LayoutScope.Profile)
    {
        using var dialog = vm.ShowLayoutSavePrompt.RegisterHandler(
            ctx => ctx.SetOutput(new LayoutSaveResult(name, scope)));
        vm.SaveLayoutAsCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Delete a layout in Manage Layouts, or rename it to "Camp".</summary>
    private static void DeleteOrRename(MainWindowViewModel vm, string name, LayoutScope scope, bool rename)
        => ManageLayouts(vm, manage =>
        {
            manage.Selected = manage.Entries.First(e => e.Name == name && e.Scope == scope);
            if (rename) manage.Rename("Camp");
            else manage.DeleteCommand.Execute().Subscribe();
        });

    [AvaloniaTheory]
    [InlineData("Save Layout As", false)]
    [InlineData("Save Layout As", true)]
    [InlineData("#layout load", false)]
    [InlineData("#layout load", true)]
    public void Deleting_or_renaming_the_loaded_profile_layout_does_not_overwrite_another_default(string route, bool rename)
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save profile Town");
        vm.HandleLayoutCommand("default Town");
        var townFile = Path.Combine(vm.GetProfileConfigDir(profile), "Layouts", "Town.json");
        var town = File.ReadAllText(townFile);
        if (route == "Save Layout As")
            SaveLayoutAs(vm, "Hunting");
        else
        {
            vm.HandleLayoutCommand("save profile Hunting");
            vm.ResetLayoutCommand.Execute().Subscribe();
            Dispatcher.UIThread.RunJobs();
            vm.HandleLayoutCommand("load Hunting");
        }
        DeleteOrRename(vm, "Hunting", LayoutScope.Profile, rename);

        SaveDefault(vm);

        Assert.Equal(rename ? "Camp" : "Default", profile.DefaultLayoutName);
        Assert.Equal(town, File.ReadAllText(townFile));
        Assert.Null(OwnLayouts(vm, profile).Load("Hunting"));
    }

    [AvaloniaTheory]
    [InlineData("the profile's", false)]
    [InlineData("the profile's", true)]
    [InlineData("the global", false)]
    [InlineData("the global", true)]
    public void Saving_a_deleted_or_renamed_shared_default_does_not_restore_its_old_name(string whose, bool rename)
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("save global Hunting");
        if (whose == "the global")
        {
            vm.HandleLayoutCommand("default Hunting");          // no profile yet
            Connect(vm);
        }
        else Connect(vm).DefaultLayoutName = "Hunting";       // picked in the Connect dialog
        vm.SaveProfiles();
        var next = NextConnect("AlphaDR", statusBar: false, out var profile);
        Assert.Equal("Hunting", SaveAsSuggests(next));         // on screen

        DeleteOrRename(next, "Hunting", LayoutScope.Global, rename);
        SaveDefault(next);

        Assert.Equal(rename ? "Camp" : "Default", profile.DefaultLayoutName);
        Assert.Null(OwnLayouts(next, profile).Load("Hunting"));
    }

    // ── a dialog opened and closed between ───────────────────────────────────
    // Whether the loaded layout is still in its store is asked at the save.
    // Save Layout As reads the name for its prompt; cancelled, it changes nothing.

    /// <summary>A second window on the same data, connected on the same saved profile.</summary>
    private MainWindowViewModel OtherWindow(ConnectionProfile profile)
    {
        var other = NewVm();
        var same = other.Profiles.Profiles.Single(p => p.Name == profile.Name);
        other.ConnectedProfile = same;
        other.SetProfileLayoutScope(same);
        return other;
    }

    [AvaloniaTheory]
    [InlineData("nothing")]
    [InlineData("Save Layout As opened and cancelled")]
    [InlineData("Manage Layouts opened and closed")]
    public void A_layout_another_window_deleted_and_saved_again_is_saved_over_whatever_was_opened_between(string between)
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.SaveProfiles();
        vm.HandleLayoutCommand("save profile Hunting");        // the profile's own, on screen
        var other = OtherWindow(profile);

        other.HandleLayoutCommand("delete Hunting");
        if (between == "Save Layout As opened and cancelled")
            Assert.StartsWith("Layout ", SaveAsSuggests(vm));  // gone just now
        else if (between == "Manage Layouts opened and closed")
            ManageLayouts(vm, _ => { });
        other.Display.ShowStatusBar = false;
        other.HandleLayoutCommand("save profile Hunting");
        vm.Display.ShowStatusBar = true;
        SaveDefault(vm);

        Assert.Equal("Hunting", profile.DefaultLayoutName);
        Assert.Equal(new[] { "Hunting" }, OwnLayouts(vm, profile).List().ToArray());
        Assert.True(OwnLayouts(vm, profile).Load("Hunting")!.ShowStatusBar);     // this window's arrangement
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
    }

    // ── Public #506: For <Character> or For All Characters ─────────────────

    /// <summary>The item is a submenu of the two, each bound to its command.</summary>
    [Fact]
    public void The_item_opens_For_Character_and_For_All_Characters()
    {
        var xaml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "MainWindow.axaml"));

        Assert.Matches(new Regex(
            @"Header=""Save _Default Layout""[^>]*>\s*<MenuItem Header=""\{Binding SaveDefaultForCharacterHeader\}""\s+" +
            @"Command=""\{Binding SaveDefaultLayoutForCharacterCommand\}""\s+IsVisible=""\{Binding CanSaveDefaultForCharacter\}""" +
            @"[^>]*/>\s*<MenuItem Header=""For _All Characters""\s+Command=""\{Binding SaveDefaultLayoutForAllCommand\}"""), xaml);
    }

    private static List<LayoutOverwriteQuestion> Run(MainWindowViewModel vm, ReactiveCommand<Unit, Unit> command)
    {
        var asked = new List<LayoutOverwriteQuestion>();
        using var confirm = vm.ConfirmLayoutOverwrite.RegisterHandler(ctx => { asked.Add(ctx.Input); ctx.SetOutput(true); });
        command.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();
        return asked;
    }

    [AvaloniaFact]
    public void For_Character_shows_only_with_a_saved_profile_connected_and_names_the_character()
    {
        var vm = NewVm();
        Assert.False(vm.CanSaveDefaultForCharacter);

        Connect(vm, "Renucci");

        Assert.True(vm.CanSaveDefaultForCharacter);
        Assert.Equal("For Renucci", vm.SaveDefaultForCharacterHeader);
    }

    [AvaloniaFact]
    public void An_underscore_in_the_name_is_shown_not_taken_as_an_access_key()
    {
        var vm = NewVm();
        Connect(vm, "Ka_Tor");

        Assert.Equal("For Ka__Tor", vm.SaveDefaultForCharacterHeader);
    }

    [AvaloniaFact]
    public void For_All_Characters_while_connected_sets_the_global_default_and_leaves_the_profiles_alone()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.Display.ShowStatusBar = false;

        var asked = Run(vm, vm.SaveDefaultLayoutForAllCommand);

        Assert.Empty(asked);   // the item says where it goes
        Assert.Equal("Default", vm.Display.GlobalDefaultLayout);
        Assert.False(GlobalLayouts().Load("Default")!.ShowStatusBar);
        Assert.True(string.IsNullOrEmpty(profile.DefaultLayoutName));
        Assert.Empty(OwnLayouts(vm, profile).List());
        Assert.Equal("[layout] saved 'Default' as the default for all characters.", LastLine(vm));
    }

    [AvaloniaFact]
    public void For_All_Characters_says_when_this_character_keeps_its_own_default()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save profile Camp");
        vm.HandleLayoutCommand("default Camp");
        var campBefore = File.ReadAllBytes(Path.Combine(OwnLayouts(vm, profile).Folder, "Camp.json"));

        Run(vm, vm.SaveDefaultLayoutForAllCommand);

        Assert.Equal("Camp", vm.Display.GlobalDefaultLayout);   // the name on screen, in the shared set
        Assert.NotNull(GlobalLayouts().Load("Camp"));
        Assert.Equal("Camp", ProfileOnDisk("AlphaDR").DefaultLayoutName);
        Assert.Equal(campBefore, File.ReadAllBytes(Path.Combine(OwnLayouts(vm, profile).Folder, "Camp.json")));
        Assert.Equal("[layout] saved 'Camp' as the default for all characters. This character keeps its own default, 'Camp'.",
            LastLine(vm));
    }

    [AvaloniaFact]
    public void For_Character_saves_the_profiles_default_without_asking()
    {
        var vm = NewVm();
        var profile = Connect(vm);

        var asked = Run(vm, vm.SaveDefaultLayoutForCharacterCommand);

        Assert.Empty(asked);
        Assert.Equal("Default", ProfileOnDisk("AlphaDR").DefaultLayoutName);
        Assert.Equal("Default", Assert.Single(OwnLayouts(vm, profile).List()));
        Assert.Equal(LayoutStore.ShippedDefaultLayoutName, vm.Display.GlobalDefaultLayout);
        Assert.Equal("[layout] saved 'Default' as this profile's default.", LastLine(vm));
    }

    [AvaloniaFact]
    public void For_All_Characters_with_nothing_connected_does_not_ask_either()
    {
        var vm = NewVm();

        var asked = Run(vm, vm.SaveDefaultLayoutForAllCommand);

        Assert.Empty(asked);
        Assert.Equal("Default", vm.Display.GlobalDefaultLayout);
        Assert.Equal("[layout] no profile connected — saved 'Default' as the global default.", LastLine(vm));
    }

    [AvaloniaFact]
    public void Typed_savedefault_global_sets_the_global_default_while_connected()
    {
        var vm = NewVm();
        var profile = Connect(vm);

        vm.HandleLayoutCommand("savedefault global");

        Assert.Equal("Default", vm.Display.GlobalDefaultLayout);
        Assert.True(string.IsNullOrEmpty(profile.DefaultLayoutName));
    }

    [AvaloniaFact]
    public void Typed_savedefault_profile_with_nothing_connected_saves_nothing_and_says_why()
    {
        var vm = NewVm();

        vm.HandleLayoutCommand("savedefault profile");

        Assert.Equal(LayoutStore.ShippedDefaultLayoutName, vm.Display.GlobalDefaultLayout);
        Assert.DoesNotContain(GlobalLayouts().List(), n => GlobalLayouts().HasUserCopy(n));
        Assert.Contains("no saved profile is connected", LastLine(vm));
        Assert.Contains("#layout savedefault global", LastLine(vm));
    }

    [AvaloniaFact]
    public void Typed_savedefault_profile_is_the_profiles_default()
    {
        var vm = NewVm();
        Connect(vm);

        vm.HandleLayoutCommand("SaveDefault PROFILE");

        Assert.Equal("Default", ProfileOnDisk("AlphaDR").DefaultLayoutName);
    }

    [AvaloniaFact]
    public void An_unknown_word_after_savedefault_gives_its_usage_and_saves_nothing()
    {
        var vm = NewVm();
        var profile = Connect(vm);

        vm.HandleLayoutCommand("savedefault everyone");

        Assert.Equal("[layout] usage: #layout savedefault [global|profile]", LastLine(vm));
        Assert.True(string.IsNullOrEmpty(profile.DefaultLayoutName));
        Assert.Equal(LayoutStore.ShippedDefaultLayoutName, vm.Display.GlobalDefaultLayout);
    }
    // ── public #533 case 2: Manage Layouts left open while another window
    // deletes the profile. Its writes read the list again first, so the
    // deletion stands instead of the profile being written back.

    private string ProfilesPath(MainWindowViewModel vm)
    {
        vm.SaveProfiles();
        return Directory.GetFiles(DataDir, "profiles.json", SearchOption.AllDirectories).Single();
    }

    private static void DeleteElsewhere(string path, ConnectionProfile profile)
    {
        var other = new ProfileStore();
        other.Load(path);
        other.Remove(profile.Id);
        Assert.True(other.Save(path));
    }

    private static string[] NamesOnDisk(string path)
    {
        var store = new ProfileStore();
        store.Load(path);
        return store.Profiles.Select(p => p.Name).ToArray();
    }

    [AvaloniaTheory]
    [InlineData("set")]
    [InlineData("delete")]
    [InlineData("rename")]
    public void Manage_Layouts_open_while_another_window_deletes_the_profile_does_not_write_it_back(string action)
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save profile hunting");
        vm.HandleLayoutCommand("default hunting");
        vm.HandleLayoutCommand("save profile camp");
        var path = ProfilesPath(vm);
        Assert.Contains(profile.Name, NamesOnDisk(path));

        string status = "";
        ManageLayouts(vm, manage =>
        {
            DeleteElsewhere(path, profile);     // while the dialog is open
            switch (action)
            {
                case "set":
                    Select(manage, "camp");
                    manage.SetDefaultCommand.Execute().Subscribe();
                    break;
                case "delete":
                    Select(manage, "hunting");
                    manage.DeleteCommand.Execute().Subscribe();
                    break;
                case "rename":
                    Select(manage, "hunting");
                    manage.Rename("hunting2");
                    break;
            }
            Dispatcher.UIThread.RunJobs();
            status = manage.Status;
        });

        Assert.DoesNotContain(profile.Name, NamesOnDisk(path));
        Assert.Contains(profile.Id, System.Text.Json.JsonSerializer.Deserialize<Guid[]>(File.ReadAllText(path + ".deleted"))!);
        Assert.Contains($"The profile '{profile.Name}' was deleted in another Genie window", status);
    }

    [AvaloniaFact]
    public void Manage_Layouts_Set_as_Default_still_saves_on_a_profile_that_was_not_deleted()
    {
        var vm = NewVm();
        var profile = Connect(vm);
        vm.HandleLayoutCommand("save profile camp");
        var path = ProfilesPath(vm);

        ManageLayouts(vm, manage =>
        {
            Select(manage, "camp");
            manage.SetDefaultCommand.Execute().Subscribe();
            Dispatcher.UIThread.RunJobs();
        });

        var store = new ProfileStore();
        store.Load(path);
        Assert.Equal("camp", store.Profiles.Single(p => p.Id == profile.Id).DefaultLayoutName);
    }
}
