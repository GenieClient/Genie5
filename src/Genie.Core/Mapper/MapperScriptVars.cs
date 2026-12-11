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

    /// <summary><c>$mapperpath</c>: the moves of a path joined with <c>|</c>
    /// (Genie 4 <c>NodeList.PathVariableText</c>).</summary>
    public static string PathVariableText(IEnumerable<string> moves) => string.Join("|", moves);

    /// <summary>The line <c>#mapper path</c> echoes and feeds to script
    /// matching: <c>[&lt;zone&gt;] mapperpath: &lt;path&gt;</c>.</summary>
    public static string PathLine(string zoneName, string pathVariableText) =>
        $"[{zoneName}] mapperpath: {pathVariableText}";
}
