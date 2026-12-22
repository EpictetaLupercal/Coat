// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Coat;

public partial class MainWindow
{
    private bool mirrorHorizontal, mirrorCopy;
    private double? mirrorAxis;
    private double MirrorCoordinate => mirrorAxis ?? (mirrorHorizontal ? Canvas.SelectionCenter.Y : Canvas.SelectionCenter.X);

    internal void PickMirrorAxis(V2 point)
    {
        mirrorAxis = mirrorHorizontal ? point.Y : point.X;
        UpdateInspector(); Canvas.InvalidateVisual();
    }

    private void MirrorInspector()
    {
        ToolHint(L.T("Faites une sélection, puis cliquez sur le plan pour placer l’axe du miroir."));
        ModeButtons(new[] { L.T("Vertical"), L.T("Horizontal") }, mirrorHorizontal ? 1 : 0,
            i => { mirrorHorizontal = i == 1; mirrorAxis = null; UpdateInspector(); Canvas.InvalidateVisual(); });
        var axis = Field(L.T(mirrorHorizontal ? "Axe Y" : "Axe X"), F(MirrorCoordinate));
        var copy = new CheckBox { Content = L.T("Conserver l’original"), IsChecked = mirrorCopy };
        copy.Click += (_, _) => mirrorCopy = copy.IsChecked == true;
        inspector.Children.Add(copy);
        inspector.Children.Add(ConfirmButton(L.T("Appliquer le miroir"), () =>
        {
            if (Number(axis, out double coordinate)) ApplyMirror(mirrorHorizontal, coordinate, mirrorCopy);
        }, axis));
    }

    internal bool ApplyMirror(bool horizontal, double coordinate, bool copy)
    {
        V2 Reflect(V2 p) => horizontal ? new(p.X, 2 * coordinate - p.Y) : new(2 * coordinate - p.X, p.Y);
        GradientFill ReflectGradient(GradientFill g) => g with { Angle = (horizontal ? -g.Angle : 180 - g.Angle) % 360 };
        var positions = Canvas.SelectionPoints().Select(id => Document.Get(id).P)
            .Concat(Document.Annotations.Where(n => Canvas.SelectedAnnotations.Contains(n.Id)).Select(n => n.Position)).Concat(Canvas.SelectedSolids.SelectMany(b=>b.Corners.Select(p=>p.XY))).ToArray();
        if (positions.Length == 0) { Notify(L.T("Sélectionnez les éléments du miroir.")); return false; }
        if (positions.Any(p => !SelectionTransform.Valid(Reflect(p)))) { Notify(L.T("La transformation dépasse les limites du plan.")); return false; }
        if (!copy)
        {
            TransformSelection(Reflect, gradientTransform: ReflectGradient, lockTexture: true);
            return true;
        }

        var fragment = CaptureSelection();
        if (Document.Vertices.Count + fragment.Vertices.Count > 20000 || Document.Edges.Count + fragment.Edges.Count > 30000 ||
            Document.Annotations.Count + fragment.Annotations.Count > 5000)
        { Notify(L.T("La transformation dépasse les limites du plan.")); return false; }
        Mutate(() =>
        {
            var vertices = fragment.Vertices.ToDictionary(v => v.Id, v => Document.Point(Reflect(v.P), v.Level));
            foreach (var vertex in fragment.Vertices.Where(v => v.KeepPoint)) Document.Get(vertices[vertex.Id]).KeepPoint = true;
            var edges = new Dictionary<int, int>();
            foreach (var edge in fragment.Edges)
            {
                int count = Document.Edges.Count;
                int id = Document.AddEdge(vertices[edge.A], vertices[edge.B], edge.Color);
                edges[edge.Id] = id;
                if (Document.Edges.Count == count) continue;
                Document.Edges[^1].Style = edge.Style;
                Document.Edges[^1].CopyArrows(edge);
            }
            foreach (var key in fragment.Gradients.Keys.ToArray()) fragment.Gradients[key] = ReflectGradient(fragment.Gradients[key]);
            CopyFaceStyles(fragment, Document, vertices, edges.Keys.ToHashSet());
            var brushIds = fragment.Brushes.ToDictionary(b => b.Id, b => Guid.NewGuid().ToString("N"));
            var mirrored = fragment.Brushes.ToDictionary(b => b.Id, b => EditorCanvas.PlanTransform(b, Reflect) with
            { Id = brushIds[b.Id], ArchId = b.ArchId is { } id ? brushIds[id] : null });
            Document.Brushes.AddRange(mirrored.Values);
            CopyFragmentGroups(fragment, Document, vertices, edges, mirrored.ToDictionary(p=>p.Key,p=>p.Value.Id));
            foreach (var note in fragment.Annotations)
                Document.Annotations.Add(CloneNote(note, Document.NextId++, Reflect(note.Position) - note.Position, note.Level));
            Document.Normalize();
        }, createsObjects: true);
        Canvas.Focus();
        return true;
    }

