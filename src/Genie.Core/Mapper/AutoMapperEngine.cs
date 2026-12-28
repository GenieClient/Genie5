using Genie.Core.Mapper;
using Genie.Core.Skills;

namespace Genie.Core.Mapper;

public sealed class AutoMapperEngine
{
    private MapZone _zone;
    private IMapperGameState? _state;

    /// <summary>
    /// Optional skill-rank source for the weighted pathfinder. Set by
    /// <see cref="GenieCore"/> at startup. When null, all skill-gated
    /// exits pass (FindPath behaves identically to the legacy BFS).
    /// </summary>
    public SkillStore? Skills { get; set; }

    /// <summary>
    /// Optional character class for class-restricted exits (e.g. "Thief").
    /// Set by <see cref="GenieCore"/> from <c>GameState.Guild</c>. Null
    /// means "no class info yet" — passes all class checks.
    /// </summary>
    public string? CharacterClass { get; set; }

    /// <summary>
    /// Optional character level/circle for level-gated exits. 0 = unknown
    /// (passes all level checks).
    /// </summary>
    public int CharacterLevel { get; set; }

    // Fingerprint → [NodeId, ...] for fast room matching. The list catches
    // the genuinely common case in dense city zones where multiple rooms
    // share the same title AND the same compass exit set (e.g. several
    // "Old Throne City, Mir'Aevar Jegu" nodes that all expose northeast +
    // southwest). When the list has >1 entries, the engine disambiguates
    // using prevNode + usedDir (graph adjacency) or description match.
    private readonly Dictionary<string, List<int>> _fingerprintIndex = new();

    // ServerRoomId → NodeId for exact room matching via <nav rm="..."/>
    private readonly Dictionary<string, int> _serverRoomIndex = new(StringComparer.OrdinalIgnoreCase);

    // NodeId → the server room id that node is known to be. Reverse of
    // _serverRoomIndex, fed by the same three writers (rebuild, stamp,
    // session-learn). Powers the srv-veto in OnRoomChanged: the fuzzy tiers
    // must not match a node that is known to be a DIFFERENT server room than
    // the block on the wire.
    private readonly Dictionary<int, string> _nodeServerIdIndex = new();

    // lowercased tag → node ids carrying it. Drives #goto @tag nearest-routing
    // (Lich find_nearest_by_tag). Rebuilt by RebuildIndex alongside the others.
    private readonly Dictionary<string, List<int>> _tagIndex = new();

    /// <summary>All tags present in the active zone (lowercased), for UI/feedback.</summary>
    public IReadOnlyCollection<string> KnownTags => _tagIndex.Keys;

    // State between room transitions
    private string  _lastTitle = string.Empty;
    private string  _lastExitKey = string.Empty; // sorted join used for change detection
    private string  _lastDescription = string.Empty; // tracks desc so late-arriving descriptions retry the match
    private string  _lastServerRoomId = string.Empty; // the ONLY delta between identical-looking adjacent rooms

    // Server-id staleness tracking, on DEDICATED fields: Recalculate() force-
    // clears the _last* set to reprocess the same block, and a forced re-resolve
    // must not launder a stale id into a fresh-looking one. DR only sends
    // <nav rm=…> for rooms that have server ids; areas without them (the Astral
    // Plane, live 2026-08-23) deliver full room transitions with NO nav, so
    // IMapperGameState.ServerRoomId silently keeps the id of the last nav'd
    // room. A room delta without a srvid delta therefore means the id belongs
    // to a PREVIOUS room — matching or stamping on it is wrong (tier (a) pinned
    // an entire astral walk to the Phelim's Sanctum node, stale id 1152010
    // answering [NO CHANGE] on every pillar and conduit).
    private string _staleTrackTitle = string.Empty;
    private string _staleTrackExits = string.Empty;
    private string _staleTrackDesc  = string.Empty;
    private string _staleTrackSrvid = string.Empty;
    private bool   _serverIdStale;

    // The server room id the game was reporting when CurrentNode was last
    // placed by the resolver. A re-resolve that finds the placed node among
    // several equal candidates keeps it only while this has not moved on.
    private string _placedServerRoomId = string.Empty;

    // Deferred-record context: the last unmatched room record mode DECLINED to
    // create because the arrival carried no walk evidence (the teleport gate in
    // OnRoomChanged). Consumed by RecordDeferredRoom() when the host's
    // cross-zone auto-detect finds no zone claiming the room; superseded by the
    // next room block.
    private string   _deferredTitle = string.Empty;
    private string   _deferredDesc  = string.Empty;
    private string[] _deferredExits = Array.Empty<string>();
    private string   _deferredSrvid = string.Empty;

    // The movement command that was sent before the last room change fired.
    // _pendingDirection is set when the player typed a compass primitive
    // ("ne", "northwest", "up", "out"…); _pendingMoveCommand carries the raw
    // string for non-compass arcs like "go small alleyway" or "climb trellis"
    // so the graph-walk tier can still find the right destination arc by
    // matching MapExit.MoveCommand.
    private Direction _pendingDirection   = Direction.None;
    private string    _pendingMoveCommand = string.Empty;

    // Compass direction recovered from a movement PHRASE ("swim north" → North).
    // Kept separate from _pendingDirection because it is a MATCHING aid only:
    // feeding it into the arc-authoring path below would record move="north" on
    // a river arc that really needs "swim north", corrupting the map in
    // auto-create mode.
    private Direction _pendingVerbDirection = Direction.None;

    public MapNode?  CurrentNode  { get; private set; }

    /// <summary>
    /// The live server room id (<c>&lt;nav rm="…"/&gt;</c> / streamWindow uid)
    /// for the room the player is currently in, or empty if unknown (WIZ mode,
    /// pre-login). Unlike <see cref="CurrentNode"/>.Id — a mapper node that can
    /// collide across identical-looking rooms (Lava Field, marsh) and stay
    /// pinned — this changes on every physical room the server reports. The
    /// auto-walker uses it as a movement signal so it can pace through
    /// same-description areas the map can't tell apart.
    /// </summary>
    public string CurrentServerRoomId => _state?.ServerRoomId ?? string.Empty;

    public MapZone   ActiveZone   => _zone;
    /// <summary>What <c>#goto</c>, <c>#mapper</c> and a map-panel walk answer while the
    /// mapper is off (Genie 4's wording, pointing at Genie 5's switch).</summary>
    public const string DisabledMessage =
        "Mapper is currently disabled. Turn it back on under [Maps/AutoMapper Settings] or with #config automapper true";

    /// <summary>Record mode (auto-create rooms), from <c>automapperrecord</c>.</summary>
    public bool      IsEnabled    { get; set; } = false;

    /// <summary>
    /// The mapper's master switch: Genie 4's <c>automapper</c> setting (#401).
    /// While off, room changes and sent commands are ignored, as Genie 4 stopped
    /// passing game text and input to its mapper: <see cref="CurrentNode"/> and
    /// the variables mirrored from it keep their last values. Turning it back on
    /// re-resolves the current room at once rather than waiting for a move.
    /// </summary>
    public bool IsTracking
    {
        get => _isTracking;
        set
        {
            if (_isTracking == value) return;
            _isTracking = value;
            if (value) Recalculate();
        }
    }
    private bool _isTracking = true;

    /// <summary>
    /// True when the loaded zone differs in memory from what was last loaded or
    /// saved: Record mode added a room, an arc or an exit stub, or the editor
    /// changed the graph. <c>#mapper reset</c> consults it so a reload from disk
    /// happens whenever nothing unsaved would be lost. Cleared by
    /// <see cref="LoadZone"/> and <see cref="MarkSaved"/>.
    /// </summary>
    public bool HasUnsavedChanges { get; private set; }

    /// <summary>How many structural changes (rooms, arcs, exit stubs, edits)
    /// have been made since the zone was last loaded or saved. Zero whenever
    /// <see cref="HasUnsavedChanges"/> is false. For messages (public #401).</summary>
    public int UnsavedChangeCount { get; private set; }

    /// <summary>The host wrote the active zone to disk: memory matches it again.</summary>
    public void MarkSaved() { HasUnsavedChanges = false; UnsavedChangeCount = 0; }

    /// <summary>A structural change the host has not saved — flag it and repaint.</summary>
    private void MarkChanged()
    {
        HasUnsavedChanges = true;
        UnsavedChangeCount++;
        MapChanged?.Invoke();
    }

    /// <summary>
    /// Display-layer flag: the UI is BROWSING a zone the character isn't
    /// placed in (mapper browse-hold), so <see cref="ActiveZone"/> currently
    /// describes what's on screen, NOT where the character is. Consumers that
    /// feed CHARACTER-scoped state from the active zone — GenieCore's
    /// SyncMapperGlobals ($zoneid/$zonename/$roomid/$roomnote) — must freeze
    /// their last-known values while this is set, or a user browsing the map
    /// mid-travel rewrites $zoneid under a running $zoneid-driven script
    /// (travel.cmd dispatch; found live 2026-08-06 — `#echo $zoneid` printed
    /// the browsed Transports id 998 while the character stood in Dirge).
    /// Set by the App's MapperViewModel alongside its BrowsingZone state.
    /// </summary>
    public bool      ViewIsBrowsing { get; set; }

    /// <summary>
    /// Genie 4 "Allow Duplicate" parity. When true AND <see cref="IsEnabled"/>
    /// (record mode), the fuzzy fingerprint/title match tiers (c)/(e)/(f) are
    /// skipped so a freshly-entered room that merely shares a title+exit
    /// fingerprint with an existing node gets its OWN node instead of being
    /// folded into the existing one. Definitive tiers — server room id (a) and
    /// graph-arc walk (b)/(d) — still match, so genuinely revisiting a known
    /// room via a linked exit does not spawn a duplicate. Off by default
    /// (de-duplication is the right behaviour for almost every zone).
    /// </summary>
    public bool      AllowDuplicateRooms { get; set; } = false;

    /// <summary>
    /// Optional diagnostic sink for room-resolution tracing, wired by
    /// <see cref="GenieCore"/> when <c>#config mapperdebug on</c>. Null (the
    /// default) costs nothing — every call site is null-conditional and the
    /// message strings are only built when a sink is attached.
    ///
    /// <para>This exists because the failure modes here are invisible from the
    /// outside: the player sees "the map stopped following me" whether the
    /// engine suppressed the update, matched the wrong node, or was never given
    /// a room block at all. The trace distinguishes those in one line per server
    /// turn.</para>
    /// </summary>
    public Action<string>? Diagnostics { get; set; }

    public event Action? MapChanged;
    public event Action? CurrentNodeChanged;

    /// <summary>
    /// Raised after <see cref="CurrentNodeChanged"/> when a room update from the
    /// game placed the character in a known room: the moment Genie 4 echoed
    /// "Mapped exits:" (public #497). Unlike <see cref="CurrentNodeChanged"/> it
    /// does not fire for a zone load, a node removal or a renumbering.
    /// </summary>
    public event Action? RoomLocated;

    /// <summary>
    /// Raised when walking an arc from the last room reached a room whose title
    /// matches but whose stored descriptions don't include the live one: Genie
    /// 4's "Room description mismatch #id" (public #391). The room is still
    /// matched. Not raised when the map holds no description for the room or
    /// the live description hasn't arrived.
    /// </summary>
    public event Action<MapNode>? DescriptionMismatch;
    /// <summary>
    /// Raised when the engine can't find the current room in the active zone
    /// (lookup-only mode). The controller should try loading a different zone
    /// that contains the room. The payload carries everything the controller
    /// needs to look up the right zone without having to ask the player to
    /// pick:
    /// <list type="bullet">
    ///   <item><c>serverRoomId</c> — from <c>&lt;nav rm="..."/&gt;</c>;
    ///         the strongest signal but only present once the community has
    ///         populated <c>server_id</c> attributes in the zone XMLs.</item>
    ///   <item><c>title</c> — the room title, used together with exits to
    ///         compute a <see cref="MapFingerprint"/> fallback for old maps
    ///         that don't carry server ids yet.</item>
    ///   <item><c>exits</c> — the visible compass exits at the time the
    ///         match failed. Combined with title via <see cref="MapFingerprint"/>
    ///         this is unique enough to pick the right zone for the vast
    ///         majority of rooms.</item>
    /// </list>
    /// </summary>
    public event Action<string, string, IReadOnlyCollection<string>>? RoomNotFoundInZone;

