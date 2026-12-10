using System;
using System.Collections.Generic;
using System.Linq;
using Genie.Core.Mapper;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #407. On Himineldar Shel's ice road (Map123) every room is titled
/// "Himineldar Shel, Mountain Road" and many store two descriptions, night
/// first and day second. The mapper read only the first, so by day no
/// description matched, and the fallback then took the FIRST same-title room
/// sharing any one exit: room 47 (east, northwest) resolved to room 22
/// (southeast, northwest). Routes started from the wrong room and automapper
/// took the ice skates off mid-road.
///
/// Genie 4's <c>Node.Compare</c> accepted any stored description, required the
/// same compass exit set, and placed the character only on a unique match.
/// </summary>
public class MapperMultiDescriptionMatchTests
{
    private const string Road = "Himineldar Shel, Mountain Road";

    private const string Night22 = "Nightfall covers the region, and the road ahead is little more than a pale ribbon between drifts.";
    private const string Day22   = "Snow lies deep on either side of the road, packed hard where wagons have passed.";
    private const string Night47 = "Nightfall covers the region, the ice underfoot gleaming faintly beneath the stars.";
    private const string Day47   = "Majestic snowcapped peaks rise on every side of the frozen road.";

    private sealed class FakeGameState : IMapperGameState
    {
        public string RoomTitle { get; set; } = "";
        public string RoomDescription { get; set; } = "";
        public IReadOnlyCollection<string> Exits { get; set; } = Array.Empty<string>();
        public string ServerRoomId { get; set; } = "";
        public event Action? StateChanged;
        public void Fire() => StateChanged?.Invoke();
    }

    private static MapNode Room(int id, string[] descriptions, params Direction[] dirs)
    {
        var n = new MapNode { Id = id, Title = Road, Descriptions = descriptions.ToList() };
        foreach (var d in dirs)
            n.Exits.Add(new MapExit { Direction = d, MoveCommand = d.ToString().ToLowerInvariant() });
        return n;
    }

    /// <summary>Resolve a room from scratch, as <c>#mapper reset</c> or a fresh <c>#goto</c> does.</summary>
    private static (AutoMapperEngine engine, List<IReadOnlyList<int>> ambiguous, int misses) Resolve(
        MapZone zone, string description, params string[] exits)
    {
        var engine = new AutoMapperEngine(new MapZone { Name = "placeholder" });
        var ambiguous = new List<IReadOnlyList<int>>();
        int misses = 0;
        engine.RoomAmbiguousInZone += (_, ids) => ambiguous.Add(ids);
        engine.RoomNotFoundInZone  += (_, _, _) => misses++;
        engine.Attach(new FakeGameState { RoomTitle = Road, RoomDescription = description, Exits = exits });
        engine.LoadZone(zone);
        return (engine, ambiguous, misses);
    }

    private static MapZone Zone(params MapNode[] nodes)
    {
        var z = new MapZone { Name = "Map123_Himineldar_Shel" };
        foreach (var n in nodes) z.Nodes[n.Id] = n;
        return z;
    }

    // ── every stored description is compared ────────────────────────────────

    [Theory]
    [InlineData(Night47)]
    [InlineData(Day47)]
    public void TwinsWithTheSameExits_ResolveByWhicheverDescriptionIsShowing(string showing)
    {
        // Same title, same exits: only the description tells them apart (tier c).
        var zone = Zone(
            Room(46, new[] { Night22, Day22 }, Direction.East, Direction.NorthWest),
            Room(47, new[] { Night47, Day47 }, Direction.East, Direction.NorthWest));

        var (engine, ambiguous, _) = Resolve(zone, showing, "east", "northwest");

        Assert.Equal(47, engine.CurrentNode?.Id);
        Assert.Empty(ambiguous);
    }

    [Theory]
    [InlineData(Night47)]
    [InlineData(Day47)]
    public void ARoomWhoseLiveExitsDifferFromTheMap_StillResolvesByAnyDescription(string showing)
    {
        // The live exits match no stored exit set, so the fingerprint misses and
        // the description tiebreaker (tier e) decides.
        var zone = Zone(
            Room(22, new[] { Night22, Day22 }, Direction.SouthEast, Direction.NorthWest),
            Room(47, new[] { Night47, Day47 }, Direction.East, Direction.NorthWest, Direction.Up));

        var (engine, _, _) = Resolve(zone, showing, "east", "northwest");

        Assert.Equal(47, engine.CurrentNode?.Id);
    }

