using Avalonia;
using Avalonia.Media;
using Genie.App.Theming;

namespace Genie.App.Highlighting;

/// <summary>
/// Keeps Genie's own messages readable (public #682). Echo lines take their
/// colour from a preset (<c>scriptecho</c>, <c>inputuser</c>, <c>inputother</c>),
/// and a preset loaded from a <c>presets.cfg</c> can carry a colour that matches
/// the window background, such as <c>{scriptecho} {Black}</c> on a dark theme.
/// Every <c>[connect]</c> and <c>[lich]</c> line then vanishes, including the
/// one that says why a connect failed. When a preset colour is too close to
/// the background to read, the line keeps the normal echo colour instead. The
/// player's preset itself is not changed, and an explicit <c>#echo Black …</c>
/// colour is left alone.
/// </summary>
public static class EchoReadability
{
    /// <summary>Below this WCAG contrast ratio a colour counts as unreadable
    /// on the background. 1.5 catches black or navy on a near-black panel and
    /// white or yellow on a near-white one, and leaves dim but readable colours
    /// such as DarkGray on black (about 9:1) alone.</summary>
    public const double MinContrast = 1.5;

    /// <summary>Whether <paramref name="fg"/> is too close to
    /// <paramref name="bg"/> to read.</summary>
    public static bool IsUnreadable(Color fg, Color bg) => Contrast(fg, bg) < MinContrast;

    /// <summary>WCAG 2 contrast ratio between two colours (1 to 21).</summary>
    public static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        if (la < lb) (la, lb) = (lb, la);
        return (la + 0.05) / (lb + 0.05);
    }

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    /// <summary>The theme's window background, which shows through the game
    /// windows (they are transparent unless a window has its own background).
    /// Null outside a running app.</summary>
    public static Color? Background()
    {
        if (Application.Current is { } app
            && app.TryGetResource(ThemeKeys.WindowBg, app.ActualThemeVariant, out var r)
            && r is ISolidColorBrush b)
            return b.Color;
        return null;
    }

    /// <summary>The preset brush to paint with, or null when it would be
    /// unreadable on the current background (the caller then keeps the normal
    /// echo colour).</summary>
    public static IBrush? Readable(IBrush? presetBrush)
    {
        if (presetBrush is ISolidColorBrush s && Background() is { } bg && IsUnreadable(s.Color, bg))
            return null;
        return presetBrush;
    }
}