    /// <summary>
    /// Host-supplied: (serverRoomId, title, exits) → true when ANOTHER local zone
    /// already contains this room. Lets record mode tell a teleport that rides a
    /// movement verb (<c>go moongate</c>, <c>enter portal</c>) from walking into
    /// virgin territory: the former must switch zones, not seed an orphan node
    /// into the zone the character just left. Null → no cross-zone knowledge.
    /// </summary>
    public Func<string, string, IReadOnlyCollection<string>, bool>? ForeignRoomProbe { get; set; }

    /// <summary>
    /// Host-supplied (#426): zone file name (no extension, e.g.
    /// <c>Map66_Shard_to_Gondola_Area</c>) → that zone, or null to stay put
    /// (missing file, or it is already the active zone). When set, a room
    /// update that lands on a boundary stub (<see cref="MapNode.IsCrossZone"/>)
    /// loads the stub's zone and re-resolves there in the same update, so
    /// <c>$zoneid</c>/<c>$roomid</c> already name the new zone when a script
    /// reacts to the arrival. Called on the thread that delivers room updates.
    /// </summary>
    public Func<string, MapZone?>? LinkedZoneLoader { get; set; }

    /// <summary>
    /// Raised just before the engine switches to a stub's zone
    /// (see <see cref="LinkedZoneLoader"/>), with the zone file name and the
    /// zone it is about to load, so the host's view can follow without
    /// loading the file again.
    /// </summary>
    public event Action<string, MapZone>? LinkedZoneFollowing;

    /// <summary>
    /// The live room is on the loaded map but more than one node fits it
    /// equally (same title and exits, nothing to tell them apart), so
    /// <see cref="CurrentNode"/> was cleared rather than guessed (public #407).
    /// Arguments: room title, ids of the nodes that fit. Unlike
    /// <see cref="RoomNotFoundInZone"/> this is not a request to find another
    /// zone. The position re-locks on the next room that resolves.
    /// </summary>
    public event Action<string, IReadOnlyList<int>>? RoomAmbiguousInZone;

    /// <summary>
    /// The engine is sure which server room a node is, and the node has no
    /// <c>server_id</c> on file (public #499). Arguments: the zone, the node,
    /// the server room id. Raised once per node per zone load, in every mode;
    /// nothing on the map is changed. <see cref="ServerRoomIdCollector"/> keeps
    /// these so they can be written into the map files.
    ///
    /// <para>"Sure" is stricter than the session's own learning, because an id
    /// on file outranks everything else. The placement must not rest on a text
    /// guess anywhere along the way: it starts at a room with an id on file, or
    /// at the only room of its title on the map when its exits and description
    /// match too, and it carries from one room to the next only along a link
    /// of the map that the move just walked. Any other match (a description
    /// tiebreak, a reverse link, a placement by hand) ends it until the next
    /// such room.</para>
    /// </summary>
    public event Action<MapZone, MapNode, string>? ServerRoomIdLearned;

    // The node whose placement is sure in the sense above, or null.
    private int? _certainNodeId;
    // Nodes already reported through ServerRoomIdLearned since the last index rebuild.
    private readonly HashSet<int> _certainLearned = new();

    // True while FollowLinkedZone's own LoadZone re-resolves, so a stub in the
    // new zone can't bounce the engine straight back.
    private bool _followingLink;

    public AutoMapperEngine(MapZone zone)
    {
        _zone = zone;
        RebuildIndex();
    }

    // ── Public API ──────────────────────────────────────────────────────────

    public void Attach(IMapperGameState state)
    {
        _state = state;
        state.StateChanged += OnStateChanged;
    }

    /// <summary>The last command sent to the game (first of a ';' chain), kept until the
    /// next one. Lets the host tell, when the zone changes, whether that move went
    /// through a portal (see <see cref="PortalOriginTracker"/>).</summary>
    public string LastSentCommand { get; private set; } = string.Empty;

    /// <summary>
    /// Called by the command intercept layer before each command reaches the
    /// server. Tracks the most recently sent movement so the engine's
    /// tier (b) graph walk can resolve where the next room transition lands.
    /// Runs regardless of <see cref="IsEnabled"/> — direction context is just
    /// as important for lookup-only matching as it is for auto-creation
    /// (without it, ambiguous fingerprints can't be disambiguated by
    /// "I just moved NE from this node").
    /// </summary>
    public void OnCommandSent(string rawCommand)
    {
        if (!_isTracking) return;
        // Strip leading/trailing whitespace; handle semicolon-separated commands
        // by looking at the first token only.
        var first = rawCommand.Split(';')[0].Trim();
        if (first.Length == 0) return;
        LastSentCommand = first;

        var dir = DirectionHelper.Parse(first);
        if (dir != Direction.None)
        {
            // Compass / cardinal primitive — graph walk matches by Direction.
            _pendingDirection   = dir;
            _pendingMoveCommand = string.Empty;
        }
        else
        {
            // Non-compass movement — "go small alleyway", "climb trellis",
            // "swim river", etc. Stash the raw command so graph walk can
            // match arc.MoveCommand exactly.
            _pendingDirection   = Direction.None;
            _pendingMoveCommand = first;

            // "swim north" / "go se" also carry a usable compass bearing. Keep
            // it for matching so the graph walk works even when the community
            // map authored the arc as a bare "north" (or vice versa) — that
            // mismatch is what froze the Segoltha crossing live.
            MoveVerb.TryGetCompassTarget(first, out _pendingVerbDirection);
        }
    }

    /// <summary>
    /// Load a zone and re-resolve the current room in it. <paramref name="arrivalHint"/> is
    /// the boundary stub the character was standing on in the zone they just left (a copy
    /// of this zone's room, carrying a note that named this zone). When several rooms here
    /// look identical, its non-compass exits pick the right one — "The Strand, Sandy
    /// Path" exists twice in the Crossing, and only one has the stub's `go meeting portal`.
    /// The hint is used for that first resolution only.
    /// </summary>
    public void LoadZone(MapZone zone, MapNode? arrivalHint = null)
    {
        _zone = zone;
        _certainNodeId = null;      // node ids are per zone
        _zoneEverLoaded = true;
        HasUnsavedChanges = false; UnsavedChangeCount = 0;
        RebuildIndex();
        CurrentNode = null;
        CurrentNodeChanged?.Invoke();
        MapChanged?.Invoke();
        _arrivalHint = arrivalHint;
        try { Recalculate(); }
        finally { _arrivalHint = null; }
    }

    private MapNode? _arrivalHint;

    /// <summary>Non-compass exit commands of a node, normalised — the part of a room's identity
    /// the compass fingerprint leaves out.</summary>
    private static HashSet<string> NonCompassVerbs(MapNode n) =>
        n.Exits.Where(e => e.Direction == Direction.None && !string.IsNullOrEmpty(e.MoveCommand))
               .Select(e => MoveVerb.Normalize(e.MoveCommand).ToLowerInvariant())
               .ToHashSet();

    /// <summary>True when the candidate has every non-compass exit the arrival stub has
    /// (and the stub has at least one to go by).</summary>
    private bool MatchesArrivalHint(MapNode candidate)
    {
        if (_arrivalHint is null) return false;
        var want = NonCompassVerbs(_arrivalHint);
        return want.Count > 0 && want.IsSubsetOf(NonCompassVerbs(candidate));
    }

    /// <summary>
    /// True once <see cref="LoadZone"/> has run at least once this session —
    /// from a community file, an app-layer cross-zone auto-detect, or the
    /// player's own "New Zone". False only while the engine is still sitting
    /// on the empty placeholder <see cref="MapZone"/> it was constructed
    /// with. See the auto-create branch in <see cref="OnRoomChanged"/> for
    /// why this distinction matters.
    /// </summary>
    private bool _zoneEverLoaded;

    /// <summary>
    /// Force a re-evaluation of the current room from the latest IMapperGameState,
    /// even if title/exits haven't changed since the last check. Used after
    /// loading a zone or when the user issues #goto and CurrentNode is null.
    /// </summary>
    public void Recalculate()
    {
        if (_state is null) return;
        _lastTitle        = string.Empty;
        _lastExitKey      = string.Empty;
        _lastDescription  = string.Empty;
        _lastServerRoomId = string.Empty;
        OnStateChanged();
    }

    /// <summary>
    /// Re-resolve the current room from scratch (<c>#mapper reset</c>, Genie 3/4
    /// parity). Clears <see cref="CurrentNode"/> FIRST so the graph-walk /
    /// reverse-arc / fingerprint tiers can't bias back to a wrong node, then
    /// re-runs the resolver against the latest room data — letting an ambiguous
    /// same-title/description room re-lock by server id or a clean fingerprint
    /// match without the player having to move. Unlike Genie 4 we do NOT clear
    /// the loaded map (the mapper is lookup-only by default); only the location
    /// is re-resolved. Fires <see cref="CurrentNodeChanged"/> via the re-resolve
    /// so the UI + script globals refresh.
    /// </summary>
    public void Reset()
    {
        CurrentNode = null;
        Recalculate();
    }

    /// <summary>
    /// Put the character in room <paramref name="id"/> of the loaded map on
    /// the user's say-so: Genie 4's <c>#mapper roomid &lt;N&gt;</c> (public #610).
    /// It is for the rooms the resolver cannot tell apart (same title,
    /// description and exits, no server id on the map), which it reports as
    /// ambiguous rather than guess. Once placed, the walk from here follows the
    /// map's links, and a <c>look</c> in the same room keeps the placement.
    ///
    /// <para>Unlike Genie 4 this does not take any number it is given. Room
    /// numbers differ between copies of a map, and the usual caller is a
    /// trigger written years ago for another copy, so a number that cannot be
    /// right is refused:</para>
    /// <list type="bullet">
    /// <item>the room's title is not the title of the room the game shows;</item>
    /// <item>the room is known to be a different game room (its server id,
    /// from the map or learned this session, is not the live one);</item>
    /// <item>the live server id is already known to belong to another room.</item>
    /// </list>
    ///
    /// <para>Nothing on the map changes, and nothing is learned from it: a
    /// wrong placement is gone at the next room the resolver is sure of.</para>
    /// </summary>
    /// <returns>Null when placed; otherwise why not, as a sentence.</returns>
    public string? PlaceAt(int id)
    {
        if (!_zone.Nodes.TryGetValue(id, out var node))
            return $"No room {id} in '{_zone.Name}'.";

        var liveTitle = _state?.RoomTitle ?? string.Empty;
        if (liveTitle.Length > 0 && !string.Equals(node.Title, liveTitle, StringComparison.OrdinalIgnoreCase))
            return $"Room {id} is '{node.Title}', and the game shows '{liveTitle}'. Not moved.";

        var liveId = _serverIdStale ? string.Empty : _state?.ServerRoomId ?? string.Empty;
        if (liveId.Length > 0)
        {
            var known = !string.IsNullOrEmpty(node.ServerRoomId) ? node.ServerRoomId
                      : _nodeServerIdIndex.TryGetValue(node.Id, out var learned) ? learned : string.Empty;
            if (known.Length > 0 && !string.Equals(known, liveId, StringComparison.OrdinalIgnoreCase))
                return $"Room {id} is a different room of that name (game room {known}; you are in {liveId}). Not moved.";
            if (_serverRoomIndex.TryGetValue(liveId, out var owner) && owner != id && _zone.Nodes.ContainsKey(owner))
                return $"The game's room id says you are in room {owner}, not {id}. Not moved.";
        }

        // Whatever move was pending belonged to the placement this replaces.
        _pendingDirection     = Direction.None;
        _pendingMoveCommand   = string.Empty;
        _pendingVerbDirection = Direction.None;
        _deferredTitle        = string.Empty;

        Diagnostics?.Invoke($"[mapper]   -> {DescribeCurrent()} => #{node.Id} via roomid (placed by hand)");
        _certainNodeId = null;      // the user's word, not evidence to write to a map
        CurrentNode = node;
        _placedServerRoomId = _state?.ServerRoomId ?? string.Empty;
        CurrentNodeChanged?.Invoke();
        RoomLocated?.Invoke();
        return null;
    }

