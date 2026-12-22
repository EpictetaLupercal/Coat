// Coat — Epicteta Lupercal
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;

namespace Coat;

public partial class MainWindow
{
    internal static void VerifyBoxAnchors(string output)
    {
        Directory.CreateDirectory(output);
        string report = Path.Combine(output, "checks.txt");
        File.WriteAllText(report, "");
        void Check(bool result, string description)
        {
            File.AppendAllLines(report, [(result ? "PASS " : "FAIL ") + description]);
            if (!result) throw new InvalidOperationException(description);
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new MainWindow { TestMode = true, ShowInTaskbar = false, Width = 1350, Height = 850 };
        host.Shortcuts.AnimatedMenus = false;
        var plan = new Plan { Grid = 16, ActiveLevel = 1 };
        plan.EnsureLevel(1);
        plan.Brushes.Add(BrushGeometry.Prism(new(1, 64, 128, [new(0,0), new(128,0), new(128,128), new(0,128)]), "platform"));
        host.LoadDocument(plan, ""); host.ShowPerspective(); host.Show(); InterfaceLayoutTests.Layout(host);
        var pane = host.EnsureBrushPane();
        pane.Check3DBoxAnchors(output, Check);
        host.SetDualLayout(DualLayout.Off);
        host.Canvas.Center = new V2(); host.Canvas.Zoom = 1;
        InterfaceLayoutTests.Layout(host);
        pane.CheckPlanBoxSlice(Check);
        pane.CheckElevationBoxThickness(Check);
        host.CheckConstructionAndSelection(pane, Check);
        host.Close(); app.Shutdown();
    }

    private void CheckConstructionAndSelection(Project3DPane pane, Action<bool, string> check)
    {
        var plan = new Plan { Grid = 16 };
        SolidBrush Add(string id, int x)
        {
            var brush = BrushGeometry.Prism(new(0, 0, 32, [new(x,0), new(x+32,0), new(x+32,32), new(x,32)]), id);
            plan.Brushes.Add(brush);
            return brush;
        }
        Add("first", -96);
        Add("second", 96);
        plan.GroupSelection([], [], ["first", "second"]);
        LoadDocument(plan, "");
        ShowPerspective();
        InterfaceLayoutTests.Layout(this);

        Button[] Buttons(Border bar) => InterfaceLayoutTests.Children<Button>(bar).ToArray();
        Button Choose(string name) => Buttons(projectContextBar!)
            .Single(button => AutomationProperties.GetName(button) == L.T(name));
        check(pane.ConstructionMode && Buttons(projectContextBar!).First() == Choose("Construire un brush"),
            "Build Brush is the first contextual mode on startup");
        PanelClick(Choose("Sélection d’objets"));
        check(pane.ObjectMode && !pane.ConstructionMode &&
            !InterfaceLayoutTests.Children<ComboBox>(projectContextBar!).Any(),
            "Object Selection is separate from construction and its shape controls");
        pane.CheckSelectionRectangle(check);
        SetDualLayout(DualLayout.Off);
        Canvas.SetPlanAxis(0);
        Canvas.Center = default;
        Canvas.Zoom = 1;
        Canvas.ClearSelection();
        InterfaceLayoutTests.Layout(this);
        PanelClick(Buttons(contextBar).Single(b => AutomationProperties.GetName(b) == L.T("Sélection d’objets")));
        var start = Canvas.Screen(new(-116, 52));
        var end = Canvas.Screen(new(-44, -20));
        Canvas.PointerDown(start, MouseButton.Left);
        Canvas.PointerMove(end);
        Canvas.PointerUp(MouseButton.Left);
        check(Canvas.SelectedBrushes.SetEquals(["first", "second"]) && Document.Brushes.Count == 2,
            "The plan object rectangle selects the group without creating a brush");
        check(RouteBrushCommand(pane, "Désélectionner / annuler le geste", plan: true, repeat: false) && pane.ConstructionMode,
            "Escape in the plan restores construction");
    }
}

internal sealed partial class Project3DPane
{
    internal void Check3DBoxAnchors(string output, Action<bool, string> check)
    {
        Refresh(); Frame();
        Point Screen(double x, double y, double z) => Project(new B3(x, y, z))!.Value;
        bool Bounds(SolidBrush? brush, B3 lo, B3 hi)
        {
            if (brush == null || !BrushGeometry.Valid(brush) || brush.Sides.Count != 6) return false;
            var points = brush.Corners.ToArray();
            return Enumerable.Range(0, 3).All(i =>
                Math.Abs(points.Min(p => p.At(i)) - lo.At(i)) < 1e-6 && Math.Abs(points.Max(p => p.At(i)) - hi.At(i)) < 1e-6);
        }

        var startTop = Screen(34, 34, 128);
        var endTop = Screen(98, 98, 128);
        BrushDown(startTop, 1, ModifierKeys.None); BrushMove(endTop, ModifierKeys.None);
        check(Bounds(boxPreviewBrush, new(32,32,128), new(96,96,144)) && host.Document.Brushes.Count == 1,
            "A top-face start snaps X/Y and previews Z=128..144 before release");
        var outsideTop = Screen(-32, 96, 128);
        BrushMove(outsideTop, ModifierKeys.None);
        check(Bounds(boxPreviewBrush, new(-32,32,128), new(32,96,144)),
            "Moving off the platform keeps the original top-face plane and anchor");
        BrushMove(endTop, ModifierKeys.None);
        Vector heightStep = Screen(96,96,160) - Screen(96,96,144);
        var adjusted = endTop + heightStep * 2;
        BrushMove(adjusted, ModifierKeys.Alt);
        check(Bounds(boxPreviewBrush, new(32,32,128), new(96,96,176)), "Alt changes height while freezing the horizontal footprint");
        BrushUp(adjusted, ModifierKeys.None);
        check(Bounds(host.Document.Brushes.Last(), new(32,32,128), new(96,96,176)) && boxPreviewBrush == null,
            "Releasing Alt before the mouse still commits the previewed box and clears the preview");
        host.Undo(); Refresh();

        GridSnap = false;
        var preciseStart = Screen(33.25, 34.5, 128);
        var preciseEnd = Screen(87.75, 93.5, 128);
        BrushDown(preciseStart, 1, ModifierKeys.None); BrushMove(preciseEnd, ModifierKeys.None);
        check(Bounds(boxPreviewBrush, new(33.25,34.5,128), new(87.75,93.5,144)),
            "Disabling snapping preserves the exact impact and drag coordinates");
        CancelActiveInput(); GridSnap = true;

        var wallStart = Screen(128, 32, 80);
        var wallEnd = Screen(128, 96, 144);
        BrushDown(wallStart, 1, ModifierKeys.None); BrushMove(wallEnd, ModifierKeys.Alt);
        check(Bounds(boxPreviewBrush, new(128,32,80), new(144,96,144)),
            "A vertical wall snaps Y/Z and extrudes one grid step outward, even when the cursor leaves the wall");
        MainWindow.SaveVisual(this, Path.Combine(output, "wall-preview.png"));
        BrushUp(wallEnd, ModifierKeys.Alt);
        check(Bounds(host.Document.Brushes.Last(), new(128,32,80), new(144,96,144)),
            "The vertical box commits exactly the preview shown");
        host.Undo(); Refresh();

        distance *= 2; UpdateCamera();
        var groundStart = Screen(96, -96, 0);
        var groundEnd = Screen(176, -32, 0);
        check(InViewport(groundStart) && InViewport(groundEnd) && Pick(groundStart) == null,
            "The ground test starts inside the viewport with no brush hit");
        BrushDown(groundStart, 1, ModifierKeys.None); BrushMove(groundEnd, ModifierKeys.None);
        check(host.Document.LevelZ(1) != 0 && Bounds(boxPreviewBrush, new(96,-96,0), new(176,-32,16)),
            "Empty space starts at world Z=0 even on a higher project level");
        check(CancelActiveInput() && boxPreviewBrush == null && host.Document.Brushes.Count == 1,
            "Cancel removes the anchored preview without creating a brush");

        elevation = .08; UpdateCamera();
        var aboveHorizon = new Point(viewport.ActualWidth / 2, 5);
        check(Pick(aboveHorizon) == null && PlanePoint(aboveHorizon, default, B3.Axis(2)) == null,
            "The sky test ray has no forward Z=0 intersection");
        BrushDown(aboveHorizon, 1, ModifierKeys.None);
        BrushMove(new Point(aboveHorizon.X + 90, viewport.ActualHeight - 20), ModifierKeys.None);
        check(!boxDragging && boxPreviewBrush == null && gesture != Gesture.Marquee,
            "A construction drag above the horizon shows neither a box nor a selection rectangle");
        BrushUp(current, ModifierKeys.None); Frame();
    }

