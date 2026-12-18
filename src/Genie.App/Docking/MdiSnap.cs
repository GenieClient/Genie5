using Avalonia;
using Dock.Avalonia.Mdi;

namespace Genie.App.Docking;

/// <summary>
/// Windowed-mode snapping (public #492), as Genie 4's MDI windows did: a
/// window moved or resized to within <see cref="Distance"/> of the workspace
/// edge, or of the facing edge of another window, lands exactly on it, so
/// windows tile edge to edge without pixel-careful dragging.
///
/// <para>Genie 4 (<c>FormSkin.WndProc</c>, <c>WM_WINDOWPOSCHANGING</c>,
/// <c>SnapDistance = 15</c>) tried the workspace edges first, then each other
/// window, and a resize moved only the edge being dragged. Two changes from
/// it: a resize snaps to the workspace edges too (Genie 4 did that only for a
/// move), and a window snaps to another's facing edge only when the two
/// overlap, or nearly do, along that edge. Genie 4 would snap to a window at
/// the far end of the workspace just because an edge lined up.</para>
///
/// <para>Pure geometry, in workspace coordinates, so it is tested without a
/// window; <see cref="GenieMdiLayoutManager"/> applies it.</para>
/// </summary>
public static class MdiSnap
{
    /// <summary>Genie 4's <c>SnapDistance</c>.</summary>
    public const double Distance = 15;

    /// <summary>Snap a moved window: the whole window shifts, size unchanged.</summary>
    public static Rect Move(Rect r, Size area, IReadOnlyList<Rect> others, double d = Distance)
    {
        var x = SnapPosition(r.Left, r.Right, area.Width, o => (o.Left, o.Right),
                             Overlaps(r.Top, r.Bottom, others, o => (o.Top, o.Bottom), d), d);
        var y = SnapPosition(r.Top, r.Bottom, area.Height, o => (o.Top, o.Bottom),
                             Overlaps(r.Left, r.Right, others, o => (o.Left, o.Right), d), d);
        return new Rect(x ?? r.X, y ?? r.Y, r.Width, r.Height);
    }

    /// <summary>
    /// Snap a resized window: only the edges being dragged move. A snap that
    /// would shrink the window below <paramref name="minWidth"/> /
    /// <paramref name="minHeight"/> is dropped, so the window keeps the size
    /// the drag gave it.
    /// </summary>
    public static Rect Resize(Rect r, MdiResizeDirection dir, Size area, IReadOnlyList<Rect> others,
                              double minWidth, double minHeight, double d = Distance)
    {
        double left = r.Left, right = r.Right, top = r.Top, bottom = r.Bottom;
        var nearV = Overlaps(r.Top, r.Bottom, others, o => (o.Top, o.Bottom), d);
        var nearH = Overlaps(r.Left, r.Right, others, o => (o.Left, o.Right), d);

        if (dir.HasFlag(MdiResizeDirection.Left))
            left = SnapEdge(left, 0, nearV.Select(o => o.Right)) ?? left;
        else if (dir.HasFlag(MdiResizeDirection.Right))
            right = SnapEdge(right, area.Width, nearV.Select(o => o.Left)) ?? right;
        if (dir.HasFlag(MdiResizeDirection.Top))
            top = SnapEdge(top, 0, nearH.Select(o => o.Bottom)) ?? top;
        else if (dir.HasFlag(MdiResizeDirection.Bottom))
            bottom = SnapEdge(bottom, area.Height, nearH.Select(o => o.Top)) ?? bottom;

        if (right - left < minWidth)  (left, right)  = (r.Left, r.Right);
        if (bottom - top < minHeight) (top, bottom) = (r.Top, r.Bottom);
        return new Rect(left, top, right - left, bottom - top);

        // The workspace edge first (Genie 4's order), else the nearest facing edge.
        double? SnapEdge(double edge, double workspaceEdge, IEnumerable<double> facing)
        {
            if (Math.Abs(edge - workspaceEdge) <= d) return workspaceEdge;
            return Nearest(edge, facing, d);
        }
    }

    /// <summary>The new near-edge position along one axis, or null for no snap.</summary>
    private static double? SnapPosition(double lo, double hi, double extent,
                                        Func<Rect, (double Lo, double Hi)> axis,
                                        IReadOnlyList<Rect> near, double d)
    {
        var size = hi - lo;
        // Workspace edges first.
        if (Math.Abs(lo) <= d) return 0;
        if (Math.Abs(extent - hi) <= d) return extent - size;

        // Then the nearest facing edge: our far edge to their near edge, or
        // our near edge to their far edge.
        double? best = null, bestGap = null;
        foreach (var o in near)
        {
            var (oLo, oHi) = axis(o);
            Consider(oLo - size, Math.Abs(hi - oLo));   // our right/bottom to their left/top
            Consider(oHi,        Math.Abs(lo - oHi));   // our left/top to their right/bottom
        }
        return best;

        void Consider(double pos, double gap)
        {
            if (gap > d || (bestGap is { } g && g <= gap)) return;
            best = pos; bestGap = gap;
        }
    }

    private static double? Nearest(double edge, IEnumerable<double> candidates, double d)
    {
        double? best = null;
        foreach (var c in candidates)
            if (Math.Abs(edge - c) <= d && (best is null || Math.Abs(edge - c) < Math.Abs(edge - best.Value)))
                best = c;
        return best;
    }

    /// <summary>The other windows that overlap, or come within the snap
    /// distance of, the span <paramref name="lo"/>–<paramref name="hi"/> on
    /// the other axis: the ones whose facing edge is actually beside us.</summary>
    private static IReadOnlyList<Rect> Overlaps(double lo, double hi, IReadOnlyList<Rect> others,
                                                Func<Rect, (double Lo, double Hi)> axis, double d) =>
        others.Where(o => { var (oLo, oHi) = axis(o); return lo < oHi + d && hi > oLo - d; }).ToList();
}
