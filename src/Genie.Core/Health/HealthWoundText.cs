using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Genie.Core.Events;

namespace Genie.Core.Health;

/// <summary>
/// Reads the wounds and scars out of the `health` verb's summary line ("You
/// have minor abrasions to the head, a few nearly invisible scars along the
/// head, …").
///
/// <para>The phrase table is Lich 5's <c>WOUND_SEVERITY_REGEX_MAP</c>
/// (dragonrealms/commons/common-healing-data.rb): every phrase carries a
/// severity on the summary's own 1–8 scale, whether it is a fresh wound or a
/// scar, and whether it sits outside or inside the body. A phrase with a
/// <c>{P}</c> slot reads the same for any body part; the rest name one part
/// outright (the head, chest, abdomen and skin have wordings of their own).
/// Lich files nerve damage as the skin's INSIDE reading; here it goes to the
/// nerves' own region (<c>nsys</c>), where the dialog and perceive put it.</para>
///
/// <para>Two limb wordings stand for two severities each: the game says "a
/// constant twitching in the …" and "a severely swollen and deeply bruised …"
/// at both 4 and 5 (Elanthipedia, Damage). Those entries carry the range, and
/// the lower end is the reading.</para>
///
/// <para>The summary is the one place the game lists a body part's fresh wound
/// and its scar side by side: the injuries dialog shows a single reading per
/// part (public #458). Its severities are coarser than <c>perceive health</c>'s
/// thirteen rungs — see <see cref="RungRange"/>.</para>
/// </summary>
public static class HealthWoundText
{
    /// <param name="Max">The highest severity the wording can mean, when the
    /// game uses one wording for two severities (0 = just <c>Severity</c>).</param>
    private sealed record Entry(string Template, int Severity, bool Internal, bool Scar,
                                string? Region = null, int Max = 0)
    {
        public int High => Max > Severity ? Max : Severity;
    }

    /// <summary>The nerves' region id, as the injuries dialog and
    /// <c>perceive health</c> ("Wounds to the NERVES") both spell it.</summary>
    private const string Nerves = "nsys";

