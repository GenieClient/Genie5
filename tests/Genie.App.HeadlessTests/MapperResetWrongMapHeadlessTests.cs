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
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Public #459. With the mapper showing a map the character is not in (picked
/// by hand, say Ratha while standing in Fang Cove), Genie 4's <c>#mapper reset</c>
/// found the right map again. Here it re-read the room, said so, and stayed on
/// the wrong map: the reset's own zone reload counted as the user browsing, so
/// the miss was muted and the view was held on the browsed map. Scripts then
/// read <c>$roomid</c> 0 and <c>#goto</c> could not start.
/// </summary>
public class MapperResetWrongMapHeadlessTests : IAsyncLifetime
{
    private const string Cove  = "Map150_Fang_Cove";
    private const string Ratha = "Map90_Ratha";

    private string          _dir  = "";
    private string          _maps = "";
    private GenieCore       _core = null!;
    private MapperViewModel _vm   = null!;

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
        _dir  = Path.Combine(Path.GetTempPath(), "genie_resetwrongmap_" + Guid.NewGuid().ToString("N"));
        _maps = Path.Combine(_dir, "Maps");
        Directory.CreateDirectory(_maps);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (_core is not null) await _core.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private static MapNode Node(int id, string title, params Direction[] dirs)
    {
        var n = new MapNode { Id = id, Title = title };
        foreach (var d in dirs)
            n.Exits.Add(new MapExit { Direction = d, MoveCommand = d.ToString().ToLowerInvariant() });
        return n;
    }

    private void WriteMaps()
    {
        var cove = new MapZone { Name = "Fang Cove", Genie4Id = "150" };
        cove.Nodes[1] = Node(1, "Fang Cove, Gazebo", Direction.North, Direction.East);
        cove.Nodes[2] = Node(2, "Fang Cove, Boardwalk", Direction.South);
        Genie4MapExporter.Export(cove, Path.Combine(_maps, Cove + ".xml"));

        var ratha = new MapZone { Name = "Ratha", Genie4Id = "90" };
        ratha.Nodes[1] = Node(1, "Ratha, Dock", Direction.West);
        ratha.Nodes[2] = Node(2, "Ratha, Market", Direction.East);
        Genie4MapExporter.Export(ratha, Path.Combine(_maps, Ratha + ".xml"));
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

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

    /// <summary>Standing in Fang Cove with its map loaded, then Ratha picked by hand.</summary>
    private void InFangCoveLookingAtRatha()
    {
        WriteMaps();
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        _vm   = new MapperViewModel();
        _vm.Attach(_core);
        _vm.MapsDirectory = _maps;
        _vm.OnMapsDirectoryChanged();     // the host calls this when the folder is set
        WaitForZoneIndex();

        var state = new FakeGameState
        {
            RoomTitle = "Fang Cove, Gazebo", Exits = new[] { "north", "east" }, ServerRoomId = "9792004",
        };
        _core.AutoMapper.Attach(state);
        _vm.SelectedZoneFile = Cove;
        Pump();
        Assert.Equal(1, _core.AutoMapper.CurrentNode?.Id);
        Assert.Equal("150", _core.Scripts.Globals["zoneid"]);

        _vm.SelectedZoneFile = Ratha;     // the user changes the map by hand
        Pump();
        Assert.Equal(Ratha, _vm.SelectedZoneFile);
        Assert.True(_vm.BrowsingZone);
    }

    [AvaloniaFact]
    public void Reset_on_a_map_the_character_is_not_in_loads_the_characters_map()
    {
        InFangCoveLookingAtRatha();

        // Both halves of `#mapper reset`, in the order the command runs them.
        _core.AutoMapper.Reset();
        Pump();
        var msg = _vm.ReloadForReset();
        Pump();

        Assert.True(_vm.SelectedZoneFile == Cove, "status: " + _vm.LoadStatus);
        Assert.Null(msg);
        Assert.Equal(Cove, _vm.SelectedZoneFile);
        Assert.False(_vm.BrowsingZone);
        Assert.Equal(1, _core.AutoMapper.CurrentNode?.Id);
        Assert.Equal("150", _core.Scripts.Globals["zoneid"]);
        Assert.Equal("1",   _core.Scripts.Globals["roomid"]);
    }

    [AvaloniaFact]
    public void Reset_on_the_characters_own_map_stays_there()
    {
        InFangCoveLookingAtRatha();
        _vm.SelectedZoneFile = Cove;      // back on the right map
        Pump();
        Assert.False(_vm.BrowsingZone);

        _core.AutoMapper.Reset();
        Pump();
        _vm.ReloadForReset();
        Pump();

        Assert.Equal(Cove, _vm.SelectedZoneFile);
        Assert.Equal(1, _core.AutoMapper.CurrentNode?.Id);
    }
}
