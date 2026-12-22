// Coat — Epicteta Lupercal
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Media3D;

namespace Coat;

public partial class MainWindow
{
    internal static void VerifyModelImport(string output)
    {
        Directory.CreateDirectory(output);
        string report = Path.Combine(output, "checks.txt");
        File.WriteAllText(report, "");
        void Check(bool success, string message)
        {
            File.AppendAllLines(report, [(success ? "PASS " : "FAIL ") + message]);
            if (!success) throw new InvalidOperationException(message);
        }
        const string cube = """
            v -1 0 -1
            v 1 0 -1
            v 1 2 -1
            v -1 2 -1
            v -1 0 1
            v 1 0 1
            v 1 2 1
            v -1 2 1
            f 4 3 2 1
            f 5 6 7 8
            f 1 2 6 5
            f 2 3 7 6
            f 3 4 8 7
            f 4 1 5 8
            """;
        var folder = Directory.CreateDirectory(Path.Combine(output, "library-" + Guid.NewGuid().ToString("N"))).FullName;
        var cubePath = Path.Combine(folder, "Block.obj");
        File.WriteAllText(cubePath, cube);
        var block = ModelAsset.Load(cubePath);
        Check(block.Mesh.Indices.Length == 36 && !block.Approximate && block.Parts.Single().Sides.Count == 6,
            "The six quads of the OBJ become 12 triangles and one convex brush");
        using (var importer = new Assimp.AssimpContext())
        {
            var fixture = importer.ImportFile(cubePath, Assimp.PostProcessSteps.Triangulate);
            foreach (var (format, ext) in new[] { ("fbxa", "fbx"), ("fbx", "fbx"), ("glb2", "glb"), ("stlb", "stl") })
            {
                string path = Path.Combine(output, "Block." + ext);
                Check(importer.ExportFile(fixture, path, format) && ModelAsset.Load(path).Parts.Single().Sides.Count == 6,
                    $"Read and convert a {format} cube");
            }
        }
        var limit = Path.Combine(output, "limit.obj");
        File.WriteAllLines(limit, new[] { "v 0 0 0", "v 1 0 0", "v 1 1 0", "v 0 1 0" }
            .Concat(Enumerable.Repeat("f 1 2 3 4", 10000)));
        var sheet = ModelAsset.Load(limit);
        Check(sheet.Mesh.Indices.Length == 60000 && sheet.Approximate && sheet.Parts.All(BrushGeometry.Valid),
            "Exactly 20,000 triangles after triangulation are accepted and a planar sheet gains thickness");
        File.AppendAllText(limit, "o second\nf 1 2 3\n");
        bool rejected = false;
        try { ModelAsset.Load(limit); }
        catch (InvalidDataException ex) { rejected = ex.Message.Contains("20,000") || ex.Message.Contains("20 000"); }
        Check(rejected, "20,001 triangles across two objects are rejected before geometric simplification");
        var dense = DenseModel();
        var reduced = ModelBrushes.Convert(dense, out bool simplified);
        Check(dense.Indices.Length == 60000 && simplified && reduced.Count is > 0 and <= 256 &&
            reduced.All(BrushGeometry.Valid), $"A 20,000-triangle sphere produces {reduced.Count} valid brush(es)");

        var cornerPath = Path.Combine(folder, "Corner.obj");
        File.WriteAllText(cornerPath, """
            v 0 0 0
            v 3 0 0
            v 3 0 -1
            v 1 0 -1
            v 1 0 -3
            v 0 0 -3
            v 0 1 0
            v 3 1 0
            v 3 1 -1
            v 1 1 -1
            v 1 1 -3
            v 0 1 -3
            f 4 3 2 1
            f 6 5 4 1
            f 7 8 9 10
            f 7 10 11 12
            f 1 2 8 7
            f 2 3 9 8
            f 3 4 10 9
            f 4 5 11 10
            f 5 6 12 11
            f 6 1 7 12
            """);
        var corner = ModelAsset.Load(cornerPath);
        Check(!corner.Approximate && corner.Parts.Count == 2 &&
            corner.Parts.All(b => b.Sides.Any(s => s.Normal.Dot(new B3(32,32,12) - s.Center) > 0)),
            "A closed concave L keeps its notch and produces two convex brushes");

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new MainWindow { TestMode = true, ShowInTaskbar = false, Width = 1280, Height = 820, modelFolder = folder };
        try
        {
            host.Shortcuts.AnimatedMenus = false;
            host.ChangeLanguage("en");
            host.LoadDocument(new Plan { Grid = 16 }, "");
            host.SetDualLayout(DualLayout.Split);
            host.Show();
            InterfaceLayoutTests.Layout(host);
            host.Dispatcher.InvokeAsync(() => PanelClick(PanelButton(host.mainInspector!, "Objets"))).Wait();
            var timeout = System.Diagnostics.Stopwatch.StartNew();
            while (host.loadingModels && timeout.Elapsed.TotalSeconds < 15) InterfaceLayoutTests.Layout(host);
            InterfaceLayoutTests.Layout(host);
            Check(host.modelTiles.Count == 2 && host.selectedModel != null && host.modelMessage == "",
                "Objects opens from the inspector and renders two library previews");
            void Import(string path)
            {
                var task = host.Dispatcher.InvokeAsync(() => host.RefreshModels(path)).Task.Unwrap();
                timeout.Restart();
                while (!task.IsCompleted && timeout.Elapsed.TotalSeconds < 15) InterfaceLayoutTests.Layout(host);
                if (!task.IsCompleted) throw new TimeoutException("Import timed out");
                task.GetAwaiter().GetResult();
            }
            Import(limit);
            Check(host.modelMessage.Contains("20,000") && !File.Exists(Path.Combine(folder, "limit.obj")) &&
                host.Document.Brushes.Count == 0, "Over-budget files stay out of both the library and the scene");
            Import(Path.Combine(output, "Block.fbx"));
            Check(host.selectedModel?.Asset.Name == "Block.fbx" && File.Exists(Path.Combine(folder, "Block.fbx")),
                "The import action copies a validated FBX and selects its preview");
            host.selectedModel = host.modelTiles.Single(t => t.Asset.Name == corner.Name);
            host.UpdateModelPanels();
            var pane = host.EnsureBrushPane();
            var anchor = pane.TestModelAnchor(host.selectedModel.Geometry, Check);
            Check(host.PlaceModel(corner, anchor) && host.Document.Groups.Single().BrushIds.Count == 2 &&
                host.Canvas.SelectedBrushes.Count == 2, "3D placement creates a selected, grouped object");
            var placed = host.Document.Brushes.Select(b => b.Id).ToHashSet();
            host.Undo();
            Check(host.Document.Brushes.Count == 0 && host.Document.Groups.Count == 0, "One undo removes the whole object");
            host.Redo();
            Check(host.Document.Brushes.Select(b => b.Id).ToHashSet().SetEquals(placed), "Redo restores the brush identities");
            var point = host.PlanModelAnchor(host.Canvas.Screen(new V2(189, 4)));
            host.modelSize = 64;
            Check(point == new B3(192, 0, 0) && host.PlaceModel(corner, point) && host.Document.Groups.Count == 2 &&
                host.Document.Brushes.Select(b => b.Id).Distinct().Count() == 4, "Plan placement snaps to the grid with fresh IDs");
            var plan = Plan.Parse(host.Document.Serialize());
            var export = MapExporter.Export(plan);
            Check(plan.Brushes.All(BrushGeometry.Valid) && export.BrushCount == 4 && export.Text.Contains("// Format: Valve") &&
                export.Text.Split('\n').Count(s => s.StartsWith("( ")) == 24, "Reopened project exports four independent Valve 220 brushes");
            File.WriteAllText(Path.Combine(output, "objects.map"), export.Text);
            pane.Frame();
            InterfaceLayoutTests.Layout(host);
            SaveVisual((FrameworkElement)host.Content, Path.Combine(output, "objects.png"));
            host.ChangeLanguage("fr");
            host.SetDualLayout(DualLayout.Detached);
            host.ShowInspectorPage(InspectorPage.Objects);
            InterfaceLayoutTests.Layout(host.secondScreen!);
            Check(host.detachedInspector?.Browser != null && host.mainInspector?.Browser != null,
                "The French library is accessible in both windows");
            SaveVisual((FrameworkElement)host.secondScreen!.Content, Path.Combine(output, "objects-fr.png"));
        }
        finally { host.Close(); app.Shutdown(); }
    }

