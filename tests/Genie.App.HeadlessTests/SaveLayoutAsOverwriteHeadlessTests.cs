using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Layout ▸ Save Layout As asks before it writes over a layout that exists.
///
/// <para>The dialog opens with the loaded layout's name and OK is its default
/// button, so without the question Save Layout As followed by Enter replaced
/// that layout.</para>
/// </summary>
public class SaveLayoutAsOverwriteHeadlessTests : IDisposable
{
    private readonly string _dir;

    public SaveLayoutAsOverwriteHeadlessTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_saveasover_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private MainWindowViewModel NewVm() => new(startup: null, dataDirectoryOverride: Path.Combine(_dir, "data"));

    private string GlobalFile(string name) => Path.Combine(_dir, "data", "Layouts", name + ".json");

    private static LayoutSaveResult Global(string name) => new(name, LayoutScope.Global);

    /// <summary>Run Save Layout As as the menu does. Each opening of the dialog
    /// takes the next of <paramref name="answers"/> (Cancel once they run out),
    /// and the overwrite question is answered with <paramref name="replace"/>.</summary>
    private static (List<LayoutSavePrompt> Prompts, List<string> Questions) SaveAs(
        MainWindowViewModel vm, bool replace, params LayoutSaveResult[] answers)
    {
        var prompts   = new List<LayoutSavePrompt>();
        var questions = new List<string>();
        using var dialog = vm.ShowLayoutSavePrompt.RegisterHandler(ctx =>
        {
            prompts.Add(ctx.Input);
            ctx.SetOutput(prompts.Count <= answers.Length ? answers[prompts.Count - 1] : null);
        });
        using var confirm = vm.ConfirmLayoutOverwrite.RegisterHandler(ctx =>
        {
            Assert.Equal("Save Layout As", ctx.Input.Title);
            questions.Add(ctx.Input.Text);
            ctx.SetOutput(replace);
        });
        vm.SaveLayoutAsCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();
        return (prompts, questions);
    }

    [AvaloniaFact]
    public void A_new_name_is_saved_without_a_question()
    {
        var vm = NewVm();

        var (_, questions) = SaveAs(vm, replace: false, Global("fresh"));

        Assert.Empty(questions);
        Assert.True(File.Exists(GlobalFile("fresh")));
    }

    [AvaloniaFact]
    public void Accepting_the_loaded_layouts_name_asks_first()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("save global hunting");

        var (prompts, questions) = SaveAs(vm, replace: true, Global("hunting"));

        Assert.Equal("hunting", prompts[0].DefaultName);
        var question = Assert.Single(questions);
        Assert.Contains("'hunting'", question);
        Assert.Contains("global", question);
    }

    [AvaloniaFact]
    public void No_writes_nothing_and_opens_the_dialog_again_as_it_was()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("save global hunting");
        vm.HandleLayoutCommand("save global other");      // the loaded name is now "other"
        var before = File.ReadAllText(GlobalFile("hunting"));

        var (prompts, questions) = SaveAs(vm, replace: false, Global("hunting"));

        Assert.Single(questions);
        Assert.Equal(before, File.ReadAllText(GlobalFile("hunting")));
        Assert.Equal(2, prompts.Count);                   // the second opening was cancelled
        Assert.Equal("hunting", prompts[1].DefaultName);
        Assert.Equal(LayoutScope.Global, prompts[1].DefaultScope);
    }

    [AvaloniaFact]
    public void Yes_replaces_the_layout()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("save global hunting");
        var before = File.ReadAllText(GlobalFile("hunting"));

        var (prompts, questions) = SaveAs(vm, replace: true, Global("hunting"));

        Assert.Single(prompts);
        Assert.Single(questions);
        Assert.NotEqual(before, File.ReadAllText(GlobalFile("hunting")));   // SavedAt moved
    }

    [AvaloniaFact]
    public void After_no_another_name_is_saved_without_a_second_question()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("save global hunting");
        var before = File.ReadAllText(GlobalFile("hunting"));

        var (_, questions) = SaveAs(vm, replace: false, Global("hunting"), Global("hunting-two"));

        Assert.Single(questions);
        Assert.Equal(before, File.ReadAllText(GlobalFile("hunting")));
        Assert.True(File.Exists(GlobalFile("hunting-two")));
    }

    [AvaloniaFact]
    public void A_name_that_lands_on_the_same_file_asks_too()
    {
        var vm = NewVm();
        vm.HandleLayoutCommand("save global hunt_ing");
        var before = File.ReadAllText(GlobalFile("hunt_ing"));

        // '/' cannot be in a file name; the store writes it as '_'.
        var (_, questions) = SaveAs(vm, replace: false, Global("hunt/ing"));

        Assert.Single(questions);
        Assert.Equal(before, File.ReadAllText(GlobalFile("hunt_ing")));
    }

    [AvaloniaFact]
    public void A_shipped_layouts_name_asks_too()
    {
        var vm = NewVm();
        vm.RefreshLayoutListCommand.Execute().Subscribe();
        var shipped = vm.SavedLayouts.First(i => i.Name == "Shadowveil");
        vm.LoadLayoutCommand.Execute(shipped).Subscribe();
        Dispatcher.UIThread.RunJobs();

        var (_, questions) = SaveAs(vm, replace: false, Global("Shadowveil"));

        Assert.Single(questions);
        Assert.False(File.Exists(GlobalFile("Shadowveil")));
    }
}
