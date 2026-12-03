using System;
using System.Collections.Generic;
using System.Linq;
using Genie.Core.Events;
using Genie.Core.GameState;
using Genie.Core.Health;
using Genie.Core.Parser;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #458 — the `health` summary names a body part's fresh wound and its
/// scar side by side, and an inside wound beside an outside one. The injuries
/// dialog carries one reading per part, so that detail has to be read from the
/// text and published as the player's own chart.
/// </summary>
public class HealthSummaryDetailTests
{
    // The reporter's line, verbatim: an Empath carrying wounds taken from
    // patients. Seven parts hold a fresh wound and a scar; the right leg holds
    // an inside and an outside fresh wound.
    private const string EmpathLine =
        "You have some minor abrasions to the head, a few nearly invisible scars along the head, " +
        "some minor abrasions to the neck, a few nearly invisible scars along the neck, " +
        "some minor abrasions to the right arm, a few nearly invisible scars along the right arm, " +
        "some minor abrasions to the left arm, a few nearly invisible scars along the left arm, " +
        "minor swelling and bruising around the right leg compounded by cuts and bruises about the right leg, " +
        "some tiny scratches to the left leg, a few nearly invisible scars along the left leg, " +
        "some minor abrasions to the chest, a few nearly invisible scars along the chest, " +
        "some minor abrasions to the back, a few nearly invisible scars along the back.";

    private sealed class Collector(List<GameEvent> sink) : IObserver<GameEvent>
    {
        public void OnNext(GameEvent e) => sink.Add(e);
        public void OnError(Exception error) { }
        public void OnCompleted() { }
    }

    /// <summary>The real parser feeding the real engine, as in the app.</summary>
    private sealed class Pipeline
    {
        public Genie.Core.Models.GameState State { get; } = new();
        public List<GameEvent> Parsed  { get; } = new();
        public List<GameEvent> Emitted { get; } = new();
        private readonly DrXmlParser _parser = new(NullLogger<DrXmlParser>.Instance);

        public Pipeline()
        {
            _parser.GameEvents.Subscribe(new Collector(Parsed));
            var engine = new GameStateEngine(_parser.GameEvents, State, NullLogger<GameStateEngine>.Instance);
            engine.Emit = Emitted.Add;
        }

        public void Say(params string[] lines)
        {
            foreach (var l in lines) _parser.Feed(l + "\n");
        }

        public PatientHealth? Self =>
            State.PatientHealth.TryGetValue(PatientHealth.SelfPatient, out var c) ? c : null;
    }

    // ── The phrase table ─────────────────────────────────────────────────────

    [Fact]
    public void ReadAll_FindsTheWoundAndTheScarOnTheSamePart()
    {
        var all = HealthWoundText.ReadAll(EmpathLine);

        Assert.Equal(
            new[] { "back", "chest", "head", "leftArm", "leftLeg", "neck", "rightArm", "rightLeg" },
            all.Keys.OrderBy(k => k, StringComparer.Ordinal));

        foreach (var part in new[] { "head", "neck", "rightArm", "leftArm", "chest", "back" })
        {
            Assert.Equal(1, all[part][InjuryAxis.FreshExternal]);
            Assert.Equal(1, all[part][InjuryAxis.ScarExternal]);
            Assert.Equal(2, all[part].Count);
        }

        Assert.Equal(2, all["leftLeg"][InjuryAxis.FreshExternal]);
        Assert.Equal(1, all["leftLeg"][InjuryAxis.ScarExternal]);
    }

    [Fact]
    public void ReadAll_SplitsAnInsideWoundFromAnOutsideOne()
    {
        var leg = HealthWoundText.ReadAll(EmpathLine)["rightLeg"];

        Assert.Equal(3, leg[InjuryAxis.FreshInternal]);   // swelling and bruising
        Assert.Equal(3, leg[InjuryAxis.FreshExternal]);   // cuts and bruises
        Assert.False(leg.ContainsKey(InjuryAxis.ScarExternal));
        Assert.False(leg.ContainsKey(InjuryAxis.ScarInternal));
    }

    [Theory]
    [InlineData("You have a bruised head.",                          "head",    InjuryAxis.FreshInternal, 3)]
    [InlineData("You have a cracked skull with deep slashes.",       "head",    InjuryAxis.FreshExternal, 6)]
    [InlineData("You have a somewhat emaciated look.",               "abdomen", InjuryAxis.ScarInternal,  5)]
    [InlineData("You have a small skin rash.",                       "skin",    InjuryAxis.FreshExternal, 3)]
    [InlineData("You have some minor twitching.",                    "skin",    InjuryAxis.FreshInternal, 3)]
    [InlineData("You have slight numbness in your arms and legs.",   "skin",    InjuryAxis.ScarInternal,  4)]
    [InlineData("You have numbness in your arms and legs.",          "skin",    InjuryAxis.ScarInternal,  6)]
    [InlineData("You have a bruised and swollen right eye.",         "rightEye", InjuryAxis.FreshExternal, 4)]
    [InlineData("You have a clouded left eye.",                      "leftEye", InjuryAxis.ScarInternal,  6)]
    [InlineData("You have a severely swollen chest area with a shattered rib cage.",
                                                                     "chest",   InjuryAxis.FreshInternal, 8)]
    [InlineData("You have a severely swollen and deeply bruised chest area with odd protrusions under the skin.",
                                                                     "chest",   InjuryAxis.FreshInternal, 6)]
    [InlineData("You have a severely swollen and deeply bruised left arm with bones protruding out from the skin.",
                                                                     "leftArm", InjuryAxis.FreshInternal, 7)]
    public void ReadAll_PartSpecificWordings(string line, string region, InjuryAxis axis, int severity)
    {
        var all = HealthWoundText.ReadAll(line);

        Assert.True(all.ContainsKey(region), $"{region} not read from: {line}");
        Assert.Equal(severity, all[region][axis]);
    }

