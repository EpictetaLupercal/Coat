// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Media3D;

namespace Coat;

internal sealed partial class Project3DPane
{
    private readonly record struct BoxPlane(B3 Origin, B3 U, B3 V, B3 Normal)
    {
        internal static BoxPlane Horizontal(double z) => new(new(0, 0, z), B3.Axis(0), B3.Axis(1), B3.Axis(2));
        internal V2 Coordinates(B3 point) => new(U.Dot(point - Origin), V.Dot(point - Origin));
        internal B3 Place(B3 point) => Origin + U * point.X + V * point.Y + Normal * point.Z;
    }

    private readonly record struct BoxAnchor(BoxPlane Plane, V2 Start, int Grid, bool Snap, int Level, bool AdjustHeight);
    private BoxAnchor? boxAnchor;
    private V2? boxEnd;
    private double boxHeight, heightAtPress;
    private bool boxDragging, heightDrag;
    private Point heightOrigin;
    private readonly ModelVisual3D boxPreview = new();
    private SolidBrush? boxPreviewBrush;
    private (V2 End, double Height, string Color, int Grid)? boxPreviewState;

    private BoxAnchor? FindBoxAnchor(Point cursor, Hit? hit)
    {
        int grid = host.Document.Grid;
        int level = host.Document.ActiveLevel;
        var plane = BoxPlane.Horizontal(0);
        bool adjustHeight = !planProjection;
        B3? impact;
        if (planProjection)
        {
            var axes = host.Canvas.PlanAxes;
            plane = axes.IsTop
                ? BoxPlane.Horizontal(lastSlice?.Bottom ?? host.Document.LevelZ(level))
                : new(default, axes.Right, axes.Up, axes.Normal);
            impact = PlanePoint(cursor, plane.Origin, plane.Normal);
        }
        else if (hit != null)
        {
            var normal = hit.Side.Normal;
            var facePoint = hit.Side.Points[0];
            if (Math.Abs(normal.Z) >= 1 - 1e-12)
                plane = BoxPlane.Horizontal(facePoint.Z);
            else
            {
                var tangent = B3.Axis(2).Cross(normal).Unit;
                plane = new(normal * normal.Dot(facePoint), tangent, normal.Cross(tangent), normal);
                adjustHeight = false;
            }
            impact = hit.Point;
        }
        else
            impact = PlanePoint(cursor, plane.Origin, plane.Normal);

        if (impact is not { } point || !FitsBrush(point)) return null;
        var start = plane.Coordinates(point);
        return new(plane, GridSnap ? start.Snap(grid) : start, grid, GridSnap, level, adjustHeight);
    }

    private static bool FitsBrush(B3 point) => point.Finite &&
        Math.Max(Math.Abs(point.X), Math.Max(Math.Abs(point.Y), Math.Abs(point.Z))) <= 1e8;

    private void BeginBox()
    {
        if (boxAnchor is not { } box) return;
        if (CreationShape == BrushCreation.Arch)
        {
            boxDragging = true;
            archPlacement = box.Plane.Place(new(box.Start.X, box.Start.Y, 0));
            DrawArchDrawing();
            return;
        }
        boxHeight = box.Grid;
        heightDrag = false;
        boxEnd = box.Start;
        boxDragging = true;
    }

