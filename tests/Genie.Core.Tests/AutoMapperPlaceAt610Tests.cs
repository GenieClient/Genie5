using System;
using System.Collections.Generic;
using Genie.Core.Mapper;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// <c>#mapper roomid &lt;N&gt;</c> (public #610): place the character by hand
/// among rooms the resolver cannot tell apart, and refuse a number that
/// cannot be the room the game shows.
/// </summary>
public class AutoMapperPlaceAt610Tests
{
    private sealed class FakeGameState : IMapperGameState
    {
        public string RoomTitle { get; set; } = "";
        public string RoomDescription { get; set; } = "";
        public IReadOnlyCollection<string> Exits { get; set; } = Array.Empty<string>();
        public string ServerRoomId { get; set; } = "";
        public event Action? StateChanged;
        public void Fire() => StateChanged?.Invoke();
    }

    /// <summary>Two training rooms nothing tells apart (same title,
    /// description and exits, no server id), each off its own hall.</summary>
    private static (AutoMapperEngine engine, FakeGameState game, MapZone zone) Make(string twinAServerId = "")
    {
        var zone = new MapZone { Name = "Crossing" };
        var twinA = new MapNode { Id = 367, Title = "The Academy of Agility", Description = "Mats cover the floor.", ServerRoomId = twinAServerId };
        var twinB = new MapNode { Id = 368, Title = "The Academy of Agility", Description = "Mats cover the floor." };
        var hallA = new MapNode { Id = 10, Title = "North Hall", ServerRoomId = "1010" };
        var hallB = new MapNode { Id = 20, Title = "South Hall", ServerRoomId = "2020" };
        twinA.Exits.Add(new MapExit { Direction = Direction.Out, MoveCommand = "out", DestinationId = 10 });
        twinB.Exits.Add(new MapExit { Direction = Direction.Out, MoveCommand = "out", DestinationId = 20 });
        foreach (var n in new[] { twinA, twinB, hallA, hallB }) zone.Nodes[n.Id] = n;
        var engine = new AutoMapperEngine(zone);
        var game = new FakeGameState();
        engine.Attach(game);
        engine.LoadZone(zone);
        return (engine, game, zone);
    }

    private static void StandInTheAcademy(FakeGameState game, string serverId = "")
    {
        game.RoomTitle = "The Academy of Agility";
        game.RoomDescription = "Mats cover the floor.";
        game.Exits = new[] { "out" };
        game.ServerRoomId = serverId;
        game.Fire();
    }

    [Fact]
    public void The_twins_are_ambiguous_until_one_is_named()
    {
        var (engine, game, _) = Make();
        StandInTheAcademy(game);
        Assert.Null(engine.CurrentNode);            // the case the command is for

        Assert.Null(engine.PlaceAt(368));

        Assert.Equal(368, engine.CurrentNode?.Id);
    }

    [Fact]
    public void Placing_fires_the_events_the_script_variables_and_the_map_follow()
    {
        var (engine, game, _) = Make();
        StandInTheAcademy(game);
        int changed = 0, located = 0;
        engine.CurrentNodeChanged += () => changed++;
        engine.RoomLocated += () => located++;

        engine.PlaceAt(367);

        Assert.Equal(1, changed);
        Assert.Equal(1, located);
    }

    [Fact]
    public void A_look_in_the_same_room_keeps_the_placement()
    {
        var (engine, game, _) = Make();
        StandInTheAcademy(game);
        engine.PlaceAt(368);

        engine.Recalculate();                        // a fresh look at the same room

        Assert.Equal(368, engine.CurrentNode?.Id);
    }

    [Fact]
    public void The_walk_out_follows_the_placed_rooms_own_link()
    {
        var (engine, game, _) = Make();
        StandInTheAcademy(game);
        engine.PlaceAt(368);

        engine.OnCommandSent("out");
        game.RoomTitle = "South Hall"; game.RoomDescription = ""; game.Exits = new[] { "go door" };
        game.ServerRoomId = "2020"; game.Fire();

        Assert.Equal(20, engine.CurrentNode?.Id);
    }

    [Fact]
    public void A_room_that_is_not_on_the_map_is_refused()
    {
        var (engine, game, _) = Make();
        StandInTheAcademy(game);

        var refusal = engine.PlaceAt(999);

        Assert.Equal("No room 999 in 'Crossing'.", refusal);
        Assert.Null(engine.CurrentNode);
    }

    [Fact]
    public void A_number_for_a_room_with_another_title_is_refused()
    {
        // The stale-trigger case: the number is from another copy of the map.
        var (engine, game, _) = Make();
        StandInTheAcademy(game);

        var refusal = engine.PlaceAt(10);

        Assert.Contains("is 'North Hall'", refusal);
        Assert.Contains("the game shows 'The Academy of Agility'", refusal);
        Assert.Null(engine.CurrentNode);
    }

    [Fact]
    public void A_wrong_number_does_not_move_a_character_the_mapper_had_placed()
    {
        var (engine, game, _) = Make();
        game.RoomTitle = "North Hall"; game.Exits = new[] { "go door" }; game.ServerRoomId = "1010"; game.Fire();
        Assert.Equal(10, engine.CurrentNode?.Id);

        Assert.NotNull(engine.PlaceAt(367));

        Assert.Equal(10, engine.CurrentNode?.Id);
    }

    [Fact]
    public void A_twin_known_to_be_another_game_room_is_refused()
    {
        var (engine, game, _) = Make(twinAServerId: "5001");
        StandInTheAcademy(game, serverId: "5002");   // the game says this is not room 5001

        var refusal = engine.PlaceAt(367);

        Assert.Contains("different room of that name", refusal);
        Assert.NotEqual(367, engine.CurrentNode?.Id);
        Assert.Null(engine.PlaceAt(368));
    }

    [Fact]
    public void When_the_games_room_id_names_a_room_another_number_is_refused()
    {
        var (engine, game, _) = Make(twinAServerId: "5001");
        StandInTheAcademy(game, serverId: "5001");
        Assert.Equal(367, engine.CurrentNode?.Id);   // resolved by server id

        var refusal = engine.PlaceAt(368);

        Assert.Contains("says you are in room 367", refusal);
        Assert.Equal(367, engine.CurrentNode?.Id);
    }

    [Fact]
    public void Placing_changes_nothing_on_the_map()
    {
        var (engine, game, zone) = Make();
        StandInTheAcademy(game, serverId: "5002");

        engine.PlaceAt(368);

        Assert.False(engine.HasUnsavedChanges);
        Assert.Equal("", zone.Nodes[368].ServerRoomId);
    }

    [Fact]
    public void With_no_room_from_the_game_yet_the_number_is_taken_as_given()
    {
        var (engine, _, _) = Make();                 // plain-text mode, or before the first room

        Assert.Null(engine.PlaceAt(10));

        Assert.Equal(10, engine.CurrentNode?.Id);
    }
}
