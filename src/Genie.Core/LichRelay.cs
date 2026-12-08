namespace Genie.Core.Connection;

/// <summary>
/// Lich in the mode Genie 4 used: started with <c>--genie --dragonrealms</c> and
/// no <c>--login</c>, Lich listens on the instance's game port and waits for a
/// front end to send it a game key. Genie logs in through SGE itself and sends
/// the key there instead of to the game (<see cref="ConnectionMode.LichRelay"/>),
/// so Lich needs no saved login.
/// </summary>
/// <remarks>
/// Which port Lich listens on follows from its instance flags, read the way
/// lich-5 reads them (<c>lib/main/argv_options.rb</c>, <c>GameConnection</c>):
/// <c>--fallen</c> first, then <c>--dragonrealms</c> / <c>--dr</c> with
/// <c>--platinum</c> or <c>--test</c>. Lich matches these flags exactly, case
/// included, so this does too.
/// </remarks>
public static class LichRelay
{
    /// <summary>The front-end flag Lich needs to use <c>,</c> as its command
    /// prefix and to format its output for Genie.</summary>
    public const string GenieFlag = "--genie";

    /// <summary>
    /// The port Lich listens on for <paramref name="gameCode"/> when started with
    /// that instance's flags: the instance's game port. 0 for a code that is not
    /// a DragonRealms instance.
    /// </summary>
    public static int ListenPort(string? gameCode) => (gameCode ?? "").Trim().ToUpperInvariant() switch
    {
        "DR"  => 11024,
        "DRX" => 11124,
        "DRF" => 11324,
        "DRT" => 11624,
        _     => 0,
    };

    /// <summary>The Lich instance flags for <paramref name="gameCode"/>, in the
    /// order Genie adds them.</summary>
    internal static IReadOnlyList<string> InstanceFlags(string? gameCode) => (gameCode ?? "").Trim().ToUpperInvariant() switch
    {
        "DR"  => new[] { "--dragonrealms" },
        "DRX" => new[] { "--dragonrealms", "--platinum" },
        "DRF" => new[] { "--fallen" },
        "DRT" => new[] { "--dragonrealms", "--test" },
        _     => Array.Empty<string>(),
    };

    /// <summary>
    /// The port Lich would listen on, started with <paramref name="argv"/> and no
    /// <c>--login</c>. 0 when the arguments select no DragonRealms instance.
    /// Mirrors lich-5's <c>GameConnection.execute</c>.
    /// </summary>
    internal static int ListenPortFor(IReadOnlyList<string> argv)
    {
        if (argv.Contains("--fallen")) return 11324;
        if (!argv.Contains("--dragonrealms") && !argv.Contains("--dr")) return 0;
        if (argv.Contains("--platinum")) return 11124;
        return argv.Contains("--test") ? 11624 : 11024;
    }

    /// <summary>
    /// Flags that make Lich log in by itself, attach a front end some other way,
    /// or choose a different game. Any one of them means Lich never waits for
    /// Genie's key on the game port. Matched as the whole argument or as the
    /// <c>--flag=</c> prefix.
    /// </summary>
    private static readonly string[] ConflictingFlags =
    {
        "--login", "--headless", "--without-frontend", "--detachable-client",
        "-g", "--game", "--account", "--password", "--character", "--pipe",
        "--gui", "--gemstone", "--gs", "--shattered",
    };

    /// <summary>Front-end flags other than <c>--genie</c>. Lich checks
    /// <c>--stormfront</c> before <c>--genie</c>, so one of these would win.</summary>
    private static readonly string[] OtherFrontEndFlags =
    {
        "-s", "--stormfront", "-w", "--wizard", "--avalon", "--frostbite", "--saga",
    };

    /// <summary>
    /// Builds the Lich arguments for a <see cref="ConnectionMode.LichRelay"/>
    /// launch from the user's <c>#config lichargs</c> (placeholders already
    /// expanded): adds <c>--genie</c> and the instance flags of
    /// <paramref name="gameCode"/> when they are missing, and refuses arguments
    /// that would keep Lich from waiting for Genie's key on the game port.
    /// </summary>
    /// <param name="lichArguments">Expanded <c>lichargs</c>; may be empty, which
    /// gives Genie 4's default <c>--genie --dragonrealms</c> for Prime.</param>
    /// <param name="gameCode">The instance Genie logs in to.</param>
    /// <param name="arguments">The arguments to start Lich with.</param>
    /// <param name="listenPort">The port Lich will listen on.</param>
    /// <param name="error">A <c>[lich] …</c> message when the arguments can't be used.</param>
    public static bool TryBuildArguments(
        string? lichArguments,
        string? gameCode,
        out string arguments,
        out int listenPort,
        out string error)
    {
        arguments  = string.Empty;
        listenPort = 0;
        error      = string.Empty;

        var expected = ListenPort(gameCode);
        if (expected == 0)
        {
            error = $"[lich] '{gameCode}' is not a DragonRealms instance Lich can relay. " +
                    "Pick DR, DRX, DRF or DRT.";
            return false;
        }

        IReadOnlyList<string> argv;
        try
        {
            argv = LichArgs.Tokenize(lichArguments);
        }
        catch (FormatException ex)
        {
            error = $"[lich] {ex.Message} Fix #config lichargs.";
            return false;
        }

        foreach (var token in argv)
        {
            var name = token;
            var eq = name.IndexOf('=');
            if (eq > 0) name = name[..eq];

            if (ConflictingFlags.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                error = $"[lich] lichargs has '{token}', which Lich can't use when Genie logs in. " +
                        "Genie gives Lich the login, so Lich must be started with only " +
                        $"{GenieFlag} and the instance flags (and path flags such as --home=). " +
                        "Remove it from #config lichargs, or use the 'Lich proxy' mode for a Lich that logs in itself.";
                return false;
            }

            if (OtherFrontEndFlags.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                error = $"[lich] lichargs has '{token}', which tells Lich a different front end is " +
                        $"connecting. Use {GenieFlag} (Genie adds it for you). Fix #config lichargs.";
                return false;
            }
        }

        var full = new List<string>(argv);
        // Lich's --genie check is a substring match (ARGV.grep(/--genie/i)), so
        // any spelling the user already has counts.
        if (!full.Any(a => a.Contains(GenieFlag, StringComparison.OrdinalIgnoreCase)))
            full.Add(GenieFlag);
        foreach (var flag in InstanceFlags(gameCode))
        {
            if (flag == "--dragonrealms" && full.Contains("--dr")) continue;
            if (!full.Contains(flag)) full.Add(flag);
        }

        var actual = ListenPortFor(full);
        if (actual != expected)
        {
            error = $"[lich] lichargs points Lich at a different instance than {gameCode!.Trim().ToUpperInvariant()} " +
                    $"(Lich would listen on {actual}, Genie logs in to the instance on {expected}). " +
                    "Remove --platinum / --test / --fallen from #config lichargs; Genie adds the right one.";
            return false;
        }

        // Re-quote only what needs it, so the launcher's tokenizer gives back
        // exactly these arguments.
        arguments  = string.Join(' ', full.Select(Quote));
        listenPort = actual;
        return true;
    }

