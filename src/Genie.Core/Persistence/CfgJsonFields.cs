using Genie.Core.Aliases;
using Genie.Core.Gags;
using Genie.Core.Highlights;
using Genie.Core.Shunts;
using Genie.Core.Substitutes;
using Genie.Core.Triggers;

namespace Genie.Core.Persistence;

/// <summary>
/// Gives a rule list just replayed from a <c>.cfg</c> the settings its lines
/// cannot hold, from the <c>.json</c> beside it (public #460).
///
/// <para>A <c>.cfg</c> line is the Genie 4 command that adds the rule. It has
/// no place for whether the rule is switched on, for case sensitivity, or for
/// the windows a highlight is limited to; only the Configuration window sets
/// those, and it writes them to the <c>.json</c>. A <c>.cfg</c> beside a
/// <c>.json</c> is the one that loads, so every rule came back switched on,
/// case-insensitive and for all windows.</para>
///
/// <para>The <c>.cfg</c> still decides which rules there are. A rule takes the
/// <c>.json</c>'s settings only when the two describe the same rule: every
/// field a line does hold is equal. A rule typed again with another action or
/// colour is a new rule and loads as the line gives it.</para>
///
/// <para>Nothing here throws: a <c>.json</c> that is missing or cannot be read
/// leaves the list as the <c>.cfg</c> gave it.</para>
/// </summary>
public static class CfgJsonFields
{
    private const char Sep = '\u001f';

    private static string N(string? s) => s ?? string.Empty;

    /// <summary>A class slot left empty and the default class are the same class.</summary>
    private static string Class(string? s) =>
        string.IsNullOrEmpty(s) || s.Equals("default", StringComparison.OrdinalIgnoreCase) ? string.Empty : s;

    private static Dictionary<string, T> ByLine<T>(Func<List<T>> load, Func<T, string> key)
    {
        var map = new Dictionary<string, T>(StringComparer.Ordinal);
        try { foreach (var m in load()) map[key(m)] = m; }
        catch { /* no .json to go by: the .cfg stands as it is */ }
        return map;
    }

    // ── Triggers ─────────────────────────────────────────────────────────────

    private static string TriggerKey(string pattern, string action, string cls, string sound, string speak, bool eval, bool matchAll) =>
        string.Join(Sep, pattern, action, Class(cls), N(sound), N(speak), eval ? "1" : "0", matchAll ? "1" : "0");

    public static void Apply(TriggerEngineFinal engine, string jsonPath)
    {
        if (engine.Triggers.Count == 0) return;
        var saved = ByLine(() => new PersistenceService().LoadTriggers(jsonPath),
            m => TriggerKey(m.Pattern, m.Action, m.ClassName, m.SoundFile, m.Speak, m.Eval, m.MatchAll));
        if (saved.Count == 0) return;

        TriggerPersistenceModel? Find(TriggerRule r) =>
            saved.GetValueOrDefault(TriggerKey(r.Pattern, r.Action, r.ClassName, r.SoundFile, r.Speak, r.Eval, r.MatchAll));

        var rules = engine.Triggers.ToList();
        if (rules.Any(r => Find(r) is { } m && m.CaseSensitive != r.CaseSensitive))
        {
            // Case sensitivity is fixed when a rule is made, so the list is made again in order.
            engine.Clear();
            foreach (var r in rules)
            {
                var m = Find(r);
                engine.AddTrigger(r.Pattern, r.Action, m?.CaseSensitive ?? r.CaseSensitive,
                                  m?.IsEnabled ?? r.IsEnabled, r.ClassName, r.SoundFile, r.Speak,
                                  r.Eval, r.MatchAll, r.MultiLine).Scope = r.Scope;
            }
            return;
        }
        foreach (var r in rules)
            if (Find(r) is { } m) r.IsEnabled = m.IsEnabled;
    }

    // ── Highlights ───────────────────────────────────────────────────────────

    private static string HighlightKey(string pattern, string fg, string bg, HighlightMatchType type, string cls, string sound, string speak) =>
        string.Join(Sep, pattern, N(fg).ToLowerInvariant(), N(bg).ToLowerInvariant(), type.ToString(), Class(cls), N(sound), N(speak));

    private static HighlightMatchType TypeOf(HighlightPersistenceModel m) =>
        Enum.TryParse<HighlightMatchType>(m.MatchType, out var t) ? t
        : m.IsRegex ? HighlightMatchType.Regex : HighlightMatchType.String;

    public static void Apply(HighlightEngine engine, string jsonPath)
    {
        if (engine.Rules.Count == 0) return;
        var saved = ByLine(() => new PersistenceService().LoadHighlights(jsonPath),
            m => HighlightKey(m.Pattern, m.ForegroundColor, m.BackgroundColor, TypeOf(m), m.ClassName, m.SoundFile, m.Speak));
        if (saved.Count == 0) return;

        HighlightPersistenceModel? Find(HighlightRule r) =>
            saved.GetValueOrDefault(HighlightKey(r.Pattern, r.ForegroundColor, r.BackgroundColor, r.MatchType, r.ClassName, r.SoundFile, r.Speak));

        var rules = engine.Rules.ToList();
        if (rules.Any(r => Find(r) is { } m && m.CaseSensitive != r.CaseSensitive))
        {
            engine.Clear();
            foreach (var r in rules)
            {
                var m = Find(r);
                engine.AddRule(r.Pattern, r.ForegroundColor, r.BackgroundColor, r.MatchType,
                               m?.CaseSensitive ?? r.CaseSensitive, m?.IsEnabled ?? r.IsEnabled,
                               r.ClassName, r.SoundFile, r.Speak,
                               m is null ? r.Windows : m.Windows, r.MultiLine).Scope = r.Scope;
            }
            return;
        }
        foreach (var r in rules)
            if (Find(r) is { } m) { r.IsEnabled = m.IsEnabled; r.SetWindows(m.Windows); }
    }

