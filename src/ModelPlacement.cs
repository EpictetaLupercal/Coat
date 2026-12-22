// Coat — Epicteta Lupercal
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Coat;

public partial class MainWindow
{
    private const string ModelDropFormat = "Coat.Model";
    private ModelTile? draggingModel;
    private System.Windows.Shapes.Path? planModelPreview;

    private void DragModel(FrameworkElement origin, ModelTile tile)
    {
        draggingModel = tile;
        try
        {
            DragDrop.DoDragDrop(origin, new DataObject(ModelDropFormat, tile.Asset.Name), DragDropEffects.Copy);
        }
        finally
        {
            draggingModel = null;
            ClearPlanModelPreview();
            projectPane?.ClearModelPreview();
        }
    }

    private bool PlaceModel(ModelAsset model, B3 anchor)
    {
        List<SolidBrush> brushes;
        try { brushes = model.Place(anchor, modelSize, Document.ActiveLevel); }
        catch (InvalidDataException ex) { Notify(ex.Message); return false; }
        var pane = EnsureBrushPane();
        pane.DiscardBrushPreview();
        pane.SetObjectMode(true);
        pane.ActiveTool = EditorTool.Select;
        Canvas.ClearSelectionFocus(false);
        Canvas.Transform = TransformKind.Translation;
        if (Canvas.Tool != EditorTool.Select) Canvas.SetTool(EditorTool.Select);
        Mutate(() =>
        {
            Document.Brushes.AddRange(brushes);
            if (brushes.Count > 1)
            {
                var group = Document.GroupSelection([], [], brushes.Select(b => b.Id));
                if (group != null) group.Name = Path.GetFileNameWithoutExtension(model.Name);
            }
        }, createsObjects: true);
        Canvas.SelectSceneBrushes(brushes);
        pane.SyncPlanScene();
        UpdateToolButtons();
        return true;
    }

    private void InstallPlanModelDrop(Grid target)
    {
        target.AllowDrop = true;
        target.PreviewDragOver += (_, e) => PlanModelDrag(e, false);
        target.PreviewDrop += (_, e) => PlanModelDrag(e, true);
        target.PreviewDragLeave += (_, _) => ClearPlanModelPreview();
    }

    private B3 PlanModelAnchor(Point point)
    {
        var world = Canvas.World(point);
        if (EnsureBrushPane().GridSnap) world = world.Snap(Document.Grid);
        var axes = Canvas.PlanAxes;
        return axes.Lift(world, axes.IsTop ? Document.LevelZ(Document.ActiveLevel) : 0);
    }

    private void PlanModelDrag(DragEventArgs e, bool drop)
    {
        if (draggingModel is not { } tile || !e.Data.GetDataPresent(ModelDropFormat)) return;
        e.Handled = true;
        e.Effects = DragDropEffects.Copy;
        var anchor = PlanModelAnchor(e.GetPosition(Canvas));
        if (drop)
        {
            ClearPlanModelPreview();
            if (PlaceModel(tile.Asset, anchor)) Canvas.Focus();
            else e.Effects = DragDropEffects.None;
            return;
        }
        if (planModelPreview == null)
        {
            var outline = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var path = outline.Open())
            {
                foreach (var b in tile.Asset.Parts)
                {
                    var ring = MapExporter.Hull(b.Corners.Select(Canvas.PlanAxes.Project));
                    if (ring.Count < 3) continue;
                    path.BeginFigure(new Point(ring[0].X, -ring[0].Y), true, true);
                    foreach (var p in ring.Skip(1)) path.LineTo(new Point(p.X, -p.Y), true, false);
                }
            }
            outline.Freeze();
            var ink = ThemeBrush("InspectorTabAccent");
            var fill = ink.Clone();
            fill.Opacity = .3;
            planModelPreview = new System.Windows.Shapes.Path
            {
                Data = outline, Fill = fill, Stroke = ink, IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
            };
            planViewport!.Children.Add(planModelPreview);
        }
        var position = Canvas.Screen(Canvas.PlanAxes.Project(anchor));
        double scale = Canvas.Zoom * modelSize / ModelMesh.ReferenceSize;
        planModelPreview.StrokeThickness = 1 / scale;
        planModelPreview.RenderTransform = new MatrixTransform(scale, 0, 0, scale, position.X, position.Y);
    }

    private void ClearPlanModelPreview()
    {
        if (planModelPreview == null) return;
        planViewport?.Children.Remove(planModelPreview);
        planModelPreview = null;
    }

    internal void HandleModelDrop(Project3DPane pane, DragEventArgs e, bool drop)
    {
        if (draggingModel is not { } tile || !e.Data.GetDataPresent(ModelDropFormat)) return;
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        var point = pane.ModelAnchor(e, tile.Geometry, modelSize);
        if (!point.HasValue || drop) pane.ClearModelPreview();
        if (point is not { } anchor) return;
        if (!drop) pane.PreviewModelDrop(tile.Geometry, anchor, modelSize);
        else if (PlaceModel(tile.Asset, anchor)) pane.Focus();
        else return;
        e.Effects = DragDropEffects.Copy;
    }
}

internal sealed partial class Project3DPane
{
    private ModelVisual3D? modelDropPreview;

    private void InstallModelDrop()
    {
        AllowDrop = true;
        PreviewDragOver += (_, e) => host.HandleModelDrop(this, e, false);
        PreviewDrop += (_, e) => host.HandleModelDrop(this, e, true);
        PreviewDragLeave += (_, _) => ClearModelPreview();
    }

    internal B3? ModelAnchor(DragEventArgs e, MeshGeometry3D mesh, double size) =>
        ModelAnchor(e.GetPosition(viewport), mesh, size);

    private B3? ModelAnchor(Point point, MeshGeometry3D mesh, double size)
    {
        if (!InViewport(point)) return null;
        SyncPlanScene();
        if (Pick(point) is { } hit)
        {
            var normal = hit.Side.Normal;
            // Put the lowest support point against the picked plane, including sloping walls.
            double inset = mesh.Positions.Min(p => normal.Dot(B3.From(p)));
            return Snap(hit) - normal * (inset * size / ModelMesh.ReferenceSize);
        }
        var floor = new B3(0, 0, host.Document.LevelZ(host.Document.ActiveLevel));
        var world = PlanePoint(point, floor, B3.Axis(2));
        return GridSnap ? world?.SnapOn(floor, B3.Axis(2), host.Document.Grid) : world;
    }

    internal void PreviewModelDrop(MeshGeometry3D geometry, B3 anchor, double size)
    {
        if (modelDropPreview == null)
        {
            var tint = host.ThemeBrush("InspectorTabAccent").Clone();
            tint.Opacity = .72;
            modelDropPreview = new ModelVisual3D { Content = Model(geometry, tint) };
            viewport.Children.Add(modelDropPreview);
        }
        var matrix = Matrix3D.Identity;
        double scale = size / ModelMesh.ReferenceSize;
        matrix.Scale(new Vector3D(scale, scale, scale));
        matrix.Translate(new Vector3D(anchor.X, anchor.Y, anchor.Z));
        modelDropPreview.Transform = new MatrixTransform3D(matrix);
    }

    internal void ClearModelPreview()
    {
        if (modelDropPreview == null) return;
        viewport.Children.Remove(modelDropPreview);
        modelDropPreview = null;
    }
}
