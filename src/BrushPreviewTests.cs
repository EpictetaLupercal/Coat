// Coat — Epicteta Lupercal
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Coat;

public partial class MainWindow
{
    internal static void VerifyBrushPreview(string output)
    {
        Directory.CreateDirectory(output);
        var checks = new List<string>();
        void Check(bool ok, string description)
        {
            checks.Add((ok ? "PASS " : "FAIL ") + description);
            File.WriteAllLines(Path.Combine(output, "checks.txt"), checks);
            if (!ok) throw new InvalidOperationException(description);
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new MainWindow { TestMode = true, Width = 1300, Height = 820, ShowInTaskbar = false };
        host.Shortcuts.AnimatedMenus = false;
        var plan = new Plan { Grid = 32 };
        var bitmap = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Rgb24, null,
            new byte[] { 38, 94, 129, 101, 164, 180, 101, 164, 180, 38, 94, 129 }, 6);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = new MemoryStream())
        {
            png.Save(stream);
            plan.MaterialImages = plan.MaterialImages.SetItem("tiles", Convert.ToBase64String(stream.ToArray()));
        }
        var block = BrushGeometry.Prism(new(0, 0, 96, [new(0, 0), new(160, 0), new(160, 160), new(0, 160)], Color: "#BC7656"), "block");
        var top = block.Sides.FindIndex(s => s.Id == "top");
        block.Sides[top] = block.Sides[top] with { UV = block.Sides[top].UV with { Material = "tiles", ScaleU = 9, ScaleV = 13, OffsetU = 1 } };
        plan.Brushes.Add(block);
        plan.Brushes.Add(BrushGeometry.Transform(block, p => p + new B3(-224, 0, 0), true) with { Id = "neighbor" });
        host.LoadDocument(plan, "");
        host.ShowPerspective(); host.Show(); InterfaceLayoutTests.Layout(host);
        var pane = host.projectPane!;
        pane.CheckPreviewDrag(output, Check);

        var bar = pane;
        var slider = InterfaceLayoutTests.Children<Slider>(bar).Single();
        Check(slider.IsVisible && slider.TranslatePoint(new Point(slider.ActualWidth, 0), bar).X > bar.ActualWidth - 185 &&
            AutomationProperties.GetName(slider) == L.T("Vitesse de la caméra (×)"), "Camera speed is accessible at the right side of the 3D toolbar");
        slider.Value = 1;
        Check(pane.FlightSpeed == 960, "The toolbar slider sets flight speed");
        pane.ChangeFlightSpeed(120);
        Check(Math.Abs(pane.FlightSpeed - 1152) < .001 && Math.Abs(ViewPreferences.StandardFlightSpeed * Math.Pow(2, slider.Value) - 1152) < .001,
            "Navigation wheel and slider stay in sync");
        pane.CheckFlightDistance(Check);
        host.SetProjectTool(pane, EditorTool.Clip3D);
        host.SetDualLayout(DualLayout.Detached); InterfaceLayoutTests.Layout(host);
        Check(Window.GetWindow(slider) == host.secondScreen && slider.IsVisible && Math.Abs(pane.FlightSpeed - 1152) < .001,
            "The same speed control follows the 3D toolbar across tool and window changes");
        host.SetDualLayout(DualLayout.Off); host.Close(); app.Shutdown();
    }
}

internal sealed partial class Project3DPane
{
    internal void CheckFlightDistance(Action<bool,string> check)
    {
        var before = Eye;
        flightKeys[Key.Z] = "Vol avant";
        AdvanceFlight(.25);
        StopFlight();
        check(Math.Abs((Eye - before).Length - FlightSpeed * .25) < .001, "Camera travel matches the speed in world units per second");
    }

    internal void CheckPreviewDrag(string output, Action<bool,string> check)
    {
        Refresh(); Frame();
        var original = scene.Single(b => b.Id == "block");
        var cap = original.Sides.Single(s => s.Id == "top");
        BrushDown(Project(new B3(128, 128, 96))!.Value, 1, ModifierKeys.None);
        var corner = Project(new B3(32, 32, 96))!.Value;
        BrushMove(corner, ModifierKeys.None);
        var box = (Model3DGroup)boxPreview.Content;
        var faces = box.Children.OfType<GeometryModel3D>().Where(m => m.Material is DiffuseMaterial).ToList();
        check(faces.Count == 6 && faces.All(f => ((MeshGeometry3D)f.Geometry).TriangleIndices.Count == 6) &&
            faces.Where(f => f.Bounds.SizeZ == 0).Select(f => f.Bounds.Z).Order().SequenceEqual(new double[] {96, 128}),
            "Drawing backwards on an existing brush previews both horizontal caps and all four walls at the stacked height");
        MainWindow.SaveVisual(this, Path.Combine(output, "box-drag.png"));
        CancelActiveInput();
        var click = Project(cap.Center)!.Value;
        var end = Project(cap.Center + new B3(0, 0, 64))!.Value;
        BrushDown(click, 1, ModifierKeys.None); BrushUp(click, ModifierKeys.None);
        BrushDown(click, 1, ModifierKeys.Shift); BrushMove(end, ModifierKeys.Shift);
        var preview = (Model3DGroup)ghost.Content;
        var edited = proposals[original.Id].Single();
        var top = edited.Sides.Single(s => s.Id == "top");
        var textured = preview.Children.OfType<GeometryModel3D>().Single(m => m.Material is DiffuseMaterial { Brush: ImageBrush });
        var mesh = (MeshGeometry3D)textured.Geometry;
        check(top.Center.Z > cap.Center.Z && mesh.Positions.SequenceEqual(top.Points.Select(p => p.Point)) &&
            mesh.TextureCoordinates.SequenceEqual(top.Points.Select(p => top.UV.Map(p)).Select(uv => new Point(uv.X / 2, uv.Y / 2))),
            "The moving cap keeps its texture and UVs at the proposed height");
        check(preview.Children.OfType<GeometryModel3D>().Count(m => m.Material is DiffuseMaterial { Brush: SolidColorBrush ink } &&
            ink.Color == Color.FromRgb(188,118,86)) == 5, "All five untextured faces retain their brush color");
        var gridBounds = preview.Children.OfType<GeometryModel3D>().Single(m => m.Material is EmissiveMaterial).Bounds;
        check(gridBounds.Z + gridBounds.SizeZ > top.Center.Z && faceGrid.Content.Bounds.X + faceGrid.Content.Bounds.SizeX < 0,
            "The grid follows the resized brush and the other brush keeps its own grid");
        MainWindow.SaveVisual(this, Path.Combine(output, "resize-drag.png"));
        host.Canvas.ShowGrid = false; Refresh();
        check(faceGrid.Content == null && ((Model3DGroup)ghost.Content).Children.Count == 6, "Turning the grid off hides both preview and scene grid");
        host.Canvas.ShowGrid = true; Refresh();
        BrushUp(end, ModifierKeys.Shift);
        check(ghost.Content == null && host.Document.Brushes.Single(b => b.Id == "block").Sides.Single(s => s.Id == "top").Center == top.Center &&
            faceGrid.Content?.Bounds.SizeX > 300, "Releasing the drag commits the previewed height and restores both grids");
    }
}
