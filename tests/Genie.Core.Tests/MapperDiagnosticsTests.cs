using System;
using System.Collections.Generic;
using System.IO;
using Genie.Core.Mapper;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #391: a map file that can't be read says which and why, and a room
/// the loaded map can't place says how it differs from the map's closest rooms.
/// </summary>
public class MapperDiagnosticsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "genie_mapdiag_" + Guid.NewGuid().ToString("N"));

    public MapperDiagnosticsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, recursive: true); } catch { } }

    private sealed class FakeGameState : IMapperGameState
    {
        public string RoomTitle { get; set; } = "";
        public string RoomDescription { get; set; } = "";
        public IReadOnlyCollection<string> Exits { get; set; } = Array.Empty<string>();
        public string ServerRoomId { get; set; } = "";
        public event Action? StateChanged;
        public void Fire() => StateChanged?.Invoke();
    }

    private string Broken()
    {
        var path = Path.Combine(_dir, "Map999_Test.xml");
        File.WriteAllText(path, "<zone name=\"Test\" id=\"999\">\n  <node id=\"1\" name=\"A\">\n</zone>\n");
        return path;
    }

    // ── Part 1: parse errors ────────────────────────────────────────────────

    [Fact]
    public void A_malformed_file_gives_the_reason_with_its_line_and_position()
    {
        var zone = new MapZoneRepository().Load(Broken(), out var error);
        Assert.Null(zone);
        Assert.NotNull(error);
        Assert.Contains("Line 3", error);
        Assert.StartsWith("[mapper] Skipped Map999_Test.xml: ", MapZoneRepository.SkippedLine(Broken(), error!));
    }

    [Fact]
    public void A_missing_file_is_not_an_error()
    {
        Assert.Null(new MapZoneRepository().Load(Path.Combine(_dir, "nope.xml"), out var error));
        Assert.Null(error);
    }

    [Fact]
    public void Directory_scans_list_what_they_skipped()
    {
        Broken();
        var good = new MapZone { Name = "Good", Genie4Id = "1" };
        good.Nodes[1] = new MapNode { Id = 1, Title = "Good Room" };
        Genie4MapExporter.Export(good, Path.Combine(_dir, "Map1_Good.xml"));

        var skipped = new List<(string Path, string Error)>();
        var index = ZoneRoomIndex.Scan(new MapZoneRepository(), _dir, skipped);
        Assert.Equal(1, index.ZoneCount);
        Assert.Equal("Map999_Test.xml", Path.GetFileName(Assert.Single(skipped).Path));

        skipped.Clear();
        Assert.Single(Genie4MapImporter.ImportDirectory(_dir, skipped));
        Assert.Single(skipped);
    }

    // ── Part 2: room mismatches ─────────────────────────────────────────────

    private static MapZone Midway()
    {
        var z = new MapZone { Name = "Hollow Eve", Genie4Id = "612" };
        var gate = new MapNode { Id = 1, Title = "Festival, Gate", Descriptions = { "A wooden gate stands here." } };
        gate.Exits.Add(new MapExit { Direction = Direction.North, MoveCommand = "north", DestinationId = 2 });
        var midway = new MapNode { Id = 2, Title = "Festival, Midway", Descriptions = { "Stalls line the midway." } };
        midway.Exits.Add(new MapExit { Direction = Direction.South, MoveCommand = "south", DestinationId = 1 });
        midway.Exits.Add(new MapExit { Direction = Direction.West,  MoveCommand = "west",  DestinationId = 1 });
        z.Nodes[1] = gate;
        z.Nodes[2] = midway;
        return z;
    }

    private static (AutoMapperEngine e, FakeGameState s) AtTheGate()
    {
        var s = new FakeGameState
        {
            RoomTitle = "Festival, Gate", RoomDescription = "A wooden gate stands here.", Exits = new[] { "n" },
        };
        var e = new AutoMapperEngine(new MapZone());
        e.Attach(s);
        e.LoadZone(Midway());
        Assert.Equal(1, e.CurrentNode?.Id);
        return (e, s);
    }

    [Fact]
    public void A_room_the_map_has_under_its_title_names_the_differing_exits()
    {
        var (e, s) = AtTheGate();

        // The live Midway has north and east; the map says south and west.
        // No exit overlaps and no move led here, so nothing matches.
        s.RoomTitle       = "Festival, Midway";
        s.RoomDescription = "Stalls line the midway, and a tent is new.";
        s.Exits           = new[] { "n", "e" };
        s.Fire();
        Assert.Null(e.CurrentNode);

        Assert.Equal(
            "[mapper] Room \"Festival, Midway\" not matched in 'Hollow Eve'. Nearest: " +
            "#2 (exits on the map: south, west — here: north, east; description differs).",
            e.DescribeMiss());
    }

    [Fact]
    public void A_room_the_map_does_not_have_says_nothing()
    {
        var (e, s) = AtTheGate();
        s.RoomTitle = "Somewhere Else";
        s.Exits     = new[] { "out" };
        s.Fire();
        Assert.Null(e.CurrentNode);
        Assert.Null(e.DescribeMiss());
    }

    [Fact]
    public void Walking_into_a_room_with_another_description_raises_the_mismatch_and_still_matches()
    {
        var (e, s) = AtTheGate();
        var mismatched = new List<int>();
        e.DescriptionMismatch += n => mismatched.Add(n.Id);

        e.OnCommandSent("north");
        s.RoomTitle       = "Festival, Midway";
        s.RoomDescription = "The midway is dark tonight.";
        s.Exits           = new[] { "s", "w" };
        s.Fire();

        Assert.Equal(2, e.CurrentNode?.Id);
        Assert.Equal(new[] { 2 }, mismatched);
    }

    [Fact]
    public void Walking_into_a_room_whose_description_matches_raises_nothing()
    {
        var (e, s) = AtTheGate();
        var mismatched = new List<int>();
        e.DescriptionMismatch += n => mismatched.Add(n.Id);

        e.OnCommandSent("north");
        s.RoomTitle       = "Festival, Midway";
        s.RoomDescription = "Stalls line the midway.";
        s.Exits           = new[] { "s", "w" };
        s.Fire();

        Assert.Equal(2, e.CurrentNode?.Id);
        Assert.Empty(mismatched);
    }
}