    /// <summary>
    /// True when <paramref name="host"/> is this machine's loopback, where a
    /// bind check can tell whether Lich is listening. For another host the check
    /// says nothing, so the connect is simply tried.
    /// </summary>
    internal static bool IsLoopback(string? host)
    {
        var h = (host ?? "").Trim();
        if (h.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        return System.Net.IPAddress.TryParse(h, out var ip) && System.Net.IPAddress.IsLoopback(ip);
    }

    private static string Quote(string arg) =>
        arg.Length > 0 && !arg.Any(c => char.IsWhiteSpace(c) || c is '"' or '\'')
            ? arg
            : arg.Contains('"') ? $"'{arg}'" : $"\"{arg}\"";
}

/// <summary>What an auto-launch starts for a connect through Lich: where to wait
/// for it and the arguments to start it with.</summary>
public sealed record LichLaunchPlan(string Host, int Port, string Arguments)
{
    /// <summary>
    /// Plans the auto-launch for <paramref name="cfg"/> (a
    /// <see cref="ConnectionMode.LichProxy"/> or <see cref="ConnectionMode.LichRelay"/>
    /// connect; for a relay, after <see cref="GenieCore.WithLichSettings"/>):
    /// expands <c>{character}</c> / <c>{port}</c> in <paramref name="lichArguments"/>,
    /// and for a relay adds the front-end and instance flags
    /// (<see cref="LichRelay.TryBuildArguments"/>). The proxy waits on
    /// <see cref="ConnectionConfig.LichProxyHost"/>:<see cref="ConnectionConfig.LichProxyPort"/>,
    /// the relay on <see cref="ConnectionConfig.LichRelayHost"/> at the port Lich
    /// will listen on; a <c>lichport</c> that is not that port is refused, since
    /// Genie would wait on one port while Lich listens on another.
    /// </summary>
    public static bool TryCreate(ConnectionConfig cfg, string? lichArguments,
                                 out LichLaunchPlan plan, out string error)
    {
        plan = new LichLaunchPlan(string.Empty, 0, string.Empty);
        var relay = cfg.Mode == ConnectionMode.LichRelay;
        var host  = relay ? cfg.LichRelayHost : cfg.LichProxyHost;
        var port  = relay ? cfg.ResolvedLichRelayPort : cfg.LichProxyPort;

        if (!LichLauncher.TryExpandArguments(lichArguments, cfg.CharacterName, port, out var args, out error))
            return false;

        if (relay)
        {
            if (!LichRelay.TryBuildArguments(args, cfg.GameCode, out args, out var listen, out error))
                return false;
            if (port != listen)
            {
                error = $"[lich] #config lichport is {port}, but a Lich started for {cfg.GameCode} listens on {listen}. " +
                        "Genie would wait on the wrong port. Use #config lichport 0 (the instance's port) " +
                        "with auto-launch, or start Lich yourself.";
                return false;
            }
            if (!LichRelay.IsLoopback(host))
            {
                error = $"[lich] #config lichserver is {host}, which is not this machine, so Genie can't start " +
                        "Lich there. Start that Lich yourself, or set #config lichserver 127.0.0.1.";
                return false;
            }
        }

        plan = new LichLaunchPlan(host, port, args);
        return true;
    }

    /// <summary>
    /// What to do with a Lich Genie started earlier, when it is still alive and
    /// a connect with the same character and port comes in. The proxy keeps
    /// serving its port and is reattached to. In the relay mode Lich takes one
    /// front end and then exits, so one that no longer listens is replaced; one
    /// still listening never got its key and is used as it is.
    /// </summary>
    public static OwnedLichAction ForOwnedLich(ConnectionMode mode, bool stillListening) =>
        mode != ConnectionMode.LichRelay ? OwnedLichAction.Reattach
        : stillListening                 ? OwnedLichAction.Use
        :                                  OwnedLichAction.Replace;
}

/// <summary>See <see cref="LichLaunchPlan.ForOwnedLich"/>.</summary>
public enum OwnedLichAction
{
    /// <summary>Attach to it without calling the launcher.</summary>
    Reattach,
    /// <summary>It is waiting for a front end: let the launcher find it listening.</summary>
    Use,
    /// <summary>Stop it and start a new one.</summary>
    Replace,
}