    // Severity is Lich's 1–8 scale for the health verb. Where Lich's map lists
    // a phrase twice, the last value is the one a Ruby hash literal keeps.
    private static readonly Entry[] Entries =
    {
        // ── 1: insignificant ────────────────────────────────────────────────
        new(@"minor abrasions to the {P}", 1, false, false),
        new(@"a few nearly invisible scars along the {P}", 1, false, true),
        // ── 2: negligible ───────────────────────────────────────────────────
        new(@"some tiny scars (?:across|along) the {P}", 2, false, true),
        new(@"(?:light|tiny) scratches to the {P}", 2, false, false),
        // ── 3: minor / more than minor ──────────────────────────────────────
        new(@"a bruised head", 3, true, false, "head"),
        new(@"a small skin rash", 3, false, false, "skin"),
        new(@"loss of skin tone", 3, false, true, "skin"),
        new(@"some minor twitching", 3, true, false, Nerves),
        new(@"slight difficulty moving your fingers and toes", 3, true, true, Nerves),
        new(@"cuts and bruises about the {P}", 3, false, false),
        new(@"minor scar\w+ (?:about|along|across) the {P}", 3, false, true),
        new(@"minor swelling and bruising (?:around|in) the {P}", 3, true, false),
        new(@"occasional twitch\w* (?:on|in) the {P}", 3, true, true),
        new(@"a black and blue {P}", 3, false, false),
        // ── 4: harmful / very harmful ───────────────────────────────────────
        new(@"a deeply bruised head", 4, true, false, "head"),
        new(@"a large skin rash", 4, false, false, "skin"),
        new(@"minor skin discoloration", 4, false, true, "skin"),
        new(@"some severe twitching", 4, true, false, Nerves),
        new(@"slight numbness in your arms and legs", 4, true, true, Nerves),
        new(@"deep cuts (?:about|across) the {P}", 4, false, false),
        new(@"severe scarring (?:across|along|about) the {P}", 4, false, true),
        // One wording for 4 and 5 alike. "occasional" is severity 3 above and
        // must not be read here too (highest wins, so it never showed as 3).
        new(@"a severely swollen and\s?(?:deeply)? bruised {P}", 4, true, false, Max: 5),
        new(@"constant twitch\w* (?:on|in) the {P}", 4, true, true, Max: 5),
        new(@"a bruised and swollen (?<part>right eye|left eye)\b", 4, false, false),
        // ── 5: damaging / very damaging ─────────────────────────────────────
        new(@"some deep slashes and cuts about the head", 5, false, false, "head"),
        new(@"major swelling and bruising around the head", 5, true, false, "head"),
        new(@"an occasional twitch on the forehead", 5, true, true, "head"),
        new(@"a bruised,* swollen and bleeding {P}", 5, false, false),
        new(@"deeply scarred gashes across the {P}", 5, false, true),
        new(@"a severely swollen, bruised and crossed {P}", 5, true, false),
        new(@"a constant twitching in the {P} and difficulty (?:moving in general|breathing)", 5, true, true),
        new(@"deep slashes across the {P}", 5, false, false),
        new(@"a somewhat emaciated look", 5, true, true, "abdomen"),
        new(@"a body rash", 5, false, false, "skin"),
        new(@"severe skin discoloration", 5, false, true, "skin"),
        new(@"difficulty controlling actions", 5, true, false, Nerves),
        new(@"numbness in your fingers and toes", 5, true, true, Nerves),
        // ── 6: severe / very severe ─────────────────────────────────────────
        new(@"a cracked skull with deep slashes", 6, false, false, "head"),
        new(@"missing chunks out of the head", 6, false, true, "head"),
        new(@"a bruised, swollen and slashed {P}", 6, false, false),
        new(@"a punctured and shriveled {P}", 6, false, true),
        new(@"a severely swollen,* bruised and cloudy {P}", 6, true, false),
        new(@"a clouded {P}", 6, true, true),
        new(@"gaping holes in the {P}", 6, false, false),
        new(@"a broken {P} with gaping holes", 6, false, false),
        new(@"severe scarring and ugly gashes about the {P}", 6, false, true),
        new(@"severe scarring and chunks of flesh missing from the {P}", 6, false, true),
        new(@"a severely swollen and deeply bruised {P} with odd protrusions under the skin", 6, true, false),
        new(@"a partially paralyzed {P}", 6, true, true),
        new(@"a painful {P} and difficulty moving without pain", 6, true, true),
        new(@"a painful chest area and difficulty getting a breath without pain", 6, true, true, "chest"),
        new(@"a definite greenish pallor and emaciated look", 6, true, true, "abdomen"),
        new(@"a painful,* (?:inflamed|enflamed) body rash", 6, false, false, "skin"),
        new(@"some shriveled and oddly folded skin", 6, false, true, "skin"),
        new(@"partial paralysis of the entire body", 6, true, false, Nerves),
        // "slight numbness in your arms and legs" (4) ends with this phrase.
        new(@"(?<!slight )numbness in your arms and legs", 6, true, true, Nerves),
        // ── 7: devastating / very devastating ───────────────────────────────
        new(@"a crushed skull with horrendous wounds", 7, false, false, "head"),
        new(@"a mangled and malformed head", 7, false, true, "head"),
        new(@"a ghastly bloated head with bleeding from the ears", 7, true, false, "head"),
        new(@"a confused look with sporadic twitching of the forehead", 7, true, true, "head"),
        new(@"a bruised,* swollen and shattered {P}", 7, false, false),
        new(@"a painfully mangled and malformed {P} in a shattered eye socket", 7, false, true),
        new(@"severely scarred,* mangled and malformed {P}", 7, false, true),
        new(@"a completely clouded {P}", 7, true, true),
        new(@"a shattered {P} with gaping wounds", 7, false, false),
        new(@"shattered chest area with gaping wounds", 7, false, false, "chest"),
        new(@"a severely swollen and deeply bruised {P} with bones protruding out from the skin", 7, true, false),
        new(@"a severely swollen and deeply bruised {P} with ribs or vertebrae protruding out from the skin", 7, true, false),
        new(@"a severely paralyzed {P}", 7, true, true),
        new(@"a severely painful {P} with significant problems moving", 7, true, true),
        new(@"a severely painful chest area with significant problems breathing", 7, true, true, "chest"),
        new(@"{P} deeply gouged with gaping wounds", 7, false, false),
        new(@"a severely bloated and discolored {P} with strange round lumps under the skin", 7, true, false),
        new(@"a severely yellow pallor and a look of starvation", 7, true, true, "abdomen"),
        new(@"boils and sores around the skin", 7, false, false, "skin"),
        new(@"severely stiff and shriveled skin that seems to be peeling off the body", 7, false, true, "skin"),
        new(@"severe paralysis of the entire body", 7, true, false, Nerves),
        new(@"general numbness all over", 7, true, true, Nerves),
        // ── 8: useless ──────────────────────────────────────────────────────
        new(@"pulpy stump for a head", 8, false, false, "head"),
        new(@"a stump for a head", 8, false, true, "head"),
        new(@"a grotesquely bloated head with bleeding from the eyes and ears", 8, true, false, "head"),
        new(@"a blank stare", 8, true, true, "head"),
        new(@"an ugly stump for a {P}", 8, false, false),
        new(@"a pulpy cavity for a {P}", 8, false, false),
        new(@"an empty {P} socket overgrown with bits of odd shaped flesh", 8, false, true),
        new(@"a severely swollen,* bruised and blind {P}", 8, true, false),
        new(@"a blind {P}", 8, true, true),
        new(@"a completely useless {P} with nearly all flesh and bone torn away", 8, false, false),
        new(@"a completely destroyed {P} with nearly all flesh and bone torn away revealing a gaping hole", 8, false, false),
        new(@"an ugly flesh stump for a {P}", 8, false, true),
        new(@"an ugly flesh stump for a {P} with little left to support the head", 8, false, true),
        new(@"a severely swollen and shattered {P} which appears completely useless", 8, true, false),
        new(@"a severely swollen and shattered {P} which appears useless to hold up the head", 8, true, false),
        new(@"a completely paralyzed {P}", 8, true, true),
        new(@"a mostly non-existent {P} filled with ugly chunks of scarred flesh", 8, false, true),
        new(@"a severely swollen chest area with a shattered rib cage", 8, true, false, "chest"),
        new(@"an extremely painful {P} while gasping for breath in short shallow bursts", 8, true, true),
        new(@"a severely bloated and discolored {P} which appears oddly rearranged", 8, true, false),
        new(@"a death pallor and extreme loss of weight", 8, true, true, "abdomen"),
        new(@"a severely swollen {P} with a shattered spinal cord", 8, true, false),
        new(@"an extremely painful and bizarrely twisted {P} making it nearly impossible to move", 8, true, true),
        new(@"open and bleeding sores all over the skin", 8, false, false, "skin"),
        new(@"severe skin loss exposing bone and internal organs", 8, false, true, "skin"),
        new(@"complete paralysis of the entire body", 8, true, false, Nerves),
        new(@"general numbness all over and have difficulty thinking", 8, true, true, Nerves),
    };

