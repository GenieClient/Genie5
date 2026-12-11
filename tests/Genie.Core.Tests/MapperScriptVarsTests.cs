using System.Linq;
using Genie.Core.Mapper;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #498: the values behind Genie 4's mapper script variables
/// <c>$northid</c> … <c>$downid</c>, <c>$roomcolor</c> and <c>$mapperpath</c>.
/// </summary>
public class MapperScriptVarsTests
{
    private static MapNode Room(params MapExit[] exits)
    {
        var n = new MapNode { Id = 1, Title = "Room" };
        foreach (var e in exits) n.Exits.Add(e);
        return n;
    }

    [Fact]
    public void Ten_exit_variables_in_Genie_4_order()
    {
        Assert.Equal(
            new[] { "northid", "northeastid", "eastid", "southeastid", "southid",
                    "southwestid", "westid", "northwestid", "upid", "downid" },
            MapperScriptVars.ExitVariables.Select(v => v.Name));
    }

    [Fact]
    public void Exit_id_is_the_destination_room()
    {
        var n = Room(new MapExit { Direction = Direction.North, DestinationId = 123 },
                     new MapExit { Direction = Direction.Down,  DestinationId = 7 });
        Assert.Equal("123", MapperScriptVars.ExitId(n, Direction.North));
        Assert.Equal("7",   MapperScriptVars.ExitId(n, Direction.Down));
    }

    [Fact]
    public void No_exit_that_way_reads_minus_one()
    {
        var n = Room(new MapExit { Direction = Direction.North, DestinationId = 123 });
        Assert.Equal("-1", MapperScriptVars.ExitId(n, Direction.South));
    }

    [Fact]
    public void Unknown_room_reads_minus_one_everywhere()
    {
        foreach (var (_, dir) in MapperScriptVars.ExitVariables)
            Assert.Equal("-1", MapperScriptVars.ExitId(null, dir));
    }

    [Fact]
    public void A_non_compass_exit_does_not_fill_a_compass_variable()
    {
        var n = Room(new MapExit { Direction = Direction.None, MoveCommand = "go gate", DestinationId = 50 });
        foreach (var (_, dir) in MapperScriptVars.ExitVariables)
            Assert.Equal("-1", MapperScriptVars.ExitId(n, dir));
    }

    [Fact]
    public void An_exit_with_no_destination_reads_zero()
    {
        var n = Room(new MapExit { Direction = Direction.East });
        Assert.Equal("0", MapperScriptVars.ExitId(n, Direction.East));
    }

    [Fact]
    public void An_exit_to_a_room_missing_from_the_file_still_reads_its_id()
    {
        var n = Room(new MapExit { Direction = Direction.West, RawDestination = "412" });
        Assert.Equal("412", MapperScriptVars.ExitId(n, Direction.West));
    }

    [Theory]
    [InlineData("#FF00FF",   "#ff00ff")]
    [InlineData("#ff00ff",   "#ff00ff")]
    [InlineData("#FFFF00FF", "#ff00ff")]   // opaque ARGB loses its alpha, as Genie 4's did
    [InlineData("#80FF00FF", "#80FF00FF")] // anything else is left as written
    [InlineData("Red",       "Red")]
    public void Room_colour_of_a_coloured_room(string stored, string expected)
    {
        var n = new MapNode { Id = 1, Color = stored };
        Assert.Equal(expected, MapperScriptVars.RoomColor(n, "White"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Transparent")]
    public void Room_with_no_colour_reads_the_node_preset_background(string stored)
    {
        var n = new MapNode { Id = 1, Color = stored };
        Assert.Equal("White", MapperScriptVars.RoomColor(n, "White"));
    }

    [Fact]
    public void Path_is_joined_with_pipes_and_spaces_are_kept()
    {
        var path = MapperScriptVars.PathVariableText(new[] { "north", "go gate", "script ggbypass" });
        Assert.Equal("north|go gate|script ggbypass", path);
        Assert.Equal("[The Crossing] mapperpath: north|go gate|script ggbypass",
                     MapperScriptVars.PathLine("The Crossing", path));
    }
}
