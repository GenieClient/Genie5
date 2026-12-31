using Avalonia.Media;
using Genie.App.Highlighting;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// Public #682: a <c>scriptecho</c> colour from <c>presets.cfg</c> that matched
/// the window background hid every Genie message, including the one saying
/// why a Lich connect failed. A preset colour too close to the background now
/// falls back to the normal echo colour.
/// </summary>
public class EchoReadability682Tests
{
    private static Color C(string hex) => Color.Parse(hex);

    [Theory]
    // dark themes
    [InlineData("Black",   "#1A1A1A", true)]
    [InlineData("Black",   "#000000", true)]
    [InlineData("Navy",    "#000000", true)]
    [InlineData("#202020", "#1A1A1A", true)]
    [InlineData("Cyan",    "#1A1A1A", false)]
    [InlineData("DarkGray","#000000", false)]
    [InlineData("Silver",  "#002B36", false)]
    // light theme
    [InlineData("White",   "#F2F2F2", true)]
    [InlineData("Yellow",  "#F2F2F2", true)]
    [InlineData("Black",   "#F2F2F2", false)]
    [InlineData("Blue",    "#F2F2F2", false)]
    public void A_colour_too_close_to_the_background_is_unreadable(string fg, string bg, bool unreadable)
        => Assert.Equal(unreadable, EchoReadability.IsUnreadable(C(fg), C(bg)));

    [Fact]
    public void Contrast_runs_from_one_to_twenty_one()
    {
        Assert.Equal(1.0,  EchoReadability.Contrast(C("Black"), C("Black")), 3);
        Assert.Equal(21.0, EchoReadability.Contrast(C("Black"), C("White")), 3);
    }

    [Fact]
    public void A_null_or_non_solid_brush_passes_through()
        => Assert.Null(EchoReadability.Readable(null));
}
