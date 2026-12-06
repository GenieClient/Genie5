using System;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Layout ▸ Save Layout As opens with the name of the layout on screen.
///
/// <para>Genie 4's Save Layout As dialog came up with the loaded layout's file
/// name, so saving a changed arrangement back, or under a variant of the name,
/// took no retyping. Genie 5 always suggested "Layout" plus today's date. It
/// now suggests the last layout loaded or saved, and keeps the date for when
/// there is none.</para>
/// </summary>
public class SaveLayoutAsNameHeadlessTests : IDisposable
{
    private readonly string _dir;

    public SaveLayoutAsNameHeadlessTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_saveasname_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private MainWindowViewModel NewVm() => new(startup: null, dataDirectoryOverride: Path.Combine(_dir, "data"));

    /// <summary>Run Save Layout As as the menu does, answer the dialog (null =
    /// Cancel), and return the name the dialog was opened with.</summary>
    private static string SuggestedName(MainWindowViewModel vm, LayoutSaveResult? answer = null)
    {
        LayoutSavePrompt? seen = null;
        using var handler = vm.ShowLayoutSavePrompt.RegisterHandler(ctx =>
        {
            seen = ctx.Input;
            ctx.SetOutput(answer);
        });
        vm.SaveLayoutAsCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();

        Assert.True(seen is not null, "Save Layout As did not open its dialog");
        return seen!.DefaultName;
    }

    private static void AssertDateName(string name) =>
        Assert.Matches(new Regex(@"^Layout \d{4}-\d{2}-\d{2}$"), name);

    private static void LoadFromMenu(MainWindowViewModel vm, string name)
    {
        vm.RefreshLayoutListCommand.Execute().Subscribe();
        var entry = vm.SavedLayouts.First(i => i.Name == name);
        vm.LoadLayoutCommand.Execute(entry).Subscribe();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void With_no_layout_loaded_the_date_is_suggested_as_before()
    {
        AssertDateName(SuggestedName(NewVm()));
    }

    [AvaloniaFact]
    public void A_layout_loaded_from_the_menu_is_suggested()
    {
        var vm = NewVm();
        LoadFromMenu(vm, "Shadowveil");

        Assert.Equal("Shadowveil", SuggestedName(vm));
    }

    [AvaloniaFact]
    public void A_layout_loaded_with_the_typed_command_is_suggested()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("load Heirloom");

        Assert.Equal("Heirloom", SuggestedName(vm));
    }

    [AvaloniaFact]
    public void The_latest_load_wins()
    {
        var vm = NewVm();
        LoadFromMenu(vm, "Shadowveil");
        vm.HandleLayoutCommand("load Heirloom");

        Assert.Equal("Heirloom", SuggestedName(vm));
    }

    [AvaloniaFact]
    public void A_load_that_fails_leaves_the_suggestion_alone()
    {
        var vm = NewVm();
        LoadFromMenu(vm, "Shadowveil");

        vm.HandleLayoutCommand("load no such layout");

        Assert.Equal("Shadowveil", SuggestedName(vm));
    }

    [AvaloniaFact]
    public void After_saving_under_a_name_that_name_is_suggested()
    {
        var vm = NewVm();
        LoadFromMenu(vm, "Shadowveil");

        // Shadowveil is offered; the user types a variant and confirms.
        Assert.Equal("Shadowveil", SuggestedName(vm, new LayoutSaveResult("Shadowveil-two", LayoutScope.Global)));

        Assert.Equal("Shadowveil-two", SuggestedName(vm));
    }

    [AvaloniaFact]
    public void Cancelling_the_dialog_leaves_the_suggestion_alone()
    {
        var vm = NewVm();
        LoadFromMenu(vm, "Shadowveil");

        Assert.Equal("Shadowveil", SuggestedName(vm));   // Cancel
        Assert.Equal("Shadowveil", SuggestedName(vm));
    }

    [AvaloniaFact]
    public void A_layout_saved_with_the_typed_command_is_suggested()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("save global typed one");

        Assert.Equal("typed one", SuggestedName(vm));
    }

    [AvaloniaFact]
    public void After_reset_to_default_the_date_is_suggested_again()
    {
        var vm = NewVm();
        LoadFromMenu(vm, "Shadowveil");
        vm.ResetLayoutCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();

        AssertDateName(SuggestedName(vm));
    }
}