    // ── Substitutes ──────────────────────────────────────────────────────────

    private static string SubstituteKey(string pattern, string replacement, string cls, bool wholeWord) =>
        string.Join(Sep, pattern, replacement, Class(cls), wholeWord ? "1" : "0");

    public static void Apply(SubstituteEngine engine, string jsonPath)
    {
        if (engine.Rules.Count == 0) return;
        var saved = ByLine(() => new PersistenceService().LoadSubstitutes(jsonPath),
            m => SubstituteKey(m.Pattern, m.Replacement, m.ClassName, m.WholeWord));
        if (saved.Count == 0) return;

        SubstitutePersistenceModel? Find(SubstituteRule r) =>
            saved.GetValueOrDefault(SubstituteKey(r.Pattern, r.Replacement, r.ClassName, r.WholeWord));

        var rules = engine.Rules.ToList();
        if (rules.Any(r => Find(r) is { } m && m.CaseSensitive != r.CaseSensitive))
        {
            engine.Clear();
            foreach (var r in rules)
            {
                var m = Find(r);
                engine.AddRule(r.Pattern, r.Replacement, m?.CaseSensitive ?? r.CaseSensitive,
                               m?.IsEnabled ?? r.IsEnabled, r.ClassName, r.WholeWord, r.MultiLine).Scope = r.Scope;
            }
            return;
        }
        foreach (var r in rules)
            if (Find(r) is { } m) r.IsEnabled = m.IsEnabled;
    }

    // ── Gags ─────────────────────────────────────────────────────────────────

    private static string GagKey(string pattern, string cls) => string.Join(Sep, pattern, Class(cls));

    public static void Apply(GagEngine engine, string jsonPath)
    {
        if (engine.Rules.Count == 0) return;
        var saved = ByLine(() => new PersistenceService().LoadGags(jsonPath), m => GagKey(m.Pattern, m.ClassName));
        if (saved.Count == 0) return;

        GagPersistenceModel? Find(GagRule r) => saved.GetValueOrDefault(GagKey(r.Pattern, r.ClassName));

        var rules = engine.Rules.ToList();
        if (rules.Any(r => Find(r) is { } m && m.CaseSensitive != r.CaseSensitive))
        {
            engine.Clear();
            foreach (var r in rules)
            {
                var m = Find(r);
                engine.AddRule(r.Pattern, m?.CaseSensitive ?? r.CaseSensitive,
                               m?.IsEnabled ?? r.IsEnabled, r.ClassName, r.MultiLine).Scope = r.Scope;
            }
            return;
        }
        foreach (var r in rules)
            if (Find(r) is { } m) r.IsEnabled = m.IsEnabled;
    }

    // ── Shunts ───────────────────────────────────────────────────────────────

    private static string ShuntKey(string pattern, string window, string cls, bool copy) =>
        string.Join(Sep, pattern, N(window), Class(cls), copy ? "1" : "0");

    public static void Apply(ShuntEngine engine, string jsonPath)
    {
        if (engine.Rules.Count == 0) return;
        var saved = ByLine(() => new PersistenceService().LoadShunts(jsonPath),
            m => ShuntKey(m.Pattern, m.Window, m.ClassName, m.Copy));
        if (saved.Count == 0) return;

        ShuntPersistenceModel? Find(ShuntRule r) =>
            saved.GetValueOrDefault(ShuntKey(r.Pattern, r.Window, r.ClassName, r.Copy));

        var rules = engine.Rules.ToList();
        if (rules.Any(r => Find(r) is { } m && m.CaseSensitive != r.CaseSensitive))
        {
            engine.Clear();
            foreach (var r in rules)
            {
                var m = Find(r);
                engine.AddRule(r.Pattern, r.Window, r.Copy, m?.CaseSensitive ?? r.CaseSensitive,
                               m?.IsEnabled ?? r.IsEnabled, r.ClassName).Scope = r.Scope;
            }
            return;
        }
        foreach (var r in rules)
            if (Find(r) is { } m) r.IsEnabled = m.IsEnabled;
    }

    // ── Aliases ──────────────────────────────────────────────────────────────

    /// <summary>An alias line holds the name and the expansion, so only the
    /// switch is taken. A typed alias load adds to what is loaded and clears
    /// nothing, so only the aliases the file made (<paramref name="fromFile"/>)
    /// are touched.</summary>
    public static void Apply(AliasEngine engine, string jsonPath, Func<AliasRule, bool> fromFile)
    {
        if (engine.Aliases.Count == 0) return;
        var saved = ByLine(() => new PersistenceService().LoadAliases(jsonPath),
            m => string.Join(Sep, m.Name, m.Expansion));
        if (saved.Count == 0) return;

        foreach (var a in engine.Aliases)
            if (fromFile(a) && saved.TryGetValue(string.Join(Sep, a.Name, a.Expansion), out var m))
                a.IsEnabled = m.IsEnabled;
    }
}
