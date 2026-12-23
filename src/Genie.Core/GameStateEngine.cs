using Genie.Core.Combat;
using Genie.Core.Config;
using Genie.Core.Events;
using Genie.Core.Models;
using Microsoft.Extensions.Logging;

namespace Genie.Core.GameState;

/// <summary>
/// Subscribes to the <see cref="Parser.DrXmlParser"/> event stream and updates
/// the live <see cref="Models.GameState"/> singleton.
///
/// This is the single source of truth for "what is the character doing right now."
/// The AI context buffer reads from here; scripts read from here; the UI binds to here.
/// </summary>
public sealed partial class GameStateEngine : IDisposable
{
    private readonly Models.GameState        _state;
    private readonly ILogger<GameStateEngine> _log;
    private readonly IDisposable             _subscription;

    /// <summary>Assess-stream block state machine — owns the accumulation into
    /// <c>State.Combat.Assess</c> (public #313).</summary>
    private readonly AssessTracker           _assess;

    /// <summary><c>perceive health</c> block state machine (public #277). Lives
    /// here for the same reason the assess tracker does: it is a plain-TEXT
    /// block, so it cannot live in the XML parser, and the engine is already
    /// the thing that sees every text line with its stream attached.</summary>
    private readonly Health.PerceiveHealthParser _perceive;

    public Models.GameState State => _state;

    /// <summary>
    /// Optional live config, wired by <c>GenieCore</c>. Supplies
    /// <see cref="GenieConfig.RoundTimeOffset"/> — a client-side timing margin
    /// added to each roundtime so scripts (and the RT display) treat RT as
    /// lasting a little longer, guarding against server/network lag. Read live,
    /// so a <c>#config roundtimeoffset</c> change applies to the next RT.
    /// </summary>
    public GenieConfig? Config { get; set; }

    /// <summary>
    /// Publishes events the engine SYNTHESIZES from plain text — today only
    /// <see cref="PatientHealthEvent"/> (public #277), which has no XML tag to
    /// come from. Wired by <c>GenieCore</c> to the same relay parser events go
    /// out on, so a consumer subscribes once and sees both.
    ///
    /// <para>Safe from feedback: the engine subscribes to the PARSER's stream,
    /// not to the relay it emits on.</para>
    /// </summary>
    public Action<GameEvent>? Emit { get; set; }

    public GameStateEngine(
        IObservable<GameEvent> gameEvents,
        Models.GameState       state,
        ILogger<GameStateEngine> log,
        Func<DateTimeOffset>?  utcNow = null)
    {
        _state  = state;
        _log    = log;
        _utcNow = utcNow ?? (static () => DateTimeOffset.UtcNow);
        // Shares the engine's clock so a test (or a replay) that fakes time
        // sees a consistent CapturedAt.
        _assess = new AssessTracker(state.Combat.Assess, () => _utcNow());
        _perceive = new Health.PerceiveHealthParser(() => _utcNow());
        _subscription = gameEvents.Subscribe(Apply);
    }

    /// <summary>Clock seam for tests — production always reads the real clock.</summary>
    private readonly Func<DateTimeOffset> _utcNow;

    // ── Server-clock offset (public #261) ────────────────────────────────────
    // Roundtime, cast time, and spell-prep time all arrive as ABSOLUTE server
    // epochs, but every consumer compares them against the LOCAL clock — so any
    // skew between the player's PC and DR's host landed straight in the values
    // (a machine 97s behind the server displayed `roundtime 3` as a 100-second
    // RT, wedged #send, and stalled every RT-gated script). Genie 4 was immune
    // by construction: it derived RT as `roundTime − gametime`, two SERVER
    // values, and only then anchored the interval locally (Game.cs:2278-2288).
    //
    // Same idea here, applied once at ingestion: every <prompt time=…/> learns
    // `offset = serverNow − localNow`, and each server instant is converted to
    // a local instant (`server − offset`) as it is stored. Consumers — the RT
    // badge, the command queue's RT gate, $roundtime, $spelltime — stay
    // untouched and keep comparing against the local clock, now correctly.
    //
    // Until the first prompt arrives the offset is unknown and values pass
    // through unconverted (the pre-fix behavior — <roundTime> can precede the
    // first <prompt>). Implausible prompt stamps (epoch 0 from a parse
    // fallback, ancient garbage) never teach the offset. In replay, recorded
    // prompts are in the past, so the learned offset is large and negative and
    // the conversion lands recorded RTs at their correct RELATIVE position —
    // replay roundtimes now count down instead of reading as long-expired
    // (that documented quirk is gone by design).
    private TimeSpan? _serverClockOffset;

