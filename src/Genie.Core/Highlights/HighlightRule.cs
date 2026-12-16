using System.Text.RegularExpressions;
using Genie.Core.Diagnostics;

namespace Genie.Core.Highlights;

public enum HighlightMatchType { String, Line, BeginsWith, Regex }

public sealed class HighlightRule
{
    private Regex?  _regex;
    private string? _hint;        // literal pre-filter for Regex match type
    private bool    _safe = true;

    public HighlightRule(string pattern, string foregroundColor, string backgroundColor = "",
                         HighlightMatchType matchType = HighlightMatchType.String,
                         bool caseSensitive = false, bool isEnabled = true, string className = "",
                         bool safe = true, string soundFile = "", string speak = "",
                         IEnumerable<string>? windows = null, bool multiLine = false)
    {
        Pattern         = pattern;
        ForegroundColor = foregroundColor;
        BackgroundColor = backgroundColor;
        MatchType       = matchType;
        CaseSensitive   = caseSensitive;
        IsEnabled       = isEnabled;
        ClassName       = className;
        SoundFile       = soundFile;
        Speak           = speak;
        Windows         = NormalizeWindows(windows);
        MultiLine       = multiLine;
        Rebuild(safe);
    }

    /// <summary>The windows this rule paints in, by canonical id ("main",
    /// "room", "mobs", "players", "objects", a stream id like "thoughts", a plugin window
    /// name). <b>Empty = every window</b> (the default, so existing and
    /// Genie 4-imported rules apply everywhere). Case-insensitive.</summary>
    public IReadOnlySet<string> Windows { get; private set; }

    /// <summary>Config layer this rule lives in (public #257) — which file it
    /// saves back to. Not serialized: scope IS the file it came from.</summary>
    public Persistence.RuleScope Scope { get; set; } = Persistence.RuleScope.Character;

    /// <summary>Replace the window scope (from the config panel). Empty clears
    /// it back to "every window".</summary>
    public void SetWindows(IEnumerable<string>? windows) => Windows = NormalizeWindows(windows);