    [Fact]
    public void TheIssueCase_DaytimeRoom47_IsNotResolvedToRoom22()
    {
        // Room 22 comes first and shares "northwest". Daytime: the SECOND description shows.
        var zone = Zone(
            Room(22, new[] { Night22, Day22 }, Direction.SouthEast, Direction.NorthWest),
            Room(46, new[] { Night22, Day22 }, Direction.East, Direction.NorthWest),
            Room(47, new[] { Night47, Day47 }, Direction.East, Direction.NorthWest));

        var (engine, _, _) = Resolve(zone, Day47, "east", "northwest");

        Assert.Equal(47, engine.CurrentNode?.Id);
    }

    [Fact]
    public void AnEmptyStoredDescription_NeverMatches()
    {
        var node = new MapNode { Id = 1, Title = Road, Descriptions = new List<string> { "", Day47 } };

        Assert.True(AutoMapperEngine.DescriptionMatches(node, Day47));
        Assert.False(AutoMapperEngine.DescriptionMatches(node, ""));
        Assert.False(AutoMapperEngine.DescriptionMatches(node, Night47));
    }

    // ── the fallback no longer guesses ──────────────────────────────────────

    [Fact]
    public void SeveralRoomsSharingOneExit_AreNotGuessed()
    {
        // No description stored for the live text. 22 and 30 each share one exit
        // with the live room; neither has its exit set. The old fallback took 22.
        var zone = Zone(
            Room(22, new[] { Night22 }, Direction.SouthEast, Direction.NorthWest),
            Room(30, new[] { Night22 }, Direction.East, Direction.South));

        var (engine, ambiguous, misses) = Resolve(zone, "Text the map has never seen.", "east", "northwest");

        Assert.Null(engine.CurrentNode);
        Assert.Empty(ambiguous);      // not "one of these": nothing here fits
        Assert.Equal(1, misses);      // reported as a miss, so the host can look elsewhere
    }

    [Fact]
    public void TheOnlyRoomSharingAnExit_IsStillAccepted()
    {
        // A closed door or a since-added exit: the live exits differ from the
        // map, but only one same-title room overlaps at all.
        var zone = Zone(
            Room(22, new[] { Night22 }, Direction.SouthEast, Direction.NorthWest, Direction.Up),
            Room(30, new[] { Night22 }, Direction.South));

        var (engine, _, _) = Resolve(zone, "", "southeast", "northwest");

        Assert.Equal(22, engine.CurrentNode?.Id);
    }

    [Fact]
    public void AnExactExitMatch_BeatsAnEarlierPartialOne()
    {
        // Fuzzy matching by fingerprint is off the table here only because both
        // rooms are indexed; the exact-set room must win over the earlier overlap.
        var zone = Zone(
            Room(22, Array.Empty<string>(), Direction.SouthEast, Direction.NorthWest),
            Room(47, Array.Empty<string>(), Direction.East, Direction.NorthWest));

        var (engine, _, _) = Resolve(zone, "", "east", "northwest");

        Assert.Equal(47, engine.CurrentNode?.Id);
    }

    [Fact]
    public void IndistinguishableTwins_LeaveThePositionUnknown_AndSaySo()
    {
        // Same title, exits and text: Genie 4 reported an unknown node here.
        var zone = Zone(
            Room(50, new[] { Night47, Day47 }, Direction.East, Direction.West),
            Room(51, new[] { Night47, Day47 }, Direction.East, Direction.West));

        var (engine, ambiguous, misses) = Resolve(zone, Day47, "east", "west");

        Assert.Null(engine.CurrentNode);
        Assert.Equal(new[] { 50, 51 }, Assert.Single(ambiguous).OrderBy(i => i));
        Assert.Equal(0, misses);      // the room is on this map: no zone hunt
    }