    /// <summary>Server-instant → local-instant using the learned offset;
    /// pass-through until the first plausible prompt teaches one.</summary>
    private DateTimeOffset ToLocalInstant(DateTimeOffset serverInstant)
        => _serverClockOffset is { } o ? serverInstant - o : serverInstant;

    /// <summary>Earliest prompt stamp accepted as a clock source (2001-09-09,
    /// epoch 1e9) — rejects epoch-0 fallbacks and garbage without rejecting
    /// any clock a real machine could plausibly have.</summary>
    private static readonly DateTimeOffset MinPlausiblePrompt =
        DateTimeOffset.FromUnixTimeSeconds(1_000_000_000);

    private void Apply(GameEvent evt)
    {
        switch (evt)
        {
            // ── Vitals ────────────────────────────────────────────────────
            case ProgressBarEvent pb:
                ApplyProgressBar(pb);
                break;

            case ResourceEvent res:
                _log.LogTrace("Resource {Id}={Value}", res.ResourceId, res.Value);
                break;

            case RoomImageEvent img:
                // "0" = no artwork → store empty so consumers read "no image".
                _state.Room.ImageId = img.PictureId == "0" ? "" : img.PictureId;
                break;

            // ── Named components (room, status text strings) ──────────────
            case ComponentEvent comp:
                _state.Components[comp.ComponentId] = comp.Content;
                ApplyComponent(comp);
                break;

            // ── Round / cast time ─────────────────────────────────────────
            case RoundTimeEvent rt:
            {
                // Server instant → local instant first (#261, see
                // _serverClockOffset), THEN the user's RoundTimeOffset margin
                // (Genie 4 parity): extend the RT end by the configured seconds
                // so RT-gating waits a safety margin past the server's stated
                // end. Default 0 → no change.
                var localEnd = ToLocalInstant(rt.ExpiresAt);
                var rtOffset = Config?.RoundTimeOffset ?? 0;
                _state.Combat.RoundTimeEnd =
                    rtOffset != 0 ? localEnd.AddSeconds(rtOffset) : localEnd;
                break;
            }

            case CastTimeEvent ct:
                _state.Combat.CastTimeEnd = ToLocalInstant(ct.ExpiresAt);
                break;

            // ── Indicators ────────────────────────────────────────────────
            case IndicatorEvent ind:
                ApplyIndicator(ind);
                break;

            // ── Injuries (per body region) ────────────────────────────────
            case InjuryEvent inj:
                _state.Injuries[inj.Area] = new InjuryReading(inj.Kind, inj.Severity);
                break;

            case HealthSummaryEvent summary:
                ApplyHealthSummary(summary);
                break;

            // ── Held items ────────────────────────────────────────────────
            case HeldItemEvent held:
                if (held.Hand == Hand.Left)
                {
                    _state.Inventory.LeftHand     = held.Display;
                    _state.Inventory.LeftHandNoun = held.Noun;
                    _state.Inventory.LeftExistId  = held.ExistId;
                }
                else
                {
                    _state.Inventory.RightHand     = held.Display;
                    _state.Inventory.RightHandNoun = held.Noun;
                    _state.Inventory.RightExistId  = held.ExistId;
                }
                break;

            // ── Spell ─────────────────────────────────────────────────────
            case SpellEvent spell:
            {
                var newName = spell.SpellName ?? string.Empty;
                var isNone  = newName.Trim().Length == 0
                              || newName.Equals("None", StringComparison.OrdinalIgnoreCase);
                var changed = !string.Equals(newName, _state.Combat.PreparedSpell,
                                             StringComparison.OrdinalIgnoreCase);
                _state.Combat.PreparedSpell = newName;
                // Stamp the prep-time start on a new/changed spell (Genie 4
                // SetSpellTime); clear it when nothing is prepared. A duplicate
                // refresh of the same spell keeps the original start.
                if (isNone)
                {
                    _state.Combat.SpellTimeStart = null;
                    _state.Combat.SpellTimeStartServerEpoch = 0;
                }
                else if (changed || _state.Combat.SpellTimeStart is null)
                {
                    // Local stamp (no <spelltime> tag yet). The raw-epoch twin
                    // gets the server-equivalent instant so $spellstarttime
                    // stays composable with the raw $casttime even on this
                    // fallback path; without a learned offset it degrades to
                    // the local epoch — the pre-#261 behavior.
                    var now = _utcNow();
                    _state.Combat.SpellTimeStart = now;
                    _state.Combat.SpellTimeStartServerEpoch =
                        (_serverClockOffset is { } off ? now + off : now).ToUnixTimeSeconds();
                }
                break;
            }

            // <spelltime value='epoch'/> — server-authoritative prep start.
            // Overrides the local UtcNow stamp above (Genie 4 Game.cs:2131 sets
            // $spellstarttime from it), but only while a spell is actually held:
            // with nothing prepared G4 forces the var to 0, i.e. ignores the tag.
            case SpellTimeEvent st:
            {
                var held = _state.Combat.PreparedSpell.Trim().Length > 0
                           && !_state.Combat.PreparedSpell.Equals("None", StringComparison.OrdinalIgnoreCase);
                // Server epoch → local instant (#261): $spelltime counts UP
                // from this stamp, so a skewed clock bent it in the opposite
                // direction from the RT count-downs. The raw-epoch twin keeps
                // the tag's own value for $spellstarttime.
                if (held)
                {
                    _state.Combat.SpellTimeStart = ToLocalInstant(st.StartsAt);
                    _state.Combat.SpellTimeStartServerEpoch = st.StartsAt.ToUnixTimeSeconds();
                }
                break;
            }

            // ── Navigation ────────────────────────────────────────────────
            case NavEvent nav:
                if (int.TryParse(nav.RoomId, out var rid) && rid != _state.Room.RoomId)
                {
                    _state.Room.RoomId = rid;
                    // Engagement is room-local — the old room's creatures (and
                    // their exist ids) are gone once we move (public #202).
                    _state.Combat.CreatureStatuses.Clear();
                    // The assess snapshot described THAT room's creatures by
                    // the same exist ids, so it goes with them (public #313).
                    _assess.Reset();
                }
                break;

            // ── Per-creature combat status ────────────────────────────────
            case CreatureStatusEvent crtr:
                _state.Combat.CreatureStatuses[crtr.ExistId] =
                    new CreatureStatusReading(crtr.Hostile, crtr.Disengaged, crtr.Flying);
                break;

            // ── Assess block reset (<clearStream id="assess"/>) ────────────
            case ClearStreamEvent clear:
                _assess.OnClearStream(clear.StreamId);
                break;

            // ── Guild (from `info` verb) ──────────────────────────────────
            case GuildEvent guild:
                _state.GuildName = guild.Guild;
                _state.Guild     = MapGuild(guild.Guild);
                break;

            // ── Character name (Lich attach ident, issue #127) ────────────
            case CharacterNameEvent cn when !string.IsNullOrWhiteSpace(cn.Name):
                _state.CharacterName = cn.Name.Trim();
                break;

            // ── Session identity (<app char=… game=…/>) ───────────────────
            case AppEvent app when !string.IsNullOrWhiteSpace(app.Character):
                _state.CharacterName = app.Character.Trim();
                break;

            // ── Compass exits ──────────────────────────────────────────────
            case CompassEvent compass:
                _state.Room.CompassExits = compass.RawXml;
                break;

            // ── Prompt ────────────────────────────────────────────────────
            case PromptEvent prompt:
                _state.LastPrompt = prompt.ServerTime;
                // Learn the server-clock offset from every plausible prompt
                // (#261). Last-prompt-wins, no smoothing — skew is stable and
                // DR prompts arrive constantly, so jitter is bounded by one
                // network round-trip, well under the 1s the RT display rounds
                // to anyway. $gametime stays the RAW server epoch.
                if (prompt.ServerTime >= MinPlausiblePrompt)
                    _serverClockOffset = prompt.ServerTime - _utcNow();
                // A perceive / touch block ends with the response; some forms
                // (touch) carry no text terminator at all (public #263).
                _perceive.EndOfResponse();
                PublishPerceive();
                break;

            // ── Main-window text (e.g. the `exp all` skill table) ─────────
            case TextEvent text:
                ApplyText(text);
                break;

            // ── Unknown tags → logged for AI training analysis ────────────
            case UnknownTagEvent unk:
                _log.LogDebug("UnknownTag [{Name}]: {Raw}", unk.TagName, unk.RawXml);
                break;
        }
    }

