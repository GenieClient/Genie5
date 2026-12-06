using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.ViewModels;
using Genie.Core;
using Genie.Core.Mapper;
using Genie.Core.Scripting;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// #516: a <c>#goto</c> to a room in another map ended, with the arrival line,
/// in the first room on the way whose number was the destination's number.
/// Node numbers are local to a map: here the Wharf is room 42 of Test Pier and
/// the Lighthouse room 42 of Test Island, and both maps have a room 1. Driven
/// over real map files and a ZoneConnections.xml through the production
/// MapperViewModel, with a script that waits for the walk's result.
/// </summary>
public class MapperGotoAcrossMapsHeadlessTests : IAsyncLifetime
{
    private const string Pier   = "Map901_Test_Pier";
    private const string Island = "Map902_Test_Island";

    private readonly List<string> _sent = new();
    private string          _dir   = "";
    private string          _maps  = "";
    private GenieCore       _core  = null!;
    private MapperViewModel _vm    = null!;
    private FakeGameState   _state = null!;

    private sealed class FakeGameState : IMapperGameState
    {
        public string RoomTitle { get; set; } = "";
        public string RoomDescription { get; set; } = "";
        public IReadOnlyCollection<string> Exits { get; set; } = Array.Empty<string>();
        public string ServerRoomId { get; set; } = "";
        public event Action? StateChanged;
        public void Fire() => StateChanged?.Invoke();
    }

    public Task InitializeAsync()
    {
        _dir  = Path.Combine(Path.GetTempPath(), "genie_gotomaps_" + Guid.NewGuid().ToString("N"));
        _maps = Path.Combine(_dir, "Maps");
        Directory.CreateDirectory(_maps);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (_core is not null) await _core.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    /// <summary>Two maps of two rooms and a ferry between them. The Wharf is
    /// always room 42 of Test Pier and the Road room 1.</summary>
    /// <param name="lighthouse">The Lighthouse's number in Test Island.</param>
    /// <param name="landing">The Landing's number in Test Island.</param>
    /// <param name="islandServerIds">Whether Test Island's rooms carry a server id.</param>
    /// <param name="ferryTo">Where the ferry from the Wharf lands; the Landing when null.</param>
    /// <param name="roadCopyOnIsland">Test Island also holds a copy of the Road, as room 7.</param>
    private void WriteMaps(int lighthouse, int landing = 1, bool islandServerIds = true,
                           int? ferryTo = null, bool roadCopyOnIsland = false)
    {
        string Id(string serverId) => islandServerIds ? $" server_id=\"{serverId}\"" : "";

        File.WriteAllText(Path.Combine(_maps, Pier + ".xml"),
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<zone name=\"Test Pier\" id=\"901\">\n" +
            "  <node id=\"1\" name=\"Test Pier, Road\" server_id=\"9010001\">\n" +
            "    <position x=\"0\" y=\"0\" z=\"0\" />\n" +
            "    <arc exit=\"east\" move=\"east\" destination=\"42\" />\n" +
            "  </node>\n" +
            "  <node id=\"42\" name=\"Test Pier, Wharf\" server_id=\"9010042\">\n" +
            "    <position x=\"20\" y=\"0\" z=\"0\" />\n" +
            "    <arc exit=\"west\" move=\"west\" destination=\"1\" />\n" +
            "  </node>\n" +
            "</zone>\n");

        File.WriteAllText(Path.Combine(_maps, Island + ".xml"),
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<zone name=\"Test Island\" id=\"902\">\n" +
            $"  <node id=\"{landing}\" name=\"Test Island, Landing\"{Id("9020001")}>\n" +
            "    <position x=\"0\" y=\"0\" z=\"0\" />\n" +
            $"    <arc exit=\"north\" move=\"north\" destination=\"{lighthouse}\" />\n" +
            "  </node>\n" +
            $"  <node id=\"{lighthouse}\" name=\"Test Island, Lighthouse\"{Id("9020042")}>\n" +
            "    <position x=\"0\" y=\"-20\" z=\"0\" />\n" +
            $"    <arc exit=\"south\" move=\"south\" destination=\"{landing}\" />\n" +
            "  </node>\n" +
            (roadCopyOnIsland
                ? "  <node id=\"7\" name=\"Test Pier, Road\">\n" +
                  "    <position x=\"40\" y=\"0\" z=\"0\" />\n" +
                  "    <arc exit=\"east\" />\n" +
                  "  </node>\n"
                : "") +
            "</zone>\n");

        File.WriteAllText(Path.Combine(_maps, "ZoneConnections.xml"),
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<connections>\n" +
            $"  <connection id=\"test-ferry-out\" from-zone=\"{Pier}\" from-room=\"42\" " +
            $"to-zone=\"{Island}\" to-room=\"{ferryTo ?? landing}\" verb=\"go ferry\" transit-type=\"boat\" />\n" +
            $"  <connection id=\"test-ferry-back\" from-zone=\"{Island}\" from-room=\"{landing}\" " +
            $"to-zone=\"{Pier}\" to-room=\"42\" verb=\"go ferry\" transit-type=\"boat\" />\n" +
            "</connections>\n");
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    private void PumpScripts()
    {
        for (int i = 0; i < 50; i++) { Pump(); _core.Scripts.Tick(); }
    }

    /// <summary>The room-to-zone index is built off the UI thread; wait for it.</summary>
    private void WaitForZoneIndex()
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!_vm.ZoneIndexTask.IsCompleted && DateTime.UtcNow < deadline)
        {
            Pump();
            Thread.Sleep(10);
        }
        Pump();
        Assert.True(_vm.ZoneIndexTask.IsCompletedSuccessfully, "zone index did not build");
    }

