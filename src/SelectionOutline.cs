// Coat — Epicteta Lupercal
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Coat;

internal sealed partial class Project3DPane
{
    private readonly ModelVisual3D visibleSelectionOutline = new();
    private GeometryModel3D selectionWire = null!;
    private readonly HashSet<(B3 A, B3 B)> selectionEdges3D = new();
    private StreamGeometry? hiddenSelectionOutline;
    private Pen hiddenSelectionPen = null!;

    private void StyleSelectionOutline()
    {
        var ink = host.ThemeBrush("BrushSelection");
        selectionWire = Model(new MeshGeometry3D(), ink, unlit: true);
        var muted = ink.Clone();
        muted.Opacity *= .44;
        hiddenSelectionPen = new Pen(muted, 1.3);
        hiddenSelectionPen.Freeze();
        UpdateSelectionOutline();
    }

    private void CacheSelectionEdges()
    {
        selectionEdges3D.Clear();
        if (surfaces.Count == 0)
            foreach (var brush in Objects.Where(brush => !hiddenBrushes.Contains(brush.Id)))
                foreach (var side in brush.Sides)
                    for (int i = 0; i < side.Points.Count; i++)
                    {
                        var a = side.Points[i];
                        var b = side.Points[(i + 1) % side.Points.Count];
                        if (!selectionEdges3D.Contains((b, a))) selectionEdges3D.Add((a, b));
                    }
        gpuSelection = selectionEdges3D.ToArray();
        gpu?.Invalidate();
        UpdateSelectionOutline();
    }

    private void UpdateSelectionOutline()
    {
        if (selectionEdges3D.Count == 0 || Focal <= 0 || viewport.ActualHeight <= 0)
        {
            if (hiddenSelectionOutline != null)
            {
                visibleSelectionOutline.Content = null;
                hiddenSelectionOutline = null;
                overlay.InvalidateVisual();
            }
            return;
        }

        Basis(out var forward, out var right, out var up);
        var eye = Eye;
        double focal = Focal;
        // A small screen-relative depth bias lets a line sit on its own surface.
        double depthBias = 1 - .9 / focal;
        var bright = new MeshGeometry3D();
        var wire = new StreamGeometry();
        using (var path = wire.Open())
            foreach (var (a, b) in selectionEdges3D)
            {
                if (ClipDisplayLine(a, b - a, viewport.RenderSize, 0, 1) is not { } edge) continue;
                var direction = edge.End - edge.Start;
                if (direction.LengthSquared < .01) continue;

                path.BeginFigure(edge.Start, false, false);
                path.LineTo(edge.End, true, false);

                direction.Normalize();
                var halfWidth = (right * -direction.Y - up * direction.X) * .8;
                var start = OffsetTowardEye(edge.WorldStart, edge.StartDepth);
                var end = OffsetTowardEye(edge.WorldEnd, edge.EndDepth);
                var da = halfWidth * UnitsPerScreenPixel(edge.StartDepth * depthBias);
                var db = halfWidth * UnitsPerScreenPixel(edge.EndDepth * depthBias);
                if (gpu == null) Quad(bright, (start + da).Point, (start - da).Point, (end - db).Point, (end + db).Point);
            }
        wire.Freeze();
        hiddenSelectionOutline = wire;
        if (gpu == null)
        {
            bright.Freeze();
            selectionWire.Geometry = bright;
            visibleSelectionOutline.Content = selectionWire;
        }
        overlay.InvalidateVisual();

        B3 OffsetTowardEye(B3 point, double depth) => IsOrthographic
            ? point - forward * Math.Clamp(.9 * UnitsPerScreenPixel(depth), 0, Math.Max(0, depth - camera.NearPlaneDistance))
            : eye + (point - eye) * depthBias;
    }
}
