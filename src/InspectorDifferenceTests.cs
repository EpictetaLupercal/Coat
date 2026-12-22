// Coat — Epicteta Lupercal
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Coat;

public partial class MainWindow
{
    internal static void VerifyInspectorDifference(string output)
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
        var host = new MainWindow { TestMode = true, ShowInTaskbar = false };
        host.Shortcuts.AnimatedMenus = false;
        host.ChangeLanguage("en");
        host.Show();
        host.CheckBrushDifference(output, Check);
        host.CheckFlightSettings(output, Check);
        host.SetDualLayout(DualLayout.Off);
        host.Close();
        app.Shutdown();
    }

    private static Button PanelButton(FrameworkElement panel, string name) =>
        InterfaceLayoutTests.Children<Button>(panel).Single(b => AutomationProperties.GetName(b) == L.T(name));
    private static void PanelClick(Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));

    internal void CheckBrushDifference(string output, Action<bool, string> check)
    {
        SolidBrush Box(string id, B3 a, B3 b, int level = 0) => BrushGeometry.Prism(new(level, a.Z, b.Z,
            [a.XY, new(b.X, a.Y), b.XY, new(a.X, b.Y)]), id);
        var plan = new Plan();
        plan.EnsureLevel(1);
        var wall = Box("wall", new(0,0,0), new(160,16,96), 1);
        var uv = wall.Sides[1].UV with { Material = "stone/test", OffsetU = 17, ScaleV = .5 };
        wall.Sides[1] = wall.Sides[1] with { UV = uv };
        plan.Polygon([new(0,32), new(160,32), new(160,48), new(0,48)]);
        var planFace = plan.Faces().Single().Key;
        plan.Fills[planFace] = plan.WallColor;
        plan.VolumeHeights[planFace] = 96;
        var cutter = Box("cutter", new(48,-16,16), new(80,64,64));
        var contact = Box("touch", new(48,64,16), new(80,72,64));
        var above = Box("above", new(48,0,80), new(80,8,90));
        plan.Brushes.AddRange([wall, cutter, contact, above, Box("swallowed", new(50,20,20), new(52,22,22))]);
        plan.Version = 7;
        LoadDocument(plan, "");
        string before = Document.Serialize();
        SetDualLayout(DualLayout.Detached);
        InterfaceLayoutTests.Layout(this); InterfaceLayoutTests.Layout(secondScreen!);
        var pane = EnsureBrushPane();
        PanelClick(PanelButton(detachedInspector!, "Modificateurs"));
        check(!PanelButton(mainInspector!, "Différence").IsEnabled, "An empty selection disables Difference in both inspectors");
        pane.PickTestCutter();
        check(Canvas.SelectedBrushes.SetEquals(["cutter"]), "The 3D object click selects the cutter");
        foreach (var panel in new[] { mainInspector!, detachedInspector! })
        {
            InterfaceLayoutTests.Layout(Window.GetWindow(panel)!);
            var titles = new[] { "Plan", "Sélection", "Modificateurs", "Face" }.Select(k => PanelButton(panel, k)).ToArray();
            check(titles.All(t => t.FontWeight == FontWeights.Bold && t.Background == Brushes.Transparent && t.ActualHeight >= 32) &&
                titles.Count(t => t.BorderBrush != Brushes.Transparent) == 1 && panel.Body.Children.OfType<Button>().Count() == 1 &&
                PanelButton(panel, "Différence").IsEnabled, "Four transparent headings, one active underline and a single Difference command in " +
                    (panel == mainInspector ? "the main window" : "the detached window"));
        }
        PanelClick(PanelButton(detachedInspector!, "Différence"));
        var result = Document.Brushes;
        var fragments = result.Where(b => b.Id != "touch" && b.Id != "above").ToList();
        bool Contains(SolidBrush b, B3 p) => b.Sides.All(side => side.Normal.Dot(p - side.Points[0]) <= 1e-6);
        check(fragments.Count == 8 && fragments.All(b => b.Sides.Count == 6 && BrushGeometry.Valid(b)) &&
            !result.Any(b => b.Id is "cutter" or "swallowed") && Document.Fills.Count == 0,
            "One cutter opens both walls across levels and consumes the enclosed brush");
        check(new[]{8,40}.All(y => !fragments.Any(b => Contains(b, new(64,y,32))) &&
            fragments.Any(b => Contains(b, new(32,y,32))) && fragments.Any(b => Contains(b, new(64,y,80))) &&
            fragments.Any(b => Contains(b, new(64,y,8)))), "Both openings are empty with solid sides, lintels and sills");
        check(result.Contains(contact) && result.Contains(above) && fragments.Count(b => b.Level == 1) == 4 &&
            fragments.Any(b => b.Sides.Any(s => s.UV == uv)), "Touching and vertically separated brushes stay intact and original surface UVs survive");
        var reloaded = Plan.Parse(Document.Serialize());
        var map = MapExporter.Export(reloaded);
        File.WriteAllText(Path.Combine(output, "window-cut.map"), map.Text);
        check(map.BrushCount == 10 && map.Text.Contains("stone/test"), "Saved geometry reopens and exports all ten convex brushes and the wall material");
        check(pane.MatchesTestScene(result) && Canvas.SelectedBrushes.Count == 0 && Canvas.ClosedFaceCount == 0,
            "Perspective and plan reflect the removal of the cutter and original plan wall");
        string after = Document.Serialize();
        Undo();
        check(Document.Serialize() == before, "A single undo restores both walls, their representation, the enclosed brush and the cutter");
        Redo();
        check(Document.Serialize() == after, "A single redo restores the exact fragment IDs and geometry");
        Canvas.SelectSceneBrushes([Document.Brushes.Single(b => b.Id == "touch")]);
        ShowInspectorPage(InspectorPage.Modifiers);
        var lastUndo = History.Latest;
        PanelClick(PanelButton(mainInspector!, "Différence"));
        check(Document.Serialize() == after && History.Latest == lastUndo, "A cutter with no overlapping volume survives without an undo entry");

        var rotated = BrushGeometry.Transform(cutter, p => BrushGeometry.Rotate(p, B3.Axis(2), .4), true);
        var pieces = new BrushCutter(rotated).Subtract(wall);
        check(pieces is { Count: > 0 } && pieces.All(BrushGeometry.Valid) &&
            pieces.All(piece => new BrushCutter(rotated).Subtract(piece) == null), "An oblique cutter leaves convex pieces with no shared interior");

        Shortcuts.Theme = "bordeaux"; ChangeLanguage("fr");
        InterfaceLayoutTests.Layout(this); InterfaceLayoutTests.Layout(secondScreen!);
        PanelClick(PanelButton(detachedInspector!, "Sélection"));
        check(new[]{mainInspector!, detachedInspector!}.All(p => PanelButton(p, "Sélection").BorderBrush == ThemeBrush("InspectorTabAccent") &&
            !p.Body.Children.OfType<TextBlock>().Any(t => t.Text == L.T("Sélection"))),
            "Selecting a French tab in the detached Bordeaux window updates both headers without repeating the title");
        InterfaceLayoutTests.Layout(secondScreen!);
        SaveVisual((FrameworkElement)secondScreen!.Content, Path.Combine(output, "inspector-bordeaux.png"));
        Shortcuts.Theme = "classic"; ChangeLanguage("en");
        PanelClick(PanelButton(mainInspector!, "Modificateurs"));
        InterfaceLayoutTests.Layout(this);
        SaveVisual((FrameworkElement)Content, Path.Combine(output, "inspector-classic.png"));

        SetDualLayout(DualLayout.Off);
        var planOnly = new Plan();
        planOnly.Polygon([new(48,-16), new(80,-16), new(80,64), new(48,64)]);
        var key = planOnly.Faces().Single().Key;
        planOnly.Fills[key] = planOnly.WallColor;
        planOnly.VolumeHeights[key] = 64;
        planOnly.Brushes.Add(wall with { Level = 0 });
        LoadDocument(planOnly, "");
        InterfaceLayoutTests.Layout(this);
        var click = Canvas.Screen(new(64, -8));
        Canvas.PointerDown(click, MouseButton.Left);
        if (!pane.PlanUp(click, ModifierKeys.None)) Canvas.PointerUp(MouseButton.Left);
        ShowInspectorPage(InspectorPage.Modifiers);
        check(Canvas.SelectedFaces.Contains(key) && PanelButton(mainInspector!, "Différence").IsEnabled,
            "A filled plan object can be picked as the cutter in the 2D-only layout");
        PanelClick(PanelButton(mainInspector!, "Différence"));
        check(Document.Fills.Count == 0 && Document.Brushes.Count == 3 && Document.Brushes.All(BrushGeometry.Valid),
            "The 2D-only inspector consumes the plan cutter and leaves the three valid wall fragments");
        SetDualLayout(DualLayout.Detached);
        InterfaceLayoutTests.Layout(this); InterfaceLayoutTests.Layout(secondScreen!);
    }

    private void CheckFlightSettings(string output, Action<bool, string> check)
    {
        string path = Path.Combine(output, "camera-profile.json");
        var profile = new ShortcutSettings();
        profile.Save(path);
        var json = JsonNode.Parse(File.ReadAllText(path))!;
        var keys = json["Bindings"]!.AsObject();
        keys.Remove("Différence");
        keys["Appliquer le booléen"] = new JsonObject { ["Key"] = (int)Key.F8, ["Modifiers"] = 0 };
        var views = json["Views"]!.AsObject();
        views.Remove("FlightMultiplier");
        foreach (var (oldSpeed, expected) in new[] { (32, .25), (480, 1d), (960, 2d), (8192, 4d) })
        {
            views["FlightSpeed"] = oldSpeed;
            File.WriteAllText(path, json.ToJsonString());
            check(ShortcutSettings.Load(path).Views.FlightMultiplier == expected, $"Legacy speed {oldSpeed} loads at {expected}×");
        }
        views["FlightMultiplier"] = .01;
        File.WriteAllText(path, json.ToJsonString());
        var migrated = ShortcutSettings.LoadProfile(path);
        check(migrated.Bindings["Différence"].Key == Key.F8, "An existing Boolean command shortcut migrates to Difference");
        migrated.Save(path);
        check(migrated.Views.FlightMultiplier == .25 && !File.ReadAllText(path).Contains("\"FlightSpeed\"") &&
            ShortcutSettings.Load(path).Views.FlightMultiplier == .25, "A new multiplier takes precedence and round-trips clamped without legacy units");
        var pane = EnsureBrushPane();
        var slider = InterfaceLayoutTests.Children<Slider>(pane).Single();
        slider.Value = 1;
        check(pane.FlightMultiplier == 2 && Shortcuts.Views.FlightMultiplier == 2, "Toolbar slider uses a multiplier centered on 1×");
        pane.ChangeFlightSpeed(12000);
        check(pane.FlightMultiplier == 4 && slider.Value == 2, "Mouse-wheel acceleration stops at 4×");
        pane.CheckCappedFlight(check);
        var prefs = PreferencesDialog(path, "Caméra 3D");
        prefs.Show(); InterfaceLayoutTests.Layout(prefs);
        var speed = InterfaceLayoutTests.Children<TextBox>(prefs).Single(t => t.IsVisible &&
            AutomationProperties.GetName(t) == L.T("Vitesse de la caméra (×)"));
        speed.Text = "1.5";
        PanelClick(InterfaceLayoutTests.Children<Button>(prefs).Single(b => b.IsVisible && Equals(b.Content, L.T("Enregistrer"))));
        check(!prefs.IsVisible && pane.FlightMultiplier == 1.5 && ShortcutSettings.Load(path).Views.FlightMultiplier == 1.5,
            "The Preferences camera field applies and saves a 1.5× speed");
        pane.SetValue(Project3DPane.FlightStopsProperty, -100d);
        check(pane.FlightMultiplier == .25 && Shortcuts.Views.FlightMultiplier == .25, "Direct property changes also obey the minimum");
    }
}

internal sealed partial class Project3DPane
{
    internal void PickTestCutter()
    {
        Refresh(); Frame(); SetObjectMode(true);
        var cutter = scene.Single(b => b.Id == "cutter");
        var point = cutter.Sides.SelectMany(s => s.Points.Select(p => (s.Center + p) * .5).Append(s.Center))
            .Select(Project).First(screen => screen != null && Pick(screen.Value)?.Brush.Id == cutter.Id)!.Value;
        BrushDown(point, 1, ModifierKeys.None); BrushUp(point, ModifierKeys.None);
    }

    internal bool MatchesTestScene(IEnumerable<SolidBrush> brushes) => scene.Select(b => b.Id).ToHashSet().SetEquals(brushes.Select(b => b.Id));

    internal void CheckCappedFlight(Action<bool, string> check)
    {
        SetValue(FlightStopsProperty, 99d);
        var start = Eye;
        flightKeys[Key.Z] = "Vol avant"; flightKeys[Key.D] = "Vol droite"; flightKeys[Key.A] = "Vol haut";
        AdvanceFlight(.125);
        StopFlight();
        check(Math.Abs((Eye - start).Length - .125 * 1920) < .001, "A three-axis diagonal at the maximum travels exactly 1,920 units per second");
    }
}
