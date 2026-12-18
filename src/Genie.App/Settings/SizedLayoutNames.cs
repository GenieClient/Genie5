using System.Text.RegularExpressions;

namespace Genie.App.Settings;

/// <summary>
/// Names of sized layouts (public #493): the layout saved for one size of the
/// main window, named after the layout it stands in for and that size,
/// "Default 1920x1017". Genie 4 kept the size in the file name in the same
/// way (<c>default.layout</c> → <c>default1920x1017.layout</c>); the space
/// keeps it readable in the Layout menu.
/// </summary>
public static partial class SizedLayoutNames
{
    /// <summary>The sized name for <paramref name="baseName"/> at a window of
    /// <paramref name="width"/> by <paramref name="height"/>.</summary>
    public static string Name(string baseName, int width, int height)
        => $"{BaseName(baseName)} {width}x{height}";

    /// <summary>The name without its size: "Default 1920x1017" → "Default".
    /// A name with no size is returned as it is.</summary>
    public static string BaseName(string name)
    {
        var m = SizeSuffix().Match(name.Trim());
        return m.Success ? m.Groups[1].Value : name.Trim();
    }

    /// <summary>True for a name that ends in a window size.</summary>
    public static bool IsSized(string name) => SizeSuffix().IsMatch(name.Trim());

    [GeneratedRegex(@"^(.*\S) +\d{2,5}x\d{2,5}$")]
    private static partial Regex SizeSuffix();
}