    [Fact]
    public void RecordMode_DoesNotCreateANodeForAnAmbiguousRoom()
    {
        var zone = Zone(
            Room(50, new[] { Day47 }, Direction.East, Direction.West),
            Room(51, new[] { Day47 }, Direction.East, Direction.West));
        var engine = new AutoMapperEngine(new MapZone { Name = "placeholder" }) { IsEnabled = true };
        engine.Attach(new FakeGameState { RoomTitle = Road, RoomDescription = Day47, Exits = new[] { "east", "west" } });

        engine.LoadZone(zone);

        Assert.Null(engine.CurrentNode);
        Assert.Equal(2, zone.Nodes.Count);
    }

    [Fact]
    public void WalkingOutOfAnAmbiguousRoom_RelocksOnTheNextDistinctRoom()
    {
        var zone = Zone(
            Room(50, new[] { Day47 }, Direction.East, Direction.West),
            Room(51, new[] { Day47 }, Direction.East, Direction.West),
            Room(52, new[] { Day22 }, Direction.West, Direction.North));
        var state = new FakeGameState { RoomTitle = Road, RoomDescription = Day47, Exits = new[] { "east", "west" } };
        var engine = new AutoMapperEngine(new MapZone { Name = "placeholder" });
        engine.Attach(state);
        engine.LoadZone(zone);
        Assert.Null(engine.CurrentNode);

        engine.OnCommandSent("east");
        state.RoomDescription = Day22;
        state.Exits = new[] { "west", "north" };
        state.Fire();

        Assert.Equal(52, engine.CurrentNode?.Id);
    }

    // ── description twins are "one of these", never a miss ───────────────────

    [Theory]
    [InlineData("east", "west", "north")]   // an exit the map does not have: both twins still overlap
    [InlineData("up")]                      // nothing overlaps at all
    public void DescriptionTwins_WhoseLiveExitsDifferFromTheMap_AreAmbiguous_NotAMiss(params string[] liveExits)
    {
        // Both rooms store the live text, so the room IS one of them; a door or
        // a tide changed its exits. A miss here starts a zone hunt.
        var zone = Zone(
            Room(50, new[] { Night47, Day47 }, Direction.East, Direction.West),
            Room(51, new[] { Night47, Day47 }, Direction.East, Direction.West));

        var (engine, ambiguous, misses) = Resolve(zone, Day47, liveExits);

        Assert.Null(engine.CurrentNode);
        Assert.Equal(new[] { 50, 51 }, Assert.Single(ambiguous).OrderBy(i => i));
        Assert.Equal(0, misses);
    }

    /// <summary>Record mode, standing in a distinct room with an unlinked east exit.</summary>
    private static (AutoMapperEngine engine, FakeGameState state, MapZone zone) RecordingAtTheGate(params MapNode[] road)
    {
        var gate = new MapNode { Id = 10, Title = "Himineldar Shel, Gate", Descriptions = new List<string> { "A gate." } };
        gate.Exits.Add(new MapExit { Direction = Direction.East, MoveCommand = "east" });
        var zone = Zone(road.Prepend(gate).ToArray());
        var state = new FakeGameState { RoomTitle = gate.Title, RoomDescription = "A gate.", Exits = new[] { "east" } };
        var engine = new AutoMapperEngine(new MapZone { Name = "placeholder" }) { IsEnabled = true };
        engine.Attach(state);
        engine.LoadZone(zone);
        Assert.Equal(10, engine.CurrentNode?.Id);
        return (engine, state, zone);
    }

    [Fact]
    public void RecordMode_DescriptionTwinsWithChangedExits_DoNotBecomeANewNode()
    {
        var (engine, state, zone) = RecordingAtTheGate(
            Room(50, new[] { Day47 }, Direction.North, Direction.South),
            Room(51, new[] { Day47 }, Direction.North, Direction.South));

        engine.OnCommandSent("east");
        state.RoomTitle = Road;
        state.RoomDescription = Day47;
        state.Exits = new[] { "north", "south", "up" };
        state.Fire();

        Assert.Null(engine.CurrentNode);
        Assert.Equal(3, zone.Nodes.Count);
    }