    // ── ProgressBar → Vitals ─────────────────────────────────────────────────

    private void ApplyProgressBar(ProgressBarEvent pb)
    {
        // health2 (the injuries-dialog bar) folds onto health here — it is the
        // same figure and it arrives BEFORE the first minivitals bar.
        //
        // One bar per event, never a bundle (#333). A 45-minute recording's 653
        // minivitals blocks decomposed as mana 338, stamina 259, concentration
        // 38, health 18 — so DR sends whichever vital changed, not a full set.
        // This switch is already per-bar and must stay that way: anything that
        // treated a block as "here are all the vitals" would zero the ones the
        // server simply did not mention.
        switch (VitalBars.Normalize(pb.BarId))
        {
            case "health":        _state.Vitals.Health         = pb.Value; break;
            case "mana":          _state.Vitals.Mana           = pb.Value; break;
            case "spirit":        _state.Vitals.Spirit         = pb.Value; break;
            case "stamina":       _state.Vitals.StaminaFatigue = pb.Value; break;
            case "concentration": _state.Vitals.Concentration  = pb.Value; break;
            case "encumbrance":   _state.Vitals.Encumbrance    = pb.Value; break;
            default:
                _log.LogDebug("Unknown progressBar id: {Id}={Value}", pb.BarId, pb.Value);
                break;
        }
    }

