using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reactive;
using System.Reactive.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.Highlighting;
using Genie.App.ViewModels;
using Genie.Core;
using Genie.Core.Aliases;
using Genie.Core.Classes;
using Genie.Core.Connection;
using Genie.Core.Gags;
using Genie.Core.Highlights;
using Genie.Core.Macros;
using Genie.Core.Persistence;
using Genie.Core.Presets;
using Genie.Core.Substitutes;
using Genie.Core.Triggers;
using Genie.Core.Variables;
using Genie.Plugins;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>The plugin these tests put in a Plugins folder: this test assembly
/// itself, copied there as a plugin file.</summary>
public sealed class StartProbePlugin : IGeniePlugin
{
    public const string ProbeId = "test.start-probe";
    public string Id => ProbeId;
    public string Name => "Start probe";
    public string Version => "1.0.0";
    public string Author => "test";
    public string Description => "Does nothing.";
    public string MinHostVersion => "5.0.0";
    public bool Enabled { get; set; } = true;
    public void Initialize(IPluginHost host) { }
    public void Shutdown() { }
    public string? OnGameText(string text, string stream) => text;
    public string? OnInput(string input) => input;
    public void OnXml(string xml) { }
    public void OnCommandSent(string command) { }
    public void OnPrompt() { }
    public void OnVariableChanged(string name, string value) { }
}

/// <summary>
/// Plugins load when Genie starts, as in Genie 4.
///
/// <para>Genie 4 loaded its plugins in <c>FormMain_Load</c>, after the config
/// files and before any connection. Here they load with the core, which was
/// built at the first connect or the first typed command, so a Genie that was
/// started and left alone had none. Now a start that connects to nothing
/// builds the core at once, when there is a plugin to load and no saved
/// profile names a data folder of its own. It reads the shared rules and
/// writes no file; the macro defaults a first rule load writes are left for
/// the first typed command, where they were written before.</para>
/// </summary>
public class PluginsAtStartHeadlessTests : IDisposable
{
    private readonly string _dir;

    // A connect sets these two statics from the settings it loaded. Each test
    // puts them back, so a setting read here cannot reach a later test class.
    private readonly bool _linksEnabled = DefaultHighlights.LinksEnabled;
    private readonly bool _monsterBoldEnabled = DefaultHighlights.MonsterBoldEnabled;

    public PluginsAtStartHeadlessTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_pluginsatstart_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        DefaultHighlights.LinksEnabled = _linksEnabled;
        DefaultHighlights.MonsterBoldEnabled = _monsterBoldEnabled;
        try { Directory.Delete(_dir, true); } catch { }
    }

    private string Data(string name) => Path.Combine(_dir, name);

    private static void PutPlugin(string dataDir)
    {
        var plugins = Path.Combine(dataDir, "Plugins");
        Directory.CreateDirectory(plugins);
        var self = typeof(StartProbePlugin).Assembly.Location;
        File.Copy(self, Path.Combine(plugins, Path.GetFileName(self)), overwrite: true);
    }

    private static bool ProbeLoaded(MainWindowViewModel vm)
        => vm.Core is { } core && core.Plugins.Plugins.Any(p => p.Id == StartProbePlugin.ProbeId);

    private static void Start(MainWindowViewModel vm)
    {
        _ = vm.RunStartupConnectAsync();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Type(MainWindowViewModel vm, string line)
    {
        vm.Command.CommandText = line;
        vm.Command.SubmitCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();
    }

    private static void PumpUntil(Func<bool> done, string what, int seconds = 20)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (!done() && DateTime.UtcNow < end)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(20);
        }
        Dispatcher.UIThread.RunJobs();
        Assert.True(done(), "timed out waiting for: " + what);
    }

    private static string[] FilesUnder(string dir)
        => Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(dir, f) + " " + Convert.ToHexString(
                    System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))[..12])
                .OrderBy(s => s, StringComparer.Ordinal).ToArray()
            : Array.Empty<string>();

    private static async Task Close(MainWindowViewModel vm)
    {
        try { if (vm.Core is { } core) await core.DisposeAsync(); } catch { }
    }

    // ── when the core is built ──────────────────────────────────────────────

    [AvaloniaFact]
    public async Task A_plugin_is_loaded_at_start_with_nothing_typed()
    {
        var data = Data("data");
        PutPlugin(data);
        var config = Path.Combine(data, "Config");
        Directory.CreateDirectory(config);
        var vars = new VariableStore();
        vars.Set("startvar", "from the shared file");
        new PersistenceService().SaveVariables(Path.Combine(config, "variables.json"), vars);

        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: data);
        Assert.Null(vm.Core);

        Start(vm);

        Assert.True(ProbeLoaded(vm), "the plugin in the Plugins folder was not loaded at start");
        // the shared config is in place for it, as Genie 4's was before its plugins loaded
        Assert.Equal("from the shared file", vm.Core!.Variables.Store.Get("startvar"));
        await Close(vm);
    }

    [AvaloniaFact]
    public void With_no_plugin_the_start_is_as_before()
    {
        var data = Data("data");
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: data);
        var before = FilesUnder(data);

        Start(vm);

        Assert.Null(vm.Core);
        Assert.False(Directory.Exists(Path.Combine(data, "Plugins")), "a Plugins folder was created at start");
        Assert.Equal(before, FilesUnder(data));
    }

    [AvaloniaFact]
    public void An_empty_Plugins_folder_counts_as_no_plugin()
    {
        var data = Data("data");
        Directory.CreateDirectory(Path.Combine(data, "Plugins"));
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: data);

        Start(vm);

        Assert.Null(vm.Core);
    }

    [AvaloniaFact]
    public void A_profile_with_a_data_folder_of_its_own_makes_it_wait_and_say_why()
    {
        var data = Data("data");
        PutPlugin(data);
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: data);
        vm.Profiles.Add("PlainDR", "h", 1, "acct", "pw", characterName: "Plain");
        var own = vm.Profiles.Add("AwayDR", "h", 1, "acct", "pw", characterName: "Away");
        own.DataDirectory = Data("elsewhere");

        Start(vm);

        Assert.Null(vm.Core);
        var last = vm.GameText.Lines.Last().Text;
        Assert.Contains("[plugin] not loaded yet", last);
        Assert.Contains("'AwayDR'", last);

        // and the first typed command loads it, as before
        Type(vm, "#echo hello");
        Assert.True(ProbeLoaded(vm));
    }

    [AvaloniaFact]
    public void A_profile_with_its_own_folder_and_no_plugin_says_nothing()
    {
        var data = Data("data");
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: data);
        vm.Profiles.Add("AwayDR", "h", 1, "acct", "pw", characterName: "Away").DataDirectory = Data("elsewhere");
        var lines = vm.GameText.Lines.Count;

        Start(vm);

        Assert.Null(vm.Core);
        Assert.Equal(lines, vm.GameText.Lines.Count);
    }

    // ── starting writes no file ─────────────────────────────────────────────

    [AvaloniaFact]
    public async Task Starting_writes_no_file_and_the_first_typed_command_writes_what_it_always_did()
    {
        // As it was: no plugin, so the core is built by the first typed command,
        // which also writes the default movement macros to the shared macro file.
        var plain = Data("plain");
        var vmPlain = new MainWindowViewModel(startup: null, dataDirectoryOverride: plain);
        Start(vmPlain);
        Type(vmPlain, "#echo hello");
        var plainMacros = Path.Combine(plain, "Config", "macros.json");
        Assert.True(File.Exists(plainMacros), "expected the first typed command to seed the macro file");

        // With a plugin the core is built at start: no file may appear or change.
        var data = Data("data");
        PutPlugin(data);
        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: data);
        var before = FilesUnder(data);

        Start(vm);

        Assert.True(ProbeLoaded(vm));
        Assert.Equal(before, FilesUnder(data));
        Assert.Empty(vm.Core!.Macros.Rules);

        // The first typed command then does what it did before, to the same result.
        Type(vm, "#echo hello");
        var macros = Path.Combine(data, "Config", "macros.json");
        Assert.True(File.Exists(macros), "the first typed command no longer seeds the macro file");
        Assert.Equal(File.ReadAllText(plainMacros), File.ReadAllText(macros));
        Assert.Equal(vmPlain.Core!.Macros.Rules.Select(m => m.Key + "=" + m.Action),
                     vm.Core.Macros.Rules.Select(m => m.Key + "=" + m.Action));
        await Close(vm);
        await Close(vmPlain);
    }

    // ── a connect after the start build ─────────────────────────────────────

    /// <summary>Accepts connections and answers every line with a prompt.</summary>
    private sealed class FakeGame : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        public int Port { get; }

        public FakeGame()
        {
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(AcceptAsync);
        }

        private static string Prompt()
            => $"<prompt time=\"{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}\">&gt;</prompt>\n";

        private async Task AcceptAsync()
        {
            try
            {
                while (true)
                {
                    var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                    _ = Task.Run(() => ServeAsync(client));
                }
            }
            catch { }
        }

        private async Task ServeAsync(TcpClient client)
        {
            try
            {
                using (client)
                {
                    await using var stream = client.GetStream();
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    async Task Say(string text) => await stream.WriteAsync(Encoding.UTF8.GetBytes(text), _stop.Token);
                    await Say("<settingsInfo/>\n" + Prompt());
                    while (await reader.ReadLineAsync(_stop.Token) is { } line)
                        if (line.Trim().Length > 0) await Say("Okay.\n" + Prompt());
                }
            }
            catch { }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
        }
    }

    /// <summary>One rule set on disk: a few rules of every kind, each carrying
    /// <paramref name="who"/> so the layer it came from shows.</summary>
    private static void WriteRules(string dir, string who, string[] triggers, string[] aliases, string[] highlights,
                                   string[] substitutes, string[] gags, string[] macros,
                                   (string, bool)[] classes, (string, string)[] variables)
    {
        Directory.CreateDirectory(dir);
        var p = new PersistenceService();
        var t = new TriggerEngineFinal();
        foreach (var x in triggers) t.AddTrigger(x, $"#echo {who} {x}");
        p.SaveTriggers(Path.Combine(dir, "triggers.json"), t.Triggers);
        var a = new AliasEngine();
        foreach (var x in aliases) a.AddAlias(x, $"{who} {x}");
        p.SaveAliases(Path.Combine(dir, "aliases.json"), a.Aliases);
        var h = new HighlightEngine();
        foreach (var x in highlights) h.AddRule(x, who == "shared" ? "Yellow" : "Blue");
        p.SaveHighlights(Path.Combine(dir, "highlights.json"), h.Rules);
        var s = new SubstituteEngine();
        foreach (var x in substitutes) s.AddRule(x, $"{who} {x}");
        p.SaveSubstitutes(Path.Combine(dir, "substitutes.json"), s.Rules);
        var g = new GagEngine();
        foreach (var x in gags) g.AddRule(x);
        p.SaveGags(Path.Combine(dir, "gags.json"), g.Rules);
        var m = new MacroEngine();
        foreach (var x in macros) m.Add(x, $"{who} {x}");
        p.SaveMacros(Path.Combine(dir, "macros.json"), m.Rules);
        var c = new ClassEngine();
        foreach (var (name, on) in classes) c.Set(name, on);
        p.SaveClasses(Path.Combine(dir, "classes.json"), c);
        var v = new VariableStore();
        foreach (var (name, value) in variables) v.Set(name, value);
        p.SaveVariables(Path.Combine(dir, "variables.json"), v);
    }

    private static readonly string[] TestVariables = { "sharedonly", "both", "characteronly" };

    /// <summary>Every rule engine's contents, in engine order where order decides
    /// which rule wins.</summary>
    private static string Rules(GenieCore c) => string.Join("\n", new[]
    {
        "triggers:    " + string.Join(" | ", c.Triggers.Triggers.Select(r => $"{r.Pattern} => {r.Action} ({r.Scope})")),
        "aliases:     " + string.Join(" | ", c.Aliases.Aliases.Select(r => $"{r.Name} => {r.Expansion} ({r.Scope})")),
        "highlights:  " + string.Join(" | ", c.Highlights.Rules.Select(r => $"{r.Pattern} {r.ForegroundColor} ({r.Scope})")),
        "substitutes: " + string.Join(" | ", c.Substitutes.Rules.Select(r => $"{r.Pattern} => {r.Replacement} ({r.Scope})")),
        "gags:        " + string.Join(" | ", c.Gags.Rules.Select(r => $"{r.Pattern} ({r.Scope})")),
        "macros:      " + string.Join(" | ", c.Macros.Rules.OrderBy(r => r.Key, StringComparer.Ordinal)
                                               .Select(r => $"{r.Key} => {r.Action} ({r.Scope})")),
        "classes:     " + string.Join(" | ", c.Classes.GetAll().OrderBy(kv => kv.Key, StringComparer.Ordinal)
                                               .Select(kv => $"{kv.Key}={kv.Value}")),
        "variables:   " + string.Join(" | ", TestVariables.Select(n => $"{n}={c.Variables.Store.Get(n)}")),
    });

    private static void CopyTree(string from, string to)
    {
        foreach (var dir in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, dir)));
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)), overwrite: true);
    }

    [AvaloniaFact]
    public async Task Connecting_after_the_start_build_gives_the_rules_that_connecting_first_gives()
    {
        using var game = new FakeGame();

        // One data folder with shared rules, a profile, and that profile's own
        // rules: some shadow a shared rule, some are new. Then two copies of it.
        var template = Data("template");
        PutPlugin(template);
        var setup = new MainWindowViewModel(startup: null, dataDirectoryOverride: template);
        var profile = setup.Profiles.Add("TesterDR", "127.0.0.1", game.Port, "acct", "",
                                         characterName: "Tester", mode: ConnectionMode.LichHeadless);
        Assert.True(setup.Profiles.Save(Path.Combine(template, "Config", "profiles.json")));
        WriteRules(Path.Combine(template, "Config"), "shared",
            triggers:    new[] { "alpha", "beta", "gamma" },
            aliases:     new[] { "sa", "both" },
            highlights:  new[] { "gold", "both words" },
            substitutes: new[] { "foo", "bar" },
            gags:        new[] { "shared spam", "both spam" },
            macros:      new[] { "F1", "F2" },
            classes:     new[] { ("combat", true), ("both", true) },
            variables:   new[] { ("sharedonly", "shared"), ("both", "shared") });
        WriteRules(setup.GetProfileConfigDir(profile), "character",
            triggers:    new[] { "beta", "delta" },
            aliases:     new[] { "both", "ca" },
            highlights:  new[] { "both words", "green" },
            substitutes: new[] { "bar", "baz" },
            gags:        new[] { "both spam", "character spam" },
            macros:      new[] { "F2", "F3" },
            classes:     new[] { ("both", false), ("characterclass", true) },
            variables:   new[] { ("both", "character"), ("characteronly", "character") });
        var first = Data("connect-first");
        var later = Data("start-then-connect");
        CopyTree(template, first);
        CopyTree(template, later);

        // Connecting first: started with --profile, the core is built by the connect.
        var vmFirst = new MainWindowViewModel(StartupOptions.Parse(new[] { "--profile=TesterDR" }),
                                              dataDirectoryOverride: first);
        Start(vmFirst);
        PumpUntil(() => vmFirst.IsConnected, "the connect at start");

        // The new order: built at start with only the shared rules, then a
        // connect from the Connect dialog.
        var vmLater = new MainWindowViewModel(startup: null, dataDirectoryOverride: later);
        Start(vmLater);
        Assert.True(ProbeLoaded(vmLater));
        Assert.Contains("alpha => #echo shared alpha", Rules(vmLater.Core!));
        Assert.DoesNotContain("(Character)", Rules(vmLater.Core!));

        var picked = vmLater.Profiles.Profiles.Single(p => p.Name == "TesterDR");
        var cfg = new ConnectionConfig
        {
            Mode          = ConnectionMode.LichHeadless,
            LichHeadlessHost = "127.0.0.1",
            LichHeadlessPort = game.Port,
            CharacterName = picked.CharacterName,
            GameCode      = "DR",
            FrontEndId    = picked.FrontEndId,
        };
        vmLater.ShowConnectDialog.RegisterHandler(ctx => ctx.SetOutput(new ConnectResult(cfg, picked)));
        vmLater.ConnectCommand.Execute().Subscribe();
        PumpUntil(() => vmLater.IsConnected, "the connect from the dialog");

        var expected = Rules(vmFirst.Core!);
        // the fixture did what it was written to do: a character rule shadows the
        // shared one of the same key and sorts before the shared rules
        Assert.Contains("triggers:    beta => #echo character beta (Character) | delta => #echo character delta (Character) | "
                      + "alpha => #echo shared alpha (Global) | gamma => #echo shared gamma (Global)", expected);
        Assert.Contains("both=character", expected);

        Assert.Equal(expected, Rules(vmLater.Core!));
        Assert.Equal(FilesUnder(Path.Combine(first, "Config")), FilesUnder(Path.Combine(later, "Config")));
        Assert.Equal(FilesUnder(vmFirst.GetProfileConfigDir(vmFirst.ConnectedProfile)),
                     FilesUnder(vmLater.GetProfileConfigDir(vmLater.ConnectedProfile)));

        await Close(vmFirst);
        await Close(vmLater);
    }

    /// <summary>The probe plugin and a saved profile, TesterDR, on <paramref name="game"/>.
    /// Returns the profile's own config folder.</summary>
    private static string ProfileOnFakeGame(string data, FakeGame game)
    {
        PutPlugin(data);
        var setup = new MainWindowViewModel(startup: null, dataDirectoryOverride: data);
        var profile = setup.Profiles.Add("TesterDR", "127.0.0.1", game.Port, "acct", "",
                                         characterName: "Tester", mode: ConnectionMode.LichHeadless);
        Assert.True(setup.Profiles.Save(Path.Combine(data, "Config", "profiles.json")));
        return setup.GetProfileConfigDir(profile);
    }

    /// <summary>Edit ▸ Configuration: the view model the dialog is opened with.</summary>
    private static ConfigurationViewModel OpenConfiguration(MainWindowViewModel vm)
    {
        ConfigurationViewModel? opened = null;
        using var handler = vm.ShowConfigurationDialog.RegisterHandler(ctx => { opened = ctx.Input; ctx.SetOutput(Unit.Default); });
        vm.ConfigurationCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();
        return opened!;
    }

    private static void ConnectFromDialog(MainWindowViewModel vm, FakeGame game)
    {
        var picked = vm.Profiles.Profiles.Single(x => x.Name == "TesterDR");
        var cfg = new ConnectionConfig
        {
            Mode          = ConnectionMode.LichHeadless,
            LichHeadlessHost = "127.0.0.1",
            LichHeadlessPort = game.Port,
            CharacterName = picked.CharacterName,
            GameCode      = "DR",
            FrontEndId    = picked.FrontEndId,
        };
        using var handler = vm.ShowConnectDialog.RegisterHandler(ctx => ctx.SetOutput(new ConnectResult(cfg, picked)));
        vm.ConnectCommand.Execute().Subscribe();
        PumpUntil(() => vm.IsConnected, "the connect from the dialog");
    }

    [AvaloniaFact]
    public async Task A_shared_name_removed_in_a_draft_before_the_first_connect_does_not_come_back()
    {
        using var game = new FakeGame();
        var data = Data("data");
        var own = ProfileOnFakeGame(data, game);
        var p = new PersistenceService();
        var shared = Path.Combine(data, "Config", "names.json");
        p.SaveNames(shared, new[] { new NameRule("Xander", "Red"), new NameRule("Yara", "Blue") });
        p.SaveNames(Path.Combine(own, "names.json"), new[] { new NameRule("Zed", "Purple") });
        p.SavePresets(Path.Combine(own, "presets.json"), new[] { new PresetRule { Id = "speech", ForegroundColor = "Green" } });
        string[] SharedNames() => p.LoadNames(shared).Select(n => n.Name).OrderBy(n => n).ToArray();

        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: data);
        Start(vm);
        var core = vm.Core!;
        Assert.NotNull(core.NameHighlights.Get("Xander"));   // the shared names are live before any connect
        Type(vm, "#names add Typed Green");                  // and one added by command, not saved

        var draft = OpenConfiguration(vm);
        Assert.NotSame(core.NameHighlights, draft.NameHighlightEngine);
        // what the Names tab does on "Remove for all characters"
        draft.ScopeContextFor("names.json").NoteGlobalDelete!("Xander");
        draft.NameHighlightEngine!.Remove("Xander");
        draft.OnNamesChanged();
        Assert.Equal(new[] { "Yara" }, SharedNames());

        ConnectFromDialog(vm, game);

        var live = core.NameHighlights;
        Assert.Null(live.Get("Xander"));
        Assert.Null(live.Match("Xander waves."));
        Assert.Equal(RuleScope.Global, live.Get("Yara")?.Scope);
        Assert.Equal("Green", live.Get("Typed")?.ForegroundColor);
        // the character's own names and colours load over the shared ones
        Assert.Equal(RuleScope.Character, live.Get("Zed")?.Scope);
        Assert.Equal("Green", core.Presets.GetForeground("speech"));
        Assert.Equal(RuleScope.Character, core.Presets.Get("speech")?.Scope);

        // the next save from the Names tab, now live
        var tab = OpenConfiguration(vm);
        Assert.Same(live, tab.NameHighlightEngine);
        tab.OnNamesChanged();
        Assert.Equal(new[] { "Yara" }, SharedNames());

        await Close(vm);
    }

    [AvaloniaFact]
    public async Task A_shared_names_file_that_cannot_be_read_at_the_first_connect_leaves_the_shared_names()
    {
        using var game = new FakeGame();
        var data = Data("data");
        var own = ProfileOnFakeGame(data, game);
        var p = new PersistenceService();
        var shared = Path.Combine(data, "Config", "names.json");
        p.SaveNames(shared, new[] { new NameRule("Xander", "Red"), new NameRule("Yara", "Blue") });
        p.SaveNames(Path.Combine(own, "names.json"), new[] { new NameRule("Zed", "Purple") });

        var vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: data);
        Start(vm);
        var core = vm.Core!;
        File.WriteAllText(shared, "[{\"Name\": \"Xander\", ");   // half written by another window
        ConnectFromDialog(vm, game);

        Assert.Equal(RuleScope.Global, core.NameHighlights.Get("Xander")?.Scope);
        Assert.Equal(RuleScope.Global, core.NameHighlights.Get("Yara")?.Scope);
        Assert.Equal(RuleScope.Character, core.NameHighlights.Get("Zed")?.Scope);

        // the next save from the Names tab writes them to the shared file again
        OpenConfiguration(vm).OnNamesChanged();
        Assert.Equal(new[] { "Xander", "Yara" }, p.LoadNames(shared).Select(n => n.Name).OrderBy(n => n));

        await Close(vm);
    }
}
