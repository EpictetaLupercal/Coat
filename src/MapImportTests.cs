// Coat — Epicteta Lupercal
using System.IO;
using System.Windows;

namespace Coat;

internal static class MapImportTests
{
    internal static void Run(string output, IEnumerable<string> samples)
    {
        Directory.CreateDirectory(output);
        string log = Path.Combine(output, "map-import.txt");
        File.WriteAllText(log, "");
        void Check(bool success, string label)
        {
            if (!success) throw new InvalidOperationException(label);
            File.AppendAllLines(log, ["PASS " + label]);
        }

        var source = new Plan { Quake3Format = true };
        var box = BrushGeometry.Prism(new(0, -16, 48, [new(0,0), new(128,0), new(128,96), new(0,96)]), "#FFFFFF");
        var sloped = BrushGeometry.Transform(box, p => p with { X = p.X + p.Z * .25 }, true)
            with { Id = "sloped" };
        var face = sloped.Sides[0];
        sloped.Sides[0] = face with { ContentFlags = 256, SurfaceFlags = 4, SurfaceValue = 15,
            UV = face.UV with { Material = "textures/test/stone grey.jpg", OffsetU = 12.5, OffsetV = -7, ScaleU = .5, ScaleV = -2, Rotation = 60 } };
        source.Brushes.AddRange([box, sloped]);
        source.Patches.Add(new("patch", 0, "test/curve", 3, 5, Enumerable.Range(0, 15)
            .Select(i => new PatchPoint(new(i % 5 * 16, i / 5 * 32, i % 2 * 8), new(i % 5 * .25, i / 5 * .5))).ToList()));
        source.ImportedMapEntities =
        [
            new(new() { ["classname"] = "worldspawn", ["message"] = "A \"quoted\" title", ["wad"] = @"C:\textures\test.wad" }, [box.Id], []),
            new(new() { ["classname"] = "func_door", ["targetname"] = "gate" }, [sloped.Id], ["patch"]),
            new(new() { ["classname"] = "light", ["origin"] = "32 16 256" }, [], [])
        ];

        string map = MapExporter.Export(source).Text;
        var import = MapImporter.Read(map);
        var plan = import.Plan;
        Check(import.InvalidBrushes == 0 && plan.Brushes.Count == 2 && plan.Brushes.All(BrushGeometry.Valid),
            "Valve 220 box and sheared brush produce closed geometry");
        var imported = plan.Brushes[1];
        Check(sloped.Corners.All(p => imported.Corners.Any(q => (p - q).Length < 1e-6)), "3D coordinates preserved");
        var stone = imported.Sides.Single(s => s.UV.Material == "textures/test/stone grey.jpg");
        Check(stone.ContentFlags == 256 && stone.SurfaceFlags == 4 && stone.SurfaceValue == 15 &&
            stone.Points.All(p => (stone.UV.Map(p) - sloped.Sides[0].UV.Map(p)).Length < 1e-6), "Face UVs and flags preserved");
        Check(plan.Patches.Single().Rows == 3 && plan.Patches.Single().Columns == 5 &&
            plan.Patches.Single().Points.SequenceEqual(source.Patches.Single().Points), "Rectangular patch control points and UVs preserved");
        var reopened = MapImporter.Read(MapExporter.Export(Plan.Parse(plan.Serialize())).Text).Plan;
        var entities = reopened.ImportedMapEntities!;
        Check(entities.Count == 3 && entities[0].Properties["message"] == "A \"quoted\" title" &&
            entities[0].Properties["wad"] == @"C:\textures\test.wad" &&
            entities[1].Brushes.Single() == reopened.Brushes[1].Id && entities[1].Patches.Single() == reopened.Patches.Single().Id &&
            entities[2].Properties["origin"] == "32 16 256", "Entity properties and ownership survive Coat and .map saves");

        var classicText = System.Text.RegularExpressions.Regex.Replace(MapExporter.Export(new Plan { Brushes = [box] }).Text,
            @"\[ [^\]]+\] \[ [^\]]+\] 0 1 1", "3 5 90 .5 2");
        var classic = MapImporter.Read(classicText).Plan.Brushes.Single();
        var top = classic.Sides.Single(s => s.Normal.Z > .9);
        Check((top.UV.Map(new(8, 16, 48)) - new V2(35, 9)).Length < 1e-6, "Classic Quake offsets, rotation and scales");
        try { MapImporter.Read("Version 2\n{"); throw new InvalidOperationException("Unsupported format accepted"); }
        catch (InvalidDataException ex) { Check(ex.Message.Contains("1"), "Unsupported syntax includes a line number"); }
        var invalid = MapImporter.Read(classicText.Insert(classicText.LastIndexOf('}'),
            "{ ( 0 0 0 ) ( 0 0 0 ) ( 0 0 0 ) empty 0 0 0 1 1 }"));
        Check(invalid.Plan.Brushes.Count == 1 && invalid.InvalidBrushes == 1 && invalid.FirstInvalidLine > 0,
            "An invalid brush is reported while a valid neighbor loads");

        var app = new Application();
        var window = new MainWindow { TestMode = true, ShowInTaskbar = false };
        try
        {
            string path = Path.Combine(output, "open-test.MAP");
            File.WriteAllText(path, map);
            string partialPath = Path.Combine(output, "partial.map");
            string damaged = classicText.Insert(classicText.LastIndexOf('}'),
                "{ ( 0 0 0 ) ( 0 0 0 ) ( 0 0 0 ) empty 0 0 0 1 1 }");
            File.WriteAllText(partialPath, damaged);
            window.OpenPath(partialPath);
            try { window.SaveProjectTo(partialPath); throw new InvalidOperationException("Partial import overwritten"); }
            catch (InvalidDataException) { Check(File.ReadAllText(partialPath) == damaged, "Partial import protects the original MAP"); }
            window.OpenPath(path);
            Check(window.Document.Brushes.Count == 2 && window.Title.Contains("open-test.MAP"), "File Open accepts .map");
            Check(MaterialLibrary.Image(window.Document, "textures/__TB_empty.png") != null, "Map texture references resolve through the library");
            window.Mutate(() => window.Document.Brushes.RemoveAt(0));
            window.Undo();
            Check(window.Document.Brushes.Count == 2 && window.Document.ImportedMapEntities!.Count == 3, "Imported brushes use normal edit history");
            window.Mutate(() => window.Document.Brushes.RemoveAt(0));
            Check(window.Save() && MapImporter.Read(File.ReadAllText(path)).Plan.Brushes.Count == 1,
                "Save writes the active MAP with the edited geometry");
            window.Undo();
            Check(window.Save() && MapImporter.Read(File.ReadAllText(path)).Plan.Brushes.Count == 2,
                "Saving after undo restores both brushes");
            string coat = Path.ChangeExtension(path, ".coat");
            window.SaveProjectTo(coat);
            window.OpenPath(coat);
            Check(window.Document.Brushes.Count == 2 && File.Exists(coat), "Saved .coat reopens");
            string copy = Path.Combine(output, "new.map");
            window.SaveProjectTo(copy);
            var copyPlan = MapImporter.Read(File.ReadAllText(copy)).Plan;
            Check(copyPlan.Brushes.Count == 2 && copyPlan.Patches.Count == 1 && copyPlan.ImportedMapEntities?.Count == 3 &&
                window.Title.Contains("new.map") && !window.Title.EndsWith("*"), "Save As MAP keeps patches, entities and active path");
            var preserved = File.ReadAllText(copy);
            var unfilled = new Plan();
            unfilled.Segment(new(0,0), new(16,0));
            window.LoadDocument(unfilled, "");
            try { window.SaveProjectTo(copy); throw new InvalidOperationException("Empty plan replaced map"); }
            catch (InvalidDataException) { Check(File.ReadAllText(copy) == preserved, "A failed save preserves the existing map"); }
            window.LoadDocument(new Plan(), "");
            window.SaveProjectTo(copy);
            Check(MapImporter.Read(File.ReadAllText(copy)).Plan.Brushes.Count == 0, "Empty maps can be saved and reopened");
        }
        finally { window.Close(); app.Shutdown(); }

        foreach (string sample in samples)
        {
            var result = MapImporter.Read(File.ReadAllText(sample));
            Check(result.Plan.Brushes.Count + result.Plan.Patches.Count > 0,
                $"{Path.GetFileName(sample)} — {result.Plan.Brushes.Count} brushes, {result.Plan.Patches.Count} patches, " +
                $"{result.Plan.ImportedMapEntities!.Count} entities, {result.InvalidBrushes} invalid (first line {result.FirstInvalidLine})");
        }
    }
}
