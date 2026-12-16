using System.Text.RegularExpressions;
using Genie.Core.Classes;
using Genie.Core.Commanding;
using Genie.Core.Rules;

namespace Genie.Core.Triggers;

public sealed class TriggerEngineFinal
{
    private readonly List<TriggerRule> _triggers = new();

    // Copy-on-write iteration snapshot. ProcessLine dispatches actions from
    // inside its own loop, and an action is free to edit the trigger list: the
    // community idiom `#trigger {stow crossbow} {…;#trigger remove {stow
    // crossbow}}` removes the very rule being fired. Enumerating the live List
    // there throws "Collection was modified" deterministically. Rule edits also
    // arrive off the pipeline thread — the Configuration panel, `#trigger add`,
    // and rule-file live reload's clear-then-rebuild, which is exactly what a
    // player editing triggers.json mid-combat does.
    //
    // The sibling engines (highlights, gags, substitutes) were given this same
    // treatment with the game-thread work; the trigger engine was the one left
    // on a live List. ScriptEngine.FireActions snapshots for the same reason.
    //
    // Semantics, deliberately: a rule removed by an action still fires for the
    // line in flight, and one added by an action does not. The set is fixed when
    // the line arrives, which is the only reading that stays stable while the
    // list is being rewritten underneath.
    private volatile TriggerRule[] _snapshot = Array.Empty<TriggerRule>();
    private void Resnap()
    {
        _snapshot = _triggers.ToArray();
        _multiLineCount = _snapshot.Count(t => t.MultiLine);
    }

    // ── Multi-line matching (public #22) ───────────────────────────────────
    // The ring is mutated ONLY inside ProcessLine (one evaluation thread), so
    // cross-thread requests — master toggle, depth, session reset — are staged
    // in volatile fields and applied at the top of the next ProcessLine.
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
    /// next <see cref="ProcessLine"/>.</summary>
    public void ResetHistory() => _resetHistory = true;

    /// <summary>Diagnostic: how many times a joined buffer was built. Stays 0
    /// while no multiline rule exists or the master toggle is off.</summary>
    public long MultiLineJoins { get; private set; }

    private readonly ICommandHost?     _host;
    private readonly CommandEngine?    _commandEngine;

    /// <summary>
    /// Construct with optional host + command engine. Both are only used when
    /// triggers fire (<see cref="ProcessLine"/>), so offline / draft instances
    /// for the Configuration dialog can pass nulls.
    /// </summary>
    public TriggerEngineFinal(ICommandHost? host = null, CommandEngine? commandEngine = null)
    { _host = host; _commandEngine = commandEngine; }

    public IReadOnlyList<TriggerRule> Triggers => _triggers;
    public ClassEngine? Classes { get; set; }

    /// <summary>Master enable (File ▸ Master Toggles / <c>#config triggers</c>).
    /// When off, <see cref="ProcessLine"/> fires nothing — rules stay loaded.</summary>
    public bool Enabled { get; set; } = true;

    private bool _safetyEnabled = true;
    /// <summary>When true, trigger regexes run with a match-timeout + literal
    /// pre-filter — the main guard against a catastrophic user pattern freezing
    /// the read thread. Toggling rebuilds every trigger's regex.</summary>
    public bool SafetyEnabled
    {
        get => _safetyEnabled;
        set { if (_safetyEnabled == value) return; _safetyEnabled = value; foreach (var t in _triggers) t.Rebuild(value); }
    }

    public TriggerRule AddTrigger(string pattern, string action, bool caseSensitive = false,
                                  bool isEnabled = true, string className = "", string soundFile = "",
                                  string speak = "", bool eval = false, bool matchAll = false,
                                  bool multiLine = false)
    {
        var trigger = new TriggerRule(pattern, action, caseSensitive, isEnabled, className, _safetyEnabled, soundFile, speak, eval, matchAll, multiLine);
        _triggers.Add(trigger);
        Resnap();
        if (!string.IsNullOrEmpty(className)) Classes?.Ensure(className);
        return trigger;
    }

    public bool RemoveTrigger(string pattern)
    {
        var removed = _triggers.RemoveAll(t => t.Pattern == pattern) > 0;
        if (removed) Resnap();
        return removed;
    }

    public void Clear() { _triggers.Clear(); Resnap(); }

    public bool SetEnabled(string pattern, bool isEnabled)
    {
        var t = _triggers.FirstOrDefault(t => t.Pattern == pattern);
        if (t is null) return false;
        t.IsEnabled = isEnabled;
        return true;
    }

