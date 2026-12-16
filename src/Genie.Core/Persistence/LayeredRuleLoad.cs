using Genie.Core.Aliases;
using Genie.Core.Classes;
using Genie.Core.Gags;
using Genie.Core.Highlights;
using Genie.Core.Macros;
using Genie.Core.Presets;
using Genie.Core.Shunts;
using Genie.Core.Substitutes;
using Genie.Core.Triggers;
using Genie.Core.Variables;

namespace Genie.Core.Persistence;

/// <summary>
/// The shared #257 load machinery for the nine cfg-capable rule types
/// (shunts joined the set with public #248).
/// <see cref="BuildEffectiveScope"/> resolves ONE directory's effective set —
/// its <c>.json</c> content with any coexisting <c>.cfg</c> replayed on top
/// through the real loaders (the .cfg stays the persisted truth for its dir,
/// exactly as the pre-#257 single-dir chain behaved). <see cref="ApplyLayered"/>
/// then merges a Global scope and an optional Character scope into target
/// engines with Character-over-Global precedence, tagging every applied rule
/// with its <see cref="RuleScope"/> so saves can split back to the right file.
/// Used by the App's connect-time load AND the Configuration dialog's draft
/// engines, so both always agree.
/// </summary>
public static class LayeredRuleLoad
{
    /// <summary>The profile's names over the shared ones. They take the place of
    /// the shared names the engine holds already, as from the load at start. A
    /// shared file that exists and can't be read leaves the held shared names.</summary>
    public static void LoadNames(NameHighlightEngine engine, PersistenceService persistence,
        string globalDir, string? profileDir)
    {
        var global    = EffectiveNames(globalDir, persistence, out var sharedRead);
        var character = profileDir is null ? [] : EffectiveNames(profileDir, persistence, out _);
        engine.ReplaceShared(ScopedRuleLoader.Layer(character, global, n => n.Name)
            .Select(entry => new NameRule(entry.Item.Name, entry.Item.ForegroundColor, entry.Item.BackgroundColor)
                { Scope = entry.Scope }), sharedRead);
    }

    /// <summary>
    /// One folder's names, as the other rule types resolve a folder (public
    /// #534): <c>names.json</c>, replaced by a coexisting <c>names.cfg</c> —
    /// <c>#names load</c> clears before it replays, as every rule loader does.
    /// The Genie 4 import and <c>#names save</c> write only the <c>.cfg</c>, so
    /// before this their names were gone after a restart. <paramref name="read"/>
    /// is false only when the folder's <c>.json</c> exists, can't be read, and
    /// there is no <c>.cfg</c> to stand in for it.
    /// </summary>
    internal static List<NameRule> EffectiveNames(string dir, PersistenceService persistence, out bool read)
    {
        read = persistence.TryLoadNames(Path.Combine(dir, "names.json"), out var models, out _);
        var names = models.Select(m => new NameRule(m.Name, m.ForegroundColor, m.BackgroundColor)).ToList();
        if (!File.Exists(Path.Combine(dir, "names.cfg"))) return names;

        var scratch = new NameHighlightEngine();
        CfgReplay.LoadInto(dir, names: scratch);
        read = true;
        return scratch.Rules.ToList();
    }

    /// <summary>
    /// One folder's preset colours (public #534): <c>presets.json</c>, then a
    /// coexisting <c>presets.cfg</c> over it id by id — <c>#preset load</c> sets
    /// the presets its lines name and leaves the rest, so the result is what a
    /// <c>#preset load</c> after the <c>.json</c> gives. Only the presets one of
    /// the two files sets are returned, not the stock palette.
    /// </summary>
    internal static List<PresetRule> EffectivePresets(string dir, PersistenceService persistence)
    {
        var models = persistence.LoadPresets(Path.Combine(dir, "presets.json"));
        var fromJson = models.Select(m => new PresetRule
        {
            Id = m.Id, ForegroundColor = m.ForegroundColor,
            BackgroundColor = m.BackgroundColor, HighlightLine = m.HighlightLine,
        }).ToList();
        if (!File.Exists(Path.Combine(dir, "presets.cfg"))) return fromJson;

        // A stock entry is tagged Global and every entry a file sets Character
        // (the #preset handler makes a fresh rule, whose scope defaults to it),
        // so what the files set is told apart from the palette afterwards.
        var scratch = new PresetEngine();
        foreach (var stock in scratch.Presets.Values) stock.Scope = RuleScope.Global;
        foreach (var p in fromJson) scratch.Apply(p);
        CfgReplay.LoadInto(dir, presets: scratch);
        return scratch.Presets.Values.Where(p => p.Scope == RuleScope.Character).ToList();
    }

