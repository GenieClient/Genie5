using System;
using System.Collections.Generic;
using System.Linq;
using Genie.App.ViewModels;
using Genie.Core.Events;
using Genie.Core.Health;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// Public #458 — an Empath's own wounds. The server's injuries dialog gives one
/// reading per body part, so a fresh wound on a scarred part was invisible in
/// the Injuries panel, and the Healing window's own-body figures stayed blank
/// after a plain <c>health</c>. Both now take the player's own health reading.
/// </summary>
public class SelfInjuryDetailTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 28, 14, 32, 0, TimeSpan.Zero);

    private static RegionInjuries Region(string id, params (InjuryAxis Axis, WoundSeverity Rung)[] axes) => new()
    {
        Region = id,
        Axes   = axes.ToDictionary(a => a.Axis, a => a.Rung),
    };

    private static PatientHealth Chart(string patient, bool estimate, params RegionInjuries[] regions) => new()
    {
        Patient    = patient,
        Regions    = regions.ToDictionary(r => r.Region, StringComparer.OrdinalIgnoreCase),
        CapturedAt = At,
        IsEstimate = estimate,
    };

    private static PatientHealth SelfFromHealth() => Chart(PatientHealth.SelfPatient, estimate: true,
        Region("head",
            (InjuryAxis.FreshExternal, WoundSeverity.Insignificant),
            (InjuryAxis.ScarExternal,  WoundSeverity.Insignificant)),
        Region("rightLeg",
            (InjuryAxis.FreshInternal, WoundSeverity.Minor),
            (InjuryAxis.FreshExternal, WoundSeverity.Minor)),
        Region("chest",
            (InjuryAxis.ScarInternal,  WoundSeverity.Severe)));

    // ── Injuries panel ───────────────────────────────────────────────────────

    [Fact]
    public void A_scarred_part_with_a_fresh_wound_shows_both()
    {
        var vm = new InjuriesViewModel();
        vm.Apply("head", InjuryKind.Scar, 1);          // all the dialog says
        Assert.Equal(new[] { "Head — scar (1)" }, vm.Injured);
        Assert.Equal("", vm.ReadingNote);

        vm.ApplyReading(SelfFromHealth());

        Assert.Contains("Head — wound (1), scar (1)", vm.Injured);
        Assert.Equal(InjuryKind.Wound, vm.Head.Kind);   // the wound takes the colour
        Assert.Equal(1, vm.Head.WoundSeverity);
        Assert.Equal(1, vm.Head.ScarSeverity);
        Assert.Contains("wound (1), scar (1)", vm.Head.Tip);
        Assert.NotEqual("", vm.ReadingNote);
    }

    [Fact]
    public void A_part_the_dialog_calls_healthy_is_filled_from_the_reading()
    {
        var vm = new InjuriesViewModel();
        vm.ApplyReading(SelfFromHealth());

        Assert.Equal(3, vm.Count);
        Assert.Contains("Right Leg — wound (1)", vm.Injured);
        // Severe (rung 9) is the panel's middle rank.
        Assert.Contains("Chest — scar (2)", vm.Injured);
        Assert.Equal(InjuryKind.Scar, vm.Chest.Kind);
    }

    [Fact]
    public void The_dialogs_own_severity_wins_for_its_kind()
    {
        var vm = new InjuriesViewModel();
        vm.Apply("chest", InjuryKind.Scar, 3);
        vm.ApplyReading(SelfFromHealth());

        Assert.Contains("Chest — scar (3)", vm.Injured);
    }

    [Fact]
    public void A_changed_dialog_reading_drops_the_stale_detail_for_that_part_only()
    {
        var vm = new InjuriesViewModel();
        vm.Apply("head", InjuryKind.Scar, 1);
        vm.ApplyReading(SelfFromHealth());

        vm.Apply("head", InjuryKind.None, 0);   // the dialog now says healed

        Assert.Equal(InjuryKind.None, vm.Head.Kind);
        Assert.DoesNotContain(vm.Injured, l => l.StartsWith("Head"));
        Assert.Contains("Right Leg — wound (1)", vm.Injured);   // untouched
    }

    [Fact]
    public void A_repeat_of_the_same_dialog_reading_keeps_the_detail()
    {
        var vm = new InjuriesViewModel();
        vm.Apply("head", InjuryKind.Scar, 1);
        vm.ApplyReading(SelfFromHealth());

        vm.Apply("head", InjuryKind.Scar, 1);   // DR re-pushes the whole dialog

        Assert.Contains("Head — wound (1), scar (1)", vm.Injured);
    }

    [Fact]
    public void An_all_clear_reading_removes_the_detail_and_the_note()
    {
        var vm = new InjuriesViewModel();
        vm.ApplyReading(SelfFromHealth());

        vm.ApplyReading(Chart(PatientHealth.SelfPatient, estimate: true));

        Assert.True(vm.IsEmpty);
        Assert.Equal("", vm.ReadingNote);
    }

    [Fact]
    public void Another_patients_reading_is_ignored()
    {
        var vm = new InjuriesViewModel();
        vm.ApplyReading(Chart("Naper", estimate: false,
            Region("head", (InjuryAxis.FreshExternal, WoundSeverity.Severe))));

        Assert.True(vm.IsEmpty);
    }

    // ── Healing window ───────────────────────────────────────────────────────

    private static HealingViewModel NewHealing()
    {
        var vm = new HealingViewModel(null);
        vm.AttachForTest(new List<string>().Add);
        return vm;
    }

    private static HealingViewModel.FigurePart Part(HealingViewModel vm, InjuryAxis axis, string region)
        => vm.PanelFigures.Single(f => f.Axis == axis).Parts.Single(p => p.RegionId == region);

    [Fact]
    public void A_health_reading_fills_the_four_figures()
    {
        var vm = NewHealing();
        vm.Apply(SelfFromHealth());

        Assert.True(vm.IsSelf);
        Assert.True(Part(vm, InjuryAxis.FreshExternal, "head").IsWounded);
        Assert.True(Part(vm, InjuryAxis.ScarExternal,  "head").IsWounded);
        Assert.False(Part(vm, InjuryAxis.FreshInternal, "head").IsWounded);
        Assert.True(Part(vm, InjuryAxis.FreshInternal, "rightLeg").IsWounded);
        Assert.True(Part(vm, InjuryAxis.FreshExternal, "rightLeg").IsWounded);
        Assert.True(Part(vm, InjuryAxis.ScarInternal,  "chest").IsWounded);
        Assert.Contains("approximate", vm.ReadingTitle);
    }

    [Fact]
    public void A_health_reading_does_not_pull_the_window_off_a_patient()
    {
        var vm = NewHealing();
        vm.Apply(Chart("Naper", estimate: false,
            Region("chest", (InjuryAxis.FreshExternal, WoundSeverity.Severe))));
        Assert.Equal("Naper", vm.PatientName);

        vm.Apply(SelfFromHealth());   // e.g. a script sent `health`

        Assert.Equal("Naper", vm.PatientName);
        Assert.Equal(2, vm.Patients.Count);   // the reading is kept, just not shown
    }

    [Fact]
    public void A_perceive_of_yourself_still_takes_the_window()
    {
        var vm = NewHealing();
        vm.Apply(Chart("Naper", estimate: false,
            Region("chest", (InjuryAxis.FreshExternal, WoundSeverity.Severe))));

        vm.Apply(Chart(PatientHealth.SelfPatient, estimate: false,
            Region("head", (InjuryAxis.FreshExternal, WoundSeverity.Minor))));

        Assert.True(vm.IsSelf);
        Assert.DoesNotContain("approximate", vm.ReadingTitle);
    }

    [Fact]
    public void A_new_session_drops_the_health_reading_but_keeps_the_dialogs()
    {
        var vm = new InjuriesViewModel();
        vm.Apply("head", InjuryKind.Scar, 1);
        vm.ApplyReading(SelfFromHealth());
        Assert.Contains("Head — wound (1), scar (1)", vm.Injured);

        // The dialog re-sends the same reading for the head at the next login,
        // which on its own changes nothing and so dropped nothing.
        vm.ClearReading();
        vm.Apply("head", InjuryKind.Scar, 1);

        Assert.Equal(new[] { "Head — scar (1)" }, vm.Injured);
        Assert.Equal(0, vm.Head.WoundSeverity);
        Assert.Equal("", vm.ReadingNote);
    }
}