    private static IReadOnlySet<string> NormalizeWindows(IEnumerable<string>? windows)
    {
        if (windows is null) return EmptyWindows;
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in windows)
            if (!string.IsNullOrWhiteSpace(w)) set.Add(w.Trim());
        return set.Count == 0 ? EmptyWindows : set;
    }

    private static readonly IReadOnlySet<string> EmptyWindows =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Does this rule paint in <paramref name="window"/>? True when the
    /// rule has no window restriction (empty = all) or explicitly lists it.</summary>
    public bool AppliesToWindow(string window) =>
        Windows.Count == 0 || Windows.Contains(window);

    public string             Pattern         { get; }
    public string             ForegroundColor { get; }
    public string             BackgroundColor { get; }
    public HighlightMatchType MatchType       { get; }
    /// <summary>Opt-in multi-line matching (public #22) — meaningful only for the
    /// <see cref="HighlightMatchType.Regex"/> match type. With the master toggle
    /// on, the pattern runs against the preceding lines joined to the current one
    /// (<c>^</c>/<c>$</c> per line); only the part of a match that falls on the
    /// CURRENT line is painted — earlier lines are never repainted. Fixed at
    /// construction because it changes how the regex is compiled.</summary>
    public bool               MultiLine       { get; }
    public bool               CaseSensitive   { get; }
    public bool               IsEnabled       { get; set; }
    public string             ClassName       { get; set; }
    /// <summary>Optional sound played when this highlight matches a line
    /// (resolved against SoundDir). Empty = silent.</summary>
    public string             SoundFile       { get; set; }
    /// <summary>Optional TTS when this highlight matches a line: empty = silent,
    /// <c>*</c> = speak the whole matched line, anything else = speak that text.
    /// Spoken urgent — it barges in over stream read-aloud.</summary>
    public string             Speak           { get; set; }

    public bool Matches(string line)
    {
        var cmp = CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return MatchType switch
        {
            HighlightMatchType.Regex      => RegexIsMatch(line, cmp),
            HighlightMatchType.BeginsWith => line.StartsWith(Pattern, cmp),
            _                             => line.Contains(Pattern, cmp),
        };
    }

    private bool RegexIsMatch(string line, StringComparison cmp)
    {
        if (_regex is null) return false;
        if (_safe && _hint is not null && !line.Contains(_hint, cmp)) return false;
        try { return RegexSafety.IsMatch(_regex, line); }
        catch (RegexMatchTimeoutException) { RegexSafety.ReportTimeout(PipelineStage.Highlights); return false; }
    }

    /// <summary>
    /// Returns the (start, length) of every span in <paramref name="line"/>
    /// this rule highlights. Empty if no match. Per match type (Genie 4 semantics):
    /// <list type="bullet">
    /// <item><c>String</c> — each occurrence of the text.</item>
    /// <item><c>Line</c> — the whole line when the text appears anywhere in it.</item>
    /// <item><c>BeginsWith</c> — the whole line when it starts with the text (public #400).</item>
    /// <item><c>Regex</c> — with capture groups, only the text each group 1..n
    /// matched; with none, the whole match (public #397). Use <c>(?:…)</c> for
    /// grouping that should not narrow the colour.</item>
    /// </list>
    /// A regex match with text whose groups all captured nothing yields one
    /// zero-length span, so callers still see that the rule matched (highlight
    /// sound / TTS) while no characters are painted. An empty match is no match.
    /// </summary>
    public IEnumerable<(int Start, int Length)> GetMatchPositions(string line)
    {
        if (string.IsNullOrEmpty(line) || string.IsNullOrEmpty(Pattern))
            yield break;

        var cmp = CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        switch (MatchType)
        {
            case HighlightMatchType.Regex:
                if (_regex is null) yield break;
                if (_safe && _hint is not null && !line.Contains(_hint, cmp)) yield break;
                // Materialise under the timeout guard so a catastrophic pattern
                // can't hang the render path; yield outside the try (C# rule).
                List<(int, int)>? spans = null;
                try
                {
                    foreach (Match m in RegexSafety.Matches(_regex, line))
                    {
                        if (!m.Success) continue;
                        if (m.Groups.Count > 1)
                        {
                            // Genie 4 (#397): colour only what the capture groups
                            // matched. An optional group that didn't take part has
                            // Success == false; skip it and empty captures.
                            var any = false;
                            for (int g = 1; g < m.Groups.Count; g++)
                            {
                                var grp = m.Groups[g];
                                if (!grp.Success || grp.Length == 0) continue;
                                (spans ??= new()).Add((grp.Index, grp.Length));
                                any = true;
                            }
                            // Matched, nothing to paint — but only when the match
                            // itself has text. A pattern that can match nothing at
                            // all ((x)*, (foo)?) succeeds empty on every line, and
                            // its sound / TTS must not fire on every line (#409 review).
                            if (!any && m.Length > 0) (spans ??= new()).Add((m.Index, 0));
                        }
                        else if (m.Length > 0)
                        {
                            (spans ??= new()).Add((m.Index, m.Length));
                        }
                    }
                }
                catch (RegexMatchTimeoutException) { RegexSafety.ReportTimeout(PipelineStage.Highlights); yield break; }
                if (spans is not null)
                    foreach (var s in spans) yield return s;
                yield break;

            case HighlightMatchType.Line:
                // Whole-line highlight if the line contains the pattern anywhere.
                if (line.Contains(Pattern, cmp))
                    yield return (0, line.Length);
                yield break;

            case HighlightMatchType.BeginsWith:
                // Genie 4 (#400): a line that starts with the text is coloured
                // whole, not just the prefix.
                if (line.StartsWith(Pattern, cmp))
                    yield return (0, line.Length);
                yield break;

            case HighlightMatchType.String:
            default:
                // All non-overlapping occurrences of the substring.
                int i = 0;
                while (i <= line.Length - Pattern.Length)
                {
                    int hit = line.IndexOf(Pattern, i, cmp);
                    if (hit < 0) yield break;
                    yield return (hit, Pattern.Length);
                    i = hit + Pattern.Length;
                }
                yield break;
        }
    }

    /// <summary>
    /// Multi-line variant of <see cref="GetMatchPositions"/> (public #22). Matches
    /// the joined buffer (earlier lines + newline + current line) and returns the
    /// spans of every match that touches the current line, CLIPPED to it and
    /// re-based so the offsets index the current line's own text. Regex match
    /// type only; anything else falls back to the single-line spans.
    /// </summary>
    public IEnumerable<(int Start, int Length)> GetMatchPositionsIn(string joined, int tailStart)
    {
        if (MatchType != HighlightMatchType.Regex)
        {
            foreach (var s in GetMatchPositions(joined[tailStart..])) yield return s;
            yield break;
        }
        if (_regex is null || string.IsNullOrEmpty(joined) || tailStart >= joined.Length) yield break;
        var cmp = CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (_safe && _hint is not null && !joined.Contains(_hint, cmp)) yield break;

        List<(int, int)>? spans = null;
        try
        {
            foreach (Match m in _regex.Matches(joined))
            {
                if (!m.Success || m.Length == 0) continue;
                if (!Genie.Core.Rules.LineRing.IntersectsTail(m.Index, m.Length, tailStart)) continue;
                var start = Math.Max(m.Index, tailStart) - tailStart;
                var end   = Math.Min(m.Index + m.Length, joined.Length) - tailStart;
                if (end > start) (spans ??= new()).Add((start, end - start));
            }
        }
        catch (RegexMatchTimeoutException) { RegexSafety.ReportTimeout(PipelineStage.Highlights); yield break; }
        if (spans is not null)
            foreach (var s in spans) yield return s;
    }

    /// <summary>(Re)build the regex (Regex match type only) with or without the
    /// safety match-timeout + literal pre-filter.</summary>
    internal void Rebuild(bool safe)
    {
        _safe = safe;
        if (MatchType != HighlightMatchType.Regex) { _regex = null; _hint = null; return; }
        var opts = RegexOptions.Compiled | (CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase)
                 | (MultiLine ? RegexOptions.Multiline : RegexOptions.None);
        try { _regex = RegexSafety.Build(Pattern, opts, safe); _hint = safe ? RegexSafety.LiteralHint(Pattern) : null; }
        catch { _regex = null; _hint = null; }
    }
}