    public static void LoadPresets(PresetEngine engine, PersistenceService persistence,
        string globalDir, string? profileDir)
    {
        var global    = EffectivePresets(globalDir, persistence);
        var character = profileDir is null ? [] : EffectivePresets(profileDir, persistence);
        foreach (var (preset, scope) in ScopedRuleLoader.Layer(character, global, p => p.Id))
        {
            engine.Apply(new PresetRule
            {
                Id = preset.Id, ForegroundColor = preset.ForegroundColor,
                BackgroundColor = preset.BackgroundColor, HighlightLine = preset.HighlightLine,
                Scope = scope,
            });
        }
    }

    /// <summary>One directory's effective rule engines (json + cfg-over-json).</summary>
    public sealed record EffectiveScope(
        HighlightEngine     Highlights,
        TriggerEngineFinal  Triggers,
        SubstituteEngine    Substitutes,
        GagEngine           Gags,
        AliasEngine         Aliases,
        MacroEngine         Macros,
        ClassEngine         Classes,
        VariableStore       Variables,
        ShuntEngine         Shunts)
    {
        // Connecting can still use the other rules. An editor must not
        // treat a failed or partial read as a complete list to save.
        internal HashSet<string> FailedFiles { get; } = new();
        public bool FailedToLoad(string fileName) => FailedFiles.Contains(fileName);
    }

    /// <summary>
    /// Load <paramref name="dir"/>'s effective set into fresh scratch engines:
    /// tolerant .json parses first (corrupt JSON yields that type empty rather
    /// than failing the whole load), then <see cref="CfgReplay.LoadInto"/>,
    /// which only touches a type whose <c>.cfg</c> exists in the dir and whose
    /// loaders clear-then-replay — so a dir carrying a .cfg yields that .cfg's
    /// content, else the .json's.
    /// </summary>
    public static EffectiveScope BuildEffectiveScope(string dir, PersistenceService p)
    {
        var s = new EffectiveScope(
            new HighlightEngine(), new TriggerEngineFinal(), new SubstituteEngine(),
            new GagEngine(), new AliasEngine(), new MacroEngine(),
            new ClassEngine(), new VariableStore(), new ShuntEngine());

        void Load<T>(string fileName, Action<T> add)
        {
            try
            {
                foreach (var row in p.ReadRuleList<T>(Path.Combine(dir, fileName)))
                    add(row);
            }
            catch { s.FailedFiles.Add(fileName); }
        }

        Load<ClassPersistenceModel>("classes.json", m => s.Classes.Set(m.Name, m.IsActive));
        Load<HighlightPersistenceModel>("highlights.json", m =>
        {
            s.Highlights.RemoveRule(m.Pattern);
            s.Highlights.AddRule(m.Pattern, m.ForegroundColor, m.BackgroundColor,
                Enum.TryParse<HighlightMatchType>(m.MatchType, out var mt) ? mt : HighlightMatchType.String,
                m.CaseSensitive, m.IsEnabled, m.ClassName, m.SoundFile, m.Speak, m.Windows, m.MultiLine);
        });
        Load<TriggerPersistenceModel>("triggers.json", m =>
        {
            s.Triggers.RemoveTrigger(m.Pattern);
            s.Triggers.AddTrigger(m.Pattern, m.Action, m.CaseSensitive, m.IsEnabled, m.ClassName,
                                  m.SoundFile, m.Speak, m.Eval, m.MatchAll, m.MultiLine);
        });
        Load<SubstitutePersistenceModel>("substitutes.json", m =>
        {
            s.Substitutes.RemoveRule(m.Pattern);
            s.Substitutes.AddRule(m.Pattern, m.Replacement, m.CaseSensitive, m.IsEnabled, m.ClassName, m.WholeWord, m.MultiLine);
        });
        Load<GagPersistenceModel>("gags.json", m =>
        {
            s.Gags.RemoveRule(m.Pattern);
            s.Gags.AddRule(m.Pattern, m.CaseSensitive, m.IsEnabled, m.ClassName, m.MultiLine);
        });
        Load<AliasPersistenceModel>("aliases.json", m =>
        {
            s.Aliases.RemoveAlias(m.Name);
            s.Aliases.AddAlias(m.Name, m.Expansion, m.IsEnabled);
        });
        Load<ShuntPersistenceModel>("shunts.json", m =>
        {
            s.Shunts.RemoveRule(m.Pattern);
            s.Shunts.AddRule(m.Pattern, m.Window, m.Copy, m.CaseSensitive, m.IsEnabled, m.ClassName);
        });
        Load<MacroPersistenceModel>("macros.json", m => s.Macros.Add(m.Key, m.Action));
        Load<VariablePersistenceModel>("variables.json", m => s.Variables.Set(m.Name, m.Value));
        try
        {
            CfgReplay.LoadInto(dir, classes: s.Classes, aliases: s.Aliases, variables: s.Variables,
                               highlights: s.Highlights, triggers: s.Triggers,
                               substitutes: s.Substitutes, gags: s.Gags, macros: s.Macros,
                               shunts: s.Shunts);
        }
        catch { /* a corrupt .cfg leaves the json view standing */ }
        return s;
    }

