using System.Text;
using System.Text.RegularExpressions;
using Genie.Core.Events;
using Genie.Core.Parsing;
using Genie.Core.Runtime;

namespace Genie.Core.Extensions.Builtin;

/// <summary>
/// Built-in Spell Timer (was the external Plugin_SpellTimerV5; originally
/// GenieClient/Plugin_SpellTimer by UFTimmy for Genie 4). Turns DR's <b>Active
/// Spells</b> window into persistent script variables and re-renders the live list
/// into the "Active Spells" dock panel.
///
/// <para><b>How DR sends it.</b> The active-spells window is the <c>percWindow</c>
/// stream: each refresh is a <c>&lt;clearStream id="percWindow"/&gt;</c> followed by
/// one <c>&lt;pushStream id="percWindow"/&gt;Spell Name  (N roisaen)</c> line per
/// active spell. The full list is re-sent every prompt, so a dropped spell simply
/// stops appearing. We parse the whole raw chunk in <see cref="OnXml"/> so the
/// clearStream boundary and its spell lines stay in true wire order.</para>
///
/// <para><b>Script surface (Genie 4 parity).</b> <c>$SpellTimer.&lt;Spell&gt;.active</c>
/// (1/0), <c>$SpellTimer.&lt;Spell&gt;.duration</c>, and (charge-rule spells)
/// <c>$SpellTimer.&lt;Spell&gt;.charge</c>. Spell names auto-discover; the only
/// configurable parts are the special-parse rules and variable-name overrides in
/// <see cref="SpellTimerConfig"/> (<c>spelltimer.cfg</c>).</para>
///
/// <para><b>Spells seen before.</b> The spells seen on a character are kept in
/// a file of its own (<c>spelltimer-seen-&lt;character&gt;.cfg</c>) and their
/// variables set at login, as Genie 4's plugin did. A spell never seen on the
/// character stays undefined.</para>
/// </summary>
public sealed partial class SpellTimerExtension : IGameExtension
{
    public string Name        => "SpellTimer";
    public string Version     => "2.0";
    public string Description => "Active Spells window → $SpellTimer.* globals and a dock panel.";

