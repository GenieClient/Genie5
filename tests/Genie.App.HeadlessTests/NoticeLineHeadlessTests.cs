using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.Settings;
using Genie.App.ViewModels;
using Genie.Core;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// How the Game window shows a line of a notice, such as a row of the flags
/// check at login (#562): in the mono font, and with Script text like the
/// <c>[genie]</c> line that heads it. The other kinds of local echo keep the
/// switch and the preset they had.
/// </summary>
public class NoticeLineHeadlessTests
{
    private static DisplaySettings Switches(bool script, bool echo) =>
        new() { ShowScriptText = script, ShowEchoText = echo };

    private const string Header = "[genie] flags check: these flag settings may not be supported";
    private const string Row    = "  ShowRoomID  OFF   Room titles in the game window omit the room number.";

    [AvaloniaFact]
    public void A_notice_line_is_set_in_the_mono_font()
    {
        var vm = new GameTextViewModel();
        vm.ShowLocalEcho(Row, EchoKind.Notice);
        vm.ShowLocalEcho("[genie] some other message", EchoKind.Message);

        Assert.Equal(Row, vm.Lines[0].Text);
        Assert.True(vm.Lines[0].Mono);
        Assert.Equal(TextLine.MonoFont, vm.Lines[0].Inlines.OfType<Run>().Single().FontFamily);
        Assert.False(vm.Lines[1].Mono);   // a plain message stays in the game font
    }

    [AvaloniaTheory]
    [InlineData(true,  false, 3)]   // Script text on, Echo text off: the whole notice
    [InlineData(false, true,  0)]   // the other way round: none of it
    public void Every_line_of_a_notice_follows_the_script_text_switch(bool script, bool echo, int shown)
    {
        var vm = new GameTextViewModel { DisplaySettings = Switches(script, echo) };
        vm.ShowLocalEcho(Header, EchoKind.Notice);
        vm.ShowLocalEcho("",     EchoKind.Notice);
        vm.ShowLocalEcho(Row,    EchoKind.Notice);

        Assert.Equal(shown, vm.Lines.Count);
    }

    [AvaloniaFact]
    public void A_typed_command_still_follows_the_echo_text_switch()
    {
        var vm = new GameTextViewModel { DisplaySettings = Switches(script: false, echo: true) };
        vm.ShowLocalEcho("look", EchoKind.Command);

        Assert.Equal("look", vm.Lines.Single().Text);
    }

    [AvaloniaTheory]
    [InlineData("a script's echo", EchoKind.ScriptEcho)]      // by its kind
    [InlineData("put north",       EchoKind.ScriptCommand)]
    [InlineData("[layout] saved",  EchoKind.Message)]         // by its bracketed tag
    public void Script_lines_and_tagged_messages_still_follow_the_script_text_switch(string text, EchoKind kind)
    {
        var hidden = new GameTextViewModel { DisplaySettings = Switches(script: false, echo: true) };
        hidden.ShowLocalEcho(text, kind);
        Assert.Empty(hidden.Lines);

        var shown = new GameTextViewModel { DisplaySettings = Switches(script: true, echo: false) };
        shown.ShowLocalEcho(text, kind);
        Assert.Equal(text, shown.Lines.Single().Text);
    }

    [AvaloniaTheory]
    [InlineData(EchoKind.Command,       EchoKindPresets.InputUser)]
    [InlineData(EchoKind.ScriptCommand, EchoKindPresets.InputOther)]
    [InlineData(EchoKind.ScriptEcho,    EchoKindPresets.ScriptEcho)]
    [InlineData(EchoKind.Message,       EchoKindPresets.ScriptEcho)]
    [InlineData(EchoKind.Notice,        EchoKindPresets.ScriptEcho)]
    public void A_local_echo_is_an_echo_line_with_the_preset_of_its_kind(EchoKind kind, string preset)
    {
        var vm = new GameTextViewModel();
        vm.ShowLocalEcho("some line", kind);

        var line = vm.Lines.Single();
        Assert.True(line.IsEcho);
        Assert.Equal(preset, line.EchoPreset);
    }

    [AvaloniaFact]
    public async Task The_kind_of_an_echo_reaches_the_window_from_the_core()
    {
        var dir = Path.Combine(Path.GetTempPath(), "genie_notice_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            await using var core = new GenieCore(dataDirectoryOverride: dir, gameThreadOverride: false);
            var window = new GameTextViewModel();
            window.Attach(core);

            core.Commands.ProcessInput("#echo hello", interactive: false);   // one of Genie's messages
            Dispatcher.UIThread.RunJobs();

            // Taken for a typed command (the first kind) it would have that preset.
            Assert.Equal(EchoKindPresets.ScriptEcho, window.Lines.Single().EchoPreset);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ } }
    }
}