    /// <summary>Map a raw guild display name (from the <c>info</c> verb) to the
    /// <see cref="DrGuild"/> enum used by skill-gated mapper logic. Un-guilded
    /// ("Commoner") and anything unrecognised map to <see cref="DrGuild.Unknown"/>.</summary>
    private static DrGuild MapGuild(string raw)
        => raw.Replace(" ", "").Replace("'", "").Trim().ToLowerInvariant() switch
        {
            "barbarian"   => DrGuild.Barbarian,
            "bard"        => DrGuild.Bard,
            "cleric"      => DrGuild.Cleric,
            "empath"      => DrGuild.Empath,
            "moonmage"    => DrGuild.MoonMage,
            "paladin"     => DrGuild.Paladin,
            "ranger"      => DrGuild.Ranger,
            "thief"       => DrGuild.Thief,
            "trader"      => DrGuild.Trader,
            "warriormage" => DrGuild.WarriorMage,
            "necromancer" => DrGuild.Necromancer,
            _             => DrGuild.Unknown,
        };

    // ── Component → Room state ────────────────────────────────────────────────

    private void ApplyComponent(ComponentEvent comp)
    {
        var idLower = comp.ComponentId.ToLowerInvariant();

        // ── exp <SkillName> — skill rank → SkillStore ──────────────────────
        // DR emits these whenever a skill ticks: the component ID is
        // `exp Climbing`, the content is "Climbing: 100 33% (3/34)".
        // We parse the rank int out of the content and feed SkillStore
        // for the AutoMapper's weighted pathfinder. Format documented in
        // test_results/naper_session_findings.md.
        if (idLower.StartsWith("exp ", StringComparison.Ordinal))
        {
            ParseAndStoreSkillRank(idLower.Substring(4), comp.Content);
            return;
        }

        switch (idLower)
        {
            case "room title":   _state.Room.Title       = comp.Content; break;
            case "room desc":    _state.Room.Description = comp.Content; break;
            case "room exits":   _state.Room.Exits       = comp.Content; break;
            case "room objs":
                _state.Room.Objects = comp.Content;
                // Monster count: filter the bold creature phrases through the
                // ignore list (by default, the two death markers). Recomputes
                // every room update — empty when nothing is bold.
                _lastRoomBoldNames       = comp.BoldNames;
                _state.Room.Creatures    = FilterCreatures(comp.BoldNames, Config?.IgnoreMonsterList);
                _state.Room.MonsterCount = _state.Room.Creatures.Count;
                break;
            case "room players": _state.Room.Players     = comp.Content; break;

            // Stance
            case "pc stance":
                _state.Combat.Stance = ParseStance(comp.Content);
                break;

            // Character identity (received on login)
            case "pc name":
                _state.CharacterName = comp.Content.Trim();
                break;
        }
    }