    /// <summary>Standing in Test Pier, Road with its map loaded. A script's
    /// <c>#goto</c> reaches the mapper as the main window routes it, and every
    /// command the walker sends is kept in <see cref="_sent"/>.</summary>
    private void OnTheRoad()
    {
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        _vm   = new MapperViewModel();
        _vm.Attach(_core);
        _vm.MapsDirectory = _maps;
        _vm.OnMapsDirectoryChanged();
        WaitForZoneIndex();

        _state = new FakeGameState
        {
            RoomTitle = "Test Pier, Road", Exits = new[] { "east" }, ServerRoomId = "9010001",
        };
        _core.AutoMapper.Attach(_state);
        _vm.SelectedZoneFile = Pier;
        Pump();
        Assert.Equal(1, _core.AutoMapper.CurrentNode?.Id);

        _core.MapperGotoRequested += args => Dispatcher.UIThread.Post(() => _vm.GotoByName(args));
        _core.ClassifiedEchoLine  += (text, kind) => { if (kind == EchoKind.Command) _sent.Add(text); };
    }

    /// <summary>A script that sends <c>#goto</c> for <paramref name="target"/>
    /// and waits for the result, as travel scripts do. With no target it only
    /// waits (the walk is started by a click).</summary>
    private ScriptInstance Goto(string? target)
    {
        _core.Scripts.StopAll();
        PumpScripts();
        var scripts = _core.Config.ScriptDir;
        Directory.CreateDirectory(scripts);
        File.WriteAllText(Path.Combine(scripts, "mover.cmd"),
            "matchre ARRIVED ^YOU HAVE ARRIVED(?:\\!)?\n" +
            "matchre FAILED ^AUTOMAPPER MOVEMENT FAILED|^DESTINATION NOT FOUND\n" +
            (target is null ? "" : $"put #goto {target}\n") +
            "matchwait 30\n" +
            "var result timeout\n" +
            "goto HOLD\n" +
            "FAILED:\n" +
            "var result failed\n" +
            "goto HOLD\n" +
            "ARRIVED:\n" +
            "var result arrived in $zoneid\n" +
            "HOLD:\n" +
            "pause 60\n");
        Assert.True(_core.Scripts.TryStart("mover", Array.Empty<string>()));
        PumpScripts();
        var mover = Assert.Single(_core.Scripts.Instances, i => i.Name == "mover");
        Assert.True(mover.InMatchWait);
        return mover;
    }