    /// <summary>
    /// Merge scopes into the target engines (null targets are skipped —
    /// callers pull only the types they need). <paramref name="character"/>
    /// null = single-layer (profile-less): the global set applies tagged
    /// <see cref="RuleScope.Global"/>. Pattern/alias/macro engines layer by
    /// key with Character first (first-match-wins order is load-bearing);
    /// classes and variables are upsert stores — global first, character
    /// values override. Targets are ADDED TO, not cleared: the connect path
    /// clears on a character switch itself, and the first offline→connect
    /// load must land on top of a logon script's runtime setup (issue #88).
    /// </summary>
    public static void ApplyLayered(
        EffectiveScope      global,
        EffectiveScope?     character,
        HighlightEngine?    highlights  = null,
        TriggerEngineFinal? triggers    = null,
        SubstituteEngine?   substitutes = null,
        GagEngine?          gags        = null,
        AliasEngine?        aliases     = null,
        MacroEngine?        macros      = null,
        ClassEngine?        classes     = null,
        VariableStore?      variables   = null,
        ShuntEngine?        shunts      = null)
    {
        // Upsert stores tag each key with the layer that last wrote it (public #315),
        // so a profile value overriding a global one saves back to the profile.
        if (classes is not null)
        {
            foreach (var kv in global.Classes.GetAll())
            {
                classes.Set(kv.Key, kv.Value);
                classes.SetScope(kv.Key, RuleScope.Global);
            }
            if (character is not null)
                foreach (var kv in character.Classes.GetAll())
                {
                    classes.Set(kv.Key, kv.Value);
                    classes.SetScope(kv.Key, RuleScope.Character);
                }
        }

        if (highlights is not null)
            foreach (var (r, scope) in ScopedRuleLoader.Layer(
                (IEnumerable<HighlightRule>?)character?.Highlights.Rules ?? Array.Empty<HighlightRule>(),
                global.Highlights.Rules, x => x.Pattern))
            {
                highlights.RemoveRule(r.Pattern);
                highlights.AddRule(r.Pattern, r.ForegroundColor, r.BackgroundColor, r.MatchType,
                                   r.CaseSensitive, r.IsEnabled, r.ClassName, r.SoundFile, r.Speak,
                                   r.Windows, r.MultiLine).Scope = scope;
            }

        if (triggers is not null)
            foreach (var (r, scope) in ScopedRuleLoader.Layer(
                (IEnumerable<TriggerRule>?)character?.Triggers.Triggers ?? Array.Empty<TriggerRule>(),
                global.Triggers.Triggers, x => x.Pattern))
            {
                triggers.RemoveTrigger(r.Pattern);
                triggers.AddTrigger(r.Pattern, r.Action, r.CaseSensitive, r.IsEnabled, r.ClassName,
                                    r.SoundFile, r.Speak, r.Eval, r.MatchAll, r.MultiLine).Scope = scope;
            }

        if (substitutes is not null)
            foreach (var (r, scope) in ScopedRuleLoader.Layer(
                (IEnumerable<SubstituteRule>?)character?.Substitutes.Rules ?? Array.Empty<SubstituteRule>(),
                global.Substitutes.Rules, x => x.Pattern))
            {
                substitutes.RemoveRule(r.Pattern);
                substitutes.AddRule(r.Pattern, r.Replacement, r.CaseSensitive, r.IsEnabled, r.ClassName, r.WholeWord, r.MultiLine).Scope = scope;
            }

        if (gags is not null)
            foreach (var (r, scope) in ScopedRuleLoader.Layer(
                (IEnumerable<GagRule>?)character?.Gags.Rules ?? Array.Empty<GagRule>(),
                global.Gags.Rules, x => x.Pattern))
            {
                gags.RemoveRule(r.Pattern);
                gags.AddRule(r.Pattern, r.CaseSensitive, r.IsEnabled, r.ClassName, r.MultiLine).Scope = scope;
            }

        if (shunts is not null)
            foreach (var (r, scope) in ScopedRuleLoader.Layer(
                (IEnumerable<ShuntRule>?)character?.Shunts.Rules ?? Array.Empty<ShuntRule>(),
                global.Shunts.Rules, x => x.Pattern))
            {
                shunts.RemoveRule(r.Pattern);
                shunts.AddRule(r.Pattern, r.Window, r.Copy, r.CaseSensitive, r.IsEnabled, r.ClassName).Scope = scope;
            }

        if (aliases is not null)
            foreach (var (r, scope) in ScopedRuleLoader.Layer(
                (IEnumerable<AliasRule>?)character?.Aliases.Aliases ?? Array.Empty<AliasRule>(),
                global.Aliases.Aliases, x => x.Name))
            {
                aliases.RemoveAlias(r.Name);
                aliases.AddAlias(r.Name, r.Expansion, r.IsEnabled, r.ClassName).Scope = scope;
            }

        if (macros is not null)
            foreach (var (r, scope) in ScopedRuleLoader.Layer(
                (IEnumerable<MacroRule>?)character?.Macros.Rules ?? Array.Empty<MacroRule>(),
                global.Macros.Rules, x => x.Key))
            {
                macros.Add(r.Key, r.Action, r.ClassName);
                var added = macros.Rules.FirstOrDefault(
                    x => x.Key.Equals(r.Key, StringComparison.OrdinalIgnoreCase));
                if (added is not null) added.Scope = scope;
            }

        if (variables is not null)
        {
            foreach (var kv in global.Variables.GetAll())
                if (variables.Set(kv.Key, kv.Value.Value)) variables.SetConfigScope(kv.Key, RuleScope.Global);
            if (character is not null)
                foreach (var kv in character.Variables.GetAll())
                    if (variables.Set(kv.Key, kv.Value.Value)) variables.SetConfigScope(kv.Key, RuleScope.Character);
        }
    }

