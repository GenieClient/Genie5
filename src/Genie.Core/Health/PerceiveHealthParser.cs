using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Genie.Core.Health;

/// <summary>
/// Line-at-a-time parser for DR's <c>perceive health</c> / <c>&lt;patient&gt;'s
/// injuries include</c> plain-text block (public #277).
///
/// <para><b>Why this exists alongside the injuries dialog.</b> The dialog is a
/// strictly poorer source: self only, severity 1–3, and one axis per region
/// chosen by the player's display mode. This block carries any patient, the
/// true 1–13 ladder, and all four Fresh/Scars × External/Internal axes at once
/// — which is the whole reason an empath reads it.</para>
///
/// <para><b>Grammar provenance.</b> Verified against the community
/// <c>empath_heal.cmd</c> in Tirost/DR-Genie-Scripts, which carries the
/// complete pattern set and the full thirteen-rung ladder as separate
/// <c>action</c> lines. The block framing comes from #277.</para>
///
/// <para>Feed it lines and take finished readings with
/// <see cref="TakeCompleted"/>. It never throws on unrecognised text — a
/// perceive block is surrounded by ordinary game output, so "not part of this
/// block" is the common case, not an error.</para>
/// </summary>
public sealed partial class PerceiveHealthParser
{
    // ── Grammar ──────────────────────────────────────────────────────────────

    /// <summary>Block openers. DR uses the possessive form for a patient and
    /// "Your" for the player.</summary>
    private static readonly Regex SelfOpenRe = SelfOpenRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"^Your injuries include", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex SelfOpenRegex();

    private static readonly Regex PatientOpenRe = PatientOpenRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"^(?<name>.+?)'s injuries include", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex PatientOpenRegex();

    /// <summary>The patient identity DR prints after a perceive / mind-inward
    /// open, before the block itself.</summary>
    private static readonly Regex PresenceRe = PresenceRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*The presence of (?<name>.+?)[.,]\s*$", System.Text.RegularExpressions.RegexOptions.None)]
    private static partial System.Text.RegularExpressions.Regex PresenceRegex();

    /// <summary>Paired regions — "Wounds to the LEFT ARM:". Checked before the
    /// single-word form, which would otherwise capture only "LEFT".</summary>
    private static readonly Regex SidedRegionRe = SidedRegionRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*Wounds to the (?<side>LEFT|RIGHT) (?<part>\w+):\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex SidedRegionRegex();

    private static readonly Regex RegionRe = RegionRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*Wounds to the (?<part>\w+):\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex RegionRegex();

    /// <summary>An axis reading. The severity may arrive bare
    /// (<c>-- harmful</c>) or with the numeric suffix DR shows in some display
    /// modes (<c>-- harmful (5/13)</c>); both forms are accepted.</summary>
    private static readonly Regex AxisRe = AxisRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*(?<kind>Fresh|Scars)\s+(?<depth>External|Internal):.*?--\s*(?<severity>[a-z ]+?)\s*(?:\(\d+/\d+\))?\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex AxisRegex();

