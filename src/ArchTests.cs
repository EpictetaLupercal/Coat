// Coat — Epicteta Lupercal
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Coat;

public partial class MainWindow
{
    internal static void VerifyArches(string output)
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
        var host = new MainWindow { TestMode = true, ShowInTaskbar = false, Width = 1450, Height = 880 };
        host.Shortcuts.AnimatedMenus = false;
        host.ChangeLanguage("en");
        host.LoadDocument(new Plan { Grid = 16 }, "");
        host.Show(); host.SetDualLayout(DualLayout.Detached);
        InterfaceLayoutTests.Layout(host); InterfaceLayoutTests.Layout(host.secondScreen!);
        var pane = host.EnsureBrushPane();
        T Control<T>(FrameworkElement panel, string name) where T : FrameworkElement => InterfaceLayoutTests.Children<T>(panel)
            .Single(child => AutomationProperties.GetName(child) == name);
        var menu = Control<ComboBox>(host.contextBar, "Brush shape");
        Check(menu.SelectedIndex == 0 && pane.CreationShape == BrushCreation.Box, "Box is the default in the main selection toolbar");
        menu.SelectedIndex = 1;
        Check(Control<ComboBox>(host.projectContextBar!, "Brush shape").SelectedIndex == 1, "The Arch tool selection is shared by the 2D and 3D toolbars");
        Control<TextBox>(host.contextBar, "Number of cuts").Text = "1";
        Check(Control<TextBox>(host.projectContextBar!, "Number of cuts").Text == "1" &&
            pane.CreationArch.Cuts == 1, "Changing the number of cuts in the plan toolbar updates both views");
        var reduced = ArchDefinition.At(pane.CreationArch, default).Generate("min", 0, "#FFFFFF");
        Check(reduced.Count == 2 && reduced.All(b => b.Corners.Count() == 8 && b.Sides.Count == 6 && BrushGeometry.Valid(b)),
            "One cut creates two valid six-sided voussoirs");
        Control<TextBox>(host.projectContextBar!, "Number of cuts").Text = "7";
        pane.CheckArchPlacement(Check, output);
        var root = host.Document.Brushes.Single(b => b.Arch != null);
        var members = host.Document.ArchMembers(root.Id);
        Check(members.Length == 8 && members.All(b => BrushGeometry.Valid(b) && b.Sides.Count == 6 && b.Corners.Count() == 8) &&
            members.Zip(members.Skip(1)).All(pair => pair.First.Corners.Intersect(pair.Second.Corners).Count() == 4),
            "Seven cuts create eight convex quadrilateral extrusions with four bit-identical shared vertices per joint");
        var corners = members.SelectMany(b => b.Corners).ToArray();
        var spec = root.Arch!;
        var profile = corners.Select(p => new V2(p.X - spec.Origin.X, p.Z - spec.Origin.Z)).Distinct().ToArray();
        Check(profile.Length == 18 && profile.Count(p => Math.Abs(p.Length - 64) < 1e-8) == 9 &&
            profile.Count(p => Math.Abs(p.Length - 80) < 1e-8) == 9, "The profile samples each of the two concentric semicircles at nine points");
        Check(Math.Abs(corners.Max(p => p.Z) - spec.Origin.Z - 80) < 1e-8 &&
            Math.Abs(corners.Max(p => p.Y) - corners.Min(p => p.Y) - 32) < 1e-8 &&
            corners.Contains(spec.Origin + new B3(64,0,0)) && corners.Contains(spec.Origin + new B3(-64,0,0)),
            "Width 128, thickness 16 and depth 32 produce the specified spring points and outer height");
        string initial = host.Document.Serialize();
        var map = MapExporter.Export(Plan.Parse(initial));
        Check(map.BrushCount == 8 && map.Text.Split('\n').Count(line => line.StartsWith("( ")) == 48,
            "The saved arch exports as eight Valve 220 brushes with six planes each");
        File.WriteAllText(Path.Combine(output, "round-arch.map"), map.Text);

