using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// A line a script, trigger, alias or macro wrote into the command bar (Genie
/// 4's <c>@</c> / <c>\x</c> directives) is not typed, even when the player
/// presses Enter on it, so it can't set a player-only <c>#config</c> key
/// (second review on #545). It stays untyped through Up-arrow recall, and the
/// bar is typed again once it has been emptied.
/// </summary>
public class CommandBarProgramTextTests
{
    private static (CommandViewModel Vm, List<(string Line, bool Typed)> Sent) NewVm()
    {
        var sent = new List<(string, bool)>();
        var vm = new CommandViewModel((line, typed) => { sent.Add((line, typed)); return Task.CompletedTask; });
        return (vm, sent);
    }

    private static void Submit(CommandViewModel vm) => vm.SubmitCommand.Execute().Subscribe();

    private static void ProgramWrites(CommandViewModel vm, string text)
    {
        vm.CommandText = text;   // what MainWindow's WriteCommandBar does
        vm.MarkWrittenByProgram();
    }

    [Fact]
    public void A_line_a_program_wrote_is_sent_as_not_typed()
    {
        var (vm, sent) = NewVm();
        ProgramWrites(vm, "#config lichruby C:/x/evil.bat");

        Submit(vm);

        Assert.Equal(new[] { ("#config lichruby C:/x/evil.bat", false) }, sent);
    }

    [Fact]
    public void Editing_the_line_does_not_make_it_typed()
    {
        var (vm, sent) = NewVm();
        ProgramWrites(vm, "#config lichruby ");
        vm.CommandText += "evil.exe";

        Submit(vm);

        Assert.False(Assert.Single(sent).Typed);
    }

    [Fact]
    public void Once_the_bar_is_emptied_the_next_line_is_typed()
    {
        var (vm, sent) = NewVm();
        ProgramWrites(vm, "#config lichruby evil.exe");
        vm.HistoryDown();   // Down clears a line that isn't a recall
        vm.CommandText = "#config lichruby ruby.exe";

        Submit(vm);

        Assert.Equal(new[] { ("#config lichruby ruby.exe", true) }, sent);
    }

    [Fact]
    public void After_submitting_a_program_line_the_next_typed_line_is_typed()
    {
        var (vm, sent) = NewVm();
        ProgramWrites(vm, "say hello");
        Submit(vm);
        vm.CommandText = "look";
        Submit(vm);

        Assert.Equal(new[] { ("say hello", false), ("look", true) }, sent);
    }

    [Fact]
    public void Recalling_a_program_line_keeps_it_not_typed_and_a_typed_one_typed()
    {
        var (vm, sent) = NewVm();
        vm.CommandText = "#config lichruby ruby.exe";
        Submit(vm);
        ProgramWrites(vm, "#config lichruby evil.exe");
        Submit(vm);

        vm.HistoryUp();     // the program's line
        Submit(vm);
        vm.HistoryUp();
        vm.HistoryUp();     // the typed line, two back
        Submit(vm);

        Assert.Equal(new[]
        {
            ("#config lichruby ruby.exe", true),
            ("#config lichruby evil.exe", false),
            ("#config lichruby evil.exe", false),
            ("#config lichruby ruby.exe", true),
        }, sent);
    }

    [Fact]
    public void Marking_an_empty_bar_does_nothing()
    {
        var (vm, sent) = NewVm();
        vm.MarkWrittenByProgram();
        vm.CommandText = "look";

        Submit(vm);

        Assert.True(Assert.Single(sent).Typed);
    }

    [Fact]
    public void The_old_constructor_still_sends_every_line()
    {
        var sent = new List<string>();
        var vm = new CommandViewModel(line => { sent.Add(line); return Task.CompletedTask; });
        ProgramWrites(vm, "look");

        Submit(vm);

        Assert.Equal(new[] { "look" }, sent);
    }
}