    public void ProcessLine(string line, bool echoTriggerDebug = true)
    {
        // Ring upkeep runs even while the master enable is off so that
        // re-enabling triggers has context — a push is one reference store.
        if (_resetHistory) { _resetHistory = false; _ring.Clear(); }
        if (_ring.Depth != _depth) _ring.Depth = _depth;
        _ring.Push(line);

        if (!Enabled) return;
        // The joined buffer is built lazily, once per line, and only when at
        // least one multiline rule exists AND the master toggle is on.
        var multi = _multiLineEnabled && _multiLineCount > 0;
        string? joined = null; int tailStart = 0;

        foreach (var trigger in _snapshot)
        {
            if (!trigger.IsEnabled) continue;
            if (Classes is not null && !Classes.IsActive(trigger.ClassName)) continue;

            var useMulti = multi && trigger.MultiLine;
            if (useMulti && joined is null) { joined = _ring.Join(out tailStart); MultiLineJoins++; }

            if (trigger.MatchAll)
            {
                // #23 — fire the action once per match, each with its own $0..$n.
                var matches = useMulti ? trigger.SafeMatchAllIn(joined!, tailStart) : trigger.SafeMatchAll(line);
                if (matches.Count == 0) continue;
                // Alerts (sound + speak) are line-level notifications, so they
                // fire ONCE per line (on the first match); only the action repeats.
                FireAlerts(trigger, line, matches[0]);
                foreach (var m in matches) FireAction(trigger, m);
            }
            else
            {
                var match = useMulti ? trigger.SafeMatchIn(joined!, tailStart) : trigger.SafeMatch(line);
                if (match is null) continue;
                FireAlerts(trigger, line, match);
                FireAction(trigger, match);
            }
        }
    }

    /// <summary>Per-trigger SFX + TTS (line-level alerts). Sound rides the host's
    /// PlaySounds gate; "*" speaks the whole matched line, anything else the text
    /// with $0..$n expanded, urgent so it barges in over stream read-aloud.</summary>
    private void FireAlerts(TriggerRule trigger, string line, Match match)
    {
        if (!string.IsNullOrEmpty(trigger.SoundFile))
            _host?.PlaySound(trigger.SoundFile);
        if (!string.IsNullOrEmpty(trigger.Speak))
            _host?.Speak(trigger.Speak == "*" ? line : ExpandAction(trigger.Speak, match, trigger.MultiLine), urgent: true);
    }

    /// <summary>Expand $0..$n (and, opt-in #150, evaluate {…} blocks), then
    /// dispatch the action. Automated — not interactive, so a #var/#tvar in the
    /// action sets silently instead of echoing "Variable set:".</summary>
    private void FireAction(TriggerRule trigger, Match match)
    {
        var expandedAction = ExpandAction(trigger.Action, match, trigger.MultiLine);
        if (trigger.Eval) expandedAction = EvalBraces(expandedAction);
        if (_commandEngine is null) return;
        // Name the origin so `#config tracesends` can attribute the send (#306).
        using var _ = _commandEngine.PushOrigin("trigger");
        _commandEngine.ProcessInput(expandedAction, interactive: false);
    }

    /// <summary>Substitute <c>$0..$n</c>. For a multiline rule (public #22) a
    /// capture may span the join, so embedded newlines are flattened to a single
    /// space — otherwise a capture could smuggle a second command into the
    /// dispatched action.</summary>
    private static string ExpandAction(string action, Match match, bool flattenNewlines = false)
    {
        var result = action;
        for (var i = match.Groups.Count - 1; i >= 0; i--)
        {
            var value = match.Groups[i].Value;
            if (flattenNewlines && value.IndexOf('\n') >= 0)
                value = value.Replace("\r\n", " ").Replace('\n', ' ');
            result = result.Replace("$" + i, value);
        }
        return result;
    }

    /// <summary>
    /// Evaluate <c>{…}</c> expression blocks in a trigger action (#150). Resolves
    /// innermost-first so nested blocks compute inside-out, and expands any
    /// <c>$variables</c> inside a block (via the host) before evaluating — the
    /// same order as <c>#eval</c> (variables first, then the expression). A block
    /// that fails to evaluate is left as its literal inner text (braces dropped)
    /// rather than aborting the whole action. Runs only for eval-flagged rules.
    /// </summary>
    private string EvalBraces(string action)
    {
        // Bounded loop: each pass collapses one innermost {…}; the guard caps
        // pathological input (unbalanced braces stop the loop naturally).
        for (int guard = 0; guard < 100; guard++)
        {
            int close = action.IndexOf('}');
            if (close < 0) break;
            int open = action.LastIndexOf('{', close);
            if (open < 0) break;                     // stray '}' — leave the rest literal
            var inner    = action.Substring(open + 1, close - open - 1);
            var expanded = _host?.ExpandVariables(inner) ?? inner;
            string value;
            try   { value = Scripting.ScriptExpression.EvalString(expanded, new Scripting.ScriptInstance()); }
            catch { value = expanded; }              // malformed expr → literal inner text
            action = action[..open] + value + action[(close + 1)..];
        }
        return action;
    }
}
