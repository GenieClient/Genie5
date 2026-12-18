using Avalonia;
using Dock.Avalonia.Mdi;
using Genie.App.Docking;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// Public #492 — windowed mode snaps a window to the workspace edges and to
/// the facing edges of other windows within 15 px, as Genie 4 did.
/// </summary>
public class MdiSnapTests
{
    private static readonly Size Area = new(1000, 700);
    private static readonly Rect[] None = [];

    // ── Move ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(10, 300, 0, 300)]        // near the left edge
    [InlineData(300, 12, 300, 0)]        // near the top
    [InlineData(690, 300, 700, 300)]     // right edge 10 px from the workspace's (width 300)
    [InlineData(300, 490, 300, 500)]     // bottom edge 10 px from the workspace's (height 200)
    [InlineData(15, 15, 0, 0)]           // exactly 15 px still snaps
    [InlineData(16, 300, 16, 300)]       // 16 px does not
    [InlineData(300, 300, 300, 300)]     // nowhere near anything
    public void A_moved_window_snaps_to_the_workspace_edges(double x, double y, double ex, double ey)
    {
        var r = MdiSnap.Move(new Rect(x, y, 300, 200), Area, None);
        Assert.Equal(new Rect(ex, ey, 300, 200), r);
    }

    [Fact]
    public void Our_right_edge_snaps_to_a_neighbours_left_edge()
    {
        var other = new Rect(600, 100, 200, 300);
        var r = MdiSnap.Move(new Rect(290, 150, 300, 200), Area, [other]);   // right = 590, gap 10
        Assert.Equal(new Rect(300, 150, 300, 200), r);
    }

    [Fact]
    public void Our_left_edge_snaps_to_a_neighbours_right_edge()
    {
        var other = new Rect(100, 100, 200, 300);   // right = 300
        var r = MdiSnap.Move(new Rect(308, 150, 300, 200), Area, [other]);
        Assert.Equal(300, r.X);
    }

    [Fact]
    public void Our_top_snaps_to_a_neighbours_bottom_and_our_bottom_to_its_top()
    {
        var above = new Rect(200, 50, 300, 150);    // bottom = 200
        Assert.Equal(200, MdiSnap.Move(new Rect(250, 207, 300, 200), Area, [above]).Y);

        var below = new Rect(200, 500, 300, 150);   // top = 500
        Assert.Equal(300, MdiSnap.Move(new Rect(250, 288, 300, 200), Area, [below]).Y);
    }

    [Fact]
    public void A_window_that_is_not_beside_us_does_not_pull()
    {
        // Its left edge lines up with our right edge, but it sits far below.
        var faraway = new Rect(600, 500, 200, 150);
        var r = MdiSnap.Move(new Rect(290, 100, 300, 200), Area, [faraway]);
        Assert.Equal(290, r.X);
    }

    [Fact]
    public void The_workspace_edge_wins_over_a_window()
    {
        var other = new Rect(320, 100, 200, 300);   // its left is 8 px from our right
        var r = MdiSnap.Move(new Rect(12, 150, 300, 200), Area, [other]);
        Assert.Equal(0, r.X);
    }

    [Fact]
    public void The_nearest_window_edge_wins()
    {
        var far  = new Rect(602, 100, 100, 300);    // gap 12
        var near = new Rect(593, 300, 100, 300);    // gap 3
        var r = MdiSnap.Move(new Rect(290, 150, 300, 200), Area, [far, near]);
        Assert.Equal(293, r.X);
    }

    // ── Resize ──────────────────────────────────────────────────────────────

    [Fact]
    public void Dragging_the_right_edge_moves_only_that_edge()
    {
        var other = new Rect(600, 100, 200, 300);
        var r = MdiSnap.Resize(new Rect(200, 150, 390, 200), MdiResizeDirection.Right, Area, [other], 200, 120);
        Assert.Equal(new Rect(200, 150, 400, 200), r);
    }

    [Fact]
    public void Dragging_the_left_edge_keeps_the_right_edge_still()
    {
        var other = new Rect(0, 100, 150, 300);     // right = 150
        var r = MdiSnap.Resize(new Rect(160, 150, 300, 200), MdiResizeDirection.Left, Area, [other], 200, 120);
        Assert.Equal(new Rect(150, 150, 310, 200), r);
    }

    [Fact]
    public void A_resized_edge_snaps_to_the_workspace_edge()
    {
        var r = MdiSnap.Resize(new Rect(400, 300, 590, 390), MdiResizeDirection.Right | MdiResizeDirection.Bottom,
                               Area, None, 200, 120);
        Assert.Equal(new Rect(400, 300, 600, 400), r);
    }

    [Fact]
    public void Resizing_never_moves_an_edge_that_is_not_being_dragged()
    {
        // The left edge is 8 px from the workspace edge, but only the right is dragged.
        var r = MdiSnap.Resize(new Rect(8, 150, 300, 200), MdiResizeDirection.Right, Area, None, 200, 120);
        Assert.Equal(new Rect(8, 150, 300, 200), r);
    }

    [Fact]
    public void A_snap_that_would_go_below_the_minimum_size_is_dropped()
    {
        // Snapping the left edge back to 0 is fine; snapping the right edge
        // in to a neighbour 20 px away would leave 195 < 200.
        var other = new Rect(385, 100, 200, 300);
        var r = MdiSnap.Resize(new Rect(190, 150, 215, 200), MdiResizeDirection.Right, Area, [other], 200, 120);
        Assert.Equal(new Rect(190, 150, 215, 200), r);
    }
}