    public MapZone NewZone(string name)
    {
        var zone = new MapZone { Name = name };
        LoadZone(zone);
        return zone;
    }

    /// <summary>
    /// Create the node record mode deferred because the arrival carried no
    /// walk evidence (the teleport gate in OnRoomChanged). Called by the
    /// host's RoomNotFoundInZone handler once the cross-zone auto-detect
    /// finds no zone claiming the room. No-op unless auto-create is on, a
    /// deferred room is pending, and the player is still standing in it.
    /// The node is an orphan by design — a teleport arrival has no walked
    /// arc to author. Returns true when a node was created.
    /// </summary>
    public bool RecordDeferredRoom()
    {
        if (!IsEnabled || _deferredTitle.Length == 0 || _state is null) return false;
        if (!string.Equals(_state.RoomTitle, _deferredTitle, StringComparison.Ordinal)) return false;

        var node = new MapNode
        {
            Id           = NextNodeId(),
            Title        = _deferredTitle,
            Description  = _deferredDesc,
            ServerRoomId = _deferredSrvid,
        };
        AssignCoordinates(node, null, Direction.None);
        _zone.Nodes[node.Id] = node;

        var fp = MapFingerprint.Compute(_deferredTitle, _deferredExits);
        if (!_fingerprintIndex.TryGetValue(fp, out var fpList))
            _fingerprintIndex[fp] = fpList = new List<int>();
        fpList.Add(node.Id);

        if (!string.IsNullOrEmpty(_deferredSrvid) &&
            _serverRoomIndex.TryAdd(_deferredSrvid, node.Id))
            _nodeServerIdIndex.TryAdd(node.Id, _deferredSrvid);

        foreach (var exitStr in _deferredExits)
        {
            var dir = DirectionHelper.Parse(exitStr);
            if (dir != Direction.None && node.GetExit(dir) is null)
                node.Exits.Add(new MapExit { Direction = dir, MoveCommand = exitStr });
        }

        _deferredTitle = string.Empty;
        CurrentNode = node;
        _placedServerRoomId = _state?.ServerRoomId ?? string.Empty;
        Diagnostics?.Invoke(
            $"[mapper]   -> (deferred) => #{node.Id} via new-node " +
            "(host confirmed: no other zone claims this room)");
        CurrentNodeChanged?.Invoke();
        RoomLocated?.Invoke();
        MarkChanged();
        return true;
    }

    // ── Manual editor operations (Genie 4 AutoMapper toolbar parity) ──────────
    // These mutate the active zone directly from the UI editor rather than from
    // the live game stream. Each keeps the fingerprint / server-id indexes
    // consistent (via RebuildIndex) and fires MapChanged so the canvas repaints.

    /// <summary>
    /// Delete a node and scrub every arc that pointed at it (Genie 4
    /// "Remove Selected Nodes/Labels"). If the deleted node was the current
    /// room, CurrentNode is cleared. No-op when the id isn't present.
    /// </summary>
    public bool RemoveNode(int id)
    {
        if (!_zone.Nodes.Remove(id)) return false;

        // Drop any dangling arcs that referenced the removed node so the
        // exported XML stays self-consistent (Genie 4 leaves dead arcs; we
        // prefer a clean graph for the weighted pathfinder).
        foreach (var n in _zone.Nodes.Values)
            n.Exits.RemoveAll(e => e.DestinationId == id);

        if (CurrentNode?.Id == id)
        {
            CurrentNode = null;
            CurrentNodeChanged?.Invoke();
        }

        RebuildIndex();
        MarkChanged();
        return true;
    }

    /// <summary>
    /// Add a room by hand at a map position (the map editor's "Add Room Here").
    /// Unlike the recorder it needs no walk evidence: the room is created
    /// unlinked, on the given floor, with an optional server room id so the
    /// tracker can find it by thumbprint. Keeps the lookup indexes consistent
    /// and fires <see cref="MapChanged"/>. The new node is returned.
    /// </summary>
    public MapNode AddNode(string title, int pixelX, int pixelY, int z, string? serverRoomId = null)
    {
        var node = new MapNode
        {
            Id           = NextNodeId(),
            Title        = string.IsNullOrWhiteSpace(title) ? "New Room" : title.Trim(),
            PixelX       = pixelX,
            PixelY       = pixelY,
            Z            = z,
            ServerRoomId = serverRoomId?.Trim() ?? string.Empty,
        };
        _zone.Nodes[node.Id] = node;
        RebuildIndex();
        MarkChanged();
        return node;
    }

    /// <summary>
    /// Connect two rooms of the active zone by hand (the map editor's "Link to…").
    /// Creates — or, when <paramref name="from"/> already has an exit with that
    /// verb, re-points — the exit <c>from --verb--&gt; to</c>. With
    /// <paramref name="addReturn"/> it also creates <c>to --back--&gt; from</c>, where
    /// the return verb is <paramref name="returnVerb"/> or, for a compass verb,
    /// the opposite direction; a non-compass verb with no return verb gets no
    /// return exit. This is an explicit author action, so unlike the recorder
    /// it may replace an existing destination. Returns null when the link is
    /// not possible (same room, blank verb, or a room outside the zone).
    /// </summary>
    public (MapExit Forward, MapExit? Back)? LinkRooms(
        MapNode from, MapNode to, string verb, bool addReturn, string? returnVerb = null)
    {
        verb = (verb ?? string.Empty).Trim();
        if (verb.Length == 0 || from.Id == to.Id) return null;
        if (!_zone.Nodes.ContainsKey(from.Id) || !_zone.Nodes.ContainsKey(to.Id)) return null;

        var forward = SetExit(from, verb, to.Id);

        MapExit? back = null;
        if (addReturn)
        {
            var retVerb = (returnVerb ?? string.Empty).Trim();
            if (retVerb.Length == 0 &&
                DirectionHelper.Parse(verb) is var d && d != Direction.None &&
                DirectionHelper.Opposite.TryGetValue(d, out var opp) && opp != Direction.None)
                retVerb = opp.ToString().ToLowerInvariant();
            if (retVerb.Length > 0) back = SetExit(to, retVerb, from.Id);
        }

        RebuildIndex();
        MarkChanged();
        return (forward, back);
    }

    private static MapExit SetExit(MapNode node, string verb, int destinationId)
    {
        var dir = DirectionHelper.Parse(verb);
        var exit = dir != Direction.None
            ? node.GetExit(dir)
            : node.Exits.FirstOrDefault(e => e.Direction == Direction.None &&
                                             MoveCommandMatches(e.MoveCommand, verb));
        if (exit is null)
        {
            exit = new MapExit { Direction = dir };
            node.Exits.Add(exit);
        }
        exit.MoveCommand    = verb;
        exit.ExitToken      = verb;
        exit.DestinationId  = destinationId;
        exit.RawDestination = string.Empty;
        return exit;
    }

    /// <summary>
    /// Renumber every node to a dense 1..N sequence in ascending current-id
    /// order, remapping all arc destinations to match (Genie 4 "Reset Map IDs").
    /// Preserves the current-room selection across the renumber. Useful after a
    /// lot of add/remove churn leaves the id space sparse.
    /// </summary>
    public void ResetMapIds()
    {
        var ordered = _zone.Nodes.Values.OrderBy(n => n.Id).ToList();
        var remap   = new Dictionary<int, int>(ordered.Count);
        for (int i = 0; i < ordered.Count; i++)
            remap[ordered[i].Id] = i + 1;

        var rebuilt = new Dictionary<int, MapNode>(ordered.Count);
        foreach (var node in ordered)
        {
            node.Id = remap[node.Id];
            foreach (var exit in node.Exits)
                if (exit.DestinationId is { } dest && remap.TryGetValue(dest, out var newDest))
                    exit.DestinationId = newDest;
            rebuilt[node.Id] = node;
        }

        _zone.Nodes = rebuilt;
        RebuildIndex();
        MarkChanged();
        CurrentNodeChanged?.Invoke();   // CurrentNode object is unchanged; its Id moved
    }

    /// <summary>
    /// Signal that node fields affecting the lookup indexes (Title, Exits,
    /// ServerRoomId) were edited in the UI, so the fingerprint / server-id
    /// indexes must be rebuilt and the canvas repainted. Position/Notes/Color
    /// edits don't need this — callers can just bump the render tick.
    /// </summary>
    public void NotifyStructureChanged()
    {
        RebuildIndex();
        MarkChanged();
    }

    // ── Internal ────────────────────────────────────────────────────────────

    private void OnStateChanged()
    {
        if (_state is null || !_isTracking) return;

        var title        = _state.RoomTitle;
        var exits        = _state.Exits;
        var description  = _state.RoomDescription;
        var serverRoomId = _state.ServerRoomId;
        var exitKey      = string.Join(",", exits.Order(StringComparer.OrdinalIgnoreCase));

        // Require at least a title before tracking
        if (string.IsNullOrWhiteSpace(title)) return;

        // Server-id staleness (see the _staleTrack* field comment): a srvid
        // delta marks the id fresh; a room delta WITHOUT one marks it stale —
        // this room never sent a nav, so the id belongs to a previous room.
        // Order matters: when a coalesced block carries both, the srvid delta
        // wins (it arrived with this room).
        {
            bool srvDelta  = serverRoomId.Length > 0 && serverRoomId != _staleTrackSrvid;
            bool roomDelta = title != _staleTrackTitle
                             || exitKey != _staleTrackExits
                             || description != _staleTrackDesc;
            if (srvDelta)       _serverIdStale = false;
            else if (roomDelta) _serverIdStale = true;
            _staleTrackTitle = title;
            _staleTrackExits = exitKey;
            _staleTrackDesc  = description;
            _staleTrackSrvid = serverRoomId;
        }

        // Re-process whenever any of title / exits / description / server room
        // id changes.
        //
        // Description is included because DR's server can deliver the parts
        // of a room transition (title, compass, description, nav) in different
        // orders — if a previous fire failed to match on title alone and we
        // didn't track desc, a later desc-arrival would be silently skipped
        // even though it carries the disambiguating signal the (e) tiebreaker
        // needs.
        //
        // ServerRoomId is included because a corridor of rooms can be identical
        // in ALL THREE of the other fields, making a real move invisible here.
        // The Segoltha River is the worst case in the community maps: eleven
        // "Segoltha River, Midstream" nodes (7, 9, 10, 11, 16-21, 32) share one
        // title, one description, and the full eight-point compass exit set. On
        // a title/exits/desc-only test, `swim north` produced a zero delta, this
        // guard returned, OnRoomChanged never ran, and CurrentNode stayed pinned
        // to whichever room the player entered the water at — freezing $roomid
        // for the entire crossing and hanging every swim script that gates on it.
        // The server id is distinct for each of those rooms, so it is both the
        // strongest "you moved" signal we get and the only one that survives a
        // same-title/same-desc corridor. Note this must gate the EARLY RETURN,
        // not just tier (a): without re-entering OnRoomChanged the graph-walk
        // tier (b) — the only resolver that works when room numbers are off —
        // never runs either, and _pendingDirection goes stale unconsumed.
        bool titleChanged  = title        != _lastTitle;
        bool exitsChanged  = exitKey      != _lastExitKey;
        bool descChanged   = description  != _lastDescription;
        bool roomIdChanged = serverRoomId != _lastServerRoomId
                             && !string.IsNullOrEmpty(serverRoomId);

        // Last resort for an identical-corridor move when the player has room
        // numbers turned OFF: there is then NO observable difference between the
        // two rooms, and the only evidence a move happened is that we sent a
        // movement command and the server answered with a fresh room block. The
        // adapter only raises StateChanged after a nav/compass/room-component
        // event, so a blocked move ("You can't go that way.") emits no room data
        // and never reaches this line.
        //
        // The pending command must be classified before we trust it. GenieCore
        // calls OnCommandSent for EVERY outbound command (GenieCore.cs:1088), not
        // just movement, and `look` re-sends the whole room block — so an
        // unfiltered "something is pending" test would read a look as a move and
        // drift the player up the river.
        //
        // The test is VERB-based (MoveVerb.IsMovementCommand), deliberately not
        // "does this match an authored arc on CurrentNode". An arc-based test
        // fails in exactly the cases that need it: a map that authors the
        // Segoltha arcs as move="north" while the script sends "swim north"
        // matches nothing, and nothing matches at all while CurrentNode is still
        // null. Verb classification is independent of both the map data and our
        // current placement.
        bool movePending = _pendingDirection != Direction.None
                           || MoveVerb.IsMovementCommand(_pendingMoveCommand);

        if (!titleChanged && !exitsChanged && !descChanged && !roomIdChanged && !movePending)
        {
            Diagnostics?.Invoke(
                $"[mapper] SUPPRESSED (no delta) room='{title}' exits='{exitKey}' " +
                $"srvid='{(serverRoomId.Length == 0 ? "-" : serverRoomId)}{(_serverIdStale && serverRoomId.Length > 0 ? " STALE" : "")}' " +
                $"desc={(description.Length == 0 ? "empty" : description.Length + "ch")} " +
                $"pending='{DescribePending()}' at={DescribeCurrent()}");
            return;
        }

        Diagnostics?.Invoke(
            $"[mapper] room block: '{title}' exits='{exitKey}' " +
            $"srvid='{(serverRoomId.Length == 0 ? "-" : serverRoomId)}{(_serverIdStale && serverRoomId.Length > 0 ? " STALE" : "")}' " +
            $"trigger={(titleChanged ? "title " : "")}{(exitsChanged ? "exits " : "")}" +
            $"{(descChanged ? "desc " : "")}{(roomIdChanged ? "srvid " : "")}" +
            $"{(movePending ? "move" : "")}".TrimEnd() +
            $" pending='{DescribePending()}' from={DescribeCurrent()}");

        _lastTitle        = title;
        _lastExitKey      = exitKey;
        _lastDescription  = description;
        _lastServerRoomId = serverRoomId;

        OnRoomChanged(title, description, exits);
        FollowLinkedZone();
    }

