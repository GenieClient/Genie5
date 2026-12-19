using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Genie.Core.Connection;
using Genie.Core.Events;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// The connect-time flags check (#29) on a login of Genie's own. The game answers
/// nothing that is sent before its login text is out, so the <c>flags</c> sent at
/// <c>&lt;settingsInfo/&gt;</c> was dropped and the check never ran. It is sent at
/// the first prompt now. Through Lich the session is already live, and the probe
/// still goes out at once.
/// </summary>
public class FlagsCheckAtLoginTests
{
    private const string ReportHead =
        "<output class=\"mono\"/>\n" +
        "Usage\n" +
        "  FLAG {flag_name} {on|off}\n" +
        "  Flag            Status  Behavior for this setting\n";

    private const string StatusPromptOn =
        "  StatusPrompt       ON   Display status information in front of the prompt.\n";
    private const string StatusPromptOff =
        "  StatusPrompt       OFF  Do not display status information in front of the prompt.\n";

    private const string ReportFoot =
        "<output class=\"\"/>\n" +
        "For other setting options, see AVOID, SET, and TOGGLE.\n" +
        "<prompt time=\"2\">&gt;</prompt>\n";

    // The game's report, cut down. ShowRoomID differs from the verified
    // baseline, and so do flags the check no longer looks at: BattleBrief and
    // CombatBrief (#562) and StatusPrompt (#564).
    private const string Report =
        ReportHead +
        "  RoomNames          ON   Display the name of the room in which you are located.\n" +
        "  Description        ON   Display room descriptions.\n" +
        "  RoomBrief          OFF  Display the full text of the room description.\n" +
        "  BattleBrief        OFF  Display normal battle descriptions.\n" +
        "  CombatBrief        OFF  Display normal battle messages for yourself and others.\n" +
        "  MonsterBold        ON   Highlight monster names.\n" +
        StatusPromptOff +
        "  ShowRoomID         OFF  You are not seeing room IDs when LOOKing.\n" +
        ReportFoot;

    // The line the game sends after a report here, so a test can tell the report
    // has been read when no flags check line is expected.
    private const string AfterReport = "A bell tolls in the distance.";

    // Only BattleBrief, CombatBrief, ConciseThoughts and HidePreStrings are in
    // another state than the one recorded for #29. Genie itself does not read
    // the text they change, so nothing is said about them.
    private const string ReportOfFlagsOffTheList =
        ReportHead +
        "  RoomNames          ON   Display the name of the room in which you are located.\n" +
        "  Description        ON   Display room descriptions.\n" +
        "  RoomBrief          OFF  Display the full text of the room description.\n" +
        "  BattleBrief        OFF  Display normal battle descriptions.\n" +
        "  CombatBrief        OFF  Display normal battle messages for yourself and others.\n" +
        "  MonsterBold        ON   Highlight monster names.\n" +
        StatusPromptOn +
        "  ConciseThoughts    ON   Gweth messages will be shorter.\n" +
        "  HidePreStrings     ON   Removes OTHER players' titles from room LOOKs and the room window.\n" +
        "  HidePostStrings    OFF  Provides more elaborate LOOK and room window output from other players and creatures.\n" +
        "  ShowRoomID         ON   You are seeing approved room IDs when LOOKing.\n" +
        ReportFoot +
        AfterReport + "\n<prompt time=\"3\">&gt;</prompt>\n";

    // Every flag is in the other state than the one recorded for #29. The parser
    // reads a row's name and ON or OFF only: the descriptions of RoomNames,
    // Description and MonsterBold OFF are made up, the others are the game's.
    private const string ReportOfEveryFlagFlipped =
        ReportHead +
        "  RoomNames          OFF  Do not display the name of the room in which you are located.\n" +
        "  Description        OFF  Do not display room descriptions.\n" +
        "  RoomBrief          ON   Display room descriptions in shortened form.\n" +
        "  BattleBrief        OFF  Display normal battle descriptions.\n" +
        "  CombatBrief        OFF  Display normal battle messages for yourself and others.\n" +
        "  MonsterBold        OFF  Do not highlight monster names.\n" +
        StatusPromptOff +
        "  ConciseThoughts    ON   Gweth messages will be shorter.\n" +
        "  HidePreStrings     ON   Removes OTHER players' titles from room LOOKs and the room window.\n" +
        "  HidePostStrings    ON   Shortens room LOOK and room window output from other players and creatures.\n" +
        "  ShowRoomID         OFF  You are not seeing room IDs when LOOKing.\n" +
        ReportFoot;