    [Fact]
    public void RecordMode_WithNoLiveText_DoesNotRecordOverRoomsThatShareAnExit()
    {
        // Brief mode: no description arrives, and two drawn rooms each share an
        // exit with the live one. It may be either with its exits changed.
        var (engine, state, zone) = RecordingAtTheGate(
            Room(22, new[] { Night22 }, Direction.SouthEast, Direction.NorthWest),
            Room(30, new[] { Night22 }, Direction.North, Direction.South));

        engine.OnCommandSent("east");
        state.RoomTitle = Road;
        state.RoomDescription = "";
        state.Exits = new[] { "north", "northwest" };
        state.Fire();

        Assert.Null(engine.CurrentNode);
        Assert.Equal(3, zone.Nodes.Count);
    }

    [Fact]
    public void RecordMode_WithTextNoDrawnRoomStores_StillRecordsTheNewRoom()
    {
        // The ordinary case on a road of same-named rooms: the text is new, so
        // the room is new, however many neighbours share one of its exits.
        var (engine, state, zone) = RecordingAtTheGate(
            Room(22, new[] { Night22 }, Direction.SouthEast, Direction.NorthWest),
            Room(30, new[] { Night22 }, Direction.North, Direction.South));

        engine.OnCommandSent("east");
        state.RoomTitle = Road;
        state.RoomDescription = "Text the map has never seen.";
        state.Exits = new[] { "north", "northwest" };
        state.Fire();

        Assert.Equal(4, zone.Nodes.Count);
        Assert.NotNull(engine.CurrentNode);
        Assert.DoesNotContain(engine.CurrentNode!.Id, new[] { 10, 22, 30 });
    }

    // ── no guess without the text; stronger evidence between twins ──────────

    [Fact]
    public void WithoutATextMatch_TheRoomWithEveryLiveExit_IsNotTaken()
    {
        // Neither room stores the live text, so the room may be on another map
        // (a road that runs on): a miss, which starts the zone hunt, not room 1
        // because it happens to have every live exit.
        var zone = Zone(
            Room(1, new[] { Night22 }, Direction.North, Direction.East, Direction.South),
            Room(2, new[] { Day22 },   Direction.North, Direction.West));

        var (engine, ambiguous, misses) = Resolve(zone, "Text the map has never seen.", "north", "east");

        Assert.Null(engine.CurrentNode);
        Assert.Empty(ambiguous);
        Assert.Equal(1, misses);
    }

    [Fact]
    public void TheArrivalStub_PicksBetweenDescriptionTwins()
    {
        // Description twins the compass exits cannot split. The boundary stub
        // we came through has a "go gate" exit, and only 50 has one too.
        var r50 = Room(50, new[] { Night47, Day47 }, Direction.East, Direction.South);
        r50.Exits.Add(new MapExit { Direction = Direction.None, MoveCommand = "go gate" });
        var r51 = Room(51, new[] { Night47, Day47 }, Direction.East, Direction.West, Direction.Up);
        var stub = new MapNode { Id = 900, Title = Road };
        stub.Exits.Add(new MapExit { Direction = Direction.None, MoveCommand = "go gate" });

        var engine = new AutoMapperEngine(new MapZone { Name = "placeholder" });
        engine.Attach(new FakeGameState { RoomTitle = Road, RoomDescription = Day47, Exits = new[] { "east", "west" } });
        engine.LoadZone(Zone(r50, r51), arrivalHint: stub);

        Assert.Equal(50, engine.CurrentNode?.Id);
    }

    // ── a re-read of the same room keeps the placement ──────────────────────

    /// <summary>Walk 49 → 50 by the arc, so 50 (a twin of 51) is placed by the graph.</summary>
    private static (AutoMapperEngine engine, FakeGameState state) StandingOnTwin50()
    {
        var r49 = Room(49, new[] { Day22 }, Direction.East);
        var r50 = Room(50, new[] { Night47, Day47 }, Direction.East, Direction.West);
        var r51 = Room(51, new[] { Night47, Day47 }, Direction.East, Direction.West);
        r49.GetExit(Direction.East)!.DestinationId = 50;
        var state = new FakeGameState { RoomTitle = Road, RoomDescription = Day22, Exits = new[] { "east" } };
        var engine = new AutoMapperEngine(new MapZone { Name = "placeholder" });
        engine.Attach(state);
        engine.LoadZone(Zone(r49, r50, r51));
        engine.OnCommandSent("east");
        state.RoomDescription = Day47;
        state.Exits = new[] { "east", "west" };
        state.Fire();
        Assert.Equal(50, engine.CurrentNode?.Id);
        return (engine, state);
    }

