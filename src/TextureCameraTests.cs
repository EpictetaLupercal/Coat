// Coat — Epicteta Lupercal
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Media3D;

namespace Coat;

public partial class MainWindow
{
    internal static void VerifyTextureAndCamera(string output)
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
        var host = new MainWindow { TestMode = true, ShowInTaskbar = false, Width = 1400, Height = 880 };
        host.Shortcuts.AnimatedMenus = false;
        host.ChangeLanguage("en");
        SolidBrush Box(string id, V2 origin) => BrushGeometry.Prism(new(0, 0, 96,
            [origin, origin + new V2(128,0), origin + new V2(128,64), origin + new V2(0,64)]), id);
        var brush = Box("sample", default);
        var top = brush.Sides.FindIndex(side => side.Id == "top");
        brush.Sides[top] = brush.Sides[top] with
        { UV = (brush.Sides[top].UV with { Material = "lock_test", ScaleU = .75, OffsetV = 12 }).Turn(29, B3.Axis(2)) };
        var plan = new Plan { Version = 7, Grid = 16 };
        plan.Brushes.AddRange([brush, Box("far", new(1504,-832))]);
        host.LoadDocument(plan, "");
        host.Show(); host.SetDualLayout(DualLayout.Detached);
        void Layout() { InterfaceLayoutTests.Layout(host); if (host.secondScreen != null) InterfaceLayoutTests.Layout(host.secondScreen); }
        Layout();
        var pane = host.EnsureBrushPane();
        void SelectSample() => host.Canvas.SelectSceneBrushes([host.Document.Brushes.Single(b => b.Id == "sample")]);
        BrushSide Face(Plan doc) => doc.Brushes.Single(b => b.Id == "sample").Sides.Single(s => s.Id == "top");
        var source = Face(plan); var first = source.Points[0];
        var planLocks = host.textureLockButtons[false]; var perspectiveLocks = host.textureLockButtons[true];
        bool Active(Button button) => AutomationProperties.GetItemStatus(button) == "On";
        Check(host.frameSelectionButtons.Values.All(button => !button.IsEnabled), "Frame Selection is disabled in both windows with no selection");
        Check(Active(planLocks.Texture) && Active(perspectiveLocks.Texture) && Active(planLocks.Uv) && Active(perspectiveLocks.Uv),
            "Both toolbar locks show their default states in both windows");
        PanelClick(perspectiveLocks.Texture);
        Check(!Active(planLocks.Texture) && !Active(perspectiveLocks.Texture) && Active(planLocks.Uv) && host.LinkUvScale,
            "Changing Texture Lock in 3D updates 2D and leaves UV Lock and the Face U/V lock independent");
        var before = host.Document.Serialize();
        var delta = new B3(32,-16,0);
        SelectSample(); host.MoveSelection(delta.X, delta.Y);
        var unlocked = Face(host.Document);
        Check(unlocked.Points.Contains(first + delta) && (unlocked.UV.Map(first + delta) - source.UV.Map(first + delta)).Length < 1e-8 &&
            (unlocked.UV.Map(first + delta) - source.UV.Map(first)).Length > 1, "With Texture Lock off, a numeric plan move leaves the projection in world space");
        host.Undo();
        Check(host.Document.Serialize() == before, "Undo restores both geometry and UVs together");
        PanelClick(planLocks.Texture);
        SelectSample(); host.MoveSelection(delta.X, delta.Y);
        var locked = Face(host.Document);
        Check(source.Points.All(p => locked.Points.Contains(p + delta) && (locked.UV.Map(p + delta) - source.UV.Map(p)).Length < 1e-8),
            "With Texture Lock on, corresponding corners keep their UVs on a numeric plan move");
        host.Undo();
        SelectSample(); host.RotateSelection(33);
        var rotated = Face(host.Document);
        var center = source.Center.XY;
        Check(source.Points.All(p =>
        {
            var xy = SelectionTransform.Rotate(p.XY, center, 33);
            var position = new B3(xy.X, xy.Y, p.Z);
            return (source.UV.Map(p) - rotated.UV.Map(position)).Length < 1e-8;
        }), "Texture Lock preserves corner UVs under rotation");
        host.Undo();
        SelectSample(); host.ScaleSelection(1.75, .6);
        var scaled = Face(host.Document);
        Check(source.Points.All(p =>
        {
            var xy = SelectionTransform.Scale(p.XY, center, 1.75, .6);
            return (source.UV.Map(p) - scaled.UV.Map(new B3(xy.X, xy.Y, p.Z))).Length < 1e-8;
        }) && MapExporter.Export(host.Document).Text.Contains("lock_test"),
            "Nonuniform scaling preserves corner UVs with map-exportable Valve 220 axes");
        host.Undo();

