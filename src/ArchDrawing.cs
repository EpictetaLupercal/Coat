// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Media3D;

namespace Coat;

internal enum BrushCreation { Box, Arch }

internal sealed partial class Project3DPane
{
    internal BrushCreation CreationShape { get; set; }
    internal ArchDimensions CreationArch { get; set; } = new();
    private List<SolidBrush> archPreview = [];
    private B3? archPlacement;
    private (B3 Origin, ArchDimensions Dimensions, int Level, int Grid, string Color)? archDrawingState;
    private string? archEditingId;

    private void UpdateArchDrawing(BoxAnchor box, Point cursor)
    {
        if (PlanePoint(cursor, box.Plane.Origin, box.Plane.Normal) is { } point && FitsBrush(point))
        {
            var xy = box.Plane.Coordinates(point);
            if (box.Snap) xy = xy.Snap(box.Grid);
            archPlacement = box.Plane.Place(new(xy.X, xy.Y, 0));
        }
        DrawArchDrawing();
    }

    private void DrawArchDrawing()
    {
        (B3 Origin, ArchDimensions Dimensions, int Level, int Grid, string Color)? state =
            archPlacement is { } p && boxAnchor is { } box
                ? (p, CreationArch, box.Level, ShowSurfaceGrid ? host.Document.Grid : 0, host.Canvas.PaintColor)
                : null;
        if (state == archDrawingState) return;
        archDrawingState = state;
        var drawing = state is { } data ? ArchDefinition.At(data.Dimensions, data.Origin).Generate("preview", data.Level, data.Color) : [];
        DisplayArchPreview(drawing);
    }

    private void DisplayArchPreview(List<SolidBrush> parts)
    {
        archPreview = parts;
        boxPreview.Content = parts.Count > 0 && Parent != null && gpu == null ? PreviewModel(parts) : null;
        SetGpuBox(parts);
        RedrawEdit();
    }

    internal void UpdateArchDrawingSettings(ArchDimensions dimensions)
    {
        CreationArch = dimensions;
        if (boxDragging && CreationShape == BrushCreation.Arch) DrawArchDrawing();
    }

    internal bool PreviewArchEdit(SolidBrush primary, ArchDimensions dimensions)
    {
        var definition = primary.Arch! with { Dimensions = dimensions };
        var parts = definition.Generate(primary.Id, primary.Level, primary.Color, host.Document.ArchMembers(primary.Id));
        if (parts.Count == 0) { CancelArchEdit(); return false; }
        archEditingId = primary.Id;
        proposals.Clear();
        foreach (var member in host.Document.ArchMembers(primary.Id))
            proposals[member.Id] = member.Id == primary.Id ? parts : [];
        DrawGhost();
        RedrawEdit();
        return true;
    }

    internal bool IsPreviewingArch(string? id) => id != null && id == archEditingId;

    internal void CancelArchEdit()
    {
        if (archEditingId == null) return;
        archEditingId = null;
        proposals.Clear();
        DrawGhost();
        RedrawEdit();
    }
}

public partial class MainWindow
{
    private void BrushCreationOptions(Panel row, Project3DPane pane, bool perspective)
    {
        var shape = ArchChoice(row, "Forme du brush", [L.T("Parallélépipède rectangle"), L.T("Arche")], (int)pane.CreationShape);
        shape.SelectionChanged += (_, _) =>
        {
            if (shape.SelectedIndex < 0) return;
            pane.CancelActiveInput();
            pane.CreationShape = (BrushCreation)shape.SelectedIndex;
            if (pane.CreationShape == BrushCreation.Arch) SetInspectorPage(InspectorPage.Selection);
            UpdateInspector();
        };
        if (pane.CreationShape == BrushCreation.Arch)
        {
            Action<ArchDimensions>? display = null;
            var cuts = ArchCuts(row, () => pane.CreationArch, dimensions => ChangeArchSettings(pane, dimensions, display));
            display = dimensions =>
            {
                string text = F(dimensions.Cuts);
                if (cuts.Text != text) cuts.Text = text;
            };
            if (perspective) syncPerspectiveArch = display; else syncPlanArch = display;
        }
    }

    private void ArchCreationInspector()
    {
        if (projectPane is not { CreationShape: BrushCreation.Arch } pane) return;
        InspectorTitle(L.T("Arche"));
        var fields = new WrapPanel();
        Action<ArchDimensions>? display = null;
        display = ArchFields(fields, () => pane.CreationArch, dimensions => ChangeArchSettings(pane, dimensions, display),
            includeCuts: false).Display;
        buildingInspector!.SyncArchSettings = display;
        inspector.Children.Add(fields);
        ToolHint(L.T("Glissez pour placer le centre de l’arche. Relâchez pour la créer."));
    }

    private void ChangeArchSettings(Project3DPane pane, ArchDimensions dimensions, Action<ArchDimensions>? source)
    {
        if (syncingArchFields) return;
        pane.UpdateArchDrawingSettings(dimensions);
        syncingArchFields = true;
        try
        {
            foreach (var display in new[] { syncPlanArch, syncPerspectiveArch, mainInspector?.SyncArchSettings,
                detachedInspector?.SyncArchSettings })
                if (display != source) display?.Invoke(dimensions);
        }
        finally { syncingArchFields = false; }
    }