    [Fact]
    public void Recalculate_OnATwinPlacedByWalking_KeepsThePlacement()
    {
        var (engine, _) = StandingOnTwin50();
        var ambiguous = 0;
        engine.RoomAmbiguousInZone += (_, _) => ambiguous++;

        engine.Recalculate();

        Assert.Equal(50, engine.CurrentNode?.Id);
        Assert.Equal(0, ambiguous);
    }

    [Fact]
    public void ADayNightTextChange_OnATwin_KeepsThePlacement()
    {
        var (engine, state) = StandingOnTwin50();

        state.RoomDescription = Night47;
        state.Fire();

        Assert.Equal(50, engine.CurrentNode?.Id);
    }

    [Fact]
    public void ANewServerRoom_OnATwin_DoesNotKeepThePlacement()
    {
        // The game says the character is somewhere else now, although no move
        // was sent (dragged, following): the old placement proves nothing.
        var (engine, state) = StandingOnTwin50();

        state.ServerRoomId = "70051";
        state.Fire();

        Assert.Null(engine.CurrentNode);
    }

    [Fact]
    public void StayingPut_KeepsATwinWhoseLiveExitsDifferFromTheMap()
    {
        // Placed on 50 by walking; a re-read now shows a west exit 50's map
        // entry lacks and its twin 51 has. The character has not moved, so it
        // stays on 50 rather than becoming unknown or moving to 51.
        var r49 = Room(49, new[] { Day22 }, Direction.East);
        var r50 = Room(50, new[] { Night47, Day47 }, Direction.East, Direction.South);
        var r51 = Room(51, new[] { Night47, Day47 }, Direction.East, Direction.West, Direction.Up);
        r49.GetExit(Direction.East)!.DestinationId = 50;
        var state = new FakeGameState { RoomTitle = Road, RoomDescription = Day22, Exits = new[] { "east" } };
        var engine = new AutoMapperEngine(new MapZone { Name = "placeholder" });
        engine.Attach(state);
        engine.LoadZone(Zone(r49, r50, r51));
        engine.OnCommandSent("east");
        state.RoomDescription = Day47;
        state.Exits = new[] { "east", "south" };
        state.Fire();
        Assert.Equal(50, engine.CurrentNode?.Id);

        state.Exits = new[] { "east", "west" };
        state.Fire();

        Assert.Equal(50, engine.CurrentNode?.Id);
    }

    [Fact]
    public void AKnownPreviousRoom_StillResolvesTwinsByTheArcWalked()
    {
        // The route walk that always worked (tier b) must keep working.
        var r49 = Room(49, new[] { Day22 }, Direction.East);
        var r50 = Room(50, new[] { Day47 }, Direction.East, Direction.West);
        var r51 = Room(51, new[] { Day47 }, Direction.East, Direction.West);
        r49.GetExit(Direction.East)!.DestinationId = 50;
        r50.GetExit(Direction.East)!.DestinationId = 51;
        var zone = Zone(r49, r50, r51);

        var state = new FakeGameState { RoomTitle = Road, RoomDescription = Day22, Exits = new[] { "east" } };
        var engine = new AutoMapperEngine(new MapZone { Name = "placeholder" });
        engine.Attach(state);
        engine.LoadZone(zone);
        Assert.Equal(49, engine.CurrentNode?.Id);

        foreach (var expected in new[] { 50, 51 })
        {
            engine.OnCommandSent("east");
            state.RoomDescription = Day47;
            state.Exits = new[] { "east", "west" };
            state.Fire();
            Assert.Equal(expected, engine.CurrentNode?.Id);
        }
    }
}