    private static readonly System.Text.RegularExpressions.Regex SkillRankRegex = SkillRankPattern();
    [System.Text.RegularExpressions.GeneratedRegex(@"\b(?<rank>\d+)\s+\d+%", System.Text.RegularExpressions.RegexOptions.None)]
    private static partial System.Text.RegularExpressions.Regex SkillRankPattern();

    /// <summary>
    /// Extract the integer rank from a skill-component content string and
    /// push it into <see cref="GameState.LiveSkills"/>. Resilient to
    /// formatting variations: looks for the first "NNN MM%" pair, where
    /// NNN is the rank and MM is the percentage toward next rank.
    /// </summary>
    private void ParseAndStoreSkillRank(string skillName, string content)
    {
        if (string.IsNullOrWhiteSpace(skillName) || string.IsNullOrWhiteSpace(content))
            return;

        var match = SkillRankRegex.Match(content);
        if (!match.Success) return;
        if (!int.TryParse(match.Groups["rank"].Value, out var rank)) return;

        // Skill names in DR's component IDs are lowercased ("exp climbing").
        // Title-case the first letter so the UI / pathfinder see
        // "Climbing" rather than "climbing" — minor cosmetic.
        var displayName = char.ToUpperInvariant(skillName[0]) + skillName.Substring(1);
        _state.LiveSkills.SetRank(displayName, rank);
    }

    // ── `exp all` / `exp` text table → skill ranks ─────────────────────────────
    // The per-skill <component id='exp X'> push only carries skills the character
    // is ACTIVELY learning — it is EMPTY for every other skill (verified against
    // recorded sessions: a full `exp all` yields ~54 empty exp components and only
    // rexp/tdp/favor with content). The authoritative full rank list is the text
    // table that `exp all` prints to the main window. Without parsing it the
    // SkillStore stays empty after a manual `exp all`, so the pathfinder gets no
    // ranks and the Mapper's "fetch your skills" banner never auto-dismisses
    // (the banner hides on SkillStore.Changed). We parse the table here, bracketed
    // by its "Showing all skills…" header and "Total Ranks Displayed:" footer so
    // ordinary game text is never mistaken for a skill row.
    private bool _inExpTable;

    // Matches one "SkillName:  RANK PCT%" entry. Skill names are Title-Case and may
    // contain spaces ("Shield Usage", "Twohanded Edged"); a row carries two columns,
    // so Matches() is run globally over the line. The rank is the first integer, the
    // percent (toward next rank) is discarded.
    private static readonly System.Text.RegularExpressions.Regex ExpTableRowRegex = ExpTableRowPattern();
    [System.Text.RegularExpressions.GeneratedRegex(@"(?<name>[A-Z][A-Za-z]*(?: [A-Z][A-Za-z]*)*):\s+(?<rank>\d+)\s+\d+%", System.Text.RegularExpressions.RegexOptions.None)]
    private static partial System.Text.RegularExpressions.Regex ExpTableRowPattern();

    /// <summary>Streams a perceive / touch block can arrive on (see ApplyText).</summary>
    private static readonly HashSet<string> PerceiveStreams =
        new(StringComparer.OrdinalIgnoreCase) { "main", "familiar" };

    /// <summary>Publish a perceive reading the parser has just completed, if any.</summary>
    private void PublishPerceive()
    {
        if (_perceive.TakeCompleted() is { } chart)
        {
            _state.PatientHealth[chart.Patient] = chart;
            Emit?.Invoke(new PatientHealthEvent(chart));
        }
    }

