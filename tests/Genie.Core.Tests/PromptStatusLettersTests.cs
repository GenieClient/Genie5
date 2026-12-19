using System;
using System.Collections.Generic;
using System.Reactive.Subjects;
using Genie.Core.Events;
using Genie.Core.Models;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #564: with the game's StatusPrompt flag off the prompt tag is a bare
/// <c>&gt;</c>. Genie 4 put the status letters in front (promptforce) and stored
/// that in <c>$prompt</c>; Genie 5 showed them in the window but left
/// <c>$prompt</c> at <c>&gt;</c>, so <c>contains("$prompt", "K")</c> never matched.
/// </summary>
public class PromptStatusLettersTests
{
    private sealed class Rig : IDisposable
    {
        public readonly Genie.Core.Models.GameState State = new();
        public readonly Dictionary<string, string> Globals = new();
        public readonly Subject<GameEvent> Events = new();
        public bool PromptForce = true;
        private readonly ScriptGlobalsSync _sync;

        public Rig() => _sync = new ScriptGlobalsSync(State, Globals, Events, promptForce: () => PromptForce);

        public string Prompt(string indicator)
        {
            Events.OnNext(new PromptEvent(DateTimeOffset.UtcNow, indicator));
            return Globals["prompt"];
        }

        public void Dispose() => _sync.Dispose();
    }

    [Fact]
    public void A_bare_prompt_gets_the_status_letters()
    {
        using var r = new Rig();
        r.State.ActiveStatuses.Add(CharacterStatus.Kneeling);
        Assert.Equal("K>", r.Prompt(">"));
    }

    [Fact]
    public void Letters_follow_Genie_4s_order_with_R_last()
    {
        using var r = new Rig();
        foreach (var s in new[] { CharacterStatus.Joined, CharacterStatus.Hidden, CharacterStatus.Bleeding,
                                  CharacterStatus.Kneeling, CharacterStatus.Stunned })
            r.State.ActiveStatuses.Add(s);
        r.State.Combat.RoundTimeEnd = DateTimeOffset.UtcNow.AddSeconds(30);
        Assert.Equal("KSH!JR>", r.Prompt(">"));
    }

    [Fact]
    public void Dead_shows_DEAD_instead_of_letters()
    {
        using var r = new Rig();
        r.State.ActiveStatuses.Add(CharacterStatus.Dead);
        r.State.ActiveStatuses.Add(CharacterStatus.Prone);
        Assert.Equal("DEAD>", r.Prompt(">"));
    }

    [Fact]
    public void Nothing_active_leaves_the_bare_prompt()
    {
        using var r = new Rig();
        Assert.Equal(">", r.Prompt(">"));
    }

    [Fact]
    public void Letters_the_game_sent_are_kept_as_they_are()
    {
        // StatusPrompt flag on: the game's own text wins.
        using var r = new Rig();
        r.State.ActiveStatuses.Add(CharacterStatus.Hidden);
        Assert.Equal("K>", r.Prompt("K>"));
    }

    [Fact]
    public void Promptforce_off_leaves_the_games_text()
    {
        using var r = new Rig { PromptForce = false };
        r.State.ActiveStatuses.Add(CharacterStatus.Kneeling);
        Assert.Equal(">", r.Prompt(">"));
    }

    [Fact]
    public void The_shared_letters_match_the_window_composer_order()
    {
        var all = new HashSet<CharacterStatus>
        {
            CharacterStatus.Kneeling, CharacterStatus.Sitting, CharacterStatus.Prone, CharacterStatus.Stunned,
            CharacterStatus.Hidden, CharacterStatus.Invisible, CharacterStatus.Webbed,
            CharacterStatus.Bleeding, CharacterStatus.Joined,
        };
        Assert.Equal("KsPSHIW!JR", PromptStatus.Letters(all.Contains, inRoundTime: true));
        Assert.Equal("", PromptStatus.Letters(_ => false, inRoundTime: false));
    }
}
