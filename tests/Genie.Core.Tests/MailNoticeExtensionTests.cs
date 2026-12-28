using System;
using System.Collections.Generic;
using System.IO;
using Genie.Core.Extensions.Builtin;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// The mail-waiting tracker: the Rundmolen "you have mail" line (pasted from a
/// live session 2026-12-23) sets <c>$mailwaiting</c>, and the game's collect
/// success line (live session 2026-12-28), a sent MAIL REJECT, a dismiss or a
/// character switch clears it.
/// </summary>
public class MailNoticeExtensionTests
{
    // Verbatim from the live session.
    private const string Notice =
        "A monotone voice with a Dwarven accent interrupts your thoughts, \"The Rundmolen postal service " +
        "wishes to inform you that you have mail awaiting retrieval.\"";

    // Verbatim from the live session.
    private const string Collected =
        "You inquire with a mail clerk about picking up a parcel.  They disappear for a little while " +
        "before returning with a festively wrapped package, which they hand to you.";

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
    [InlineData("mail reject 3", true)]
    [InlineData("MAIL REJECT 12", true)]
    [InlineData("  mail rej 3", true)]
    [InlineData("mail collect 3", false)]
    [InlineData("mail check", false)]
    [InlineData("mail status", false)]
    [InlineData("mail send Naper", false)]
    [InlineData("say mail reject", false)]
    [InlineData("mailbox reject", false)]
    [InlineData("", false)]
    public void Only_a_reject_clears_on_the_send(string command, bool handled)
    {
        Assert.Equal(handled, MailNoticeExtension.IsMailReject(command));
    }

    [Theory]
    [InlineData(Collected, true)]
    [InlineData("You inquire with a mail clerk about picking up a parcel.  They disappear for a little while " +
                "before returning with a small envelope, which they hand to you.", true)]
    // Verbatim, 2026-12-28: the MAIL CHECK reply is not a collect.
    [InlineData("You hail down a mail clerk and ask if you have any parcels available for pickup.  After a brief " +
                "search, they return to you and say, \"Ah, yes.  It appears that you've got mail.\"", false)]
    [InlineData("If you'd like to pick up one of your parcels, you can MAIL COLLECT it now.", false)]
    // Verbatim, 2026-12-23: MAIL CHECK away from a post office.
    [InlineData("You'll need to head to an appropriate post office to check your mail.", false)]
    // The lead-in without the hand-over (what a failed collect could look like).
    [InlineData("You inquire with a mail clerk about picking up a parcel.", false)]
    [InlineData("Bob says, \"You inquire with a mail clerk about picking up a parcel.  They disappear for a " +
                "little while before returning with a box, which they hand to you.\"", false)]
    [InlineData("", false)]
    public void Only_the_collect_success_line_counts_as_collected(string line, bool collected)
    {
        Assert.Equal(collected, MailNoticeExtension.IsCollectSuccess(line));
    }

    [Fact]
    public void The_collect_success_line_clears_it()
    {
        var engine = NewEngine();
        int changed = 0;
        engine.OnGameLine(Notice);
        engine.MailNotice.Changed += () => changed++;

        engine.OnGameLine(Collected);

        Assert.False(engine.MailNotice.Waiting);
        Assert.Equal("0", engine.Globals[MailNoticeExtension.GlobalName]);
        Assert.Equal(1, changed);
    }

    [Fact]
    public void A_sent_collect_alone_does_not_clear_it()
    {
        var engine = NewEngine();
        engine.OnGameLine(Notice);

        // Sent away from a post office: the game refuses, nothing was collected.
        engine.MailNotice.NoteCommandSent("mail collect 458002080");
        engine.OnGameLine("You'll need to head to an appropriate post office to check your mail.");

        Assert.True(engine.MailNotice.Waiting);
        Assert.Equal("1", engine.Globals[MailNoticeExtension.GlobalName]);
    }

    [Fact]
    public void A_sent_reject_clears_it()
    {
        var engine = NewEngine();
        engine.OnGameLine(Notice);

        engine.MailNotice.NoteCommandSent("mail check");
        Assert.True(engine.MailNotice.Waiting);

        engine.MailNotice.NoteCommandSent("mail reject 3");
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