        SelectSample();
        PanelClick(planLocks.Texture);
        pane.CheckComponentProjection(source, Check);
        host.Undo(); SelectSample();
        PanelClick(planLocks.Uv);
        Check(!Active(perspectiveLocks.Uv) && !Active(perspectiveLocks.Texture) && host.LinkUvScale,
            "UV Lock toggles independently in both windows");
        pane.CheckComponentProjection(source, Check);
        host.Undo(); SelectSample();

        var wall = brush.Sides.First(side => Math.Abs(side.Normal.Z) < .1);
        var resized = BrushGeometry.ResizeFace(brush, source, 32, lockUv: true)!;
        var adjustedWall = resized.Sides.Single(side => side.Id == wall.Id);
        Check(wall.Points.All(p => (wall.UV.Map(p) - adjustedWall.UV.Map(p.Z == 96 ? p + new B3(0,0,32) : p)).Length < 1e-8),
            "Moving a face with UV Lock preserves texture coordinates on adjacent resized faces");
        var corner = source.Points.First(p => p.X == 128);
        B3 MoveCorner(B3 p) => p == corner ? p + new B3(16, 0, 0) : p;
        double Error(SolidBrush candidate)
        {
            var face = candidate.Sides.Single(side => side.Id == source.Id);
            return source.Points.Sum(p => (source.UV.Map(p) - face.UV.Map(MoveCorner(p))).Length);
        }
        var lockedCorner = BrushGeometry.Deform(brush, MoveCorner, lockUv: true)!;
        var unlockedCorner = BrushGeometry.Deform(brush, MoveCorner, lockUv: false)!;
        Check(BrushGeometry.Valid(lockedCorner) && Error(lockedCorner) < Error(unlockedCorner),
            "When a moved vertex makes the UV correspondences non-affine, the fitted projection reduces the error");

