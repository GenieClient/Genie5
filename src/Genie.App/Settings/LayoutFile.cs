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

    public static Result Read(string path)
    {
        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception ex) { return new Result(null, ex.Message); }

        // The file name is the layout's name, as in LayoutStore.Load.
        var name = Path.GetFileNameWithoutExtension(path);

        if (text.AsSpan().TrimStart().StartsWith("<"))
        {
            var (converted, report) = Genie4LayoutConverter.Convert(text, name);
            return converted is null
                ? new Result(null, "not a Genie 4 layout file")
                : new Result(converted, null, report);
        }

        var layout = SavedLayout.FromJson(text);
        // Any JSON object deserialises into a SavedLayout. One that names no
        // panel (settings.json, say) would close every window if applied.
        if (layout is null || !NamesAPanel(layout))
            return new Result(null, "not a Genie layout file");
        layout.Name = name;
        return new Result(layout, null);
    }

    private static bool NamesAPanel(SavedLayout layout) =>
        layout.DockTree is not null
        || layout.VisibleTools is { Count: > 0 }
        || layout.MdiBounds is { Count: > 0 };
}