    [Fact]
    public void ReadAll_ALineWithNoKnownWording_IsEmpty()
    {
        Assert.Empty(HealthWoundText.ReadAll("You have no significant injuries."));
        Assert.Empty(HealthWoundText.ReadAll("You have a tiny dart lodged shallowly into your left arm."));
        Assert.Empty(HealthWoundText.ReadAll(null));
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(2, 2, 2)]
    [InlineData(3, 3, 4)]
    [InlineData(4, 5, 6)]
    [InlineData(5, 7, 8)]
    [InlineData(6, 9, 10)]
    [InlineData(7, 11, 12)]
    [InlineData(8, 13, 13)]
    public void RungRange_AndItsInverse_Agree(int severity, int low, int high)
    {
        Assert.Equal((low, high), HealthWoundText.RungRange(severity));
        for (int rung = low; rung <= high; rung++)
            Assert.Equal(severity, HealthWoundText.SeverityOfRung(rung));
    }

    // ── Parser → engine ──────────────────────────────────────────────────────

    [Fact]
    public void Health_PublishesTheSelfChart_WithEveryAxis()
    {
        var p = new Pipeline();
        p.Say("Your body feels at full strength.", "Your spirit feels full of life.", EmpathLine);

        var chart = p.Self;
        Assert.NotNull(chart);
        Assert.True(chart!.IsSelf);
        Assert.True(chart.IsEstimate);
        Assert.Equal(8, chart.Regions.Count);

        Assert.Equal(WoundSeverity.Insignificant, chart.Regions["head"][InjuryAxis.FreshExternal]);
        Assert.Equal(WoundSeverity.Insignificant, chart.Regions["head"][InjuryAxis.ScarExternal]);
        Assert.Equal(WoundSeverity.Minor,         chart.Regions["rightLeg"][InjuryAxis.FreshInternal]);
        Assert.Equal(WoundSeverity.Minor,         chart.Regions["rightLeg"][InjuryAxis.FreshExternal]);
        Assert.Equal(WoundSeverity.Negligible,    chart.Regions["leftLeg"][InjuryAxis.FreshExternal]);

        Assert.Same(chart, Assert.Single(p.Emitted.OfType<PatientHealthEvent>()).Health);
    }

    [Fact]
    public void Health_AllClear_PublishesAnEmptySelfChart()
    {
        var p = new Pipeline();
        p.Say("Your body feels fine.", EmpathLine);
        p.Say("Your body feels fine.", "You have no significant injuries.");

        Assert.NotNull(p.Self);
        Assert.Empty(p.Self!.Regions);
        Assert.Equal(2, p.Emitted.OfType<PatientHealthEvent>().Count());
    }

    [Fact]
    public void Health_KeepsAnExactPerceiveRung_ThatTheWordingStillCovers()
    {
        var p = new Pipeline();
        // perceive health self: the leg's outside wound is "more than minor"
        // (rung 4), its scar "harmful" (rung 5).
        p.Say("Your injuries include...",
              "Wounds to the RIGHT LEG:",
              "  Fresh External:  cuts and bruises about the right leg -- more than minor",
              "  Scars External:  severe scarring along the right leg -- harmful",
              "You have normal vitality.");
        Assert.False(p.Self!.IsEstimate);

        // health words the wound as severity 3 (rungs 3–4): rung 4 still fits
        // and is kept. The scar is now worded at severity 1, so rung 5 is gone.
        p.Say("Your body feels fine.",
              "You have cuts and bruises about the right leg, a few nearly invisible scars along the right leg.");

        var leg = p.Self!.Regions["rightLeg"];
        Assert.True(p.Self.IsEstimate);
        Assert.Equal(WoundSeverity.MoreThanMinor, leg[InjuryAxis.FreshExternal]);
        Assert.Equal(WoundSeverity.Insignificant, leg[InjuryAxis.ScarExternal]);
    }

    [Fact]
    public void AYouHaveLine_ThatIsNotTheWoundSummary_PublishesNoChart()
    {
        var p = new Pipeline();
        p.Say("Your body feels fine.", "You have a tiny dart lodged shallowly into your left arm.");

        Assert.Null(p.Self);
        Assert.Empty(p.Parsed.OfType<HealthSummaryEvent>());
    }

    [Fact]
    public void Health_StillLeavesTheDialogReadingsAlone()
    {
        var p = new Pipeline();
        p.Say("<dialogData id=\"injuries\"><image id=\"head\" name=\"Scar1\" height=\"0\" width=\"0\"/></dialogData>",
              "Your body feels fine.",
              EmpathLine);

        // The dialog's reading for the head is untouched: the text adds a
        // chart, it does not rewrite the panel's primary reading.
        Assert.Equal(new Genie.Core.Models.InjuryReading(InjuryKind.Scar, 1), p.State.Injuries["head"]);
        Assert.Single(p.Parsed.OfType<HealthSummaryEvent>());
    }
}