    private static string? Result(ScriptInstance mover) =>
        mover.Vars.TryGetValue("result", out var r) ? r : null;

    /// <summary>The game shows this room.</summary>
    private void Enter(string title, string exit, string serverId)
    {
        _state.RoomTitle    = title;
        _state.Exits        = new[] { exit };
        _state.ServerRoomId = serverId;
        _state.Fire();
        PumpScripts();
    }

    [AvaloniaFact]
    public void A_room_on_the_way_with_the_destinations_number_does_not_end_the_walk()
    {
        WriteMaps(lighthouse: 42);
        OnTheRoad();
        var mover = Goto("Test Island, Lighthouse");
        Assert.Equal(new[] { "east" }, _sent);

        // The Wharf: room 42 of Test Pier, one move into a walk of three.
        Enter("Test Pier, Wharf", "west", "9010042");
        Assert.True(mover.InMatchWait, "the script was told: " + Result(mover));
        Assert.Equal(new[] { "east", "go ferry" }, _sent);

        // Over the water: the mapper loads Test Island by itself.
        Enter("Test Island, Landing", "north", "9020001");
        Assert.Equal(Island, _vm.SelectedZoneFile);
        Assert.True(mover.InMatchWait, "the script was told: " + Result(mover));
        Assert.Equal(new[] { "east", "go ferry", "north" }, _sent);

        // The Lighthouse: room 42 of Test Island, the destination.
        Enter("Test Island, Lighthouse", "south", "9020042");
        Assert.Equal("arrived in 902", Result(mover));
        Assert.Null(_vm.AutoWalk!.Current);

        // And back: the Landing is room 1 of Test Island, the Road room 1 of Test Pier.
        _sent.Clear();
        mover = Goto("Test Pier, Road");
        Enter("Test Island, Landing", "north", "9020001");
        Assert.True(mover.InMatchWait, "the script was told: " + Result(mover));
        Enter("Test Pier, Wharf", "west", "9010042");
        Assert.True(mover.InMatchWait, "the script was told: " + Result(mover));
        Enter("Test Pier, Road", "east", "9010001");
        Assert.Equal(new[] { "south", "go ferry", "west" }, _sent);
        Assert.Equal("arrived in 901", Result(mover));
    }

    /// <summary>The other way such a walk starts: the map of Test Island is on
    /// show and its Lighthouse is clicked while the character stands on the Road.</summary>
    [AvaloniaFact]
    public void A_click_on_a_room_of_another_map_walks_past_the_room_with_its_number()
    {
        WriteMaps(lighthouse: 42);
        OnTheRoad();
        var mover = Goto(null);

        _vm.SelectedZoneFile = Island;
        Pump();
        Assert.True(_vm.BrowsingZone);
        _vm.GotoNodeCommand.Execute(_core.AutoMapper.ActiveZone.Nodes[42]).Subscribe();
        PumpScripts();
        Assert.Equal(new[] { "east" }, _sent);

        Enter("Test Pier, Wharf", "west", "9010042");
        Assert.True(mover.InMatchWait, "the script was told: " + Result(mover));
        Enter("Test Island, Landing", "north", "9020001");
        Enter("Test Island, Lighthouse", "south", "9020042");

        Assert.Equal(new[] { "east", "go ferry", "north" }, _sent);
        Assert.Equal("arrived in 902", Result(mover));
    }

    /// <summary>The last step lands in a room with the destination's number, but
    /// in the map the walk started in. The script must not be told it arrived.</summary>
    [AvaloniaFact]
    public void A_last_step_that_lands_in_another_map_fails_the_walk()
    {
        WriteMaps(lighthouse: 42);
        OnTheRoad();
        Enter("Test Pier, Wharf", "west", "9010042");
        var mover = Goto("Test Island, Landing");      // one step, to room 1 of Test Island
        Assert.Equal(new[] { "go ferry" }, _sent);

        Enter("Test Pier, Road", "east", "9010001");   // room 1 of Test Pier

        Assert.Equal("failed", Result(mover));
        Assert.Null(_vm.AutoWalk!.Current);
    }

