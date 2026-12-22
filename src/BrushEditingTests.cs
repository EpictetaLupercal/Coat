// Coat — Epicteta Lupercal
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Media.Imaging;

namespace Coat;

public partial class MainWindow
{
    internal static void VerifyProjectView(string output)
    {
        Directory.CreateDirectory(output);
        var report = Path.Combine(output, "checks.txt");
        File.WriteAllText(report, "");
        void Check(bool condition, string message)
        {
            File.AppendAllLines(report, [(condition ? "PASS " : "FAIL ") + message]);
            if (!condition) throw new InvalidOperationException(message);
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new MainWindow { TestMode = true, Width = 1300, Height = 820, ShowInTaskbar = false };
        host.Shortcuts.AnimatedMenus = false;
        host.ShowPerspective();
        host.Show();
        InterfaceLayoutTests.Layout(host);
        Check(host.projectPane != null && Window.GetWindow(host.projectPane) == host &&
            Window.GetWindow(host.Canvas) == null && host.secondScreen == null,
            "The startup layout places the perspective in the main window");
        host.SetDualLayout(DualLayout.Off);
        Check(host.Canvas.Tool == EditorTool.Select, "Coat starts with Select active");
        host.ShowInspectorPage(InspectorPage.Modifiers);
        host.toolButtons[EditorTool.Select].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(host.Canvas.Tool == EditorTool.Select, "The Select toolbar button works immediately after leaving Modifiers");

        var plan = new Plan();
        plan.Brushes.Add(BrushGeometry.Prism(new(0, 0, 144, [new(0, 0), new(144, 0), new(144, 144), new(0, 144)], Color: "#687982"), "box"));
        string fixture = Path.GetFullPath(Path.Combine(output, "selection.coat"));
        File.WriteAllText(fixture, plan.Serialize());
        host.SetTool(EditorTool.Draw);
        host.OpenPath(fixture);
        InterfaceLayoutTests.Layout(host);
        Check(host.Canvas.Tool == EditorTool.Select && host.Document.Brushes.Count == 1, "Opening a saved project restores the Select tool");
        host.SetTool(EditorTool.Paint);
        host.New();
        Check(host.Canvas.Tool == EditorTool.Select && host.Document.Brushes.Count == 0, "New Plan restores the Select tool");

        host.OpenPath(fixture);
        host.ShowPerspective();
        InterfaceLayoutTests.Layout(host);
        host.projectPane!.VerifyEditFeedback(Check);
        host.projectPane.VerifyCameraKeys(Check);
        var imagePath = Path.Combine(output, "plan-from-perspective.png");
        host.ExportPngTo(imagePath);
        using (var image = File.OpenRead(imagePath))
        {
            var bitmap = new PngBitmapDecoder(image, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            Check(bitmap.PixelWidth > 500 && bitmap.PixelHeight > 350, "The plan still exports at viewport size when only the perspective is visible");
        }
        Check(host.projectToolButtons.Values.Select(b => b.Foreground.ToString()).Distinct().Count() == host.projectToolButtons.Count &&
              host.projectToolButtons[EditorTool.Select].Foreground.ToString() == host.toolButtons[EditorTool.Select].Foreground.ToString(),
            "The 3D tools have distinct colors and shared commands use matching colors in the plan");
        host.OpenPath(fixture);
        host.SetDualLayout(DualLayout.Split);
        InterfaceLayoutTests.Layout(host);
        host.projectPane!.VerifySelectionPresentation(Check);
        Check(Window.GetWindow(host.Rts!.GaugeElement) == host, "The XP gauge belongs to the main window in split view");
        var gaugeCenter = host.Rts.GaugeElement.TranslatePoint(new(host.Rts.GaugeElement.ActualWidth / 2, 0), host.Canvas);
        Check(Math.Abs(gaugeCenter.X - host.Canvas.ActualWidth / 2) < 1,
            "The XP gauge is centered over the primary viewport, clear of the splitter");
        host.MaximizePane(plan: false);
        InterfaceLayoutTests.Layout(host);
        Check(Grid.GetColumn(host.Rts.ProgressOverlay) == 2 && host.Rts.GaugeElement.ActualWidth > 100,
            "The XP gauge moves to the visible viewport when the second pane is maximized");
        host.MaximizePane(plan: false);
        host.SetDualLayout(DualLayout.Detached);
        InterfaceLayoutTests.Layout(host);
        Check(Window.GetWindow(host.Rts.GaugeElement) == host, "The XP gauge belongs to the main window in detached view");
        host.swappedViews = true;
        host.ArrangeViews();
        InterfaceLayoutTests.Layout(host);
        Check(Window.GetWindow(host.projectPane) == host && Window.GetWindow(host.Canvas) == host.secondScreen &&
            Window.GetWindow(host.Rts.GaugeElement) == host && host.Rts.GaugeElement.IsVisible,
            "The XP gauge stays visible in the main window when the 3D pane takes the place of the plan");
        host.SetDualLayout(DualLayout.Off);
        host.Close();
        app.Shutdown();
    }

    internal static void VerifyBrushEditor(string output)
    {
        Directory.CreateDirectory(output);
        var results = new List<string>();
        void Check(bool ok, string message)
        {
            results.Add((ok ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Path.Combine(output, "checks.txt"), results);
            if (!ok) throw new InvalidOperationException(message);
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new MainWindow { TestMode = true, Width = 1440, Height = 860, ShowInTaskbar = false };
        host.Shortcuts.AnimatedMenus = false; host.Show();
        var plan = new Plan();
        // An asymmetric swatch makes rotation and signed scale visible in the UV preview.
        var pixels = new byte[64 * 64 * 4];
        for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
            {
                int i = (y * 64 + x) * 4; bool stripe = (x + y / 3) % 32 < 6;
                pixels[i] = (byte)(stripe ? 45 : 82); pixels[i + 1] = (byte)(stripe ? 142 : 64); pixels[i + 2] = (byte)(stripe ? 184 : 44); pixels[i + 3] = 255;
            }
        var bitmap = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, pixels, 64 * 4);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = new MemoryStream())
        {
            encoder.Save(stream); plan.MaterialImages = plan.MaterialImages.SetItem("coat_panel", Convert.ToBase64String(stream.ToArray()));
        }
        foreach (int x in new[] { 0, -256 })
        {
            plan.Polygon([new(x, 0), new(x + 128, 0), new(x + 128, 128), new(x, 128)]);
            var f = plan.HitFace(new(x + 64, 64))!;
            plan.Fills[f.Key] = "#76919D"; plan.VolumeHeights[f.Key] = 128;
        }
        host.SetTool(EditorTool.Select); host.LoadDocument(plan, "");
        host.SetDualLayout(DualLayout.Split); InterfaceLayoutTests.Layout(host);
        var pane = host.projectPane!; pane.VerifyGestures(output, Check);
        host.SaveProjectTo(Path.Combine(output, "brush-editor.coat"));
        var exported = MapExporter.Export(host.Document);
        host.LoadDocument(new Plan(), "");
        host.OpenPath(Path.GetFullPath(Path.Combine(output, "brush-editor.coat"))); InterfaceLayoutTests.Layout(host);
        var reopened = MapExporter.Export(host.Document);
        Check(reopened.Text == exported.Text && reopened.BrushCount == 3, ".coat save/reopen reproduces every Valve 220 plane, material, axis and offset");
        host.WriteProjectMap(Path.Combine(output, "brush-editor.map"), reopened);
        Update12Tests.CheckPlanes(reopened.Text, Check);
        pane.VerifySweepPatch(output,Check);
        var joint=ProjectToolSlots.Take(5).Select(slot=>slot.Tool).ToArray();
        bool Match(Button a,Button b)=>AutomationProperties.GetName(a)==AutomationProperties.GetName(b) &&
            a.ActualWidth==b.ActualWidth && Math.Abs(a.TranslatePoint(default,(FrameworkElement)a.Parent).X-b.TranslatePoint(default,(FrameworkElement)b.Parent).X)<.01 &&
            a.Background.ToString()==b.Background.ToString();
        Check(joint.All(tool=>Match(host.toolButtons[tool],host.projectToolButtons[tool])),
            "The five common toolbar commands have equal labels, active state, widths and horizontal positions in the split views");
        host.SetDualLayout(DualLayout.Detached); InterfaceLayoutTests.Layout(host);
        Check(host.projectPane == pane && Window.GetWindow(pane) == host.secondScreen, "The detached window hosts the same editable pane");
        host.SetDualLayout(DualLayout.Off);InterfaceLayoutTests.Layout(host);
        host.toolButtons[EditorTool.Clip3D].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        var xy=host.Canvas.Screen(new V2(0,0));
        pane.PlanDown(xy,1,ModifierKeys.None,false);pane.PlanMove(xy+new Vector(40,0),ModifierKeys.None);pane.PlanUp(xy+new Vector(40,0),ModifierKeys.None);
        Check(pane.ActiveTool==EditorTool.Clip3D && pane.BrushKey(Key.Escape) && pane.BrushKey(Key.Escape) && pane.ActiveTool==EditorTool.Clip3D,
            "The standalone XY plan places two clip points that can be removed separately");
        host.Close(); app.Shutdown();
    }
}
internal sealed partial class Project3DPane
{
    internal void VerifyEditFeedback(Action<bool, string> check)
    {
        brushEditFeedback.SetValue(InteractionFeedbackLayer.MotionAllowedProperty, true);
        Refresh();
        Frame();
        var cap = scene.Single().Sides.Single(s => s.Normal.Z > .99);
        var start = Project(cap.Center)!.Value;
        var end = Project(cap.Center + new B3(0, 0, 64))!.Value;
        BrushDown(start, 1, ModifierKeys.None);
        BrushUp(start, ModifierKeys.None);

        BrushDown(start, 1, ModifierKeys.Shift);
        BrushMove(end, ModifierKeys.Shift);
        check(ghost.Content is Model3DGroup preview && preview.Children.OfType<GeometryModel3D>()
            .Count(m => m.Material is DiffuseMaterial { Brush: SolidColorBrush ink } &&
                ink.Color == EditorCanvas.Brush(scene.Single().Color).Color) == scene.Single().Sides.Count &&
            !brushEditFeedback.IsAnimating, "The staged extrusion keeps the original surface color until release");
        CancelActiveInput();
        check(ghost.Content == null && !brushEditFeedback.IsAnimating, "Cancelling the gesture clears the preview and plays no animation");

        BrushDown(start, 1, ModifierKeys.Shift);
        BrushMove(end, ModifierKeys.Shift);
        BrushUp(end, ModifierKeys.Shift);
        check(host.Document.Brushes.Single().Corners.Max(p => p.Z) > cap.Center.Z &&
            brushEditFeedback.ActiveCues.Contains(FeedbackCue.BrushEdit), "Committing the extrusion starts an edit wave");
        brushEditFeedback.DrawFrame(Stopwatch.GetTimestamp() + Stopwatch.Frequency / 8);
        var wave = ((DrawingVisual)VisualTreeHelper.GetChild(brushEditFeedback, 0)).Drawing;
        check(wave != null && wave.Bounds.Width > 0 && wave.Bounds.Height > 0,
            "The wave draws projected lines over the faces edited by the extrusion");
        brushEditFeedback.DrawFrame(Stopwatch.GetTimestamp() + Stopwatch.Frequency);
        check(!brushEditFeedback.IsAnimating && !brushEditFeedback.ActiveCues.Any(), "The edit wave stops drawing once it expires");

        var selection = objects.ToArray();
        ActiveTool = EditorTool.Clip3D;
        clips.Add(cap.Center);
        check(TryDeactivateTool() && ActiveTool == EditorTool.Select && clips.Count == 0 && objects.SetEquals(selection),
            "Deactivate Current Tool leaves Clip immediately and preserves the brush selection");
        host.Undo();
        InterfaceLayoutTests.Layout(host);
        check(scene.Single().Corners.Max(p => p.Z) == cap.Center.Z && !brushEditFeedback.IsAnimating,
            "Undo restores the extrusion in the standalone 3D view without replaying the wave");
        host.Shortcuts.ConstructionFeedback = false;
        var currentBrush = scene.Single();
        ApplyEdits(new() { [currentBrush.Id] = [BrushGeometry.Transform(currentBrush, p => p + new B3(32, 0, 0), true)] });
        check(!brushEditFeedback.IsAnimating, "Disabling Construction feedback prevents the 3D edit wave");
        host.Shortcuts.ConstructionFeedback = true;
        host.Undo();
        InterfaceLayoutTests.Layout(host);
    }

    internal void VerifyCameraKeys(Action<bool, string> check)
    {
        Basis(out var forward, out var right, out _);
        foreach (var (key, direction) in new[] { (Key.Z, forward), (Key.Q, right * -1), (Key.S, forward * -1), (Key.D, right) })
        {
            var before = Eye;
            var accepted = HandleFlightKey(new Shortcut(key, ModifierKeys.None));
            AdvanceFlight(1d / 90);
            var delta = Eye - before;
            StopFlight();
            check(accepted && delta.Dot(direction) > .1, $"The default {key} shortcut moves the 3D camera in its expected direction");
        }
        Frame();
    }

    internal void VerifySelectionPresentation(Action<bool, string> check)
    {
        Refresh();
        Frame();
        var cap = scene.Single().Sides.Single(s => s.Normal.Z > .99);
        var cursor = Project(cap.Center)!.Value;
        BrushDown(cursor, 1, ModifierKeys.None);
        BrushUp(cursor, ModifierKeys.None);
        hover = null;
        overlay.InvalidateVisual();
        InterfaceLayoutTests.Layout(host);
        check(selectionEdges3D.Count == 12 && hiddenSelectionOutline != null &&
            hiddenSelectionPen.Thickness <= 2 && hiddenSelectionPen.Brush.Opacity < 1 &&
            visibleSelectionOutline.Content != null,
            "The selected cube shows all twelve edges with a thin, dimmer overlay for occluded edges");
        BrushDown(cursor, 1, ModifierKeys.Control);
        BrushUp(cursor, ModifierKeys.Control);
        InterfaceLayoutTests.Layout(host);
        check(selectionEdges3D.Count == 0 && visibleSelectionOutline.Content == null && hiddenSelectionOutline == null &&
            objects.Count == 0, "Deselecting the box removes its highlight");
    }

    internal void VerifyGestures(string output, Action<bool, string> check)
    {
        void Set(EditorTool tool) { ActiveTool = tool; host.UpdateInspector(); InterfaceLayoutTests.Layout(host); Refresh(); }
        void Sync() { InterfaceLayoutTests.Layout(host); Refresh(); }
        Point Screen(B3 p) => Project(p) ?? throw new InvalidOperationException("Off-camera point");
        void Click(B3 p, ModifierKeys keys = ModifierKeys.None, int clicks = 1)
        {
            var pixel = Screen(p); BrushDown(pixel, clicks, keys); BrushUp(pixel, keys);
        }
        void Drag(B3 a, B3 b, ModifierKeys keys = ModifierKeys.None)
        {
            BrushDown(Screen(a), 1, keys); BrushMove(Screen(b), keys); BrushUp(Screen(b), keys);
        }
        Refresh(); Frame(); Sync();
        var a = scene.First(b => b.Corners.Min(p => p.X) == 0); var b = scene.First(b => b != a);
        check(scene.Count == 2 && scene.All(BrushGeometry.Valid), "Two existing plan extrusions appear as two valid six-sided solids");
        check(faceGrid.Content is GeometryModel3D { Geometry: MeshGeometry3D m } && m.Positions.Count > 0, "Faces carry projected world-grid geometry");
        Click(new(48, 48, 128)); Click(new(-224, 64, 128), ModifierKeys.Control);
        check(objects.SetEquals(new[] { a.Id, b.Id }), "Click selects a brush and Ctrl-click adds another");
        Click(new(32, 32, 128)); check(objects.SetEquals(new[] { a.Id }), "Plain click away from a handle selects only the target brush"); Set(EditorTool.Shear3D);
        var handle = Handles().Single(h => h.Normal == B3.Axis(0));
        Drag(handle.Center, handle.Center + B3.Axis(2) * 32, ModifierKeys.Alt);
        Sync(); var sheared = scene.Single(s => s.Id == a.Id);
        var slope = sheared.Sides.Single(f => f.Id == "top");
        check(slope.Normal.Z > 0 && slope.Normal.Z < .999 && sheared.Sides.Count == 6, "Vertical side drag shears the selected box and keeps six faces");
        check(a.Sides.All(f => f.Points.Select((p, i) => (f.UV.Map(p) - sheared.Sides.Single(k => k.Id == f.Id).UV.Map(sheared.Sides.Single(k => k.Id == f.Id).Points[i])).Length < 1e-6).All(x => x)), "Shear alignment lock preserves UV at corresponding vertices on every face");
        host.Undo(); Sync(); check(scene.Single(s => s.Id == a.Id).Sides.Single(f => f.Id == "top").Normal.Z == 1, "Undo restores the flat top through the shared history");
        host.Redo(); Sync();
        elevation = 1.18; UpdateCamera();
        Set(EditorTool.Select); Click(new(-224, 64, 128)); Set(EditorTool.Clip3D);
        ClipMode = 2; Click(new(-192, 32, 128)); Click(new(-192, 96, 128));
        check(clips.SequenceEqual(new[] { new B3(-192, 32, 128), new B3(-192, 96, 128) }), "Projected clip points land on the chosen grid intersections: " + string.Join(" / ", clips));
        check(proposals.Values.Single().Count == 2, "Two projected grid points preview both halves");
        var originalClip = clips[1];
        Drag(originalClip, new(-192, 64, 128));
        check(clips.Count == 2 && clips[1] == new B3(-192, 64, 128), "A clip point can be dragged along the projected face grid");
        Click(new(-192, 0, 64));
        check(clips.Count == 3 && proposals.Values.Single().Count == 2, "A third point on a different surface fixes the clipping plane");
        ClipMode = 1; check(proposals.Values.Single().Count == 1, "Keep front previews one half");
        ClipMode = 0; check(proposals.Values.Single().Count == 1, "Keep back previews one half");
        Click(new(32, 32, 136), ModifierKeys.None, 2);
        check(clips.Count == 3 && Math.Abs((clips[1] - clips[0]).Cross(clips[2] - clips[0]).Unit.Dot(slope.Normal)) > .999,
            "Double click matches all three plane points to an existing tilted surface");
        BrushKey(Key.Escape); check(clips.Count==2,"Escape removes only the last clip point"); BrushKey(Key.Escape); BrushKey(Key.Escape);
        ClipMode = 2; Click(new(-192, 32, 128)); Click(new(-192, 96, 128)); ConfirmBrush(); Sync();
        check(scene.Count == 3 && scene.All(BrushGeometry.Valid) && scene.All(s => s.Sides.Count == 6), "Keep both creates two independent rectangular halves without triangulation");
        var ranges = scene.Select(s => s.Id + " [" + s.Corners.Min(p => p.X) + "," + s.Corners.Max(p => p.X) + "]").ToArray();
        check(Math.Abs(scene.Where(s => s.Id != a.Id).Sum(s => s.Corners.Max(p => p.X) - s.Corners.Min(p => p.X)) - 128) < 1e-7, "The two halves exactly span the original width: " + string.Join("; ", ranges));
        Set(EditorTool.Select); Click(new(-224, 64, 128), ModifierKeys.Shift);
        check(SurfaceSelection.Count() == 1 && InterfaceLayoutTests.Children<UVEditor>(host).Any(), "Shift-click opens the Face inspector on the picked surface");
        Click(new(-160, 64, 128), ModifierKeys.Control | ModifierKeys.Shift);
        check(SurfaceSelection.Count() == 2, "Ctrl+Shift-click adds a face from another brush");
        InterfaceLayoutTests.Children<Button>(host).Single(btn => AutomationProperties.GetName(btn) == "coat_panel")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(SurfaceSelection.All(x => x.Side.UV.Material == "coat_panel"), "Material assignment reaches both selected faces");
        Click(new(-160, 64, 128), ModifierKeys.Control | ModifierKeys.Shift);
        check(SurfaceSelection.Count() == 1, "Ctrl+Shift-click toggles a face out of the selection");
        TextBox Field(string name) => InterfaceLayoutTests.Children<TextBox>(host)
            .Single(f => AutomationProperties.GetName(f) == L.T(name));
        void ButtonClick(string name) => InterfaceLayoutTests.Children<Button>(host)
            .Single(btn => AutomationProperties.GetName(btn) == L.T(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ButtonClick("Lier les échelles U et V");
        foreach (var (axis, value) in new[] { ("Échelle U", ".5"), ("Échelle V", "-1.25") })
        {
            var field = Field(axis); field.Text = value;
            field.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(field), 0, Key.Enter)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        }
        Field("Angle (°)").Text = "9*3"; Field("Décalage U").Text = "13.5"; Field("Décalage V").Text = "-7.25";
        ButtonClick("Appliquer les UV");
        check(SurfaceSelection.Single().Side.UV is { Rotation: 27, ScaleU: .5, ScaleV: -1.25, OffsetU: 13.5, OffsetV: -7.25 },
            "Face inspector numeric controls commit arithmetic, offsets, rotation and signed scales");
        var source = SurfaceSelection.Single(); slope = scene.Single(s => s.Id == a.Id).Sides.Single(s => s.Id == "top");
        Click(slope.Center, ModifierKeys.Alt); Sync();
        var target = scene.Single(s => s.Id == a.Id).Sides.Single(s => s.Id == "top");
        check(SurfaceSelection.Single().Key == source.Key && target.UV.Material == "coat_panel" && target.Points.All(p => (target.UV.Map(p) - source.Side.UV.Map(p)).Length < 1e-7),
            "Alt-click projects nonstandard UVs onto the sloped face and keeps its source selected");
        var thirdHit=Pick(Screen(new(-160,32,128)))!;
        var otherFace=thirdHit.Brush.Sides.Single(s=>s.Normal.Y<-.99);
        var beforeOnly=otherFace.UV;
        Click(otherFace.Center,ModifierKeys.Alt | ModifierKeys.Control); Sync();
        var only=scene.Single(b=>b.Id==thirdHit.Brush.Id).Sides.Single(s=>s.Id==otherFace.Id);
        check(only.UV == (beforeOnly with {Material="coat_panel"}) && only.ContentFlags==otherFace.ContentFlags && SurfaceSelection.Single().Key==source.Key,
            "Ctrl+Alt transfers the material to a third face, preserving the target projection, flags and selected source");
        MainWindow.SaveVisual((FrameworkElement)host.Content, Path.Combine(output, "face-inspector.png"));

        var savedScene = host.Document.Serialize();
        var neighbor=scene.SelectMany(br=>br.Sides).Single(s=>s.Normal.Z>.999 && s.Center.X==-160);
        var initialUV=neighbor.UV;var priorHistory=host.History.Latest;
        Click(neighbor.Center,ModifierKeys.Alt|ModifierKeys.Shift);
        Click(neighbor.Center,ModifierKeys.Alt|ModifierKeys.Shift,2);
        check(SurfaceSelection.Count()==2 && scene.SelectMany(br=>br.Sides).Single(s=>s.Id==neighbor.Id && s.Center==neighbor.Center).UV==initialUV && host.History.Latest==priorHistory,
            "Shift+Alt double-click extends across adjacent coplanar caps and undoes the provisional single-click transfer");
        // Construction and handle edits are exercised on the same scene, then undone.
        Set(EditorTool.Brush3D); Click(slope.Center, ModifierKeys.None, 2);
        check(construction.Count == 4 && newBrush == null, "Double click acquires the four original vertices of an inclined face");
        Drag(slope.Center, slope.Center + slope.Normal * 64, ModifierKeys.Shift);
        check(newBrush!=null && scene.Count==3,"A brush extrusion stays in preview until Enter"); BrushKey(Key.Enter); Sync(); check(newBrush == null && scene.Count == 4 && host.Document.Brushes.Last().Sides.Count == 6, "Enter commits one convex brush");
        host.Undo(); Sync(); check(scene.Count == 3, "Undo removes the newly constructed brush from both views");
        Set(EditorTool.Brush3D); var basePoint = new B3(-256, 32, 128);
        Drag(basePoint, new(-224, 96, 128));
        check(construction.Count == 4, "Dragging on a reference face places a rectangular base");
        CancelBrushGesture(true);
        Set(EditorTool.Select); Click(new(-224, 64, 128));
        SetObjectMode(false); host.Canvas.Mode = SelectionMode.Vertex; Sync();
        var all = Handles().ToList(); check(all.Count == 8, "Vertex handles cover all eight corners");
        // Select and move a back corner through the visible projection.
        var corner = all.OrderByDescending(h => (h.Center - Eye).Length).First();
        Drag(corner.Center, corner.Center + B3.Axis(2) * 32, ModifierKeys.Alt);
        Sync(); check(scene.Any(s => s.Corners.Contains(corner.Center + B3.Axis(2) * 32)), "A back-side vertex handle moves by a snapped vertical step");
        host.Undo(); Sync();
        Click(new(-224, 64, 128)); host.Canvas.Mode = SelectionMode.Edge; Sync();
        check(Handles().Count() == 12, "Edge handles sit on the twelve edge midpoints");
        var edge = Handles().OrderBy(h => (h.Center - Eye).Length).First();
        Drag(edge.Center, edge.Center + B3.Axis(2) * 32, ModifierKeys.Alt); Sync();
        check(edge.Points.All(p => Objects.Single().Corners.Contains(p + B3.Axis(2) * 32)), "An edge drag moves both endpoints by the snapped delta");
        host.Undo(); Sync(); SetObjectMode(true); Click(new(-224, 64, 128)); SetObjectMode(false);
        host.Canvas.Mode = SelectionMode.Face; Sync(); check(Handles().Count() == 6, "Face handles cover all six sides including the rear side");
        var back = Handles().First(h => h.Normal == new B3(0, 0, -1));
        Drag(back.Center, back.Center + back.Normal * 32,ModifierKeys.Alt); Sync();
        check(Objects.Single().Corners.Min(p => p.Z) == -32, "Dragging the hidden bottom face handle moves its plane along the outward normal");
        host.Undo(); Sync(); SetObjectMode(true); Click(new(-224, 64, 128)); SetObjectMode(false);
        host.Canvas.Mode = SelectionMode.Vertex; Sync();
        Rect region = Rect.Empty; foreach (var h in Handles()) region.Union(Screen(h.Center));
        region.Inflate(10, 10);
        BrushDown(region.TopLeft, 1, ModifierKeys.None); BrushMove(region.BottomRight, ModifierKeys.None); BrushUp(region.BottomRight, ModifierKeys.None);
        check(handles.Count == 8, "A selection rectangle collects the eight projected vertex handles in one gesture");
        handles.Clear();
        var v = Handles().First(); BrushDown(Screen(v.Center), 1, ModifierKeys.None); BrushUp(Screen(v.Center), ModifierKeys.None);
        check(BrushKey(Key.Delete), "Vertex deletion goes through the geometry tool");
        Sync(); check(scene.Any(s => s.Corners.Count() == 7), "Removing one corner leaves a valid seven-vertex hull");
        host.Undo(); Sync();

        // Insert and fuse via the same snapped handle controller as the viewport.
        SetObjectMode(true); Click(new(-224, 64, 128)); SetObjectMode(false); host.Canvas.Mode = SelectionMode.Vertex; Sync();
        var seed = new B3(-224, 64, 128);
        Drag(seed, seed + B3.Axis(2) * 64, ModifierKeys.Shift);
        Sync(); var raised = Objects.Single().Corners.MaxBy(p => p.Z);
        check(Objects.Single().Corners.Count() == 9 && raised.Z > 128, "Shift-drag splits a face with a new convex-hull vertex");
        var targetCorner = Objects.Single().Corners.Where(p => p.Z == 128).OrderBy(p => (p - raised).Length).First();
        var sameHeight = new B3(targetCorner.X, targetCorner.Y, raised.Z);
        Drag(raised, sameHeight); Sync();
        // A move may already displace a now-interior corner from the convex hull.
        var peaked = Objects.Single().Corners.MaxBy(p => p.Z);
        Drag(peaked, new B3(peaked.X, peaked.Y, 128), ModifierKeys.Alt); Sync();
        check(Objects.Single().Corners.Count() <= 8 && BrushGeometry.Valid(Objects.Single()), "Dragging vertices together merges them and leaves a closed convex brush");
        // Restore the UV fixture before exercising the common plan transform.
        host.LoadDocument(Plan.Parse(savedScene), ""); Sync();
        SetObjectMode(true); Click(new(-224, 64, 128)); Sync();
        var selectedId = Objects.Single().Id;
        var before = Objects.Single().Corners.Min(p => p.X);
        host.MoveSelection(32, 0); Sync();
        check(scene.Single(s => s.Id == selectedId).Corners.Min(p => p.X) == before + 32, "A 2D transform updates the edited brush in the 3D pane");
        host.Undo(); Sync();
        check(scene.Single(s => s.Id == selectedId).Corners.Min(p => p.X) == before, "The common undo restores the projection and the 3D solid");

        // Keep the edge edit and the prism in the same file as the sheared UV fixture.
        var original = host.Document.Serialize();
        Frame(); elevation=1.18; UpdateCamera(); Sync();
        Set(EditorTool.Brush3D);
        Click(new(-250, 8, 128)); Click(new(-199, 8, 128)); Click(new(-250, 90, 128));
        check(construction.Count==3 && construction.All(p=>p.Z==128),
            "Three interior surface clicks produce three snapped points on the support");
        Drag(new(-232, 32, 128), new(-232, 32, 192), ModifierKeys.Shift);
        BrushKey(Key.Enter); Sync();
        check(scene.Count == 4 && scene.Count(s => s.Sides.Count == 5) == 1,
            "The freeform triangular prism and the sheared pillar coexist as independent solids");
        Set(EditorTool.Select); SetObjectMode(true); Click(new(-160, 64, 128));
        SetObjectMode(false); host.Canvas.Mode = SelectionMode.Edge; Sync();
        var upperEdge = Handles().First(h => h.Center.Z == 128 && h.Points.All(v => v.Z == 128));
        Drag(upperEdge.Center, upperEdge.Center + B3.Axis(2) * 32, ModifierKeys.Alt); Sync();
        check(upperEdge.Points.All(v => Objects.Single().Corners.Contains(v + B3.Axis(2) * 32)),
            "Both endpoints of the edited edge move before saving the combined scene");
        string projectPath = Path.GetFullPath(Path.Combine(output, "brush-workflow.coat"));
        host.SaveProjectTo(projectPath);
        var editedMap = MapExporter.Export(host.Document);
        host.LoadDocument(new Plan(), "");
        host.OpenPath(projectPath); Sync();
        var restoredMap = MapExporter.Export(host.Document);
        check(restoredMap.Text == editedMap.Text && restoredMap.BrushCount == 4,
            "Saving and reopening preserves the edge edit, shear and prism as four convex brushes");
        host.WriteProjectMap(Path.Combine(output, "brush-workflow.map"), restoredMap);
        host.LoadDocument(Plan.Parse(original), ""); Sync();
    }
    internal void VerifySweepPatch(string output,Action<bool,string> check)
    {
        var solid=scene.First(b=>b.Corners.Min(v=>v.X)<0);
        var cap=solid.Sides.Single(s=>s.Normal.Z>.999);
        void ClickTool(EditorTool tool)
        {
            var button=InterfaceLayoutTests.Children<Button>(host).First(b=>AutomationProperties.GetName(b)==L.T(tool==EditorTool.Patch3D?"Points de contrôle":"Balayage"));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); InterfaceLayoutTests.Layout(host);
        }
        void Drag(B3 a,B3 b,ModifierKeys keys)
        {
            var from=Project(a)!.Value; var to=Project(b)!.Value;
            BrushDown(from,1,keys);BrushMove(to,keys);BrushUp(to,keys);
        }
        host.DefaultBrushTool();var at=Project(cap.Center)!.Value;
        BrushDown(at,1,ModifierKeys.Shift);BrushUp(at,ModifierKeys.Shift);
        host.Canvas.Transform=TransformKind.Rotation;
        var original=solid.Corners.ToArray();var pivot=Pivot;
        var quarter=Ring(pivot,2).ToList();
        Drag(quarter[4],quarter[quarter.Count/4+4],ModifierKeys.None);Refresh();
        check(!Objects.Single().Corners.ToHashSet().SetEquals(original) && Objects.Single().Sides.Count==6,"Dragging the Z ring rotates one native brush");host.Undo();Refresh();
        host.Canvas.Transform=TransformKind.Translation;BrushDown(at,1,ModifierKeys.None);BrushUp(at,ModifierKeys.None);
        host.Canvas.Transform=TransformKind.Scale;NumericFactors=new(1.5,1,2);NumericTransform(false);Refresh();
        check(Objects.Single().Corners.Max(v=>v.Z)-Objects.Single().Corners.Min(v=>v.Z)==256 && Objects.Single().Sides.Count==6,"XYZ numeric scaling doubles height while preserving six planes");host.Undo();Refresh();
        host.DefaultBrushTool();BrushDown(at,1,ModifierKeys.Shift);BrushUp(at,ModifierKeys.Shift);
        ClickTool(EditorTool.Sweep3D);
        check(ActiveTool==EditorTool.Sweep3D && SurfaceSelection.Single().Key.Brush==solid.Id,"The plan toolbar activates the shared sweep on the surface picked in perspective");
        var n=scene.Count;
        Drag(cap.Center,cap.Center+B3.Axis(2)*64,ModifierKeys.Alt);
        var end=SweepCenter+sweepDelta;
        Drag(end,end+B3.Axis(0)*32,ModifierKeys.None);
        foreach(int path in new[]{0,1,2})
        {
            SweepPath=path;SweepIterations=2;SweepSegments=3;UpdateSweep();
            check(sweepPreview.Count==6 && sweepPreview.All(BrushGeometry.Valid) && scene.Count==n,"Sweep path "+path+" previews six valid solids without editing the document");
        }
        BrushKey(Key.Enter);Refresh();
        check(scene.Count==n+6,"Enter commits the complete sweep");host.Undo();Refresh();
        check(scene.Count==n,"One Undo removes all six sweep segments");
        host.DefaultBrushTool();BrushDown(at,1,ModifierKeys.Shift);BrushUp(at,ModifierKeys.Shift);
        ClickTool(EditorTool.Patch3D);
        void ActionButton(string label)=>InterfaceLayoutTests.Children<Button>(host).First(b=>Equals(b.Content,L.T(label))).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ActionButton("Créer un patch Quake III");ActionButton("Ligne +");
        var patch=host.Document.Patches.Single();var control=patch.At(2,1);
        check(patch.Rows==5 && patch.Columns==3,"The patch controls subdivide a surface into a rectangular 5 by 3 control mesh");
        Drag(control.Position,control.Position+B3.Axis(2)*32,ModifierKeys.Alt);
        check(host.Document.Patches.Single().At(2,1).Position==control.Position+B3.Axis(2)*32,"Dragging the center control point changes the patch height");
        var map=MapExporter.Export(host.Document);
        var file=Path.GetFullPath(Path.Combine(output,"quake3-patch.coat"));host.SaveProjectTo(file);
        host.LoadDocument(new Plan(),"");host.OpenPath(file);Refresh();
        check(MapExporter.Export(host.Document).Text==map.Text && host.Document.Patches.Single().Valid,"Reopening the Coat project preserves the control mesh, UVs and brush attributes");
        host.WriteProjectMap(Path.Combine(output,"quake3-patch.map"),map);
    }

}
