using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.ViewModels;
using Genie.Core;
using Genie.Core.Mapper;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Public #499: <c>#mapper ids</c> reports the server room ids waiting for the
/// map files and <c>#mapper ids save</c> writes them; with
/// <c>automappersaveids</c> on they are written at disconnect unasked.
/// </summary>
public class MapperIds499HeadlessTests : IAsyncLifetime
{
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
        _dir  = Path.Combine(Path.GetTempPath(), "genie_ids499_" + Guid.NewGuid().ToString("N"));
        _maps = Path.Combine(_dir, "Maps");
        Directory.CreateDirectory(_maps);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (_core is not null) await _core.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();
    private string MapPath => Path.Combine(_maps, "Map1_Town.xml");

    /// <summary>Standing at the Gate of a two-room map read from a file; the
    /// game has just sent the Gate's server room id.</summary>
    private void AtTheGate()
    {
        var repo = new MapZoneRepository();
        var seed = new MapZone { Name = "Town", Genie4Id = "1" };
        seed.Nodes[1] = new MapNode { Id = 1, Title = "Town, Gate", Description = "A tall gate." };
        seed.Nodes[2] = new MapNode { Id = 2, Title = "Town, Lane", Description = "A narrow lane." };
        seed.Nodes[1].Exits.Add(new MapExit { Direction = Direction.North, MoveCommand = "north", DestinationId = 2 });
        seed.Nodes[2].Exits.Add(new MapExit { Direction = Direction.South, MoveCommand = "south", DestinationId = 1 });
        repo.Save(MapPath, seed);

        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        _vm   = new MapperViewModel();
        _vm.Attach(_core);
        _vm.MapsDirectory = _maps;

        _state = new FakeGameState
        {
            RoomTitle = "Town, Gate", RoomDescription = "A tall gate.", Exits = new[] { "north" }, ServerRoomId = "9001",
        };
        _core.AutoMapper.Attach(_state);
        _core.AutoMapper.LoadZone(repo.Load(MapPath)!);
        Pump();
        Assert.Equal(1, _core.AutoMapper.CurrentNode?.Id);
    }

    private string IdOnDisk(int node) => new MapZoneRepository().Load(MapPath)!.Nodes[node].ServerRoomId;

    [AvaloniaFact]
    public void Ids_reports_what_is_on_file_and_what_is_waiting()
    {
        AtTheGate();

        var lines = _vm.IdsCommand("");

        Assert.Equal("[mapper] Town: 0 of 2 rooms have a server room id on file.", lines[0]);
        Assert.Equal("[mapper] 1 new id(s) waiting: Map1_Town (1).", lines[1]);
        Assert.Contains("#mapper ids save", lines[2]);
        Assert.Equal("", IdOnDisk(1));              // nothing is written unasked
    }

    [AvaloniaFact]
    public void Ids_save_writes_them_into_the_map_file()
    {
        AtTheGate();

        var lines = _vm.IdsCommand("save");
        Pump();

        Assert.Equal("[mapper] Saved 1 server room id(s) to Map1_Town.", Assert.Single(lines));
        Assert.Equal("9001", IdOnDisk(1));
        Assert.Equal("9001", _core.AutoMapper.ActiveZone.Nodes[1].ServerRoomId);
        Assert.False(_core.AutoMapper.HasUnsavedChanges);
        Assert.Equal("[mapper] No new server room ids to save.", Assert.Single(_vm.IdsCommand("save")));
    }

    [AvaloniaFact]
    public void Anything_else_after_ids_gets_the_usage()
    {
        AtTheGate();

        Assert.Equal("[mapper] Usage: #mapper ids | #mapper ids save", Assert.Single(_vm.IdsCommand("wipe")));
    }

    /// <summary>Walk onto a second map, where the game sends a new room's id.</summary>
    private void WalkOntoThePortMap()
    {
        var repo = new MapZoneRepository();
        var port = new MapZone { Name = "Port", Genie4Id = "2" };
        port.Nodes[1] = new MapNode { Id = 1, Title = "Port, Quay", Description = "A stone quay." };
        var path = Path.Combine(_maps, "Map2_Port.xml");
        repo.Save(path, port);

        _state.RoomTitle = "Port, Quay"; _state.RoomDescription = "A stone quay.";
        _state.Exits = Array.Empty<string>(); _state.ServerRoomId = "7001";
        _core.AutoMapper.LoadZone(repo.Load(path)!);
        Pump();
        Assert.Equal(1, _core.AutoMapper.CurrentNode?.Id);
    }

    [AvaloniaFact]
    public void Off_by_default_leaving_a_map_writes_nothing()
    {
        AtTheGate();
        Assert.False(_core.Config.AutoMapperSaveIds);

        WalkOntoThePortMap();

        Assert.Equal("", IdOnDisk(1));
        Assert.Equal(2, _core.MapIds.PendingCount);
    }

    [AvaloniaFact]
    public void With_the_setting_on_a_maps_ids_are_written_when_the_character_leaves_it()
    {
        AtTheGate();
        _core.Config.SetSetting("automappersaveids", "on", showException: false);

        WalkOntoThePortMap();

        Assert.Equal("9001", IdOnDisk(1));
        // The map the character is on now keeps collecting.
        Assert.Equal(new[] { ("Map2_Port", 1) }, _core.MapIds.Pending);
    }
}
