using System;
using System.Collections.Generic;
using System.Linq;
using Genie.Core.Events;
using Genie.Core.Insights;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Session Insights: the deterministic detectors over the
/// typed session model. Each test drives the engine directly with a fake
/// clock — no connection, no parser, nothing leaves the machine.
/// </summary>
public class InsightsEngineTests
{
    /// <summary>A controllable clock plus an engine wired to collectors.</summary>
    private sealed class Rig
    {
        public DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
        public readonly InsightsEngine Engine;
        public readonly List<InsightFinding> Raised = new();
        public int ChangedCount;

        public Rig()
        {
            Engine = new InsightsEngine(() => Now);
            Engine.FindingRaised += f => Raised.Add(f);
            Engine.FindingsChanged += () => ChangedCount++;
        }

        public void Advance(TimeSpan by) => Now += by;

        /// <summary>Advance past the detector interval and run a pass.</summary>
        public void Pass()
        {
            Advance(InsightsEngine.DetectorInterval);
            Engine.Tick();
        }

        public void FailOnce(string command, string response = "What were you referring to?")
        {
            Engine.OnSentCommand(command);
            Engine.OnGameEvent(new TextEvent("main", response));
        }
    }

    // ── Failure clusters ─────────────────────────────────────────────────────

    [Fact]
    public void Repeated_failures_raise_a_warning_then_escalate_to_problem()
    {
        var rig = new Rig();
        for (int i = 0; i < InsightsEngine.FailureWarnCount; i++)
        {
            rig.FailOnce("get WAR HAMMER");
            rig.Advance(TimeSpan.FromSeconds(1));
        }
        rig.Pass();

        var warning = Assert.Single(rig.Raised);
        Assert.Equal("cmdfail:get war hammer", warning.Key);
        Assert.Equal(InsightSeverity.Warning, warning.Severity);
        Assert.Equal(InsightsEngine.FailureWarnCount, warning.Occurrences);
        Assert.Contains(warning.Evidence, e => e.Contains("What were you referring to"));

        for (int i = rig.Raised[0].Occurrences; i < InsightsEngine.FailureProblemCount; i++)
        {
            rig.FailOnce("get war hammer");
            rig.Advance(TimeSpan.FromSeconds(1));
        }
        rig.Pass();

        Assert.Equal(2, rig.Raised.Count);                       // raise + escalation only
        Assert.Equal(InsightSeverity.Problem, rig.Raised[1].Severity);
        var open = Assert.Single(rig.Engine.Snapshot());
        Assert.Equal(InsightsEngine.FailureProblemCount, open.Occurrences);
    }

    [Fact]
    public void Ordinary_response_lines_do_not_drain_the_pending_queue()
    {
        var rig = new Rig();
        rig.Engine.OnSentCommand("look");
        rig.Engine.OnSentCommand("get oak staff");
        // A multi-line ok response to `look` must not consume `get oak staff`'s slot.
        for (int i = 0; i < 5; i++)
            rig.Engine.OnGameEvent(new TextEvent("main", $"Room description line {i}."));
        rig.Engine.OnGameEvent(new PromptEvent(rig.Now));        // closes `look`
        rig.Engine.OnGameEvent(new TextEvent("main", "What were you referring to?"));

        for (int i = 1; i < InsightsEngine.FailureWarnCount; i++)
        {
            rig.Advance(TimeSpan.FromSeconds(1));
            rig.FailOnce("get oak staff");
        }
        rig.Pass();

        var finding = Assert.Single(rig.Raised);
        Assert.Equal("cmdfail:get oak staff", finding.Key);
    }

    [Fact]
    public void A_get_failure_cites_that_the_item_never_reached_the_hands()
    {
        var rig = new Rig();
        for (int i = 0; i < InsightsEngine.FailureWarnCount; i++)
        {
            rig.FailOnce("get war hammer from my backpack");
            rig.Advance(TimeSpan.FromSeconds(1));
        }
        rig.Pass();

        var finding = Assert.Single(rig.Raised);
        Assert.Contains(finding.Evidence, e => e.Contains("has not appeared in your hands"));
    }

