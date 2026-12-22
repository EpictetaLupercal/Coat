// Coat — Epicteta Lupercal
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace Coat;

internal sealed partial class Project3DPane : Grid
{
    private readonly MainWindow host;
    // A neutral ambient base and an unattenuated camera light keep grazing faces legible.
    private readonly AmbientLight ambientLight = new();
    private readonly PointLight cameraLight = new()
    {
        ConstantAttenuation = 1,
        LinearAttenuation = 0,
        QuadraticAttenuation = 0
    };
    private readonly PerspectiveCamera camera = new() { FieldOfView = ViewPreferences.DefaultFieldOfView, UpDirection = new(0, 0, 1) };
    private readonly OrthographicCamera orthographicCamera = new() { UpDirection = new(0, 0, 1) };
    private bool IsOrthographic => ReferenceEquals(viewport.Camera, orthographicCamera);
    private double PerspectiveSlope => Math.Tan(camera.FieldOfView * Math.PI / 360);
    private double OrthographicWidthAt(double depth) => 2 * depth * PerspectiveSlope;
    private readonly Viewport3D viewport;
    private readonly ModelVisual3D solids = new(), wires = new();
    private readonly AxisLegend axes;
    private readonly ModelVisual3D worldAxes = new();
    private readonly Dictionary<GeometryModel3D, (SolidBrush Brush, BrushSide Side)> hitSurfaces = new();
    private List<SolidBrush> scene = new();
    private readonly ModelVisual3D faceGrid = new();
    private readonly BrushOverlay overlay;
    private readonly HashSet<int> selectedEdges = new(), selectedVertices = new();
    private readonly HashSet<string> selectedFaces = new();
    private Plan? document;
    private int geometryRevision = -1, gridStep;
    private bool gridShown, updatePending;
    private Point3D target;
    private double homeDistance = 768, distance = 768, azimuth = -.8, elevation = .62;
    private Point pointerLast;
    private EditorTool activeTool = EditorTool.Select;
    private FrameworkElement? toolbar, options;
    internal EditorTool ActiveTool
    {
        get => activeTool;
        set
        {
            if (value == activeTool) return;
            CancelBrushGesture(true);
            activeTool = value;
        }
    }
    private bool frameOnRefresh = true;
    private bool orbiting;