        host.Canvas.SelectSceneBrushes([members[3]]);
        host.ShowInspectorPage(InspectorPage.Selection);
        Check(host.Canvas.SelectedBrushes.SetEquals(members.Select(b => b.Id)), "Picking one part selects the whole parametric arch");
        host.ScaleSelection(1.25, .75);
        var scaled = host.Document.Brushes.Single(b => b.Arch != null);
        Check(scaled.Arch!.AxisX == new B3(1.25,0,0) && scaled.Arch.AxisY == new B3(0,.75,0) &&
            scaled.Arch.Dimensions == spec.Dimensions, "Scaling in 2D changes the arch transform and retains the parametric dimensions");
        host.Undo();
        Check(host.Document.Serialize() == initial, "One undo restores all transformed parts");
        host.Canvas.SelectSceneBrushes([host.Document.Brushes[0]]);
        pane.CheckArchMaterial(Check);
        string textured = host.Document.Serialize();
        host.ShowInspectorPage(InspectorPage.Selection);
        var cuts = Control<TextBox>(host.mainInspector!, "Number of cuts");
        cuts.Text = "3";
        Check(pane.ArchDraftCount == 4 && host.Document.Serialize() == textured, "Changing selected-arch parameters previews four pieces before applying");
        var apply = Control<Button>(host.mainInspector!, "Apply");
        PanelClick(apply);
        Check(host.Document.Brushes.Count == 4 && host.Document.Brushes.All(b => b.Sides[0].UV.Material == "arch_test") &&
            host.Document.Brushes.Single(b => b.Arch != null).Arch!.Dimensions.Cuts == 3,
            "Applying the new segmentation preserves the corresponding face material and valid arch definition");
        host.Undo();
        Check(host.Document.Serialize() == textured, "One undo restores the prior eight-part shape and materials");

        host.Canvas.SelectSceneBrushes([host.Document.Brushes[0]]);
        var convert = Control<Button>(host.mainInspector!, "Convert to Brushes");
        PanelClick(convert);
        Check(host.Document.Brushes.Count == 8 && host.Document.Brushes.All(b => b.ArchId == null && b.Arch == null) &&
            MapExporter.Export(host.Document).GeometryFingerprint == MapExporter.Export(Plan.Parse(textured)).GeometryFingerprint,
            "Convert to Brushes releases all eight independent parts and preserves the exact export geometry");
        host.Canvas.SelectSceneBrushes([host.Document.Brushes[2]]);
        Check(host.Canvas.SelectedBrushes.Count == 1, "Converted voussoirs can be selected independently");
        host.Undo();
        Check(host.Document.Serialize() == textured, "One undo restores the parametric arch after conversion");

        host.SetDualLayout(DualLayout.Off);
        host.Canvas.Center = default; host.Canvas.Zoom = 1;
        host.LoadDocument(new Plan { Grid = 16 }, "");
        InterfaceLayoutTests.Layout(host);
        host.ShowInspectorPage(InspectorPage.Selection);
        Control<ComboBox>(host.mainInspector!, "Orientation").SelectedItem = "XY";
        pane.CheckPlanArch(Check);
        Check(host.Document.Brushes.Count == 8 && host.Document.Brushes.All(b => b.Corners.All(p => p.Z == 0 || p.Z == 32)) &&
            host.Document.Brushes.Single(b => b.Arch != null).Arch!.Dimensions.Orientation == ArchOrientation.XY,
            "The 2D tool creates the eight XY voussoirs at the current level, extruded in Z");
        host.Close(); app.Shutdown();
    }
}

internal sealed partial class Project3DPane
{
    internal int ArchDraftCount => proposals.Values.Sum(parts => parts.Count);

    internal void CheckArchPlacement(Action<bool,string> check, string output)
    {
        Refresh(); Frame();
        var start = Project(new(-48,-32,0))!.Value;
        var end = Project(new(9,10,0))!.Value;
        BrushDown(start, 1, ModifierKeys.None);
        BrushMove(end, ModifierKeys.None);
        check(archPreview.Count == 8 && boxPreview.Content != null && host.Document.Brushes.Count == 0 &&
            archPreview[0].Arch?.Origin == new B3(16, 16, 0), "3D drag previews the eight brushes at the snapped placement without modifying the plan");
        MainWindow.SaveVisual(this, Path.Combine(output, "arch-preview.png"));
        BrushUp(end, ModifierKeys.None);
        check(archPreview.Count == 0 && scene.Count == 8, "Releasing the drag commits the preview and synchronizes the 3D scene");
    }

    internal void CheckArchMaterial(Action<bool,string> check)
    {
        Refresh();
        var members = scene.Where(b => b.ArchId != null).ToArray();
        surfaces.Clear();
        foreach (var member in members) surfaces.Add(new SurfaceRef(member.Id, member.Sides[0].Id));
        ApplySurfaces(side => side.UV with { Material = "arch_test", ScaleU = .5, OffsetU = 8 });
        check(host.Document.Brushes.All(b => b.Sides[0].UV is { Material: "arch_test", ScaleU: .5, OffsetU: 8 } && b.ArchId != null),
            "Material and UV changes edit the faces without converting the arch");
    }

    internal void CheckPlanArch(Action<bool,string> check)
    {
        var start = host.Canvas.Screen(new(-48,-32));
        var end = host.Canvas.Screen(new(34,65));
        PlanDown(start, 1, ModifierKeys.None, false); PlanMove(end, ModifierKeys.None);
        check(archPreview.Count == 8 && archPreview[0].Arch?.Origin == new B3(32,64,0) &&
            host.Document.Brushes.Count == 0, "The plan preview shares the same geometry and snapped placement");
        PlanUp(end, ModifierKeys.None);
    }
}