    private static ModelMesh DenseModel()
    {
        const int steps = 100;
        var vertices = new List<B3> { default };
        var indices = new List<int>();
        for (int row = 1; row <= steps; row++)
        {
            double angle = Math.PI * row / (steps + 1);
            double radius = 64 * Math.Sin(angle);
            for (int column = 0; column < steps; column++)
            {
                double azimuth = Math.Tau * column / steps;
                vertices.Add(new(radius * Math.Cos(azimuth), radius * Math.Sin(azimuth), 64 * (1 - Math.Cos(angle))));
            }
        }
        int top = vertices.Count;
        vertices.Add(new B3(0, 0, 128));
        for (int col = 0; col < steps; col++)
        {
            int i = col + 1, j = (col + 1) % steps + 1;
            indices.AddRange([0, j, i]);
            for (int row = 1; row < steps; row++)
            {
                indices.AddRange([i, j, j + steps, i, j + steps, i + steps]);
                i += steps;
                j += steps;
            }
            indices.AddRange([i, j, top]);
        }
        return new(vertices.ToArray(), indices.ToArray());
    }
}

internal sealed partial class Project3DPane
{
    internal B3 TestModelAnchor(MeshGeometry3D mesh, Action<bool,string> check)
    {
        Frame();
        var cursor = new Point(viewport.ActualWidth * .5, viewport.ActualHeight * .5);
        var floor = ModelAnchor(cursor, mesh, 128);
        check(floor == default(B3), "The perspective ray anchors the object on the empty ground plane");
        PreviewModelDrop(mesh, floor!.Value, 128);
        check(modelDropPreview != null && host.Document.Brushes.Count == 0, "Hover preview leaves the document untouched");
        ClearModelPreview();
        return floor.Value;
    }
}
