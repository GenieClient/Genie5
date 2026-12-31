namespace Genie.Core.Insights;

/// <summary>How much a finding should interrupt the player.</summary>
public enum InsightSeverity
{
    /// <summary>Worth knowing, no action required (mind lock, hot reload notice).</summary>
    Info,
    /// <summary>Something is being wasted — time, learning, or commands.</summary>
    Warning,
    /// <summary>Something is broken and grinding a failure loop.</summary>
    Problem,
}

/// <summary>
/// One Session Insights finding. Findings are produced only by built-in
/// detectors over the <see cref="SessionModel"/>; nothing leaves the machine.
/// <para>
/// <b>Advisory only:</b> <see cref="SuggestedActions"/>
/// are plain text for the player to read; no code path may feed them into
/// <c>Commands.ProcessInput</c> or the socket.
/// </para>
/// </summary>
/// <param name="Key">Stable dedupe key (e.g. <c>cmdfail:get war hammer</c>) —
/// one open finding per key; later detections update it in place.</param>
/// <param name="Severity">See <see cref="InsightSeverity"/>.</param>
/// <param name="Title">One-line statement of the problem — also the text of the
/// gaggable <c>[advisor]</c> line in the main window.</param>
/// <param name="Detail">Longer explanation for the panel.</param>
/// <param name="Evidence">The facts the detector cites (counts, times, sample
/// lines) — a finding without receipts is an opinion.</param>
/// <param name="SuggestedActions">Things the PLAYER might do, as text. Never
/// sent automatically.</param>
/// <param name="FirstSeen">When the key first fired this session.</param>
/// <param name="LastSeen">The most recent detector pass that still saw it.</param>
/// <param name="Occurrences">The detector's live metric (failure count, loop
/// visits, locked minutes) — not a tick counter.</param>
public sealed record InsightFinding(
    string Key,
    InsightSeverity Severity,
    string Title,
    string Detail,
    IReadOnlyList<string> Evidence,
    IReadOnlyList<string> SuggestedActions,
    DateTimeOffset FirstSeen,
    DateTimeOffset LastSeen,
    int Occurrences);