        string geometry = host.Document.Serialize();
        pane.Frame();
        var home = pane.TestCameraPose;
        pane.Orbit(new Vector(124, -91));
        var rotatedCamera = pane.TestCameraPose;
        var centered = host.frameSelectionButtons[true];
        Check(centered.IsEnabled && host.frameSelectionButtons[false].IsEnabled, "Both frame buttons enable when an object is selected");
        PanelClick(centered);
        Check((pane.TestCameraPose.Direction - rotatedCamera.Direction).Length < 1e-10, "Framing the selection preserves 3D orientation");
        Check(pane.TestSelectionFits() && pane.TestCameraPose.Target == BrushGeometry.Center(brush.Corners).Point,
            "3D framing centers the selected brush and fits every corner");
        Button Reset(FrameworkElement node) => InterfaceLayoutTests.Children<Button>(node)
            .Single(button => AutomationProperties.GetName(button) == "Reset Camera");
        PanelClick(Reset(pane));
        Check(pane.TestCameraPose == home, "Reset Camera restores the 3D target, orientation and distance");
        host.Canvas.Center = new(-2500, 3700); host.Canvas.Zoom = .5;
        void SideButton(UIElement view, MouseButton button) => view.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, button)
        { RoutedEvent = Mouse.PreviewMouseUpEvent });
        void FocusView(FrameworkElement view)
        {
            Window.GetWindow(view)!.Activate();
            view.Focus();
            Layout();
        }
        FocusView(pane);
        SideButton(pane, MouseButton.XButton2);
        Check(!host.swappedViews && pane.TestSelectionFits() && pane.TestCameraPose.Target == BrushGeometry.Center(brush.Corners).Point &&
            host.Canvas.Center == new V2(-2500, 3700), "Mouse button 5 frames only the 3D window");
        var framed3D = pane.TestCameraPose;
        FocusView(host.Canvas);
        SideButton(host.Canvas, MouseButton.XButton2);
        Check(host.Canvas.Center == center && host.Canvas.Zoom > .5 && pane.TestCameraPose == framed3D &&
            !host.swappedViews, "Mouse button 5 frames only the 2D window");
        PanelClick(Reset(host.planToolbarFrame!));
        Check(host.Canvas.Center == default && host.Canvas.Zoom == 1, "Reset Camera restores the 2D origin and 100% zoom");
        SideButton(pane, MouseButton.XButton1); Layout();
        Check(host.swappedViews && Window.GetWindow(pane) == host && Window.GetWindow(host.Canvas) == host.secondScreen &&
            !Active(perspectiveLocks.Uv), "Mouse button 4 still swaps the windows with their toolbar states");
        FocusView(host.Canvas);
        SideButton(host.Canvas, MouseButton.XButton2);
        Check(host.swappedViews && host.Canvas.Center == center && pane.TestCameraPose == framed3D,
            "After swapping, button 5 follows the 2D view in its new window");
        host.SetDualLayout(DualLayout.Split); Layout();
        host.Canvas.Center = new(4500,-3000);
        FocusView(pane);
        SideButton(host.Canvas, MouseButton.XButton2);
        Check(host.Canvas.Center == new V2(4500,-3000) && pane.TestSelectionFits(),
            "In a split window, button 5 frames the focused 3D view even from the 2D event source");
        FocusView(host.Canvas);
        var split3D = pane.TestCameraPose;
        SideButton(pane, MouseButton.XButton2);
        Check(host.Canvas.Center == center && pane.TestCameraPose == split3D,
            "Changing keyboard focus in split view switches button 5 back to the plan");
        host.Canvas.SelectSceneBrushes(host.Document.Brushes);
        FocusView(pane);
        SideButton(pane, MouseButton.XButton2);
        Check(pane.TestSelectionFits(), "Perspective framing fits multiple separated brushes in the split viewport");
        host.Canvas.ClearSelection(); host.UpdateInspector();
        Check(host.frameSelectionButtons.Values.All(button => !button.IsEnabled) &&
            host.Document.Serialize() == geometry, "Camera commands leave the project geometry untouched and disable when selection clears");
        host.SetDualLayout(DualLayout.Off);
        host.Close(); app.Shutdown();
    }
}

internal sealed partial class Project3DPane
{
    internal (Point3D Target, B3 Direction, double Distance) TestCameraPose
    {
        get { Basis(out var direction, out _, out _); return (target, direction, distance); }
    }

    internal bool TestSelectionFits() => SelectionPositions().All(point => Project(point) is Point screen &&
        new Rect(viewport.RenderSize).Contains(screen));

    internal void CheckComponentProjection(BrushSide source, Action<bool, string> check)
    {
        Refresh();
        ObserveBrushSelection();
        host.Canvas.Mode = SelectionMode.Edge;
        SetObjectMode(false);
        var side = Handles().First(handle => handle.Brush == "sample" && handle.Points.Count == 2 &&
            handle.Points.All(p => source.Points.Contains(p) && p.X == 128));
        handles.Add((side.Brush, side.Center));
        Nudge(B3.Axis(0), copy: false);
        var result = host.Document.Brushes.Single(b => b.Id == "sample").Sides.Single(face => face.Id == source.Id);
        var errors = source.Points.Select(p => (result.UV.Map(p.X == 128 ? p + new B3(16, 0, 0) : p) - source.UV.Map(p)).Length).ToArray();
        check(result.Points.Count == 4 && (UvLock ? errors.Max() < 1e-8 : errors.Max() > 1),
            UvLock ? "UV Lock preserves the UVs of moved and stationary corners during an edge edit even with Texture Lock off" :
                "With UV Lock off the same edge edit keeps the prior world projection");
        SetObjectMode(true);
    }
}