    internal void RefreshModifierSelection() { if (inspectorPage == InspectorPage.Modifiers) UpdateInspector(); }
    private int modifierMirrorAxis;
    private void ModifierInspector()
    {
        const string help = "Soustrayez le brush sélectionné de tous les brushes qu’il traverse.";
        var button = Button(L.T("Différence"), () => EnsureBrushPane().SubtractSelectedBrush());
        button.IsEnabled = CanUseBrushCutter;
        button.ToolTip = L.T(help);
        System.Windows.Automation.AutomationProperties.SetName(button, L.T("Différence"));
        System.Windows.Automation.AutomationProperties.SetHelpText(button, L.T(help));
        inspector.Children.Add(button);
        Divider();
        Heading(L.T("Miroir"));
        var row = new DockPanel();
        var axis = new ComboBox { ItemsSource = new[] { "X", "Y", "Z" }, SelectedIndex = modifierMirrorAxis, Width = 62,
            Margin = new Thickness(0, 0, 6, 0) };
        System.Windows.Automation.AutomationProperties.SetName(axis, L.T("Axe du miroir"));
        axis.SelectionChanged += (_, _) => { if (axis.SelectedIndex >= 0 && axis.SelectedIndex != modifierMirrorAxis)
            { modifierMirrorAxis = axis.SelectedIndex; UpdateInspector(); } };
        row.Children.Add(axis);
        bool hasBrush = Canvas.SelectedBrushes.Count > 0 || Canvas.SelectedFaces.Any(Document.Fills.ContainsKey);
        bool planarOnly = Canvas.SelectedAnnotations.Count > 0 || Canvas.SelectedVertices.Count > 0 || Canvas.SelectedEdges.Count > 0 ||
            Canvas.SelectedFaces.Any(key => !Document.Fills.ContainsKey(key));
        var apply = Button(L.T("Appliquer"), () =>
        {
            if (planarOnly && modifierMirrorAxis < 2)
            {
                var center = projectPane?.CustomPivot?.XY ?? Canvas.SelectionCenter;
                ApplyMirror(modifierMirrorAxis == 1, modifierMirrorAxis == 1 ? center.Y : center.X, false);
            }
            else EnsureBrushPane().MirrorBrushSelection(modifierMirrorAxis);
        });
        apply.IsEnabled = planarOnly ? modifierMirrorAxis < 2 : hasBrush || projectPane?.HasMirrorPatches == true;
        System.Windows.Automation.AutomationProperties.SetName(apply, L.T("Appliquer le miroir"));
        row.Children.Add(apply); inspector.Children.Add(row);
    }

    private bool CanUseBrushCutter => Canvas.SelectedAnnotations.Count == 0 &&
        (Canvas.SelectedBrushes.Count == 1 && Canvas.SelectedFaces.Count == 0 ||
         Canvas.SelectedBrushes.Count == 0 && Canvas.SelectedFaces.Count > 0 &&
         Canvas.SelectedFaces.All(Document.Fills.ContainsKey) &&
         (Canvas.SelectedFaces.Count == 1 || projectPane?.SingleBrushSelected == true));

    internal void DrawGeometryToolGuide(DrawingContext drawing)
    {
        if (Canvas.Tool == EditorTool.Mirror)
        {
            var point = Canvas.Screen(mirrorHorizontal ? new(0, MirrorCoordinate) : new(MirrorCoordinate, 0));
            var pen = new Pen(B("#78DCC1"), 1) { DashStyle = DashStyles.Dash };
            if (mirrorHorizontal) drawing.DrawLine(pen, new(0, point.Y), new(Canvas.ActualWidth, point.Y));
            else drawing.DrawLine(pen, new(point.X, 0), new(point.X, Canvas.ActualHeight));
        }
    }
}
