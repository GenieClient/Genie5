using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Genie.Core.Config;
using Genie.Core.Connection;
using Genie.Core.Events;
using Genie.Core.Extensions;
using Genie.Core.Extensions.Builtin;
using Genie.Core.Runtime;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #448 and its follow-up. Genie 4's Spell Timer plugin kept, for each
/// character, the list of spells it had seen and set their variables at login. So
/// <c>if ($SpellTimer.KhriSilence.active = 0) then …</c> was true from a script's
/// first line for a spell seen on the character before and down now, and never
/// true for a spell never seen on it: the name was undefined. Scripts lean on
/// both, the second to skip a spell the character does not know. The built-in
/// keeps the same list, one file per character, under the name the game gives.
/// </summary>
public class SpellTimerSeenSpellsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gc_stseen_" + Guid.NewGuid().ToString("N"));

    public SpellTimerSeenSpellsTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { /* best effort */ } }

    private sealed class Host : IExtensionHost
    {
        public Host(string configDir, string profileDir) { ConfigDir = configDir; ProfileDir = profileDir; }
        public IDictionary<string, string> Globals { get; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public void Echo(string text) => Echoed.Add(text);
        public List<string> Echoed { get; } = new();
        public void SendCommand(string command) { }
        public void SetWindow(string window, string content) { }
        public string ConfigDir { get; }
        public string ProfileDir { get; set; }
        public string? GameCharacter { get; set; }
        public int ConnectionSerial { get; set; }
        public void Log(string message) { }
        public string? GetUserVar(string name) => null;

        /// <summary>A new connection: the game has not said yet who it is for.</summary>
        public void Reconnect() { ConnectionSerial++; GameCharacter = null; }
    }

    private string Dir(string name)
    {
        var d = Path.Combine(_root, name);
        Directory.CreateDirectory(d);
        return d;
    }

    /// <summary>A window for <paramref name="character"/>, with a folder of its
    /// own by default; <paramref name="profile"/> "Config" is a login that has
    /// none (through Lich the profile folder is the shared one).</summary>
    private Host NewHost(string character = "Tester", string? profile = null)
        => new(Dir("Config"), Dir(profile ?? character + "-Account"));

    private static SpellTimerExtension Start(Host host, TimeSpan? retry = null)
    {
        var ext = new SpellTimerExtension { SeenRetry = retry ?? TimeSpan.Zero };
        ext.Initialize(host);
        return ext;
    }

    /// <summary>The game names the character: &lt;app char&gt; on a direct login.</summary>
    private static void Name(SpellTimerExtension ext, Host host, string character)
    {
        host.GameCharacter = character;
        ext.OnGameEvent(new AppEvent(character, "DR", ""));
    }

    /// <summary>A direct login: the game names the character before anything else.</summary>
    private static SpellTimerExtension Login(Host host, string character = "Tester")
    {
        var ext = Start(host);
        Name(ext, host, character);
        return ext;
    }

    /// <summary>One refresh of Active Spells, as the game sends it, and its prompt.</summary>
    private static void Refresh(SpellTimerExtension ext, params string[] lines)
    {
        ext.OnGameEvent(new ClearStreamEvent("percWindow"));
        foreach (var l in lines) ext.OnGameEvent(new TextEvent("percWindow", l));
        ext.OnPrompt();
    }

    private static string SeenFile(Host host, string character = "tester")
        => Path.Combine(host.ProfileDir, $"spelltimer-seen-{character}.cfg");

    private static string[] Seen(string file)
        => File.ReadAllLines(file).Where(l => !l.StartsWith('#')).ToArray();

    // ── a spell seen in an earlier session ──────────────────────────────────────

    [Fact]
    public void ASpellSeenInAnEarlierSession_ReadsZero_AsSoonAsTheGameNamesTheCharacter()
    {
        var first = NewHost();
        var ext = Login(first);
        Refresh(ext, "Khri Silence  (5 roisaen)");
        Refresh(ext);                                   // it dropped

        // A new start of the program: nothing in memory, the same folder.
        var next = NewHost();
        var ext2 = Start(next);
        Assert.False(next.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
        Name(ext2, next, "Tester");                     // no prompt, no Active Spells yet

        Assert.Equal("0", next.Globals["SpellTimer.KhriSilence.active"]);
        Assert.Equal("0", next.Globals["SpellTimer.KhriSilence.duration"]);
    }

    [Fact]
    public void ASpellSeenBefore_ThatIsUpAtLogin_ReadsItsLiveValue()
    {
        Refresh(Login(NewHost()), "Khri Silence  (5 roisaen)");

        var next = NewHost();
        Refresh(Login(next), "Khri Silence  (9 roisaen)");

        Assert.Equal("1", next.Globals["SpellTimer.KhriSilence.active"]);
        Assert.Equal("9", next.Globals["SpellTimer.KhriSilence.duration"]);
    }

    [Fact]
    public void AChargedSpellSeenBefore_ReadsZeroCharge_AndAnOrdinaryOneHasNone()
    {
        Refresh(Login(NewHost()), "Stellar Collector  (5%, 12 roisaen)", "Khri Silence  (5 roisaen)");

        var next = NewHost();
        Login(next);

        Assert.Equal("0", next.Globals["SpellTimer.StellarCollector.charge"]);
        Assert.Equal("0", next.Globals["SpellTimer.StellarCollector.duration"]);
        Assert.Equal("0", next.Globals["SpellTimer.StellarCollector.active"]);
        Assert.Equal("0", next.Globals["SpellTimer.KhriSilence.active"]);
        Assert.False(next.Globals.ContainsKey("SpellTimer.KhriSilence.charge"));
    }

    [Fact]
    public void ASpellNeverSeen_HasNoVariable()
    {
        Refresh(Login(NewHost()), "Khri Silence  (5 roisaen)");

        var next = NewHost();
        Refresh(Login(next));

        Assert.False(next.Globals.ContainsKey("SpellTimer.KhriSlight.active"));
        Assert.False(next.Globals.ContainsKey("SpellTimer.KhriSlight.duration"));
    }

    // ── whose list ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(null)]        // each character has a folder of its own
    [InlineData("Config")]    // both use the shared folder, as through Lich
    public void TheListIsKeptPerCharacter(string? profile)
    {
        Refresh(Login(NewHost("Thief", profile), "Thief"), "Khri Silence  (5 roisaen)");
        Refresh(Login(NewHost("Mage", profile), "Mage"), "Ethereal Shield  (20 roisaen)");

        var mage = NewHost("Mage", profile);
        Login(mage, "Mage");
        Assert.False(mage.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
        Assert.Equal("0", mage.Globals["SpellTimer.EtherealShield.active"]);

        var thief = NewHost("Thief", profile);
        Login(thief, "Thief");
        Assert.Equal("0", thief.Globals["SpellTimer.KhriSilence.active"]);
        Assert.False(thief.Globals.ContainsKey("SpellTimer.EtherealShield.active"));
    }

    /// <summary>The profile's name is who was asked for, not who answered: with
    /// that name alone nothing is read and nothing is written.</summary>
    [Fact]
    public void UntilTheGameNamesTheCharacter_NothingIsReadOrWritten()
    {
        Refresh(Login(NewHost()), "Khri Silence  (5 roisaen)");
        var before = File.ReadAllText(SeenFile(NewHost()));

        var host = NewHost();
        host.Globals["charactername"] = "Tester";        // from the profile
        var ext = Start(host);
        Refresh(ext, "Khri Hasten  (3 roisaen)");

        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
        Assert.Equal("1", host.Globals["SpellTimer.KhriHasten.active"]);
        Assert.Equal(before, File.ReadAllText(SeenFile(host)));
        Assert.Empty(Directory.GetFiles(host.ConfigDir, "spelltimer-seen-*"));
    }

    /// <summary>Through Lich the game sends no &lt;app char&gt;, the profile may
    /// name nobody, and the folder is the shared one. The ident reply names the
    /// character, after Active Spells may have been sent. What was seen until
    /// then keeps its values and goes into the list, also a spell the list
    /// already has.</summary>
    [Fact]
    public void WhenTheNameComesAfterActiveSpells_TheSpellsSeenKeepTheirValues_AndAreRemembered()
    {
        var host = NewHost(profile: "Config");
        File.WriteAllLines(SeenFile(host, "mage"), new[] { "seen {Ethereal Shield}", "seen {Khri Hasten}" });
        File.WriteAllLines(SeenFile(host, "thief"), new[] { "seen {Khri Silence}" });
        var thief = File.ReadAllText(SeenFile(host, "thief"));

        var ext = Start(host);
        host.Globals["charactername"] = "Thief";         // the profile is of another character
        Refresh(ext, "Khri Silence  (5 roisaen)", "Ethereal Shield  (8 roisaen)");
        Assert.Empty(Directory.GetFiles(host.ProfileDir, "*.tmp"));

        host.GameCharacter = "Mage";
        ext.OnGameEvent(new CharacterNameEvent("Mage"));

        // Right away, before another refresh.
        Assert.Equal("1", host.Globals["SpellTimer.KhriSilence.active"]);
        Assert.Equal("5", host.Globals["SpellTimer.KhriSilence.duration"]);
        Assert.Equal("1", host.Globals["SpellTimer.EtherealShield.active"]);
        Assert.Equal("8", host.Globals["SpellTimer.EtherealShield.duration"]);
        Assert.Equal("0", host.Globals["SpellTimer.KhriHasten.active"]);
        Assert.Equal(new[] { "seen {Ethereal Shield}", "seen {Khri Hasten}", "seen {Khri Silence}" }, Seen(SeenFile(host, "mage")));
        Assert.Equal(thief, File.ReadAllText(SeenFile(host, "thief")));
    }

    // ── from one connection to the next ─────────────────────────────────────────

    [Fact]
    public void AReconnectOfTheSameCharacter_KeepsTheTable()
    {
        var host = NewHost();
        var ext = Login(host);
        Refresh(ext, "Khri Silence  (5 roisaen)");

        host.Reconnect();
        ext.OnPrompt();
        Assert.Equal("1", host.Globals["SpellTimer.KhriSilence.active"]);
        Name(ext, host, "Tester");

        Assert.Equal("1", host.Globals["SpellTimer.KhriSilence.active"]);
        Assert.Equal("5", host.Globals["SpellTimer.KhriSilence.duration"]);
        Assert.Equal(new[] { "seen {Khri Silence}" }, Seen(SeenFile(host)));
    }

    /// <summary>One profile through Lich can reach another character the next
    /// time, with no character switch in the window. The name of the connection
    /// before does not stand for this one.</summary>
    [Fact]
    public void ANewConnection_WritesNothingUnderTheNameOfTheLastOne()
    {
        var host = NewHost(profile: "Config");
        var ext = Login(host, "Thief");
        Refresh(ext, "Khri Silence  (5 roisaen)");
        Refresh(ext);
        Refresh(ext);                                    // Silence is down, and remembered
        var thief = File.ReadAllText(SeenFile(host, "thief"));

        host.Reconnect();
        Refresh(ext, "Ethereal Shield  (8 roisaen)");    // before the game has named anyone
        Assert.Equal(thief, File.ReadAllText(SeenFile(host, "thief")));
        Assert.False(File.Exists(SeenFile(host, "mage")));

        host.GameCharacter = "Mage";
        ext.OnGameEvent(new CharacterNameEvent("Mage"));

        Assert.Equal(thief, File.ReadAllText(SeenFile(host, "thief")));
        Assert.Equal(new[] { "seen {Ethereal Shield}" }, Seen(SeenFile(host, "mage")));
        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
        Assert.Equal("1", host.Globals["SpellTimer.EtherealShield.active"]);
    }

    /// <summary>While this window was not connected, another window had the
    /// character and saw a new spell. This one learns of it at its next login.</summary>
    [Fact]
    public void AtEachLogin_TheListIsReadAgain_ForWhatAnotherWindowAdded()
    {
        var a = NewHost(); var extA = Login(a);
        Refresh(extA, "Khri Silence  (5 roisaen)");

        Refresh(Login(NewHost()), "Ethereal Shield  (20 roisaen)");   // the other window

        a.Reconnect();
        Name(extA, a, "Tester");

        Assert.Equal("0", a.Globals["SpellTimer.EtherealShield.active"]);
        Assert.Equal("1", a.Globals["SpellTimer.KhriSilence.active"]);
    }

    /// <summary>Between logins the list is not read again at each prompt. What
    /// another window adds meanwhile is learned at the next login, or when this
    /// window writes the list.</summary>
    [Fact]
    public void BetweenLogins_TheListIsNotReadAtEachPrompt()
    {
        var host = NewHost();
        var ext = Login(host);
        File.WriteAllLines(SeenFile(host), new[] { "seen {Khri Hasten}" });   // the other window

        ext.OnPrompt();

        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriHasten.active"));
    }

    /// <summary>A connection that ended before the game named anyone: what it
    /// showed is not taken for the character's.</summary>
    [Fact]
    public void WhatAConnectionShowedThatWasNeverNamed_IsTakenBack()
    {
        var host = NewHost(profile: "Config");
        var ext = Login(host);
        Refresh(ext, "Khri Silence  (5 roisaen)");
        var file = File.ReadAllText(SeenFile(host));

        host.Reconnect();
        Refresh(ext, "Khri Silence  (9 roisaen)", "Ethereal Shield  (8 roisaen)",
                     "Stellar Collector  (5%, 12 roisaen)");    // whose, is not known
        host.Reconnect();
        Name(ext, host, "Tester");

        Assert.False(host.Globals.ContainsKey("SpellTimer.EtherealShield.active"));
        Assert.False(host.Globals.ContainsKey("SpellTimer.EtherealShield.duration"));
        Assert.False(host.Globals.ContainsKey("SpellTimer.StellarCollector.charge"));
        Assert.Equal("0", host.Globals["SpellTimer.KhriSilence.active"]);
        Assert.Equal(file, File.ReadAllText(SeenFile(host)));

        Refresh(ext);                                    // out of the table too: the next refresh brings nothing back
        Assert.False(host.Globals.ContainsKey("SpellTimer.EtherealShield.active"));
        Assert.False(host.Globals.ContainsKey("SpellTimer.StellarCollector.active"));
    }

    /// <summary>A spell of the character's list that such a connection showed
    /// goes back to down, as at login, and not to undefined.</summary>
    [Fact]
    public void ASpellOfTheList_ShownOnAConnectionNeverNamed_GoesBackToDown()
    {
        var host = NewHost(profile: "Config");
        var ext = Login(host);
        Refresh(ext, "Khri Silence  (5 roisaen)", "Stellar Collector  (5%, 12 roisaen)");

        host.Reconnect();
        Refresh(ext, "Khri Silence  (9 roisaen)", "Stellar Collector  (7%, 10 roisaen)");
        host.Reconnect();
        ext.OnPrompt();                                  // the game has not named anyone yet

        Assert.Equal("0", host.Globals["SpellTimer.KhriSilence.active"]);
        Assert.Equal("0", host.Globals["SpellTimer.KhriSilence.duration"]);
        Assert.Equal("0", host.Globals["SpellTimer.StellarCollector.active"]);
        Assert.Equal("0", host.Globals["SpellTimer.StellarCollector.duration"]);
        Assert.Equal("0", host.Globals["SpellTimer.StellarCollector.charge"]);
    }

    /// <summary>Hasten is seen while the list cannot be read, then a connection
    /// the game never names shows it, then the game names someone.</summary>
    private static void HastenSeenWhileTheListIsLocked_ThenANeverNamedConnection(Host host, string next)
    {
        File.WriteAllLines(SeenFile(host), new[] { "seen {Khri Silence}" });
        var ext = Start(host, retry: TimeSpan.FromHours(1));
        using (new FileStream(SeenFile(host), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Name(ext, host, "Tester");
            Refresh(ext, "Khri Hasten  (3 roisaen)");
        }
        host.Reconnect();
        Refresh(ext, "Khri Hasten  (2 roisaen)");       // whose, is not known
        host.Reconnect();
        Name(ext, host, next);
        ext.OnSlashCommand("/spelltimer");
    }

    /// <summary>A spell seen while the list could not be read is the character's
    /// as well: after such a connection it is down, not undefined.</summary>
    [Fact]
    public void ASpellSeenWhileTheListCouldNotBeRead_IsDownAfterAConnectionNeverNamed()
    {
        var host = NewHost(profile: "Config");
        HastenSeenWhileTheListIsLocked_ThenANeverNamedConnection(host, "Tester");

        Assert.Equal("0", host.Globals["SpellTimer.KhriHasten.active"]);
        Assert.Equal("0", host.Globals["SpellTimer.KhriHasten.duration"]);
        Assert.Contains(host.Echoed, l => l.Contains("Khri Hasten"));
        Assert.Equal(new[] { "seen {Khri Hasten}", "seen {Khri Silence}" }, Seen(SeenFile(host)));
    }

    [Fact]
    public void ASpellSeenWhileTheListCouldNotBeRead_DoesNotReachTheNextCharacterNamed()
    {
        var host = NewHost(profile: "Config");
        HastenSeenWhileTheListIsLocked_ThenANeverNamedConnection(host, "Mage");

        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriHasten.active"));
        Assert.DoesNotContain(host.Echoed, l => l.Contains("Khri Hasten"));
        Assert.Equal(new[] { "seen {Khri Hasten}", "seen {Khri Silence}" }, Seen(SeenFile(host)));
    }

    /// <summary>Two names on one connection: what was seen under the first is
    /// the first one's, and does not move to the second.</summary>
    [Fact]
    public void ASecondNameOnOneConnection_CarriesNothingOver()
    {
        var host = NewHost(profile: "Config");
        var ext = Login(host, "Thief");
        Refresh(ext, "Khri Silence  (5 roisaen)");

        host.GameCharacter = "Mage";
        ext.OnGameEvent(new CharacterNameEvent("Mage"));
        ext.OnPrompt();

        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
        Assert.False(File.Exists(SeenFile(host, "mage")));
        Assert.Equal(new[] { "seen {Khri Silence}" }, Seen(SeenFile(host, "thief")));
    }

    // ── a character switch in one window ────────────────────────────────────────

    [Fact]
    public void ACharacterSwitch_DropsTheOldVariables_AndReadsTheNewList()
    {
        Refresh(Login(NewHost("Mage"), "Mage"), "Ethereal Shield  (20 roisaen)");

        var host = NewHost("Thief");
        var ext = Login(host, "Thief");
        Refresh(ext, "Khri Silence  (5 roisaen)");
        Assert.Equal("1", host.Globals["SpellTimer.KhriSilence.active"]);

        ext.OnReset();                                  // the switch
        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriSilence.duration"));

        host.Reconnect();
        host.ProfileDir = Dir("Mage-Account");
        Name(ext, host, "Mage");

        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
        Assert.Equal("0", host.Globals["SpellTimer.EtherealShield.active"]);
        Assert.Equal(new[] { "seen {Khri Silence}" }, Seen(Path.Combine(Dir("Thief-Account"), "spelltimer-seen-thief.cfg")));
        Assert.Equal(new[] { "seen {Ethereal Shield}" }, Seen(Path.Combine(Dir("Mage-Account"), "spelltimer-seen-mage.cfg")));
    }

    [Fact]
    public void AReset_TakesBackTheTimersVariables_OnlyWhileTheyHoldItsValue()
    {
        var host = NewHost();
        var ext = Login(host);
        host.Globals["SpellTimer.KhriHasten.active"] = "1";      // set by something else, to what the timer says next
        Refresh(ext, "Khri Silence  (5 roisaen)", "Khri Hasten  (3 roisaen)", "Stellar Collector  (5%, 12 roisaen)");
        host.Globals["SpellTimer.KhriSilence.duration"] = "42";  // changed by something else, after the timer
        host.Globals["SpellTimer.KhriSilence.charge"] = "23";    // never the timer's: Silence has no charge
        host.Globals["SpellTimer.Mine.active"] = "1";

        ext.OnReset();

        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriHasten.duration"));
        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriHasten.active"));   // it held the timer's value
        Assert.False(host.Globals.ContainsKey("SpellTimer.StellarCollector.charge"));
        Assert.Equal("42", host.Globals["SpellTimer.KhriSilence.duration"]);
        Assert.Equal("23", host.Globals["SpellTimer.KhriSilence.charge"]);
        Assert.Equal("1", host.Globals["SpellTimer.Mine.active"]);
    }

    /// <summary>A script wrote to the timer's variable, and the timer's next value
    /// was the one the script had put there. The variable holds the timer's
    /// value: the next character does not read 0 for a spell never seen on it.</summary>
    [Fact]
    public void AVariableAScriptSetToTheTimersNextValue_IsStillTakenBackAtAReset()
    {
        var host = NewHost(profile: "Config");
        var ext = Login(host, "Thief");
        Refresh(ext, "Khri Silence  (5 roisaen)");               // the timer: active 1
        host.Globals["SpellTimer.KhriSilence.active"] = "0";      // a script
        Refresh(ext);
        Refresh(ext);                                             // it dropped: the timer's 0 is there already

        ext.OnReset();
        host.Reconnect();
        Name(ext, host, "Mage");

        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
    }

    /// <summary>A script's 0 that a switch left behind does not pass through a
    /// character that has the spell to one that has never seen it.</summary>
    [Fact]
    public void AZeroLeftBehind_IsTheTimersOnceACharacterHasTheSpell_AndGoesAtTheNextSwitch()
    {
        var host = NewHost(profile: "Config");
        File.WriteAllLines(SeenFile(host, "second"), new[] { "seen {Khri Silence}" });

        var ext = Login(host, "First");
        Refresh(ext, "Khri Silence  (5 roisaen)");               // the timer: active 1
        host.Globals["SpellTimer.KhriSilence.active"] = "0";      // a script, while the spell is up
        ext.OnReset();
        Assert.Equal("0", host.Globals["SpellTimer.KhriSilence.active"]);   // not the timer's value: left

        host.Reconnect();
        Name(ext, host, "Second");                                // has the spell on its list: down, 0
        ext.OnReset();
        host.Reconnect();
        Name(ext, host, "Third");                                 // never saw it

        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
    }

    // ── the file ────────────────────────────────────────────────────────────────

    /// <summary>What a run made under the test's folder, the shared Config
    /// folder's own files aside.</summary>
    private string[] Made(Host host)
        => Directory.GetFileSystemEntries(_root, "*", SearchOption.AllDirectories)
                    .Where(p => !p.StartsWith(host.ConfigDir + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    .OrderBy(p => p, StringComparer.Ordinal).ToArray();

    /// <summary>The name comes from the game and ends up in a file name. Only
    /// its letters and digits do, so it names one file in the character's folder
    /// and nothing anywhere else.</summary>
    [Theory]
    [InlineData("../Te.st", "test")]
    [InlineData("x/../../Te.st", "xtest")]      // unfiltered, a file one folder up
    public void OnlyTheLettersAndDigitsOfTheName_GoIntoTheFileName(string character, string inFile)
    {
        var host = NewHost();
        var before = Made(host);

        var ext = Login(host, character);
        Refresh(ext, "Khri Silence  (5 roisaen)");

        Assert.Equal(new[] { "seen {Khri Silence}" }, Seen(SeenFile(host, inFile)));
        Assert.Equal(new[] { SeenFile(host, inFile) }, Made(host).Except(before));
    }

    /// <summary>A name with no letter or digit in it names no file: nothing is
    /// read or written for it, and the timer runs as before the game named
    /// anyone.</summary>
    [Fact]
    public void ANameWithNoLetterOrDigit_NamesNoFile()
    {
        var host = NewHost();
        var before = Made(host);

        var ext = Login(host, "../..");
        Refresh(ext, "Khri Silence  (5 roisaen)");
        Refresh(ext);
        Refresh(ext);                                             // it dropped
        ext.Shutdown();

        Assert.Equal(before, Made(host));
        Assert.Equal("0", host.Globals["SpellTimer.KhriSilence.active"]);
    }

    [Fact]
    public void TheFile_ListsEachSpellOnce_AndIsWrittenOnlyForANewSpell()
    {
        var host = NewHost();
        var ext = Login(host);
        Refresh(ext, "Khri Silence  (5 roisaen)", "Khri Hasten  (3 roisaen)");
        Assert.Equal(new[] { "seen {Khri Hasten}", "seen {Khri Silence}" }, Seen(SeenFile(host)));

        var old = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(SeenFile(host), old);
        Refresh(ext, "Khri Silence  (4 roisaen)", "Khri Hasten  (2 roisaen)");
        Refresh(ext);
        Assert.Equal(old, File.GetLastWriteTimeUtc(SeenFile(host)));   // nothing new, nothing written

        Refresh(ext, "Khri Plunder  (8 roisaen)");
        Assert.Equal(new[] { "seen {Khri Hasten}", "seen {Khri Plunder}", "seen {Khri Silence}" }, Seen(SeenFile(host)));
        Assert.Empty(Directory.GetFiles(host.ProfileDir, "*.tmp"));
    }

    [Fact]
    public void ACharactersFolderThatIsNotThereYet_IsMadeForTheList()
    {
        var host = new Host(Dir("Config"), Path.Combine(_root, "New-Account"));
        var ext = Login(host);

        Refresh(ext, "Khri Silence  (5 roisaen)");

        Assert.Equal(new[] { "seen {Khri Silence}" }, Seen(SeenFile(host)));
    }

    /// <summary>Two windows that had the same character one after the other: each
    /// read the list before the other added to it.</summary>
    [Fact]
    public void TwoWindowsOfOneCharacter_SavingInTurn_KeepEachOthersSpells()
    {
        var a = NewHost(); var extA = Login(a);
        var b = NewHost(); var extB = Login(b);

        Refresh(extA, "Khri Silence  (5 roisaen)");
        Refresh(extB, "Ethereal Shield  (20 roisaen)");
        Refresh(extA, "Khri Silence  (4 roisaen)", "Khri Hasten  (3 roisaen)");

        Assert.Equal(new[] { "seen {Ethereal Shield}", "seen {Khri Hasten}", "seen {Khri Silence}" }, Seen(SeenFile(a)));
        // A learned of the other window's spell when it saved its own.
        Assert.Equal("0", a.Globals["SpellTimer.EtherealShield.active"]);
    }

    [Fact]
    public void LinesThatAreNotASeenLine_AreSkipped()
    {
        var host = NewHost();
        File.WriteAllText(SeenFile(host), "seen\nseen {}\nnot a line {x} {y}\n\u0000\u0001\nseen {Khri Hasten}\n");

        Login(host);

        Assert.Equal("0", host.Globals["SpellTimer.KhriHasten.active"]);
        Assert.Single(host.Globals.Keys, k => k.EndsWith(".active", StringComparison.Ordinal));
    }

    /// <summary>A list that is there and cannot be read is not an empty list: it
    /// is read later, and what was seen meanwhile is added to it.</summary>
    [Fact]
    public void AListThatCannotBeRead_IsReadLater_AndNotWrittenOver()
    {
        var host = NewHost();
        File.WriteAllLines(SeenFile(host), new[] { "seen {Khri Silence}" });

        SpellTimerExtension ext;
        using (new FileStream(SeenFile(host), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            ext = Login(host);
            Refresh(ext, "Khri Hasten  (3 roisaen)");    // seen while the list is out of reach
            Assert.False(host.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
        }
        Assert.Equal(new[] { "seen {Khri Silence}" }, Seen(SeenFile(host)));

        ext.OnPrompt();

        Assert.Equal("0", host.Globals["SpellTimer.KhriSilence.active"]);
        Assert.Equal("1", host.Globals["SpellTimer.KhriHasten.active"]);
        Assert.Equal(new[] { "seen {Khri Hasten}", "seen {Khri Silence}" }, Seen(SeenFile(host)));
    }

    /// <summary>With no new spell to write, a list that could not be read at
    /// login is read at a prompt once the wait after the failure is over, and
    /// not before.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AListThatCouldNotBeReadAtLogin_IsReadAtAPrompt_OnceTheWaitIsOver(bool waitOver)
    {
        var host = NewHost();
        File.WriteAllLines(SeenFile(host), new[] { "seen {Khri Silence}" });
        var ext = Start(host, retry: waitOver ? TimeSpan.Zero : TimeSpan.FromHours(1));
        using (new FileStream(SeenFile(host), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Name(ext, host, "Tester");
        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriSilence.active"));

        ext.OnPrompt();                                  // nothing up, nothing new

        Assert.Equal(waitOver, host.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
    }

    /// <summary>A spell seen while the list could not be read stays the
    /// character's across a reconnect, and across a character switch.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASpellSeenWhileTheListCouldNotBeRead_IsNotLostAtAReconnectOrASwitch(bool aSwitch)
    {
        var host = NewHost();
        File.WriteAllLines(SeenFile(host), new[] { "seen {Khri Silence}" });

        SpellTimerExtension ext;
        using (new FileStream(SeenFile(host), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            ext = Start(host, retry: TimeSpan.FromHours(1));
            Name(ext, host, "Tester");
            ext.OnGameEvent(new ClearStreamEvent("percWindow"));
            ext.OnGameEvent(new TextEvent("percWindow", "Khri Hasten  (3 roisaen)"));
        }

        if (aSwitch) ext.OnReset();
        else { host.Reconnect(); Name(ext, host, "Tester"); }

        Assert.Equal(new[] { "seen {Khri Hasten}", "seen {Khri Silence}" }, Seen(SeenFile(host)));
    }

    [Fact]
    public void AFolderInTheListsPlace_IsAListThatCannotBeRead()
    {
        var host = NewHost();
        Directory.CreateDirectory(SeenFile(host));

        var ext = Login(host);
        Refresh(ext, "Khri Hasten  (3 roisaen)");
        Assert.True(Directory.Exists(SeenFile(host)));

        Directory.Delete(SeenFile(host));
        File.WriteAllLines(SeenFile(host), new[] { "seen {Khri Silence}" });
        ext.OnPrompt();

        Assert.Equal("0", host.Globals["SpellTimer.KhriSilence.active"]);
        Assert.Equal(new[] { "seen {Khri Hasten}", "seen {Khri Silence}" }, Seen(SeenFile(host)));
    }

    /// <summary>The game names another character while that one's list cannot be
    /// read. Nothing seen now may land in the list of the character before.</summary>
    [Fact]
    public void WhileTheNewCharactersListCannotBeRead_NothingGoesToTheOldOnes()
    {
        var host = NewHost(profile: "Config");
        var ext = Login(host, "Thief");
        Refresh(ext, "Khri Silence  (5 roisaen)");
        var thief = File.ReadAllText(SeenFile(host, "thief"));
        File.WriteAllLines(SeenFile(host, "mage"), new[] { "seen {Ethereal Shield}" });

        host.Reconnect();
        using (new FileStream(SeenFile(host, "mage"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Name(ext, host, "Mage");
            Assert.False(host.Globals.ContainsKey("SpellTimer.KhriSilence.active"));   // the Thief's table is gone at once
            Refresh(ext, "Khri Hasten  (3 roisaen)");
        }
        Assert.Equal(thief, File.ReadAllText(SeenFile(host, "thief")));
        Assert.Equal(new[] { "seen {Ethereal Shield}" }, Seen(SeenFile(host, "mage")));

        ext.OnPrompt();

        Assert.Equal(thief, File.ReadAllText(SeenFile(host, "thief")));
        Assert.Equal(new[] { "seen {Ethereal Shield}", "seen {Khri Hasten}" }, Seen(SeenFile(host, "mage")));
        Assert.Equal("0", host.Globals["SpellTimer.EtherealShield.active"]);
    }

    [Fact]
    public void AListThatCannotBeWritten_IsWrittenAtALaterPrompt()
    {
        var host = NewHost();
        var ext = Login(host);
        var temp = SpellTimerExtension.SeenTempFile(SeenFile(host));
        Directory.CreateDirectory(temp);                 // the write fails

        Refresh(ext, "Khri Silence  (5 roisaen)");
        Assert.False(File.Exists(SeenFile(host)));

        Directory.Delete(temp);
        ext.OnPrompt();

        Assert.Equal(new[] { "seen {Khri Silence}" }, Seen(SeenFile(host)));
    }

    /// <summary>What could not be written is also written at a prompt of the next
    /// connection, before the game has named anyone on it.</summary>
    [Fact]
    public void WhatCouldNotBeWritten_IsWrittenBeforeTheNextConnectionIsNamed()
    {
        var host = NewHost();
        var ext = Login(host);
        var temp = SpellTimerExtension.SeenTempFile(SeenFile(host));
        Directory.CreateDirectory(temp);
        Refresh(ext, "Khri Silence  (5 roisaen)");       // the write fails
        Directory.Delete(temp);

        host.Reconnect();
        ext.OnPrompt();

        Assert.Equal(new[] { "seen {Khri Silence}" }, Seen(SeenFile(host)));
    }

    /// <summary>After a failed write the list is left alone for a while, also
    /// when another new spell shows; a character switch tries once more.</summary>
    [Fact]
    public void AfterAFailedWrite_TheListIsLeftAloneForAWhile_AndAResetTriesOnceMore()
    {
        var host = NewHost();
        var ext = Start(host, retry: TimeSpan.FromHours(1));
        Name(ext, host, "Tester");
        var temp = SpellTimerExtension.SeenTempFile(SeenFile(host));
        Directory.CreateDirectory(temp);

        Refresh(ext, "Khri Silence  (5 roisaen)");
        Directory.Delete(temp);
        Refresh(ext, "Khri Silence  (4 roisaen)", "Khri Hasten  (3 roisaen)");
        Assert.False(File.Exists(SeenFile(host)));

        ext.OnReset();

        Assert.Equal(new[] { "seen {Khri Hasten}", "seen {Khri Silence}" }, Seen(SeenFile(host)));
    }

    [Fact]
    public void WhatCouldNotBeWritten_IsTriedOnceMoreWhenTheProgramCloses()
    {
        var host = NewHost();
        var ext = Start(host, retry: TimeSpan.FromHours(1));
        Name(ext, host, "Tester");
        var temp = SpellTimerExtension.SeenTempFile(SeenFile(host));
        Directory.CreateDirectory(temp);
        Refresh(ext, "Khri Silence  (5 roisaen)");
        Directory.Delete(temp);

        ext.Shutdown();

        Assert.Equal(new[] { "seen {Khri Silence}" }, Seen(SeenFile(host)));
    }

    /// <summary>A spell that could not be written for one character is not
    /// written for the next one.</summary>
    [Fact]
    public void WhatCouldNotBeWrittenForOneCharacter_DoesNotGoToTheNext()
    {
        var host = NewHost(profile: "Config");
        var ext = Start(host, retry: TimeSpan.FromHours(1));
        Name(ext, host, "Thief");
        var temp = SpellTimerExtension.SeenTempFile(SeenFile(host, "thief"));
        Directory.CreateDirectory(temp);
        Refresh(ext, "Khri Silence  (5 roisaen)");       // the write fails

        host.Reconnect();
        Name(ext, host, "Mage");
        Refresh(ext, "Ethereal Shield  (8 roisaen)");

        Assert.Equal(new[] { "seen {Ethereal Shield}" }, Seen(SeenFile(host, "mage")));
        Assert.False(File.Exists(SeenFile(host, "thief")));
        Assert.False(host.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
    }

    /// <summary>What could not be written for one character is tried once more
    /// when the game names another, also inside the wait.</summary>
    [Fact]
    public void WhatCouldNotBeWritten_IsTriedOnceMoreWhenTheGameNamesAnotherCharacter()
    {
        var host = NewHost(profile: "Config");
        var ext = Start(host, retry: TimeSpan.FromHours(1));
        Name(ext, host, "Thief");
        var temp = SpellTimerExtension.SeenTempFile(SeenFile(host, "thief"));
        Directory.CreateDirectory(temp);
        Refresh(ext, "Khri Silence  (5 roisaen)");       // the write fails
        Directory.Delete(temp);

        host.Reconnect();
        Name(ext, host, "Mage");

        Assert.Equal(new[] { "seen {Khri Silence}" }, Seen(SeenFile(host, "thief")));
        Assert.False(File.Exists(SeenFile(host, "mage")));
    }

    [Fact]
    public void SpellTimerCommand_ListsTheSpellsSeenBeforeAsInactive()
    {
        Refresh(Login(NewHost()), "Khri Silence  (5 roisaen)");

        var next = NewHost();
        var ext = Login(next);
        Refresh(ext, "Khri Hasten  (3 roisaen)");
        ext.OnSlashCommand("/spelltimer");

        var text = string.Join("\n", next.Echoed);
        var inactive = text.IndexOf("Inactive (seen before):", StringComparison.Ordinal);
        Assert.True(inactive > 0, text);
        Assert.Contains("Khri Hasten", text[..inactive]);
        Assert.Contains("Khri Silence", text[inactive..]);
    }

    // ── the real engine ─────────────────────────────────────────────────────────

    private ScriptEngine NewEngine(List<string> echoed, string body, GenieConfig? config = null)
    {
        var dir = Dir("Scripts");
        File.WriteAllText(Path.Combine(dir, "t.cmd"), body);
        return new ScriptEngine(dir, new TypeAheadSession(),
                                sendCommand: _ => { }, echo: l => echoed.Add(l)) { Config = config };
    }

    private static void Run(ScriptEngine engine)
    {
        engine.TryStart("t", new List<string>());
        for (int i = 0; i < 300; i++) engine.Tick();
    }

    private static void Refresh(ScriptEngine engine, params string[] lines)
    {
        engine.OnGameEvent(new ClearStreamEvent("percWindow"));
        foreach (var l in lines) engine.OnGameEvent(new TextEvent("percWindow", l));
        engine.Extensions.DispatchPrompt();
    }

    private string EngineSeenFile(string character) => Path.Combine(Dir("Scripts"), $"spelltimer-seen-{character}.cfg");

    /// <summary>The engine's own Spell Timer, as at a login: the game names the
    /// character, and Silence was seen in an earlier session.</summary>
    private void LoginWithSilenceSeen(ScriptEngine engine)
    {
        File.WriteAllLines(EngineSeenFile("tester"), new[] { "seen {Khri Silence}" });
        engine.OnGameEvent(new AppEvent("Tester", "DR", ""));
    }

    /// <summary>The shape of a burglary script: start each khri that is down.
    /// Silence was seen before; Slight never was.</summary>
    [Fact]
    public void AScript_TakesTheBranchOfTheSpellSeenBefore_AndSkipsTheOneNeverSeen()
    {
        var echoed = new List<string>();
        var engine = NewEngine(echoed,
            "if ($SpellTimer.KhriSilence.active = 0) then echo START SILENCE\n" +
            "if ($SpellTimer.KhriSlight.active = 0) then echo START SLIGHT\n" +
            "echo done\n");
        LoginWithSilenceSeen(engine);
        Run(engine);

        Assert.Contains(echoed, l => l.Contains("START SILENCE"));
        Assert.DoesNotContain(echoed, l => l.Contains("START SLIGHT"));
        Assert.Contains(echoed, l => l.Contains("done"));
    }

    [Theory]
    [InlineData("active")]
    [InlineData("duration")]
    [InlineData("charge")]
    public void ASpellNeverSeen_StaysLiteralInAScript_AndIsNotDefined(string field)
    {
        var echoed = new List<string>();
        var engine = NewEngine(echoed,
            $"if ($SpellTimer.KhriSlight.{field} = 0) then echo DOWN\n" +
            $"if def(SpellTimer.KhriSlight.{field}) then echo DEFINED\n" +
            $"echo [$SpellTimer.KhriSlight.{field}]\n");
        Run(engine);

        Assert.DoesNotContain(echoed, l => l.Contains("DOWN"));
        Assert.DoesNotContain(echoed, l => l.Contains("DEFINED"));
        Assert.Contains(echoed, l => l.Contains($"[$SpellTimer.KhriSlight.{field}]"));
    }

    [Fact]
    public void ASpellSeenBefore_IsDefinedInAScript_AndSubstitutesInText()
    {
        var echoed = new List<string>();
        var engine = NewEngine(echoed,
            "if def(SpellTimer.KhriSilence.active) then echo DEFINED\n" +
            "echo left=$SpellTimer.KhriSilence.duration.\n" +
            "echo hasten=$SpellTimer.KhriHasten.duration.\n");
        LoginWithSilenceSeen(engine);
        Refresh(engine, "Khri Hasten  (12 roisaen)");
        Run(engine);

        Assert.Contains(echoed, l => l.Contains("DEFINED"));
        Assert.Contains(echoed, l => l.Contains("left=0."));
        Assert.Contains(echoed, l => l.Contains("hasten=12."));
    }

    /// <summary>A script, or a profile brought over from Genie 4, can still say a
    /// spell is down: a saved variable of that name is read as before. Once the
    /// timer has a value of its own for the spell, that one wins.</summary>
    [Fact]
    public void ASavedVariableOfThatName_IsRead_AndTheTimersOwnValueWinsOnceThereIsOne()
    {
        var saved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SpellTimer.SwirlingWinds.duration"] = "0",   // never seen; the script declared it
            ["SpellTimer.KhriSilence.active"]     = "1",   // a stale value from an old save
        };
        var echoed = new List<string>();
        var engine = NewEngine(echoed,
            "if ($SpellTimer.SwirlingWinds.duration = 0) then echo CAST WINDS\n" +
            "if ($SpellTimer.KhriSilence.active = 0) then echo START SILENCE\n" +
            "echo done\n");
        engine.UserVarLookup = name => saved.TryGetValue(name, out var v) ? v : null;
        LoginWithSilenceSeen(engine);
        Run(engine);

        Assert.Contains(echoed, l => l.Contains("CAST WINDS"));
        Assert.Contains(echoed, l => l.Contains("START SILENCE"));
    }

    /// <summary>The name is kept by the engine, so a timer that was off when the
    /// game gave it has it when it is switched on.</summary>
    [Fact]
    public void ATimerThatWasOffAtLogin_ReadsAndWritesTheList_OnceItIsOn()
    {
        var echoed = new List<string>();
        var engine = NewEngine(echoed, "echo done\n");
        var timer = engine.Extensions.Extensions.Single(e => e.Name == "SpellTimer");
        timer.Enabled = false;
        LoginWithSilenceSeen(engine);
        Refresh(engine, "Khri Hasten  (3 roisaen)");
        Assert.False(engine.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
        Assert.False(engine.Globals.ContainsKey("SpellTimer.KhriHasten.active"));

        timer.Enabled = true;
        Refresh(engine, "Khri Hasten  (2 roisaen)");

        Assert.Equal("0", engine.Globals["SpellTimer.KhriSilence.active"]);
        Assert.Equal(new[] { "seen {Khri Hasten}", "seen {Khri Silence}" }, Seen(EngineSeenFile("tester")));
    }

    /// <summary>Switched on after the game named another character: the table
    /// is in step at once, before the next event.</summary>
    [Fact]
    public void ATimerSwitchedOn_IsInStepAtOnce()
    {
        var echoed = new List<string>();
        var engine = NewEngine(echoed, "echo done\n");
        engine.OnGameEvent(new AppEvent("Thief", "DR", ""));
        Refresh(engine, "Khri Silence  (5 roisaen)");
        var timer = engine.Extensions.Extensions.Single(e => e.Name == "SpellTimer");

        timer.Enabled = false;
        engine.OnConnecting();
        engine.OnGameEvent(new CharacterNameEvent("Mage"));
        timer.Enabled = true;

        Assert.False(engine.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
        echoed.Clear();
        engine.Extensions.DispatchSlashCommand("/spelltimer");
        Assert.DoesNotContain(echoed, l => l.Contains("Khri Silence"));
    }

    /// <summary>The engine forgets at each connect who the game named.</summary>
    [Fact]
    public void TheEngine_ForgetsTheGamesNameAtEachConnect()
    {
        var echoed = new List<string>();
        var engine = NewEngine(echoed, "echo done\n");
        engine.OnGameEvent(new AppEvent("Thief", "DR", ""));
        Refresh(engine, "Khri Silence  (5 roisaen)");
        var thief = File.ReadAllText(EngineSeenFile("thief"));

        engine.OnConnecting();
        Refresh(engine, "Ethereal Shield  (8 roisaen)");
        Assert.Equal(thief, File.ReadAllText(EngineSeenFile("thief")));

        engine.OnGameEvent(new CharacterNameEvent("Mage"));

        Assert.Equal(thief, File.ReadAllText(EngineSeenFile("thief")));
        Assert.Equal(new[] { "seen {Ethereal Shield}" }, Seen(EngineSeenFile("mage")));
        Assert.False(engine.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
        Assert.Equal("1", engine.Globals["SpellTimer.EtherealShield.active"]);
    }

    /// <summary>The engine hands the Spell Timer the character's own folder,
    /// <c>Profiles/&lt;Char&gt;-&lt;Account&gt;/</c>, when the login has one.</summary>
    [Fact]
    public void WithAProfileFolder_TheListIsInTheCharactersFolder()
    {
        var lds = new LocalDirectoryService("GenieSpellTimerSeenTest", _root);
        lds.UseExplicitRoot(_root);
        var config = new GenieConfig(lds);
        var profileDir = config.ApplyCharacterProfile("Tester", "ACCOUNT");

        var echoed = new List<string>();
        var engine = NewEngine(echoed, "echo done\n", config);
        engine.OnGameEvent(new AppEvent("Tester", "DR", ""));
        Refresh(engine, "Khri Silence  (5 roisaen)");

        Assert.NotEqual(config.ConfigDir, profileDir);
        Assert.Equal(new[] { "seen {Khri Silence}" }, Seen(Path.Combine(profileDir, "spelltimer-seen-tester.cfg")));
        Assert.False(File.Exists(Path.Combine(config.ConfigDir, "spelltimer-seen-tester.cfg")));
    }

    // ── a real core, connected twice ────────────────────────────────────────────

    private static int FreeTcpPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static async Task WaitFor(Func<bool> done, int ms = 30000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(ms);
        while (!done() && DateTime.UtcNow < deadline) await Task.Delay(15);
    }

    private static string? Find(string root, string name)
        => Directory.EnumerateFiles(root, name, SearchOption.AllDirectories).FirstOrDefault();

    /// <summary>One window, two connections that ask for the same thing and reach
    /// two characters, as a profile through Lich can. On the second the game
    /// sends Active Spells before it names the character. Nothing of it may be
    /// written under the first connection's name.</summary>
    [Fact]
    public async Task ASecondConnect_ThatReachesAnotherCharacter_KeepsTheTwoListsApart()
    {
        var dir = Dir("core");
        const string Prompt = "<prompt time=\"1796054505\">&gt;</prompt>\n";
        var first = Path.Combine(dir, "first.xml");
        File.WriteAllText(first,
            "<settingsInfo/>\n<app char=\"Thief\" game=\"DR\" title=\"[DR: Thief] test\"/>\n" + Prompt +
            "<clearStream id=\"percWindow\"/>\n<pushStream id=\"percWindow\"/>Khri Silence  (5 roisaen)\n<popStream/>" + Prompt);
        var second = Path.Combine(dir, "second.xml");
        File.WriteAllText(second,
            "<settingsInfo/>\n" + Prompt +
            "<clearStream id=\"percWindow\"/>\n<pushStream id=\"percWindow\"/>Ethereal Shield  (8 roisaen)\n<popStream/>" + Prompt +
            "<app char=\"Mage\" game=\"DR\" title=\"[DR: Mage] test\"/>\n" + Prompt);

        await using var core = new GenieCore(dataDirectoryOverride: dir, gameThreadOverride: false);

        var port = FreeTcpPort();
        await using (var server = new DevReplayServer(first, port: port, speed: 0.0, hangAfterStream: true))
        {
            server.Start();
            await core.ConnectAsync(new ConnectionConfig
                { Mode = ConnectionMode.DevReplay, LichHeadlessHost = "127.0.0.1", LichHeadlessPort = port });
            await WaitFor(() => Find(dir, "spelltimer-seen-thief.cfg") is not null);
        }
        var thiefFile = Find(dir, "spelltimer-seen-thief.cfg");
        Assert.NotNull(thiefFile);
        var thief = File.ReadAllText(thiefFile!);
        Assert.Equal(new[] { "seen {Khri Silence}" }, Seen(thiefFile!));

        port = FreeTcpPort();
        await using (var server = new DevReplayServer(second, port: port, speed: 0.0, hangAfterStream: true))
        {
            server.Start();
            // The same thing asked for again: no character switch, as the window decides it.
            await core.ConnectAsync(new ConnectionConfig
                { Mode = ConnectionMode.DevReplay, LichHeadlessHost = "127.0.0.1", LichHeadlessPort = port },
                clearPerCharacter: false);
            await WaitFor(() => Find(dir, "spelltimer-seen-mage.cfg") is not null);
        }

        var mageFile = Find(dir, "spelltimer-seen-mage.cfg");
        Assert.NotNull(mageFile);
        Assert.Equal(new[] { "seen {Ethereal Shield}" }, Seen(mageFile!));
        Assert.Equal(thief, File.ReadAllText(thiefFile!));
        Assert.False(core.Scripts.Globals.ContainsKey("SpellTimer.KhriSilence.active"));
        Assert.Equal("1", core.Scripts.Globals["SpellTimer.EtherealShield.active"]);
    }

    /// <summary>A core that is disposed lets the Spell Timer write what it could
    /// not write, also inside the wait that follows a failed write.</summary>
    [Fact]
    public async Task ACoreThatIsDisposed_WritesWhatCouldNotBeWritten()
    {
        var dir = Dir("core");
        var core = new GenieCore(dataDirectoryOverride: dir, gameThreadOverride: false);
        core.Scripts.OnGameEvent(new AppEvent("Tester", "DR", ""));
        Refresh(core.Scripts, "Khri Silence  (5 roisaen)");
        var file = Find(dir, "spelltimer-seen-tester.cfg");
        Assert.NotNull(file);

        // The next write fails, and the list is left alone for 30 seconds.
        var temp = SpellTimerExtension.SeenTempFile(file!);
        Directory.CreateDirectory(temp);
        Refresh(core.Scripts, "Khri Silence  (4 roisaen)", "Khri Hasten  (3 roisaen)");
        Directory.Delete(temp);
        Refresh(core.Scripts, "Khri Silence  (3 roisaen)", "Khri Hasten  (2 roisaen)");
        Assert.Equal(new[] { "seen {Khri Silence}" }, Seen(file!));

        await core.DisposeAsync();

        Assert.Equal(new[] { "seen {Khri Hasten}", "seen {Khri Silence}" }, Seen(file!));
    }

    // ── what must not change ────────────────────────────────────────────────────

    [Theory]
    [InlineData("$SpellTimer.KhriSilence.remaining")]   // not a Spell Timer field
    [InlineData("$SpellTimer.KhriSilence")]             // no field
    [InlineData("$SpellTimer.duration")]                // no spell
    [InlineData("$Skill.Evasion.duration")]             // another family
    [InlineData("$SpellTimer.KhriSlight.durationleft")] // a longer name of a spell never seen
    public void OtherUndefinedNames_StayLiteral(string name)
    {
        var echoed = new List<string>();
        var engine = NewEngine(echoed, $"echo [{name}]\n");
        LoginWithSilenceSeen(engine);
        Run(engine);

        Assert.Contains(echoed, l => l.Contains($"[{name}]"));
    }
}
