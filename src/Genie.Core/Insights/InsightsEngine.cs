using Genie.Core.Events;
using Genie.Core.Extensions.Builtin;

namespace Genie.Core.Insights;

/// <summary>
/// Session Insights: a deterministic, local-only insights engine.
/// Accumulates typed facts into a <see cref="SessionModel"/>
/// and runs built-in detectors over them — failure clusters, stalled skills,
/// mind lock, script label loops, sustained heavy burden, mid-run script
/// reloads. Purely rule-based; nothing leaves the machine.
/// <para>
/// <b>Advisory only:</b> this engine OBSERVES. It has no
/// reference to the command pipeline or the connection, and its output is
/// typed <see cref="InsightFinding"/>s for the player to read. Keep it that
/// way — do not hand it a send delegate.
/// </para>
/// <para>
/// Threading: ingestion arrives from the game loop, the connection read-loop
/// (skill pulses) and the script engine's exec lock (label entries). All state
/// is guarded by one internal gate; the ingestion handlers are cheap (append +
/// counter) and never call back into their callers, so holding the script
/// engine's lock while raising <c>LabelEntered</c> cannot deadlock. Events
/// (<see cref="FindingRaised"/>, <see cref="FindingsChanged"/>) fire OUTSIDE
/// the gate, on whichever thread triggered the detector pass — subscribers
/// marshal to the UI themselves.
/// </para>
/// </summary>
public sealed class InsightsEngine
{
    // ── Detector thresholds (internal so tests pin them) ────────────────────
    internal const int FailureWarnCount    = 10;   // cluster → Warning
    internal const int FailureProblemCount = 100;  // cluster → Problem
    internal const int MindLockMindstate   = 34;   // DR mindstate scale is 0–34
    internal const int LoopVisitThreshold  = 40;   // same label per LoopWindow
    internal const int HeavyBurdenValue    = 70;   // encumbrance bar value, or a heavy label
    /// <summary>A skill can only "stall" if it genuinely trained this session —
    /// its mindstate peaked at least this high. Incidental pulses (a glance,
    /// passive defence) stay in the low band and never qualify.</summary>
    internal const int StallTrainingMindstate = 12;
    /// <summary>A sibling only counts as ACTIVELY learning if its latest pulse
    /// carried at least this mindstate. After a rotation change the whole
    /// category keeps pulsing for a while as queued experience drains to zero —
    /// drain pulses sit below this floor, so they don't make deliberately
    /// retired skills look "stalled" against them (an observed false positive).</summary>
    internal const int StallActiveMindstate = 5;
    internal static readonly TimeSpan MindLockSustain    = TimeSpan.FromMinutes(10);
    internal static readonly TimeSpan StallSilence       = TimeSpan.FromMinutes(20);
    internal static readonly TimeSpan StallActiveWindow  = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan LoopWindow         = TimeSpan.FromSeconds(60);
    internal static readonly TimeSpan LoopSustain        = TimeSpan.FromMinutes(3);
    internal static readonly TimeSpan HeavyBurdenSustain = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan PendingTimeout     = TimeSpan.FromSeconds(5);
    internal static readonly TimeSpan DetectorInterval   = TimeSpan.FromSeconds(5);
    private  const int PendingCap     = 16;    // type-ahead + script queue headroom
    private  const int LabelWindowCap = 4096;  // hard memory bound per script

    private readonly System.Threading.Lock _gate = new();
    private readonly SessionModel _model = new();
    private readonly Dictionary<string, InsightFinding> _findings = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _dismissed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<DateTimeOffset> _now;
    private DateTimeOffset _lastDetectorPass = DateTimeOffset.MinValue;

    public InsightsEngine(Func<DateTimeOffset>? utcNow = null)
        => _now = utcNow ?? (static () => DateTimeOffset.UtcNow);

    /// <summary>Master switch (<c>#config insights</c>). Off = ingestion and
    /// detectors are skipped; existing findings stay visible until Reset.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>A finding appeared for the first time, or escalated in
    /// severity. The host mirrors it as a gaggable <c>[advisor]</c> line.</summary>
    public event Action<InsightFinding>? FindingRaised;

    /// <summary>Any finding was added, updated, or dismissed — panel refresh.</summary>
    public event Action? FindingsChanged;

