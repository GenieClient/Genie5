namespace Genie.Core.Runtime;

/// <summary>
/// Tiny helper for Genie 4's "one command per line" .cfg files.
///
/// Genie 4 saves user rules (classes, aliases, variables, triggers,
/// highlights, …) into per-profile .cfg files in <c>ConfigProfileDir</c>.
/// The file format is just a script: each line is the command you would
/// type at the bar to recreate the rule. Loading is "run every line
/// through the command pipeline".
///
/// This helper keeps the I/O surface in one place so every engine doesn't
/// reinvent the same try/catch + file-not-found dance.
/// </summary>
public static class ConfigPersistence
{
    /// <summary>
    /// Write <paramref name="lines"/> to <paramref name="path"/>, creating
    /// the parent directory if it doesn't exist. Returns false on any I/O
    /// error so callers can echo "save failed" without crashing.
    /// </summary>
    public static bool WriteLines(string path, IEnumerable<string> lines)
    {
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllLines(path, lines);
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// Read <paramref name="path"/> as a list of command lines. Blank lines
    /// and lines starting with <c>//</c> or <c>;</c> are filtered out so
    /// hand-edited files can carry comments. Returns null if the file
    /// doesn't exist.
    /// </summary>
    public static IReadOnlyList<string>? ReadLines(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var lines = File.ReadAllLines(path);
            var result = new List<string>(lines.Length);
            foreach (var raw in lines)
            {
                var trimmed = raw.Trim();
                if (trimmed.Length == 0) continue;
                if (trimmed.StartsWith("//") || trimmed.StartsWith(";")) continue;
                result.Add(trimmed);
            }
            return result;
        }
        catch { return null; }
    }

    /// <summary>
    /// Write a value as one argument of a saved <c>#command</c> line, in a
    /// form <see cref="Parsing.ArgumentParser.ParseArgs"/> reads back as the
    /// same value.
    /// </summary>
    /// <remarks>
    /// The parser never unescapes: a backslash only stops the next character
    /// from delimiting, and both characters stay in the value. So the written
    /// form must need no escaping, or the value comes back changed.
    /// Quote-wrapping every value that held a brace, with <c>"</c> turned
    /// into <c>\"</c>, did not hold. An action that already had <c>\"</c> in
    /// it (<c>#if {$guild = Paladin} \"#send glyph ward $1\"</c>, the usual
    /// Genie 4 shape) was written with <c>\\"</c>, which reads back as an
    /// escaped backslash and then a closing quote. The action was cut short
    /// there and its remaining words became the class, sound and speak
    /// fields. Braces nest and quotes are plain text inside them, so a value
    /// whose braces balance is written in braces exactly as it is.
    /// </remarks>
    public static string FormatArg(string value)
    {
        if (string.IsNullOrEmpty(value)) return "{}";
        if (BracesBalance(value)) return "{" + value + "}";
        // Unbalanced braces cannot sit in a brace group. Inside quotes braces
        // are plain text, and only a quote with no backslash before it ends
        // the group, so that is the only character that needs the escape.
        return "\"" + EscapeBareQuotes(value) + "\"";
    }

    /// <summary>True when every <c>{</c> has its <c>}</c> the way
    /// <see cref="Parsing.ArgumentParser.ParseArgs"/> counts them: a brace
    /// after a backslash is content and does not count.</summary>
    private static bool BracesBalance(string value)
    {
        var depth   = 0;
        var escaped = false;
        foreach (var ch in value)
        {
            if (escaped)    { escaped = false; continue; }
            if (ch == '\\') { escaped = true;  continue; }
            if (ch == '{')  depth++;
            else if (ch == '}' && --depth < 0) return false;
        }
        return depth == 0;
    }

    /// <summary>Put a backslash before each quote that has none, and leave a
    /// quote that is already escaped alone.</summary>
    private static string EscapeBareQuotes(string value)
    {
        var sb      = new System.Text.StringBuilder(value.Length + 4);
        var escaped = false;
        foreach (var ch in value)
        {
            if (escaped)    { sb.Append(ch); escaped = false; continue; }
            if (ch == '\\') { sb.Append(ch); escaped = true;  continue; }
            if (ch == '"')  sb.Append('\\');
            sb.Append(ch);
        }
        return sb.ToString();
    }
}
