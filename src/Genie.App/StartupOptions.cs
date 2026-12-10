using Genie.Core.Connection;

namespace Genie.App;

/// <summary>
/// Command-line launch options parsed from the process arguments. Lets an
/// external launcher (e.g. Lich Launcher) start Genie pre-pointed at a
/// connection without touching the Connect dialog:
/// <code>
///   genie.exe --host=127.0.0.1 --port=8001 --profile=TysongDRF
/// </code>
/// Resolution rules (applied in <c>MainWindowViewModel</c>):
/// <list type="bullet">
///   <item><c>--profile=NAME</c> loads a saved profile and supplies its
///   defaults (mode, host/port, account, character).</item>
///   <item><c>--host</c>/<c>--port</c> override whatever the profile (or the
///   defaults) provide.</item>
///   <item>When a host/port is given with no explicit <c>--mode</c> and no
///   profile, the connection is treated as <see cref="ConnectionMode.LichHeadless"/>
///   — direct SGE needs a password, which is intentionally never accepted on
///   the command line.</item>
///   <item><c>--mode=headless</c> (also <c>detachable</c>, and the older
///   <c>lich</c>): attach to a headless Lich's detachable client.</item>
///   <item><c>--mode=genie4</c> (also the older <c>relay</c> / <c>lichrelay</c>):
///   the Lich proxy, Genie 4's <c>#lc</c>. Genie logs in and Lich carries the
///   game. It needs a <c>--profile</c> with a saved password;
///   <c>--host</c>/<c>--port</c> are then where that Lich listens
///   (<c>lichserver</c> / <c>lichport</c>).</item>
///   <item><c>--mode=proxy</c> and <c>--mode=lichproxy</c> are refused with a
///   message (<see cref="ModeChangedMeaning"/>): before the modes took Lich's
///   names they meant the headless attach, and Lich's own word "proxy" names the other mode, so a
///   saved shortcut would change what it does without a word.</item>
/// </list>
/// </summary>
public sealed class StartupOptions
{
    public string?         Host    { get; init; }
    public int?            Port    { get; init; }
    public string?         Profile { get; init; }
    public ConnectionMode? Mode    { get; init; }
    /// <summary>The <c>--mode</c> value as typed, for messages that name it.</summary>
    public string?         ModeText { get; init; }

    /// <summary>
    /// True for <c>--mode=proxy</c> / <c>--mode=lichproxy</c>. Before the modes
    /// took Lich's names they meant the headless attach; the modes now take Lich's names, where the
    /// Lich proxy is the other mode. Taking them either way would make a saved
    /// shortcut do something else without a word (attach, or log in and send the
    /// game key to whatever listens there), so they are refused with a message
    /// naming <c>--mode=headless</c> and <c>--mode=genie4</c>.
    /// </summary>
    public bool ModeChangedMeaning =>
        ModeText?.ToLowerInvariant() is "proxy" or "lichproxy";

    /// <summary>True when the user supplied anything that should drive an
    /// automatic connection at launch.</summary>
    public bool HasConnectIntent
        => !string.IsNullOrWhiteSpace(Host) || !string.IsNullOrWhiteSpace(Profile);

    /// <summary>
    /// Parse <c>--key=value</c> and <c>--key value</c> forms (case-insensitive
    /// keys, leading <c>--</c> or <c>-</c> or <c>/</c> accepted). Unknown flags
    /// are ignored so Avalonia / Velopack switches pass through harmlessly.
    /// </summary>
    public static StartupOptions Parse(IReadOnlyList<string>? args)
    {
        string? host = null, profile = null, modeRaw = null;
        int?    port = null;

        if (args is not null)
        {
            for (var i = 0; i < args.Count; i++)
            {
                var (key, inlineValue) = SplitFlag(args[i]);
                if (key is null) continue;

                // Resolve the value: inline (--k=v) wins, else consume the next
                // token (--k v) when it isn't itself a flag.
                string? Value()
                {
                    if (inlineValue is not null) return inlineValue;
                    if (i + 1 < args.Count && SplitFlag(args[i + 1]).key is null)
                        return args[++i];
                    return null;
                }

                switch (key.ToLowerInvariant())
                {
                    case "host":    host    = Value(); break;
                    case "port":    if (int.TryParse(Value(), out var p)) port = p; break;
                    case "profile": profile = Value(); break;
                    case "mode":    modeRaw = Value(); break;
                }
            }
        }

        return new StartupOptions
        {
            Host    = string.IsNullOrWhiteSpace(host)    ? null : host!.Trim(),
            Port    = port,
            Profile = string.IsNullOrWhiteSpace(profile) ? null : profile!.Trim(),
            Mode    = ParseMode(modeRaw),
            ModeText = string.IsNullOrWhiteSpace(modeRaw) ? null : modeRaw.Trim(),
        };
    }

    /// <summary>Splits a token into (key, inlineValue). Returns (null, null)
    /// for non-flag tokens. <c>--host=x</c> → ("host","x"); <c>--host</c> →
    /// ("host", null); <c>foo</c> → (null, null).</summary>
    private static (string? key, string? value) SplitFlag(string token)
    {
        if (string.IsNullOrEmpty(token)) return (null, null);

        var t = token;
        if      (t.StartsWith("--")) t = t[2..];
        else if (t.StartsWith('-'))  t = t[1..];
        else if (t.StartsWith('/'))  t = t[1..];
        else return (null, null);   // bare value, not a flag

        if (t.Length == 0) return (null, null);

        var eq = t.IndexOf('=');
        return eq >= 0 ? (t[..eq], t[(eq + 1)..]) : (t, null);
    }

    private static ConnectionMode? ParseMode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return raw.Trim().ToLowerInvariant() switch
        {
            // A headless Lich's detachable client. "lich" is the older spelling.
            // "proxy" / "lichproxy" meant this before the rename and are now refused
            // (ModeChangedMeaning), so they map to nothing here.
            "headless" or "detachable" or "lich" => ConnectionMode.LichHeadless,
            "sge"  or "direct" or "directsge" => ConnectionMode.DirectSGE,
            // The Lich proxy, Genie 4's #lc: Genie logs in and Lich carries the
            // game. Needs a --profile with a saved password; --host/--port are
            // the Lich end. "relay" / "lichrelay" are the older spellings.
            "genie4" or "relay" or "lichrelay" => ConnectionMode.LichProxy,
            _ => null,
        };
    }
}
