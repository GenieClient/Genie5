using Avalonia;
using Avalonia.Controls;
using Dock.Avalonia.Mdi;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Avalonia.Controls;

namespace Genie.App.Docking;

/// <summary>
/// Windowed mode's layout manager (public #492): the Dock library's classic
/// manager, with Genie 4's snapping (<see cref="MdiSnap"/>) applied to every
/// step of a move or resize. The library calls these two methods only while
/// the player drags a window, never while a layout is applied, which is
/// Genie 4's "no snapping while a layout is being changed" for free.
/// <para>Put on every windowed-mode workspace by <see cref="Install"/>.</para>
/// </summary>
public sealed class GenieMdiLayoutManager : IMdiLayoutManager
{
    public static GenieMdiLayoutManager Instance { get; } = new();

    private static int _installed;

    /// <summary>
    /// Make every windowed-mode workspace use this manager. The classic one is
    /// Dock's registered default for the workspace panel, and Dock's theme can
    /// also set it in code, so neither a style nor a default override can
    /// replace it (the property's metadata is Dock's own). Instead it is
    /// swapped in when a workspace loads, and again if anything later sets the
    /// classic one. Once per process; called by <see cref="GenieDockFactory"/>'s
    /// constructor.
    /// </summary>
    public static void Install()
    {
        if (Interlocked.Exchange(ref _installed, 1) == 1) return;
        Control.LoadedEvent.AddClassHandler<MdiLayoutPanel>((panel, _) => Adopt(panel));
        MdiLayoutPanel.LayoutManagerProperty.Changed.AddClassHandler<MdiLayoutPanel>((panel, e) =>
        {
            if (e.NewValue is null or ClassicMdiLayoutManager) Adopt(panel);
        });
    }

    private static void Adopt(MdiLayoutPanel panel)
    {
        if (panel.LayoutManager is null or ClassicMdiLayoutManager) panel.LayoutManager = Instance;
    }

    private static IMdiLayoutManager Inner => ClassicMdiLayoutManager.Instance;

    // The classic manager's defaults for a window with no MinWidth/MinHeight.
    private const double DefaultMinWidth  = 200;
    private const double DefaultMinHeight = 120;
    // Height of the strip minimised windows sit in, kept clear the same way.
    private const double MinimizedStrip   = 32;

    public void Arrange(IReadOnlyList<MdiLayoutEntry> entries, Size finalSize) =>
        Inner.Arrange(entries, finalSize);

    public void UpdateZOrder(IReadOnlyList<IMdiDocument> documents, IMdiDocument? activeDocument) =>
        Inner.UpdateZOrder(documents, activeDocument);

    public Rect GetDragBounds(IMdiDocument document, Rect startBounds, Vector delta, Size finalSize,
                              IReadOnlyList<MdiLayoutEntry> entries)
    {
        var moved = Inner.GetDragBounds(document, startBounds, delta, finalSize, entries);
        var area  = Workspace(entries, finalSize);
        return Clamp(MdiSnap.Move(moved, area, Others(document, entries)), area);
    }

    public Rect GetResizeBounds(IMdiDocument document, Rect startBounds, Vector delta,
                                MdiResizeDirection direction, Size finalSize,
                                IReadOnlyList<MdiLayoutEntry> entries)
    {
        var sized = Inner.GetResizeBounds(document, startBounds, delta, direction, finalSize, entries);
        var area  = Workspace(entries, finalSize);
        var minW  = document is IDockable { MinWidth: var mw } && !double.IsNaN(mw) ? mw : DefaultMinWidth;
        var minH  = document is IDockable { MinHeight: var mh } && !double.IsNaN(mh) ? mh : DefaultMinHeight;
        return MdiSnap.Resize(sized, direction, area, Others(document, entries),
                              Math.Min(minW, sized.Width), Math.Min(minH, sized.Height));
    }

    /// <summary>The other open windows a window can snap to: shown at their
    /// normal size (a minimised or maximised one has no edge to meet).</summary>
    private static IReadOnlyList<Rect> Others(IMdiDocument current, IReadOnlyList<MdiLayoutEntry> entries)
    {
        var list = new List<Rect>(entries.Count);
        foreach (var e in entries)
        {
            if (ReferenceEquals(e.Document, current) || e.Document.MdiState != MdiWindowState.Normal) continue;
            var b = e.Document.MdiBounds;
            if (double.IsFinite(b.Width) && double.IsFinite(b.Height) && b.Width > 0 && b.Height > 0)
                list.Add(new Rect(b.X, b.Y, b.Width, b.Height));
        }
        return list;
    }

    /// <summary>The area windows may use: the panel, less the minimised strip
    /// when anything is minimised (the classic manager's rule).</summary>
    private static Size Workspace(IReadOnlyList<MdiLayoutEntry> entries, Size finalSize) =>
        entries.Any(e => e.Document.MdiState == MdiWindowState.Minimized)
            ? new Size(finalSize.Width, Math.Max(0, finalSize.Height - MinimizedStrip))
            : finalSize;

    /// <summary>Keep a snapped move inside the workspace, as the classic manager does.</summary>
    private static Rect Clamp(Rect r, Size area) =>
        new(Math.Max(0, Math.Min(r.X, area.Width - r.Width)),
            Math.Max(0, Math.Min(r.Y, area.Height - r.Height)), r.Width, r.Height);
}
