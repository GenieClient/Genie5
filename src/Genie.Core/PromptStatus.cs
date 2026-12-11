using Genie.Core.Models;

namespace Genie.Core;

/// <summary>
/// The status letters Genie puts in front of the prompt when the game sends a
/// bare <c>&gt;</c> (its StatusPrompt flag off) and <c>promptforce</c> is on,
/// in Genie 4's order (Core/Game.cs, the <c>prompt</c> case): K s P S H I W !
/// J, then R in roundtime; a dead character shows <c>DEAD</c> instead. One
/// source for the window's prompt line and for <c>$prompt</c> (public #564).
/// </summary>
public static class PromptStatus
{
    /// <summary>The letters for the statuses <paramref name="has"/> reports as
    /// active; "" when none is.</summary>
    public static string Letters(Func<CharacterStatus, bool> has, bool inRoundTime)
    {
        if (has(CharacterStatus.Dead)) return "DEAD";
        var sb = new System.Text.StringBuilder(10);
        if (has(CharacterStatus.Kneeling))  sb.Append('K');
        if (has(CharacterStatus.Sitting))   sb.Append('s');
        if (has(CharacterStatus.Prone))     sb.Append('P');
        if (has(CharacterStatus.Stunned))   sb.Append('S');
        if (has(CharacterStatus.Hidden))    sb.Append('H');
        if (has(CharacterStatus.Invisible)) sb.Append('I');
        if (has(CharacterStatus.Webbed))    sb.Append('W');
        if (has(CharacterStatus.Bleeding))  sb.Append('!');
        if (has(CharacterStatus.Joined))    sb.Append('J');
        if (inRoundTime)                    sb.Append('R');
        return sb.ToString();
    }

    /// <summary>
    /// <c>$prompt</c> for a prompt whose game text is <paramref name="indicator"/>.
    /// When the game already put letters in (its StatusPrompt flag on) or
    /// <paramref name="promptForce"/> is off, it is the game's text unchanged.
    /// When the game sent a bare <c>&gt;</c> and <c>promptforce</c> is on, the
    /// letters from the status indicators and the roundtime go in front, as
    /// Genie 4 did: <c>K&gt;</c> while kneeling, <c>HR&gt;</c> hidden in
    /// roundtime, <c>DEAD&gt;</c>.
    /// </summary>
    public static string ScriptPrompt(string? indicator, bool promptForce,
                                      Func<CharacterStatus, bool> has, bool inRoundTime)
    {
        var text = indicator ?? string.Empty;
        if (!promptForce || text.Trim() != ">") return text;
        return Letters(has, inRoundTime) + ">";
    }
}