    /// <summary>
    /// "You sense that Renucci's internal right arm wounds are fully healed."
    /// The transfer an empath started has finished, and DR sends nothing else:
    /// no new block for the patient, and no report of the wound arriving on the
    /// empath. So both charts are moved here. The patient's loses that one
    /// reading; the player's own gains it at the rung the patient had, marked
    /// as an estimate until a `health` or `perceive health self` measures it.
    ///
    /// <para>A touch block shows one reading per side of a part, the fresh
    /// wound hiding any scar under it, so the patient's chart cannot say what
    /// the healed wound uncovered. That takes another touch.</para>
    /// </summary>
    private void ApplyHealedLine(string text)
    {
        if (!Health.PerceiveHealthParser.TryParseHealed(text, out var patient, out var region, out var axis))
            return;

        var taken = Health.WoundSeverity.None;
        _state.PatientHealth.TryGetValue(patient, out var theirs);
        if (theirs is not null && theirs.Regions.TryGetValue(region, out var had))
            taken = had[axis];

        // The player's own chart first: listeners show the newest reading, and
        // the patient being worked on is the one that should stay in front.
        _state.PatientHealth.TryGetValue(Health.PatientHealth.SelfPatient, out var mine);
        var gained = (Health.WoundSeverity)Math.Max((int)taken, (int)Health.WoundSeverity.Insignificant);
        var own = mine is not null && mine.Regions.TryGetValue(region, out var ownRegion)
            ? ownRegion[axis] : Health.WoundSeverity.None;
        if (gained > own)
            Publish(WithAxis(mine, Health.PatientHealth.SelfPatient, region, axis, gained, estimate: true));

        if (theirs is not null && taken != Health.WoundSeverity.None)
            Publish(WithAxis(theirs, theirs.Patient, region, axis, Health.WoundSeverity.None, theirs.IsEstimate));

        void Publish(Health.PatientHealth chart)
        {
            _state.PatientHealth[chart.Patient] = chart;
            Emit?.Invoke(new PatientHealthEvent(chart));
        }
    }

    /// <summary>A copy of <paramref name="chart"/> (or an empty chart for
    /// <paramref name="patient"/>) with one axis of one region set; None
    /// removes it, and a region left with no reading is dropped.</summary>
    private Health.PatientHealth WithAxis(
        Health.PatientHealth? chart, string patient, string region,
        Health.InjuryAxis axis, Health.WoundSeverity severity, bool estimate)
    {
        var regions = new Dictionary<string, Health.RegionInjuries>(StringComparer.OrdinalIgnoreCase);
        if (chart is not null)
            foreach (var (id, r) in chart.Regions) regions[id] = r;

        var axes = new Dictionary<Health.InjuryAxis, Health.WoundSeverity>();
        if (regions.TryGetValue(region, out var current))
            foreach (var (a, s) in current.Axes) axes[a] = s;
        if (severity == Health.WoundSeverity.None) axes.Remove(axis);
        else axes[axis] = severity;

        if (axes.Count == 0) regions.Remove(region);
        else regions[region] = new Health.RegionInjuries { Region = region, Axes = axes };

        return new Health.PatientHealth
        {
            Patient            = patient,
            Regions            = regions,
            VitalityPercent    = chart?.VitalityPercent,
            VitalityRawPercent = chart?.VitalityRawPercent,
            VitalityWord       = chart?.VitalityWord,
            IsPoisoned         = chart?.IsPoisoned ?? false,
            PoisonLines        = chart?.PoisonLines ?? 0,
            IsDiseased         = chart?.IsDiseased ?? false,
            CapturedAt         = _utcNow(),
            IsEstimate         = estimate,
        };
    }