    private enum Game { Login, LoginWithALatePrompt, LoginThatNeverComes, LoggedInByLich }

    /// <summary>A stand-in for the game. On a login of the client's own it does what
    /// DragonRealms does: it drops the client's first line and whatever follows
    /// within a moment, then sends its login text and a prompt, and from there
    /// answers <c>flags</c> with the report. With a late prompt, the login text
    /// comes half a second before the prompt and what the client sends in
    /// between is kept apart. Logged in by Lich, it answers from the start.</summary>
    private sealed class FakeGame : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _cts = new();
        private readonly object _gate = new();
        private readonly List<string> _dropped = new();
        private readonly List<string> _beforePrompt = new();
        private readonly List<string> _answered = new();
        private readonly string _report;
        private readonly Task _serving;

        public FakeGame(Game kind, string report)
        {
            _report = report;
            _listener.Start();
            _serving = ServeAsync(kind, _cts.Token);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public List<string> Dropped  { get { lock (_gate) return new List<string>(_dropped); } }
        public List<string> BeforePrompt { get { lock (_gate) return new List<string>(_beforePrompt); } }
        public List<string> Answered { get { lock (_gate) return new List<string>(_answered); } }

        private async Task ServeAsync(Game kind, CancellationToken ct)
        {
            try
            {
                using var client = await _listener.AcceptTcpClientAsync(ct);
                var stream = client.GetStream();
                Task Say(string text) => stream.WriteAsync(Encoding.ASCII.GetBytes(text), ct).AsTask();

                // Lines are pumped into a channel so a wait on one can time out
                // without cutting a read short.
                var lines = Channel.CreateUnbounded<string>();
                _ = Task.Run(async () =>
                {
                    try
                    {
                        using var reader = new StreamReader(stream, Encoding.UTF8);
                        while (await reader.ReadLineAsync(ct) is { } line)
                            lines.Writer.TryWrite(line.TrimStart('﻿'));
                    }
                    catch { /* the connection ended */ }
                    finally { lines.Writer.TryComplete(); }
                }, ct);

                if (kind != Game.LoggedInByLich)
                {
                    await Say("<settingsInfo/>\n");
                    Drop(await lines.Reader.ReadAsync(ct));
                    using var moment = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    if (kind != Game.LoginThatNeverComes) moment.CancelAfter(300);
                    try { while (true) Drop(await lines.Reader.ReadAsync(moment.Token)); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
                    if (kind == Game.LoginWithALatePrompt)
                    {
                        await Say("Welcome to the game.\n");
                        using var hold = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        hold.CancelAfter(500);
                        try { while (true) Early(await lines.Reader.ReadAsync(hold.Token)); }
                        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
                        await Say("<prompt time=\"1\">&gt;</prompt>\n");
                    }
                    else
                        await Say("Welcome to the game.\n<prompt time=\"1\">&gt;</prompt>\n");
                }

                while (true)
                {
                    var line = await lines.Reader.ReadAsync(ct);
                    if (line != "flags") continue;
                    lock (_gate) _answered.Add(line);
                    await Say(_report);
                }
            }
            catch (OperationCanceledException) { }
            catch (ChannelClosedException) { }
            catch (IOException) { }
        }

        private void Drop(string line) { lock (_gate) _dropped.Add(line); }
        private void Early(string line) { lock (_gate) _beforePrompt.Add(line); }

        public async ValueTask DisposeAsync()
        {
            await _cts.CancelAsync();
            _listener.Stop();
            try { await _serving; } catch { /* already reported by the test */ }
            _cts.Dispose();
        }
    }

    private sealed record Seen(List<string> Echoed, List<string> Notices, List<string> Text, List<string> Sent,
                               List<string> Dropped, List<string> BeforePrompt, List<string> Answered);

    private static async Task WaitFor(Func<bool> done, int ms = 15000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(ms);
        while (!done() && DateTime.UtcNow < deadline) await Task.Delay(15);
    }

    /// <summary>Connect a real core to the stand-in, wait until <paramref name="until"/>
    /// holds (or 15 s), then <paramref name="settleMs"/> more, and hand back what
    /// each side saw.</summary>
    private static async Task<Seen> ConnectAsync(Game kind, Func<Seen, bool> until,
                                                 bool flagsCheck = true, int settleMs = 400,
                                                 string report = Report)
    {
        var dir = Path.Combine(Path.GetTempPath(), "gc_flagslogin_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        await using var game = new FakeGame(kind, report);
        try
        {
            await using var core = new GenieCore(dataDirectoryOverride: dir, gameThreadOverride: false);
            core.Config.FlagsCheck = flagsCheck;
            var gate = new object();
            var echoed = new List<string>();
            var text = new List<string>();
            var sent = new List<string>();
            core.EchoLine += line => { lock (gate) echoed.Add(line); };
            var notices = new List<string>();
            core.ClassifiedEchoLine += (line, kind) => { if (kind == Genie.Core.EchoKind.Notice) lock (gate) notices.Add(line); };
            using var textSub = core.GameEvents.Subscribe(e => { if (e is TextEvent t) lock (gate) text.Add(t.Text); });
            using var sentSub = core.SentCommands.Subscribe(c => { lock (gate) sent.Add(c); });

            Seen Now()
            {
                lock (gate)
                    return new Seen(new List<string>(echoed), new List<string>(notices), new List<string>(text), new List<string>(sent),
                                    game.Dropped, game.BeforePrompt, game.Answered);
            }

            await core.ConnectAsync(new ConnectionConfig
            {
                Mode          = kind == Game.LoggedInByLich ? ConnectionMode.LichHeadless : ConnectionMode.DevReplay,
                LichHeadlessHost = "127.0.0.1",
                LichHeadlessPort = game.Port,
            });

            await WaitFor(() => until(Now()));
            await Task.Delay(settleMs);
            return Now();
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }

    private const string Header  = "[genie] flags check: these flag settings may not be supported";
    private const string HideLine = "  (To hide this notice type: #config flagscheck off)";

    // The notice is whole once its last line is out.
    private static bool Warned(Seen s) => s.Echoed.Contains(HideLine);

    /// <summary>The notice as echoed, from its header to its last line.</summary>
    private static List<string> Notice(Seen s)
    {
        var from = s.Echoed.IndexOf(Header);
        var to   = s.Echoed.IndexOf(HideLine);
        Assert.True(from >= 0 && to > from, "no whole notice among: " + string.Join(" | ", s.Echoed));
        return s.Echoed.GetRange(from, to - from + 1);
    }

    /// <summary>The flag rows of the notice: name and state.</summary>
    private static List<string> Rows(Seen s) =>
        Notice(s).Where(l => l.Contains(" ON ") || l.Contains(" OFF "))
                 .Select(l => string.Join(' ', l.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2)))
                 .ToList();

    [Fact]
    public async Task On_a_login_of_its_own_the_check_reads_the_report()
    {
        var seen = await ConnectAsync(Game.Login, Warned);

        Assert.Single(seen.Echoed, l => l.Contains("flags check"));
        // BattleBrief and CombatBrief are in the same report, in another state
        // than recorded, and are not named (#562).
        Assert.Equal(new[]
        {
            Header,
            "",
            "  ShowRoomID  OFF   Room titles in the game window omit the room number.",
            "",
            "  To change a flag type: flag ShowRoomID <on|off>",
            HideLine,
        }, Notice(seen));
    }

    [Fact]
    public async Task The_four_flags_off_the_list_give_no_line()
    {
        var seen = await ConnectAsync(Game.Login, s => s.Text.Contains(AfterReport),
                                      report: ReportOfFlagsOffTheList);

        Assert.Equal(new[] { "flags" }, seen.Answered);
        Assert.Contains(AfterReport, seen.Text);            // the report was read through
        Assert.DoesNotContain(seen.Echoed, l => l.Contains("flags check"));
    }

    [Fact]
    public async Task StatusPrompt_off_gives_no_line_either()
    {
        // With StatusPrompt OFF $prompt still gets the status letters (#564),
        // so the flag is off the list like the four.
        var seen = await ConnectAsync(Game.Login, s => s.Text.Contains(AfterReport),
                                      report: ReportOfFlagsOffTheList.Replace(StatusPromptOn, StatusPromptOff));

        Assert.Contains(AfterReport, seen.Text);            // the report was read through
        Assert.DoesNotContain(seen.Echoed, l => l.Contains("flags check"));
    }

    [Fact]
    public async Task Every_flag_still_checked_is_named_when_it_differs()
    {
        var seen = await ConnectAsync(Game.Login, Warned, report: ReportOfEveryFlagFlipped);

        // Those six and no other, each with its state.
        Assert.Equal(new[]
        {
            "RoomNames OFF", "Description OFF", "RoomBrief ON", "MonsterBold OFF",
            "HidePostStrings ON", "ShowRoomID OFF",
        }, Rows(seen));

        // Every row says what the flag does, and the columns line up: the state
        // ends and the text starts at the same place in each.
        var rows = Notice(seen).Where(l => l.Contains(" ON ") || l.Contains(" OFF ")).ToList();
        var textAt = "  HidePostStrings   ON   ".Length;
        Assert.All(rows, r =>
        {
            Assert.True(r.Length > textAt && r[textAt] != ' ' && r[textAt - 1] == ' ', r);
            Assert.Matches(@"^(OFF| ON)$", r.Substring(textAt - 6, 3));
            Assert.EndsWith(".", r);
        });
        Assert.Contains("  To change a flag type: flag RoomNames <on|off>", Notice(seen));
    }

    [Fact]
    public async Task Every_line_of_the_notice_is_marked_as_one()
    {
        // The window sets a line of that kind in the mono font and shows it
        // with Script text; a plain message would be neither for the rows.
        var seen = await ConnectAsync(Game.Login, Warned);

        Assert.Equal(6, Notice(seen).Count);   // header, blank, one row (ShowRoomID), blank, two closing lines
        Assert.Equal(Notice(seen), seen.Notices);
    }

    [Fact]
    public async Task The_probe_is_sent_once_and_after_the_login_text()
    {
        var seen = await ConnectAsync(Game.Login, Warned);

        Assert.Equal(new[] { "flags" }, seen.Answered);
        Assert.DoesNotContain("flags", seen.Dropped);
        Assert.Single(seen.Sent, c => c == "flags");   // the report ends in a second prompt
    }

    [Fact]
    public async Task The_probe_waits_for_the_prompt_not_for_the_login_text()
    {
        var seen = await ConnectAsync(Game.LoginWithALatePrompt, Warned);

        Assert.Empty(seen.BeforePrompt);
        Assert.Equal(new[] { "flags" }, seen.Answered);
        Assert.Single(seen.Echoed, l => l.Contains("flags check"));
    }

    [Fact]
    public async Task Nothing_is_sent_for_the_check_while_the_login_text_is_not_out()
    {
        var seen = await ConnectAsync(Game.LoginThatNeverComes, s => s.Dropped.Count > 0);

        Assert.Equal(new[] { "look" }, seen.Dropped);
        Assert.DoesNotContain("flags", seen.Sent);
    }

    [Fact]
    public async Task The_report_itself_is_not_shown()
    {
        var seen = await ConnectAsync(Game.Login, Warned);

        Assert.Equal(new[] { "flags" }, seen.Answered);        // a report did come
        Assert.Contains("Welcome to the game.", seen.Text);
        Assert.DoesNotContain(seen.Text, l => l.Contains("RoomBrief") || l.Contains("For other setting options"));
    }

    [Fact]
    public async Task With_the_check_switched_off_no_flags_is_sent()
    {
        var seen = await ConnectAsync(Game.Login, s => s.Text.Contains("Welcome to the game."), flagsCheck: false);

        Assert.DoesNotContain("flags", seen.Sent);
        Assert.Empty(seen.Answered);
    }

    [Fact]
    public async Task Through_Lich_the_probe_still_goes_out_at_once()
    {
        // No login text and no prompt come first here: Lich logged in before.
        var seen = await ConnectAsync(Game.LoggedInByLich, Warned);

        Assert.Equal(new[] { "flags" }, seen.Answered);
        Assert.Single(seen.Echoed, l => l.Contains("flags check"));
    }
}
