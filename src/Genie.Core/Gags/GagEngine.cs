using System.Text.RegularExpressions;
using Genie.Core.Classes;
using Genie.Core.Diagnostics;
using Genie.Core.Rules;

namespace Genie.Core.Gags;

public sealed class GagRule
{
    private Regex?  _regex;
    private string? _hint;          // literal pre-filter (null = none)
    private bool    _safe = true;
    private readonly StringComparison _cmp;

    public GagRule(string pattern, bool caseSensitive = false, bool isEnabled = true, string className = "", bool safe = true,
                   bool multiLine = false)
    {
        Pattern = pattern; CaseSensitive = caseSensitive; IsEnabled = isEnabled; ClassName = className; MultiLine = multiLine;
        _cmp = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        Rebuild(safe);
    }
    public string Pattern       { get; }
    public bool   CaseSensitive { get; }
    public bool   IsEnabled     { get; set; }
    public string ClassName     { get; }
    /// <summary>Opt-in multi-line matching (public #22): with the master toggle
    /// on, the pattern runs against the engine's joined line buffer (<c>^</c>/<c>$</c>
    /// per line) and gags the CURRENT line when a match touches it. Lines already
    /// on screen are never retro-gagged. Fixed at construction — it changes how
    /// the regex is compiled.</summary>
    public bool   MultiLine     { get; }
    /// <summary>Config layer this rule lives in (public #257) — which file it
    /// saves back to. Not serialized: scope IS the file it came from.</summary>
    public Persistence.RuleScope Scope { get; set; } = Persistence.RuleScope.Character;

    public bool Matches(string line)
    {
        if (_regex is null || !IsEnabled) return false;
        // Cheap literal gate before the regex engine runs.
        if (_safe && _hint is not null && !line.Contains(_hint, _cmp)) return false;
        try { return RegexSafety.IsMatch(_regex, line); }
        catch (RegexMatchTimeoutException) { RegexSafety.ReportTimeout(PipelineStage.Gags); return false; }
    }

    /// <summary>Multi-line variant of <see cref="Matches"/> (public #22): true when
    /// any match in the joined buffer touches the tail (current) line.</summary>
    public bool MatchesIn(string joined, int tailStart)
    {
        if (_regex is null || !IsEnabled) return false;
        if (_safe && _hint is not null && !joined.Contains(_hint, _cmp)) return false;
        try
        {
            for (var m = _regex.Match(joined); m.Success; m = m.NextMatch())
                if (LineRing.IntersectsTail(m.Index, m.Length, tailStart)) return true;
            return false;
        }
        catch (RegexMatchTimeoutException) { RegexSafety.ReportTimeout(PipelineStage.Gags); return false; }
    }

    /// <summary>(Re)build the regex with or without the safety match-timeout.</summary>
    internal void Rebuild(bool safe)
    {
        _safe = safe;
        var opts = RegexOptions.Compiled | (CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase)
                 | (MultiLine ? RegexOptions.Multiline : RegexOptions.None);
        try { _regex = RegexSafety.Build(Pattern, opts, safe); _hint = safe ? RegexSafety.LiteralHint(Pattern) : null; }
        catch { _regex = null; _hint = null; }
    }
}

public sealed class GagEngine
{
    private readonly List<GagRule> _rules = new();
    // Copy-on-write iteration snapshot (#251): ShouldGag runs per line on the
    // game loop AND on the UI render path while rule mutations can come from
    // the other thread. The hot path iterates this stable array, rebuilt after
    // every mutation.
    private volatile GagRule[] _snapshot = Array.Empty<GagRule>();
    private void Resnap()
    {
        _snapshot = _rules.ToArray();
        _multiLineCount = _snapshot.Count(r => r.MultiLine);
    }

    // ── Multi-line matching (public #22) ───────────────────────────────────
    // Same staging discipline as TriggerEngineFinal: the ring is touched only
    // inside ShouldGag; toggle / depth / reset requests are applied there.
    private readonly LineRing _ring = new();
    private volatile int  _multiLineCount;
    private volatile int  _depth = LineRing.DefaultDepth;
    private volatile bool _resetHistory;
    private bool _multiLineEnabled;

    /// <summary>Master toggle (<c>#config multiline</c>). Off = multiline rules
    /// match single-line only and no join is built. Turning it on resets the
    /// history so pre-toggle lines cannot complete a match.</summary>
    public bool MultiLineEnabled
    {
        get => _multiLineEnabled;
        set { if (_multiLineEnabled == value) return; _multiLineEnabled = value; if (value) ResetHistory(); }
    }

    /// <summary>Lines a multiline rule sees (<c>#config multilinedepth</c>), clamped 2–50.</summary>
    public int MultiLineDepth { get => _depth; set => _depth = LineRing.Clamp(value); }

    /// <summary>Forget buffered lines (connect / disconnect) — applied on the
    /// next <see cref="ShouldGag"/>.</summary>
    public void ResetHistory() => _resetHistory = true;

    /// <summary>Diagnostic: how many joined buffers were built (0 while no
    /// multiline rule exists or the master toggle is off).</summary>
    public long MultiLineJoins { get; private set; }
    public IReadOnlyList<GagRule> Rules => _rules;
    public ClassEngine? Classes { get; set; }

    /// <summary>Master enable (File ▸ Master Toggles / <c>#config gags</c>).
    /// When off, <see cref="ShouldGag"/> never gags — rules stay loaded.</summary>
    public bool Enabled { get; set; } = true;

    private bool _safetyEnabled = true;
    /// <summary>When true, gag regexes run with a match-timeout + literal
    /// pre-filter. Toggling rebuilds every rule.</summary>
    public bool SafetyEnabled
    {
        get => _safetyEnabled;
        set { if (_safetyEnabled == value) return; _safetyEnabled = value; foreach (var r in _rules) r.Rebuild(value); }
    }

    public GagRule AddRule(string pattern, bool caseSensitive = false, bool isEnabled = true, string className = "",
                           bool multiLine = false)
    {
        var rule = new GagRule(pattern, caseSensitive, isEnabled, className, _safetyEnabled, multiLine);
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

    public bool ShouldGag(string line)
    {
        // Ring upkeep runs regardless of the verdict and of the master enable:
        // a gagged line still happened, and later patterns may depend on it.
        if (_resetHistory) { _resetHistory = false; _ring.Clear(); }
        if (_ring.Depth != _depth) _ring.Depth = _depth;
        _ring.Push(line);

        if (!Enabled) return false;
        var multi = _multiLineEnabled && _multiLineCount > 0;
        string? joined = null; int tailStart = 0;

        foreach (var rule in _snapshot)
        {
            if (Classes is not null && !Classes.IsActive(rule.ClassName)) continue;
            if (multi && rule.MultiLine)
            {
                if (joined is null) { joined = _ring.Join(out tailStart); MultiLineJoins++; }
                if (rule.MatchesIn(joined, tailStart)) return true;
            }
            else if (rule.Matches(line)) return true;
        }
        return false;
    }
}