    /// <summary>
    /// Turn the `health` summary into the player's own chart (public #458), so
    /// everything that reads a perceive reading — the Healing window's figures,
    /// the Injuries panel's wound-and-scar detail — fills from a plain `health`.
    ///
    /// <para>The summary's wording covers a RANGE of perceive rungs. Where the
    /// chart already on file has a rung inside that range for the same wound,
    /// that exact rung is kept: a `health` after a `perceive health self` must
    /// not blur what the perceive measured. Otherwise the range's lowest rung
    /// stands in and the chart is marked as an estimate. Vitality, poison and
    /// disease are carried over from the chart on file: the summary does not
    /// speak of them.</para>
    /// </summary>
    private void ApplyHealthSummary(HealthSummaryEvent summary)
    {
        _state.PatientHealth.TryGetValue(Health.PatientHealth.SelfPatient, out var previous);

        // Exact while every rung is one the chart on file already measured;
        // the first rung taken from the wording alone makes it an estimate.
        var estimate = previous is null || previous.IsEstimate;

        var regions = new Dictionary<string, Health.RegionInjuries>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, axes) in summary.Regions)
        {
            Health.RegionInjuries? known = null;
            previous?.Regions.TryGetValue(id, out known);
            IReadOnlyDictionary<Health.InjuryAxis, int>? ceilings = null;
            summary.Ceilings?.TryGetValue(id, out ceilings);

            var rungs = new Dictionary<Health.InjuryAxis, Health.WoundSeverity>();
            foreach (var (axis, severity) in axes)
            {
                var (low, high) = Health.HealthWoundText.RungRange(severity);
                if (low <= 0) continue;
                // A wording the game uses for two severities covers both ranges.
                if (ceilings is not null && ceilings.TryGetValue(axis, out var top) && top > severity)
                    high = Health.HealthWoundText.RungRange(top).High;

                var had  = known is null ? 0 : (int)known[axis];
                var kept = had >= low && had <= high;
                if (!kept) estimate = true;
                rungs[axis] = (Health.WoundSeverity)(kept ? had : low);
            }
            if (rungs.Count > 0)
                regions[id] = new Health.RegionInjuries { Region = id, Axes = rungs };
        }

        // Named, but in a wording the table does not know: its state is unknown,
        // not healed, so what the chart held for it stands.
        foreach (var id in summary.Unread)
            if (!regions.ContainsKey(id) && previous is not null
                && previous.Regions.TryGetValue(id, out var asBefore))
                regions[id] = asBefore;

        // The summary says nothing about vitality, poison or disease. A plain
        // `health` after a `perceive health self` must not wipe what that read.
        var chart = new Health.PatientHealth
        {
            Patient            = Health.PatientHealth.SelfPatient,
            Regions            = regions,
            VitalityPercent    = previous?.VitalityPercent,
            VitalityRawPercent = previous?.VitalityRawPercent,
            VitalityWord       = previous?.VitalityWord,
            IsPoisoned         = previous?.IsPoisoned ?? false,
            PoisonLines        = previous?.PoisonLines ?? 0,
            IsDiseased         = previous?.IsDiseased ?? false,
            CapturedAt         = _utcNow(),
            IsEstimate         = estimate,
        };
        _state.PatientHealth[chart.Patient] = chart;
        Emit?.Invoke(new PatientHealthEvent(chart));
    }

    private void ApplyText(TextEvent te)
    {
        // Assess stream → structured rows (public #313). Nothing further down
        // applies to it — the exp table is main-stream text — so it returns
        // here rather than falling through.
        if (string.Equals(te.Stream, AssessTracker.StreamId, StringComparison.OrdinalIgnoreCase))
        {
            _assess.OnText(te);
            return;
        }

        var text = te.Text;
        if (string.IsNullOrEmpty(text)) return;

        // perceive health / "<patient>'s injuries include" (public #277). The
        // block has no stream of its own, so it is fed from here. `perceive
        // health` arrives as main-stream text; an empath's `touch <patient>`
        // arrives inside <pushStream id="familiar"> (live recording 2026-09-30,
        // public #263), so both are read. Every stream that carries player
        // speech stays out deliberately: a thought or a whisper quoting one of
        // these lines must not open a block or add a wound to anybody's chart.
        if (PerceiveStreams.Contains(te.Stream))
        {
            // NOT gated on Feed's return value: a terminator both closes the
            // block and reports false, because the terminator is not part of
            // the block and still has to reach its own consumers. Gating on it
            // would drop exactly the readings that ended the normal way.
            var inBlock = _perceive.Feed(text);
            PublishPerceive();
            if (!inBlock) ApplyHealedLine(text);
        }

        if (text.Contains("Showing all skills", StringComparison.Ordinal))
        {
            _inExpTable = true;
            return;
        }
        if (!_inExpTable) return;
        if (text.Contains("Total Ranks Displayed", StringComparison.Ordinal))
        {
            _inExpTable = false;
            return;
        }

        foreach (System.Text.RegularExpressions.Match m in ExpTableRowRegex.Matches(text))
            if (int.TryParse(m.Groups["rank"].Value, out var rank))
                _state.LiveSkills.SetRank(m.Groups["name"].Value, rank);
    }

    // ── Indicator → Status flags ──────────────────────────────────────────────

    private void ApplyIndicator(IndicatorEvent ind)
    {
        var status = ind.IndicatorId.ToUpperInvariant() switch
        {
            "ICONKNEELING"  => CharacterStatus.Kneeling,
            "ICONPRONE"     => CharacterStatus.Prone,
            "ICONSITTING"   => CharacterStatus.Sitting,
            "ICONSTUNNED"   => CharacterStatus.Stunned,
            "ICONWEBBED"    => CharacterStatus.Webbed,
            "ICONBLEEDING"  => CharacterStatus.Bleeding,
            "ICONPOISONED"  => CharacterStatus.Poisoned,
            "ICONDISEASED"  => CharacterStatus.Diseased,
            "ICONHIDDEN"    => CharacterStatus.Hidden,
            "ICONINVISIBLE" => CharacterStatus.Invisible,
            "ICONJOINED"    => CharacterStatus.Joined,
            "ICONDEAD"      => CharacterStatus.Dead,
            _               => (CharacterStatus?)null
        };

        if (status is null) return;

        if (ind.Visible)
            _state.ActiveStatuses[status.Value] = 0;
        else
            _state.ActiveStatuses.TryRemove(status.Value, out _);
    }

    private static Stance ParseStance(string text) =>
        text.ToLowerInvariant() switch
        {
            "offensive" => Stance.Offensive,
            "advance"   => Stance.Advance,
            "forward"   => Stance.Forward,
            "neutral"   => Stance.Neutral,
            "guarded"   => Stance.Guarded,
            "defensive" => Stance.Defensive,
            _           => Stance.Unknown
        };

    // Bold phrases from the most recent "room objs" event, kept so the ignore
    // filter can be re-applied when the list changes between room updates.
    private IReadOnlyList<string>? _lastRoomBoldNames;

    /// <summary>
    /// Re-filter the current room's creatures against the live ignore list
    /// without waiting for the next <c>room objs</c> event. GenieCore calls
    /// this when <c>monstercountignorelist</c> changes (Mobs-panel editor or
    /// typed <c>#config</c>). No-op before the first room update — there is
    /// nothing recorded to re-filter, and Room.Creatures may hold state carried
    /// across a reconnect that we must not wipe.
    /// </summary>
    public void RecomputeCreatures()
    {
        if (_lastRoomBoldNames is null) return;
        _state.Room.Creatures    = FilterCreatures(_lastRoomBoldNames, Config?.IgnoreMonsterList);
        _state.Room.MonsterCount = _state.Room.Creatures.Count;
    }

    private sealed record IgnoreRegexCache(string Pattern, System.Text.RegularExpressions.Regex? Regex);
    private static IgnoreRegexCache? _ignoreRegexCache;

    private static System.Text.RegularExpressions.Regex? GetIgnoreRegex(string rawPattern)
    {
        var cached = _ignoreRegexCache;
        if (cached is not null && string.Equals(cached.Pattern, rawPattern, StringComparison.Ordinal))
            return cached.Regex;

        // Genie 4 matched "(dead)" literally. Older settings and scripts still
        // supply its default pair, sometimes followed by custom alternatives.
        // Keep capture 1 so backreferences in those alternatives don't shift.
        var pattern = rawPattern;
        const string legacy = "appears dead|(dead)";
        if (pattern == legacy || pattern.StartsWith(legacy + "|", StringComparison.Ordinal))
            pattern = @"appears dead|\((dead)\)" + pattern[legacy.Length..];

        System.Text.RegularExpressions.Regex? rx;
        try
        {
            rx = new System.Text.RegularExpressions.Regex(
                pattern,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase |
                System.Text.RegularExpressions.RegexOptions.Compiled);
        }
        catch
        {
            rx = null; // bad pattern → don't drop anything
        }

        _ignoreRegexCache = new IgnoreRegexCache(rawPattern, rx);
        return rx;
    }

    /// <summary>
    /// Exclude bold creature phrases that match the monster-count ignore list.
    /// An empty or malformed regular expression keeps all creatures.
    /// </summary>
    private static IReadOnlyList<string> FilterCreatures(
        IReadOnlyList<string>? boldNames, string? ignoreList)
    {
        if (boldNames is null || boldNames.Count == 0) return System.Array.Empty<string>();
        if (string.IsNullOrWhiteSpace(ignoreList)) return boldNames;

        var rx = GetIgnoreRegex(ignoreList);
        if (rx is null) return boldNames;

        var kept = new List<string>(boldNames.Count);
        foreach (var name in boldNames)
            if (!rx.IsMatch(name)) kept.Add(name);
        return kept;
    }

    public void Dispose() => _subscription.Dispose();
}