    internal void CheckSelectionRectangle(Action<bool, string> check)
    {
        Refresh();
        target = new(0, 16, 0); azimuth = -Math.PI / 2; elevation = .65; distance = 320;
        UpdateCamera();
        var region = Rect.Empty;
        foreach (var corner in scene.Single(b => b.Id == "first").Corners) region.Union(Project(corner)!.Value);
        region.Inflate(8, 8);
        void Drag(bool rectangle)
        {
            BrushDown(region.TopLeft, 1, ModifierKeys.None);
            BrushMove(region.BottomRight, ModifierKeys.None);
            check((gesture == Gesture.Marquee) == rectangle && boxDragging != rectangle,
                rectangle ? "Selection previews a rectangle only" : "Build mode previews a brush only");
            BrushUp(region.BottomRight, ModifierKeys.None);
        }
        Drag(true);
        check(host.Document.Brushes.Count == 2 && objects.SetEquals(["first", "second"]),
            "The object rectangle includes every brush in the enclosed object's group");
        host.Canvas.ToggleIgnoreGroups();
        Drag(true);
        check(objects.SetEquals(["first"]), "Ignoring groups keeps the marquee selection individual");
        SetObjectMode(false);
        foreach (var (mode, count) in new[] { (SelectionMode.Vertex, 8), (SelectionMode.Edge, 12), (SelectionMode.Face, 6) })
        {
            host.Canvas.Mode = mode;
            Drag(true);
            check(handles.Count == count && objects.SetEquals(["first"]), $"The {mode} rectangle selects the corresponding handles");
        }
        host.Canvas.ToggleIgnoreGroups();
        check(BrushKey(Key.Escape) && BrushKey(Key.Escape) && ConstructionMode,
            "Escape clears component handles and returns to Build Brush");
        SetObjectMode(true);
        check(BrushKey(Key.Escape) && ConstructionMode, "Escape from Object Selection restores Build Brush");
        ClearBrushSelection();
        PublishSelection();
        Drag(false);
        check(host.Document.Brushes.Count == 3, "The same empty-space drag builds a brush after returning to Build mode");
        host.Undo();
    }

