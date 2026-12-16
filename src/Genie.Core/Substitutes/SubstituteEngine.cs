using System.Text.RegularExpressions;
using Genie.Core.Classes;
using Genie.Core.Diagnostics;
using Genie.Core.Rules;

namespace Genie.Core.Substitutes;

public sealed class SubstituteRule
{
    private Regex?  _regex;
    private string? _hint;
    private bool    _safe = true;
    private readonly StringComparison _cmp;

    public SubstituteRule(string pattern, string replacement, bool caseSensitive = false, bool isEnabled = true, string className = "", bool safe = true, bool wholeWord = false,
                          bool multiLine = false)
    {
        Pattern = pattern; Replacement = replacement; CaseSensitive = caseSensitive; IsEnabled = isEnabled; ClassName = className;
        WholeWord = wholeWord;
        MultiLine = multiLine;
        _cmp = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        _mayHaveVars = replacement.Contains('$');
        Rebuild(safe);
    }
    public string Pattern       { get; }
    public string Replacement   { get; }
    public bool   CaseSensitive { get; }
    public bool   IsEnabled     { get; set; }
    public string ClassName     { get; }

    /// <summary>
    /// Match only at word boundaries (public #245). A substitute for
    /// <c>take</c> should not rewrite the inside of <c>mistake</c>, and without
    /// this the only workaround was for the user to write the boundaries into
    /// the pattern themselves — which means knowing that the pattern is a regex
    /// at all, and that <c>#</c>b is the thing to reach for.
    /// </summary>
    public bool WholeWord { get; }

    /// <summary>
    /// Opt-in multi-line matching (public #22). With the master toggle on, the
    /// pattern runs against the preceding lines joined to the current one
    /// (<c>^</c>/<c>$</c> per line). For every match that touches the current
    /// line, ONLY the segment lying on the current line is replaced (with
    /// <c>$1</c>-style group references honoured); earlier lines — already on
    /// screen — are never rewritten. Fixed at construction because it changes
    /// how the regex is compiled.
    /// </summary>
    public bool MultiLine { get; }

    /// <summary>Config layer this rule lives in (public #257) — which file it
    /// saves back to. Not serialized: scope IS the file it came from.</summary>
    public Persistence.RuleScope Scope { get; set; } = Persistence.RuleScope.Character;

    /// <summary>True when the replacement text contains a <c>$</c>, so it MAY
    /// carry a global variable. Computed once at construction: the apply path
    /// runs per rule per line, and the overwhelming majority of replacements
    /// are literal text that must not pay for an expansion check.</summary>
    private readonly bool _mayHaveVars;

    public string Apply(string line) => Apply(line, expandVariables: null);

    /// <summary>
    /// Apply this rule. <paramref name="expandVariables"/> resolves
    /// <c>$globals</c> in the replacement text at match time (public #246) —
    /// replacing a name with <c>$charactername</c>, or tagging a line with
    /// <c>$roomid</c>. Null (or a replacement with no <c>$</c>) keeps the
    /// replacement literal, which is what every existing rule gets.
    /// </summary>
    public string Apply(string line, Func<string, string>? expandVariables)
    {
        if (_regex is null || !IsEnabled) return line;
        if (_safe && _hint is not null && !line.Contains(_hint, _cmp)) return line;

        // Expanded at MATCH time, not at rule-add time: the whole point is that
        // $roomid reads the room you are in now, not the one you were in when
        // you wrote the rule. Only reached when the replacement actually holds a
        // '$' AND this rule is about to fire.
        var replacement = _mayHaveVars && expandVariables is not null
            ? expandVariables(Replacement)
            : Replacement;

        try { return RegexSafety.Replace(_regex, line, replacement); }
        catch (RegexMatchTimeoutException) { RegexSafety.ReportTimeout(PipelineStage.Substitutes); return line; }
    }

