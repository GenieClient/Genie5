using System;
using System.IO;
using System.Threading.Tasks;
using Genie.App.Controls;
using Genie.App.ViewModels;
using Genie.Core;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// Copy on select in the game window: the wording of the notice shown after a
/// drag selection is copied on mouse release, and the game window's answer to
/// "is copy-on-select on?", which follows <c>#config copyonselect</c> live.
/// The mouse path itself is in the headless suite (CopyOnSelectHeadlessTests).
/// </summary>
public class CopyOnSelectTests
{
    [Fact]
    public void The_notice_says_how_many_characters_were_copied()
    {
        Assert.Equal("copied 11 chars to clipboard", LineSelection.CopyNoticeText("hello world"));
    }

    [Fact]
    public void One_character_is_a_char_not_chars()
    {
        Assert.Equal("copied 1 char to clipboard", LineSelection.CopyNoticeText("x"));
    }

    [Fact]
    public void A_line_break_between_two_lines_counts_as_one_character()
    {
        // Two lines of a drag selection are joined by a single line break.
        Assert.Equal("copied 5 chars to clipboard", LineSelection.CopyNoticeText("ab\ncd"));
    }

    [Theory]
    [InlineData("café", 4)]            // e + combining acute accent reads as one letter
    [InlineData("a\U0001F600b", 3)]          // an emoji is two UTF-16 units, one character
    public void Characters_are_counted_as_a_reader_sees_them(string copied, int expected)
    {
        Assert.Equal($"copied {expected} chars to clipboard", LineSelection.CopyNoticeText(copied));
    }

    // Before a session is attached the saved setting has not been read. A
    // window whose user turned it off must not copy in the meantime.
    [Fact]
    public void The_game_window_does_not_copy_on_select_before_a_session_is_attached()
    {
        ICopyOnSelectSwitch window = new GameTextViewModel();

        Assert.False(window.CopyOnSelect);
    }

    [Fact]
    public async Task A_setting_saved_as_off_holds_from_the_moment_the_session_is_attached()
    {
        var dir = Path.Combine(Path.GetTempPath(), "genie_copyonselect_tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var core = new GenieCore(dataDirectoryOverride: dir, gameThreadOverride: false);
        try
        {
            core.Config.SetSetting("copyonselect", "off");
            var window = new GameTextViewModel();
            Assert.False(window.CopyOnSelect);            // not attached: not read yet

            window.Attach(core);

            Assert.False(window.CopyOnSelect);            // attached: the saved setting
        }
        finally
        {
            await core.DisposeAsync();
            try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public async Task The_game_window_follows_the_copyonselect_setting_live()
    {
        var dir = Path.Combine(Path.GetTempPath(), "genie_copyonselect_tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var core = new GenieCore(dataDirectoryOverride: dir, gameThreadOverride: false);
        try
        {
            var window = new GameTextViewModel();
            window.Attach(core);
            Assert.True(window.CopyOnSelect);             // the default

            core.Config.SetSetting("copyonselect", "off");
            Assert.False(window.CopyOnSelect);            // no reconnect, no restart

            core.Config.SetSetting("copyonselect", "on");
            Assert.True(window.CopyOnSelect);
        }
        finally
        {
            await core.DisposeAsync();
            try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        }
    }
}
