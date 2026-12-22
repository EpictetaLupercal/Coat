// Coat — Epicteta Lupercal
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Coat;

public partial class MainWindow
{
    internal static void VerifySelectionOutline(string output)
    {
        Directory.CreateDirectory(output);
        string report = Path.Combine(output, "checks.txt");
        File.WriteAllText(report, "");
        void Check(bool success, string message)
        {
            File.AppendAllLines(report, [(success ? "PASS " : "FAIL ") + message]);
            if (!success) throw new InvalidOperationException(message);
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new MainWindow { TestMode = true, ShowInTaskbar = false, Width = 1250, Height = 880 };
        host.Shortcuts.AnimatedMenus = false;
        host.Shortcuts.Views.OrientationAxes = false;
        host.Shortcuts.Views.SurfaceGrid = false;
        // A red checker texture would mask the hue difference used to measure outline intensity.
        host.Shortcuts.Views.ShowTextures = false;
        host.Shortcuts.Views.FieldOfView = 95;
        host.ChangeLanguage("en");
        var plan = new Plan { Version = 7 };
        plan.Brushes.Add(BrushGeometry.Prism(new(0, -64, 64,
            [new(-96,0), new(96,0), new(96,128), new(-96,128)], Color: "#444444"), "selected"));
        plan.Brushes.Add(BrushGeometry.Prism(new(0, -128, 128,
            [new(-38,-116), new(38,-116), new(38,-100), new(-38,-100)], Color: "#666666"), "occluder"));
        host.LoadDocument(plan, "");
        host.ShowPerspective(); host.Show(); InterfaceLayoutTests.Layout(host);
        host.EnsureBrushPane().CheckOccludedOutline(output, Check);
        host.SetDualLayout(DualLayout.Off);
        InterfaceLayoutTests.Layout(host);
        host.Canvas.CheckPlanAxesAndPan(output, Check);
        host.Close(); app.Shutdown();
    }
}

internal sealed partial class Project3DPane
{
    internal void CheckOccludedOutline(string output, Action<bool, string> check)
    {
        ApplyViewPreferences();
        Refresh();
        target = default; distance = 410; azimuth = -Math.PI / 2; elevation = 0;
        UpdateCamera();
        InterfaceLayoutTests.Layout(host);

        var hiddenAt = Project(new B3(0, 0, 64))!.Value;
        var frontAt = Project(new B3(80, 0, 64))!.Value;
        var backAt = Project(new B3(80, 128, 64))!.Value;
        check(Pick(hiddenAt)?.Brush.Id == "occluder" &&
            Pick(Project(new B3(80, 128, 62))!.Value)?.Brush.Id == "selected",
            "The fixture contains a nearer occluder and an edge hidden by the selected brush itself");

        RenderTargetBitmap Capture()
        {
            var image = new RenderTargetBitmap((int)Math.Ceiling(ActualWidth), (int)Math.Ceiling(ActualHeight),
                96, 96, PixelFormats.Pbgra32);
            image.Render(this);
            return image;
        }
        int OutlineSignal(BitmapSource bitmap, Point position)
        {
            var point = viewport.TransformToAncestor(this).Transform(position);
            var pixels = new byte[7 * 7 * 4];
            bitmap.CopyPixels(new Int32Rect((int)point.X - 3, (int)point.Y - 3, 7, 7), pixels, 28, 0);
            return Enumerable.Range(0, 49).Max(i => (int)pixels[i * 4 + 2] - pixels[i * 4 + 1]);
        }
        var unselected = Capture();
        BrushMove(Project(new B3(80, 0, 0))!.Value, ModifierKeys.None);
        InterfaceLayoutTests.Layout(host);
        var hovered = Capture();
        int hoverFront = OutlineSignal(hovered, frontAt) - OutlineSignal(unselected, frontAt);
        int hoverBack = OutlineSignal(hovered, backAt) - OutlineSignal(unselected, backAt);
        MainWindow.SaveVisual(this, Path.Combine(output, "hover-outline.png"));
        check(hover?.Brush.Id == "selected" && Math.Abs(hoverFront - hoverBack) <= 12 && hoverFront > 6 && hoverBack > 6 && objects.Count == 0,
            $"Object hover draws the front and back edges with comparable intensity ({hoverFront}, {hoverBack})");
        BrushMove(new Point(-1, -1), ModifierKeys.None);
        host.Canvas.SelectSceneBrushes([scene.Single(brush => brush.Id == "selected")]);
        ObserveBrushSelection();
        InterfaceLayoutTests.Layout(host);
        var selected = Capture();
        int Signal(Point position) => OutlineSignal(selected, position) - OutlineSignal(unselected, position);
        check(selectionEdges3D.Count == 12 && hiddenSelectionOutline != null && visibleSelectionOutline.Content != null,
            "The selected box produces twelve distinct outline edges");
        int frontSignal = Signal(frontAt), hiddenSignal = Signal(hiddenAt), backSignal = Signal(backAt);
        MainWindow.SaveVisual(this, Path.Combine(output, "occluded-selection.png"));
        check(hiddenSignal > 12 && backSignal > 12 && frontSignal > Math.Max(hiddenSignal, backSignal) + 10,
            $"Rendered outlines are visible behind an occluder and the brush itself, with brighter exposed edges ({frontSignal}, {hiddenSignal}, {backSignal})");

        var oldWire = hiddenSelectionOutline;
        var oldMesh = selectionWire.Geometry;
        Orbit(new Vector(42, -24));
        check(hiddenSelectionOutline != null && !ReferenceEquals(hiddenSelectionOutline, oldWire) &&
            !ReferenceEquals(selectionWire.Geometry, oldMesh), "Orbiting refreshes both outline passes");
        host.Canvas.SelectSceneBrushes([]);
        ObserveBrushSelection();
        check(hiddenSelectionOutline == null && visibleSelectionOutline.Content == null && selectionEdges3D.Count == 0,
            "Deselecting removes both outline passes");
    }
}

public partial class EditorCanvas
{
    internal void CheckPlanAxesAndPan(string output, Action<bool, string> check)
    {
        Center = default; Zoom = 1;
        var selected = Plan.Brushes.Single(b => b.Id == "selected");
        SelectSceneBrushes([selected]);
        var pane = Host.EnsureBrushPane();
        pane.SyncPlanScene();
        InterfaceLayoutTests.Layout(Host);
        Rect OutlineBounds()
        {
            var drawings = viewportDrawing.Children.OfType<GeometryDrawing>()
                .Where(d => d.Pen?.Thickness == 1.35).ToArray();
            return drawings.Aggregate(Rect.Empty, (r, d) => Rect.Union(r, d.Geometry.Bounds));
        }
        var initial = OutlineBounds();
        var mouse = Screen(new V2(0, 0));
        PointerDown(mouse, MouseButton.Right);
        var movement = new Vector(72, -39);
        PointerMove(mouse + movement);
        DrawPanFrame(null, EventArgs.Empty);
        var actual = OutlineBounds();
        check(!initial.IsEmpty && actual.TopLeft == initial.TopLeft + movement &&
            actual.TopLeft == Screen(new V2(-96, 128)), "A retained right-drag frame translates the selected edges by the same delta as the plan");
        PointerUp(MouseButton.Right);
        foreach (int index in new[] { 1, 2, 0 })
        {
            CyclePlanAxis();
            InterfaceLayoutTests.Layout(Host);
            var extent = OutlineBounds();
            check(PlanAxes.Index == index && extent.Width == (index == 2 ? 128 : 192) && extent.Height == 128 &&
                SelectedBrushes.Contains(selected.Id), $"View {index} projects the selection on the requested axes");
            var point = new B3(48, 96, 32);
            var world = PlanAxes.Intersect(World(Screen(PlanAxes.Project(point))), point, PlanAxes.Normal);
            check(world == point, $"View {index} maps screen points back to the same drawing plane");
            MainWindow.SaveVisual((FrameworkElement)Parent, Path.Combine(output, $"plan-{index}.png"));
            if (index == 0) continue;
            var delta = new V2(Plan.Grid, Plan.Grid);
            var expected = PlanAxes.Lift(delta);
            var start = Screen(PlanAxes.Project(point));
            var end = start + new Vector(delta.X, -delta.Y);
            check(pane.PlanDown(start, 1, ModifierKeys.None, false) && pane.PlanMove(end, ModifierKeys.None) &&
                pane.PlanUp(end, ModifierKeys.None), $"View {index} accepts a drag inside the selected brush");
            B3 Corner() => Plan.Brushes.Single(b => b.Id == selected.Id).Corners.First();
            check(Corner() == selected.Corners.First() + expected, $"View {index} moves geometry on its two visible axes only");
            pane.MoveInElevation(default(V2) - delta);
            check(Corner() == selected.Corners.First(), $"View {index} numeric translation matches the drag axes");
        }
    }
}
