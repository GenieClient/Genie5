using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Genie.Core.Mapper;

/// <summary>
/// Holds the server room ids the mapper became sure of this session, per map
/// file, until they are written into those files (public #499).
///
/// <para>The community maps carry no server room ids, and outside Record mode
/// the engine only learns them for the session. This is the way to keep them:
/// <see cref="AutoMapperEngine.ServerRoomIdLearned"/> feeds it, and
/// <see cref="Save"/> adds each id to its room as a <c>server_id</c> attribute,
/// the form the importer, exporter and map updater already use.</para>
///
/// <para>An id on file is trusted over everything else the matcher knows, so a
/// wrong one is worse than none. Nothing is written when there is any sign of
/// disagreement: two rooms reported for one id or two ids for one room in the
/// same session, a room that has since gone or been renamed, a room that
/// already has another id, or an id another room of the file already has.</para>
/// </summary>
public sealed class ServerRoomIdCollector
{
    private sealed record Entry(int NodeId, string ServerId, string Title);

    private readonly object _gate = new();
    // map file (no extension) → node id → what was learned
    private readonly Dictionary<string, Dictionary<int, Entry>> _pending = new(StringComparer.OrdinalIgnoreCase);
    // Rooms and ids that were reported two ways this session: never written.
    private readonly HashSet<(string File, int NodeId)> _disputedNodes = new();
    private readonly HashSet<(string File, string ServerId)> _disputedIds = new();

