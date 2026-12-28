using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.ViewModels;
using Genie.Core;
using Genie.Core.Mapper;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Public #610: <c>#mapper roomid &lt;N&gt;</c> places the character by hand
/// and <c>$roomid</c> follows; <c>#mapper color &lt;colour&gt;</c> colours the
/// current room, as in Genie 4.
/// </summary>
public class MapperRoomId610HeadlessTests : IAsyncLifetime
{
    private string          _dir   = "";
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
        _dir = Path.Combine(Path.GetTempPath(), "genie_roomid_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (_core is not null) await _core.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    private string Global(string name) =>
        _core.Scripts.Globals.TryGetValue(name, out var v) ? v : "(unset)";

    /// <summary>Standing in one of two training rooms nothing tells apart.</summary>
    private void InATwinRoom()
    {
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        _vm   = new MapperViewModel();
        _vm.Attach(_core);

        var zone = new MapZone { Name = "Crossing", Genie4Id = "1" };
        zone.Nodes[367] = new MapNode { Id = 367, Title = "The Academy of Agility", Description = "Mats cover the floor." };
        zone.Nodes[368] = new MapNode { Id = 368, Title = "The Academy of Agility", Description = "Mats cover the floor." };
        zone.Nodes[10]  = new MapNode { Id = 10,  Title = "North Hall" };
        zone.Nodes[367].Exits.Add(new MapExit { Direction = Direction.Out, MoveCommand = "out", DestinationId = 10 });
        zone.Nodes[368].Exits.Add(new MapExit { Direction = Direction.Out, MoveCommand = "out", DestinationId = 10 });

        _state = new FakeGameState
        {
            RoomTitle = "The Academy of Agility", RoomDescription = "Mats cover the floor.", Exits = new[] { "out" },
        };
        _core.AutoMapper.Attach(_state);
        _core.AutoMapper.LoadZone(zone);
        Pump();
        Assert.Null(_core.AutoMapper.CurrentNode);
        Assert.Equal("0", Global("roomid"));
    }

    [AvaloniaFact]
    public void Roomid_places_the_character_and_the_script_variable_follows()
    {
        InATwinRoom();

        var answer = _vm.RoomIdCommand("368");
        Pump();

        Assert.Equal("[mapper] Current room set to #368 (The Academy of Agility).", answer);
        Assert.Equal("368", Global("roomid"));
    }

    [AvaloniaFact]
    public void A_number_from_another_copy_of_the_map_is_refused_and_nothing_moves()
    {
        InATwinRoom();
        _vm.RoomIdCommand("368");
        Pump();

        var answer = _vm.RoomIdCommand("10");
        Pump();

        Assert.StartsWith("[mapper] Room 10 is 'North Hall'", answer);
        Assert.Equal("368", Global("roomid"));
    }

    [AvaloniaFact]
    public void Bare_roomid_says_where_the_mapper_has_you()
    {
        InATwinRoom();
        Assert.StartsWith("[mapper] Current room unknown.", _vm.RoomIdCommand(""));

        _vm.RoomIdCommand("367");
        Pump();

        Assert.StartsWith("[mapper] Current room: #367 (The Academy of Agility).", _vm.RoomIdCommand(""));
    }

    [AvaloniaFact]
    public void A_bad_number_and_a_missing_room_each_get_their_own_answer()
    {
        InATwinRoom();

        Assert.StartsWith("[mapper] Usage: #mapper roomid", _vm.RoomIdCommand("academy"));
        Assert.Equal("[mapper] No room 999 in 'Crossing'.", _vm.RoomIdCommand("999"));
    }

    [AvaloniaFact]
    public void With_the_mapper_off_roomid_only_says_so()
    {
        InATwinRoom();
        _core.Config.SetSetting("automapper", "false", showException: false);

        Assert.Equal(AutoMapperEngine.DisabledMessage, _vm.RoomIdCommand("368"));
        Assert.Null(_core.AutoMapper.CurrentNode);
    }

    [AvaloniaFact]
    public void Color_with_one_argument_colours_the_current_room()
    {
        InATwinRoom();
        _vm.RoomIdCommand("367");
        Pump();

        var answer = _vm.RoomColorCommand("green");
        Pump();

        Assert.StartsWith("[mapper] Room #367 coloured green.", answer);
        Assert.Equal("green", _core.AutoMapper.ActiveZone.Nodes[367].Color);
        Assert.True(_core.AutoMapper.HasUnsavedChanges);
    }

    [AvaloniaFact]
    public void Color_needs_a_colour_and_a_current_room()
    {
        InATwinRoom();
        Assert.Equal("[mapper] No current room on this map to colour.", _vm.RoomColorCommand("green"));

        _vm.RoomIdCommand("367");
        Pump();

        Assert.Equal("[mapper] Not a colour: blurple", _vm.RoomColorCommand("blurple"));
        Assert.Equal("", _core.AutoMapper.ActiveZone.Nodes[367].Color);
    }
}
