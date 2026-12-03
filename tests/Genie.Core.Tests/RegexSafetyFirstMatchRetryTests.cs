using System;
using System.Text.RegularExpressions;
using Genie.Core.Diagnostics;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// The first-match retry in <see cref="RegexSafety"/>. A compiled regex is turned
/// into machine code on its first match, inside the match-timeout window, so on a
/// busy machine a well-behaved rule could time out once and silently miss its
/// first firing (seen as a CI failure in TriggerVarEvalCompositionTests: the
/// trigger never fired, so its variable was never set).
///
/// <para>The stall itself can't be staged deterministically, so these pin the
/// two halves of the contract instead: each regex gets exactly one retry, and a
/// pattern that really is catastrophic still times out through every helper —
/// the retry must never turn into a way around the timeout.</para>
/// </summary>
public class RegexSafetyFirstMatchRetryTests
{
    // Classic catastrophic backtracking: exponential on a run of a's with no match.
    private const string Catastrophic = @"^(a+)+$";
    private static readonly string Poison = new string('a', 40) + "!";

    private static Regex Runaway() =>
        new(Catastrophic, RegexOptions.Compiled, TimeSpan.FromMilliseconds(40));

    [Fact]
    public void Each_regex_gets_exactly_one_retry()
    {
        var a = new Regex("abc", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
        var b = new Regex("abc", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

        Assert.True(RegexSafety.ClaimFirstTimeoutRetry(a));
        Assert.False(RegexSafety.ClaimFirstTimeoutRetry(a));
        Assert.False(RegexSafety.ClaimFirstTimeoutRetry(a));
        // Per instance, not per pattern: a rebuilt rule starts fresh.
        Assert.True(RegexSafety.ClaimFirstTimeoutRetry(b));
    }

    [Fact]
    public void A_runaway_pattern_still_times_out_through_IsMatch()
    {
        var rx = Runaway();
        Assert.Throws<RegexMatchTimeoutException>(() => RegexSafety.IsMatch(rx, Poison));
        // The one retry is spent, and the next timeout is not retried either.
        Assert.False(RegexSafety.ClaimFirstTimeoutRetry(rx));
        Assert.Throws<RegexMatchTimeoutException>(() => RegexSafety.IsMatch(rx, Poison));
    }

    [Fact]
    public void A_runaway_pattern_still_times_out_through_Match()
        => Assert.Throws<RegexMatchTimeoutException>(() => RegexSafety.Match(Runaway(), Poison));

    [Fact]
    public void A_runaway_pattern_still_times_out_through_Matches()
        => Assert.Throws<RegexMatchTimeoutException>(() => RegexSafety.Matches(Runaway(), Poison));

    [Fact]
    public void A_runaway_pattern_still_times_out_through_Replace()
        => Assert.Throws<RegexMatchTimeoutException>(() => RegexSafety.Replace(Runaway(), Poison, "x"));

    [Fact]
    public void The_helpers_return_what_the_regex_returns()
    {
        var rx = new Regex(@"(\w+) Armor", RegexOptions.Compiled, TimeSpan.FromSeconds(5));
        const string line = "Bone Armor and Plate Armor";

        Assert.True(RegexSafety.IsMatch(rx, line));
        Assert.Equal("Bone", RegexSafety.Match(rx, line).Groups[1].Value);
        Assert.Equal("x and x", RegexSafety.Replace(rx, line, "x"));

        var all = RegexSafety.Matches(rx, line);
        Assert.Equal(2, all.Count);
        Assert.Equal("Plate", all[1].Groups[1].Value);
        // A well-behaved regex never spends its retry.
        Assert.True(RegexSafety.ClaimFirstTimeoutRetry(rx));
    }

    [Fact]
    public void Matches_finds_everything_before_it_returns()
    {
        // The collection is lazy by default and would throw from the caller's
        // loop; the helper has to surface a timeout itself, inside its own retry.
        var rx = Runaway();
        MatchCollection? got = null;
        Assert.Throws<RegexMatchTimeoutException>(() => { got = RegexSafety.Matches(rx, Poison); });
        Assert.Null(got);
    }
}