    private bool _enabled = true;
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            _enabled = value;
            if (!value) _host?.SetWindow(WindowName, "(Spell Timer disabled)");
            else
            {
                // The game may have named another character while this was off.
                if (_host is not null) lock (_gate) SyncSeen();
                _dirty = true;
            }
        }
    }

    private const string WindowName = "Active Spells";
    private const int Indefinite = 999;

    private IExtensionHost _host = null!;
    private readonly SpellTimerConfig _config = new();
    private bool _dirty;
    private bool _configLoaded;

    private sealed partial class Spell
    {
        public required string Name;
        public bool Active;
        public int  Duration;   // roisaen remaining (Indefinite => 999)
        public int  Charge;     // charge-rule spells (e.g. Stellar Collector)
        public bool Fading;
    }

    private const string PercStream = "percWindow";

    private readonly Dictionary<string, Spell> _spells = new(StringComparer.Ordinal);
    private readonly HashSet<string> _poppedThisRound = new(StringComparer.Ordinal);
    // Guards _spells structural access. Writes (Get's insert) run on the connection
    // read-loop thread; the /spelltimer console command and OnReset read/clear it on
    // the UI thread. Without this, a /spelltimer typed mid-combat (percWindow refreshes
    // every prompt) can enumerate _spells while a new spell is being inserted →
    // "collection was modified". Field mutations on existing Spell objects are atomic
    // enough and don't need the lock; only the dictionary structure does.
    private readonly System.Threading.Lock _gate = new();

    // Spells seen on this character at any time. Genie 4's plugin kept the same
    // list (SpellTimerSpells<Char>.xml) and set each spell's variables at login: a
    // script's "is it down? then cast it" is true from its first line for a spell
    // seen on the character before, and a spell never seen on it stays undefined,
    // so a script does not try a spell the character does not know.
    //
    // The list belongs to the character the game names on the current connection
    // (the host's GameCharacter), and the file carries that name: through Lich
    // there is no folder per character, and the profile's name is only who was
    // asked for. Until the game has named the character nothing is read or
    // written, and a table left by the connection before is kept only if the
    // game names the same character again.
    private const string SeenFilePrefix = "spelltimer-seen-";
    /// <summary>How long a list that could not be read or written is left alone
    /// before the next try.</summary>
    internal TimeSpan SeenRetry { get; set; } = TimeSpan.FromSeconds(30);
    private readonly HashSet<string> _seen    = new(StringComparer.Ordinal);   // the owner's list
    private readonly HashSet<string> _unsaved = new(StringComparer.Ordinal);   // of it, not known to be in the file
    private readonly HashSet<string> _rows    = new(StringComparer.Ordinal);   // seen in Active Spells on this connection
    // Variable name → the timer's value for it. A reset takes a variable back
    // only while it still holds that value.
    private readonly Dictionary<string, string> _published = new(StringComparer.OrdinalIgnoreCase);
    private int _serial = -1;       // the connection _rows is of
    private bool _named;            // the game has named the character on this connection
    private string? _seenFile;      // whose spells the table holds: that character's list file
    private bool _loaded;           // the file has been read
    private DateTime _seenRetryAt = DateTime.MinValue;

    private static readonly Regex SpellLineRe = SpellLineRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"^(.+?)\s+\((.+)\)\s*$", System.Text.RegularExpressions.RegexOptions.None)]
    private static partial System.Text.RegularExpressions.Regex SpellLineRegex();
    // A remaining duration: "N roisaen" (DR's singular is "roisan"), or for long
    // spells "N anlaen" — 30 roisaen each (public #301; Lich converts the same way).
    // "Stellar Collector  (0%, 4 anlaen)" is the shape that surfaced it.
    private static readonly Regex DurationRe = DurationRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"(\d+)\s*(roisae?n|anla(?:en|s))", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex DurationRegex();
    private const int RoisaenPerAnlas = 30;

    /// <summary>The duration in <paramref name="inside"/>, in roisaen, or null.</summary>
    private static int? ParseDuration(string inside)
    {
        var m = DurationRe.Match(inside);
        if (!m.Success) return null;
        var n = int.Parse(m.Groups[1].Value);
        return m.Groups[2].Value.StartsWith("anla", StringComparison.OrdinalIgnoreCase) ? n * RoisaenPerAnlas : n;
    }
    private static readonly Regex PercentRe = PercentRegex();
    [System.Text.RegularExpressions.GeneratedRegex(@"(\d+)%", System.Text.RegularExpressions.RegexOptions.None)]
    private static partial System.Text.RegularExpressions.Regex PercentRegex();

    public void Initialize(IExtensionHost host) => _host = host;

    // Config (special-parse rules + var overrides) loads lazily on first use: the
    // host's ConfigDir isn't resolvable until after the engine's Config is wired,
    // which happens after Initialize.
    private void EnsureConfig()
    {
        if (_configLoaded) return;
        _configLoaded = true;
        _config.Load(_host.ConfigDir);
    }

    public void OnGameLine(string line) { }
    public void OnCommandSent(string command) { }
    public void Shutdown()
    {
        lock (_gate) SaveSeen(lastTry: true);
    }

    /// <summary>Character switch (clear-then-load connect): drop the accumulated
    /// spell table so the next character's Active Spells window and
    /// <c>$SpellTimer.*</c> globals start blank instead of inheriting the previous
    /// character's timers. A same-character reconnect does NOT call this.</summary>
    public void OnReset()
    {
        lock (_gate)
        {
            SaveSeen(lastTry: true);
            DropAllBut(null);
            _rows.Clear();
            ForgetOwner();
        }
        _dirty = false;
        _host?.SetWindow(WindowName, Render());
    }

    /// <summary>Take the spells out of the table, with the variables this timer
    /// set for them, except those named in <paramref name="keep"/>.</summary>
    private void DropAllBut(HashSet<string>? keep)
    {
        foreach (var spell in _spells.Values.ToList())
        {
            if (keep is not null && keep.Contains(spell.Name)) continue;
            var v = _config.VarToken(spell.Name);
            Unpublish($"SpellTimer.{v}.active");
            Unpublish($"SpellTimer.{v}.duration");
            Unpublish($"SpellTimer.{v}.charge");
            _spells.Remove(spell.Name);
            _poppedThisRound.Remove(spell.Name);
        }
        _dirty = true;
    }

    /// <summary>Remove a variable this timer set, unless something else has given
    /// it another value since.</summary>
    private void Unpublish(string name)
    {
        if (!_published.Remove(name, out var value) || _host is null) return;
        ((ICollection<KeyValuePair<string, string>>)_host.Globals).Remove(new KeyValuePair<string, string>(name, value));
    }

    private void ForgetOwner()
    {
        _seenFile = null; _loaded = false;
        _seen.Clear(); _unsaved.Clear();
        _seenRetryAt = DateTime.MinValue;
    }

    public void OnGameEvent(GameEvent ev)
    {
        // DR re-sends the whole Active Spells list each refresh as a
        // ClearStreamEvent(percWindow) followed by one TextEvent per active spell
        // on the percWindow stream. Driving off the parser's typed events keeps the
        // clear boundary and its spell lines in true wire order — and, unlike raw
        // XML, the spell text is never split from its <pushStream> tag.
        // Each case runs whole under the gate: a reset (UI thread) must not
        // fall between the parts of one spell line.
        switch (ev)
        {
            case ClearStreamEvent cs when cs.StreamId.Equals(PercStream, StringComparison.Ordinal):
                lock (_gate)
                {
                    EnsureConfig();
                    SyncSeen();
                    FinishRound();                   // deactivate anything last refresh dropped
                }
                break;
            case TextEvent te when te.Stream.Equals(PercStream, StringComparison.Ordinal):
                lock (_gate)
                {
                    EnsureConfig();
                    SyncSeen();
                    ApplySpellLine(te.Text);
                    SaveSeen();
                }
                break;
            // The game names the character (<app char>, or the ident reply through
            // Lich); the host has the name by now. The list is read here, ahead of
            // the first prompt.
            case AppEvent:
            case CharacterNameEvent:
                lock (_gate) SyncSeen();
                break;
        }
    }

    public void OnPrompt()
    {
        // A timer that was off when the game named the character, and the retry
        // of a list that could not be read or written.
        lock (_gate) SyncSeen();
        if (!_dirty) return;
        _dirty = false;
        _host.SetWindow(WindowName, Render());
    }

    public bool OnSlashCommand(string input)
    {
        var t = input.Trim();
        if (!t.StartsWith("/spelltimer", StringComparison.OrdinalIgnoreCase)) return false;
        EnsureConfig();
        lock (_gate) SyncSeen();

        List<Spell> active, inactive;
        lock (_gate)
        {
            active   = _spells.Values.Where(s => s.Active).OrderBy(DurationSort).ToList();
            inactive = _spells.Values.Where(s => !s.Active).OrderBy(s => s.Name, StringComparer.Ordinal).ToList();
        }

        _host.Echo("Active spells:");
        if (active.Count == 0) _host.Echo("  (none)");
        foreach (var s in active) _host.Echo("  " + Line(s));
        if (inactive.Count > 0)
        {
            _host.Echo("Inactive (seen before):");
            foreach (var s in inactive) _host.Echo("  " + s.Name);
        }
        return true;   // swallow — it's a console command, not a game command
    }

    // ── parsing ─────────────────────────────────────────────────────────────────

    private void ApplySpellLine(string raw)
    {
        var text = raw.Trim();
        if (text.Length == 0) return;

        string name;
        var active   = true;
        var duration = 0;
        var charge   = 0;
        var fading   = false;

        var m = SpellLineRe.Match(text);
        if (m.Success)
        {
            name = m.Groups[1].Value.Trim();
            var inside = m.Groups[2].Value.Trim();

            switch (_config.RuleFor(name))
            {
                case SpellParseRule.Charge:
                    // DR sends the charge AND the time left: "Stellar Collector  (5%,
                    // 12 roisaen)", "(0%, 4 anlaen)", "(0%, fading)" (public #301 —
                    // the duration used to be discarded, so the window had no time).
                    var pcCharge = PercentRe.Match(inside);
                    if (pcCharge.Success) charge = int.Parse(pcCharge.Groups[1].Value);
                    if (ParseDuration(inside) is int chargeTime) duration = chargeTime;
                    else if (inside.Contains("fading", StringComparison.OrdinalIgnoreCase)) fading = true;
                    break;
                case SpellParseRule.Percent:
                    var pcDur = PercentRe.Match(inside);
                    if (pcDur.Success) duration = int.Parse(pcDur.Groups[1].Value);
                    break;
                default:   // Roisaen (and Slivers, which normally has no parens)
                    if (ParseDuration(inside) is int time)
                        duration = time;
                    else if (inside.Equals("OM", StringComparison.OrdinalIgnoreCase)
                          || inside.Equals("Indefinite", StringComparison.OrdinalIgnoreCase))
                        duration = Indefinite;
                    else if (inside.Equals("Fading", StringComparison.OrdinalIgnoreCase))
                        fading = true;          // active, but about to expire (duration 0)
                    break;
            }
        }
        else if (text.EndsWith("small orbiting slivers of lunar magic", StringComparison.Ordinal))
        {
            // Moonblade slivers report as a count phrase, not a (duration).
            if      (text.StartsWith("Many", StringComparison.Ordinal)) duration = 2;
            else if (text.StartsWith("No",   StringComparison.Ordinal)) { duration = 0; active = false; }
            else                                                          duration = 1;
            name = "Moonblade Slivers";
        }
        else
        {
            return;   // not a line we recognise
        }

        var spell = Get(name);
        spell.Active   = active;
        spell.Duration = duration;
        spell.Charge   = charge;
        spell.Fading   = fading;

        _poppedThisRound.Add(name);
        Publish(spell);
        _dirty = true;

        // On a connection the game has named, the spell is that character's from
        // here on, also while its list cannot be read.
        _rows.Add(name);
        if (_named && _seen.Add(name)) _unsaved.Add(name);
    }

    /// <summary>A <c>clearStream</c> closes the previous refresh: any known spell the
    /// latest refresh did NOT list has dropped off — mark it inactive.</summary>
    private void FinishRound()
    {
        foreach (var spell in _spells.Values)
        {
            if (_poppedThisRound.Contains(spell.Name)) continue;
            if (!spell.Active && spell.Duration == 0 && spell.Charge == 0) continue;  // already clear
            spell.Active = false; spell.Duration = 0; spell.Charge = 0; spell.Fading = false;
            Publish(spell);
            _dirty = true;   // a spell dropped off → repaint the panel
        }
        _poppedThisRound.Clear();
    }

    private Spell Get(string name)
    {
        lock (_gate)
        {
            if (!_spells.TryGetValue(name, out var s))
            {
                _spells[name] = s = new Spell { Name = name };
            }
            return s;
        }
    }

    // ── spells seen before ──────────────────────────────────────────────────────

    /// <summary>Bring the table and the list in step with who the game says is
    /// connected. Runs with every Active Spells event and prompt, when the game
    /// names the character, and when the timer is switched on. Caller holds
    /// <see cref="_gate"/>.</summary>
    private void SyncSeen()
    {
        var serial = _host.ConnectionSerial;
        if (serial != _serial)
        {
            // A new connection. Who it is for is not known yet; the table stays
            // until the game says. What a connection showed that was never named
            // is nobody's we know of, and goes.
            if (_serial != -1 && !_named) DropRows();
            _serial = serial;
            _named = false;
            _rows.Clear();
        }

        var who = _host.GameCharacter;
        if (string.IsNullOrWhiteSpace(who)) { SaveSeen(); return; }
        who = new string(who.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        var dir = _host.ProfileDir;
        if (who.Length == 0 || string.IsNullOrWhiteSpace(dir)) return;
        var file = Path.Combine(dir, SeenFilePrefix + who + ".cfg");

        var firstWord = !_named;
        _named = true;
        if (firstWord) _seenRetryAt = DateTime.MinValue;   // a login tries again at once
        if (!string.Equals(file, _seenFile, StringComparison.Ordinal))
        {
            // Another character than the table's. The spells seen on this
            // connection before its first name are this character's and keep
            // their values; after a first name they were that one's. Nothing of
            // the other list moves over.
            SaveSeen(lastTry: true);
            DropAllBut(firstWord ? _rows : null);
            if (!firstWord) _rows.Clear();
            ForgetOwner();
            _seenFile = file;
        }
        if (firstWord)
            foreach (var name in _rows)
                if (_seen.Add(name)) _unsaved.Add(name);

        // Read the list: once for a new owner, and again at each login of the same
        // one, for what another window has added meanwhile.
        if ((firstWord || !_loaded) && DateTime.UtcNow >= _seenRetryAt)
        {
            if (TryReadSeen(file, out var names))
            {
                EnsureConfig();
                _loaded = true;
                foreach (var name in names) Adopt(name);
                _unsaved.ExceptWith(names);
            }
            else if (!_loaded) _seenRetryAt = DateTime.UtcNow + SeenRetry;
        }
        SaveSeen();
    }

    /// <summary>Take back what the connection that just ended showed: it was never
    /// named. A spell of the owner's list goes back to down.</summary>
    private void DropRows()
    {
        foreach (var name in _rows)
        {
            if (!_spells.TryGetValue(name, out var spell)) continue;
            if (_loaded && _seen.Contains(name))
            {
                spell.Active = false; spell.Duration = 0; spell.Charge = 0; spell.Fading = false;
                Publish(spell);
                continue;
            }
            var v = _config.VarToken(name);
            Unpublish($"SpellTimer.{v}.active");
            Unpublish($"SpellTimer.{v}.duration");
            Unpublish($"SpellTimer.{v}.charge");
            _spells.Remove(name);
            _poppedThisRound.Remove(name);
        }
        _dirty = true;
    }

    /// <summary>Take a spell of the list into the table, down, with its variables
    /// set. One that is in the table already keeps its values.</summary>
    private void Adopt(string name)
    {
        _seen.Add(name);
        if (_spells.ContainsKey(name)) return;
        var spell = new Spell { Name = name };
        _spells[name] = spell;
        Publish(spell);
    }

    /// <summary>The spell names in the file. A file that is not there is an empty
    /// list; false when it is there, or may be, and cannot be read.</summary>
    private static bool TryReadSeen(string path, out List<string> names)
    {
        names = new List<string>();
        try
        {
            using var reader = new StreamReader(path);
            while (reader.ReadLine() is { } line)
            {
                var parts = ArgumentParser.ParseArgs(line);
                if (parts.Count != 2 || !parts[0].Equals("seen", StringComparison.OrdinalIgnoreCase)) continue;
                var name = parts[1].Trim();
                if (name.Length > 0) names.Add(name);
            }
            return true;
        }
        catch (FileNotFoundException)      { return true; }
        catch (DirectoryNotFoundException) { return true; }
        catch { names.Clear(); return false; }
    }

    internal static string SeenTempFile(string file) => $"{file}.{Environment.ProcessId}.tmp";

    /// <summary>Write the list when there is something new for it: a spell seen
    /// on the character for the first time, so the file is rarely written. What
    /// the file holds by now is kept: another window of this character may have
    /// added to it since. A list that cannot be read or written is left alone for
    /// a while (<paramref name="lastTry"/>: tried now, the owner is about to be
    /// forgotten), and never written over unread.</summary>
    private void SaveSeen(bool lastTry = false)
    {
        if (_seenFile is null || _unsaved.Count == 0) return;
        if (!lastTry && DateTime.UtcNow < _seenRetryAt) return;
        if (!TryReadSeen(_seenFile, out var onDisk)) { _seenRetryAt = DateTime.UtcNow + SeenRetry; return; }
        _loaded = true;
        foreach (var name in onDisk) Adopt(name);
        _unsaved.ExceptWith(onDisk);
        if (_unsaved.Count == 0) return;

        var lines = new List<string>
        {
            "# Spells the Spell Timer has seen on this character. Their",
            "# $SpellTimer.<Spell>.active / .duration read 0 from login on; a spell not",
            "# listed here stays undefined until it first shows in Active Spells.",
        };
        lines.AddRange(_seen.OrderBy(n => n, StringComparer.Ordinal)
                            .Select(n => "seen " + ConfigPersistence.FormatArg(n)));
        var temp = SeenTempFile(_seenFile);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_seenFile)!);
            File.WriteAllLines(temp, lines);
            File.Move(temp, _seenFile, overwrite: true);
            _unsaved.Clear();
        }
        catch
        {
            _seenRetryAt = DateTime.UtcNow + SeenRetry;
            try { File.Delete(temp); } catch { /* best-effort */ }
        }
    }

    private void Publish(Spell s)
    {
        var v = _config.VarToken(s.Name);
        Set($"SpellTimer.{v}.active",   s.Active ? "1" : "0");
        Set($"SpellTimer.{v}.duration", s.Duration.ToString());
        if (_config.RuleFor(s.Name) == SpellParseRule.Charge)
            Set($"SpellTimer.{v}.charge", s.Charge.ToString());
    }

    private void Set(string name, string value)
    {
        if (!_host.Globals.TryGetValue(name, out var cur) || !string.Equals(cur, value, StringComparison.Ordinal))
            _host.Globals[name] = value;
        // Also when the variable holds the value already, whoever wrote it: it
        // is the timer's value, and a reset takes it back.
        _published[name] = value;
    }

    // ── rendering ───────────────────────────────────────────────────────────────

    private static int DurationSort(Spell s) =>
        s.Duration == Indefinite ? int.MaxValue : (s.Fading ? -1 : s.Duration);

    private string Line(Spell s)
    {
        var when = s.Fading                 ? "fading"
                 : s.Duration == Indefinite ? "indefinite"
                 : $"{s.Duration} roisaen";
        // A charged spell shows both (#301): "5% charged, 12 roisaen". Only the
        // charge when no time came with it.
        if (_config.RuleFor(s.Name) == SpellParseRule.Charge)
            when = s.Duration > 0 || s.Fading ? $"{s.Charge}% charged, {when}" : $"{s.Charge}% charged";
        return $"{s.Name,-22} {when}";
    }

    private string Render()
    {
        List<Spell> active;
        lock (_gate) active = _spells.Values.Where(s => s.Active).OrderBy(DurationSort).ToList();

        var sb = new StringBuilder();
        sb.Append("Active: ").Append(active.Count).Append('\n');
        sb.Append("──────────────────────────────────────\n");
        foreach (var s in active) sb.AppendLine(Line(s));
        if (active.Count == 0) sb.Append("(no active spells)");
        return sb.ToString().TrimEnd();
    }
}