    internal Project3DPane(MainWindow host)
    {
        this.host = host;
        Focusable = true;
        ClipToBounds = true;
        LostKeyboardFocus += (_, _) => StopFlight();
        Loaded += (_, _) =>
        {
            InputManager.Current.PostProcessInput += RefreshFaceHoverOnShift;
            StartGpu();
        };
        Unloaded += (_, _) =>
        {
            InputManager.Current.PostProcessInput -= RefreshFaceHoverOnShift;
            StopFlight();
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { if (!IsLoaded) StopGpu(); }));
        };
        viewport = new Viewport3D { Camera = camera };
        viewport.Children.Add(new ModelVisual3D { Content = new Model3DGroup
        {
            Children = { ambientLight, cameraLight }
        } });
        viewport.Children.Add(solids);
        viewport.Children.Add(faceGrid);
        viewport.Children.Add(wires);
        viewport.Children.Add(boxPreview);
        viewport.Children.Add(worldAxes);
        viewport.Children.Add(visibleSelectionOutline);
        viewport.SizeChanged += (_, _) =>
        {
            UpdateWorldAxes();
            UpdateSelectionOutline();
            gpu?.Invalidate();
        };
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        SetRow(viewport, 2);
        Children.Add(viewport);
        overlay = new BrushOverlay(this) { IsHitTestVisible=false };
        SetRow(overlay,2); Children.Add(overlay);
        SetRow(brushEditFeedback, 2);
        Children.Add(brushEditFeedback);
        axes = new AxisLegend(this) { Width = 96, Height = 96, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10), IsHitTestVisible = false };
        SetRow(axes, 2);
        Children.Add(axes);
        InstallModelDrop();
        ApplyTheme();
        ApplyViewPreferences();
        UpdateCamera();
    }

    internal void InstallToolbar(FrameworkElement row, FrameworkElement context)
    {
        if (toolbar != null) Children.Remove(toolbar);
        if (options != null) Children.Remove(options);
        toolbar = row; options = context;
        SetRow(row, 0);
        SetRow(context, 1);
        Children.Add(row);
        Children.Add(context);
    }

    internal void Observe()
    {
        var editor = host.Canvas;
        if (updatePending) return;
        ObserveBrushSelection();
        bool changed = document != host.Document || geometryRevision != editor.ProjectSceneRevision;
        if (!changed && gridStep == host.Document.Grid && gridShown == editor.ShowGrid &&
            selectedEdges.SetEquals(editor.SelectedEdges) && selectedVertices.SetEquals(editor.SelectedVertices) &&
            selectedFaces.SetEquals(editor.SelectedFaces)) return;
        updatePending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            updatePending = false;
            if (Parent == null) return;
            Refresh();
        }));
    }

    internal void ApplyTheme()
    {
        Background = host.ThemeBrush("PerspectiveBackground");
        StyleSelectionOutline();
        DrawSurfaceGrids();
        axes.InvalidateVisual();
        StyleWorldAxes();
        gpu?.Restyle();
        UpdateWorldAxes();
        overlay.InvalidateVisual();
    }

    private void Refresh()
    {
        if(Parent==null) { SyncPlanScene(); return; }
        planarRevision=-1;
        var editor = host.Canvas;
        bool newProject = document != host.Document;
        bool changed = newProject || geometryRevision != editor.ProjectSceneRevision;
        document = host.Document;
        if (changed)
        {
            geometryRevision = editor.ProjectSceneRevision;
            if (gpu != null)
                foreach (string id in hiddenBrushes) InvalidateGpuBrush(id);
            baseModel=null; hiddenBrushes.Clear(); ghost.Content=null;
            hitSurfaces.Clear();
            try { scene = document.SceneBrushes(); }
            catch (System.IO.InvalidDataException) { scene = new(); }
            if (gpu != null)
            {
                renderScene.Update(scene);
                solids.Content = null;
                gpu.Invalidate();
            }
            else
            {
                var model = new Model3DGroup();
                foreach (var brush in scene)
                    foreach (var side in brush.Sides)
                    {
                        var solid = SurfaceModel(brush, side);
                        hitSurfaces.Add(solid, (brush, side));
                        model.Children.Add(solid);
                    }
                model.Freeze();
                solids.Content = model;
            }
            DrawPatches();
            ReconcileBrushSelection();
            if (frameOnRefresh) { frameOnRefresh = false; Frame(); }
        }

        if (changed || gridStep != document.Grid || gridShown != editor.ShowGrid)
        {
            gridStep = document.Grid;
            gridShown = editor.ShowGrid;
            DrawSurfaceGrids();
            if (boxDragging) DrawBoxPreview();
            if (proposals.Count != 0 || newBrush != null || sweepPreview.Count != 0) DrawGhost();
        }
        overlay.InvalidateVisual();
        selectedEdges.Clear(); selectedEdges.UnionWith(editor.SelectedEdges);
        selectedVertices.Clear(); selectedVertices.UnionWith(editor.SelectedVertices);
        selectedFaces.Clear(); selectedFaces.UnionWith(editor.SelectedFaces);
        var edges = editor.SelectionEdges();
        var points = editor.SelectionPoints();
        var vertices = document.Vertices.ToDictionary(v => v.Id);
        var normal = new MeshGeometry3D();
        var marked = new MeshGeometry3D();
        foreach (var edge in document.Edges)
        {
            var a = vertices[edge.A]; var b = vertices[edge.B];
            bool selected = edges.Contains(edge.Id) || points.Contains(a.Id) && points.Contains(b.Id);
            var offset = selected ? 3.5 : 1.1;
            double z = document.LevelZ(a.Level) + .35;
            Line(selected ? marked : normal, a.P, b.P, z, offset);
        }
        foreach (int id in points)
        {
            var v = vertices[id];
            double z = document.LevelZ(v.Level) + .55;
            Line(marked, v.P - new V2(5, 0), v.P + new V2(5, 0), z, 5);
        }
        foreach (var face in editor.ProjectFaces.Where(f => document.VolumeHeights.ContainsKey(f.Key)))
        {
            double top = document.LevelZ(face.Level) + document.VolumeHeights[face.Key] + .4;
            for (int i = 0; i < face.Vertices.Count; i++)
            {
                var a = vertices[face.Vertices[i]]; var b = vertices[face.Vertices[(i + 1) % face.Vertices.Count]];
                if (selectedFaces.Contains(face.Key) || points.Contains(a.Id) && points.Contains(b.Id))
                    Line(marked, a.P, b.P, top, 3.5);
            }
        }
        var outlines = new Model3DGroup { Children = { Model(normal, EditorCanvas.Brush("#8194A8"), true),
            Model(marked, EditorCanvas.Brush("#78DCC1"), true) } };
        outlines.Freeze();
        wires.Content = outlines;
        gpu?.Invalidate();
    }

    internal void ResetProjectCamera()
    {
        gpu?.DocumentOpened();
        brushEditFeedback.Clear();
        lastSlice = null;
        pivot3 = null;
        frameOnRefresh = true;
        viewport.Camera = camera;
        activeTool = EditorTool.Select;
        SetConstructionMode();
        ClearBrushSelection();
        selectedPatches.Clear();
        patchPoints.Clear();
        CancelBrushGesture(true);
    }

    internal void Frame()
    {
        StopFlight();
        if (Parent != null && (document != host.Document || geometryRevision != host.Canvas.ProjectSceneRevision)) Refresh();
        var bounds = gpu != null ? renderScene.Bounds?.Rect ?? Rect3D.Empty : solids.Content?.Bounds ?? Rect3D.Empty;
        if(patchModel.Content!=null)bounds.Union(patchModel.Content.Bounds);
        if (bounds.IsEmpty && host.Document.Vertices.Count != 0)
        {
            bounds = Rect3D.Empty;
            foreach (var v in host.Document.Vertices) bounds.Union(new Point3D(v.X, v.Y, host.Document.LevelZ(v.Level)));
        }
        target = bounds.IsEmpty ? new Point3D() : new(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z + bounds.SizeZ / 2);
        homeDistance = bounds.IsEmpty ? 768 : Math.Max(128, 1.6 * new Vector3D(bounds.SizeX, bounds.SizeY, bounds.SizeZ).Length);
        distance = homeDistance; azimuth = -.8; elevation = .62;
        orthographicCamera.Width = OrthographicWidthAt(distance);
        UpdateCamera();
    }

    private Vector3D CameraOffset() =>
        new Vector3D(Math.Cos(elevation) * Math.Cos(azimuth), Math.Cos(elevation) * Math.Sin(azimuth), Math.Sin(elevation)) * distance;

    private void UpdateCamera()
    {
        var offset = CameraOffset();
        camera.Position = target + offset;
        cameraLight.Position = camera.Position;
        camera.LookDirection = -offset;
        camera.NearPlaneDistance = Math.Max(.25, distance / 4000);
        camera.FarPlaneDistance = Math.Max(8192, (distance + homeDistance) * 5);
        if (IsOrthographic)
        {
            orthographicCamera.Position = camera.Position;
            orthographicCamera.LookDirection = camera.LookDirection;
            orthographicCamera.NearPlaneDistance = camera.NearPlaneDistance;
            orthographicCamera.FarPlaneDistance = camera.FarPlaneDistance;
        }
        axes.InvalidateVisual();
        UpdateWorldAxes();
        UpdateSelectionOutline();
        overlay.InvalidateVisual();
        gpu?.Invalidate();
    }

    internal void ToggleProjection()
    {
        if (IsOrthographic)
        {
            distance = Math.Max(4, orthographicCamera.Width / (2 * PerspectiveSlope));
            viewport.Camera = camera;
        }
        else
        {
            orthographicCamera.Width = OrthographicWidthAt(distance);
            viewport.Camera = orthographicCamera;
        }
        UpdateCamera();
    }

    private void ZoomCamera(double wheelDelta)
    {
        double factor = Math.Pow(.87, wheelDelta / 120 * host.Shortcuts.Views.ZoomSensitivity);
        if (IsOrthographic)
            orthographicCamera.Width = Math.Clamp(orthographicCamera.Width * factor, OrthographicWidthAt(4),
                Math.Max(OrthographicWidthAt(homeDistance * 8), orthographicCamera.Width));
        else
            distance = Math.Clamp(distance * factor, 4, Math.Max(homeDistance * 8, distance));
        UpdateCamera();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return;
        var binding = host.Shortcuts.Bindings.GetValueOrDefault(ShortcutSettings.View3DFrameAction, ShortcutSettings.Unassigned);
        if (e.Key == binding.Key && Keyboard.Modifiers == binding.Modifiers) { if (!e.IsRepeat) Frame(); e.Handled = true; }
        base.OnPreviewKeyDown(e);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (!InViewport(e.GetPosition(viewport))) return;
        var cursor = e.GetPosition(viewport);
        var modifiers = Keyboard.Modifiers;
        Focus();
        BrushDown(cursor, e.ClickCount, modifiers);
        e.Handled=true;
    }

    private void RefreshFaceHoverOnShift(object sender, ProcessInputEventArgs e)
    {
        if (e.StagingItem.Input is not KeyEventArgs key || key.IsRepeat ||
            key.Key is not (Key.LeftShift or Key.RightShift) ||
            key.RoutedEvent != Keyboard.PreviewKeyDownEvent && key.RoutedEvent != Keyboard.PreviewKeyUpEvent ||
            !IsMouseOver || orbiting || gesture != Gesture.Idle || !InViewport(Mouse.GetPosition(viewport))) return;
        if (key.IsDown) hover = Pick(Mouse.GetPosition(viewport));
        overlay.InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var cursor=e.GetPosition(viewport);
        if(orbiting)
        {
            UpdateNavigation(cursor);return;
        }
        if(boxDragging)
        {
            UpdateBox(cursor,Keyboard.Modifiers);
            return;
        }
        if(gesture==Gesture.Idle || e.LeftButton==MouseButtonState.Pressed) BrushMove(cursor,Keyboard.Modifiers);
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton is MouseButton.Right or MouseButton.Middle && InViewport(e.GetPosition(viewport)))
        {
            StartNavigation(e); e.Handled=true;
        }
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if(orbiting && e.ChangedButton is MouseButton.Right or MouseButton.Middle)
        { FinishNavigation(e); e.Handled=true; }
    }
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if(!IsMouseCaptured) { hover=null; hotHandle=null; overlay.InvalidateVisual(); }
    }
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if(!IsMouseCaptured && !planDrag) { orbiting=false; if(boxDragging || gesture!=Gesture.Idle) CancelActiveInput(); }
    }

    internal void Orbit(Vector delta)
    {
        RotateCamera(delta);
        UpdateCamera();
    }

    private void RotateCamera(Vector delta)
    {
        var settings = host.Shortcuts.Views;
        double rate = .009 * (navOrbit ? settings.OrbitSensitivity : settings.LookSensitivity);
        azimuth -= delta.X * rate;
        elevation = Math.Clamp(elevation + delta.Y * rate * (settings.InvertLookY ? -1 : 1), -1.49, 1.49);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (boxDragging)
        {
            FinishBox(e.GetPosition(viewport),Keyboard.Modifiers);
            e.Handled = true;
            return;
        }
        if(gesture==Gesture.Idle) return;
        BrushUp(e.GetPosition(viewport),Keyboard.Modifiers);
        e.Handled=true;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var cursor=e.GetPosition(viewport);var mods=Keyboard.Modifiers;
        if (!InViewport(cursor)) { base.OnMouseWheel(e); return; }
        if(Has(mods,ModifierKeys.Control) && Has(mods,ModifierKeys.Alt)) host.ChangeGridStep(Math.Sign(e.Delta));
        else if(Has(mods,ModifierKeys.Control) && objects.Count>0) CycleDepth(cursor,Math.Sign(e.Delta));
        else if(orbiting && navButton==MouseButton.Right) ChangeFlightSpeed(e.Delta);
        else ZoomCamera(e.Delta);
        e.Handled = true;
    }

    private static GeometryModel3D Model(MeshGeometry3D mesh, Brush brush, bool unlit = false, bool twoSided = true)
    {
        Material material = unlit ? new EmissiveMaterial(brush) : new DiffuseMaterial(brush);
        return new GeometryModel3D(mesh, material) { BackMaterial = twoSided ? material : null };
    }

    private static void Line(MeshGeometry3D mesh, V2 a, V2 b, double z, double width)
    {
        var d = b - a;
        if (d.Length <= 0) return;
        var n = new V2(-d.Y, d.X) * (width / (2 * d.Length));
        Point3D P(V2 p) => new(p.X, p.Y, z);
        Quad(mesh, P(a + n), P(a - n), P(b - n), P(b + n));
    }

    private static void Quad(MeshGeometry3D mesh, Point3D a, Point3D b, Point3D c, Point3D d)
    {
        Triangle(mesh, a, b, c);
        Triangle(mesh, a, c, d);
    }

    private static void Triangle(MeshGeometry3D mesh, Point3D a, Point3D b, Point3D c)
    {
        int start = mesh.Positions.Count;
        mesh.Positions.Add(a); mesh.Positions.Add(b); mesh.Positions.Add(c);
        mesh.TriangleIndices.Add(start); mesh.TriangleIndices.Add(start + 1); mesh.TriangleIndices.Add(start + 2);
    }

    private static readonly string[] AxisColors = ["AxisX", "AxisY", "AxisZ"];

    private void DrawCornerGuides(DrawingContext dc, SolidBrush brush)
    {
        var points = brush.Corners.ToArray();
        var min = new B3(points.Min(p => p.X), points.Min(p => p.Y), points.Min(p => p.Z));
        var max = new B3(points.Max(p => p.X), points.Max(p => p.Y), points.Max(p => p.Z));
        var center = (min + max) * .5;
        var eye = Eye;
        var corner = new B3(eye.X >= center.X ? max.X : min.X, eye.Y >= center.Y ? max.Y : min.Y,
            eye.Z >= center.Z ? max.Z : min.Z);
        if (Project(corner) is not { } start) return;
        double dpi = VisualTreeHelper.GetDpi(overlay).PixelsPerDip;
        for (int axis = 0; axis < 3; axis++)
        {
            double extent = max.At(axis) - min.At(axis);
            double other = min.At(axis) + max.At(axis) - corner.At(axis);
            if (extent <= 0 || Project(corner + B3.Axis(axis) * (other - corner.At(axis))) is not { } end) continue;
            var direction = end - start;
            if (direction.Length < 4) continue;
            direction.Normalize();
            var ink = host.ThemeBrush(AxisColors[axis]);
            var guide = ink.Clone(); guide.Opacity *= .73;
            var pen = new Pen(guide, 1);
            dc.DrawLine(pen, start - direction * 25, start);
            dc.DrawLine(pen, end, end + direction * 25);
            var text = new FormattedText($"{(char)('X' + axis)}  {extent.ToString("0.##", L.Culture)}",
                L.Culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, ink, dpi);
            var at = end + direction * (11 + text.Width * .5) - new Vector(text.Width / 2, text.Height / 2);
            if (!new Rect(overlay.RenderSize).Contains(new Rect(at, new Size(text.Width, text.Height)))) continue;
            var label = new Rect(at, new Size(text.Width, text.Height)); label.Inflate(4, 2);
            dc.DrawRoundedRectangle(host.ThemeBrush("PerspectiveBackground"), null, label, 2, 2);
            dc.DrawText(text, at);
        }
    }

    private sealed class AxisLegend(Project3DPane pane) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            var camera = pane.camera;
            var forward = camera.LookDirection; forward.Normalize();
            var right = Vector3D.CrossProduct(forward, camera.UpDirection); right.Normalize();
            var up = Vector3D.CrossProduct(right, forward);
            Point center = new(48, 48);
            foreach (var (axis, label, color) in new[] { (new Vector3D(1,0,0), "X", AxisColors[0]),
                (new Vector3D(0,1,0), "Y", AxisColors[1]), (new Vector3D(0,0,1), "Z", AxisColors[2]) }
                .OrderByDescending(item => Vector3D.DotProduct(item.Item1, forward)))
            {
                var end = center + new Vector(Vector3D.DotProduct(axis, right), -Vector3D.DotProduct(axis, up)) * 32;
                var brush = pane.host.ThemeBrush(color);
                dc.DrawLine(new Pen(brush, 2), center, end);
                dc.DrawText(new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 12, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip), end);
            }
        }
    }
}

public partial class EditorCanvas
{
    internal IReadOnlyList<Face> ProjectFaces => faces;
    internal Brush PlanBackground => Host.ThemeBrush("PlanBackground");

    internal void SelectFrom3D(V2 point, int level, bool extend)
    {
        var face = faces.Where(item => item.Level == level && FocusIncludesFace(item) && FillContains(item.Key, point))
            .OrderBy(item => item.Area).FirstOrDefault();
        if (face == null) return;
        if (Mode == SelectionMode.Vertex)
            SelectHit(face.Vertices.MinBy(id => (VertexAt(id).P - point).Length), null, null, extend);
        else if (Mode == SelectionMode.Edge)
        {
            int edge = CachedFaceEdges(face).MinBy(id =>
                Plan.Distance(point, VertexAt(renderEdges[id].A).P, VertexAt(renderEdges[id].B).P));
            SelectHit(null, edge, null, extend);
        }
        else SelectHit(null, null, face, extend);
        Host.UpdateInspector();
        InvalidateVisual();
    }
}
