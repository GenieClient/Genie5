namespace Genie.Core.Insights;

/// <summary>
/// The Session Insights perception layer: typed rolling
/// facts accumulated from game events — never raw text retention. The
/// <see cref="InsightsEngine"/> owns one instance, mutates it under its own
/// gate, and runs the deterministic detectors over it. Nothing here is
/// thread-safe on its own; every access goes through the engine's lock.
/// </summary>
internal sealed class SessionModel
{
    public readonly Dictionary<string, SkillTrack> Skills = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, FailureCluster> Failures = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, ScriptTrack> ScriptTracks = new(StringComparer.OrdinalIgnoreCase);
    public readonly Queue<PendingCommand> PendingCommands = new();

    /// <summary>Item displays seen in either hand this session (lower-cased
    /// display → last seen). Evidence for "that item never reached your hands".</summary>
    public readonly Dictionary<string, DateTimeOffset> SeenInHands = new(StringComparer.OrdinalIgnoreCase);

    public DateTimeOffset? LastRoomChange;
    public DateTimeOffset? LastSkillPulse;

    /// <summary>Current encumbrance (0 = unencumbered) and when it last left
    /// the heavy band — null while it has never been heavy, so "heavy since"
    /// is <see cref="HeavyBurdenSince"/>.</summary>
    public int BurdenValue;
    public string BurdenLabel = "";
    public DateTimeOffset? HeavyBurdenSince;

    public void Reset()
    {
        Skills.Clear();
        Failures.Clear();
        ScriptTracks.Clear();
        PendingCommands.Clear();
        SeenInHands.Clear();
        LastRoomChange = null;
        LastSkillPulse = null;
        BurdenValue = 0;
        BurdenLabel = "";
        HeavyBurdenSince = null;
    }
}

/// <summary>Per-skill learning timeline, fed by the Experience tracker's
/// deduplicated pulses (rank, percent, mindstate 0–34).</summary>
internal sealed class SkillTrack
{
    public string Name = "";
    /// <summary>"armor" / "weapons" / "magic" / "survival" / "lore" / "".</summary>
    public string Category = "";
    public DateTimeOffset FirstPulse;
    public DateTimeOffset LastPulse;
    /// <summary>Last time rank or percent moved UP (a real gain, not a
    /// mindstate-only pulse).</summary>
    public DateTimeOffset? LastGain;
    public int Rank;
    public int Percent;
    public int Mindstate;
    /// <summary>Highest mindstate seen this session — distinguishes a skill
    /// that was genuinely trained from one that pulsed incidentally (a glance,
    /// a passive defence tick). Only genuinely-trained skills can "stall".</summary>
    public int MaxMindstate;
    /// <summary>Set while mindstate has been at/above the mind-lock threshold
    /// continuously; cleared the moment it drops below.</summary>
    public DateTimeOffset? LockedSince;
}

/// <summary>A sent command the engine is still waiting to classify — closed by
/// the first non-empty main-stream line, a prompt, or a timeout.</summary>
internal readonly record struct PendingCommand(string Text, DateTimeOffset SentAt);

/// <summary>Repeated failures of one normalized command (failure
/// clusters keyed by the noun in the failed command).</summary>
internal sealed class FailureCluster
{
    public string Command = "";
    public int Count;
    public DateTimeOffset First;
    public DateTimeOffset Last;
    /// <summary>One sample response line, kept verbatim as evidence.</summary>
    public string SampleResponse = "";
}

/// <summary>Per-running-script telemetry: runtime plus a sliding window of
/// label entries for loop detection.</summary>
internal sealed class ScriptTrack
{
    public string Name = "";
    public DateTimeOffset StartedAt;
    /// <summary>Recent label entries, oldest first. Trimmed to the loop window
    /// on every append, so it stays small even on a hot loop.</summary>
    public readonly Queue<(DateTimeOffset At, string Label)> LabelWindow = new();

    /// <summary>Loop-sustain tracking: the label whose loop shape the detector
    /// is currently watching, and since when it has held continuously. A loop
    /// only raises after it holds for the sustain period — a prep-wait or
    /// match-timeout loop that resolves itself inside that window (the normal
    /// .cmd pause-and-check idiom) never surfaces.</summary>
    public string? LoopCandidateLabel;
    public DateTimeOffset? LoopCandidateSince;
}
