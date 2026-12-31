using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Session Insights: a new finding mirrors into the
/// main window as a <c>[advisor]</c> one-liner that behaves like any other
/// system line — coloured by the <c>advisor</c> preset, silenced by
/// <c>#class advisor off</c>, and hidden by a matching gag. Full-core tests
/// (inline pipeline), same harness as <see cref="ClassifiedEchoTests"/>.
/// </summary>
public class AdvisorEchoTests : IAsyncLifetime
{
    private string    _dir  = "";
    private GenieCore _core = null!;
    private readonly List<(string Text, EchoKind Kind)> _lines = new();

    public Task InitializeAsync()
    {
        _dir  = Path.Combine(Path.GetTempPath(), "genie_advisor_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        // Off by default while new; these tests are about a session that has it on.
        _core.Config.SetSetting("insights", "True", showException: false);
        _core.ClassifiedEchoLine += (t, k) => _lines.Add((t, k));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _core.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private IEnumerable<(string Text, EchoKind Kind)> AdvisorLines =>
        _lines.Where(l => l.Text.StartsWith("[advisor]", StringComparison.Ordinal));

    [Fact]
    public void A_new_finding_echoes_as_an_advisor_line()
    {
        _core.Insights.OnScriptReloaded("uber");

        var line = Assert.Single(AdvisorLines);
        Assert.Equal(EchoKind.Advisor, line.Kind);
        Assert.Contains("uber", line.Text);
        Assert.Equal("advisor", EchoKind.Advisor.PresetId());
    }

    [Fact]
    public void Class_advisor_off_silences_the_line()
    {
        _core.Commands.ProcessInput("#class advisor off");
        _core.Insights.OnScriptReloaded("uber");

        Assert.Empty(AdvisorLines);
        // The finding itself still exists — only the echo is gated.
        Assert.Single(_core.Insights.Snapshot());
    }

    [Fact]
    public void A_matching_gag_hides_the_line()
    {
        _core.Gags.AddRule(@"^\[advisor\]");
        _core.Insights.OnScriptReloaded("uber");

        Assert.Empty(AdvisorLines);
        Assert.Single(_core.Insights.Snapshot());
    }

    [Fact]
    public void Config_insights_off_stops_detection_entirely()
    {
        _core.Config.SetSetting("insights", "False", showException: false);
        _core.Insights.OnScriptReloaded("uber");

        Assert.Empty(AdvisorLines);
        Assert.Empty(_core.Insights.Snapshot());
    }

    [Fact]
    public async Task Insights_is_off_in_a_fresh_install()
    {
        var dir = Path.Combine(Path.GetTempPath(), "genie_advisor_default_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var core = new GenieCore(dataDirectoryOverride: dir, gameThreadOverride: false);
        try
        {
            Assert.False(core.Config.Insights);
            Assert.False(core.Insights.Enabled);
        }
        finally
        {
            await core.DisposeAsync();
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
