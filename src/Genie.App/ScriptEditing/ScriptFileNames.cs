using System;
using System.IO;
using System.Linq;

namespace Genie.App.ScriptEditing;

/// <summary>The outcome of <see cref="ScriptFileNames.PlanRename"/>: either the
/// new full path, or why the rename is refused.</summary>
public sealed record ScriptRenamePlan(string? NewPath, string? Error, string? StrippedExtension)
{
    public bool Ok => NewPath is not null;
}

/// <summary>
/// Name rules shared by New script… / <c>#edit</c> and the Script Manager's
/// Rename… — kept apart from the view models so they are testable without a
/// window or a live core.
/// </summary>
public static class ScriptFileNames
{
    /// <summary>
    /// Extensions of ordinary documents, which no script is saved as. A typed
    /// <c>walk.txt</c> means "a script called walk", not "a script called
    /// walk.txt" — kept, it became <c>walk.txt.cmd</c> and only ran as
    /// <c>.walk.txt</c>. Other dotted names (<c>hunt.v2</c>, <c>travel.old</c>)
    /// are real Genie script names and are left alone.
    /// </summary>
    public static readonly string[] DocumentExtensions =
        { ".txt", ".text", ".md", ".log", ".rtf", ".doc", ".docx" };

    /// <summary>
    /// Drops a trailing document extension (<see cref="DocumentExtensions"/>)
    /// from <paramref name="name"/>. Returns the name unchanged, and
    /// <paramref name="stripped"/> null, when there is none — or when nothing
    /// would be left of the name.
    /// </summary>
    public static string StripDocumentExtension(string name, out string? stripped)
    {
        stripped = null;
        var ext = Path.GetExtension(name);
        if (ext.Length == 0 ||
            !DocumentExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
            return name;
        var rest = name[..^ext.Length];
        if (rest.Trim().Length == 0) return name;
        stripped = ext;
        return rest;
    }

    /// <summary>True when <paramref name="ext"/> (with its dot) is a type the
    /// script engine runs.</summary>
    public static bool IsSupported(string ext, string[] supported)
        => ext.Length > 0 && supported.Contains(ext, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Works out where Rename… moves <paramref name="currentPath"/> when the user
    /// types <paramref name="typed"/>. The file stays in its folder. A typed
    /// supported extension (<paramref name="supported"/>) changes the type; any
    /// other name keeps the current extension, after a document extension
    /// (<c>.txt</c>) is dropped. Refused: an empty or unchanged name, path
    /// separators, <c>..</c>, characters the file system won't take, and a name
    /// another file already has. A change of letter case alone is allowed.
    /// </summary>
    public static ScriptRenamePlan PlanRename(string currentPath, string typed, string[] supported)
    {
        typed = (typed ?? string.Empty).Trim();
        if (typed.Length == 0)
            return new(null, "no new name given", null);
        if (!ScriptEditRouter.IsValidName(typed) ||
            typed.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            typed.EndsWith('.'))
            return new(null, $"'{typed}' is not a valid script name", null);

        var currentExt = Path.GetExtension(currentPath);
        string fileName;
        string? stripped = null;
        if (IsSupported(Path.GetExtension(typed), supported))
            fileName = typed;
        else
            fileName = StripDocumentExtension(typed, out stripped) + currentExt;

        var dir     = Path.GetDirectoryName(currentPath) ?? string.Empty;
        var newPath = Path.Combine(dir, fileName);

        if (string.Equals(newPath, currentPath, StringComparison.Ordinal))
            return new(null, $"'{fileName}' is already its name", stripped);

        // Same file in another letter case is a case-only rename, not a clash
        // (Windows and macOS file systems ignore case).
        // On a case-sensitive file system (Linux) another file may hold the
        // exact new spelling, so look for that by name too.
        var caseOnly = string.Equals(newPath, currentPath, StringComparison.OrdinalIgnoreCase);
        var exists = caseOnly
            ? ExactEntryExists(dir, fileName)
            : File.Exists(newPath) || Directory.Exists(newPath);
        if (exists)
            return new(null, $"'{fileName}' already exists", stripped);

        return new(newPath, null, stripped);
    }

    private static bool ExactEntryExists(string dir, string fileName)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(dir)
                .Any(e => string.Equals(Path.GetFileName(e), fileName, StringComparison.Ordinal));
        }
        catch { return false; }
    }
}