    internal void CheckPlanBoxSlice(Action<bool, string> check)
    {
        var canvas = host.Canvas;
        var platform = canvas.Screen(new V2(64,64));
        PlanDown(platform, 1, ModifierKeys.None, false);
        PlanUp(platform, ModifierKeys.None);
        check(lastSlice == (64, 128), "Selecting a brush in the top view remembers both Z bounds");
        var first = canvas.Screen(new V2(-96,-64));
        var last = canvas.Screen(new V2(-32,-32));
        PlanDown(first, 1, ModifierKeys.None, false); PlanUp(first, ModifierKeys.None);
        host.Document.Grid = 32;
        PlanDown(first, 1, ModifierKeys.None, false); PlanMove(last, ModifierKeys.None);
        check(boxPreviewBrush is { } preview && preview.Corners.Min(p => p.Z) == 64 && preview.Corners.Max(p => p.Z) == 96,
            "The top view keeps the last selected base Z and uses the current grid step for height");
        PlanUp(last, ModifierKeys.None);
        var corners = host.Document.Brushes.Last().Corners.ToArray();
        check(host.Document.Brushes.Count == 2 && corners.Min(p => p.Z) == 64 && corners.Max(p => p.Z) == 96 &&
            corners.Min(p => p.X) == -96 && corners.Max(p => p.X) == -32 &&
            corners.Min(p => p.Y) == -64 && corners.Max(p => p.Y) == -32,
            "A top-view drag commits its snapped X/Y dimensions and one grid step in Z");
    }

    internal void CheckElevationBoxThickness(Action<bool, string> check)
    {
        var canvas = host.Canvas;
        foreach (int index in new[] { 1, 2 })
        {
            canvas.SetPlanAxis(index);
            var axes = canvas.PlanAxes;
            var start = canvas.Screen(new V2(-96, -96));
            var end = canvas.Screen(new V2(-32, -32));
            PlanDown(start, 1, ModifierKeys.None, false); PlanUp(start, ModifierKeys.None);
            PlanDown(start, 1, ModifierKeys.None, false); PlanMove(end, ModifierKeys.None);
            bool BoundsMatch(SolidBrush? brush)
            {
                if (brush == null) return false;
                var plane = brush.Corners.Select(axes.Project).ToArray();
                var depths = brush.Corners.Select(p => axes.Normal.Dot(p)).ToArray();
                return plane.Min(p => p.X) == -96 && plane.Max(p => p.X) == -32 &&
                    plane.Min(p => p.Y) == -96 && plane.Max(p => p.Y) == -32 &&
                    depths.Min() == 0 && depths.Max() == host.Document.Grid;
            }
            check(BoundsMatch(boxPreviewBrush), $"Orthographic view {index} previews the box on its active plane with one grid step of depth");
            PlanUp(end, ModifierKeys.None);
            check(BoundsMatch(host.Document.Brushes.Last()), $"Orthographic view {index} commits the same box on release");
        }
    }
}
