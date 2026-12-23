using System;
using System.Collections.Generic;
using System.IO;
using Genie.Core.Extensions.Builtin;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// The mail-waiting tracker: the Rundmolen "you have mail" line (pasted from a
/// live session 2026-12-23) sets <c>$mailwaiting</c>, and a sent MAIL COLLECT /
/// MAIL REJECT, a dismiss or a character switch clears it.
/// </summary>
public class MailNoticeExtensionTests
{
    // Verbatim from the live session.
    private const string Notice =
        "A monotone voice with a Dwarven accent interrupts your thoughts, \"The Rundmolen postal service " +
        "wishes to inform you that you have mail awaiting retrieval.\"";

    private static ScriptEngine NewEngine()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gc_mail_" + Guid.NewGuid().ToString("N"));
        return new ScriptEngine(dir, new TypeAheadSession(), sendCommand: _ => { }, echo: _ => { });
    }

    [Fact]
    public void Global_starts_at_zero()
    {
        var engine = NewEngine();
        Assert.False(engine.MailNotice.Waiting);
        Assert.Equal("0", engine.Globals[MailNoticeExtension.GlobalName]);
    }

    [Fact]
    public void The_notice_sets_the_flag_and_the_global_and_raises_Changed_once()
    {
        var engine = NewEngine();
        int changed = 0;
        engine.MailNotice.Changed += () => changed++;

        engine.OnGameLine(Notice);
        engine.OnGameLine(Notice);   // a repeat is not a second change

        Assert.True(engine.MailNotice.Waiting);
        Assert.Equal("1", engine.Globals[MailNoticeExtension.GlobalName]);
        Assert.Equal(1, changed);
    }

    [Theory]
    [InlineData("Bob says, \"The Rundmolen postal service wishes to inform you that you have mail awaiting retrieval.\"")]
    [InlineData("[You've got mail!  Most carousels (soon will) have an office!]")]
    [InlineData("You have mail awaiting retrieval.")]
    [InlineData("")]
    public void Other_lines_do_not_set_it(string line)
    {
        Assert.False(MailNoticeExtension.IsMailNotice(line));
    }

    [Theory]
    [InlineData("mail collect 3", true)]
    [InlineData("MAIL COLLECT 12", true)]
    [InlineData("  mail coll 3", true)]
    [InlineData("mail reject 3", true)]
    [InlineData("mail check", false)]
    [InlineData("mail status", false)]
    [InlineData("mail send Naper", false)]
    [InlineData("say mail collect", false)]
    [InlineData("mailbox collect", false)]
    [InlineData("", false)]
    public void Only_collect_and_reject_count_as_handled(string command, bool handled)
    {
        Assert.Equal(handled, MailNoticeExtension.IsMailHandled(command));
    }

    [Fact]
    public void A_sent_collect_clears_it()
    {
        var engine = NewEngine();
        engine.OnGameLine(Notice);

        engine.MailNotice.NoteCommandSent("mail check");
        Assert.True(engine.MailNotice.Waiting);

        engine.MailNotice.NoteCommandSent("mail collect 3");
        Assert.False(engine.MailNotice.Waiting);
        Assert.Equal("0", engine.Globals[MailNoticeExtension.GlobalName]);
    }

    [Fact]
    public void Dismiss_and_a_character_switch_clear_it()
    {
        var engine = NewEngine();
        var changes = new List<bool>();
        engine.MailNotice.Changed += () => changes.Add(engine.MailNotice.Waiting);

        engine.OnGameLine(Notice);
        engine.MailNotice.Dismiss();
        engine.OnGameLine(Notice);
        engine.Extensions.DispatchReset();

        Assert.False(engine.MailNotice.Waiting);
        Assert.Equal(new[] { true, false, true, false }, changes);
    }

    [Fact]
    public void A_wiped_globals_table_gets_the_global_back_at_the_next_prompt()
    {
        var engine = NewEngine();
        engine.OnGameLine(Notice);
        engine.Globals.Clear();

        engine.Extensions.DispatchPrompt();

        Assert.Equal("1", engine.Globals[MailNoticeExtension.GlobalName]);
    }
}