    /// <summary>The vitality LOSS DR prints in parentheses. It can be negative
    /// and past 100 on a dead patient: "a deadly loss of vitality (-115%)" on
    /// the 2026-09-30 walk.</summary>
    private static readonly Regex VitalityRe = VitalityRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"\((?<pct>-?\d{1,4})%\)", System.Text.RegularExpressions.RegexOptions.None)]
    private static partial System.Text.RegularExpressions.Regex VitalityRegex();

    /// <summary>The vitality REMAINING, when DR states it outright: "(Renucci
    /// has 215% vitality remaining.)". Captured live 2026-09-30 beside a loss
    /// of -115%, which confirms remaining = 100 - loss.</summary>
    private static readonly Regex VitalityRemainingRe = VitalityRemainingRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"\b(?:has|have)\s+(?<pct>-?\d{1,4})%\s+vitality\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex VitalityRemainingRegex();

    /// <summary>A vitality stated in words: "Renucci has normal vitality."</summary>
    private static readonly Regex VitalityWordRe = VitalityWordRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"\b(?:has|have)\s+(?<word>[a-z][a-z ]*?)\s+vitality\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex VitalityWordRegex();

    /// <summary>Block terminators. "has/have … vitality" is the one the
    /// community script waits on (<c>waitforre ^You .+ vitality</c>).</summary>
    private static readonly Regex VitalityLineRe = VitalityLineRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"\b(?:has|have)\b.*\bvitality\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex VitalityLineRegex();

    /// <summary>The canonical thirteen rungs, in order. Index + 1 is the
    /// severity, so the ladder is defined once and read both ways.</summary>
    private static readonly string[] Ladder =
    {
        "insignificant", "negligible", "minor", "more than minor",
        "harmful", "very harmful", "damaging", "very damaging",
        "severe", "very severe", "devastating", "very devastating", "useless",
    };

    /// <summary>
    /// Region ids, normalised to the SAME spellings the injuries dialog uses so
    /// a perceive reading joins onto <c>GameState.Injuries</c> directly.
    /// <c>skin</c> and <c>tail</c> have no dialog counterpart and keep their own
    /// lowercase id.
    /// </summary>
    private static readonly Dictionary<string, string> RegionIds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["head"]    = "head",    ["neck"]    = "neck",
        ["chest"]   = "chest",   ["abdomen"] = "abdomen",
        ["back"]    = "back",    ["skin"]    = "skin",
        ["tail"]    = "tail",    ["nerves"]  = "nsys",
    };

    /// <summary>Paired regions, keyed by the bare part name. The side prefix
    /// picks the camelCase id.</summary>
    private static readonly Dictionary<string, (string Left, string Right)> SidedIds =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["eye"]  = ("leftEye",  "rightEye"),
            ["arm"]  = ("leftArm",  "rightArm"),
            ["hand"] = ("leftHand", "rightHand"),
            ["leg"]  = ("leftLeg",  "rightLeg"),
            ["foot"] = ("leftFoot", "rightFoot"),
        };

    // ── State ────────────────────────────────────────────────────────────────

    private readonly Func<DateTimeOffset> _now;

    private bool    _inBlock;
    private string  _patient       = "";
    private string? _pendingName;              // from "The presence of X."
    private string  _currentRegion = "";
    private int?    _rawVitality;
    private int?    _remainingVitality;
    private string? _vitalityWord;
    private bool    _poisoned;
    private int     _poisonLines;
    private bool    _diseased;

    private readonly Dictionary<string, Dictionary<InjuryAxis, WoundSeverity>> _regions =
        new(StringComparer.OrdinalIgnoreCase);

    public PerceiveHealthParser(Func<DateTimeOffset>? now = null)
        => _now = now ?? (static () => DateTimeOffset.UtcNow);

    /// <summary>True while a block is open.</summary>
    public bool InBlock => _inBlock;

    /// <summary>The reading produced by the most recently CLOSED block, or null
    /// if none has completed. Cleared when the next block opens, or by
    /// <see cref="TakeCompleted"/>.</summary>
    public PatientHealth? Completed { get; private set; }

    /// <summary>
    /// Take the completed reading and clear it, so a caller polling after every
    /// line publishes each block exactly once.
    ///
    /// <para>This is the right way to consume it, because
    /// <see cref="Feed"/>'s return value cannot be used as the signal: a
    /// TERMINATOR both closes the block and returns false, since the terminator
    /// itself is not part of the block and still has to reach its own consumers
    /// (a swallowed Roundtime line would stall every RT-gated script). Gating
    /// on the return value therefore drops exactly the readings that ended the
    /// normal way.</para>
    /// </summary>
    public PatientHealth? TakeCompleted()
    {
        var done = Completed;
        Completed = null;
        return done;
    }

    /// <summary>
    /// The server's prompt arrived: the response is over, so an open block is
    /// complete. <c>touch &lt;patient&gt;</c> ends with no roundtime and no
    /// vitality line, and the prompt reaches the engine as its own event, not
    /// as a text line, so without this the block stayed open forever. Nothing
    /// was published, and every later line was swallowed as block body. Found
    /// on the 2026-09-28 live walk. No-op outside a block.
    /// </summary>
    public void EndOfResponse()
    {
        if (_inBlock) Close();
    }

    /// <summary>Abandon any open block — a disconnect or room change means the
    /// half-read chart is no longer about anybody.</summary>
    public void Reset()
    {
        _inBlock = false;
        _pendingName = null;
        ResetBlock();
    }

    /// <summary>
    /// Feed one line. Returns true when the line belonged to a perceive block
    /// (so a caller may suppress or tag it); false for ordinary game text.
    ///
    /// <para>The return value is NOT a "did a block complete" signal: a
    /// terminator closes the block and returns false, because the terminator
    /// belongs to the surrounding text. Poll <see cref="TakeCompleted"/> after
    /// every line instead.</para>
    /// </summary>
    public bool Feed(string? line)
    {
        if (line is null) return false;

        // Patient identity arrives BEFORE the block opens, so it is tracked
        // outside it. Kept until the next open consumes it.
        var presence = PresenceRe.Match(line);
        if (presence.Success)
        {
            _pendingName = presence.Groups["name"].Value.Trim();
            return true;
        }

        // ── Open ─────────────────────────────────────────────────────────────
        if (SelfOpenRe.IsMatch(line))
        {
            Open(PatientHealth.SelfPatient);
            return true;
        }
        var patientOpen = PatientOpenRe.Match(line);
        if (patientOpen.Success)
        {
            Open(patientOpen.Groups["name"].Value.Trim());
            return true;
        }

        if (!_inBlock) return false;

        // ── Close ────────────────────────────────────────────────────────────
        // The vitality line is both a terminator AND the vitality reading, so
        // it is read before the block is closed rather than after.
        if (VitalityLineRe.IsMatch(line))
        {
            ReadVitality(line);
            Close();
            return true;
        }
        if (IsTerminator(line))
        {
            Close();
            // A terminator is not part of the block — report it as ordinary
            // text so a prompt or Roundtime line still reaches its consumers.
            return false;
        }

        // ── Body ─────────────────────────────────────────────────────────────
        var sided = SidedRegionRe.Match(line);
        if (sided.Success)
        {
            _currentRegion = SidedRegionId(sided.Groups["side"].Value, sided.Groups["part"].Value);
            return true;
        }

        var region = RegionRe.Match(line);
        if (region.Success)
        {
            _currentRegion = RegionId(region.Groups["part"].Value);
            return true;
        }

        var axis = AxisRe.Match(line);
        if (axis.Success && _currentRegion.Length > 0)
        {
            var severity = ParseSeverity(axis.Groups["severity"].Value);
            if (severity != WoundSeverity.None)
                Record(_currentRegion,
                       AxisOf(axis.Groups["kind"].Value, axis.Groups["depth"].Value),
                       severity);
            return true;
        }

        // Poison / disease markers appear as trailing lines inside the block.
        if (line.Contains("poison", StringComparison.OrdinalIgnoreCase)) { _poisoned = true; _poisonLines++; return true; }
        // Disease wordings an empath sees: the plain word, infections (fresh
        // and dormant), gangrene, and the open oozing sores of rot.
        if (line.Contains("disease",  StringComparison.OrdinalIgnoreCase) ||
            line.Contains("infect",   StringComparison.OrdinalIgnoreCase) ||
            line.Contains("gangrene", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("oozing sores", StringComparison.OrdinalIgnoreCase)) { _diseased = true; return true; }

        // Vitality can also arrive on its own line inside the block.
        if (VitalityRe.IsMatch(line)) { ReadVitality(line); return true; }

        // Unrecognised line inside a block: skip it and keep reading. Aborting
        // here is the mistake #355 was — one unknown wording should cost one
        // line, not the rest of the chart.
        return true;
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private void Open(string patient)
    {
        ResetBlock();
        _inBlock = true;
        Completed = null;
        // "Name's injuries include" wins over a remembered presence line: it is
        // the block's own statement of who it is about.
        _patient = patient == PatientHealth.SelfPatient && _pendingName is { Length: > 0 }
            ? PatientHealth.SelfPatient          // "Your injuries" is always the player
            : patient;
        _pendingName = null;
    }

    private void Close()
    {
        var regions = new Dictionary<string, RegionInjuries>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, axes) in _regions)
            regions[id] = new RegionInjuries { Region = id, Axes = axes };

        Completed = new PatientHealth
        {
            Patient            = _patient,
            Regions            = regions,
            VitalityRawPercent = _rawVitality ?? (_remainingVitality is { } left ? 100 - left : null),
            VitalityPercent    = _remainingVitality ?? (_rawVitality is { } raw ? 100 - raw : null),
            VitalityWord       = _vitalityWord,
            IsPoisoned         = _poisoned,
            PoisonLines        = _poisonLines,
            IsDiseased         = _diseased,
            CapturedAt         = _now(),
        };

        _inBlock = false;
        ResetBlock();
    }

    private void ResetBlock()
    {
        _regions.Clear();
        _patient       = "";
        _currentRegion = "";
        _rawVitality   = null;
        _remainingVitality = null;
        _vitalityWord  = null;
        _poisoned      = false;
        _poisonLines   = 0;
        _diseased      = false;
    }

    private void Record(string region, InjuryAxis axis, WoundSeverity severity)
    {
        if (!_regions.TryGetValue(region, out var axes))
            _regions[region] = axes = new Dictionary<InjuryAxis, WoundSeverity>();
        axes[axis] = severity;
    }

    private void ReadVitality(string line)
    {
        var left = VitalityRemainingRe.Match(line);
        if (left.Success && int.TryParse(left.Groups["pct"].Value, out var remaining))
        {
            _remainingVitality = remaining;
            return;
        }
        var loss = VitalityRe.Match(line);
        if (loss.Success && int.TryParse(loss.Groups["pct"].Value, out var pct))
            _rawVitality = pct;
        var word = VitalityWordRe.Match(line);
        if (word.Success) _vitalityWord = word.Groups["word"].Value.Trim();
    }

    private static bool IsTerminator(string line) =>
        line.StartsWith("Roundtime", StringComparison.OrdinalIgnoreCase) ||
        line.StartsWith("You sense (", StringComparison.OrdinalIgnoreCase) ||
        line.TrimStart().StartsWith(">", StringComparison.Ordinal);

    private static InjuryAxis AxisOf(string kind, string depth)
    {
        var fresh    = kind.StartsWith("Fresh",    StringComparison.OrdinalIgnoreCase);
        var external = depth.StartsWith("External", StringComparison.OrdinalIgnoreCase);
        return fresh
            ? (external ? InjuryAxis.FreshExternal : InjuryAxis.FreshInternal)
            : (external ? InjuryAxis.ScarExternal  : InjuryAxis.ScarInternal);
    }

    /// <summary>
    /// Map a severity word to its rung. Matched against the LONGEST rungs first
    /// so "very harmful" cannot be read as "harmful" — every qualified rung
    /// contains its unqualified twin as a suffix, which is the trap in this
    /// ladder.
    /// </summary>
    public static WoundSeverity ParseSeverity(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return WoundSeverity.None;
        var t = text.Trim().ToLowerInvariant();

        // Exact first — the common case, and unambiguous.
        for (int i = 0; i < Ladder.Length; i++)
            if (t == Ladder[i]) return (WoundSeverity)(i + 1);

        // Then longest-wins containment, for a line that carried extra words.
        var best = WoundSeverity.None;
        var bestLen = 0;
        for (int i = 0; i < Ladder.Length; i++)
        {
            if (Ladder[i].Length <= bestLen) continue;
            if (t.Contains(Ladder[i], StringComparison.Ordinal))
            {
                best    = (WoundSeverity)(i + 1);
                bestLen = Ladder[i].Length;
            }
        }
        return best;
    }

    /// <summary>The display word for a rung — the inverse of
    /// <see cref="ParseSeverity"/>.</summary>
    public static string SeverityName(WoundSeverity severity) =>
        severity == WoundSeverity.None ? "none" : Ladder[(int)severity - 1];

    /// <summary>The line an empath gets over the link when a transfer has
    /// emptied one of the patient's wounds: "You sense that Renucci's internal
    /// right arm wounds are fully healed." (live log 2026-12-22).</summary>
    private static readonly Regex HealedRe = HealedRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*You sense that (?<name>.+?)'s (?<depth>internal|external) (?<region>[a-z ]+?) (?<kind>wounds|scars) are fully healed\.?\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex HealedRegex();

    /// <summary>
    /// Read a "fully healed" line: whose wound it was, the region (the same
    /// ids a block uses) and which of the four axes emptied. False for any
    /// other text.
    /// </summary>
    public static bool TryParseHealed(string? line, out string patient, out string region, out InjuryAxis axis)
    {
        patient = region = "";
        axis = default;
        if (line is null) return false;
        var m = HealedRe.Match(line);
        if (!m.Success) return false;

        patient = m.Groups["name"].Value.Trim();
        var words = m.Groups["region"].Value.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        region = words.Length == 2
                 && (words[0].Equals("left", StringComparison.OrdinalIgnoreCase)
                     || words[0].Equals("right", StringComparison.OrdinalIgnoreCase))
            ? SidedRegionId(words[0], words[1])
            : RegionId(string.Join(' ', words));
        axis = AxisOf(m.Groups["kind"].Value.StartsWith("wound", StringComparison.OrdinalIgnoreCase) ? "Fresh" : "Scars",
                      m.Groups["depth"].Value);
        return patient.Length > 0 && region.Length > 0;
    }

    private static string RegionId(string part)
        => RegionIds.TryGetValue(part, out var id) ? id : part.ToLowerInvariant();

    private static string SidedRegionId(string side, string part)
    {
        if (!SidedIds.TryGetValue(part, out var pair))
            return $"{side.ToLowerInvariant()} {part.ToLowerInvariant()}";
        return side.Equals("LEFT", StringComparison.OrdinalIgnoreCase) ? pair.Left : pair.Right;
    }
}
