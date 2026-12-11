namespace Genie.Core.Mapper;

/// <summary>
/// Values for the mapper-sourced script variables Genie 4 set beside
/// <c>$roomid</c> (public #498): the ten compass-exit ids
/// (<c>$northid</c> … <c>$downid</c>), <c>$roomcolor</c> and
/// <c>$mapperpath</c>. Genie 4: <c>Mapper/AutoMapper.cs</c> lines 878-995
/// (room located / unknown) and 1627-1640 (<c>GetNodePath</c>).
/// </summary>
public static class MapperScriptVars
{
    /// <summary>What an exit variable reads when the room has no exit that
    /// way, and what all ten read when the room is unknown.</summary>
    public const string NoExit = "-1";

    /// <summary>The ten exit variables and the compass direction each reports,
    /// in Genie 4's order. <c>out</c> and <c>in</c> had no variable there.</summary>
    public static readonly IReadOnlyList<(string Name, Direction Direction)> ExitVariables = new[]
    {
        ("northid",     Direction.North),
        ("northeastid", Direction.NorthEast),
        ("eastid",      Direction.East),
        ("southeastid", Direction.SouthEast),
        ("southid",     Direction.South),
        ("southwestid", Direction.SouthWest),
        ("westid",      Direction.West),
        ("northwestid", Direction.NorthWest),
        ("upid",        Direction.Up),
        ("downid",      Direction.Down),
    };

    /// <summary>
    /// The room id the exit in <paramref name="direction"/> leads to, or
    /// <see cref="NoExit"/> when <paramref name="node"/> is null or has no such
    /// exit. An exit that names no room reads <c>0</c>, as Genie 4's
    /// <c>Arc.DestinationID</c> default did; one that names a room missing from
    /// the map file still reads that id.
    /// </summary>
    public static string ExitId(MapNode? node, Direction direction)
    {
        var exit = node?.GetExit(direction);
        if (exit is null) return NoExit;
        if (exit.DestinationId is { } id) return id.ToString();
        return int.TryParse(exit.RawDestination, out var raw) ? raw.ToString() : "0";
    }

    /// <summary>
    /// <c>$roomcolor</c>: the room's map colour, or
    /// <paramref name="nodePresetBackground"/> (the <c>automapper.node</c>
    /// preset's background) when the room has none. A hex colour reads as
    /// lower-case <c>#rrggbb</c>, which is what Genie 4 produced from
    /// <c>Color.Name</c>; a named colour reads as its name.
    /// </summary>
    public static string RoomColor(MapNode? node, string nodePresetBackground)
    {
        var color = node?.Color?.Trim() ?? string.Empty;
        if (color.Length == 0 || color.Equals("Transparent", StringComparison.OrdinalIgnoreCase))
            return nodePresetBackground ?? string.Empty;

        if (color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit))
        {
            var hex = color[1..].ToLowerInvariant();
            if (hex.Length == 6) return "#" + hex;
            if (hex.Length == 8 && hex.StartsWith("ff", StringComparison.Ordinal)) return "#" + hex[2..];
        }
        return color;
    }

    /// <summary>
    /// The room's exits that lead to a known room, split as Genie 4 did
    /// (AutoMapper.cs 720-745; public #497): <c>Portals</c> are its
    /// <c>go</c> and <c>climb</c> exits, <c>Directions</c> everything else
    /// (compass, <c>out</c>, and other moves). Each is the moves in map order.
    /// An exit whose destination is not on the map is left out of both.
    /// </summary>
    public static (IReadOnlyList<string> Portals, IReadOnlyList<string> Directions) MappedExits(MapNode? node)
    {
        var portals    = new List<string>();
        var directions = new List<string>();
        if (node is null) return (portals, directions);
        foreach (var exit in node.Exits)
        {
            if (exit.DestinationId is null) continue;
            (IsPortal(exit) ? portals : directions).Add(exit.MoveCommand);
        }
        return (portals, directions);
    }

    /// <summary>True for a <c>go</c> / <c>climb</c> exit. Genie 4 read this
    /// from the arc's <c>exit</c> attribute (its legacy <c>name</c> when empty);
    /// an exit recorded in Genie 5 has neither, so its move decides, as Genie 4's
    /// recorder did.</summary>
    private static bool IsPortal(MapExit exit)
    {
        var token = !string.IsNullOrWhiteSpace(exit.ExitToken)  ? exit.ExitToken
                  : !string.IsNullOrWhiteSpace(exit.LegacyName) ? exit.LegacyName
                  : exit.MoveCommand;
        token = token.Trim().ToLowerInvariant();
        return token is "go" or "climb"
            || token.StartsWith("go ", StringComparison.Ordinal)
            || token.StartsWith("climb ", StringComparison.Ordinal);
    }

    /// <summary><c>$roomportals</c>: the room's portals joined with <c>|</c>;
    /// empty when the room is unknown or has none.</summary>
    public static string RoomPortals(MapNode? node) => string.Join("|", MappedExits(node).Portals);

    /// <summary>True when the game's exits line says the exits are hidden by
    /// fog (Rising Mists), where Genie 4 also echoed the compass exits.</summary>
    public static bool IsRisingMists(string? roomExits) =>
        roomExits?.Contains("obscured by a thick fog", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>The lines echoed when the character is placed in
    /// <paramref name="node"/>: <c>Mapped directions: …</c> first, only in
    /// Rising Mists, then <c>Mapped exits: …</c>; each only when it has moves.</summary>
    public static IReadOnlyList<string> MappedExitLines(MapNode? node, bool risingMists)
    {
        var (portals, directions) = MappedExits(node);
        var lines = new List<string>(2);
        if (risingMists && directions.Count > 0) lines.Add("Mapped directions: " + string.Join(", ", directions));
        if (portals.Count > 0)                    lines.Add("Mapped exits: " + string.Join(", ", portals));
        return lines;
    }

    /// <summary><c>$mapperpath</c>: the moves of a path joined with <c>|</c>
    /// (Genie 4 <c>NodeList.PathVariableText</c>).</summary>
    public static string PathVariableText(IEnumerable<string> moves) => string.Join("|", moves);

    /// <summary>The line <c>#mapper path</c> echoes and feeds to script
    /// matching: <c>[&lt;zone&gt;] mapperpath: &lt;path&gt;</c>.</summary>
    public static string PathLine(string zoneName, string pathVariableText) =>
        $"[{zoneName}] mapperpath: {pathVariableText}";
}