    private void UpdateBox(Point p, ModifierKeys mods)
    {
        if (boxAnchor is not { } box || !OverThreshold(p)) return;
        if (CreationShape == BrushCreation.Arch)
        {
            current = p;
            UpdateArchDrawing(box, p);
            return;
        }
        bool square = Has(mods, ModifierKeys.Shift);
        bool alt = box.AdjustHeight && Has(mods, ModifierKeys.Alt);
        if (alt && !square && boxEnd is { } end && HasBoxArea(box.Start, end))
        {
            if (!heightDrag)
            {
                heightOrigin = current;
                heightAtPress = boxHeight;
                heightDrag = true;
            }
            var edge = box.Plane.Place(new(end.X, end.Y, heightAtPress));
            var step = Project(edge + box.Plane.Normal * box.Grid) - Project(edge);
            if (step is Vector v && v.Length > 1)
            {
                double steps = Vector.Multiply(p - heightOrigin, v) / v.LengthSquared;
                boxHeight = Math.Clamp(heightAtPress + box.Grid * (box.Snap ? Math.Round(steps) : steps), box.Snap ? box.Grid : .01, 1e8);
            }
        }
        else if (!heightDrag || p != current)
        {
            heightDrag = false;
            if (PlanePoint(p, box.Plane.Origin, box.Plane.Normal) is { } point && FitsBrush(point))
            {
                var corner = box.Plane.Coordinates(point);
                if (box.Snap) corner = corner.Snap(box.Grid);
                if (square)
                {
                    var delta = corner - box.Start;
                    double length = Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y));
                    corner = box.Start + new V2(Math.CopySign(length, delta.X), Math.CopySign(length, delta.Y));
                    if (alt && length > 0) boxHeight = length;
                }
                boxEnd = corner;
            }
        }
        current = p;
        DrawBoxPreview();
        host.Canvas.InvalidateVisual();
    }

    private void FinishBox(Point p, ModifierKeys mods)
    {
        UpdateBox(p, mods);
        var solid = OverThreshold(p) ? boxPreviewBrush : null;
        bool placingArch = CreationShape == BrushCreation.Arch;
        var arch = placingArch && OverThreshold(p) ? archPreview : [];
        ClearBox();
        EndGesture();
        if (placingArch)
        {
            if (arch.Count == 0) { host.Notify(L.T("Ces paramètres ne produisent pas une arche valide.")); return; }
            string id = Guid.NewGuid().ToString("N");
            host.Mutate(() => host.Document.Brushes.AddRange(arch.Select(brush => brush with
                { Id = ArchDefinition.PartId(id, brush.ArchIndex), ArchId = id })), createsObjects: true);
            Refresh();
            return;
        }
        if (solid == null || !BrushGeometry.Valid(solid)) return;
        host.Mutate(() => host.Document.Brushes.Add(solid with { Id = Guid.NewGuid().ToString("N") }), createsObjects: true);
        Refresh();
    }

    private static bool HasBoxArea(V2 a, V2 b) => Math.Abs(a.X - b.X) > BrushGeometry.Epsilon &&
        Math.Abs(a.Y - b.Y) > BrushGeometry.Epsilon;

    private void DrawBoxPreview()
    {
        if (boxDragging && CreationShape == BrushCreation.Arch) { DrawArchDrawing(); return; }
        (V2 End, double Height, string Color, int Grid)? state =
            boxDragging && boxAnchor is { } box && boxEnd is { } end && HasBoxArea(box.Start, end)
                ? (end, boxHeight, host.Canvas.PaintColor, ShowSurfaceGrid ? host.Document.Grid : 0) : null;
        if (boxPreviewState == state) return;
        boxPreviewState = state;
        boxPreviewBrush = state is { } s && boxAnchor is { } a ? BoxBrush(a, s.End, s.Height, s.Color) : null;
        if (boxPreviewBrush != null && !boxPreviewBrush.Corners.All(FitsBrush)) boxPreviewBrush = null;
        boxPreview.Content = boxPreviewBrush == null || Parent == null || gpu != null ? null : PreviewModel([boxPreviewBrush]);
        SetGpuBox(boxPreviewBrush == null ? [] : [boxPreviewBrush]);
        overlay.InvalidateVisual();
    }

    private void ClearBox()
    {
        boxDragging = heightDrag = false;
        boxAnchor = null;
        boxEnd = null;
        archPlacement = null;
        if (archDrawingState != null) DrawArchDrawing();
        DrawBoxPreview();
    }

    private static SolidBrush BoxBrush(BoxAnchor anchor, V2 end, double height, string color)
    {
        var a = new V2(Math.Min(anchor.Start.X, end.X), Math.Min(anchor.Start.Y, end.Y));
        var b = new V2(Math.Max(anchor.Start.X, end.X), Math.Max(anchor.Start.Y, end.Y));
        var prism = new MapBrush(anchor.Level, 0, height, [a, new(b.X, a.Y), b, new(a.X, b.Y)], Color: color);
        return BrushGeometry.Transform(BrushGeometry.Prism(prism, "preview"), anchor.Plane.Place, true);
    }
}