    [Fact]
    public void A_get_failure_does_not_claim_missing_when_the_item_was_held()
    {
        var rig = new Rig();
        rig.Engine.OnGameEvent(new HeldItemEvent(Hand.Right, "hammer", "123", "metal war hammer"));
        for (int i = 0; i < InsightsEngine.FailureWarnCount; i++)
        {
            rig.FailOnce("get war hammer");
            rig.Advance(TimeSpan.FromSeconds(1));
        }
        rig.Pass();

        var finding = Assert.Single(rig.Raised);
        Assert.DoesNotContain(finding.Evidence, e => e.Contains("has not appeared in your hands"));
    }

    [Fact]
    public void Transient_blocks_are_not_counted_as_failures()
    {
        var rig = new Rig();
        for (int i = 0; i < InsightsEngine.FailureWarnCount * 2; i++)
        {
            rig.FailOnce("get rock", "Please wait.");
            rig.Advance(TimeSpan.FromSeconds(1));
        }
        rig.Pass();
        Assert.Empty(rig.Raised);
    }

    // ── Skills ───────────────────────────────────────────────────────────────

    [Fact]
    public void Sustained_mind_lock_raises_an_info_finding()
    {
        var rig = new Rig();
        rig.Engine.OnSkillPulse("Attunement", 500, 10, InsightsEngine.MindLockMindstate);
        rig.Advance(InsightsEngine.MindLockSustain);
        rig.Engine.Tick();

        var finding = Assert.Single(rig.Raised);
        Assert.Equal("mindlock:Attunement", finding.Key);
        Assert.Equal(InsightSeverity.Info, finding.Severity);
    }

    [Fact]
    public void Mind_lock_timer_resets_when_the_mindstate_drops()
    {
        var rig = new Rig();
        rig.Engine.OnSkillPulse("Attunement", 500, 10, InsightsEngine.MindLockMindstate);
        rig.Advance(TimeSpan.FromMinutes(5));
        rig.Engine.OnSkillPulse("Attunement", 500, 11, 20);      // drains below lock
        rig.Advance(InsightsEngine.MindLockSustain);
        rig.Engine.Tick();
        Assert.Empty(rig.Raised);
    }

    [Fact]
    public void A_trained_skill_that_goes_silent_while_siblings_actively_learn_is_flagged_as_stalled()
    {
        var rig = new Rig();
        rig.Engine.OnSkillPulse("Large Edged", 100, 0, 25);      // genuinely training, then silence
        rig.Engine.OnSkillPulse("Small Blunt", 90, 0, 25);
        rig.Engine.OnSkillPulse("Staves", 80, 0, 25);
        rig.Advance(InsightsEngine.StallSilence + TimeSpan.FromMinutes(5));
        rig.Engine.OnSkillPulse("Small Blunt", 91, 0, 20);       // siblings still ACTIVELY learning
        rig.Engine.OnSkillPulse("Staves", 81, 0, 20);
        rig.Engine.Tick();

        var finding = Assert.Single(rig.Raised);
        Assert.Equal("stalled:weapons", finding.Key);
        Assert.Equal(InsightSeverity.Info, finding.Severity);
        Assert.Contains("Large Edged", finding.Title);
        Assert.Contains(finding.Evidence, e => e.Contains("weapons"));
    }

    [Fact]
    public void A_silent_skill_with_quiet_siblings_is_not_stalled()
    {
        var rig = new Rig();
        rig.Engine.OnSkillPulse("Large Edged", 100, 0, 25);
        rig.Engine.OnSkillPulse("Small Blunt", 90, 0, 25);
        rig.Advance(InsightsEngine.StallSilence + TimeSpan.FromMinutes(5));
        rig.Engine.Tick();                                       // everyone idle — no finding
        Assert.Empty(rig.Raised);
    }

    [Fact]
    public void Drain_pulses_after_a_rotation_change_do_not_make_retired_skills_look_stalled()
    {
        // Observed false positive: stop combat, switch to magic — queued weapon
        // exp keeps draining for minutes, and those low-mindstate drain pulses
        // must not count as "siblings still learning".
        var rig = new Rig();
        rig.Engine.OnSkillPulse("Large Edged", 100, 0, 25);
        rig.Engine.OnSkillPulse("Small Blunt", 90, 0, 25);
        rig.Engine.OnSkillPulse("Staves", 80, 0, 25);
        rig.Advance(InsightsEngine.StallSilence + TimeSpan.FromMinutes(5));
        rig.Engine.OnSkillPulse("Small Blunt", 91, 0, 2);        // drain-band pulses only
        rig.Engine.OnSkillPulse("Staves", 81, 0, 3);
        rig.Engine.Tick();
        Assert.Empty(rig.Raised);
    }

