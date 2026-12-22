// Coat — Epicteta Lupercal
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Coat;

public partial class MainWindow
{
    internal static void VerifyObjExport(string output)
    {
        Directory.CreateDirectory(output);
        string report = Path.Combine(output, "checks.txt");
        File.WriteAllText(report, "");
        void Check(bool success, string message)
        {
            File.AppendAllLines(report, [(success ? "PASS " : "FAIL ") + message]);
            if (!success) throw new InvalidOperationException(message);
        }
        var plan = new Plan { Version = 8, Quake3Format = true };
        SolidBrush Block(string id, double x) => BrushGeometry.Prism(new(0, 0, 32,
            [new(x,0), new(x+32,0), new(x+32,32), new(x,32)]), id);
        plan.EnsureLevel(1);
        plan.Brushes.AddRange([Block("post", 0), Block("support", 64.5), Block("outside", 128) with { Level = 1 }]);
        plan.GroupSelection([], [], ["post", "support"])!.Name = "Kit — support";
        plan.Polygon([new(224, 0), new(288, 0), new(288, 64), new(224, 64)]);
        var planFace = plan.Faces().Single();
        plan.Fills[planFace.Key] = "#4D88BD";
        plan.Patches.Add(new("wave", 0, "__TB_empty", 3, 3,
            [.. from y in Enumerable.Range(0, 3)
                from x in Enumerable.Range(0, 3)
                select new PatchPoint(new(352 + 32*x,32*y, x == 1 ? 32 : 0), new(x*.5,y*.5))]));
        var keys = new HashSet<string>();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new MainWindow { TestMode = true, ShowInTaskbar = false };
        try
        {
            host.Shortcuts.AnimatedMenus = false;
            host.ChangeLanguage("fr");
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            host.LoadDocument(plan, Path.Combine(output, "Supports.coat"));
            host.ShowPerspective();
            host.Show();
            InterfaceLayoutTests.Layout(host);
            string before = plan.Serialize();

            int Lines(string text, string prefix) => text.Split('\n').Count(line => line.StartsWith(prefix, StringComparison.Ordinal));
            var selected = ObjExporter.Export(plan, new(new HashSet<string> { "post", "support" }, keys, keys));
            Check(Lines(selected, "o ") == 1 && Lines(selected, "f ") == 24 && selected.Contains("64.5") && !selected.Contains("v 128 "),
                "Selection exports only its two brushes as one named OBJ object, with invariant decimals");
            Check(selected.Contains("v 0 32 -32") && selected.Contains("s off"), "OBJ uses Y-up coordinates and flat shading");
            string all = ObjExporter.Export(plan);
            Check(Lines(all, "o ") == 4 && Lines(all, "f ") == 98, "Entire scene includes the other level, projected floor and tessellated patch");
            var floor = ObjExporter.Export(plan, new(keys, new HashSet<string> { planFace.Key }, keys));
            Check(Lines(floor, "f ") == 12 && floor.Contains("v 224 -16 "), "A selected filled region exports with its floor thickness");
            var patch = ObjExporter.Export(plan, new(keys, keys, new HashSet<string> { "wave" }));
            Check(Lines(patch, "o ") == 1 && Lines(patch, "f ") == 50, "A selected patch exports exactly its tessellated surface");
            bool rejectedEmpty = false;
            try { ObjExporter.Export(new Plan()); } catch (InvalidDataException) { rejectedEmpty = true; }
            Check(rejectedEmpty, "A project with no exportable geometry produces an explicit error");
            string filePath = Path.Combine(output, "entire.obj");
            WriteAtomic(filePath, all);
            using (var importer = new Assimp.AssimpContext())
            {
                var scene = importer.ImportFile(filePath, Assimp.PostProcessSteps.ValidateDataStructure);
                Check(scene.Meshes.Sum(m => m.FaceCount) == 98, "Assimp reopens the OBJ and all 98 triangles");
            }

            var noSelection = host.CreateObjExportDialog();
            var options = ((StackPanel)((Border)noSelection.Content).Child).Children.OfType<StackPanel>()
                .SelectMany(row => row.Children.OfType<RadioButton>()).ToArray();
            Check(options.Length == 2 && !options[0].IsEnabled && options[1].IsChecked == true,
                "Without a selection, the dialog defaults to the entire scene and disables selection-only");

            host.Canvas.SelectSceneBrushes(plan.Brushes.Take(2));
            var menu = InterfaceLayoutTests.Children<Menu>(host).Single();
            var fileMenu = menu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, L.T("Fichier")));
            var entry = fileMenu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, L.T("Exporter en OBJ…")));
            string uiName = "selection-" + Guid.NewGuid().ToString("N") + ".v1";
            string uiPath = Path.Combine(output, uiName + ".obj");
            Exception? uiError = null;
            host.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var dialog = app.Windows.OfType<Window>().Single(w => w.IsVisible && w.Title == L.T("Exporter en OBJ"));
                try
                {
                    var path = InterfaceLayoutTests.Children<TextBox>(dialog).Single();
                    var scopes = InterfaceLayoutTests.Children<RadioButton>(dialog).ToArray();
                    Check(scopes[0].IsChecked == true && path.Text == "Supports.obj",
                        "The File menu opens a dialog with the project name and selection preselected");
                    SaveVisual((FrameworkElement)dialog.Content, Path.Combine(output, "obj-dialog.png"));
                    path.Text = uiName;
                    InterfaceLayoutTests.Children<Button>(dialog).Single(b => b.IsDefault)
                        .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    Check(dialog.DialogResult == true, "The Export button finishes the dialog");
                }
                catch (Exception ex) { uiError = ex; }
                finally { if (dialog.IsVisible) dialog.Close(); }
            }));
            entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if (uiError != null) throw uiError;
            Check(File.ReadAllText(uiPath) == selected && host.Document.Serialize() == before,
                "Export adds .obj to the destination and leaves the project unchanged");
        }
        finally { host.Close(); app.Shutdown(); }
    }
}