    /// <summary>
    /// Multi-line variant of <see cref="Apply(string, Func{string,string}?)"/>
    /// (public #22). <paramref name="joined"/> is the preceding lines + newline +
    /// <paramref name="line"/>, whose first character sits at <paramref name="tailStart"/>.
    /// Returns the rewritten current line — or the very same <paramref name="line"/>
    /// reference when nothing changed, so callers' <c>ReferenceEquals</c>
    /// "unchanged" test keeps working.
    /// </summary>
    public string ApplyIn(string joined, int tailStart, string line, Func<string, string>? expandVariables)
    {
        if (_regex is null || !IsEnabled) return line;
        if (_safe && _hint is not null && !joined.Contains(_hint, _cmp)) return line;

        var replacement = _mayHaveVars && expandVariables is not null
            ? expandVariables(Replacement)
            : Replacement;

        try
        {
            System.Text.StringBuilder? sb = null;
            var cursor = tailStart;                       // next unconsumed index in `joined`
            foreach (Match m in _regex.Matches(joined))
            {
                if (!m.Success || m.Length == 0) continue;
                if (!LineRing.IntersectsTail(m.Index, m.Length, tailStart)) continue;
                var segStart = Math.Max(m.Index, tailStart);
                var segEnd   = m.Index + m.Length;
                sb ??= new System.Text.StringBuilder(line.Length + replacement.Length);
                sb.Append(joined, cursor, segStart - cursor);
                sb.Append(m.Result(replacement));
                cursor = segEnd;
            }
            if (sb is null) return line;
            sb.Append(joined, cursor, joined.Length - cursor);
            return sb.ToString();
        }
        catch (RegexMatchTimeoutException) { RegexSafety.ReportTimeout(PipelineStage.Substitutes); return line; }
    }

    internal void Rebuild(bool safe)
    {
        _safe = safe;
        var opts = RegexOptions.Compiled | (CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase)
                 | (MultiLine ? RegexOptions.Multiline : RegexOptions.None);
        // Whole-word wraps the WHOLE pattern in a non-capturing group before
        // anchoring it, so a pattern with alternation still means what it
        // looks like: "\b(?:cat|dog)\b", not "\bcat|dog\b" (which would anchor
        // only the first branch). The user's own capture groups keep their
        // numbers, because the wrapper does not capture.
        var pattern = WholeWord ? $@"\b(?:{Pattern})\b" : Pattern;
        try { _regex = RegexSafety.Build(pattern, opts, safe); _hint = safe ? RegexSafety.LiteralHint(Pattern) : null; }
        catch { _regex = null; _hint = null; }
    }
}

public sealed class SubstituteEngine
{
    private readonly List<SubstituteRule> _rules = new();
    // Copy-on-write iteration snapshot (#251): Apply runs per line on the game
    // loop (and, until the display workstream moves it, on the UI render path)
    // while rule mutations can come from the other thread (`#sub add` vs the
    // config panel / rule-file live reload). Iterating the List during a
    // mutation throws; the hot path iterates this stable array instead,
    // rebuilt after every mutation.
    private volatile SubstituteRule[] _snapshot = Array.Empty<SubstituteRule>();
    private void Resnap()
    {
        _snapshot = _rules.ToArray();
        _multiLineCount = _snapshot.Count(r => r.MultiLine);
    }

    // ── Multi-line matching (public #22) ───────────────────────────────────
    // Same staging discipline as the trigger / gag engines: the ring is touched
    // only inside Apply; toggle / depth / reset requests are applied there. The
    // ring holds lines AS DISPLAYED (after every substitute ran), because that
    // is the text the user is looking at when they write the pattern.
    private readonly LineRing _ring = new();
    private volatile int  _multiLineCount;
    private volatile int  _depth = LineRing.DefaultDepth;
    private volatile bool _resetHistory;
    private bool _multiLineEnabled;

    /// <summary>Master toggle (<c>#config multiline</c>). Off = multiline rules
    /// rewrite single-line only and no join is built. Turning it on resets the
    /// history so pre-toggle lines cannot complete a match.</summary>
    public bool MultiLineEnabled
    {
        get => _multiLineEnabled;
        set { if (_multiLineEnabled == value) return; _multiLineEnabled = value; if (value) ResetHistory(); }
    }

