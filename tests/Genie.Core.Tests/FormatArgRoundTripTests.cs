using System.Linq;
using Genie.Core.Parsing;
using Genie.Core.Persistence;
using Genie.Core.Runtime;
using Genie.Core.Triggers;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// A saved <c>.cfg</c> line must read back as the rule that wrote it.
/// <see cref="ArgumentParser.ParseArgs"/> never unescapes, so
/// <see cref="ConfigPersistence.FormatArg"/> has to write each value in a
/// form that needs no escaping. It used to quote-wrap any value holding a
/// brace and escape its quotes; a value that already had <c>\"</c> in it came
/// back cut short, with the rest of it spread over the following fields.
/// </summary>
public class FormatArgRoundTripTests
{
    [Theory]
    [InlineData("attack target")]
    [InlineData(@"^\w+ says, \""hello\""$")]
    [InlineData("#if {$hidden = 1}{#put sneak north}{#put north}")]
    [InlineData(@"#if {$guild = Paladin} \""#send glyph ward $1\""")]
    [InlineData(@"#if {$guild = Empath} \""#send command warrior to stance offense\""")]
    [InlineData("#if {$guild = Paladin} \"#send glyph ward $1\"")]
    [InlineData(@"\\x;'\}$speak @")]
    [InlineData(@"\\x;'\}$speak \/$emote @")]
    [InlineData("#echo >log #005555 $last.prepared backfires at $lastmana mana")]
    [InlineData("say {unclosed")]
    [InlineData("say unopened}")]
    [InlineData(@"say {unclosed \""quoted\""")]
    public void Value_reads_back_unchanged(string value)
    {
        var line  = $"#x add {ConfigPersistence.FormatArg(value)} {ConfigPersistence.FormatArg("next")}";
        var parts = ArgumentParser.ParseArgs(line);

        Assert.Equal(4, parts.Count);
        Assert.Equal(value,  parts[2]);
        Assert.Equal("next", parts[3]);
    }

    [Fact]
    public void Empty_value_keeps_its_slot()
    {
        var parts = ArgumentParser.ParseArgs($"#x add {ConfigPersistence.FormatArg("")} {ConfigPersistence.FormatArg("next")}");

        Assert.Equal(new[] { "#x", "add", "", "next" }, parts);
    }

    [Fact]
    public void Value_with_balanced_braces_is_written_in_braces()
    {
        Assert.Equal(@"{#if {$guild = Paladin} \""#send glyph ward $1\""}",
            ConfigPersistence.FormatArg(@"#if {$guild = Paladin} \""#send glyph ward $1\"""));
    }

    [Fact]
    public void Trigger_with_an_escaped_quote_in_its_action_keeps_every_field()
    {
        // The trigger from the report: saved, loaded and saved again it had
        // the action "#if {$guild = Paladin} \\#send" and the class "glyph".
        var rule = new TriggerRule(
            pattern:   @"^(\w+) appears to be aiming at you",
            action:    @"#if {$guild = Paladin} \""#send glyph ward $1\""",
            className: "combat");

        var line  = CfgFormat.TriggerLines(new[] { rule }).Single();
        var parts = ArgumentParser.ParseArgs(line);

        Assert.Equal(7, parts.Count);
        Assert.Equal(rule.Pattern, parts[2]);
        Assert.Equal(rule.Action,  parts[3]);
        Assert.Equal("combat",     parts[4]);
        Assert.Equal("",           parts[5]);
        Assert.Equal("",           parts[6]);
    }
}
