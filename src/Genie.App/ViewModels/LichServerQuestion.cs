namespace Genie.App.ViewModels;

/// <summary>
/// The question a Lich proxy connect asks the first time its <c>lichserver</c>
/// is another machine: send the login and the session there? Answered with a
/// Yes/No dialog; true connects and remembers the host.
/// </summary>
public sealed record LichServerQuestion(string Host, int Port)
{
    public string Title => "Send your login to another machine?";

    public string Text =>
        $"Genie is about to log in and hand the game to Lich at {Host}:{Port}.\n\n" +
        "That is another machine. Your login key and the whole session go to it unencrypted.\n\n" +
        "Connect only if you run Lich there yourself. Genie will remember your answer for " +
        $"{Host}. If you didn't set this up, choose No and run #config lichserver 127.0.0.1.";
}
