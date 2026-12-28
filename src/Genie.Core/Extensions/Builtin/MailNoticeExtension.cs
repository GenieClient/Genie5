using System.Text.RegularExpressions;

namespace Genie.Core.Extensions.Builtin;

/// <summary>
/// Remembers that the Rundmolen postal service has announced waiting mail.
///
/// <para>The game says it once, in the main window:
/// <c>A monotone voice with a Dwarven accent interrupts your thoughts, "The
/// Rundmolen postal service wishes to inform you that you have mail awaiting
/// retrieval."</c> In a busy session that line scrolls away in seconds and
/// nothing else records it. This extension turns it into state: the
/// <c>$mailwaiting</c> script global (<c>1</c> / <c>0</c>) and a
/// <see cref="Changed"/> event the App shows as an Icon Bar chip.</para>
///
/// <para><b>When it clears.</b> On the game's own collect success line
/// (<c>You inquire with a mail clerk about picking up a parcel. … which they
/// hand to you.</c>, live session 2026-12-28), so a <c>MAIL COLLECT</c> sent
/// away from a post office or with a wrong stamp leaves the flag alone. The
/// reject success text has not been captured, so a sent <c>MAIL REJECT</c>
/// still clears it, as does an explicit <see cref="Dismiss"/>. The game's
/// "mailbox is empty" text has not been captured either: with several parcels
/// waiting the first collect clears the flag early, and the game's next notice
/// sets it again.</para>
///
/// <para>The flag lasts for the session and survives a same-character reconnect.
/// A character switch drops it (<see cref="OnReset"/>).</para>
/// </summary>
public sealed partial class MailNoticeExtension : IGameExtension
{
    /// <summary>The script global: <c>1</c> while mail is waiting, else <c>0</c>.</summary>
    public const string GlobalName = "mailwaiting";

    public string Name        => "MailNotice";
    public string Version     => "1.0";
    public string Description => "Remembers the Rundmolen 'you have mail' notice and exposes $mailwaiting.";
    public bool   Enabled     { get; set; } = true;

    private IExtensionHost? _host;
    private int _waiting;   // 0/1; written from the game thread and the send relay

    /// <summary>True from the game's notice until a parcel is collected, or the
    /// player rejects or dismisses.</summary>
    public bool Waiting => Volatile.Read(ref _waiting) == 1;

    /// <summary>Raised when <see cref="Waiting"/> flips, on whichever thread
    /// flipped it. Subscribers marshal to their own thread.</summary>
    public event Action? Changed;

    public void Initialize(IExtensionHost host)
    {
        _host = host;
        host.Globals[GlobalName] = "0";
    }

    /// <summary>Puts the global back if something emptied the globals table
    /// (a connect does), so a script never reads <c>$mailwaiting</c> undefined.</summary>
    public void OnPrompt()
    {
        if (_host is { } host && !host.Globals.ContainsKey(GlobalName))
            host.Globals[GlobalName] = Waiting ? "1" : "0";
    }

    public void Shutdown() { }

    public void OnGameLine(string line)
    {
        if (IsMailNotice(line)) Set(true);
        else if (Waiting && IsCollectSuccess(line)) Set(false);
    }

    /// <summary>Script-sent commands arrive here; typed ones arrive through
    /// <see cref="NoteCommandSent"/>, which the core feeds from the outbound
    /// stream. Both land in the same idempotent check.</summary>
    public void OnCommandSent(string command) => NoteCommandSent(command);

    /// <summary>Tell the tracker a command went to the game. Only a reject
    /// clears on the send (its success text is not captured); a collect waits
    /// for the game's success line in <see cref="OnGameLine"/>.</summary>
    public void NoteCommandSent(string? command)
    {
        if (Waiting && IsMailReject(command)) Set(false);
    }

    /// <summary>Clear the flag by hand (the chip's dismiss button).</summary>
    public void Dismiss() => Set(false);

    public void OnReset() => Set(false);

    private void Set(bool on)
    {
        var next = on ? 1 : 0;
        if (_host is not null) _host.Globals[GlobalName] = next == 1 ? "1" : "0";
        if (Interlocked.Exchange(ref _waiting, next) != next) Changed?.Invoke();
    }

    private const string NoticeText =
        "The Rundmolen postal service wishes to inform you that you have mail awaiting retrieval";
    private const string NoticeLeadIn = "interrupts your thoughts";

    /// <summary>True for the game's own notice. The words must follow the
    /// "interrupts your thoughts" lead-in, so a player who SAYs the sentence
    /// (<c>Bob says, "The Rundmolen postal service…"</c>) doesn't light the chip.</summary>
    public static bool IsMailNotice(string? line)
    {
        if (string.IsNullOrEmpty(line)) return false;
        var at = line.IndexOf(NoticeText, StringComparison.Ordinal);
        if (at < 0) return false;
        var leadIn = line.IndexOf(NoticeLeadIn, StringComparison.Ordinal);
        return leadIn >= 0 && leadIn < at;
    }

    private const string CollectLeadIn   = "You inquire with a mail clerk about picking up a parcel.";
    private const string CollectHandOver = "which they hand to you";

    /// <summary>True for the game's collect success line. It must open the line
    /// (so a quoted copy in speech doesn't count) and carry the hand-over, the
    /// part a failed collect would not have; the parcel's name in between varies.</summary>
    public static bool IsCollectSuccess(string? line)
    {
        if (string.IsNullOrEmpty(line)) return false;
        var text = line.AsSpan().TrimStart();
        return text.StartsWith(CollectLeadIn, StringComparison.Ordinal)
            && text.Contains(CollectHandOver, StringComparison.Ordinal);
    }

    /// <summary>True for a sent <c>MAIL REJECT …</c>, abbreviations included
    /// (<c>mail rej 3</c>).</summary>
    public static bool IsMailReject(string? command)
        => !string.IsNullOrEmpty(command) && RejectRegex().IsMatch(command);

    [GeneratedRegex(@"^\s*mail\s+rej[a-z]*\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RejectRegex();
}