    /// <summary>
    /// #426: when the room just resolved is a boundary stub, switch to the
    /// zone its note names and re-resolve there, before this update returns.
    /// Skipped while the view is browsing another map (the character's room
    /// must not drag the view), and while already following.
    /// </summary>
    private void FollowLinkedZone()
    {
        if (CurrentNode is { IsCrossZone: true } stub) TryFollowStub(stub);
    }

    /// <summary>
    /// Switch to the zone <paramref name="stub"/>'s note names and re-resolve
    /// there, with the stub as the arrival hint. False when there is nothing
    /// to follow: browsing, already following, no loader, no <c>.xml</c> note,
    /// or the host can't supply the zone.
    /// </summary>
    private bool TryFollowStub(MapNode stub)
    {
        if (_followingLink || ViewIsBrowsing || LinkedZoneLoader is null) return false;

        string? file = null;
        foreach (var token in stub.Notes.Split('|'))
        {
            var t = token.Trim();
            if (t.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                file = Path.GetFileNameWithoutExtension(t);
                break;
            }
        }
        if (string.IsNullOrEmpty(file)) return false;

        var zone = LinkedZoneLoader(file);
        if (zone is null) return false;

        Diagnostics?.Invoke($"[mapper]   -> stub #{stub.Id} links to '{file}'; switching zones");
        LinkedZoneFollowing?.Invoke(file, zone);
        _followingLink = true;
        // Record ends at a map load, as in Genie 4 (public #401): the arrival
        // room is resolved in the new map, never recorded into it. The host
        // mirrors this to its Record toggle when it shows the zone.
        IsEnabled = false;
        try { LoadZone(zone, stub); }
        finally { _followingLink = false; }
        return true;
    }

    /// <summary>
    /// The room couldn't be placed in the active zone. Walking through a gate
    /// with no arc onto its boundary stub ends here rather than on the stub,
    /// so a stub with this title is tried first: its note names the zone the
    /// room belongs to, and following it now keeps <c>$zoneid</c> right for
    /// the script's next line, as landing on the stub does (#426). With no
    /// such stub the placement is cleared and the host is asked for a zone.
    /// </summary>
    private void SignalRoomNotFound(string serverRoomId, string title, IReadOnlyCollection<string> exits)
    {
        if (!string.IsNullOrWhiteSpace(title))
            foreach (var n in _zone.Nodes.Values)
                if (n.IsCrossZone &&
                    string.Equals(n.Title, title, StringComparison.OrdinalIgnoreCase) &&
                    TryFollowStub(n))
                    return;

        CurrentNode = null;
        CurrentNodeChanged?.Invoke();
        RoomNotFoundInZone?.Invoke(serverRoomId, title, exits);
    }

    /// <summary>
    /// Why the room the game last sent did not match the loaded map, for a map
    /// author (public #391): the map's closest rooms, the one stamped with the
    /// live server room id first, then rooms with the same title (cross-zone
    /// stubs left out), each with its exits beside the live ones and whether its
    /// description matches. Null when the map has no such room, which is the
    /// normal case for a room that simply isn't mapped.
    /// </summary>
    public string? DescribeMiss(int maxCandidates = 3)
    {
        if (_state is null) return null;
        var title = _state.RoomTitle?.Trim() ?? string.Empty;
        if (title.Length == 0) return null;
        var srv  = _state.ServerRoomId ?? string.Empty;
        var desc = _state.RoomDescription ?? string.Empty;

        var bySrv = srv.Length > 0 && _serverRoomIndex.TryGetValue(srv, out var srvId) &&
                    _zone.Nodes.TryGetValue(srvId, out var srvNode)
            ? srvNode : null;
        var candidates = new List<MapNode>();
        if (bySrv is not null) candidates.Add(bySrv);
        candidates.AddRange(_zone.Nodes.Values
            .Where(n => !n.IsCrossZone && n != bySrv &&
                        n.Title.Trim().Equals(title, StringComparison.OrdinalIgnoreCase))
            .OrderBy(n => n.Id));
        if (candidates.Count == 0) return null;

        var live = ExitNames(_state.Exits.Select(DirectionHelper.Parse));
        var parts = candidates.Take(maxCandidates).Select(n =>
        {
            var mapped = ExitNames(n.Exits.Select(e => e.Direction));
            var exits  = mapped == live
                ? $"exits match: {live}"
                : $"exits on the map: {mapped} — here: {live}";
            var descNote = n.Descriptions.All(string.IsNullOrEmpty) ? "no description on the map"
                         : desc.Length == 0                         ? "description not seen yet"
                         : DescriptionMatches(n, desc)              ? "description matches"
                         :                                            "description differs";
            var srvNote = n == bySrv && !n.Title.Trim().Equals(title, StringComparison.OrdinalIgnoreCase)
                ? $"same server room id, titled \"{n.Title}\"; " : "";
            return $"#{n.Id} ({srvNote}{exits}; {descNote})";
        });
        var more = candidates.Count > maxCandidates ? $", and {candidates.Count - maxCandidates} more" : "";
        return $"[mapper] Room \"{title}\" not matched in '{_zone.Name}'. Nearest: {string.Join(", ", parts)}{more}.";

        static string ExitNames(IEnumerable<Direction> dirs)
        {
            var names = dirs.Where(d => d != Direction.None).Distinct().Order()
                            .Select(d => d.ToString().ToLowerInvariant()).ToList();
            return names.Count == 0 ? "none" : string.Join(", ", names);
        }
    }