    // Body parts as the summary writes them. Two-word parts come first so
    // "right arm" is never read as a bare "arm". The chest is sometimes "the
    // chest area", which the slot swallows.
    private const string PartSlot =
        @"(?:inside\s)?(?<part>right eye|left eye|right arm|left arm|right hand|left hand|" +
        @"right leg|left leg|right foot|left foot|head|neck|chest|abdomen|back|tail|skin)\b(?: area\b)?";

    private static readonly Lazy<Regex[]> Compiled = new(() =>
        Entries.Select(e => new Regex(e.Template.Replace("{P}", PartSlot), RegexOptions.CultureInvariant))
               .ToArray());

    /// <summary>Fold the summary's 1–8 scale onto the injuries panel's three
    /// sprite ranks: 1–4 → 1, 5–6 → 2, 7–8 → 3. The mapping is an estimate —
    /// it is not confirmed against what DR's own dialog reports for the same
    /// wound.</summary>
    public static int RankOf(int severity) => severity <= 4 ? 1 : severity <= 6 ? 2 : 3;

    /// <summary>
    /// The rungs of <c>perceive health</c>'s thirteen-step ladder one summary
    /// severity can stand for. The summary has eight wordings per kind of
    /// wound where perceive has thirteen, so most of them cover two rungs
    /// (Lich groups them the same way: 3 = minor / more than minor, …).
    /// </summary>
    public static (int Low, int High) RungRange(int severity) => severity switch
    {
        <= 0 => (0, 0),
        1    => (1, 1),
        2    => (2, 2),
        >= 8 => (13, 13),
        _    => (2 * severity - 3, 2 * severity - 2),
    };

