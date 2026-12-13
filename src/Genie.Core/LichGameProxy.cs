namespace Genie.Core.Connection;

/// <summary>
/// Lich in the mode Genie 4 used: started with <c>--genie --dragonrealms</c> and
/// no <c>--login</c>, Lich listens on the instance's game port and waits for a
/// front end to send it a game key. Genie logs in through SGE itself and sends
/// the key there instead of to the game (<see cref="ConnectionMode.LichProxy"/>),
/// so Lich needs no saved login.
/// </summary>
/// <remarks>
/// Which port Lich listens on follows from its instance flags, read the way
/// lich-5 reads them (<c>lib/main/argv_options.rb</c>, <c>GameConnection</c>):
/// <c>--fallen</c> first, then <c>--dragonrealms</c> / <c>--dr</c> with
/// <c>--platinum</c> or <c>--test</c>. Lich matches these flags exactly, case
/// included, so this does too.
/// </remarks>
public static class LichGameProxy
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
    /// Builds the Lich arguments for a <see cref="ConnectionMode.LichProxy"/>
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
            error = $"[lich] '{gameCode}' is not a DragonRealms instance the Lich proxy serves. " +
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
                        "Remove it from #config lichargs, or use the 'Headless Lich' mode for a Lich that logs in itself.";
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

    /// <summary>Flags with which Lich logs in by itself and serves a front end
    /// on a port of its own: the headless setup.</summary>
    private static readonly string[] SelfLoginFlags =
        { "--login", "--headless", "--without-frontend", "--detachable-client" };

    /// <summary>
    /// True when <paramref name="lichArguments"/> start a Lich that logs in by
    /// itself (<c>--login</c>, <c>--headless</c>, …), i.e. the headless setup.
    /// <see cref="TryBuildArguments"/> refuses these for the Lich proxy. Arguments that
    /// don't tokenize count as not, so the Lich proxy path reports the bad quote.
    /// </summary>
    public static bool MakesLichLogIn(string? lichArguments)
    {
        IReadOnlyList<string> argv;
        try { argv = LichArgs.Tokenize(lichArguments); }
        catch (FormatException) { return false; }

        return argv.Any(token =>
        {
            var eq = token.IndexOf('=');
            var name = eq > 0 ? token[..eq] : token;
            return SelfLoginFlags.Contains(name, StringComparer.OrdinalIgnoreCase);
        });
    }

    /// <summary>
    /// True when <paramref name="host"/> is this machine's loopback, where a
    /// bind check can tell whether Lich is listening. For another host the check
    /// says nothing, so the connect is simply tried.
    /// </summary>
    public static bool IsLoopback(string? host)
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
    /// <see cref="ConnectionMode.LichHeadless"/> or <see cref="ConnectionMode.LichProxy"/>
    /// connect; for the Lich proxy, after <see cref="GenieCore.WithLichSettings"/>):
    /// expands <c>{character}</c> / <c>{port}</c> in <paramref name="lichArguments"/>,
    /// and for the Lich proxy adds the front-end and instance flags
    /// (<see cref="LichGameProxy.TryBuildArguments"/>). A headless Lich waits on
    /// <see cref="ConnectionConfig.LichHeadlessHost"/>:<see cref="ConnectionConfig.LichHeadlessPort"/>,
    /// the Lich proxy on <see cref="ConnectionConfig.ResolvedLichServerHost"/> at the port Lich
    /// will listen on; a <c>lichport</c> that is not that port is refused, since
    /// Genie would wait on one port while Lich listens on another.
    /// <para>
    /// The checks on <paramref name="lichArguments"/> are about the Lich Genie
    /// would start. When a Lich (or anything) is already listening on this
    /// machine's host and port (<paramref name="isListening"/>, by default the
    /// launcher's bind probe), Genie only attaches, so the plan is made
    /// whatever <c>lichargs</c> say: a Lich you started yourself is used even
    /// when <c>lichargs</c> are set up for the other mode.
    /// </para>
    /// <para>
    /// The headless check (<c>lichargs</c> must make Lich log in and listen) is
    /// only made when <paramref name="lichPath"/> is Lich itself
    /// (<c>lich.rbw</c> / <c>lich.rb</c>, or not given). A script of your own in
    /// <c>lichpath</c> may add <c>--login</c> and <c>--headless</c> itself, and
    /// Genie can't see that.
    /// </para>
    /// </summary>
    public static bool TryCreate(ConnectionConfig cfg, string? lichArguments,
                                 out LichLaunchPlan plan, out string error,
                                 Func<string, int, bool>? isListening = null,
                                 string? lichPath = null)
    {
        plan = new LichLaunchPlan(string.Empty, 0, string.Empty);
        var proxy = cfg.Mode == ConnectionMode.LichProxy;
        var host  = proxy ? cfg.ResolvedLichServerHost : cfg.LichHeadlessHost;
        var port  = proxy ? cfg.ResolvedLichServerPort : cfg.LichHeadlessPort;

        if (LichGameProxy.IsLoopback(host) && port is >= 1 and <= 65535
            && (isListening ?? LichLauncher.IsListening)(host, port))
        {
            // Already up: the launcher attaches and starts nothing, so lichargs
            // don't matter. Expanded if they can be, for the owned-Lich bookkeeping.
            error = string.Empty;
            plan = new LichLaunchPlan(host, port,
                LichLauncher.TryExpandArguments(lichArguments, cfg.CharacterName, port, out var up, out _) ? up : string.Empty);
            return true;
        }

        if (!LichLauncher.TryExpandArguments(lichArguments, cfg.CharacterName, port, out var args, out error))
            return false;

        if (proxy)
        {
            if (!LichGameProxy.TryBuildArguments(args, cfg.GameCode, out args, out var listen, out error))
                return false;
            if (port != listen)
            {
                error = $"[lich] #config lichport is {port}, but a Lich started for {cfg.GameCode} listens on {listen}. " +
                        "Genie would wait on the wrong port. Use #config lichport 0 (the instance's port) " +
                        "with auto-launch, or start Lich yourself.";
                return false;
            }
            if (!LichGameProxy.IsLoopback(host))
            {
                error = $"[lich] #config lichserver is {host}, which is not this machine, so Genie can't start " +
                        "Lich there. Start that Lich yourself, or set #config lichserver 127.0.0.1.";
                return false;
            }
        }
        else if (IsLichItself(lichPath) && !LichGameProxy.MakesLichLogIn(args))
        {
            // A headless Lich listens on HOST:PORT only when it logs in itself
            // (--login ... --headless PORT). Without that, these arguments start a
            // Lich proxy (or nothing that listens) on another port, and Genie
            // would wait out lichstartpause on a port Lich never opens.
            error = $"[lich] This connect attaches to a headless Lich on {host}:{port}, but #config lichargs " +
                    $"('{(args.Length == 0 ? "(none)" : args)}') don't make Lich log in and listen there. " +
                    "For a headless Lich, use --login {character} --dragonrealms --genie --headless {port}. " +
                    "To have Genie log in instead (Lich started with --genie and no --login), save the password in " +
                    "the profile and set its mode to 'Lich proxy (Genie 4 style)', or type " +
                    "#lc account password character game.";
            return false;
        }

        plan = new LichLaunchPlan(host, port, args);
        return true;
    }

    /// <summary>True when <paramref name="lichPath"/> is Lich's own script, or
    /// isn't given; false for a wrapper of the player's own.</summary>
    internal static bool IsLichItself(string? lichPath)
    {
        if (string.IsNullOrWhiteSpace(lichPath)) return true;
        // Either separator, so a Windows path reads the same on every OS.
        var name = lichPath.Trim().TrimEnd('/', '\\');
        name = name[(name.LastIndexOfAny(['/', '\\']) + 1)..];
        return name.Equals("lich.rbw", StringComparison.OrdinalIgnoreCase)
            || name.Equals("lich.rb", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// What to do with a Lich Genie started earlier, when it is still alive and
    /// a connect with the same character and port comes in. A headless Lich keeps
    /// serving its port and is reattached to. In the Lich proxy mode Lich takes one
    /// front end and then exits, so one that no longer listens is replaced; one
    /// still listening never got its key and is used as it is.
    /// </summary>
    public static OwnedLichAction ForOwnedLich(ConnectionMode mode, bool stillListening) =>
        mode != ConnectionMode.LichProxy ? OwnedLichAction.Reattach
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

/// <summary>
/// The hosts-file line a Lich started the Genie 4 way adds. lich-5's
/// <c>Lich.modify_hosts</c> copies the hosts file to <c>hosts.bak</c> and appends
/// <c>127.0.0.1 dr.simutronics.net</c> when it starts listening, and puts the copy
/// back once a front end connects, on its own two-minute timeout, or in an
/// <c>at_exit</c> hook. Genie stops a Lich it started with a hard kill, which
/// skips <c>at_exit</c>, so a Lich killed while still waiting (a failed login,
/// then a disconnect or a character switch) would leave the line behind and point
/// direct logins on this machine at 127.0.0.1. This puts the copy back the way
/// Lich would, and only when the file is exactly that copy plus Lich's line.
/// Lich can only write the file when Genie runs with the rights to, so on most
/// machines there is nothing to do.
/// </summary>
public static class LichHostsFile
{
    /// <summary>The host every DragonRealms instance flag points Lich at.</summary>
    public const string DragonRealmsGameHost = "dr.simutronics.net";

    private static readonly System.Text.RegularExpressions.Regex LichLine = new(
        @"\A\n+127\.0\.0\.1\t\t" + System.Text.RegularExpressions.Regex.Escape(DragonRealmsGameHost) + @"\s*\z",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The hosts file lich-5 edits: <c>drivers\etc\hosts</c> under the
    /// system folder on Windows, <c>/etc/hosts</c> (or <c>/private/etc/hosts</c>)
    /// elsewhere. Null when there is none.</summary>
    public static string? SystemPath()
    {
        if (OperatingSystem.IsWindows())
        {
            var p = Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");
            return File.Exists(p) ? p : null;
        }
        foreach (var p in new[] { "/etc/hosts", "/private/etc/hosts" })
            if (File.Exists(p)) return p;
        return null;
    }

    /// <summary>
    /// Undoes a Lich hosts edit that was left behind: when <c>{hosts}.bak</c>
    /// exists and <paramref name="hostsPath"/> is that file plus Lich's line, the
    /// copy is written back and removed, as lich-5's <c>restore_hosts</c> does.
    /// Anything else is left alone. Never throws.
    /// </summary>
    /// <returns>True when the file was restored; <paramref name="message"/> then
    /// says so, and on a failed write says why.</returns>
    public static bool TryRestoreLeftover(string? hostsPath, out string message)
    {
        message = string.Empty;
        if (string.IsNullOrEmpty(hostsPath)) return false;
        var backup = hostsPath + ".bak";
        try
        {
            if (!File.Exists(hostsPath) || !File.Exists(backup)) return false;

            var saved   = File.ReadAllBytes(backup);
            var current = Normalize(File.ReadAllText(hostsPath));
            var before  = Normalize(System.Text.Encoding.UTF8.GetString(saved)).TrimEnd();
            if (!current.StartsWith(before, StringComparison.Ordinal)) return false;
            if (!LichLine.IsMatch(current[before.Length..])) return false;

            File.WriteAllBytes(hostsPath, saved);
            File.Delete(backup);
            message = $"[lich] restored {hostsPath}: the Lich Genie stopped had added '127.0.0.1 {DragonRealmsGameHost}' to it.";
            return true;
        }
        catch (Exception ex)
        {
            message = $"[lich] could not restore {hostsPath} from {backup}: {ex.Message}";
            return false;
        }
    }

    // Ruby on Windows writes in text mode, so Lich's "\r\n" can reach the file
    // as "\r\r\n"; compare with every line ending as "\n".
    private static string Normalize(string s) => s.Replace("\r\n", "\n").Replace('\r', '\n');
}

/// <summary>
/// The Lich hosts on other machines the player has agreed to send the login to,
/// in the Lich proxy mode. A Lich proxy connect to such a host sends the game key
/// and the whole session there unencrypted, and <c>#config lichserver</c> can be
/// set by an import (a script, trigger or alias can't: it is a typed-only key, see
/// <see cref="Config.GenieConfig.IsPlayerOnly"/>). So the first connect to each
/// host waits for the player to confirm it, and a Yes is kept here.
/// <para>
/// Each line is one host, sealed with the same AES-GCM key as saved passwords
/// (<see cref="Profiles.ProfileCrypto"/>). A line that doesn't open as a sealed
/// approval counts for nothing, so text appended to the file by a command a
/// script can run (<c>#log &gt;file</c>) approves no host: only the player's
/// confirmation, through <see cref="Approve"/>, adds one. Approval is per host
/// name, not per address or port.
/// </para>
/// This machine's addresses never need one, judged on the host as it will be
/// dialled; an empty host is never approved.
/// </summary>
public sealed class LichServerApprovals
{
    /// <summary>The file name, in the Config folder.</summary>
    public const string FileName = "lichserver-approved.txt";

    /// <summary>Sealed into every line, so a sealed value meant for something
    /// else (a saved password) doesn't count as an approval.</summary>
    private const string Purpose = "lichserver-approved|";

    private readonly string _path;

    public LichServerApprovals(string path) => _path = path;

    /// <summary>The approvals file in <paramref name="configDir"/>.</summary>
    public static LichServerApprovals In(string configDir) => new(Path.Combine(configDir, FileName));

    /// <summary>True for this machine, or a host the player has confirmed.</summary>
    public bool IsApproved(string host)
    {
        if (LichGameProxy.IsLoopback(host)) return true;
        var key = Key(host);
        return key.Length > 0 && Read().Contains(key);
    }

    /// <summary>Remembers <paramref name="host"/>. False when the file can't be
    /// written, or for an empty host; the connect the player confirmed still
    /// goes ahead, and the next one asks again.</summary>
    public bool Approve(string host)
    {
        if (LichGameProxy.IsLoopback(host)) return true;
        var key = Key(host);
        if (key.Length == 0) return false;
        var hosts = Read();
        if (!hosts.Add(key)) return true;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllLines(_path, hosts.OrderBy(h => h, StringComparer.Ordinal)
                                           .Select(h => Profiles.ProfileCrypto.Encrypt(Purpose + h)));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The hosts of the lines that open as sealed approvals.</summary>
    private HashSet<string> Read()
    {
        var hosts = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            if (!File.Exists(_path)) return hosts;
            foreach (var line in File.ReadLines(_path))
            {
                var plain = Profiles.ProfileCrypto.Decrypt(line.Trim());
                if (!plain.StartsWith(Purpose, StringComparison.Ordinal)) continue;
                var key = Key(plain[Purpose.Length..]);
                if (key.Length > 0) hosts.Add(key);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return hosts;
    }

    private static string Key(string host) => host.Trim().TrimEnd('.').ToLowerInvariant();
}