    /// <summary>The map of Test Island is picked by hand during the walk. It holds
    /// a copy of the room the character still stands in, under another number.</summary>
    [AvaloniaFact]
    public void Looking_at_a_map_that_also_has_the_room_does_not_send_the_next_move()
    {
        WriteMaps(lighthouse: 42, roadCopyOnIsland: true);
        OnTheRoad();
        var mover = Goto("Test Island, Lighthouse");
        Assert.Equal(new[] { "east" }, _sent);

        _vm.SelectedZoneFile = Island;
        PumpScripts();
        Assert.True(_vm.BrowsingZone);
        Assert.Equal(7, _core.AutoMapper.CurrentNode?.Id);
        Assert.Equal(new[] { "east" }, _sent);
        Assert.True(mover.InMatchWait, "the script was told: " + Result(mover));

        // The move lands; the walk goes on from where the character is.
        Enter("Test Pier, Wharf", "west", "9010042");
        Assert.Equal(new[] { "east", "go ferry" }, _sent);
        Enter("Test Island, Landing", "north", "9020001");
        Enter("Test Island, Lighthouse", "south", "9020042");
        Assert.Equal("arrived in 902", Result(mover));
    }

    /// <summary>The walker waits for a room other than the one it left. The
    /// Landing has the Wharf's number here, and no server id tells them apart.</summary>
    [AvaloniaFact]
    public void The_first_room_of_the_next_map_is_a_move_when_it_has_the_number_of_the_room_left()
    {
        WriteMaps(lighthouse: 99, landing: 42, islandServerIds: false);
        OnTheRoad();
        var mover = Goto("Test Island, Lighthouse");

        Enter("Test Pier, Wharf", "west", "9010042");
        Enter("Test Island, Landing", "north", "");
        Assert.Equal(Island, _vm.SelectedZoneFile);
        Assert.Equal(42, _core.AutoMapper.CurrentNode?.Id);
        Assert.Equal(new[] { "east", "go ferry", "north" }, _sent);

        Enter("Test Island, Lighthouse", "south", "");
        Assert.Equal("arrived in 902", Result(mover));
    }

    /// <summary>The ferry lands on the destination itself, room 42 from room 42.
    /// The game sends no new room id, or the old one is still the last seen.</summary>
    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("9010042")]
    public void A_ferry_straight_to_a_destination_with_the_number_of_the_room_left_arrives(string liveServerId)
    {
        WriteMaps(lighthouse: 42, islandServerIds: false, ferryTo: 42);
        OnTheRoad();
        Enter("Test Pier, Wharf", "west", "9010042");
        var mover = Goto("Test Island, Lighthouse");
        Assert.Equal(new[] { "go ferry" }, _sent);

        Enter("Test Island, Lighthouse", "south", liveServerId);

        Assert.Equal(Island, _vm.SelectedZoneFile);
        Assert.Equal("arrived in 902", Result(mover));
    }

    [AvaloniaFact]
    public void A_walk_to_another_map_arrives_when_no_number_repeats()
    {
        WriteMaps(lighthouse: 99, landing: 7);
        OnTheRoad();
        var mover = Goto("Test Island, Lighthouse");

        Enter("Test Pier, Wharf", "west", "9010042");
        Enter("Test Island, Landing", "north", "9020001");
        Assert.True(mover.InMatchWait, "the script was told: " + Result(mover));
        Enter("Test Island, Lighthouse", "south", "9020042");

        Assert.Equal(new[] { "east", "go ferry", "north" }, _sent);
        Assert.Equal("arrived in 902", Result(mover));
    }

    [AvaloniaFact]
    public void A_walk_inside_one_map_still_ends_at_its_destination()
    {
        WriteMaps(lighthouse: 42);
        OnTheRoad();
        var mover = Goto("Test Pier, Wharf");
        Assert.Equal(new[] { "east" }, _sent);

        Enter("Test Pier, Wharf", "west", "9010042");

        Assert.Equal("arrived in 901", Result(mover));
        Assert.Null(_vm.AutoWalk!.Current);
    }
}
