using System;
using System.Collections.Generic;
using System.Linq;
using Genie.Core.Events;
using Genie.Core.Extensions;
using Genie.Core.Extensions.Builtin;
using Genie.Core.Parser;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #679: after a favor-orb HUG, every skill's learning is drained, but the
/// Experience panel kept the old mindstate ("mind lock" on Brawling) until that
/// skill next pulsed. HUG gives up all unabsorbed experience at once; the panel
/// now clears every learning row when the hug's drain message arrives. The
/// existing server-driven paths (a RUB's per-skill drop, an empty component for
/// a skill that drained to clear) are pinned here too.
/// </summary>
public class ExperienceOrbDrainTests
{
    private sealed class FakeHost : IExtensionHost
    {
        public IDictionary<string, string> Globals { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string? Window { get; private set; }
        public void Echo(string text) { }
        public void EchoRouted(string text, bool display, bool parse) { }
        public void SendCommand(string command) { }
        public void SetWindow(string window, string content) => Window = content;
        public string ConfigDir => "";
        public void Log(string message) { }
        public string? GetConfig(string key) => null;
    }

    private sealed class Sink : IObserver<GameEvent>
    {
        private readonly Action<GameEvent> _a;
        public Sink(Action<GameEvent> a) => _a = a;
        public void OnNext(GameEvent e) => _a(e);
        public void OnError(Exception error) { }
        public void OnCompleted() { }
    }

    private const string HugNotFull =
        "As you press the Meraud orb against your chest, it glows slightly more intensely and you feel a strange tugging, " +
        "as if something has been moved from you to the orb.  You sense, though, that your sacrifice is not yet fully prepared.";
    private const string HugPrepared =
        "As you press the Meraud orb against your chest, it glows slightly more intensely and you feel a strange tugging, " +
        "as if something has been moved from you to the orb.  You sense that your sacrifice is properly prepared.";
    private const string HugNothing =
        "You press the Meraud orb against your chest and feel a strange tugging, but nothing really seems to happen.  " +
        "You sense you are lacking in the type of sacrifice the orb requires.";
    private const string OrbAlreadyFull =
        "The Meraud orb feels warm to your touch and has a strong, steady glow.  The strange tugging sensation is gone, " +
        "leading you to believe that your sacrifice is properly prepared.";

    private static (ExperienceExtension Ext, FakeHost Host) NewTracker()
    {
        var host = new FakeHost();
        var ext = new ExperienceExtension();
        ext.Initialize(host);
        return (ext, host);
    }

    private static void Pulse(ExperienceExtension ext, string skill, int rank, int pct, string mindstate)
        => ext.OnGameEvent(new ComponentEvent($"exp {skill}", $"{skill}: {rank} {pct}% {mindstate}"));

    private static (ExperienceExtension Ext, FakeHost Host) TrainingBrawlingAndSmallEdged()
    {
        var (ext, host) = NewTracker();
        Pulse(ext, "Brawling", 120, 45, "mind lock");
        Pulse(ext, "Small Edged", 200, 10, "pondering");
        ext.OnPrompt();
        Assert.Contains("Brawling", host.Window);
        Assert.Contains("mind lock", host.Window);
        return (ext, host);
    }

    [Theory]
    [InlineData(HugNotFull)]
    [InlineData(HugPrepared)]
    public void Hug_drain_clears_every_learning_row(string hugLine)
    {
        var (ext, host) = TrainingBrawlingAndSmallEdged();

        ext.OnGameLine(hugLine);
        ext.OnPrompt();

        Assert.DoesNotContain("Brawling", host.Window);
        Assert.DoesNotContain("Small Edged", host.Window);
        Assert.Contains("Learning Skills: 0", host.Window);
        Assert.Equal("0", host.Globals["Brawling.LearningRate"]);
        Assert.Equal("clear", host.Globals["Brawling.LearningRateName"]);
        Assert.Equal("0", host.Globals["Small_Edged.LearningRate"]);
        // Rank survives the drain — only the learning was given up.
        Assert.Equal("120", host.Globals["Brawling.Ranks"]);
    }

    [Fact]
    public void Hug_drain_then_next_pulse_shows_the_new_state()
    {
        var (ext, host) = TrainingBrawlingAndSmallEdged();
        ext.OnGameLine(HugNotFull);
        Pulse(ext, "Brawling", 120, 46, "perusing");
        ext.OnPrompt();

        Assert.Contains("perusing", host.Window);
        Assert.DoesNotContain("mind lock", host.Window);
        Assert.Contains("Learning Skills: 1", host.Window);
    }

    [Fact]
    public void Hug_drain_reports_each_cleared_skill_to_history()
    {
        var (ext, _) = TrainingBrawlingAndSmallEdged();
        var updates = new List<(string Name, int Mind)>();
        ext.SkillUpdated += (n, _, _, m) => updates.Add((n, m));

        ext.OnGameLine(HugPrepared);

        Assert.Contains(("Brawling", 0), updates);
        Assert.Contains(("Small Edged", 0), updates);
    }

    [Theory]
    [InlineData(HugNothing)]
    [InlineData(OrbAlreadyFull)]
    public void Orb_messages_that_take_nothing_leave_the_panel_alone(string line)
    {
        var (ext, host) = TrainingBrawlingAndSmallEdged();

        ext.OnGameLine(line);
        ext.OnPrompt();

        Assert.Contains("mind lock", host.Window);
        Assert.Contains("pondering", host.Window);
    }

    // ── Server-driven paths (already worked; pinned so #679's fix doesn't hide a regression) ──

    [Fact]
    public void Empty_exp_component_through_the_parser_clears_the_row()
    {
        var parser = new DrXmlParser(NullLogger<DrXmlParser>.Instance);
        var (ext, host) = NewTracker();
        using var _ = parser.GameEvents.Subscribe(new Sink(e =>
        {
            ext.OnGameEvent(e);
            if (e is PromptEvent) ext.OnPrompt();
        }));

        // The padded body shape DR really sends (recorded 2026-10-12).
        parser.Feed("<component id='exp Brawling'>        Brawling:  120 45% mind lock    </component>\n<prompt time=\"1\">&gt;</prompt>\n");
        Assert.Contains("mind lock", host.Window);

        parser.Feed("<component id='exp Brawling'></component>\n<prompt time=\"2\">&gt;</prompt>\n");
        Assert.DoesNotContain("Brawling", host.Window);
        Assert.Equal("0", host.Globals["Brawling.LearningRate"]);
    }

    [Fact]
    public void Rub_partial_drop_component_lowers_the_row()
    {
        var (ext, host) = TrainingBrawlingAndSmallEdged();
        Pulse(ext, "Brawling", 120, 45, "very rapt");
        ext.OnPrompt();

        Assert.Contains("very rapt", host.Window);
        Assert.DoesNotContain("mind lock", host.Window);
    }
}