    /// <summary>
    /// Put a shared rule back into a live (or draft) engine after its
    /// this-character override was deleted (public #315). The override had
    /// shadowed the twin OUT of the engine, so without this the shared rule
    /// only reappeared at the next connect. The twin comes from the on-disk
    /// <paramref name="global"/> scope and is tagged Global; it is appended
    /// (the pattern engines keep Character rules first, so it lands among the
    /// shared ones — the exact file order returns at the next connect).
    /// Returns false when there is no twin, or the engine already carries
    /// <paramref name="key"/> (nothing to restore). Only the target engine
    /// for <paramref name="fileName"/> is consulted; null targets are skipped.
    /// </summary>
    public static bool RestoreGlobalTwin(
        EffectiveScope      global,
        string              fileName,
        string              key,
        HighlightEngine?    highlights  = null,
        TriggerEngineFinal? triggers    = null,
        SubstituteEngine?   substitutes = null,
        GagEngine?          gags        = null,
        AliasEngine?        aliases     = null,
        MacroEngine?        macros      = null,
        ClassEngine?        classes     = null,
        VariableStore?      variables   = null,
        ShuntEngine?        shunts      = null)
    {
        bool Same(string? a) => string.Equals(a, key, StringComparison.OrdinalIgnoreCase);

        switch (fileName.ToLowerInvariant())
        {
            case "highlights.json":
            {
                if (highlights is null || highlights.Rules.Any(r => Same(r.Pattern))) return false;
                var r = global.Highlights.Rules.FirstOrDefault(x => Same(x.Pattern));
                if (r is null) return false;
                highlights.AddRule(r.Pattern, r.ForegroundColor, r.BackgroundColor, r.MatchType,
                                   r.CaseSensitive, r.IsEnabled, r.ClassName, r.SoundFile, r.Speak,
                                   r.Windows, r.MultiLine).Scope = RuleScope.Global;
                return true;
            }
            case "triggers.json":
            {
                if (triggers is null || triggers.Triggers.Any(r => Same(r.Pattern))) return false;
                var r = global.Triggers.Triggers.FirstOrDefault(x => Same(x.Pattern));
                if (r is null) return false;
                triggers.AddTrigger(r.Pattern, r.Action, r.CaseSensitive, r.IsEnabled, r.ClassName,
                                    r.SoundFile, r.Speak, r.Eval, r.MatchAll, r.MultiLine).Scope = RuleScope.Global;
                return true;
            }
            case "substitutes.json":
            {
                if (substitutes is null || substitutes.Rules.Any(r => Same(r.Pattern))) return false;
                var r = global.Substitutes.Rules.FirstOrDefault(x => Same(x.Pattern));
                if (r is null) return false;
                substitutes.AddRule(r.Pattern, r.Replacement, r.CaseSensitive, r.IsEnabled, r.ClassName,
                                    r.WholeWord, r.MultiLine).Scope = RuleScope.Global;
                return true;
            }
            case "gags.json":
            {
                if (gags is null || gags.Rules.Any(r => Same(r.Pattern))) return false;
                var r = global.Gags.Rules.FirstOrDefault(x => Same(x.Pattern));
                if (r is null) return false;
                gags.AddRule(r.Pattern, r.CaseSensitive, r.IsEnabled, r.ClassName, r.MultiLine).Scope = RuleScope.Global;
                return true;
            }
            case "shunts.json":
            {
                if (shunts is null || shunts.Rules.Any(r => Same(r.Pattern))) return false;
                var r = global.Shunts.Rules.FirstOrDefault(x => Same(x.Pattern));
                if (r is null) return false;
                shunts.AddRule(r.Pattern, r.Window, r.Copy, r.CaseSensitive, r.IsEnabled,
                               r.ClassName).Scope = RuleScope.Global;
                return true;
            }
            case "aliases.json":
            {
                if (aliases is null || aliases.Aliases.Any(r => Same(r.Name))) return false;
                var r = global.Aliases.Aliases.FirstOrDefault(x => Same(x.Name));
                if (r is null) return false;
                aliases.AddAlias(r.Name, r.Expansion, r.IsEnabled, r.ClassName).Scope = RuleScope.Global;
                return true;
            }
            case "macros.json":
            {
                if (macros is null || macros.Rules.Any(r => Same(r.Key))) return false;
                var r = global.Macros.Rules.FirstOrDefault(x => Same(x.Key));
                if (r is null) return false;
                macros.Add(r.Key, r.Action, r.ClassName);
                if (macros.Rules.FirstOrDefault(x => Same(x.Key)) is { } added) added.Scope = RuleScope.Global;
                return true;
            }
            case "classes.json":
            {
                if (classes is null || classes.GetAll().ContainsKey(key)) return false;
                if (!global.Classes.GetAll().TryGetValue(key, out var active)
                    || key.Equals("default", StringComparison.OrdinalIgnoreCase)) return false;
                classes.Set(key, active);
                classes.SetScope(key, RuleScope.Global);
                return true;
            }
            case "variables.json":
            {
                if (variables is null || variables.Get(key) is not null) return false;
                if (global.Variables.Get(key) is not { } value) return false;
                if (!variables.Set(key, value)) return false;
                variables.SetConfigScope(key, RuleScope.Global);
                return true;
            }
            default:
                return false;
        }
    }
}