    /// <summary>The engine is sure <paramref name="node"/> of <paramref name="zone"/>
    /// is server room <paramref name="serverId"/>. Ignored for a zone that was
    /// not read from a file.</summary>
    public void Record(MapZone zone, MapNode node, string serverId)
    {
        var file = zone.SourceFile;
        if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(serverId)) return;
        lock (_gate)
        {
            if (_disputedNodes.Contains((file, node.Id)) || _disputedIds.Contains((file, serverId.ToLowerInvariant())))
                return;
            if (!_pending.TryGetValue(file, out var byNode))
                _pending[file] = byNode = new Dictionary<int, Entry>();

            if (byNode.TryGetValue(node.Id, out var had) &&
                !string.Equals(had.ServerId, serverId, StringComparison.OrdinalIgnoreCase))
            {
                Dispute(file, byNode, node.Id, had.ServerId, serverId);
                return;
            }
            var other = byNode.Values.FirstOrDefault(e =>
                e.NodeId != node.Id && string.Equals(e.ServerId, serverId, StringComparison.OrdinalIgnoreCase));
            if (other is not null)
            {
                Dispute(file, byNode, node.Id, serverId);
                Dispute(file, byNode, other.NodeId, serverId);
                return;
            }
            byNode[node.Id] = new Entry(node.Id, serverId, node.Title);
        }
    }

    private void Dispute(string file, Dictionary<int, Entry> byNode, int nodeId, params string[] serverIds)
    {
        byNode.Remove(nodeId);
        _disputedNodes.Add((file, nodeId));
        foreach (var id in serverIds) _disputedIds.Add((file, id.ToLowerInvariant()));
        if (byNode.Count == 0) _pending.Remove(file);
    }

    /// <summary>How many ids are waiting to be written, over all maps.</summary>
    public int PendingCount
    {
        get { lock (_gate) return _pending.Values.Sum(d => d.Count); }
    }

    /// <summary>Maps with ids waiting, and how many each, by file name.</summary>
    public IReadOnlyList<(string File, int Count)> Pending
    {
        get
        {
            lock (_gate)
                return _pending.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
                               .Select(p => (p.Key, p.Value.Count)).ToList();
        }
    }

    /// <summary>What a <see cref="Save"/> did.</summary>
    /// <param name="Written">Ids added to rooms.</param>
    /// <param name="Files">Map files rewritten.</param>
    /// <param name="Notes">One line for each id or file left out, with the reason.</param>
    public sealed record SaveResult(int Written, IReadOnlyList<string> Files, IReadOnlyList<string> Notes);

    /// <summary>
    /// Write the waiting ids into their map files under <paramref name="mapsDirectory"/>.
    /// Each file is read from disk, given its ids and written back, so unsaved
    /// edits to the map on screen are neither saved nor lost.
    /// </summary>
    /// <param name="live">The zone the engine has loaded: its rooms get the
    /// same ids in memory, so a later save of that zone keeps them.</param>
    /// <param name="exceptFile">Leave this map's ids waiting (the map the
    /// character is still walking); null writes all.</param>
    public SaveResult Save(string mapsDirectory, MapZoneRepository repo, MapZone? live = null, string? exceptFile = null)
    {
        Dictionary<string, List<Entry>> work;
        lock (_gate)
        {
            work = _pending
                .Where(p => exceptFile is null || !string.Equals(p.Key, exceptFile, StringComparison.OrdinalIgnoreCase))
                .ToDictionary(p => p.Key, p => p.Value.Values.ToList(), StringComparer.OrdinalIgnoreCase);
        }

        int written = 0;
        var files = new List<string>();
        var notes = new List<string>();

        foreach (var (file, entries) in work.OrderBy(w => w.Key, StringComparer.OrdinalIgnoreCase))
        {
            var path = Path.Combine(mapsDirectory, file + ".xml");
            MapZone? zone = null;
            string? error = null;
            if (File.Exists(path)) zone = repo.Load(path, out error);
            if (zone is null)
            {
                // Kept waiting: the file may be back (or readable) later.
                notes.Add($"{file}: not written, {(error ?? "the map file is not there")}.");
                continue;
            }

            var owners = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var n in zone.Nodes.Values)
                if (!string.IsNullOrEmpty(n.ServerRoomId)) owners.TryAdd(n.ServerRoomId, n.Id);

            var applied = new List<Entry>();
            foreach (var e in entries.OrderBy(e => e.NodeId))
            {
                if (!zone.Nodes.TryGetValue(e.NodeId, out var node))
                    notes.Add($"{file}: room {e.NodeId} is no longer on the map; id {e.ServerId} left out.");
                else if (!string.Equals(node.Title, e.Title, StringComparison.OrdinalIgnoreCase))
                    notes.Add($"{file}: room {e.NodeId} is now '{node.Title}', not '{e.Title}'; id {e.ServerId} left out.");
                else if (string.Equals(node.ServerRoomId, e.ServerId, StringComparison.OrdinalIgnoreCase))
                    { /* already there */ }
                else if (!string.IsNullOrEmpty(node.ServerRoomId))
                    notes.Add($"{file}: room {e.NodeId} already has id {node.ServerRoomId}; {e.ServerId} left out.");
                else if (owners.TryGetValue(e.ServerId, out var owner))
                    notes.Add($"{file}: id {e.ServerId} is already on room {owner}; not added to room {e.NodeId}.");
                else
                {
                    node.ServerRoomId = e.ServerId;
                    owners[e.ServerId] = node.Id;
                    applied.Add(e);
                }
            }

            if (applied.Count > 0)
            {
                try { repo.Save(path, zone); }
                catch (Exception ex)
                {
                    notes.Add($"{file}: not written, {ex.Message}");
                    continue;   // kept waiting
                }
                written += applied.Count;
                files.Add(file);

                if (live is not null && string.Equals(live.SourceFile, file, StringComparison.OrdinalIgnoreCase))
                    foreach (var e in applied)
                        if (live.Nodes.TryGetValue(e.NodeId, out var ln) && string.IsNullOrEmpty(ln.ServerRoomId) &&
                            string.Equals(ln.Title, e.Title, StringComparison.OrdinalIgnoreCase))
                            ln.ServerRoomId = e.ServerId;
            }

            // Written or refused for good: either way they are done with.
            lock (_gate)
            {
                if (_pending.TryGetValue(file, out var byNode))
                {
                    foreach (var e in entries)
                        if (byNode.TryGetValue(e.NodeId, out var cur) && cur == e) byNode.Remove(e.NodeId);
                    if (byNode.Count == 0) _pending.Remove(file);
                }
            }
        }
        return new SaveResult(written, files, notes);
    }
}
