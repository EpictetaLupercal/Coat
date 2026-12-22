// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Media;

namespace Coat;

// The same orthonormal basis drives drawing, picking, snapping and edits.
internal readonly record struct PlanBasis(int Index)
{
    internal bool IsTop => Index == 0;
    internal string HorizontalName => "XYZ"[Horizontal].ToString();
    internal string VerticalName => "XYZ"[Vertical].ToString();
    internal int Horizontal => Index == 2 ? 1 : 0;
    internal int Vertical => IsTop ? 1 : 2;
    internal B3 Right => B3.Axis(Horizontal);
    internal B3 Up => B3.Axis(Vertical);
    internal B3 Normal => Right.Cross(Up);
    internal V2 Project(B3 p) => new(p.At(Horizontal), p.At(Vertical));
    internal B3 Lift(V2 p, double depth = 0) => Right * p.X + Up * p.Y + Normal * depth;
    internal B3? Intersect(V2 p, B3 origin, B3 normal)
    {
        double d = normal.Dot(Normal);
        if (Math.Abs(d) < 1e-8) return null;
        var q = Lift(p);
        return q + Normal * (normal.Dot(origin - q) / d);
    }
}

public partial class EditorCanvas
{
    internal PlanBasis PlanAxes { get; private set; }
    private B3 planCenter;
    internal V2 TopCenter => PlanAxes.IsTop ? Center : CurrentCenter3D.XY;
    private B3 CurrentCenter3D => PlanAxes.Lift(Center, PlanAxes.Normal.Dot(planCenter));

    internal SolidColorBrush GridAxis(int axis) => axis == 2 ? Brush("#47659A") :
        (SolidColorBrush)Host.ThemeBrush(axis == 0 ? "PlanAxisX" : "PlanAxisY");

    internal void ResetPlanAxis()
    {
        PlanAxes = default;
        planCenter = default;
        Host.Rts?.SetPlanOverlays(true);
    }

    private void DrawElevations(DrawingContext dc)
    {
        var pane = Host.EnsureBrushPane();
        pane.SyncPlanScene();
        foreach (var level in Plan.Levels.Where(IsLevelVisible).Order())
        {
            dc.PushOpacity(Plan.LevelOpacity(level));
            DrawBrushProjections(dc, level, level > Plan.ActiveLevel);
            // Flat linework remains at the altitude of its level.
            double z = Plan.LevelZ(level);
            foreach (var edge in edgesByLevel.GetValueOrDefault(level, []))
            {
                V2 ProjectVertex(int id)
                {
                    var v = VertexAt(id);
                    return PlanAxes.Project(new B3(v.X, v.Y, z));
                }
                var a = Screen(ProjectVertex(edge.A));
                var b = Screen(ProjectVertex(edge.B));
                if (a != b) dc.DrawLine(CachedPen(level > Plan.ActiveLevel ? "#FF2020" : edge.Color, 1, edge.Style), a, b);
            }
            dc.Pop();
        }
    }

    internal void CyclePlanAxis()
    {
        if (panning || IsMouseCaptured || IsSelectionFocused || Exporting) return;
        if (Tool != EditorTool.Select) Host.SetTool(EditorTool.Select);
        SetPlanAxis((PlanAxes.Index + 1) % 3);
    }

    internal void SetPlanAxis(int index)
    {
        if (PlanAxes.Index == index) return;
        planCenter = CurrentCenter3D;
        var pane = Host.EnsureBrushPane();
        pane.SyncPlanScene();
        var points = pane.PlanSelectedCorners().ToArray();
        PlanAxes = new(index);
        Host.Rts?.SetPlanOverlays(PlanAxes.IsTop);
        if (points.Length != 0)
        {
            var n = PlanAxes.Normal;
            var projected = points.Select(PlanAxes.Project).ToArray();
            var center = SelectionTransform.Center(projected);
            planCenter = PlanAxes.Lift(center, n.Dot(planCenter));
        }
        Center = PlanAxes.Project(planCenter);
        cachedScene = null;
        navigationBrush = null;
        mouseWorld = World(mouseScreen);
        Host.UpdateInspector();
        Host.UpdateStatus();
        InvalidateVisual();
    }

    private void DrawPlanAxes(DrawingContext dc)
    {
        var origin = new Point(ActualWidth - 66, ActualHeight - 33);
        if (origin.X < 90 || origin.Y < 95) return;
        void Arrow(int axis, Vector direction)
        {
            var color = Brush(axis switch { 0 => "#FF6661", 1 => "#7DDB82", _ => "#68A8FF" });
            var pen = new Pen(color, 1.7);
            var tip = origin + direction * 34;
            var side = new Vector(-direction.Y, direction.X) * 3;
            dc.DrawLine(pen, origin, tip);
            dc.DrawLine(pen, tip, tip - direction * 6 + side);
            dc.DrawLine(pen, tip, tip - direction * 6 - side);
            Label(dc, "XYZ"[axis].ToString(), tip + direction * 11 - new Vector(4, 8), 12, color);
        }
        Arrow(PlanAxes.Horizontal, new Vector(1, 0));
        Arrow(PlanAxes.Vertical, new Vector(0, -1));
        dc.DrawEllipse(Brush("#DADADA"), null, origin, 2.6, 2.6);
    }
}

internal sealed partial class Project3DPane
{
    internal IEnumerable<B3> PlanSelectedCorners() => scene
        .Where(b => host.Canvas.SelectedBrushes.Contains(b.Id) || b.Sources.Overlaps(host.Canvas.SelectedFaces))
        .SelectMany(b => b.Corners);
    internal IEnumerable<SolidBrush> ElevationBrushes => scene;

    internal void MoveInElevation(V2 offset)
    {
        if (offset == default) return;
        SyncPlanScene();
        ObserveBrushSelection();
        var delta = host.Canvas.PlanAxes.Lift(offset);
        var edits = Objects.ToDictionary(b => b.Id,
            b => new List<SolidBrush> { BrushGeometry.Transform(b, p => p + delta, TextureLock) });
        ApplyEdits(edits);
        host.Canvas.Focus();
    }

    private B3 EditingNormal => planProjection ? host.Canvas.PlanAxes.Normal : B3.Axis(2);
}