    /// <summary>Open findings, newest-first by LastSeen.</summary>
    public IReadOnlyList<InsightFinding> Snapshot()
    {
        lock (_gate)
        {
            var list = new List<InsightFinding>(_findings.Values);
            list.Sort(static (a, b) => b.LastSeen.CompareTo(a.LastSeen));
            return list;
        }
    }

    /// <summary>Remove a finding and suppress its key until <see cref="Reset"/>.</summary>
    public void Dismiss(string key)
    {
        bool changed;
        lock (_gate)
        {
            changed = _findings.Remove(key);
            _dismissed.Add(key);
        }
        if (changed) FindingsChanged?.Invoke();
    }

    /// <summary>Character switch: drop the model, the findings and the
    /// dismissals — the next session starts clean.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _model.Reset();
            _findings.Clear();
            _dismissed.Clear();
            _lastDetectorPass = DateTimeOffset.MinValue;
        }
        FindingsChanged?.Invoke();
    }

    // ── Ingestion ────────────────────────────────────────────────────────────

    public void OnGameEvent(GameEvent e)
    {
        if (!Enabled) return;
        var now = _now();
        List<InsightFinding>? raised = null;
        bool changed = false;
        lock (_gate)
        {
            switch (e)
            {
                case TextEvent t when t.Stream == "main" && !t.DuplicateEcho
                                      && !string.IsNullOrWhiteSpace(t.Text):
                    IngestMainLineLocked(t.Text, now);
                    break;
                case PromptEvent:
                    if (_model.PendingCommands.Count > 0) _model.PendingCommands.Dequeue();
                    break;
                case ProgressBarEvent p when p.BarId.Equals("encumbrance", StringComparison.OrdinalIgnoreCase):
                    IngestBurdenLocked(p, now);
                    break;
                case HeldItemEvent h when h.Display.Length > 0
                                          && !h.Display.Equals("Empty", StringComparison.OrdinalIgnoreCase):
                    _model.SeenInHands[h.Display] = now;
                    if (h.Noun.Length > 0) _model.SeenInHands[h.Noun] = now;
                    break;
                case NavEvent:
                    _model.LastRoomChange = now;
                    break;
            }
            raised = MaybeRunDetectorsLocked(now, ref changed);
        }
        Dispatch(raised, changed);
    }

    public void OnSentCommand(string command)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(command)) return;
        var now = _now();
        lock (_gate)
        {
            if (_model.PendingCommands.Count >= PendingCap) _model.PendingCommands.Dequeue();
            _model.PendingCommands.Enqueue(new PendingCommand(Normalize(command), now));
        }
    }

    /// <summary>A deduplicated experience pulse (name, rank, percent,
    /// mindstate 0–34) — wired to the Experience tracker. Runs on the
    /// connection read-loop thread; kept to appends.</summary>
    public void OnSkillPulse(string name, int rank, int percent, int mindstate)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(name)) return;
        var now = _now();
        lock (_gate)
        {
            _model.LastSkillPulse = now;
            if (!_model.Skills.TryGetValue(name, out var track))
            {
                track = new SkillTrack
                {
                    Name = name,
                    Category = ExperienceExtension.CategoryOf(name),
                    FirstPulse = now,
                    Rank = rank,
                    Percent = percent,
                };
                _model.Skills[name] = track;
            }
            if (rank > track.Rank || (rank == track.Rank && percent > track.Percent))
                track.LastGain = now;
            track.Rank = rank;
            track.Percent = percent;
            track.Mindstate = mindstate;
            if (mindstate > track.MaxMindstate) track.MaxMindstate = mindstate;
            track.LastPulse = now;
            if (mindstate >= MindLockMindstate) track.LockedSince ??= now;
            else track.LockedSince = null;
        }
    }

    public void OnScriptStarted(string name)
    {
        if (!Enabled) return;
        var now = _now();
        lock (_gate)
            _model.ScriptTracks[name] = new ScriptTrack { Name = name, StartedAt = now };
    }

    public void OnScriptFinished(string name)
    {
        if (!Enabled) return;
        lock (_gate) _model.ScriptTracks.Remove(name);
    }

    /// <summary>Raised under the script engine's exec lock on the hot path —
    /// this handler must stay an append and a trim, nothing more.</summary>
    public void OnLabelEntered(string script, string label)
    {
        if (!Enabled) return;
        var now = _now();
        lock (_gate)
        {
            if (!_model.ScriptTracks.TryGetValue(script, out var track))
            {
                // Started before this engine existed, or the start event raced:
                // begin tracking from here.
                track = new ScriptTrack { Name = script, StartedAt = now };
                _model.ScriptTracks[script] = track;
            }
            track.LabelWindow.Enqueue((now, label));
            var cutoff = now - LoopWindow;
            while (track.LabelWindow.Count > 0
                   && (track.LabelWindow.Peek().At < cutoff || track.LabelWindow.Count > LabelWindowCap))
                track.LabelWindow.Dequeue();
        }
    }

    /// <summary>A running script was reloaded from disk — an immediate Info
    /// finding (a mid-run reload can leave
    /// the script in an unexpected state).</summary>
    public void OnScriptReloaded(string script)
    {
        if (!Enabled) return;
        var now = _now();
        List<InsightFinding> raised = new();
        bool changed = false;
        lock (_gate)
        {
            var key = $"hotreload:{script}";
            var prior = _findings.TryGetValue(key, out var old) ? old.Occurrences : 0;
            UpsertLocked(raised, ref changed, key, InsightSeverity.Info,
                $"script '{script}' was reloaded from disk while it was running",
                "Genie applies an edited script (or an edited include) at the script's next goto. "
                + "A mid-run reload can leave it in an unexpected state — prefer editing scripts while they are stopped.",
                new[] { $"reload observed at {now:HH:mm:ss}" },
                new[] { $"#script pause {script}" },
                prior + 1, now);
        }
        Dispatch(raised, changed);
    }

    /// <summary>Periodic nudge (the host's heartbeat). The detector pass also
    /// piggybacks on event ingestion, so this only matters in quiet stretches.</summary>
    public void Tick()
    {
        if (!Enabled) return;
        List<InsightFinding>? raised = null;
        bool changed = false;
        lock (_gate) raised = MaybeRunDetectorsLocked(_now(), ref changed);
        Dispatch(raised, changed);
    }

    // ── Ingestion internals (locked) ─────────────────────────────────────────

    private void IngestMainLineLocked(string line, DateTimeOffset now)
    {
        // Expire pending commands that never got a visible response.
        while (_model.PendingCommands.Count > 0
               && now - _model.PendingCommands.Peek().SentAt > PendingTimeout)
            _model.PendingCommands.Dequeue();

        if (_model.PendingCommands.Count == 0) return;

        // Only a failure line claims the oldest pending command. Ordinary
        // responses can be many lines long, and letting them drain the queue
        // would misattribute later commands; the prompt that follows every
        // processed command closes successful ones instead.
        if (!IsFailureResponse(line)) return;
        var pending = _model.PendingCommands.Dequeue();
        if (!_model.Failures.TryGetValue(pending.Text, out var cluster))
        {
            cluster = new FailureCluster { Command = pending.Text, First = now, SampleResponse = line.Trim() };
            _model.Failures[pending.Text] = cluster;
        }
        cluster.Count++;
        cluster.Last = now;
    }

    private void IngestBurdenLocked(ProgressBarEvent p, DateTimeOffset now)
    {
        _model.BurdenValue = p.Value;
        _model.BurdenLabel = p.Text ?? "";
        var heavy = p.Value >= HeavyBurdenValue
                    || _model.BurdenLabel.Contains("Heavy", StringComparison.OrdinalIgnoreCase)
                    || _model.BurdenLabel.Contains("Overburden", StringComparison.OrdinalIgnoreCase);
        if (heavy) _model.HeavyBurdenSince ??= now;
        else _model.HeavyBurdenSince = null;
    }

    /// <summary>The response lines that mark a command as having FAILED in a
    /// way worth clustering. Transient blocks (roundtime, stuns, type-ahead)
    /// are deliberately not counted — they resolve themselves.</summary>
    internal static bool IsFailureResponse(string line)
    {
        var t = line.AsSpan().TrimStart();
        return t.StartsWith("What were you referring to", StringComparison.OrdinalIgnoreCase)
            || t.StartsWith("I could not find what you were referring to", StringComparison.OrdinalIgnoreCase)
            || t.StartsWith("Please rephrase that command", StringComparison.OrdinalIgnoreCase)
            || t.StartsWith("You can't go there", StringComparison.OrdinalIgnoreCase)
            || line.Contains("too thick", StringComparison.OrdinalIgnoreCase)
            || line.Contains("too long", StringComparison.OrdinalIgnoreCase)
            || line.Contains("too wide", StringComparison.OrdinalIgnoreCase)
            || line.Contains("won't fit", StringComparison.OrdinalIgnoreCase)
            || line.Contains("no more room", StringComparison.OrdinalIgnoreCase);
    }

    internal static string Normalize(string command)
        => string.Join(' ',
            command.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToLowerInvariant();

    // ── Detectors ────────────────────────────────────────────────────────────

    private List<InsightFinding>? MaybeRunDetectorsLocked(DateTimeOffset now, ref bool changed)
    {
        if (now - _lastDetectorPass < DetectorInterval) return null;
        _lastDetectorPass = now;

        var raised = new List<InsightFinding>();
        DetectFailureClustersLocked(raised, ref changed, now);
        DetectSkillsLocked(raised, ref changed, now);
        DetectScriptLoopsLocked(raised, ref changed, now);
        DetectBurdenLocked(raised, ref changed, now);
        return raised;
    }

    private void DetectFailureClustersLocked(List<InsightFinding> raised, ref bool changed, DateTimeOffset now)
    {
        foreach (var cluster in _model.Failures.Values)
        {
            if (cluster.Count < FailureWarnCount) continue;
            var severity = cluster.Count >= FailureProblemCount
                ? InsightSeverity.Problem : InsightSeverity.Warning;

            var evidence = new List<string>
            {
                $"{cluster.Count} failures between {cluster.First:HH:mm:ss} and {cluster.Last:HH:mm:ss}",
                $"game said: \"{cluster.SampleResponse}\"",
            };
            var actions = new List<string>
            {
                $"Check that the item or target in '{cluster.Command}' is really on your character and spelled exactly as your script config has it.",
            };
            if (cluster.Command.StartsWith("get ", StringComparison.Ordinal))
            {
                var noun = NounOf(cluster.Command);
                if (noun.Length > 0 && !SeenInHandsLocked(noun))
                    evidence.Add($"'{noun}' has not appeared in your hands this session");
            }

            UpsertLocked(raised, ref changed, $"cmdfail:{cluster.Command}", severity,
                $"'{cluster.Command}' has failed {cluster.Count} times",
                "The same command keeps drawing a failure response. A script grinding this loop "
                + "wastes its turn every time — the target is probably missing, vaulted, or misnamed.",
                evidence, actions, cluster.Count, now);
        }
    }

    private void DetectSkillsLocked(List<InsightFinding> raised, ref bool changed, DateTimeOffset now)
    {
        foreach (var skill in _model.Skills.Values)
        {
            // Mind lock: learning capacity saturated for a sustained stretch.
            // The finding retires itself when the pool drains below the lock.
            if (skill.LockedSince is { } since)
            {
                if (now - since >= MindLockSustain)
                {
                    var mins = (int)(now - since).TotalMinutes;
                    UpsertLocked(raised, ref changed, $"mindlock:{skill.Name}", InsightSeverity.Info,
                        $"{skill.Name} has been mind locked for {mins} min",
                        "At mind lock the skill absorbs no further experience — field time spent on it is wasted until the pool drains.",
                        new[] { $"mindstate at maximum since {since:HH:mm:ss}" },
                        Array.Empty<string>(), mins, now);
                }
            }
            else
            {
                ResolveLocked(ref changed, $"mindlock:{skill.Name}");
            }
        }

        DetectStalledByCategoryLocked(raised, ref changed, now);
    }

    /// <summary>Stalled skills, aggregated to ONE finding per category. A skill
    /// qualifies only if it genuinely trained this session (peak mindstate gate)
    /// and then went silent, while at least two category siblings are still
    /// ACTIVELY learning — a recent pulse at a real mindstate, not the slow
    /// drain pulses that follow a deliberate rotation change. When the
    /// condition stops holding, the category's finding retires itself.</summary>
    private void DetectStalledByCategoryLocked(List<InsightFinding> raised, ref bool changed, DateTimeOffset now)
    {
        var stalledByCategory = new Dictionary<string, List<SkillTrack>>(StringComparer.OrdinalIgnoreCase);
        var activeByCategory  = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var categories        = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var skill in _model.Skills.Values)
        {
            if (skill.Category.Length == 0) continue;
            categories.Add(skill.Category);
            if (now - skill.LastPulse < StallActiveWindow && skill.Mindstate >= StallActiveMindstate)
            {
                activeByCategory[skill.Category] = activeByCategory.GetValueOrDefault(skill.Category) + 1;
            }
            else if (now - skill.LastPulse >= StallSilence && skill.MaxMindstate >= StallTrainingMindstate)
            {
                if (!stalledByCategory.TryGetValue(skill.Category, out var list))
                    stalledByCategory[skill.Category] = list = new List<SkillTrack>();
                list.Add(skill);
            }
        }

        foreach (var category in categories)
        {
            var key = $"stalled:{category}";
            if (!stalledByCategory.TryGetValue(category, out var stalled)
                || activeByCategory.GetValueOrDefault(category) < 2)
            {
                ResolveLocked(ref changed, key);
                continue;
            }

            stalled.Sort(static (a, b) => a.LastPulse.CompareTo(b.LastPulse));
            var names = stalled.Select(static s => s.Name).ToList();
            var shown = names.Count <= 4
                ? string.Join(", ", names)
                : string.Join(", ", names.Take(4)) + $", +{names.Count - 4} more";
            var active = activeByCategory[category];
            var title = stalled.Count == 1
                ? $"{names[0]} stopped learning {(int)(now - stalled[0].LastPulse).TotalMinutes} min ago while other {category} skills still are"
                : $"{stalled.Count} {category} skills stopped learning while others still are ({shown})";

            var evidence = new List<string>(stalled.Count + 1);
            foreach (var s in stalled)
                evidence.Add($"{s.Name}: last pulse {s.LastPulse:HH:mm:ss} (rank {s.Rank}.{s.Percent:D2}), peaked at mindstate {s.MaxMindstate}/34");
            evidence.Add($"{active} other {category} skills pulsed at mindstate {StallActiveMindstate}+ within the last {(int)StallActiveWindow.TotalMinutes} min");

            UpsertLocked(raised, ref changed, key, InsightSeverity.Info, title,
                "These skills trained earlier this session and then went quiet while category siblings are still actively learning — "
                + "if a script rotation should still be covering them, that slot may be failing silently.",
                evidence, Array.Empty<string>(), stalled.Count, now);
        }
    }

    private void DetectScriptLoopsLocked(List<InsightFinding> raised, ref bool changed, DateTimeOffset now)
    {
        // A loop only counts as stuck when nothing else is moving: no room
        // change and no experience pulse inside the same window. Any movement
        // clears every candidate and retires open loop findings — the script
        // demonstrably progressed.
        var cutoff = now - LoopWindow;
        var somethingMoved =
            (_model.LastRoomChange is { } room && room >= cutoff)
            || (_model.LastSkillPulse is { } pulse && pulse >= cutoff);

        foreach (var track in _model.ScriptTracks.Values)
        {
            string? topLabel = null;
            int topCount = 0;
            if (!somethingMoved)
            {
                while (track.LabelWindow.Count > 0 && track.LabelWindow.Peek().At < cutoff)
                    track.LabelWindow.Dequeue();
                if (track.LabelWindow.Count >= LoopVisitThreshold)
                {
                    var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    foreach (var (_, label) in track.LabelWindow)
                        counts[label] = counts.GetValueOrDefault(label) + 1;
                    foreach (var (label, count) in counts)
                        if (count > topCount) { topLabel = label; topCount = count; }
                    if (topCount < LoopVisitThreshold) topLabel = null;
                }
            }

            if (topLabel is null || somethingMoved)
            {
                // Loop shape gone (or the world moved): reset the candidate and
                // retire any open finding for this script.
                if (track.LoopCandidateLabel is { } old)
                    ResolveLocked(ref changed, $"scriptloop:{track.Name}:{old}");
                track.LoopCandidateLabel = null;
                track.LoopCandidateSince = null;
                continue;
            }

            // Sustain gate: the shape must hold continuously on the SAME label
            // before it raises — a prep-wait or match-timeout pause loop that
            // resolves itself inside the sustain window (the normal .cmd idiom,
            // the moonmage WAIT_PREP_LOOP false positive) never surfaces.
            if (!string.Equals(track.LoopCandidateLabel, topLabel, StringComparison.OrdinalIgnoreCase))
            {
                if (track.LoopCandidateLabel is { } prev)
                    ResolveLocked(ref changed, $"scriptloop:{track.Name}:{prev}");
                track.LoopCandidateLabel = topLabel;
                track.LoopCandidateSince = now;
                continue;
            }
            if (track.LoopCandidateSince is not { } sinceStart || now - sinceStart < LoopSustain)
                continue;

            var sustainedMins = (int)(now - sinceStart).TotalMinutes;
            UpsertLocked(raised, ref changed, $"scriptloop:{track.Name}:{topLabel}", InsightSeverity.Warning,
                $"script '{track.Name}' may be stuck looping at '{topLabel}' ({topCount}/min for {sustainedMins} min)",
                "The same label has been entered many times a minute, continuously, with no room change and no experience gain — "
                + "the classic shape of a script grinding a failure it cannot see. (Short pause-and-check waits resolve themselves "
                + "and are not reported.)",
                new[]
                {
                    $"'{topLabel}' looping since {sinceStart:HH:mm:ss} ({topCount} entries in the last {(int)LoopWindow.TotalSeconds}s)",
                    "no room change and no experience pulse while it looped",
                },
                new[] { $"#script pause {track.Name}", $"#script abort {track.Name}" },
                topCount, now);
        }
    }

    private void DetectBurdenLocked(List<InsightFinding> raised, ref bool changed, DateTimeOffset now)
    {
        if (_model.HeavyBurdenSince is not { } since)
        {
            ResolveLocked(ref changed, "burden");   // relieved: the card retires itself
            return;
        }
        if (now - since < HeavyBurdenSustain) return;
        var mins = (int)(now - since).TotalMinutes;
        var label = _model.BurdenLabel.Length > 0 ? _model.BurdenLabel : "heavy";
        UpsertLocked(raised, ref changed, "burden", InsightSeverity.Warning,
            $"burden has sat at \"{label}\" for {mins} min — it taxes evasion and hiding",
            "Sustained heavy burden applies a penalty to every roll that cares about load. Stow or vault what you are not using.",
            new[] { $"encumbrance at {_model.BurdenValue} (\"{_model.BurdenLabel}\") since {since:HH:mm:ss}" },
            new[] { "Check `inventory` for stones, gems, or loot you can sell or vault." },
            mins, now);
    }

    // ── Shared plumbing ──────────────────────────────────────────────────────

    private void UpsertLocked(List<InsightFinding> raised, ref bool changed, string key,
        InsightSeverity severity, string title, string detail,
        IReadOnlyList<string> evidence, IReadOnlyList<string> actions,
        int occurrences, DateTimeOffset now)
    {
        if (_dismissed.Contains(key)) return;
        if (_findings.TryGetValue(key, out var old))
        {
            var escalated = severity > old.Severity;
            var updated = old with
            {
                Severity = escalated ? severity : old.Severity,
                Title = title,
                Detail = detail,
                Evidence = evidence,
                SuggestedActions = actions,
                LastSeen = now,
                Occurrences = occurrences,
            };
            _findings[key] = updated;
            if (escalated) raised.Add(updated);
            changed = true;
        }
        else
        {
            var fresh = new InsightFinding(key, severity, title, detail,
                evidence, actions, now, now, occurrences);
            _findings[key] = fresh;
            raised.Add(fresh);
            changed = true;
        }
    }

    /// <summary>A state-based finding whose condition stopped holding retires
    /// itself — the panel shows live problems, not session history (history is
    /// the gaggable <c>[advisor]</c> lines in the main window). Dismissals are
    /// untouched: a dismissed key stays suppressed either way.</summary>
    private void ResolveLocked(ref bool changed, string key)
    {
        if (_findings.Remove(key)) changed = true;
    }

    private bool SeenInHandsLocked(string noun)
    {
        foreach (var display in _model.SeenInHands.Keys)
            if (display.Contains(noun, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>The noun phrase of a get: everything after the verb, stopping
    /// before a "from …" source clause, with a leading "my " dropped.</summary>
    internal static string NounOf(string normalizedGet)
    {
        var rest = normalizedGet.Length > 4 ? normalizedGet[4..] : "";
        var from = rest.IndexOf(" from ", StringComparison.Ordinal);
        if (from >= 0) rest = rest[..from];
        if (rest.StartsWith("my ", StringComparison.Ordinal)) rest = rest[3..];
        return rest.Trim();
    }

    private void Dispatch(List<InsightFinding>? raised, bool changed)
    {
        if (raised is { Count: > 0 })
            foreach (var finding in raised)
                try { FindingRaised?.Invoke(finding); } catch { /* subscriber fault must not poison ingestion */ }
        if (changed)
            try { FindingsChanged?.Invoke(); } catch { }
    }
}
