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
/// Public #498: the mapper script variables Genie 4 set beside <c>$roomid</c>.
/// <c>$northid</c> … <c>$downid</c> and <c>$roomcolor</c> follow the current
/// room, <c>$destination</c> is the room a <c>#goto</c> is heading for, and
/// <c>#mapper path &lt;id&gt;</c> fills <c>$mapperpath</c>.
/// </summary>
public class MapperScriptVariablesHeadlessTests : IAsyncLifetime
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
        _dir = Path.Combine(Path.GetTempPath(), "genie_mappervars_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (_core is not null) await _core.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    private void PumpScripts()
    {
        for (int i = 0; i < 50; i++) { Pump(); _core.Scripts.Tick(); }
    }

    private string Global(string name) =>
        _core.Scripts.Globals.TryGetValue(name, out var v) ? v : "(unset)";

    private static void Exit(MapNode n, Direction d, int to) =>
        n.Exits.Add(new MapExit { Direction = d, MoveCommand = d.ToString().ToLowerInvariant(), DestinationId = to });

    /// <summary>Gazebo (1, coloured) -north- Boardwalk (2) -east- Pier (3); standing in the Gazebo.</summary>
    private void InTheGazebo()
    {
        _core = new GenieCore(dataDirectoryOverride: _dir, gameThreadOverride: false);
        _vm   = new MapperViewModel();
        _vm.Attach(_core);

        var zone = new MapZone { Name = "Fang Cove", Genie4Id = "150" };
        zone.Nodes[1] = new MapNode { Id = 1, Title = "Fang Cove, Gazebo", Color = "#FF00FF" };
        zone.Nodes[2] = new MapNode { Id = 2, Title = "Fang Cove, Boardwalk" };
        zone.Nodes[3] = new MapNode { Id = 3, Title = "Fang Cove, Pier" };
        Exit(zone.Nodes[1], Direction.North, 2);
        Exit(zone.Nodes[2], Direction.South, 1);
        Exit(zone.Nodes[2], Direction.East,  3);
        Exit(zone.Nodes[3], Direction.West,  2);
        // The boardwalk has a gate (a go exit) back to the gazebo, and a
        // ladder whose top isn't on the map.
        zone.Nodes[2].Exits.Add(new MapExit { ExitToken = "go", MoveCommand = "go gate", DestinationId = 1 });
        zone.Nodes[2].Exits.Add(new MapExit { ExitToken = "climb", MoveCommand = "climb ladder", RawDestination = "999" });

        _state = new FakeGameState { RoomTitle = "Fang Cove, Gazebo", Exits = new[] { "n" } };
        _core.AutoMapper.Attach(_state);
        _core.AutoMapper.LoadZone(zone);
        Pump();
        Assert.Equal(1, _core.AutoMapper.CurrentNode?.Id);
    }

    [AvaloniaFact]
    public void Exit_ids_and_room_colour_follow_the_current_room()
    {
        InTheGazebo();

        Assert.Equal("2",       Global("northid"));
        Assert.Equal("-1",      Global("southid"));
        Assert.Equal("-1",      Global("eastid"));
        Assert.Equal("-1",      Global("downid"));
        Assert.Equal("#ff00ff", Global("roomcolor"));

        _state.RoomTitle = "Fang Cove, Boardwalk";
        _state.Exits     = new[] { "s", "e" };
        _state.Fire();
        Pump();
        Assert.Equal(2, _core.AutoMapper.CurrentNode?.Id);

        Assert.Equal("-1", Global("northid"));
        Assert.Equal("1",  Global("southid"));
        Assert.Equal("3",  Global("eastid"));
        // No colour of its own: the automapper.node preset's background.
        Assert.Equal(_core.Presets.GetBackground("automapper.node"), Global("roomcolor"));
    }

    [AvaloniaFact]
    public void A_room_the_mapper_cannot_place_reads_minus_one_for_every_exit()
    {
        InTheGazebo();

        _state.RoomTitle = "Somewhere Unmapped";
        _state.Exits     = new[] { "out" };
        _state.Fire();
        Pump();
        Assert.Null(_core.AutoMapper.CurrentNode);

        Assert.Equal("0", Global("roomid"));
        foreach (var (name, _) in MapperScriptVars.ExitVariables)
            Assert.Equal("-1", Global(name));
    }

    [AvaloniaFact]
    public void Goto_sets_destination_to_the_target_room_and_to_zero_when_not_found()
    {
        InTheGazebo();

        _vm.GotoByName("3");
        Pump();
        Assert.Equal("3", Global("destination"));

        _vm.GotoByName("no such room anywhere");
        Pump();
        Assert.Equal("0", Global("destination"));
    }

    /// <summary>A script shaped like travel.cmd's waiter, parked in its matchwait.</summary>
    private Genie.Core.Scripting.ScriptInstance StartWaiter()
    {
        var scripts = _core.Config.ScriptDir;
        Directory.CreateDirectory(scripts);
        File.WriteAllText(Path.Combine(scripts, "waiter.cmd"),
            "matchre FOUND ^DESTINATION FOUND\n" +
            "matchre BAIL ^DESTINATION NOT FOUND\n" +
            "matchwait 30\n" +
            "var result timeout\n" +
            "goto HOLD\n" +
            "BAIL:\n" +
            "var result notfound\n" +
            "goto HOLD\n" +
            "FOUND:\n" +
            "var result found $destination\n" +
            "HOLD:\n" +
            "pause 60\n");
        Assert.True(_core.Scripts.TryStart("waiter", Array.Empty<string>()));
        PumpScripts();
        var waiter = Assert.Single(_core.Scripts.Instances, i => i.Name == "waiter");
        Assert.True(waiter.InMatchWait);
        return waiter;
    }

    [AvaloniaFact]
    public void Goto_answers_DESTINATION_FOUND_with_destination_already_set()
    {
        InTheGazebo();
        var waiter = StartWaiter();

        _vm.GotoByName("3");
        PumpScripts();

        Assert.Equal("found 3", waiter.Vars.TryGetValue("result", out var r) ? r : null);
    }

    [AvaloniaFact]
    public void A_click_on_the_map_sets_destination_without_the_goto_answer()
    {
        InTheGazebo();
        var waiter = StartWaiter();

        _vm.GotoNodeCommand.Execute(_core.AutoMapper.ActiveZone.Nodes[3]).Subscribe();
        PumpScripts();

        Assert.Equal("3", Global("destination"));
        Assert.True(waiter.InMatchWait);   // no DESTINATION FOUND for a click, as in Genie 4
    }

    private List<(string Text, EchoKind Kind)> CaptureEchoes()
    {
        var seen = new List<(string, EchoKind)>();
        _core.ClassifiedEchoLine += (t, k) => seen.Add((t, k));
        return seen;
    }

    private void WalkToBoardwalk()
    {
        _state.RoomTitle = "Fang Cove, Boardwalk";
        _state.Exits     = new[] { "s", "e" };
        _state.Fire();
        Pump();
        Assert.Equal(2, _core.AutoMapper.CurrentNode?.Id);
    }

    [AvaloniaFact]
    public void Entering_a_room_with_a_go_exit_echoes_Mapped_exits_and_sets_roomportals()
    {
        InTheGazebo();
        Assert.Equal("", Global("roomportals"));
        var echoes = CaptureEchoes();

        WalkToBoardwalk();

        // The ladder leads off the map, so only the gate is listed.
        Assert.Contains(("Mapped exits: go gate", EchoKind.MapperExits), echoes);
        Assert.Equal("automapper.exits", EchoKind.MapperExits.PresetId());
        Assert.Equal("go gate", Global("roomportals"));
        // No fog, so no compass list.
        Assert.DoesNotContain(echoes, e => e.Text.StartsWith("Mapped directions:"));
    }

    [AvaloniaFact]
    public void Rising_Mists_also_echoes_the_compass_exits()
    {
        InTheGazebo();
        _core.Scripts.Globals["roomexits"] = "Your exits are obscured by a thick fog.";
        var echoes = CaptureEchoes();

        WalkToBoardwalk();

        var mapped = echoes.Where(e => e.Kind == EchoKind.MapperExits).Select(e => e.Text).ToList();
        Assert.Equal(new[] { "Mapped directions: south, east", "Mapped exits: go gate" }, mapped);
    }

    [AvaloniaFact]
    public void A_gag_on_the_line_hides_it()
    {
        InTheGazebo();
        _core.Gags.AddRule("^Mapped exits:");
        var echoes = CaptureEchoes();

        WalkToBoardwalk();

        Assert.DoesNotContain(echoes, e => e.Kind == EchoKind.MapperExits);
        Assert.Equal("go gate", Global("roomportals"));   // the variable is still set
    }

    [AvaloniaFact]
    public void A_room_with_no_portals_echoes_nothing_and_an_unknown_room_clears_roomportals()
    {
        InTheGazebo();
        WalkToBoardwalk();
        var echoes = CaptureEchoes();

        _state.RoomTitle = "Fang Cove, Pier";
        _state.Exits     = new[] { "w" };
        _state.Fire();
        Pump();
        Assert.Equal(3, _core.AutoMapper.CurrentNode?.Id);
        Assert.DoesNotContain(echoes, e => e.Kind == EchoKind.MapperExits);
        Assert.Equal("", Global("roomportals"));

        WalkToBoardwalk();
        _state.RoomTitle = "Somewhere Unmapped";
        _state.Exits     = new[] { "out" };
        _state.Fire();
        Pump();
        Assert.Null(_core.AutoMapper.CurrentNode);
        Assert.Equal("", Global("roomportals"));
    }

    [AvaloniaFact]
    public void Mapper_path_fills_mapperpath_and_gives_the_Genie_4_line()
    {
        InTheGazebo();

        var line = _vm.PathCommand("3");
        Assert.Equal("[Fang Cove] mapperpath: north|east", line);
        Assert.Equal("north|east", Global("mapperpath"));

        // No path to report: the variable keeps its value, as in Genie 4.
        Assert.StartsWith("[mapper]", _vm.PathCommand("99"));
        Assert.StartsWith("[mapper]", _vm.PathCommand("1"));
        Assert.StartsWith("[mapper]", _vm.PathCommand("pier"));
        Assert.Equal("north|east", Global("mapperpath"));
    }
}