    /// <summary>
    /// True when the live room text is one of the node's stored descriptions.
    /// A Genie 4 map room may carry several (day/night, seasonal, post-event);
    /// Genie 4's <c>Node.Compare</c> accepted any of them, and so must we
    /// (public #407). Compared on the first 80 characters, ignoring case, which
    /// tolerates trailing variations in the room text.
    /// </summary>
    internal static bool DescriptionMatches(MapNode candidate, string liveDescription)
    {
        if (string.IsNullOrEmpty(liveDescription)) return false;
        var live = liveDescription.AsSpan(0, Math.Min(80, liveDescription.Length));
        foreach (var stored in candidate.Descriptions)
        {
            if (string.IsNullOrEmpty(stored)) continue;
            if (live.Equals(stored.AsSpan(0, Math.Min(80, stored.Length)), StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>The node's compass exits — the part of a room the live
    /// "Obvious paths" line can be compared with.</summary>
    private static HashSet<Direction> CompassDirs(MapNode n) =>
        n.Exits.Select(e => e.Direction).Where(d => d != Direction.None).ToHashSet();

    private string DescribePending() =>
        _pendingDirection != Direction.None
            ? _pendingDirection.ToString().ToLowerInvariant()
            : _pendingMoveCommand.Length > 0 ? _pendingMoveCommand : "-";

    /// <summary>
    /// The command the next room block will be attributed to: a compass
    /// primitive ("up", "northeast") or the raw non-compass send ("climb massive
    /// stairway"); empty when nothing is pending. Read-only — what
    /// <see cref="OnCommandSent"/> last recorded, as the <c>#config mapperdebug</c>
    /// trace prints it. Every send sink must feed <see cref="OnCommandSent"/>, or
    /// a refused move stays here and the next arrival authors a phantom arc.
    /// </summary>
    public string PendingMove =>
        _pendingDirection != Direction.None
            ? _pendingDirection.ToString().ToLowerInvariant()
            : _pendingMoveCommand;

    private string DescribeCurrent() =>
        CurrentNode is { } n ? $"#{n.Id}" : "(unplaced)";

    private void OnRoomChanged(string title, string description, IReadOnlyCollection<string> exits)
    {
        var fingerprint     = MapFingerprint.Compute(title, exits);
        // A stale id (room delta with no nav — see _staleTrack*) is treated as
        // absent: tier (a), the srv-veto, and every stamping site below already
        // guard the empty string, so this one substitution disarms them all.
        var serverRoomId    = _serverIdStale ? string.Empty : _state?.ServerRoomId ?? string.Empty;
        var prevNode        = CurrentNode;
        var usedDir         = _pendingDirection;
        var usedMoveCommand = _pendingMoveCommand;
        var usedVerbDir     = _pendingVerbDirection;

        // Always clear pending movement after consuming it.
        _pendingDirection     = Direction.None;
        _pendingMoveCommand   = string.Empty;
        _pendingVerbDirection = Direction.None;

        // Direction used for MATCHING only (tiers b / c-adjacency / d). Falls
        // back to the bearing parsed out of a movement phrase. The arc-authoring
        // and exit-linking code below deliberately keeps using usedDir, so a
        // recorded "swim north" never degrades into an arc that says "north".
        var matchDir = usedDir != Direction.None ? usedDir : usedVerbDir;

        // Every new room block supersedes any pending deferred record — the
        // player has moved on, so the host must not create the stale one.
        _deferredTitle = string.Empty;

        bool zoneChanged = false;

        // "Allow Duplicate" gate: when the user has opted into duplicates while
        // recording, skip the fuzzy fingerprint/title tiers (c)/(e)/(f) so a
        // new room sharing a fingerprint creates its own node. Definitive tiers
        // (server-id, graph-arc) below are unaffected.
        bool allowFuzzy = !(IsEnabled && AllowDuplicateRooms);

        // ── 1. Find the node ─────────────────────────────────────────────────
        // Priority:
        //   a) Server room ID (definitive if present)
        //   b) Graph walk: follow linked arc from previous node in the
        //      movement direction and verify the destination title matches
        //   c) Fingerprint index (title + exits)
        //   d) Reverse-arc search: find a node matching the fingerprint that
        //      has a reverse exit linking back to prevNode
        //   e) Description tiebreaker among all nodes with the same title
        //      (any stored description of the node)
        //   f) Title + exits: the one same-title room with this exit set, or
        //      failing that the one that shares an exit; several = ambiguous
        //   g) Create new (if mapper enabled) or signal zone miss

        MapNode? node = null;

        // True when the match came from a tier that is grounded in the arc graph
        // (b / c-adjacency / d) rather than a fuzzy text guess. Only these are
        // trustworthy enough to teach the tier (a) server-id index — see the
        // learn block after the tier cascade.
        bool graphGrounded = false;

        // Which tier resolved the room, for the #config mapperdebug trace.
        string tier = "none";

        // Set when several nodes fit the live room equally well and nothing
        // tells them apart. Ignored if a later tier resolves the room; if none
        // does, the position is reported unknown (see the ambiguity block after
        // the cascade).
        List<MapNode>? ambiguous = null;

        // Server-id contradiction veto for the text-based tiers below. Tier (a)
        // treats the server id as definitive, so the contrapositive must hold
        // too: a candidate already known to be a DIFFERENT server room —
        // stamped on the map or learned earlier this session — cannot be this
        // room, however well its text matches. Without this, two adjacent
        // same-fingerprint rooms collapse onto one node: Leth Deriel has twin
        // 'Liyos Approach' rooms (srvid 100075/100076, identical title and
        // nw/se exits) and recording through them dropped the second room.
        bool srvVetoed = false;
        bool ContradictsServerId(MapNode cand)
        {
            if (string.IsNullOrEmpty(serverRoomId)) return false;
            if (!_nodeServerIdIndex.TryGetValue(cand.Id, out var known) ||
                string.IsNullOrEmpty(known) ||
                known.Equals(serverRoomId, StringComparison.OrdinalIgnoreCase))
                return false;
            srvVetoed = true;
            return true;
        }

        // (a) Server room ID — definitive match
        if (!string.IsNullOrEmpty(serverRoomId) &&
            _serverRoomIndex.TryGetValue(serverRoomId, out var srvId) &&
            _zone.Nodes.TryGetValue(srvId, out var srvNode))
        {
            node = srvNode;
            tier = "a:server-id";
        }

        // (b) Graph walk: if we know where we were and which movement command
        //     was used, follow the linked arc and verify the destination
        //     title matches. Two flavours:
        //       - Compass direction ("ne", "northwest") → match arc.Direction
        //       - Non-compass ("go small alleyway", "climb trellis") →
        //         match arc.MoveCommand exactly. Both flavours of move are
        //         common in DR; the importer preserves both pieces of data.
        if (node is null && prevNode != null)
        {
            MapExit? arc = null;
            if (matchDir != Direction.None)
            {
                arc = prevNode.GetExit(matchDir);
            }
            else if (!string.IsNullOrEmpty(usedMoveCommand))
            {
                arc = FindArcByCommand(prevNode, usedMoveCommand);
            }

            if (arc?.DestinationId is { } destId &&
                _zone.Nodes.TryGetValue(destId, out var arcDest) &&
                arcDest.Title.Equals(title, StringComparison.OrdinalIgnoreCase) &&
                !ContradictsServerId(arcDest))
            {
                node = arcDest;
                graphGrounded = true;
                tier = "b:graph-walk";
                if (!string.IsNullOrEmpty(description) &&
                    arcDest.Descriptions.Any(d => !string.IsNullOrEmpty(d)) &&
                    !DescriptionMatches(arcDest, description))
                    DescriptionMismatch?.Invoke(arcDest);
            }
        }

        // (c) Fingerprint index (title + cardinal exits). When the fingerprint
        //     resolves to a single node we use it directly. When multiple nodes
        //     share the fingerprint — the common case in dense cities like
        //     Old Throne City where many rooms have identical titles and exit
        //     sets — we disambiguate:
        //
        //       1. Prefer a candidate reachable from prevNode via usedDir
        //          (graph adjacency — strongest signal when the player just
        //          moved in a known direction).
        //       2. Otherwise prefer a candidate whose description matches the
        //          live room description.
        //       3. If neither narrows it down, skip tier (c) entirely and let
        //          tiers (d)/(e)/(f) take over. Picking the first candidate
        //          would lock in a wrong match that then cascades — once
        //          CurrentNode is wrong, every subsequent move's tier (b)
        //          graph walk runs from the wrong room and stays wrong.
        if (node is null && allowFuzzy && _fingerprintIndex.TryGetValue(fingerprint, out var candidateIds))
        {
            // Drop candidates the srv-veto rules out before any disambiguation —
            // a "unique" fingerprint hit that is really a different server room
            // must not win here (nor be picked by adjacency/desc below).
            if (!string.IsNullOrEmpty(serverRoomId))
                candidateIds = candidateIds.Where(id =>
                    _zone.Nodes.TryGetValue(id, out var cn) && !ContradictsServerId(cn)).ToList();

            if (candidateIds.Count == 1)
            {
                _zone.Nodes.TryGetValue(candidateIds[0], out node);
                if (node != null) tier = "c:fingerprint-unique";
            }
            else
            {
                // Disambiguation 1: graph adjacency from prevNode. Try the
                // compass arc first; fall back to MoveCommand matching for
                // "go X" / "climb X" non-compass arcs.
                if (prevNode != null)
                {
                    MapExit? fwd = null;
                    if (matchDir != Direction.None)
                        fwd = prevNode.GetExit(matchDir);
                    else if (!string.IsNullOrEmpty(usedMoveCommand))
                        fwd = FindArcByCommand(prevNode, usedMoveCommand);

                    if (fwd?.DestinationId is { } destId && candidateIds.Contains(destId)
                        && _zone.Nodes.TryGetValue(destId, out var graphHit))
                    {
                        node = graphHit;
                        graphGrounded = true;
                        tier = "c:fingerprint+adjacency";
                    }
                }

                // Disambiguation 1b: the boundary stub we just came through. Its non-compass
                // exits (a portal, a gate) say which of several identical rooms this is.
                if (node is null && _arrivalHint is not null)
                {
                    var byHint = candidateIds
                        .Where(id => _zone.Nodes.TryGetValue(id, out var hc) && MatchesArrivalHint(hc))
                        .ToList();
                    if (byHint.Count == 1 && _zone.Nodes.TryGetValue(byHint[0], out var hintHit))
                    {
                        node = hintHit;
                        tier = "c:fingerprint+stub";
                    }
                }

                // Disambiguation 2: description match against EVERY stored
                // description of the candidate (day/night/seasonal variants,
                // public #407). Only a UNIQUE hit wins: twins that share title,
                // exits and text cannot be told apart here, and picking the
                // first one is a confident wrong answer.
                if (node is null && !string.IsNullOrEmpty(description))
                {
                    var byDesc = new List<MapNode>();
                    foreach (var id in candidateIds)
                        if (_zone.Nodes.TryGetValue(id, out var cand) && DescriptionMatches(cand, description))
                            byDesc.Add(cand);
                    if (byDesc.Count == 1) { node = byDesc[0]; tier = "c:fingerprint+desc"; }
                    else if (byDesc.Count > 1) ambiguous = byDesc;
                }
                // If still ambiguous, fall through — never blindly pick the
                // first candidate. Tiers (d)/(e)/(f) try other heuristics.
            }
        }

        // (d) Reverse-arc search: among all nodes with matching title, find one
        //     that has a reverse exit linking back to prevNode.
        if (node is null && prevNode != null && matchDir != Direction.None &&
            DirectionHelper.Opposite.TryGetValue(matchDir, out var oppDir))
        {
            foreach (var candidate in _zone.Nodes.Values)
            {
                if (!candidate.Title.Equals(title, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (ContradictsServerId(candidate)) continue;
                var backArc = candidate.GetExit(oppDir);
                if (backArc?.DestinationId == prevNode.Id)
                { node = candidate; graphGrounded = true; tier = "d:reverse-arc"; break; }
            }
        }

        // (e)/(f) Fuzzy title tiers. Both work over the rooms that share the
        //     live title and are not ruled out by the server id.
        if (node is null && allowFuzzy && !string.IsNullOrEmpty(title))
        {
            var sameTitle = _zone.Nodes.Values
                .Where(c => c.Title.Equals(title, StringComparison.OrdinalIgnoreCase) && !ContradictsServerId(c))
                .ToList();
            var liveDirs = exits
                .Select(DirectionHelper.Parse)
                .Where(d => d != Direction.None)
                .ToHashSet();
            bool exitsKnown = liveDirs.Count > 0;
            List<MapNode>? descTwins = null;

            // (e) Description tiebreaker: the one same-title room that stores
            //     the live text among ANY of its descriptions (public #407 —
            //     a day/night room stores two, and only the first was read).
            //     Several rooms sharing the text are narrowed by exit overlap.
            if (!string.IsNullOrEmpty(description))
            {
                var byDesc = sameTitle.Where(c => DescriptionMatches(c, description)).ToList();
                if (byDesc.Count == 1)
                {
                    node = byDesc[0];
                    tier = "e:desc-only";
                }
                else if (byDesc.Count > 1)
                {
                    var narrowed = exitsKnown
                        ? byDesc.Where(c => CompassDirs(c).Overlaps(liveDirs)).ToList()
                        : byDesc;
                    if (narrowed.Count == 1)
                    {
                        node = narrowed[0];
                        tier = "e:desc+exits";
                    }
                    else
                    {
                        // Several rooms store this very text. The live room is
                        // one of them whatever its exits look like right now
                        // (a closed door, a tide), so from here on the answer
                        // is one of these or "ambiguous" — never a miss, which
                        // would start a zone hunt or record a duplicate node.
                        descTwins = narrowed.Count > 1 ? narrowed : byDesc;
                    }
                }
            }

            // (f) Title + exits, no description to go on. Genie 4 required the
            //     same compass exit set (Node.Compare) and placed the character
            //     only when exactly ONE room qualified. We keep one concession:
            //     the live "Obvious paths" can differ from the stored exits (a
            //     closed door, an exit added since the map was drawn), so a
            //     partial overlap is accepted — but only when it is the ONLY
            //     same-title room that overlaps. This tier used to take the
            //     first room sharing any single exit, which on a road of forty
            //     same-named rooms is nearly always the wrong one (#407: room
            //     47 east/northwest resolved to room 22 southeast/northwest).
            if (node is null)
            {
                // When the description already narrowed the room to a set of
                // twins, only those are candidates: a room with the right exits
                // and the wrong text is not a better answer than they are.
                var fuzzy = descTwins ?? sameTitle;
                var exact = fuzzy.Where(c => CompassDirs(c).SetEquals(liveDirs)).ToList();
                var pool  = exact.Count > 0 ? exact
                          : exitsKnown      ? fuzzy.Where(c => CompassDirs(c).Overlaps(liveDirs)).ToList()
                          : fuzzy;

                if (pool.Count > 1)
                {
                    // The boundary stub we arrived through can still single one out.
                    var hinted = pool.Where(MatchesArrivalHint).ToList();
                    if (hinted.Count == 1) pool = hinted;
                }

                if (pool.Count == 1)
                {
                    node = pool[0];
                    tier = "f:title+exit-overlap";
                }
                else if (pool.Count > 1 && (exact.Count > 0 || !exitsKnown))
                {
                    // Several rooms fit the live room equally well: it is on
                    // this map, we just cannot say which one it is.
                    ambiguous = pool;
                }
                else if (pool.Count > 1 && descTwins is null)
                {
                    // Several partial overlaps and no exact one. In lookup mode
                    // nothing here is a real match: a miss (below), not a guess.
                    //
                    // Record mode would turn that miss into a NEW node, which is
                    // right only when the text can tell the live room from the
                    // rooms already drawn. It cannot when there is no live text
                    // (brief mode) or a candidate has none stored: the room may
                    // be one of those with its exits changed, and a second node
                    // for it is a duplicate. Left unknown instead; "Allow
                    // Duplicate" still records it when it really is new.
                    var undecided = IsEnabled
                        ? pool.Where(c => string.IsNullOrEmpty(description) ||
                                          !c.Descriptions.Any(d => !string.IsNullOrEmpty(d))).ToList()
                        : new List<MapNode>();
                    if (undecided.Count > 0)
                    {
                        ambiguous = undecided;
                        Diagnostics?.Invoke(
                            $"[mapper]   {undecided.Count} same-title room(s) share an exit and no text tells them " +
                            "from this room; not recording a new one (turn on Allow Duplicate to force it)");
                    }
                    else
                    {
                        ambiguous = null;
                        Diagnostics?.Invoke(
                            $"[mapper]   {pool.Count} same-title rooms share an exit but none has this exit set " +
                            $"({string.Join(", ", pool.Take(8).Select(c => "#" + c.Id))}); not guessing");
                    }
                }

                // Description twins that the exits could not narrow to one.
                if (node is null && descTwins is not null)
                    ambiguous = pool.Count > 1 ? pool : descTwins;
            }
        }

        // Ambiguous: the room is on this map but more than one node fits it
        // equally. Genie 4 left the position unknown in this case; so do we. A
        // wrong room is worse than none — #goto routes from it and scripts act
        // on $roomid (#407: automapper took the ice skates off mid-road). No
        // zone lookup and no new node either: the room is not missing.
        //
        // One exception, "stay put": the character has not moved (no move was
        // pending and the game reports the same server room as when the node
        // was placed) and the node it stands on is one of the candidates. The
        // room block was only re-read — Recalculate, a day/night text change,
        // a door opening — and the earlier placement, usually made by walking
        // the graph, knows more than this from-scratch match does.
        if (node is null && ambiguous is not null && prevNode is not null &&
            usedDir == Direction.None && usedVerbDir == Direction.None &&
            string.IsNullOrEmpty(usedMoveCommand) &&
            string.Equals(_state?.ServerRoomId ?? string.Empty, _placedServerRoomId, StringComparison.Ordinal) &&
            ambiguous.Any(c => c.Id == prevNode.Id))
        {
            node = prevNode;
            tier = "stay-put";
        }

        if (node is null && ambiguous is not null)
        {
            var ids = ambiguous.Select(c => c.Id).ToList();
            Diagnostics?.Invoke(
                $"[mapper]   -> AMBIGUOUS in zone '{_zone.Name}': {ids.Count} rooms fit '{title}' " +
                $"({string.Join(", ", ids.Take(8).Select(i => "#" + i))}{(ids.Count > 8 ? ", …" : "")}); " +
                $"position unknown (was {DescribeCurrent()})");
            CurrentNode = null;
            CurrentNodeChanged?.Invoke();
            RoomAmbiguousInZone?.Invoke(title, ids);
            return;
        }

        if (node != null)
        {
            // Match found — apply read-write enrichments only when the user
            // has opted into "Auto-create new rooms as I explore". In default
            // lookup-only mode (IsEnabled=false) the imported community map is
            // treated as read-only: a wrong match must not be allowed to
            // silently mutate the right node's data. Once the user runs through
            // a session with a few mismatches under auto-create, the map's
            // on-disk view diverges from upstream — bad for git diffs and bad
            // for accuracy on the next session.
            if (IsEnabled)
            {
                // Update description if it arrives after first visit
                if (string.IsNullOrEmpty(node.Description) && !string.IsNullOrEmpty(description))
                {
                    node.Description = description;
                    zoneChanged = true;
                }
                // Stamp server room ID on nodes that don't have it yet — but only from a match
                // we trust. A weak guess (e: description only, f: title + any shared exit) between
                // twin rooms used to stamp the wrong node, and the wrong id then steered every
                // later match (the Crossing's two "The Strand, Sandy Path" rooms swapped ids), and
                // a stale id belongs to the PREVIOUS room.
                if (!string.IsNullOrEmpty(serverRoomId) && string.IsNullOrEmpty(node.ServerRoomId) &&
                    tier is not ("e:desc-only" or "e:desc+exits" or "f:title+exit-overlap" or "stay-put") && !_serverIdStale)
                {
                    node.ServerRoomId = serverRoomId;
                    if (_serverRoomIndex.TryAdd(serverRoomId, node.Id))
                        _nodeServerIdIndex.TryAdd(node.Id, serverRoomId);
                    zoneChanged = true;
                }
            }

            // Learn the server-id → node mapping for THIS SESSION regardless of
            // IsEnabled. Community map files carry no server room ids, and the
            // on-disk stamp above only happens in auto-create mode, so in the
            // default lookup-only mode the tier (a) index would stay empty
            // forever — every visit re-runs the fuzzy tiers and a same-title/
            // same-description corridor (Segoltha) stays unresolvable even
            // though the server told us exactly where we are.
            //
            // Gated on graphGrounded — ONLY the arc-graph tiers (b / c-adjacency
            // / d) may teach the index. The fuzzy tiers are guesses, and tier (a)
            // is definitive and checked FIRST, so learning a fuzzy guess would
            // promote it to unquestionable and pin every future visit to it. In
            // a Segoltha-shaped corridor the description tiebreaker picks the
            // first of eleven identical rooms, which is exactly the wrong answer
            // to make permanent.
            //
            // In-memory only: does NOT set node.ServerRoomId and does NOT set
            // zoneChanged, so nothing reaches disk and the imported map stays
            // byte-identical to upstream. Rebuilt from disk on every LoadZone.
            if (graphGrounded && !string.IsNullOrEmpty(serverRoomId) &&
                _serverRoomIndex.TryAdd(serverRoomId, node.Id))
                _nodeServerIdIndex.TryAdd(node.Id, serverRoomId);
        }
        else if (!IsEnabled)
        {
            // Lookup-only mode and no match in the active zone. Signal the
            // controller so it can try loading a zone that contains this
            // room. We used to gate this on `exits.Count > 0` ("wait for
            // the fingerprint to be complete"), but the controller's
            // index-scan already weighs server-room-id and title+desc
            // matches above title-only ones, and gating here just
            // delayed zone transitions until the next move. Fire on
            // every title change instead — better to attempt the
            // lookup once with a partial fingerprint than to leave the
            // player visibly stranded in the wrong zone.
            Diagnostics?.Invoke(
                $"[mapper]   -> NO MATCH in zone '{_zone.Name}' (was {DescribeCurrent()}, " +
                $"moved '{DescribePending()}'); asking host to find a zone for this room");
            SignalRoomNotFound(serverRoomId, title, exits);
            return;
        }
        else if (!_zoneEverLoaded)
        {
            // Auto-create is on, but no zone has EVER been explicitly loaded
            // this session — the engine is still sitting on its pristine
            // construction-time placeholder, not a map anyone chose. Seeding
            // an orphan node into it here (the pre-fix behaviour) silently
            // strands the character in a nameless, invisible zone even when
            // a matching community map exists locally: auto-create mode
            // short-circuits straight to node-creation, so RoomNotFoundInZone
            // never fires and the app-layer cross-zone auto-detect
            // (MapperViewModel.TryAutoLoadZoneFor) never runs. Give the
            // lookup the same one shot lookup-only mode gets — LoadZone
            // (called on a successful auto-detect, a manual pick, or "New
            // Zone") flips _zoneEverLoaded permanently, so this only ever
            // gates the very first, otherwise-orphaned room of a session.
            SignalRoomNotFound(serverRoomId, title, exits);
            return;
        }
        else if (_zone.Nodes.Count > 0 &&
                 usedDir == Direction.None && usedVerbDir == Direction.None &&
                 (!MoveVerb.IsMovementCommand(usedMoveCommand) ||
                  // A non-compass movement verb ("go moongate") that lands in a
                  // room another zone already owns is a teleport/zone hop, not
                  // exploration — live 2026-10-03, a Throne City moongate into
                  // Crossing recorded an orphan in Throne City and left the
                  // mapper on the wrong map.
                  ForeignRoomProbe?.Invoke(serverRoomId, title, exits) == true))
        {
            // Auto-create is on and the zone is a real map, but this arrival
            // carries NO walk evidence — no compass direction, no movement
            // command — which is the signature of the GAME moving the player
            // (astral exit, portal, ferry docking) rather than the player
            // walking. Recording here seeds a foreign room into the loaded
            // zone: live 2026-08-23, leaving the Astral Plane teleported into
            // 'Observatory, Foyer' and record mode stitched it into the
            // Ponthilas map. Walking is also exactly the condition an arc
            // needs, so nothing chartable is lost by deferring: give the
            // cross-zone auto-detect the same shot lookup-only mode gets, and
            // the host calls RecordDeferredRoom() if no zone claims the room —
            // virgin territory reached by teleport still records, as an orphan
            // node, which is honest (there was no walked arc to author). The
            // Nodes.Count gate keeps NewZone's first-room seeding intact.
            _deferredTitle = title;
            _deferredDesc  = description;
            _deferredExits = exits.ToArray();
            _deferredSrvid = serverRoomId;
            Diagnostics?.Invoke(
                $"[mapper]   -> NO MATCH in zone '{_zone.Name}' and no walk evidence " +
                $"(was {DescribeCurrent()}); deferring record, asking host for a zone");
            SignalRoomNotFound(serverRoomId, title, exits);
            return;
        }
        else
        {
            // New room — create node and assign coordinates
            node = new MapNode
            {
                Id            = NextNodeId(),
                Title         = title,
                Description   = description,
                ServerRoomId  = serverRoomId,
            };

            AssignCoordinates(node, prevNode, usedDir);
            _zone.Nodes[node.Id] = node;

            // Index by fingerprint as a list — same shape as RebuildIndex.
            if (!_fingerprintIndex.TryGetValue(fingerprint, out var fpList))
            {
                fpList = new List<int>();
                _fingerprintIndex[fingerprint] = fpList;
            }
            fpList.Add(node.Id);

            if (!string.IsNullOrEmpty(serverRoomId) &&
                _serverRoomIndex.TryAdd(serverRoomId, node.Id))
                _nodeServerIdIndex.TryAdd(node.Id, serverRoomId);
            zoneChanged = true;
            tier = "new-node";
        }

        // ── 2. Link exits between prevNode and node ──────────────────────────
        // Read-write — gated on IsEnabled (auto-create mode). In lookup-only
        // mode the existing arc graph is treated as authoritative; we don't
        // create new arcs or change destinations just because a single
        // (potentially wrong) match said so.
        if (IsEnabled && prevNode != null && usedDir != Direction.None && prevNode.Id != node.Id)
        {
            // Forward exit: prevNode → node
            // An EXISTING arc to a different room is retargeted only on strong
            // evidence. A fuzzy/guessed match (twin rooms, stale pending move)
            // used to silently clobber a good arc, which then vanished from the
            // map and broke #goto until the zone was reloaded from disk. Allowed:
            //   - a server-id match, or
            //   - a unique-fingerprint / adjacency match when the arc's CURRENT
            //     destination is demonstrably not this room (different title, or
            //     a server id known to be another room) — this heals an arc an
            //     older build already corrupted on disk (85 West -> wrong room).
            bool mayRetarget = tier == "a:server-id" && !_serverIdStale;
            var fwd = prevNode.GetOrAddExit(usedDir, usedDir.ToString().ToLowerInvariant());
            if (!mayRetarget && fwd.DestinationId is int oldDest &&
                (tier == "c:fingerprint-unique" || tier == "c:fingerprint+adjacency"))
            {
                if (!_zone.Nodes.TryGetValue(oldDest, out var oldNode))
                    mayRetarget = true;                                   // dangling arc
                else if (!oldNode.Title.Equals(title, StringComparison.OrdinalIgnoreCase))
                    mayRetarget = true;                                   // points at a different-titled room
                else if (!string.IsNullOrEmpty(serverRoomId) &&
                         _nodeServerIdIndex.TryGetValue(oldNode.Id, out var oldSrv) &&
                         !string.IsNullOrEmpty(oldSrv) &&
                         !oldSrv.Equals(serverRoomId, StringComparison.OrdinalIgnoreCase))
                    mayRetarget = true;                                   // known to be another server room
            }
            if (fwd.DestinationId != node.Id && (fwd.DestinationId is null || mayRetarget))
            {
                fwd.DestinationId = node.Id;
                zoneChanged = true;
            }
            else if (fwd.DestinationId != node.Id)
                Diagnostics?.Invoke(
                    $"[mapper]   arc #{prevNode.Id} {usedDir} -> #{fwd.DestinationId} kept " +
                    $"(not overwritten with #{node.Id}; match tier {tier} is not authoritative)");

            // Back exit: node → prevNode
            if (DirectionHelper.Opposite.TryGetValue(usedDir, out var opp) && opp != Direction.None)
            {
                var back = node.GetOrAddExit(opp, opp.ToString().ToLowerInvariant());
                // The back arc is an INFERENCE (we walked prev -> node, not node ->
                // prev), and DR exits are often asymmetric (Crafting Society halls),
                // so it only ever fills an empty slot — never overwrites a real arc,
                // even on a server-id match.
                if (back.DestinationId is null)
                {
                    back.DestinationId = prevNode.Id;
                    zoneChanged = true;
                }
            }
        }

        // ── 3. Ensure all compass exits have stub entries on the node ────────
        // Read-write — gated on IsEnabled. This was THE source of the
        // "ghost exits accumulating on the wrong node" bug: a wrong match
        // for room A would silently add A's exits onto whatever node we
        // mismatched into. Over a session, ambiguous-title nodes would
        // collect a union of all live exits from every room that hit them.
        if (IsEnabled)
        {
            foreach (var exitStr in exits)
            {
                var dir = DirectionHelper.Parse(exitStr);
                if (dir == Direction.None) continue;
                if (node.GetExit(dir) is null)
                {
                    node.Exits.Add(new MapExit { Direction = dir, MoveCommand = exitStr });
                    zoneChanged = true;
                }
            }
        }

        // ── 4. Update current node and fire events ───────────────────────────
        Diagnostics?.Invoke(
            $"[mapper]   -> {DescribeCurrent()} => #{node.Id} via {tier}" +
            (graphGrounded ? " (graph-grounded)" : "") +
            (srvVetoed ? " [srv-veto]" : "") +
            (prevNode is not null && prevNode.Id == node.Id ? "  [NO CHANGE]" : ""));

        // Is this placement sure enough to put on file? See ServerRoomIdLearned.
        bool prevCertain = prevNode is not null && _certainNodeId == prevNode.Id;
        bool certain = tier switch
        {
            "a:server-id"             => !string.IsNullOrEmpty(node.ServerRoomId) || _certainLearned.Contains(node.Id),
            "b:graph-walk" or
            "c:fingerprint+adjacency" or
            "stay-put"                => prevCertain,
            "c:fingerprint-unique"    => IsOnlyRoomOfItsTitle(node) && !string.IsNullOrEmpty(description) &&
                                         DescriptionMatches(node, description),
            _                         => false,
        };
        _certainNodeId = certain ? node.Id : null;

        CurrentNode = node;
        _placedServerRoomId = _state?.ServerRoomId ?? string.Empty;

        if (certain && !string.IsNullOrEmpty(serverRoomId) && string.IsNullOrEmpty(node.ServerRoomId) &&
            !_certainLearned.Contains(node.Id))
        {
            // The session index may not have it yet (a unique-title match is
            // not graph-grounded); it does now.
            if (_serverRoomIndex.TryAdd(serverRoomId, node.Id))
                _nodeServerIdIndex.TryAdd(node.Id, serverRoomId);
            if (_serverRoomIndex.TryGetValue(serverRoomId, out var owner) && owner == node.Id &&
                _nodeServerIdIndex.TryGetValue(node.Id, out var known) &&
                string.Equals(known, serverRoomId, StringComparison.OrdinalIgnoreCase))
            {
                _certainLearned.Add(node.Id);
                ServerRoomIdLearned?.Invoke(_zone, node, serverRoomId);
            }
        }

        CurrentNodeChanged?.Invoke();
        RoomLocated?.Invoke();
        if (zoneChanged) MarkChanged();
    }

    private bool IsOnlyRoomOfItsTitle(MapNode node)
    {
        if (string.IsNullOrWhiteSpace(node.Title)) return false;
        foreach (var n in _zone.Nodes.Values)
            if (!ReferenceEquals(n, node) && n.Title.Equals(node.Title, StringComparison.OrdinalIgnoreCase))
                return false;
        return true;
    }

    /// <summary>
    /// True when the movement command the player actually sent matches an arc's
    /// authored MoveCommand. Community maps author arcs in three shapes, and for
    /// two of them the raw arc string never appears on the wire, so an exact
    /// compare alone can't correlate the move:
    /// <list type="bullet">
    ///   <item>Plain move — <c>move="go small alleyway"</c>: exact
    ///         (case-insensitive) match.</item>
    ///   <item>Search directive — <c>move="search go trampled path"</c> (Genie 4
    ///         hidden-exit idiom): the walker sends <c>search</c> and the inner go
    ///         as separate commands; match the inner move.</item>
    ///   <item>Objsearch directive — <c>move="objsearch outcropping climb
    ///         handholds"</c> (named-object hidden exit): the walker sends the
    ///         targeted search and the inner move separately; match the inner
    ///         move.</item>
    ///   <item>Semicolon chain — <c>move="'grek;go door"</c> (say the password,
    ///         then go): the command pipeline splits on the separator and sends
    ///         each segment individually; match any segment. Segments are
    ///         compared after stripping the leading pacing prefix
    ///         (<c>"room sear;…"</c> dispatches as <c>sear</c>) and the Genie 4
    ///         quick-send dash (<c>"pull sconce;-1 go door"</c> puts
    ///         <c>go door</c> on the wire via the #send queue).</item>
    /// </list>
    /// </summary>
    /// <summary>
    /// The arc of <paramref name="node"/> that <paramref name="used"/> takes. An exact or
    /// idiom match (<see cref="MoveCommandMatches"/>) wins; failing that, a command typed
    /// shorter than the arc's — `go portal` for `go exit portal`, or `go port` for
    /// `go meeting portal`, DR accepts both — matches when exactly ONE arc has the same
    /// verb and the typed words (whole or abbreviated) in order, so two doors
    /// (`go oak door`, `go iron door`) never guess from `go door`.
    /// </summary>
    internal static MapExit? FindArcByCommand(MapNode node, string used)
    {
        var exact = node.Exits.FirstOrDefault(e => MoveCommandMatches(e.MoveCommand, used));
        if (exact is not null) return exact;

        var typed = used.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (typed.Length < 2) return null;
        var partial = node.Exits.Where(e =>
        {
            var arc = (e.MoveCommand ?? "").Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (arc.Length < typed.Length || arc[0] != typed[0]) return false;
            var i = 1;                                   // typed words must appear in order after the verb,
            for (var j = 1; j < arc.Length && i < typed.Length; j++)   // each whole or abbreviated (DR: `go port`)
                if (arc[j] == typed[i] || arc[j].StartsWith(typed[i], StringComparison.Ordinal)) i++;
            return i == typed.Length;
        }).Take(2).ToList();
        return partial.Count == 1 ? partial[0] : null;
    }

    internal static bool MoveCommandMatches(string? arcMove, string used)
    {
        if (string.IsNullOrEmpty(arcMove)) return false;
        if (arcMove.Equals(used, StringComparison.OrdinalIgnoreCase)) return true;
        var normalized = MoveVerb.Normalize(arcMove);
        if (MoveVerb.TryParseSearchDirective(normalized, out var inner)
            && inner.Equals(used, StringComparison.OrdinalIgnoreCase)) return true;
        // Objsearch directive ("objsearch outcropping climb handholds"): the
        // walker sends `search outcropping` and the inner move as separate
        // commands; only the inner move changes rooms, so match that.
        if (MoveVerb.TryParseObjSearchDirective(normalized, out _, out var objInner)
            && objInner.Equals(used, StringComparison.OrdinalIgnoreCase)) return true;
        if (normalized.Contains(';'))
            foreach (var segment in normalized.Split(';'))
            {
                var seg = segment.Trim();
                if (seg.Equals(used, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (MoveVerb.TryStripQuickSend(seg, out var bare) &&
                    bare.Equals(used, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        return false;
    }

    private static void AssignCoordinates(MapNode node, MapNode? prev, Direction dir)
    {
        if (prev is null || dir == Direction.None ||
            !DirectionHelper.Delta.TryGetValue(dir, out var delta))
        {
            // No context — leave at origin; caller can reposition later
            node.X = 0;
            node.Y = 0;
            node.Z = 0;
            return;
        }

        node.X = prev.X + delta.dx;
        node.Y = prev.Y + delta.dy;
        node.Z = prev.Z + delta.dz;
    }

    /// <summary>
    /// Weighted Dijkstra from <paramref name="start"/> to <paramref name="destination"/>
    /// through linked exits. Skill-gated edges (Requires not satisfied by
    /// the live <see cref="Skills"/> store) are excluded. Returns the
    /// ordered move commands to walk the path, or null if no walkable
    /// path exists with the character's current skills / class / level.
    /// <para>
    /// Weight model (per docs/AUTOMAPPER_DESIGN.md):
    ///   weight(exit) = 1 baseline cost per room
    ///                + wait/4 if the exit has wait times (boats etc.)
    /// </para>
    /// <para>
    /// When <see cref="Skills"/> is null (no character data wired yet)
    /// every exit passes and the behaviour matches the legacy BFS —
    /// Phase 1 of the AutoMapper feature work continues to function
    /// without any per-character state.
    /// </para>
    /// <para>
    /// <paramref name="allowScriptMoves"/> false (the built-in walker, #253) skips
    /// <c>script &lt;name&gt;</c> arcs, which only the community automapper.cmd
    /// can execute — a route must never be planned through a leg the walker
    /// would send to the game as text. The automapper hand-off keeps them.
    /// Self-arcs never win: they can't improve on the room's own distance.
    /// </para>
    /// </summary>
    /// <summary>Map-spoiler routing (public #254, <c>#config avoidmapspoilers</c>):
    /// when true, <see cref="FindPath"/> and <see cref="FindNearestByTag"/> never
    /// route through a search / objsearch / quick-send arc
    /// (<see cref="MoveVerb.IsSpoilerMove"/>), so <c>#goto</c> can't walk a new player
    /// through a secret. Set by the mapper from config.</summary>
    public bool AvoidSpoilerMoves { get; set; }

    public IReadOnlyList<string>? FindPath(MapNode start, MapNode destination, bool allowScriptMoves = true)
    {
        if (start.Id == destination.Id) return Array.Empty<string>();

        // Standard Dijkstra: PriorityQueue keyed by accumulated weight.
        // .NET's PriorityQueue is min-heap by the priority argument, which
        // is exactly what we need.
        var distances = new Dictionary<int, int> { [start.Id] = 0 };
        var cameFromNode = new Dictionary<int, int>();
        var cameFromMove = new Dictionary<int, string>();
        var queue = new PriorityQueue<int, int>();
        queue.Enqueue(start.Id, 0);

        while (queue.TryDequeue(out var currentId, out var currentDist))
        {
            // Skip stale entries — we may push the same node multiple times
            // if a shorter path is found later.
            if (currentDist > distances[currentId]) continue;
            if (currentId == destination.Id) break;
            if (!_zone.Nodes.TryGetValue(currentId, out var current)) continue;

            foreach (var exit in current.Exits)
            {
                if (!exit.DestinationId.HasValue) continue;
                var destId = exit.DestinationId.Value;
                if (!_zone.Nodes.TryGetValue(destId, out _)) continue;
                if (!allowScriptMoves && MoveVerb.IsScriptMove(exit.MoveCommand)) continue;
                if (AvoidSpoilerMoves && MoveVerb.IsSpoilerMove(exit.MoveCommand)) continue;

                // Check the exit's requirement against the character.
                // ExitRequirement.Empty (or no Requires text) always passes.
                var req = ExitRequirement.Parse(exit.Requires);
                if (!req.IsMet(Skills, CharacterClass, CharacterLevel))
                    continue;  // skill-gated, character can't take this exit

                // Effort-weighted cost: baseline 1 per room plus a penalty for
                // high-RT terrain (open-water swimming, cliff/wall climbs) and
                // scheduled waits (boats), so a longer dry route beats a brutal
                // swim/climb shortcut on raw hop count. See EdgeCost.
                int edgeCost = EdgeCost(exit);
                int newDist  = currentDist + edgeCost;

                if (!distances.TryGetValue(destId, out var existingDist)
                    || newDist < existingDist)
                {
                    distances[destId]    = newDist;
                    cameFromNode[destId] = currentId;
                    cameFromMove[destId] = string.IsNullOrEmpty(exit.MoveCommand)
                        ? exit.Direction.ToString().ToLowerInvariant()
                        : exit.MoveCommand;
                    queue.Enqueue(destId, newDist);
                }
            }
        }

        // Reconstruct path if we reached the destination.
        if (!distances.ContainsKey(destination.Id)) return null;

        var moves = new List<string>();
        var cursor = destination.Id;
        while (cursor != start.Id)
        {
            if (!cameFromMove.TryGetValue(cursor, out var move)) return null;
            moves.Add(move);
            if (!cameFromNode.TryGetValue(cursor, out var prev)) return null;
            cursor = prev;
        }
        moves.Reverse();
        return moves;
    }

    /// <summary>
    /// Nearest room carrying <paramref name="tag"/> (case-insensitive), measured
    /// by the same weighted, skill-gated traversal as <see cref="FindPath"/>.
    /// Returns the node — the actual walk is produced by FindPath / AutoWalk
    /// against it. Null when the tag is unknown in this zone or no tagged room
    /// is reachable with the character's current skills/class/level. Returns the
    /// start room if it is itself tagged.
    /// </summary>
    public MapNode? FindNearestByTag(MapNode start, string tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        if (!_tagIndex.TryGetValue(tag.Trim().ToLowerInvariant(), out var ids) || ids.Count == 0)
            return null;
        return FindNearestNode(start, ids.ToHashSet());
    }

    /// <summary>
    /// Weighted Dijkstra from <paramref name="start"/> returning the nearest node
    /// in <paramref name="goalIds"/>. Because the priority queue pops in
    /// nondecreasing distance, the first goal dequeued is the nearest. Mirrors
    /// <see cref="FindPath"/>'s cost model (1 per room) and
    /// <see cref="ExitRequirement"/> skill-gating, so it never routes through an
    /// exit the character can't take. Returns null if no goal is reachable.
    /// </summary>
    private MapNode? FindNearestNode(MapNode start, IReadOnlySet<int> goalIds)
    {
        if (goalIds.Contains(start.Id)) return start;

        var distances = new Dictionary<int, int> { [start.Id] = 0 };
        var queue = new PriorityQueue<int, int>();
        queue.Enqueue(start.Id, 0);

        while (queue.TryDequeue(out var currentId, out var currentDist))
        {
            if (currentDist > distances[currentId]) continue;            // stale
            if (goalIds.Contains(currentId) && _zone.Nodes.TryGetValue(currentId, out var goal))
                return goal;                                             // nearest goal — done
            if (!_zone.Nodes.TryGetValue(currentId, out var current)) continue;

            foreach (var exit in current.Exits)
            {
                if (!exit.DestinationId.HasValue) continue;
                var destId = exit.DestinationId.Value;
                if (!_zone.Nodes.ContainsKey(destId)) continue;
                if (AvoidSpoilerMoves && MoveVerb.IsSpoilerMove(exit.MoveCommand)) continue;   // #254
                if (!ExitRequirement.Parse(exit.Requires).IsMet(Skills, CharacterClass, CharacterLevel))
                    continue;                                            // skill-gated, skip

                int newDist = currentDist + EdgeCost(exit);             // same cost model as FindPath
                if (!distances.TryGetValue(destId, out var existing) || newDist < existing)
                {
                    distances[destId] = newDist;
                    queue.Enqueue(destId, newDist);
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Effort-weighted cost of traversing <paramref name="exit"/>, in
    /// baseline-hop units (1 = one ordinary room step). Adds a penalty so the
    /// weighted Dijkstra avoids high-roundtime terrain and long scheduled waits
    /// when a faster route exists:
    /// <list type="bullet">
    ///   <item>Authored <see cref="MapExit.RtCost"/> (seconds) → +rt/2 hops.</item>
    ///   <item>Otherwise the effort is inferred from the move verb
    ///         (<see cref="MoveEffortPenalty"/>) — community maps don't populate
    ///         RtCost, but they do encode "swim north" / "climb cliff".</item>
    ///   <item>Scheduled <see cref="MapExit.WaitMin"/>/<see cref="MapExit.WaitMax"/>
    ///         (boats etc.) → +wait/30 hops.</item>
    /// </list>
    /// A brutal one-hop swim that floods 15s of roundtime per stroke now costs
    /// as much as ~8 dry rooms, so a nearby bridge or gate wins the route.
    /// </summary>
    private int EdgeCost(MapExit exit)
        => IntraZoneEdgeCost(exit, Skills?.Rank("Athletics") ?? 0);

    /// <summary>Cost (baseline-hop units) of traversing one intra-zone exit, given
    /// the character's Athletics rank (for swim/climb scaling). Shared by the
    /// single-zone <see cref="FindPath"/> and the multi-zone
    /// <see cref="MultiZonePathfinder"/> so an edge costs the same either way.</summary>
    internal static int IntraZoneEdgeCost(MapExit exit, int athleticsRank)
    {
        int cost = 1;

        if (exit.RtCost is int rt && rt > 0)
            cost += (rt + 1) / 2;                       // authored seconds → hops
        else
            cost += EffortPenalty(exit.MoveCommand, athleticsRank);  // infer from verb

        int waitLo  = exit.WaitMin ?? 0;
        int waitHi  = exit.WaitMax ?? waitLo;
        int waitAvg = (waitLo + waitHi) / 2;
        if (waitAvg > 0) cost += waitAvg / 30;          // scheduled wait → hops

        return cost;
    }

    /// <summary>Athletics rank at/above which swim &amp; climb effort decays to zero —
    /// a well-trained character floods little to no roundtime on those moves.</summary>
    internal const int AthleticsEffortFloorRank = 600;

    /// <summary>
    /// True when a zone file is the community "Transports" map (zone id 998):
    /// transient transport rooms — ferries, gondolas, barges — that exist in no
    /// real zone. IMPORTANT (verified against Genie 4 source, 2026-08-06): Genie 4
    /// DOES enter this map aboard a ferry. A bank-zone deck room carries an
    /// authored <c>.xml</c> boundary note, and G4 follows it — any noted node has
    /// <c>IsLabelFile = Note.Contains(".xml")</c> (MapForm.cs:570) and is followed
    /// via <c>LoadXML</c> (AutoMapper.cs:874) — settling on <c>$zoneid=998</c> for
    /// the crossing. Genie 5's <c>FollowZoneNote</c> matches that and is
    /// intentionally NOT guarded by this predicate. What G4 lacks is a GLOBAL
    /// cross-map room search; Genie 5 has one (MapperViewModel.TryAutoLoadZoneFor),
    /// and on a room-match miss it could snap the active zone to Map998 (or a wrong
    /// 998 room) in cases G4's note-only mechanism never would. This predicate lets
    /// that global auto-load skip the Transports map, keeping Genie 5's 998-entry
    /// authored-note-driven like Genie 4's. Matched by the conventional name/id so
    /// a differently-named transports map is still covered.
    /// </summary>
    public static bool IsTransientTransportZone(string? zoneFile) =>
        !string.IsNullOrEmpty(zoneFile) &&
        (zoneFile.Contains("Transports", StringComparison.OrdinalIgnoreCase) ||
         zoneFile.StartsWith("Map998", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Heuristic extra cost (baseline-hop units) for a move verb that implies a
    /// high roundtime or skill check, used when the arc carries no authored
    /// <see cref="MapExit.RtCost"/> (the common case for community maps).
    /// <para>
    /// Swimming and natural-terrain climbing are <b>Athletics-gated</b>: at low
    /// skill they flood ~15s / real roundtime, but a well-trained character does
    /// them near-freely — so the swim/climb penalty <b>decays with Athletics rank</b>
    /// (public #122 — a 957-Athletics character should swim the Faldesu rather than
    /// wait on a ferry). Built structures (stairs, ladders, steps) climb in ~0 RT
    /// and are never penalised. Ford/wade/crawl/squeeze/dive keep a flat moderate
    /// cost (varied, non-Athletics requirements).
    /// </para>
    /// </summary>
    internal static int EffortPenalty(string move, int athleticsRank)
    {
        if (string.IsNullOrWhiteSpace(move)) return 0;
        var m = move.ToLowerInvariant();

        int basePenalty;
        if (m.Contains("swim"))
        {
            basePenalty = 8;                            // open-water floundering
        }
        else if (m.Contains("climb"))
        {
            // Built structures climb in ~0 RT — leave normal traversal alone.
            if (m.Contains("stair") || m.Contains("ladder") ||
                m.Contains("step")  || m.Contains("rung"))
                return 0;
            basePenalty = 6;                            // natural terrain / fortifications
        }
        else if (m.Contains("ford") || m.Contains("wade") || m.Contains("crawl") ||
                 m.Contains("squeeze") || m.Contains("dive"))
        {
            return 4;                                   // moderate, not Athletics-scaled
        }
        else
        {
            return 0;
        }

        return ScaleByAthletics(basePenalty, athleticsRank);
    }

    /// <summary>Scale a swim/climb effort penalty down as Athletics rank rises:
    /// full at rank 0 / unknown (conservative — don't route an unskilled character
    /// through a river), decaying linearly to 0 by
    /// <see cref="AthleticsEffortFloorRank"/>.</summary>
    private static int ScaleByAthletics(int basePenalty, int athleticsRank)
    {
        if (athleticsRank <= 0) return basePenalty;
        if (athleticsRank >= AthleticsEffortFloorRank) return 0;
        return (int)Math.Round(
            basePenalty * (AthleticsEffortFloorRank - athleticsRank) / (double)AthleticsEffortFloorRank);
    }

    private int NextNodeId()
    {
        int max = 0;
        foreach (var id in _zone.Nodes.Keys)
            if (id > max) max = id;
        return max + 1;
    }

    private void RebuildIndex()
    {
        _fingerprintIndex.Clear();
        _serverRoomIndex.Clear();
        _nodeServerIdIndex.Clear();
        _certainLearned.Clear();
        _tagIndex.Clear();
        foreach (var node in _zone.Nodes.Values)
        {
            var fp = MapFingerprint.Compute(node.Title, node.Exits);
            if (!_fingerprintIndex.TryGetValue(fp, out var list))
            {
                list = new List<int>();
                _fingerprintIndex[fp] = list;
            }
            list.Add(node.Id);

            if (!string.IsNullOrEmpty(node.ServerRoomId) &&
                _serverRoomIndex.TryAdd(node.ServerRoomId, node.Id))
                _nodeServerIdIndex.TryAdd(node.Id, node.ServerRoomId);

            foreach (var tag in node.Tags)
            {
                var key = tag.Trim().ToLowerInvariant();
                if (key.Length == 0) continue;
                if (!_tagIndex.TryGetValue(key, out var tlist)) { tlist = new(); _tagIndex[key] = tlist; }
                if (!tlist.Contains(node.Id)) tlist.Add(node.Id);
            }
        }
    }
}