    /// <summary>Lines a multiline rule sees (<c>#config multilinedepth</c>), clamped 2–50.</summary>
    public int MultiLineDepth { get => _depth; set => _depth = LineRing.Clamp(value); }

    /// <summary>Forget buffered lines (connect / disconnect) — applied on the
    /// next <see cref="Apply"/>.</summary>
    public void ResetHistory() => _resetHistory = true;

    /// <summary>Diagnostic: how many joined buffers were built (0 while no
    /// multiline rule exists or the master toggle is off).</summary>
    public long MultiLineJoins { get; private set; }
    public IReadOnlyList<SubstituteRule> Rules => _rules;
    public ClassEngine? Classes { get; set; }

    /// <summary>Master enable (File ▸ Master Toggles / <c>#config substitutes</c>).
    /// When off, <see cref="Apply"/> returns lines untouched — rules stay loaded.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Resolves <c>$globals</c> in replacement text at match time
    /// (public #246). Set by <c>GenieCore</c> to the same expansion typed input
    /// and trigger actions use, so <c>$charactername</c> means the same thing
    /// everywhere. Null in a bare engine (tests, .cfg replay), which keeps
    /// replacements literal.</summary>
    public Func<string, string>? ExpandVariables { get; set; }

    private bool _safetyEnabled = true;
    /// <summary>When true, substitute regexes run with a match-timeout + literal
    /// pre-filter. Toggling rebuilds every rule.</summary>
    public bool SafetyEnabled
    {
        get => _safetyEnabled;
        set { if (_safetyEnabled == value) return; _safetyEnabled = value; foreach (var r in _rules) r.Rebuild(value); }
    }

    public SubstituteRule AddRule(string pattern, string replacement, bool caseSensitive = false, bool isEnabled = true, string className = "", bool wholeWord = false,
                                  bool multiLine = false)
    {
        var rule = new SubstituteRule(pattern, replacement, caseSensitive, isEnabled, className, _safetyEnabled, wholeWord, multiLine);
        _rules.Add(rule);
        Resnap();
        if (!string.IsNullOrEmpty(className)) Classes?.Ensure(className);
        return rule;
    }

    public bool RemoveRule(string pattern)
    {
        var removed = _rules.RemoveAll(r => r.Pattern == pattern) > 0;
        if (removed) Resnap();
        return removed;
    }

    public void Clear() { _rules.Clear(); Resnap(); }

    public string Apply(string line)
    {
        if (_resetHistory) { _resetHistory = false; _ring.Clear(); }
        if (_ring.Depth != _depth) _ring.Depth = _depth;

        var result = line;
        if (Enabled)
        {
            // The prefix (earlier lines + newline) is built lazily, once per
            // Apply, and only when a multiline rule exists AND the toggle is on.
            // Each multiline rule then joins it to the line AS REWRITTEN SO FAR,
            // so rules chain across the current line exactly as they do today.
            var multi = _multiLineEnabled && _multiLineCount > 0;
            string? prefix = null;
            foreach (var rule in _snapshot)
            {
                if (Classes is not null && !Classes.IsActive(rule.ClassName)) continue;
                if (multi && rule.MultiLine)
                {
                    if (prefix is null)
                    {
                        // Depth - 1 earlier lines + the current line = Depth lines,
                        // the same reach a trigger or gag of the same depth has.
                        prefix = _ring.Count == 0 ? string.Empty : _ring.JoinNewest(_ring.Depth - 1) + '\n';
                        MultiLineJoins++;
                    }
                    result = rule.ApplyIn(prefix + result, prefix.Length, result, ExpandVariables);
                }
                else result = rule.Apply(result, ExpandVariables);
            }
        }
        // Buffer what the user will SEE — gagged-later lines included, since
        // they still happened and later patterns may lean on them.
        _ring.Push(result);
        return result;
    }
}
