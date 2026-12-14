namespace Genie.App.Settings;

/// <summary>
/// Reads one layout file from anywhere on disk, for Layout ▸ Load Layout ▸
/// Browse. The content decides the kind, not the extension: JSON is a Genie 5
/// layout, XML is a Genie 4 <c>.layout</c> and goes through
/// <see cref="Genie4LayoutConverter"/>.
/// </summary>
public static class LayoutFile
{
    /// <summary>The layout, or why there is none. <see cref="Genie4"/> is set
    /// when the file was a Genie 4 layout.</summary>
    public sealed record Result(
        SavedLayout? Layout, string? Error, Genie4LayoutConverter.Report? Genie4 = null);

    /// <summary>The largest file that is read. The biggest shipped layout is
    /// 20 KB; a picked file far over that is something else.</summary>
    public const int MaxBytes = 1024 * 1024;

    /// <param name="windows">The ids of the windows Genie has
    /// (<see cref="Docking.GenieDockFactory.ToolIds"/>). A file that names none
    /// of them is refused: applied, it would close every window.</param>
    public static Result Read(string path, IEnumerable<string> windows)
    {
        // Ids are matched without case, as the dock factory looks them up.
        var known = new HashSet<string>(windows, StringComparer.OrdinalIgnoreCase);

        string? text;
        try { text = ReadUpTo(path, MaxBytes); }
        catch (Exception ex) { return new Result(null, ex.Message); }
        if (text is null)
            return new Result(null, "the file is larger than 1 MB, so it is not a layout");

        // The file name is the layout's name, as in LayoutStore.Load.
        var name = Path.GetFileNameWithoutExtension(path);

        if (text.AsSpan().TrimStart().StartsWith("<"))
        {
            var (converted, report) = Genie4LayoutConverter.Convert(text, name);
            if (converted is null)
                return new Result(null, "not a Genie 4 layout file");
            // With no window brought over, applying it would only switch to
            // windowed mode with the default windows.
            if (report.Converted == 0)
                return new Result(null, "not a usable layout file: none of its windows is one Genie 5 has");
            return Problem(converted, known) is { } wrong
                ? new Result(null, "not a usable layout file: " + wrong)
                : new Result(converted, null, report);
        }

        var layout = SavedLayout.FromJson(text);
        // Any JSON object deserialises into a SavedLayout. One that names no
        // window Genie has (settings.json, say) would close every window if
        // applied.
        if (layout is null || !NamesAPanel(layout, known))
            return new Result(null, "not a Genie layout file");
        if (Problem(layout, known) is { } problem)
            return new Result(null, "not a usable layout file: " + problem);
        layout.Name = name;
        return new Result(layout, null);
    }

    /// <summary>The file's text, or null when it holds more than
    /// <paramref name="limit"/> bytes. Read with a limit, not by the size the
    /// file system reports: a pipe or a device reports none.</summary>
    private static string? ReadUpTo(string path, int limit)
    {
        using var file = File.OpenRead(path);
        var bytes = new byte[limit + 1];
        var held = 0;
        for (int got; held < bytes.Length && (got = file.Read(bytes, held, bytes.Length - held)) > 0;)
            held += got;
        if (held > limit) return null;
        using var reader = new StreamReader(new MemoryStream(bytes, 0, held));   // sees a byte order mark, as File.ReadAllText does
        return reader.ReadToEnd();
    }

    /// <summary>True when applying the layout would show a window. It follows
    /// the way the layout is applied: in windowed mode the default windows open
    /// when none is listed, from a dock tree only the tree's windows show, and
    /// without a tree the list of open windows is used. Floating windows are
    /// restored in each. An id counts when it is one of
    /// <paramref name="windows"/>; only a dock tree makes a plugin or server
    /// dialog window that is not there yet.</summary>
    private static bool NamesAPanel(SavedLayout layout, IReadOnlySet<string> windows)
    {
        bool Known(string? id) => id is not null && windows.Contains(id);

        if (layout.FloatingWindows is { } floats
            && floats.Any(f => f?.ToolIds is { } ids && ids.Any(Known)))
            return true;
        // Pinned side tabs are restored with a dock tree only.
        if (!layout.WindowedMode && layout.DockTree is not null
            && layout.PinnedPanels is { } pinned && pinned.Any(p => Known(p?.Id)))
            return true;
        var listed = layout.VisibleTools is { } tools && tools.Any(Known);
        var inTree = Docking.GenieDockFactory.NamesAWindow(layout.DockTree, windows);
        // Positions, when there are any, are the windows that open.
        if (layout.WindowedMode)
            return layout.MdiBounds is { Count: > 0 } bounds ? bounds.Keys.Any(Known) : listed || inTree;
        return layout.DockTree is not null ? inTree : listed;
    }

    /// <summary>What applying this layout would trip over, or null. Applying
    /// sets and saves the bars before it builds the windows, so a file is
    /// checked whole first. It follows the same three ways a layout is applied:
    /// windowed, from the dock tree, or from the list of open windows.</summary>
    internal static string? Problem(SavedLayout layout, IReadOnlySet<string> windows)
    {
        // A layout file may hold "Infinity"; "NaN" is how it writes "automatic".
        if (layout.HasWindowGeometry
            && !(double.IsFinite(layout.WindowWidth) && double.IsFinite(layout.WindowHeight)))
            return "the main window's size is not a number";

        if (layout.WindowedMode)
        {
            if (layout.MdiBounds is { } bounds)
            {
                if (bounds.Values.Any(b => b is null))
                    return "a window in windowed mode has no position";
                if (bounds.Values.Any(b => !(double.IsFinite(b.X) && double.IsFinite(b.Y)
                                             && double.IsFinite(b.Width) && double.IsFinite(b.Height))))
                    return "a window in windowed mode has a position that is not a number";
            }
        }
        else if (layout.DockTree is not null)
        {
            if (Docking.GenieDockFactory.TreeProblem(layout.DockTree, windows) is { } inTree)
                return inTree;
        }
        else if (layout.VisibleTools is null)
            return "its list of open windows is missing";

        if (layout.FloatingWindows is { } floats)
        {
            if (floats.Any(f => f?.ToolIds is null))
                return "a floating window lists no windows";
            // Each listed id is looked up in the whole tree when the windows
            // are floated again. The limit is the tree's.
            const int most = Docking.GenieDockFactory.MaxTreeWindows;
            if (floats.Sum(f => (long)f.ToolIds.Count) > most)
                return $"its floating windows list more than {most} windows";
        }

        if (layout.PinnedPanels is { } pinnedPanels)
        {
            if (pinnedPanels.Any(p => p?.Id is null))
                return "a pinned window has no name";
            const int most = Docking.GenieDockFactory.MaxTreeWindows;
            if (pinnedPanels.Count > most)
                return $"it pins more than {most} windows";
        }
        return null;
    }
}
