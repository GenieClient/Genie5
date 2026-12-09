using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Genie.Core.Config;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// <c>#config lichargs --login {character} --headless {port}</c> without braces
/// round the whole value stores <c>--login character --headless port</c>: the
/// {…} grouping takes the braces off each one-word group. Genie says so, with
/// the command that keeps them (found in a live test).
/// </summary>
public class LichArgsBraceHintTests
{
    [Fact]
    public void The_value_from_the_live_test_gets_the_command_that_keeps_the_braces()
    {
        var hint = GenieConfig.LichArgsBraceHint("--genie --dragonrealms --login Character --headless port");

        Assert.NotNull(hint);
        Assert.Contains("{character} and {port} placeholders", hint);
        Assert.EndsWith("#config lichargs {--genie --dragonrealms --login {character} --headless {port}}", hint);
    }

    [Theory]
    [InlineData("--login character --genie", "#config lichargs {--login {character} --genie}")]
    [InlineData("--genie --headless tailscale:port", "#config lichargs {--genie --headless tailscale:{port}}")]
    [InlineData("--login {character} --headless port", "#config lichargs {--login {character} --headless {port}}")]
    public void Each_lost_placeholder_is_put_back(string stored, string command) =>
        Assert.EndsWith(command, GenieConfig.LichArgsBraceHint(stored));

    [Theory]
    [InlineData("--genie --dragonrealms --login {character} --headless {port}")]
    [InlineData("--login Raiyen --dragonrealms --genie --headless 8000")]
    [InlineData("--genie --dragonrealms")]
    [InlineData("")]
    [InlineData(null)]
    public void Nothing_to_say_for_a_value_that_is_fine(string? stored) =>
        Assert.Null(GenieConfig.LichArgsBraceHint(stored));

    [Fact]
    public async Task Ls_shows_the_hint_for_a_value_already_stored_that_way()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gc_bracehint_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            await using var core = new GenieCore(dataDirectoryOverride: dir, gameThreadOverride: false);
            var echoed = new List<string>();
            core.EchoLine += echoed.Add;
            core.Config.SetSetting("lichargs", "--genie --dragonrealms --login Character --headless port");

            core.ProcessInput("#ls");

            Assert.Contains(echoed, l => l.Contains("#config lichargs {--genie --dragonrealms --login {character} --headless {port}}"));
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }
}
