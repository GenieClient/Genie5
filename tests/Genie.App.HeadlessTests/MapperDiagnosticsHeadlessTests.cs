using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
/// Public #391: the mapper's problems reach the game window — an unreadable map
/// file with its reason, a room the map has but can't match with how it
/// differs, and (with Record on) Genie 4's description mismatch.
/// </summary>
public class MapperDiagnosticsHeadlessTests : IAsyncLifetime
{
    private const string Cove = "Map150_Fang_Cove";

    private string          _dir   = "";
    private string          _maps  = "";
    private GenieCore       _core  = null!;
    private MapperViewModel _vm    = null!;
    private FakeGameState   _state = null!;
    private readonly List<string> _echoes = new();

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
        _dir  = Path.Combine(Path.GetTempPath(), "genie_mapdiag_" + Guid.NewGuid().ToString("N"));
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

    private void WaitForZoneIndex()
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!_vm.ZoneIndexTask.IsCompleted && DateTime.UtcNow < deadline) { Pump(); Thread.Sleep(10); }
        Pump();
        Assert.True(_vm.ZoneIndexTask.IsCompletedSuccessfully, "zone index did not build");
    }

    private void WriteCove()
    {
        var cove = new MapZone { Name = "Fang Cove", Genie4Id = "150" };
        var gazebo = new MapNode { Id = 1, Title = "Fang Cove, Gazebo", Descriptions = { "A white gazebo." } };
        gazebo.Exits.Add(new MapExit { Direction = Direction.North, MoveCommand = "north", DestinationId = 2 });
        var walk = new MapNode { Id = 2, Title = "Fang Cove, Boardwalk", Descriptions = { "Planks creak underfoot." } };
        walk.Exits.Add(new MapExit { Direction = Direction.South, MoveCommand = "south", DestinationId = 1 });
        walk.Exits.Add(new MapExit { Direction = Direction.West,  MoveCommand = "west",  DestinationId = 1 });
        cove.Nodes[1] = gazebo;
        cove.Nodes[2] = walk;
        Genie4MapExporter.Export(cove, Path.Combine(_maps, Cove + ".xml"));
    }

    private void Start(bool withBrokenFile = false)
    {
        WriteCove();
        if (withBrokenFile)
            File.WriteAllText(Path.Combine(_maps, "Map999_Test.xml"), "<zone name=\"Test\">\n<node id=\"1\">\n</zone>\n");

        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        _core.ClassifiedEchoLine += (t, _) => _echoes.Add(t);
        _vm = new MapperViewModel();
        _vm.Attach(_core);
        _vm.MapsDirectory = _maps;
        _vm.OnMapsDirectoryChanged();
        WaitForZoneIndex();

        _state = new FakeGameState
        {
            RoomTitle = "Fang Cove, Gazebo", RoomDescription = "A white gazebo.", Exits = new[] { "n" },
        };
        _core.AutoMapper.Attach(_state);
        _vm.SelectedZoneFile = Cove;
        Pump();
        Assert.Equal(1, _core.AutoMapper.CurrentNode?.Id);
    }

    [AvaloniaFact]
    public void An_unreadable_map_file_is_named_in_the_game_window_with_its_reason()
    {
        Start(withBrokenFile: true);

        var line = Assert.Single(_echoes, e => e.StartsWith("[mapper] Skipped "));
        Assert.StartsWith("[mapper] Skipped Map999_Test.xml: ", line);
        Assert.Contains("Line 3", line);
    }

    [AvaloniaFact]
    public void Loading_an_unreadable_map_says_why()
    {
        Start(withBrokenFile: true);
        _echoes.Clear();

        _vm.SelectedZoneFile = "Map999_Test";
        Pump();

        Assert.StartsWith("Could not load Map999_Test.xml: ", _vm.LoadStatus);
        Assert.Contains(_echoes, e => e.StartsWith("[mapper] Could not load Map999_Test.xml: "));
    }

    [AvaloniaFact]
    public void A_room_the_map_has_but_cannot_match_says_how_it_differs()
    {
        Start();
        _echoes.Clear();

        // The boardwalk has new exits and a new description, and no move led
        // here. (With the description unchanged it would still match on it.)
        _state.RoomTitle       = "Fang Cove, Boardwalk";
        _state.RoomDescription = "Fresh planks, and a new pier to the east.";
        _state.Exits           = new[] { "n", "e" };
        _state.Fire();
        Pump();

        Assert.Null(_core.AutoMapper.CurrentNode);
        Assert.Contains(
            "[mapper] Room \"Fang Cove, Boardwalk\" not matched in 'Fang Cove'. Nearest: " +
            "#2 (exits on the map: south, west — here: north, east; description differs).",
            _echoes);
    }

    [AvaloniaFact]
    public void A_room_the_map_does_not_have_says_nothing_in_the_game_window()
    {
        Start();
        _echoes.Clear();

        _state.RoomTitle = "Somewhere Unmapped";
        _state.Exits     = new[] { "out" };
        _state.Fire();
        Pump();

        Assert.Null(_core.AutoMapper.CurrentNode);
        Assert.DoesNotContain(_echoes, e => e.StartsWith("[mapper]"));
    }

    private void WalkNorthIntoChangedBoardwalk()
    {
        _core.AutoMapper.OnCommandSent("north");
        _state.RoomTitle       = "Fang Cove, Boardwalk";
        _state.RoomDescription = "The boardwalk is under repair.";
        _state.Exits           = new[] { "s", "w" };
        _state.Fire();
        Pump();
        Assert.Equal(2, _core.AutoMapper.CurrentNode?.Id);
    }

    [AvaloniaFact]
    public void Description_mismatch_is_shown_only_while_Record_is_on()
    {
        Start();
        _echoes.Clear();
        WalkNorthIntoChangedBoardwalk();
        Assert.DoesNotContain(_echoes, e => e.Contains("description mismatch"));

        _state.RoomTitle = "Fang Cove, Gazebo"; _state.RoomDescription = "A white gazebo."; _state.Exits = new[] { "n" };
        _core.AutoMapper.OnCommandSent("south");
        _state.Fire();
        Pump();
        Assert.Equal(1, _core.AutoMapper.CurrentNode?.Id);

        _core.Config.SetSetting("automapperrecord", "True", showException: false);
        _echoes.Clear();
        WalkNorthIntoChangedBoardwalk();
        Assert.Contains("[mapper] Room description mismatch #2 (\"Fang Cove, Boardwalk\").", _echoes);
    }
}
