// Coat — Epicteta Lupercal
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Coat;

public partial class MainWindow
{
    internal static void VerifyMaterialEditing(string output)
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
        var host = new MainWindow { TestMode = true, ShowInTaskbar = false, Width = 1200, Height = 880 };
        host.Shortcuts.AnimatedMenus = false;
        host.ChangeLanguage("en");
        string name = "uv_test_" + Guid.NewGuid().ToString("N");
        string file = Path.Combine(MaterialLibrary.Folder, name + ".png");
        try
        {
            var brush = BrushGeometry.Prism(new(0,0,64,[new(0,0), new(128,0), new(128,96), new(0,96)]), "fixture");
            var top = brush.Sides.FindIndex(s => s.Normal.Z > .99);
            brush.Sides[top] = brush.Sides[top] with { UV = brush.Sides[top].UV with { ScaleU = .5, OffsetU = 8 } };
            var plan = new Plan { Version = 7 }; plan.Brushes.Add(brush);
            host.LoadDocument(plan, ""); host.Show(); host.SetDualLayout(DualLayout.Detached);
            void Layout() { InterfaceLayoutTests.Layout(host); InterfaceLayoutTests.Layout(host.secondScreen!); }
            Layout();
            var pane = host.EnsureBrushPane();
            pane.Frame(); pane.SelectTestFace(); Layout();
            T Named<T>(FrameworkElement panel, string label) where T : FrameworkElement => InterfaceLayoutTests.Children<T>(panel)
                .Single(c => AutomationProperties.GetName(c) == L.T(label));
            FaceUV Current() => pane.SurfaceSelection.Single().Side.UV;
            Check(Current().ScaleU == .5 && host.LinkUvScale, "The selected top face opens with linked UV scales by default");
            var tile = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null,
                new byte[] { 0,0,255,255, 0,255,0,255, 255,0,0,255, 255,255,255,255 }, 8);
            using (var stream = File.Create(file))
            {
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(tile)); png.Save(stream);
            }
            var timeout = System.Diagnostics.Stopwatch.StartNew();
            while (!MaterialLibrary.Names.Contains(name) && timeout.Elapsed.TotalSeconds < 5)
            { Layout(); System.Threading.Thread.Sleep(35); }
            Check(MaterialLibrary.Names.Contains(name), "Adding a PNG while Face is open refreshes the library");
            var thumb = Named<Button>(host.mainInspector!, name);
            Check(InterfaceLayoutTests.Children<Image>(thumb).Any(i => i.Source != null) &&
                ((Panel)thumb.Parent).Background.ToString() == "#FF000000", "The material name and image appear on the black gallery");
            string untextured = host.Document.Serialize();
            PanelClick(thumb); Layout();
            string textured = host.Document.Serialize();
            Check(Current().Material == name && Plan.Parse(textured).MaterialImages.ContainsKey(name), "Clicking the tile applies the material and embeds its image in the saved plan");
            Check(host.Document.Brushes.Single().Sides.Count(s => s.UV.Material == name) == 1,
                "An explicitly selected face takes precedence over the brush selection");
            host.Undo();
            Check(host.Document.Serialize() == untextured, "One undo removes both the material assignment and new embedded image");
            host.Redo(); Layout(); pane.Frame(); pane.SelectTestFace(); Layout();
            var slider = Named<Slider>(host.mainInspector!, "Échelle U");
            slider.BringIntoView(); host.Activate(); Layout(); slider.Focus();
            void MouseButtonEvent(RoutedEvent ev) => slider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = ev });
            MouseButtonEvent(UIElement.PreviewMouseLeftButtonDownEvent);
            Check(slider.IsMouseCaptured, "The U slider captures a press on its bar");
            var track = (System.Windows.Controls.Primitives.Track)slider.Template.FindName("PART_Track", slider);
            Check(track.ActualWidth > 65 && track.Thumb.ActualWidth > 6, "The draggable track and thumb are visible at the standard inspector width");
            double atPointer = Math.Clamp(track.ValueFromPoint(Mouse.GetPosition(track)), slider.Minimum, slider.Maximum);
            slider.Value = atPointer < 0 ? 1 : -1;
            slider.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.PreviewMouseMoveEvent });
            Check(Math.Abs(slider.Value - atPointer) < .001, "A captured mouse move reads the pointer position along the bar");
            foreach (double stop in new[] { -.5, 0d })
            {
                slider.Value = stop;
                double u = Math.Pow(2, stop), v = u * 2;
                foreach (var panel in new[] { host.mainInspector!, host.detachedInspector! })
                {
                    bool Matches(string key, double value) => double.TryParse(Named<TextBox>(panel,key).Text, L.Culture, out var number) &&
                        Math.Abs(number - value) < 1e-8;
                    Check(Matches("Échelle U",u) && Matches("Échelle V",v) &&
                        panel.UvEditor?.ScalePreview is { } preview && Math.Abs(preview.ScaleV-v) < 1e-9,
                        $"Both numbers and UV preview update during drag at U={u:G4} in the {(panel == host.mainInspector ? "main" : "detached")} window");
                }
                Check(pane.LiveMeshMatches(u,v) && host.Document.Serialize() == textured, "3D mesh UVs update during drag while the saved state stays at the start of the gesture");
            }
            MouseButtonEvent(UIElement.PreviewMouseLeftButtonUpEvent); Layout();
            Check(!slider.IsMouseCaptured && Current() is { ScaleU: 1, ScaleV: 2 }, "Releasing the slider commits U=1, V=2 without pressing Enter");
            host.Undo(); Check(host.Document.Serialize() == textured, "A single undo restores the entire slider gesture");
            Layout(); pane.SelectTestFace(); Layout();
            PanelClick(Named<Button>(host.detachedInspector!, "Lier les échelles U et V")); Layout();
            var field = Named<TextBox>(host.detachedInspector!, "Échelle V");
            field.Text = "-5/4";
            field.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(field), 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Check(Current() is { ScaleU: .5, ScaleV: -1.25 }, "An unlocked numeric Enter commits an independent signed V scale");

            pane.AddTestSide();
            PanelClick(Named<Button>(host.mainInspector!, name));
            Check(pane.SurfaceSelection.Count() == 2 && pane.SurfaceSelection.All(s => s.Side.UV.Material == name),
                "One thumbnail click applies the texture to both selected faces");
            Check(host.Document.Brushes.Single().Sides.Count(s => s.UV.Material == name) == 2,
                "Explicit multi-face material assignment leaves the other sides unchanged");
            PanelClick(Named<Button>(host.mainInspector!, "Lier les échelles U et V")); Layout();
            var vSlider = Named<Slider>(host.mainInspector!, "Échelle V");
            vSlider.BringIntoView(); Layout();
            var originalScales = pane.SurfaceSelection.ToDictionary(s => s.Key, s => s.Side.UV);
            string beforeMulti = host.Document.Serialize();
            vSlider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
            vSlider.Value = 1;
            Check(double.Parse(Named<TextBox>(host.mainInspector!, "Échelle V").Text, L.Culture) == -2 &&
                pane.LiveFaceCount == 2, "Dragging the V bar previews both selected textured meshes");
            vSlider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent });
            Check(pane.SurfaceSelection.All(s => s.Side.UV.ScaleV == -2 &&
                Math.Abs(s.Side.UV.ScaleU / s.Side.UV.ScaleV - originalScales[s.Key].ScaleU / originalScales[s.Key].ScaleV) < 1e-8),
                "Linked multi-face edits preserve the individual U/V ratio of each face");
            host.Undo();
            Check(host.Document.Serialize() == beforeMulti, "A multi-face V drag is a single undo step");

            host.Canvas.SelectSceneBrushes(host.Document.Brushes.ToArray());
            host.ShowInspectorPage(InspectorPage.Modifiers);
            var pivot = new B3(70,-24,101);
            for (int axis = 0; axis < 3; axis++)
            {
                host.Canvas.SelectSceneBrushes(host.Document.Brushes.ToArray());
                pane.Pivot = pivot;
                string initial = host.Document.Serialize();
                var original = host.Document.Brushes.Single();
                Named<ComboBox>(host.mainInspector!, "Axe du miroir").SelectedIndex = axis;
                PanelClick(Named<Button>(host.mainInspector!, "Appliquer le miroir"));
                var reflected = Plan.Parse(host.Document.Serialize()).Brushes.Single();
                B3 Mirror(B3 p) => p + B3.Axis(axis) * (2 * (pivot.At(axis) - p.At(axis)));
                Check(BrushGeometry.Valid(reflected) && original.Corners.Select(Mirror).ToHashSet().SetEquals(reflected.Corners) &&
                    original.Sides.All(s => reflected.Sides.Single(f => f.Id == s.Id) is var f && f.UV.Material == s.UV.Material &&
                    s.Points.All(p => (s.UV.Map(p)-f.UV.Map(Mirror(p))).Length < 1e-7)), $"Mirror {"XYZ"[axis]} uses the off-center pivot, preserves winding, materials and UVs");
                var map = MapExporter.Export(host.Document);
                Check(map.BrushCount == 1 && map.Text.Contains(name) && pane.MatchesTestScene(host.Document.Brushes) &&
                    host.Canvas.SelectedBrushes.Contains("fixture"), "Both views share the mirrored brush and it exports as one textured brush");
                host.Undo(); Check(host.Document.Serialize() == initial, "One undo restores all original brush data");
            }
            Layout(); pane.Frame(); pane.SelectTestFace(); Layout();
            string profile = Path.Combine(output, "theme-settings.json");
            var prefs = host.CreatePreferencesWindow(profile); prefs.Show(); InterfaceLayoutTests.Layout(prefs);
            string unchanged = host.Document.Serialize();
            foreach (var (theme, planColor, viewColor, panelColor) in new[] {
                ("Light","#FF282828","#FF282828","#FFF1F2F3"), ("Synthwave","#FF282828","#FF282828","#FF241B2F") })
            {
                Named<ComboBox>(prefs, "Thème").SelectedItem = theme;
                Layout();
                Check(host.Canvas.PlanBackground.ToString() == planColor && pane.Background.ToString() == viewColor &&
                    new[]{host.mainInspector!,host.detachedInspector!}.All(p => p.Background.ToString() == panelColor) &&
                    ShortcutSettings.Load(profile).Theme == theme.ToLowerInvariant() && host.Document.Serialize() == unchanged,
                    $"{theme} applies to both open windows and viewports, persists to disk, and preserves project data");
                SaveVisual((FrameworkElement)host.Content, Path.Combine(output, theme + "-face.png"));
            }
            prefs.Close();

            var objectPlan = new Plan { Version = 7 };
            objectPlan.Brushes.Add(brush);
            objectPlan.Brushes.Add(BrushGeometry.Prism(
                new(0, 0, 64, [new(0, 256), new(128, 256), new(128, 352), new(0, 352)]), "untouched"));
            objectPlan.Brushes.AddRange(ArchDefinition.At(new(Cuts: 2), new(256, 0, 0)).Generate("arch", 0, "#FFFFFF"));
            host.LoadDocument(objectPlan, "");
            var originals = host.Document.Brushes.ToDictionary(b => b.Id);
            host.Canvas.SelectSceneBrushes([originals["fixture"], originals["arch"]]);
            host.OpenFaceInspector();
            Layout();
            Check(!pane.SurfaceSelection.Any(), "Whole-object selection does not select individual faces");
            Check(host.Canvas.SelectedBrushes.SetEquals(originals.Keys.Where(id => id != "untouched")),
                "The brush and every arch segment share the object selection across views");
            string beforeObjects = host.Document.Serialize();
            PanelClick(Named<Button>(host.mainInspector!, name));
            string afterObjects = host.Document.Serialize();
            var parsed = Plan.Parse(afterObjects);
            Check(parsed.MaterialImages.ContainsKey(name), "Assigning a material to whole objects embeds its image");
            Check(parsed.Brushes.Count == originals.Count, "Assigning a material preserves the brush count");
            var missed = parsed.Brushes.Where(b => b.Id != "untouched" && b.Sides.Any(s => s.UV.Material != name))
                .Select(b => $"{b.Id} ({b.Sides.Count(s => s.UV.Material == name)}/{b.Sides.Count})").ToArray();
            Check(missed.Length == 0,
                "One thumbnail click textures every face of selected brushes and the full arch" +
                (missed.Length == 0 ? "" : $" (untextured: {string.Join(", ", missed)})"));
            Check(
                parsed.Brushes.All(b => b.Arch == originals[b.Id].Arch && b.Sides.All(s =>
                    originals[b.Id].Sides.Single(old => old.Id == s.Id) is var old &&
                    s.Points.SequenceEqual(old.Points) &&
                    s.UV == (b.Id == "untouched" ? old.UV : old.UV with { Material = name }))),
                "The material assignment preserves other UV values, arch parameters and unselected brushes");
            host.Undo();
            Check(host.Document.Serialize() == beforeObjects, "One undo removes the object material assignment and embedded image");
            host.Redo();
            Check(host.Document.Serialize() == afterObjects, "One redo restores the complete object material assignment");

            host.Canvas.ClearSelection();
            host.SetProjectTool(pane, EditorTool.Patch3D);
            pane.CreatePatch();
            var patch = host.Document.Patches.Single();
            host.OpenFaceInspector();
            Layout();
            PanelClick(Named<Button>(host.mainInspector!, name));
            var texturedPatch = host.Document.Patches.Single();
            Check(texturedPatch.Material == name && texturedPatch.Points.SequenceEqual(patch.Points),
                "Clicking a material textures the selected patch without changing its control points or UVs");
            host.Undo();
            Check(host.Document.Patches.Single() is var restoredPatch && restoredPatch.Material == patch.Material &&
                restoredPatch.Points.SequenceEqual(patch.Points), "One undo restores the patch material");
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
            host.SetDualLayout(DualLayout.Off); host.Close(); app.Shutdown();
        }
    }
}

internal sealed partial class Project3DPane
{
    internal int LiveFaceCount => previewMeshes.Count;
    internal void AddTestSide()
    {
        var b = scene.Single(); var side = b.Sides.First(s => Math.Abs(s.Normal.Z) < .1);
        SelectSurface(new Hit(b, side, side.Center), true);
    }
    internal bool LiveMeshMatches(double u, double v) => previewMeshes.Count > 0 && previewMeshes.All(entry =>
    {
        var uv = MainWindow.ScaleFace(entry.Side.UV, true, u, true);
        return Math.Abs(uv.ScaleV - v) < 1e-9 && entry.Side.Points.Select((p, i) =>
        {
            var pixel = uv.Map(p);
            return (entry.Mesh.TextureCoordinates[i] - new Point(pixel.X/entry.Size.X, pixel.Y/entry.Size.Y)).Length < 1e-8;
        }).All(matches => matches);
    });
}