    [Fact]
    public void An_incidentally_pulsed_skill_never_counts_as_stalled()
    {
        var rig = new Rig();
        rig.Engine.OnSkillPulse("Large Edged", 100, 0, 3);       // a glance, not training
        rig.Engine.OnSkillPulse("Small Blunt", 90, 0, 25);
        rig.Engine.OnSkillPulse("Staves", 80, 0, 25);
        rig.Advance(InsightsEngine.StallSilence + TimeSpan.FromMinutes(5));
        rig.Engine.OnSkillPulse("Small Blunt", 91, 0, 20);
        rig.Engine.OnSkillPulse("Staves", 81, 0, 20);
        rig.Engine.Tick();
        Assert.Empty(rig.Raised);
    }

    [Fact]
    public void Multiple_stalled_skills_in_one_category_aggregate_into_one_finding()
    {
        var rig = new Rig();
        rig.Engine.OnSkillPulse("Large Edged", 100, 0, 25);
        rig.Engine.OnSkillPulse("Twohanded Edged", 95, 0, 25);
        rig.Engine.OnSkillPulse("Small Blunt", 90, 0, 25);
        rig.Engine.OnSkillPulse("Staves", 80, 0, 25);
        rig.Advance(InsightsEngine.StallSilence + TimeSpan.FromMinutes(5));
        rig.Engine.OnSkillPulse("Small Blunt", 91, 0, 20);
        rig.Engine.OnSkillPulse("Staves", 81, 0, 20);
        rig.Engine.Tick();

        var finding = Assert.Single(rig.Raised);
        Assert.Equal("stalled:weapons", finding.Key);
        Assert.Equal(2, finding.Occurrences);
        Assert.Contains("2 weapons skills", finding.Title);
        Assert.Contains("Large Edged", finding.Title);
        Assert.Contains("Twohanded Edged", finding.Title);
    }

    [Fact]
    public void A_stalled_finding_retires_itself_when_the_siblings_stop_learning_too()
    {
        var rig = new Rig();
        rig.Engine.OnSkillPulse("Large Edged", 100, 0, 25);
        rig.Engine.OnSkillPulse("Small Blunt", 90, 0, 25);
        rig.Engine.OnSkillPulse("Staves", 80, 0, 25);
        rig.Advance(InsightsEngine.StallSilence + TimeSpan.FromMinutes(5));
        rig.Engine.OnSkillPulse("Small Blunt", 91, 0, 20);
        rig.Engine.OnSkillPulse("Staves", 81, 0, 20);
        rig.Engine.Tick();
        Assert.Single(rig.Raised);                               // raised while siblings active

        rig.Advance(InsightsEngine.StallActiveWindow + TimeSpan.FromMinutes(1));
        rig.Engine.Tick();                                       // whole category idle now
        Assert.DoesNotContain(rig.Engine.Snapshot(), f => f.Key == "stalled:weapons");
    }

    [Fact]
    public void A_mind_lock_finding_retires_itself_when_the_pool_drains()
    {
        var rig = new Rig();
        rig.Engine.OnSkillPulse("Attunement", 500, 10, InsightsEngine.MindLockMindstate);
        rig.Advance(InsightsEngine.MindLockSustain);
        rig.Engine.Tick();
        Assert.Single(rig.Raised);

        rig.Advance(InsightsEngine.DetectorInterval);
        rig.Engine.OnSkillPulse("Attunement", 500, 11, 20);      // unlocked
        rig.Engine.Tick();
        Assert.DoesNotContain(rig.Engine.Snapshot(), f => f.Key == "mindlock:Attunement");
    }

    // ── Script loops ─────────────────────────────────────────────────────────

    /// <summary>Drives a hot loop (~120 label entries/min) for the given number
    /// of 5-second slices, with a detector pass after each slice.</summary>
    private static void RunHotLoop(Rig rig, string script, string label, int slices)
    {
        for (int i = 0; i < slices; i++)
        {
            for (int j = 0; j < 10; j++)
            {
                rig.Engine.OnLabelEntered(script, label);
                rig.Advance(TimeSpan.FromMilliseconds(100));
            }
            rig.Advance(TimeSpan.FromSeconds(4));
            rig.Engine.Tick();
        }
    }