    private ComboBox ArchChoice(Panel row, string label, string[] choices, int selected)
    {
        var choice = new ComboBox { ItemsSource = choices, SelectedIndex = selected, MinWidth = 72,
            Height = 32, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        AutomationProperties.SetName(choice, L.T(label));
        choice.ToolTip = L.T(label);
        row.Children.Add(choice);
        return choice;
    }

    private void ArchInspector(SolidBrush primary)
    {
        InspectorTitle(L.T("Arche"));
        var pane = EnsureBrushPane();
        var dimensions = primary.Arch!.Dimensions;
        var fields = new WrapPanel();
        var apply = Button(L.T("Appliquer"), () => CommitArchEdit(primary, dimensions));
        AutomationProperties.SetName(apply, L.T("Appliquer"));
        var cancel = Button(L.T("Annuler"), UpdateInspector);
        var inputs = ArchFields(fields, () => dimensions, next =>
        {
            dimensions = next;
            bool changed = dimensions != primary.Arch.Dimensions;
            apply.IsEnabled = changed && pane.PreviewArchEdit(primary, dimensions);
            if (!changed) pane.CancelArchEdit();
            cancel.IsEnabled = changed;
        });
        foreach (var input in inputs.Numbers)
            confirmations[input] = () => { if (apply.IsEnabled) CommitArchEdit(primary, dimensions); };
        apply.IsEnabled = cancel.IsEnabled = false;
        inspector.Children.Add(fields);
        var actions = new WrapPanel();
        actions.Children.Add(apply); actions.Children.Add(cancel);
        var convert = Button(L.T("Convertir en brushes"), ConvertArch);
        AutomationProperties.SetName(convert, L.T("Convertir en brushes"));
        actions.Children.Add(convert);
        inspector.Children.Add(actions);
    }

    private (IEnumerable<TextBox> Numbers, Action<ArchDimensions> Display) ArchFields(
        Panel row, Func<ArchDimensions> current, Action<ArchDimensions> change, bool includeCuts = true)
    {
        var fields = new List<(TextBox Input, Func<ArchDimensions, double> Read)>();
        if (includeCuts) fields.Add((ArchCuts(row, current, change), d => d.Cuts));
        NumberField("Largeur intérieure", d => d.Width, (d, v) => d with { Width = v });
        NumberField("Épaisseur", d => d.Thickness, (d, v) => d with { Thickness = v });
        NumberField("Profondeur", d => d.Depth, (d, v) => d with { Depth = v });
        var orientation = ArchChoice(row, "Orientation", ["XZ", "YZ", "XY"], (int)current().Orientation);
        orientation.SelectionChanged += (_, _) =>
        {
            if (orientation.SelectedIndex >= 0)
                change(current() with { Orientation = (ArchOrientation)orientation.SelectedIndex });
        };
        void Display(ArchDimensions dimensions)
        {
            foreach (var (field, read) in fields)
            {
                string text = F(read(dimensions));
                if (field.Text != text) field.Text = text;
            }
            orientation.SelectedIndex = (int)dimensions.Orientation;
        }
        return (fields.Select(field => field.Input), Display);

        void NumberField(string label, Func<ArchDimensions, double> read, Func<ArchDimensions, double, ArchDimensions> assign)
        {
            var field = ContextNumber(row, L.T(label), L.T(label), F(read(current())));
            ConfigureLiveNumber(field, L.T(label), read(current()), .01, 1e8, value => change(assign(current(), value)));
            fields.Add((field, read));
        }
    }

    private TextBox ArchCuts(Panel row, Func<ArchDimensions> current, Action<ArchDimensions> change)
    {
        var label = L.T("Nombre de coupes");
        var field = ContextNumber(row, label, label, F(current().Cuts));
        ConfigureLiveNumber(field, label, current().Cuts, 1, ArchDimensions.MaximumCuts,
            value => change(current() with { Cuts = (int)value }), integer: true);
        return field;
    }

    private bool syncingArchFields;
    private Action<ArchDimensions>? syncPlanArch, syncPerspectiveArch;

    private SolidBrush? SelectedArch()
    {
        var solids = Canvas.SelectedSolids.ToArray();
        if (solids.Length == 0 || Canvas.SelectedFaces.Count + Canvas.SelectedVertices.Count +
            Canvas.SelectedEdges.Count + Canvas.SelectedAnnotations.Count != 0) return null;
        var primary = solids.FirstOrDefault(b => b.Arch != null);
        return primary != null && solids.All(b => b.ArchId == primary.Id) ? primary : null;
    }

    private void CommitArchEdit(SolidBrush primary, ArchDimensions dimensions)
    {
        var members = Document.ArchMembers(primary.Id);
        if (members.Length == 0 || primary.Arch?.Dimensions == dimensions) return;
        var definition = primary.Arch! with { Dimensions = dimensions };
        var parts = definition.Generate(primary.Id, primary.Level, primary.Color, members);
        if (parts.Count == 0) { Notify(L.T("Ces paramètres ne produisent pas une arche valide.")); return; }
        var changes = members.ToDictionary(b => b.Id, b => b.Id == primary.Id ? parts : []);
        Mutate(() =>
        {
            Document.ReplaceBrushes(Document.Brushes.ToArray(), changes);
            Canvas.SelectedBrushes.ExceptWith(members.Select(b => b.Id));
            Canvas.SelectedBrushes.UnionWith(parts.Select(b => b.Id));
        });
        Canvas.InvalidateVisual();
    }

    private void ConvertArch()
    {
        var archIds = Canvas.SelectedSolids.Where(b => b.ArchId != null).Select(b => b.ArchId!).ToHashSet();
        if (archIds.Count == 0) return;
        Mutate(() =>
        {
            for (int i = 0; i < Document.Brushes.Count; i++)
            {
                var brush = Document.Brushes[i];
                if (brush.ArchId is { } id && archIds.Contains(id))
                    Document.Brushes[i] = brush with { ArchId = null, Arch = null, ArchIndex = 0 };
            }
        });
    }
}