    /// <summary>The summary severity (1–8) a perceive rung (1–13) falls under —
    /// the inverse of <see cref="RungRange"/>. 0 for no wound.</summary>
    public static int SeverityOfRung(int rung) => rung switch
    {
        <= 0  => 0,
        1     => 1,
        2     => 2,
        >= 13 => 8,
        _     => (rung + 3) / 2,
    };

    /// <summary>
    /// Every wound and scar the line names: region id (the injuries dialog's
    /// spelling — <c>rightArm</c>, <c>leftEye</c>; plus <c>tail</c> and
    /// <c>skin</c>) → axis → severity on the summary's 1–8 scale. Where several
    /// phrases land on the same axis of the same part, the highest wins. A part
    /// the line does not name, or names in a wording the table does not know,
    /// is absent.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<InjuryAxis, int>> ReadAll(string? line)
    {
        var found = new Dictionary<string, IReadOnlyDictionary<InjuryAxis, int>>(StringComparer.Ordinal);
        foreach (var (region, axes) in ReadAllRanges(line))
            found[region] = axes.ToDictionary(kv => kv.Key, kv => kv.Value.Low);
        return found;
    }

    /// <summary>
    /// <see cref="ReadAll"/> with the full range each wording can mean: for
    /// most, <c>Low == High</c>; for the two limb wordings the game uses at
    /// both 4 and 5, <c>(4, 5)</c>.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<InjuryAxis, (int Low, int High)>> ReadAllRanges(string? line)
    {
        var found = new Dictionary<string, IReadOnlyDictionary<InjuryAxis, (int Low, int High)>>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(line)) return found;

        var regexes = Compiled.Value;
        for (int i = 0; i < Entries.Length; i++)
        {
            var entry = Entries[i];
            foreach (Match m in regexes[i].Matches(line))
            {
                var region = entry.Region ?? RegionId(m.Groups["part"].Value);
                var axis   = entry.Scar
                    ? (entry.Internal ? InjuryAxis.ScarInternal  : InjuryAxis.ScarExternal)
                    : (entry.Internal ? InjuryAxis.FreshInternal : InjuryAxis.FreshExternal);

                if (!found.TryGetValue(region, out var axes))
                    found[region] = axes = new Dictionary<InjuryAxis, (int Low, int High)>();
                var writable = (Dictionary<InjuryAxis, (int Low, int High)>)axes;
                if (!writable.TryGetValue(axis, out var have) || entry.Severity > have.Low)
                    writable[axis] = (entry.Severity, entry.High);
            }
        }
        return found;
    }

    /// <summary>
    /// The single reading the line carries for <paramref name="part"/> ("tail",
    /// "right arm"), or null when no known phrase names it. A fresh wound beats
    /// a scar, then the highest severity wins; the severity is returned already
    /// folded to the panel's 1–3 rank.
    /// </summary>
    public static (InjuryKind Kind, int Rank)? Read(string line, string part)
    {
        if (!ReadAll(line).TryGetValue(RegionId(part), out var axes)) return null;

        int Worst(InjuryAxis a, InjuryAxis b) =>
            Math.Max(axes.TryGetValue(a, out var x) ? x : 0, axes.TryGetValue(b, out var y) ? y : 0);

        var fresh = Worst(InjuryAxis.FreshExternal, InjuryAxis.FreshInternal);
        if (fresh > 0) return (InjuryKind.Wound, RankOf(fresh));
        var scar = Worst(InjuryAxis.ScarExternal, InjuryAxis.ScarInternal);
        return scar > 0 ? (InjuryKind.Scar, RankOf(scar)) : null;
    }

    /// <summary>"right arm" → "rightArm"; one-word parts pass through.</summary>
    private static string RegionId(string part)
    {
        var words = part.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length switch
        {
            0 => "",
            1 => words[0],
            _ => words[0] + string.Concat(words.Skip(1).Select(w => char.ToUpperInvariant(w[0]) + w[1..])),
        };
    }
}