    [Fact]
    public void A_sustained_hot_label_loop_with_nothing_else_moving_raises_a_warning()
    {
        var rig = new Rig();
        rig.Engine.OnScriptStarted("uber");
        RunHotLoop(rig, "uber", "GemPouchRemoveLoop", slices: 50);   // ~4 min, well past sustain

        var finding = Assert.Single(rig.Raised);
        Assert.Equal("scriptloop:uber:GemPouchRemoveLoop", finding.Key);
        Assert.Equal(InsightSeverity.Warning, finding.Severity);
        Assert.Contains(finding.SuggestedActions, a => a == "#script pause uber");

        // The loop breaks (script moved on): the finding retires itself.
        rig.Advance(InsightsEngine.LoopWindow + InsightsEngine.DetectorInterval);
        rig.Engine.Tick();
        Assert.DoesNotContain(rig.Engine.Snapshot(), f => f.Key.StartsWith("scriptloop:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_short_wait_loop_that_resolves_itself_is_not_reported()
    {
        // The moonmage WAIT_PREP_LOOP false positive: a pause-and-check prep
        // wait spins hot for under a minute, then the script moves on. Hot,
        // but shorter than the sustain window — never surfaces.
        var rig = new Rig();
        rig.Engine.OnScriptStarted("moonmage");
        RunHotLoop(rig, "moonmage", "WAIT_PREP_LOOP", slices: 13);   // ~65s of hot looping
        rig.Advance(TimeSpan.FromMinutes(2));                        // then it resolves
        rig.Engine.Tick();

        Assert.Empty(rig.Raised);
        Assert.DoesNotContain(rig.Engine.Snapshot(), f => f.Key.StartsWith("scriptloop:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_hot_label_loop_is_not_flagged_while_rooms_change()
    {
        var rig = new Rig();
        rig.Engine.OnScriptStarted("travel");
        for (int i = 0; i < InsightsEngine.LoopVisitThreshold; i++)
        {
            rig.Engine.OnLabelEntered("travel", "WalkLoop");
            rig.Engine.OnGameEvent(new NavEvent("1234"));        // moving = working
            rig.Advance(TimeSpan.FromMilliseconds(500));
        }
        rig.Engine.Tick();
        Assert.Empty(rig.Raised);
    }

    [Fact]
    public void A_hot_label_loop_is_not_flagged_while_experience_pulses()
    {
        var rig = new Rig();
        rig.Engine.OnScriptStarted("uber");
        for (int i = 0; i < InsightsEngine.LoopVisitThreshold; i++)
        {
            rig.Engine.OnLabelEntered("uber", "CombatLoop");
            rig.Engine.OnSkillPulse("Staves", 80, i % 100, 10);  // learning = working
            rig.Advance(TimeSpan.FromMilliseconds(500));
        }
        rig.Engine.Tick();
        Assert.Empty(rig.Raised);
    }

    // ── Burden ───────────────────────────────────────────────────────────────

    [Fact]
    public void Sustained_heavy_burden_raises_a_warning()
    {
        var rig = new Rig();
        rig.Engine.OnGameEvent(new ProgressBarEvent("encumbrance", 85, "Heavy Burden"));
        rig.Advance(InsightsEngine.HeavyBurdenSustain);
        rig.Engine.Tick();

        var finding = Assert.Single(rig.Raised);
        Assert.Equal("burden", finding.Key);
        Assert.Contains("Heavy Burden", finding.Title);
    }

    [Fact]
    public void A_burden_finding_retires_itself_when_the_load_is_relieved()
    {
        var rig = new Rig();
        rig.Engine.OnGameEvent(new ProgressBarEvent("encumbrance", 85, "Heavy Burden"));
        rig.Advance(InsightsEngine.HeavyBurdenSustain);
        rig.Engine.Tick();
        Assert.Single(rig.Raised);

        rig.Advance(InsightsEngine.DetectorInterval);
        rig.Engine.OnGameEvent(new ProgressBarEvent("encumbrance", 5, "None"));
        Assert.DoesNotContain(rig.Engine.Snapshot(), f => f.Key == "burden");
    }

    [Fact]
    public void Relieved_burden_resets_the_timer()
    {
        var rig = new Rig();
        rig.Engine.OnGameEvent(new ProgressBarEvent("encumbrance", 85, "Heavy Burden"));
        rig.Advance(TimeSpan.FromMinutes(2));
        rig.Engine.OnGameEvent(new ProgressBarEvent("encumbrance", 10, "Light Burden"));
        rig.Advance(InsightsEngine.HeavyBurdenSustain);
        rig.Engine.Tick();
        Assert.Empty(rig.Raised);
    }

    // ── Hot reload ───────────────────────────────────────────────────────────

    [Fact]
    public void A_mid_run_reload_raises_an_immediate_info_finding()
    {
        var rig = new Rig();
        rig.Engine.OnScriptReloaded("uber");

        var finding = Assert.Single(rig.Raised);
        Assert.Equal("hotreload:uber", finding.Key);
        Assert.Equal(InsightSeverity.Info, finding.Severity);
        Assert.Equal(1, finding.Occurrences);

        rig.Engine.OnScriptReloaded("uber");                     // same key updates in place
        Assert.Single(rig.Raised);
        Assert.Equal(2, Assert.Single(rig.Engine.Snapshot()).Occurrences);
    }

    // ── Lifecycle ────────────────────────────────────────────────────────────

    [Fact]
    public void Dismiss_removes_the_finding_and_suppresses_the_key()
    {
        var rig = new Rig();
        rig.Engine.OnScriptReloaded("uber");
        rig.Engine.Dismiss("hotreload:uber");
        Assert.Empty(rig.Engine.Snapshot());

        rig.Engine.OnScriptReloaded("uber");                     // suppressed until Reset
        Assert.Empty(rig.Engine.Snapshot());
        Assert.Single(rig.Raised);                               // only the original raise
    }

    [Fact]
    public void Reset_clears_findings_model_and_dismissals()
    {
        var rig = new Rig();
        rig.Engine.OnScriptReloaded("uber");
        rig.Engine.Dismiss("hotreload:uber");
        rig.Engine.Reset();

        rig.Engine.OnScriptReloaded("uber");                     // dismissal gone — raises again
        Assert.Equal(2, rig.Raised.Count);
        Assert.Single(rig.Engine.Snapshot());
    }

    [Fact]
    public void Disabled_engine_ingests_nothing()
    {
        var rig = new Rig();
        rig.Engine.Enabled = false;
        rig.Engine.OnScriptReloaded("uber");
        for (int i = 0; i < InsightsEngine.FailureWarnCount; i++) rig.FailOnce("get rock");
        rig.Pass();
        Assert.Empty(rig.Raised);
        Assert.Empty(rig.Engine.Snapshot());
    }

    [Fact]
    public void Snapshot_sorts_newest_first()
    {
        var rig = new Rig();
        rig.Engine.OnScriptReloaded("first");
        rig.Advance(TimeSpan.FromMinutes(1));
        rig.Engine.OnScriptReloaded("second");

        var snapshot = rig.Engine.Snapshot();
        Assert.Equal(new[] { "hotreload:second", "hotreload:first" },
                     snapshot.Select(f => f.Key).ToArray());
    }

    // ── Classification helpers ───────────────────────────────────────────────

    [Theory]
    [InlineData("What were you referring to?", true)]
    [InlineData("I could not find what you were referring to.", true)]
    [InlineData("Please rephrase that command.", true)]
    [InlineData("You can't go there.", true)]
    [InlineData("The scimitar is too long to fit in your backsheath.", true)]
    [InlineData("Please wait.", false)]
    [InlineData("You are now in a defensive stance.", false)]
    [InlineData("You pick up a war hammer.", false)]
    public void Failure_classification_matches_the_known_shapes(string line, bool isFailure)
        => Assert.Equal(isFailure, InsightsEngine.IsFailureResponse(line));

    [Theory]
    [InlineData("get war hammer", "war hammer")]
    [InlineData("get my war hammer from my backpack", "war hammer")]
    [InlineData("get oak staff from vault", "oak staff")]
    public void NounOf_extracts_the_item_phrase(string command, string expected)
        => Assert.Equal(expected, InsightsEngine.NounOf(InsightsEngine.Normalize(command)));

    [Fact]
    public void Normalize_folds_case_and_whitespace()
        => Assert.Equal("get war hammer", InsightsEngine.Normalize("  GET   War  Hammer "));
}
