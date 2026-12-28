using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genie.Core.Mapper;
using Genie.Core.Update.Updaters;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// Public #499: the server room ids the mapper becomes sure of are collected
/// per map file and written into the files as <c>server_id</c>, and only ids
/// that do not rest on a text guess are collected.
/// </summary>
public class ServerRoomIds499Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "genie_ids499_" + Guid.NewGuid().ToString("N"));
    private readonly MapZoneRepository _repo = new();

    public ServerRoomIds499Tests() => Directory.CreateDirectory(_dir);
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

    private static MapNode Room(int id, string title, string desc, string serverId = "")
    {
        var n = new MapNode { Id = id, Title = title, Description = desc, ServerRoomId = serverId };
        return n;
    }

    private static void Link(MapNode a, Direction d, MapNode b, Direction back)
    {
        a.Exits.Add(new MapExit { Direction = d,    MoveCommand = d.ToString().ToLowerInvariant(),    DestinationId = b.Id });
        b.Exits.Add(new MapExit { Direction = back, MoveCommand = back.ToString().ToLowerInvariant(), DestinationId = a.Id });
    }

    /// <summary>Gate (1, the only room of its title) -north- Lane (2) -north- Lane (3):
    /// the two Lane rooms are twins in title, description and exits... apart
    /// from the middle one having a south and a north exit.</summary>
    private MapZone WriteZone(string file = "Map1_Town", string gateServerId = "")
    {
        var zone = new MapZone { Name = "Town", Genie4Id = "1" };
        var gate = Room(1, "Town, Gate", "A tall gate.", gateServerId);
        var lane2 = Room(2, "Town, Lane", "A narrow lane.");
        var lane3 = Room(3, "Town, Lane", "A narrow lane.");
        Link(gate, Direction.North, lane2, Direction.South);
        Link(lane2, Direction.North, lane3, Direction.South);
        foreach (var n in new[] { gate, lane2, lane3 }) zone.Nodes[n.Id] = n;
        _repo.Save(Path.Combine(_dir, file + ".xml"), zone);
        return _repo.Load(Path.Combine(_dir, file + ".xml"))!;
    }

    private static (AutoMapperEngine engine, FakeGameState game, List<(int Node, string Id)> learned) Attach(MapZone zone)
    {
        var engine = new AutoMapperEngine(zone);
        var game = new FakeGameState();
        var learned = new List<(int, string)>();
        engine.ServerRoomIdLearned += (_, n, id) => learned.Add((n.Id, id));
        engine.Attach(game);
        engine.LoadZone(zone);
        return (engine, game, learned);
    }

    private static void Show(FakeGameState game, string title, string desc, string serverId, params string[] exits)
    {
        game.RoomTitle = title; game.RoomDescription = desc; game.Exits = exits; game.ServerRoomId = serverId;
        game.Fire();
    }

    // ── What the engine reports ─────────────────────────────────────────────

    [Fact]
    public void The_only_room_of_its_title_is_reported_when_exits_and_description_match()
    {
        var (engine, game, learned) = Attach(WriteZone());

        Show(game, "Town, Gate", "A tall gate.", "9001", "north");

        Assert.Equal(1, engine.CurrentNode?.Id);
        Assert.Equal(new[] { (1, "9001") }, learned);
    }

    [Fact]
    public void Certainty_carries_along_the_links_the_character_walks()
    {
        var (engine, game, learned) = Attach(WriteZone());
        Show(game, "Town, Gate", "A tall gate.", "9001", "north");

        engine.OnCommandSent("north");
        Show(game, "Town, Lane", "A narrow lane.", "9002", "north", "south");
        engine.OnCommandSent("north");
        Show(game, "Town, Lane", "A narrow lane.", "9003", "south");

        Assert.Equal(3, engine.CurrentNode?.Id);
        Assert.Equal(new[] { (1, "9001"), (2, "9002"), (3, "9003") }, learned);
    }

    [Fact]
    public void A_room_reached_without_a_sure_starting_point_is_not_reported()
    {
        // Arriving straight in a twin room: the fingerprint finds it, but there
        // is another room of that title, so nothing vouches for the match.
        var (engine, game, learned) = Attach(WriteZone());

        Show(game, "Town, Lane", "A narrow lane.", "9003", "south");

        Assert.Equal(3, engine.CurrentNode?.Id);
        Assert.Empty(learned);
    }

    [Fact]
    public void A_different_description_is_not_a_sure_starting_point()
    {
        var (_, game, learned) = Attach(WriteZone());

        Show(game, "Town, Gate", "Some other gate entirely.", "9001", "north");

        Assert.Empty(learned);
    }

    [Fact]
    public void A_room_placed_by_hand_is_not_reported_and_vouches_for_nothing()
    {
        var (engine, game, learned) = Attach(WriteZone());
        Show(game, "Town, Lane", "A narrow lane.", "9002", "north", "south");
        Assert.Null(engine.PlaceAt(2));

        engine.OnCommandSent("north");
        Show(game, "Town, Lane", "A narrow lane.", "9003", "south");

        Assert.Equal(3, engine.CurrentNode?.Id);
        Assert.Empty(learned);
    }

    [Fact]
    public void A_room_with_an_id_on_file_is_a_sure_starting_point_and_is_not_reported_itself()
    {
        var (_, game, learned) = Attach(WriteZone(gateServerId: "9001"));
        Show(game, "Town, Gate", "Changed since the map was made.", "9001", "north");

        Assert.Empty(learned);
    }

    [Fact]
    public void Walking_on_from_a_room_with_an_id_on_file_reports_the_next_room()
    {
        var (engine, game, learned) = Attach(WriteZone(gateServerId: "9001"));
        Show(game, "Town, Gate", "Changed since the map was made.", "9001", "north");

        engine.OnCommandSent("north");
        Show(game, "Town, Lane", "A narrow lane.", "9002", "north", "south");

        Assert.Equal(new[] { (2, "9002") }, learned);
    }

    [Fact]
    public void Each_room_is_reported_once_and_nothing_on_the_map_changes()
    {
        var zone = WriteZone();
        var (engine, game, learned) = Attach(zone);
        Show(game, "Town, Gate", "A tall gate.", "9001", "north");
        engine.Recalculate();
        engine.Recalculate();

        Assert.Single(learned);
        Assert.Equal("", zone.Nodes[1].ServerRoomId);
        Assert.False(engine.HasUnsavedChanges);
    }

    // ── The collector ───────────────────────────────────────────────────────

    private ServerRoomIdCollector Collected(MapZone zone, params (int Node, string Id)[] ids)
    {
        var c = new ServerRoomIdCollector();
        foreach (var (node, id) in ids) c.Record(zone, zone.Nodes[node], id);
        return c;
    }

    [Fact]
    public void Save_writes_the_ids_into_the_map_file_and_the_loaded_zone()
    {
        var live = WriteZone();
        var c = Collected(live, (1, "9001"), (2, "9002"));
        Assert.Equal(2, c.PendingCount);

        var result = c.Save(_dir, _repo, live);

        Assert.Equal(2, result.Written);
        Assert.Equal(new[] { "Map1_Town" }, result.Files);
        Assert.Empty(result.Notes);
        var onDisk = _repo.Load(Path.Combine(_dir, "Map1_Town.xml"))!;
        Assert.Equal("9001", onDisk.Nodes[1].ServerRoomId);
        Assert.Equal("9002", onDisk.Nodes[2].ServerRoomId);
        Assert.Equal("",     onDisk.Nodes[3].ServerRoomId);
        Assert.Contains("server_id=\"9001\"", File.ReadAllText(Path.Combine(_dir, "Map1_Town.xml")));
        Assert.Equal("9001", live.Nodes[1].ServerRoomId);
        Assert.Equal(0, c.PendingCount);
    }

    [Fact]
    public void Save_reads_the_file_from_disk_so_unsaved_edits_on_screen_are_not_written()
    {
        var live = WriteZone();
        live.Nodes[3].Title = "An unsaved rename";
        var c = Collected(live, (1, "9001"));

        c.Save(_dir, _repo, live);

        Assert.Equal("Town, Lane", _repo.Load(Path.Combine(_dir, "Map1_Town.xml"))!.Nodes[3].Title);
    }

    [Fact]
    public void Ids_are_kept_per_map_and_one_map_can_be_left_waiting()
    {
        var town = WriteZone("Map1_Town");
        var port = WriteZone("Map2_Port");
        var c = Collected(town, (1, "9001"));
        c.Record(port, port.Nodes[1], "7001");

        var result = c.Save(_dir, _repo, live: port, exceptFile: "Map2_Port");

        Assert.Equal(new[] { "Map1_Town" }, result.Files);
        Assert.Equal(new[] { ("Map2_Port", 1) }, c.Pending);
    }

    [Fact]
    public void Two_rooms_reported_for_one_id_are_both_dropped()
    {
        var zone = WriteZone();
        var c = Collected(zone, (2, "9002"), (3, "9002"));

        Assert.Equal(0, c.PendingCount);
        c.Record(zone, zone.Nodes[2], "9002");      // and it stays dropped
        Assert.Equal(0, c.PendingCount);
    }

    [Fact]
    public void Two_ids_reported_for_one_room_are_both_dropped()
    {
        var zone = WriteZone();
        var c = Collected(zone, (2, "9002"), (2, "9555"));

        Assert.Equal(0, c.PendingCount);
    }

    [Fact]
    public void A_room_that_already_has_another_id_on_file_is_left_alone_with_a_note()
    {
        var live = WriteZone();
        var c = Collected(live, (1, "9001"));
        var disk = _repo.Load(Path.Combine(_dir, "Map1_Town.xml"))!;
        disk.Nodes[1].ServerRoomId = "1111";
        _repo.Save(Path.Combine(_dir, "Map1_Town.xml"), disk);

        var result = c.Save(_dir, _repo);

        Assert.Equal(0, result.Written);
        Assert.Contains("room 1 already has id 1111", Assert.Single(result.Notes));
        Assert.Equal("1111", _repo.Load(Path.Combine(_dir, "Map1_Town.xml"))!.Nodes[1].ServerRoomId);
        Assert.Equal(0, c.PendingCount);
    }

    [Fact]
    public void An_id_another_room_of_the_file_has_is_not_added_twice()
    {
        var live = WriteZone();
        var c = Collected(live, (2, "9002"));
        var disk = _repo.Load(Path.Combine(_dir, "Map1_Town.xml"))!;
        disk.Nodes[3].ServerRoomId = "9002";
        _repo.Save(Path.Combine(_dir, "Map1_Town.xml"), disk);

        var result = c.Save(_dir, _repo);

        Assert.Equal(0, result.Written);
        Assert.Contains("id 9002 is already on room 3", Assert.Single(result.Notes));
        Assert.Equal("", _repo.Load(Path.Combine(_dir, "Map1_Town.xml"))!.Nodes[2].ServerRoomId);
    }

    [Fact]
    public void A_room_renamed_or_removed_since_is_left_out_with_a_note()
    {
        var live = WriteZone();
        var c = Collected(live, (2, "9002"), (3, "9003"));
        var disk = _repo.Load(Path.Combine(_dir, "Map1_Town.xml"))!;
        disk.Nodes[2].Title = "Town, Alley";
        disk.Nodes.Remove(3);
        disk.Nodes[2].Exits.RemoveAll(e => e.DestinationId == 3);
        _repo.Save(Path.Combine(_dir, "Map1_Town.xml"), disk);

        var result = c.Save(_dir, _repo);

        Assert.Equal(0, result.Written);
        Assert.Equal(2, result.Notes.Count);
        Assert.Contains(result.Notes, n => n.Contains("room 2 is now 'Town, Alley'"));
        Assert.Contains(result.Notes, n => n.Contains("room 3 is no longer on the map"));
    }

    [Fact]
    public void A_missing_map_file_keeps_its_ids_waiting()
    {
        var live = WriteZone();
        var c = Collected(live, (1, "9001"));
        File.Delete(Path.Combine(_dir, "Map1_Town.xml"));

        var result = c.Save(_dir, _repo);

        Assert.Equal(0, result.Written);
        Assert.Contains("the map file is not there", Assert.Single(result.Notes));
        Assert.Equal(1, c.PendingCount);
    }

    [Fact]
    public void A_zone_that_was_not_read_from_a_file_collects_nothing()
    {
        var zone = new MapZone { Name = "(unsaved)" };
        zone.Nodes[1] = Room(1, "Nowhere", "");
        var c = new ServerRoomIdCollector();

        c.Record(zone, zone.Nodes[1], "9001");

        Assert.Equal(0, c.PendingCount);
    }

    // ── From the engine to the file ─────────────────────────────────────────

    [Fact]
    public void A_walk_ends_up_in_the_file_and_the_next_session_matches_by_id()
    {
        var zone = WriteZone();
        var (engine, game, _) = Attach(zone);
        var c = new ServerRoomIdCollector();
        engine.ServerRoomIdLearned += c.Record;
        Show(game, "Town, Gate", "A tall gate.", "9001", "north");
        engine.OnCommandSent("north");
        Show(game, "Town, Lane", "A narrow lane.", "9002", "north", "south");
        engine.OnCommandSent("north");
        Show(game, "Town, Lane", "A narrow lane.", "9003", "south");
        c.Save(_dir, _repo, zone);

        // Next session: arriving straight in the far twin, as after a login.
        var (engine2, game2, _) = Attach(_repo.Load(Path.Combine(_dir, "Map1_Town.xml"))!);
        Show(game2, "Town, Lane", "", "9002");

        Assert.Equal(2, engine2.CurrentNode?.Id);
    }

    // ── Map updates, once the downloaded maps carry ids too ─────────────────

    [Fact]
    public void An_update_keeps_a_local_id_where_the_download_has_none()
    {
        var local = WriteZone(); local.Nodes[2].ServerRoomId = "9002";
        var fresh = WriteZone();

        MapsUpdater.MergePreservingServerIds(local, fresh);

        Assert.Equal("9002", fresh.Nodes[2].ServerRoomId);
    }

    [Fact]
    public void An_update_takes_the_downloaded_id_over_a_local_one()
    {
        var local = WriteZone(); local.Nodes[2].ServerRoomId = "1234";
        var fresh = WriteZone(); fresh.Nodes[2].ServerRoomId = "9002";

        MapsUpdater.MergePreservingServerIds(local, fresh);

        Assert.Equal("9002", fresh.Nodes[2].ServerRoomId);
    }

    [Fact]
    public void An_update_drops_a_local_id_the_download_has_put_on_another_room()
    {
        var local = WriteZone(); local.Nodes[2].ServerRoomId = "9003";
        var fresh = WriteZone(); fresh.Nodes[3].ServerRoomId = "9003";

        MapsUpdater.MergePreservingServerIds(local, fresh);

        Assert.Equal("",     fresh.Nodes[2].ServerRoomId);
        Assert.Equal("9003", fresh.Nodes[3].ServerRoomId);
    }
}
