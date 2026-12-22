// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Coat;

internal sealed partial class Project3DPane
{
    internal readonly record struct SurfaceRef(string Brush, string Side);
    private sealed record Hit(SolidBrush Brush, BrushSide Side, B3 Point);
    private sealed record Handle(string Brush, B3 Center, List<B3> Points, B3 Normal, int Axis = -1);
    private enum Gesture { Idle, Click, SurfaceClick, Marquee, Handle, AddVertex, Rectangle, Extrude, ClipPoint, Shear, Translate, Resize, PaintObjects, PaintFaces, Transfer, Gizmo, SweepHandle, PatchHandle }
    private Gesture gesture;
    private ModifierKeys pressedModifiers;
    private int pressClicks, lockedAxis=-1;
    private bool enteredAxisLock;
    private B3 lastDelta, translationDelta;
    private B3? translationStartCenter;
    private B3[] originalClipPoints=[];
    private string[] initialObjects=[];
    private SurfaceRef[] initialFaces=[];
    private bool BeganWithObjects => initialObjects.Length!=0;
    private bool OverThreshold(Point p) => Math.Abs(p.X-start.X)>=SystemParameters.MinimumHorizontalDragDistance ||
        Math.Abs(p.Y-start.Y)>=SystemParameters.MinimumVerticalDragDistance;
    private readonly HashSet<string> objects = new();
    private readonly List<SurfaceRef> surfaces = new();
    private readonly HashSet<(string Brush, B3 Center)> handles = new();
    private readonly List<B3> construction = new(), clips = new();
    private B3 workNormal, clipNormal, anchor;
    private int clipIndex;
    private Point start, current;
    private Hit? hover, downHit;
    private Handle? hotHandle, grabbed;
    private List<B3> transient = new();
    private readonly Dictionary<string, List<SolidBrush>> proposals = new();
    private SolidBrush? newBrush;
    private readonly ModelVisual3D ghost = new();
    private bool ghostAttached, altered, extendAtPress;
    private readonly HashSet<string> mirroredNative = new(), mirroredFaces = new();
    private SelectionMode lastHandleMode;
    private enum SelectGestureMode { Construct, Object, Component }
    private SelectGestureMode selectGestureMode;
    internal bool ConstructionMode => selectGestureMode == SelectGestureMode.Construct;
    internal bool ObjectMode => selectGestureMode != SelectGestureMode.Component;
    internal void SetConstructionMode() => SetSelectGestureMode(SelectGestureMode.Construct);
    internal void SetObjectMode(bool enabled) =>
        SetSelectGestureMode(enabled ? SelectGestureMode.Object : SelectGestureMode.Component);

    private void SetSelectGestureMode(SelectGestureMode mode)
    {
        if (selectGestureMode == mode) return;
        CancelActiveInput();
        selectGestureMode = mode;
        handles.Clear();
        hotHandle = null;
        overlay.InvalidateVisual();
    }

    private bool StartsConstruction => ActiveTool == EditorTool.Select && ConstructionMode &&
        (downHit == null || !BeganWithObjects) && !extendAtPress && gesture is Gesture.Click or Gesture.SurfaceClick;
    internal static readonly DependencyProperty ClipModeProperty = DependencyProperty.Register(
        nameof(ClipMode), typeof(int), typeof(Project3DPane), new PropertyMetadata(2,
            (d, _) => ((Project3DPane)d).UpdateClip(), (d, value) => (int)value is >= 0 and <= 2 ? value : ((Project3DPane)d).ClipMode));
    public int ClipMode // back, front, both
    {
        get => (int)GetValue(ClipModeProperty);
        set => SetCurrentValue(ClipModeProperty, value);
    }
    internal bool TextureLock { get; set; } = true;
    internal bool UvLock { get; set; } = true;
    internal IEnumerable<(SurfaceRef Key, BrushSide Side)> SurfaceSelection =>
        surfaces.Select(key => (Key: key, Side: FindSide(key))).Where(x => x.Side != null).Select(x => (x.Key, x.Side!));
    private BrushSide? FindSide(SurfaceRef key) => scene.FirstOrDefault(b => b.Id == key.Brush)?.Sides.FirstOrDefault(s => s.Id == key.Side);
    private IEnumerable<SolidBrush> Objects => scene.Where(b => objects.Contains(b.Id));
    private bool InViewport(Point p) => planProjection || new Rect(0, 0, viewport.ActualWidth, viewport.ActualHeight).Contains(p);
    private static bool Has(ModifierKeys m, ModifierKeys flag) => (m & flag) != 0;

    private GeometryModel3D SurfaceModel(SolidBrush brush, BrushSide side)
    {
        var mesh = new MeshGeometry3D();
        foreach (var p in side.Points) mesh.Positions.Add(p.Point);
        for (int i = 1; i + 1 < side.Points.Count; i++)
        { mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(i); mesh.TriangleIndices.Add(i + 1); }
        if (showTextures && MaterialLibrary.Image(host.Document, side.UV.Material) is { } image)
        {
            foreach (var p in side.Points)
            {
                var uv = side.UV.Map(p);
                mesh.TextureCoordinates.Add(new Point(uv.X / image.PixelWidth, uv.Y / image.PixelHeight));
            }
            var tile = new ImageBrush(image) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 1, 1), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
            return Model(mesh, tile, twoSided: false);
        }
        return Model(mesh, EditorCanvas.Brush(brush.Color), twoSided: false);
    }

    // Batch the intersection of the two projected world-grid families with all convex faces.
    // The same dominant coordinates drive snapping. Distantly spaced samples cap geometry on large faces.
    private void DrawSurfaceGrids()
    {
        bool geometryGrid = gpu == null || gpu.LegacyGridForTest;
        fullFaceGrid = geometryGrid && ShowSurfaceGrid && surfaceGridOpacity > 0 ? SurfaceGridModel(scene) : null;
        UpdateVisibleFaceGrid();
        gpu?.Invalidate();
    }

    private Model3D? fullFaceGrid;

    private void UpdateVisibleFaceGrid()
    {
        faceGrid.Content = fullFaceGrid == null || hiddenBrushes.Count == 0 ? fullFaceGrid :
            SurfaceGridModel(scene.Where(brush => !hiddenBrushes.Contains(brush.Id)));
    }

    private GeometryModel3D SurfaceGridModel(IEnumerable<SolidBrush> brushes)
    {
        var mesh = new MeshGeometry3D();
        foreach (var brush in brushes)
            foreach (var s in brush.Sides)
            {
                var n = s.Normal;
                foreach (int axis in new[] { (n.Major + 1) % 3, (n.Major + 2) % 3 })
                {
                    var points = s.Points;
                    double lo = points.Min(p => p.At(axis)), hi = points.Max(p => p.At(axis)), step = host.Document.Grid;
                    while ((hi - lo) / step > 80) step *= 2;
                    for (double k = Math.Ceiling((lo + 1e-6) / step) * step; k < hi - 1e-6; k += step)
                    {
                        var intersections = new List<B3>(2);
                        for (int i = 0; i < points.Count; i++)
                        {
                            var a = points[i]; var b = points[(i + 1) % points.Count]; double da = a.At(axis) - k, db = b.At(axis) - k;
                            if ((da <= 0) == (db <= 0)) continue;
                            intersections.Add(a + (b - a) * (da / (da - db)));
                        }
                        if (intersections.Count < 2) continue;
                        // Separate the grid from its face enough to survive depth-buffer rounding.
                        var offset = n * Math.Clamp(step * .0125, .045, .8);
                        var x = intersections[0] + offset; var y = intersections[^1] + offset;
                        double halfWidth = Math.Min(.63, step * .0225);
                        var w = n.Cross(y - x).Unit * halfWidth;
                        Quad(mesh, (x + w).Point, (x - w).Point, (y - w).Point, (y + w).Point);
                    }
                }
            }
        var color = ((SolidColorBrush)host.ThemeBrush("SurfaceGrid")).Color;
        color.A = (byte)Math.Round(255 * surfaceGridOpacity / 100);
        var model = Model(mesh, new SolidColorBrush(color), unlit: true, twoSided: false);
        model.Freeze();
        return model;
    }

    private Model3DGroup PreviewModel(IReadOnlyList<SolidBrush> brushes)
    {
        var model = new Model3DGroup();
        foreach (var brush in brushes)
            foreach (var side in brush.Sides)
                model.Children.Add(SurfaceModel(brush, side));
        if (ShowSurfaceGrid && surfaceGridOpacity > 0) model.Children.Add(SurfaceGridModel(brushes));
        model.Freeze();
        return model;
    }

    private void Basis(out B3 forward, out B3 right, out B3 up)
    {
        var d = camera.LookDirection; forward = new B3(d.X, d.Y, d.Z).Unit;
        right = forward.Cross(B3.Axis(2)).Unit; up = right.Cross(forward);
    }
    private B3 Eye => B3.From(camera.Position);
    private double Focal => viewport.ActualWidth / (2 * PerspectiveSlope);
    private double UnitsPerScreenPixel(double depth) =>
        IsOrthographic ? orthographicCamera.Width / viewport.ActualWidth : depth / Focal;
    private double CameraDepth(B3 point)
    {
        Basis(out var forward, out _, out _);
        return (point - Eye).Dot(forward);
    }
    private List<B3> ClipFaceForOverlay(IEnumerable<B3> vertices)
    {
        Basis(out var forward, out _, out _);
        var eye = Eye;
        // Keep intersections inside Project's depth interval despite rounding.
        return Clip(Clip(vertices.ToList(), camera.NearPlaneDistance + 1e-6, 1),
            camera.FarPlaneDistance - 1e-6, -1);

        List<B3> Clip(List<B3> polygon, double plane, double direction)
        {
            if (polygon.Count == 0) return polygon;
            double Distance(B3 point) => direction * (forward.Dot(point - eye) - plane);
            var result = new List<B3>(polygon.Count + 1);
            var previous = polygon[^1];
            double a = Distance(previous);
            foreach (var point in polygon)
            {
                double b = Distance(point);
                if ((a >= 0) != (b >= 0))
                    result.Add(previous + (point - previous) * (a / (a - b)));
                if (b >= 0) result.Add(point);
                previous = point;
                a = b;
            }
            return result;
        }
    }

    private Point? Project(B3 p)
    {
        if (planProjection) return host.Canvas.Screen(host.Canvas.PlanAxes.Project(p));
        Basis(out var f, out var r, out var u);
        var v = p - Eye; double z = f.Dot(v);
        if (z < camera.NearPlaneDistance || z > camera.FarPlaneDistance || Focal <= 0) return null;
        double scale = UnitsPerScreenPixel(z);
        return new(viewport.ActualWidth * .5 + r.Dot(v) / scale, viewport.ActualHeight * .5 - u.Dot(v) / scale);
    }
    private B3? PlanePoint(Point p, B3 origin, B3 normal)
    {
        if (planProjection) return host.Canvas.PlanAxes.Intersect(host.Canvas.World(p), origin, normal);
        Basis(out var f, out var r, out var u);
        if (Focal <= 0) return null;
        var screenOffset = r * (p.X - viewport.ActualWidth * .5) + u * (viewport.ActualHeight * .5 - p.Y);
        var rayOrigin = IsOrthographic ? Eye + screenOffset * UnitsPerScreenPixel(1) : Eye;
        var ray = IsOrthographic ? f : f + screenOffset * (1 / Focal);
        double denom = normal.Dot(ray);
        if (Math.Abs(denom) < 1e-8) return null;
        double t = normal.Dot(origin - rayOrigin) / denom;
        return t >= camera.NearPlaneDistance && t <= camera.FarPlaneDistance ? rayOrigin + ray * t : null;
    }
    private double Along(B3 dir, Point cursor)
    {
        var a = Project(anchor); var b = Project(anchor + dir * host.Document.Grid);
        if (a == null || b == null) return 0;
        var screen = b.Value - a.Value;
        double steps = screen.Length < 2 ? (start.Y - cursor.Y) / 18 : Vector.Multiply(cursor - start, screen) / screen.LengthSquared;
        return (GridSnap ? Math.Round(steps) : steps) * host.Document.Grid;
    }
    private Hit? Pick(Point p)
    {
        if (!InViewport(p)) return null;
        if (planProjection) return PlanHit(p);
        if (gpu != null) return PickGpu(p);
        Hit? best = null; double distance = double.PositiveInfinity;
        Basis(out var forward, out _, out _);
        var eye = Eye;
        double Depth(B3 point) => (point - eye).Dot(forward);
        VisualTreeHelper.HitTest(viewport, null, result =>
        {
            if (result is RayMeshGeometry3DHitTestResult ray &&
                ray.ModelHit is GeometryModel3D mesh && hitSurfaces.TryGetValue(mesh, out var face))
            {
                var hit = B3.From(ray.PointHit);
                double depth = Depth(hit);
                if (depth < distance) { best = new(face.Brush, face.Side, hit); distance = depth; }
            }
            return HitTestResultBehavior.Continue;
        }, new PointHitTestParameters(p));
        if ((ActiveTool == EditorTool.Clip3D || gesture==Gesture.Resize) && baseModel != null)
        {
            foreach (var b in Objects) foreach (var s in b.Sides)
                {
                    if (PlanePoint(p, s.Points[0], s.Normal) is not { } q || Depth(q) >= distance || !OnFace(q, s)) continue;
                    best = new(b, s, q); distance = Depth(q);
                }
        }
        return best;
    }
    private static bool OnFace(B3 p, BrushSide side)
    {
        for (int i = 0; i < side.Points.Count; i++)
        {
            var a = side.Points[i]; var b = side.Points[(i + 1) % side.Points.Count];
            if ((b - a).Cross(p - a).Dot(side.Normal) < -1e-5) return false;
        }
        return true;
    }
    private B3 Snap(Hit hit) => GridSnap ? hit.Point.SnapOn(hit.Side.Points[0], hit.Side.Normal, host.Document.Grid) : hit.Point;
    private void ObserveBrushSelection(bool sceneChanged = false)
    {
        var c = host.Canvas;
        if (lastHandleMode != c.Mode) { handles.Clear(); lastHandleMode = c.Mode; overlay.InvalidateVisual(); }
        bool selectionChanged = !mirroredFaces.SetEquals(c.SelectedFaces) || !mirroredNative.SetEquals(c.SelectedBrushes);
        if (!sceneChanged && !selectionChanged) return;
        if (selectionChanged) { surfaces.Clear(); handles.Clear(); }
        objects.Clear();
        foreach (var brush in scene)
            if (c.SelectedBrushes.Contains(brush.Id) || brush.Sources.Overlaps(c.SelectedFaces))
                objects.Add(brush.Id);
        RememberSelection();
        overlay.InvalidateVisual();
    }
    private void RememberSelection()
    {
        var zs=Objects.SelectMany(b=>b.Corners).Select(p=>p.Z).ToList();
        if(zs.Count>0) lastSlice=(zs.Min(),zs.Max());
        mirroredFaces.Clear(); mirroredFaces.UnionWith(host.Canvas.SelectedFaces);
        mirroredNative.Clear(); mirroredNative.UnionWith(host.Canvas.SelectedBrushes);
        CacheSelectionEdges();
    }
    private void ReconcileBrushSelection()
    {
        surfaces.RemoveAll(s => FindSide(s) == null);
        hover = null; hotHandle = null;
        ObserveBrushSelection(sceneChanged: true);
    }
    private void ClearBrushSelection()
    {
        objects.Clear(); handles.Clear(); surfaces.Clear(); mirroredFaces.Clear(); mirroredNative.Clear();
        CacheSelectionEdges();
    }
    private void PublishSelection(bool face = false)
    {
        host.Document.ExpandArchSelection(objects);
        host.Canvas.SelectSceneBrushes(Objects); RememberSelection();
        if (face) host.OpenFaceInspector();
        overlay.InvalidateVisual();
    }

    private void ExpandBrushGroups()
    {
        if(host.Canvas.GroupsIgnored || !ObjectMode)return;
        foreach(var group in host.Document.Groups)
            if(group.BrushIds.Any(objects.Contains))objects.UnionWith(group.BrushIds);
    }
    private void SelectSurface(Hit hit, bool extend)
    {
        var key = new SurfaceRef(hit.Brush.Id, hit.Side.Id);
        if (!extend) surfaces.Clear();
        if (extend && surfaces.Contains(key)) surfaces.Remove(key); else surfaces.Add(key);
        objects.Clear(); objects.UnionWith(surfaces.Select(s => s.Brush));
        handles.Clear(); PublishSelection(true);
    }
    internal bool AssignMaterial(string name, Action? beforeEdit)
    {
        Refresh();
        ObserveBrushSelection();
        if (surfaces.Count == 0 && HasPatchSelection)
        {
            var patches = host.Document.Patches.Where(p => selectedPatches.Contains(p.Id))
                .ToDictionary(p => p.Id, p => p with { Material = name });
            if (patches.Count > 0) { CommitPatches(patches, beforeEdit); return true; }
        }
        if (surfaces.Count == 0 && objects.Count == 0) return false;
        ChangeSurfaces(s => s.UV with { Material = name }, beforeEdit, includeObjects: true);
        return true;
    }

    internal void ApplySurfaces(Func<BrushSide, FaceUV> change) => ChangeSurfaces(change);
    private void ChangeSurfaces(Func<BrushSide, FaceUV> change, Action? beforeEdit = null, bool includeObjects = false)
    {
        var selected = surfaces.ToHashSet();
        var targetIds = selected.Count == 0 && includeObjects
            ? objects
            : selected.Select(s => s.Brush).ToHashSet();
        var edit = new Dictionary<string, List<SolidBrush>>();
        foreach (var b in scene.Where(b => targetIds.Contains(b.Id)))
        {
            var updated = b with { Sides = b.Sides.Select(s => selected.Count == 0 || selected.Contains(new(b.Id, s.Id))
                ? s with { UV = change(s) } : s).ToList() };
            if (updated.Sides.All(s => s.UV.Valid)) edit[b.Id] = [updated]; else return;
        }
        ApplyEdits(edit, beforeEdit);
    }
    private void ApplyEdits(Dictionary<string, List<SolidBrush>> edit, Action? beforeEdit = null)
    {
        if (edit.Count == 0 || edit.Values.SelectMany(x => x).Any(b => !BrushGeometry.Valid(b))) return;
        if (!host.Document.PreservesArches(edit))
        {
            host.Notify(L.T("Convertissez l’arche en brushes pour modifier sa topologie."));
            return;
        }
        var wanted = objects.ToArray(); var facesWanted = surfaces.ToArray();
        var changedFaces = ChangedBrushFaces(edit);
        host.Mutate(() => { beforeEdit?.Invoke(); host.Document.ReplaceBrushes(scene, edit); });
        Refresh();
        objects.Clear();
        foreach (var id in wanted)
            if (edit.TryGetValue(id, out var parts)) objects.UnionWith(parts.Select(b => b.Id)); else objects.Add(id);
        surfaces.Clear(); surfaces.AddRange(facesWanted.Where(s => FindSide(s) != null)); handles.Clear();
        PublishSelection();
        ShowBrushEditWave(changedFaces);
    }
    private IEnumerable<Handle> Handles(IEnumerable<SolidBrush>? candidates = null)
    {
        if (ActiveTool == EditorTool.Shear3D)
        {
            var corners = Objects.SelectMany(b => b.Corners).ToList(); if (corners.Count == 0) yield break;
            var lo = new B3(corners.Min(p => p.X), corners.Min(p => p.Y), corners.Min(p => p.Z));
            var hi = new B3(corners.Max(p => p.X), corners.Max(p => p.Y), corners.Max(p => p.Z));
            for (int axis = 0; axis < 3; axis++) foreach (int sign in new[] { -1, 1 })
                {
                    var n = B3.Axis(axis) * sign; var center = (lo + hi) * .5 + n * ((hi - lo).At(axis) * .5);
                    yield return new("", center, [], n, axis);
                }
            yield break;
        }
        if (ActiveTool != EditorTool.Select || ObjectMode) yield break;
        foreach (var b in candidates ?? Objects)
        {
            if (host.Canvas.Mode == SelectionMode.Vertex)
                foreach (var p in b.Corners) yield return new(b.Id, p, [p], default);
            else if (host.Canvas.Mode == SelectionMode.Face)
                foreach (var s in b.Sides) yield return new(b.Id, s.Center, s.Points, s.Normal);
            else
            {
                var seen = new HashSet<(B3, B3)>();
                foreach (var s in b.Sides) for (int i = 0; i < s.Points.Count; i++)
                    {
                        var a = s.Points[i]; var end = s.Points[(i + 1) % s.Points.Count];
                        if (seen.Contains((end, a))) continue;
                        seen.Add((a, end)); yield return new(b.Id, (a + end) * .5, [a, end], default);
                    }
            }
        }
    }
    private Handle? PickHandle(Point p)
    {
        var candidates = Handles().ToList();
        var near = candidates.Select(h => (h, p: Project(h.Center))).Where(x => x.p != null && (x.p.Value - p).Length <= 9)
            .OrderBy(x => (x.p!.Value - p).Length).ThenBy(x => CameraDepth(x.h.Center)).FirstOrDefault().h;
        if (near != null || ActiveTool != EditorTool.Shear3D || candidates.Count == 0) return near;
        var low = new B3(candidates.Min(h => h.Center.X), candidates.Min(h => h.Center.Y), candidates.Min(h => h.Center.Z));
        var high = new B3(candidates.Max(h => h.Center.X), candidates.Max(h => h.Center.Y), candidates.Max(h => h.Center.Z));
        return candidates.Select(h => (h, hit: PlanePoint(p, h.Center, h.Normal))).Where(x => x.hit is { } q &&
            Enumerable.Range(0, 3).All(i => q.At(i) >= low.At(i) - 1e-6 && q.At(i) <= high.At(i) + 1e-6))
            .OrderBy(x => CameraDepth(x.hit!.Value)).FirstOrDefault().h;
    }

    private void BrushDown(Point p, int clicks, ModifierKeys mods)
    {
        if (!InViewport(p)) return;
        CancelArchEdit();
        ObserveBrushSelection();
        boxAnchor = null;
        start = current = p; altered = false; hover = downHit = Pick(p);
        ResolveFirstTransfer(clicks,mods);
        grabbed = hotHandle = PickHandle(p);
        bool shift = Has(mods, ModifierKeys.Shift), ctrl = Has(mods, ModifierKeys.Control);
        extendAtPress = ctrl; pressedModifiers=mods; pressClicks=clicks;
        initialObjects=objects.ToArray(); initialFaces=surfaces.ToArray(); originalClipPoints=clips.ToArray();
        lastDelta=default; lockedAxis=-1; enteredAxisLock=false;
        translationStartCenter = null;
        if (BeginSpecialGesture(p,mods)) { CaptureGesture(); return; }
        if (shift && downHit != null && ActiveTool is not (EditorTool.Select or EditorTool.Shear3D) &&
            !(ActiveTool == EditorTool.Brush3D && construction.Count >= 3 && Coplanar(out _)))
            gesture = Gesture.SurfaceClick;
        else if (ActiveTool == EditorTool.Brush3D)
        {
            if (shift && construction.Count >= 3 && Coplanar(out var extrusionNormal))
            { workNormal = extrusionNormal; anchor = BrushGeometry.Center(construction); gesture = Gesture.Extrude; }
            else if (downHit != null)
            {
                workNormal = downHit.Side.Normal; anchor = Snap(downHit);
                if (clicks > 1)
                {
                    if (construction.Count > 0 && construction[^1] == anchor) construction.RemoveAt(construction.Count - 1);
                    AddPoints(downHit.Side.Points); UpdateConstruction(); return;
                }
                gesture = Gesture.Rectangle;
            }
        }
        else if (ActiveTool == EditorTool.Clip3D)
        {
            if (clicks > 1 && downHit != null) { clips.Clear(); clips.AddRange(downHit.Side.Points.Take(3)); clipNormal = downHit.Side.Normal; UpdateClip(); return; }
            clipIndex = clips.FindIndex(q => Project(q) is { } screen && (screen - p).Length <= 9);
            if (clipIndex < 0 && clips.Count < 3 && ClipPointAt(p) is {} q)
            { clipIndex = clips.Count; clips.Add(q); if (clipIndex == 0) clipNormal = planProjection ? EditingNormal : downHit!.Side.Normal; }
            if (clipIndex >= 0) { gesture = Gesture.ClipPoint; UpdateClip(); }
        }
        else if (ActiveTool == EditorTool.Select || ActiveTool == EditorTool.Shear3D)
        {
            
            if (shift && downHit != null)
            {
                anchor = Snap(downHit);
                gesture = ActiveTool == EditorTool.Select && !ObjectMode && host.Canvas.Mode == SelectionMode.Vertex && objects.Contains(downHit.Brush.Id)
                    ? Gesture.AddVertex : Gesture.SurfaceClick;
            }
            else if (grabbed != null)
            {
                anchor = grabbed.Center;
                if (ActiveTool == EditorTool.Shear3D) gesture = Gesture.Shear;
                else
                {
                    if (!ctrl && !handles.Contains((grabbed.Brush, anchor))) handles.Clear();
                    if (ctrl && handles.Contains((grabbed.Brush, anchor))) handles.Remove((grabbed.Brush, anchor));
                    else handles.Add((grabbed.Brush, anchor));
                    gesture = Gesture.Handle;
                }
            }
            else if (downHit != null)
            {
                anchor = Snap(downHit);
                gesture = Gesture.Click;
            }
            else gesture = ActiveTool == EditorTool.Select && !ConstructionMode ? Gesture.Marquee : Gesture.Click;
        }
        if (StartsConstruction)
            boxAnchor = FindBoxAnchor(p, downHit);
        CaptureGesture();
        overlay.InvalidateVisual();
    }
    private void BrushMove(Point cursor, ModifierKeys mods)
    {
        if (boxDragging) { UpdateBox(cursor, mods); return; }
        current = cursor;
        if (gesture == Gesture.Idle)
        {
            if (!InViewport(cursor))
            {
                if (hover != null || hotHandle != null) { hover = null; hotHandle = null; overlay.InvalidateVisual(); }
                return;
            }
            hover = Pick(cursor); hotHandle = PickHandle(cursor); overlay.InvalidateVisual(); return;
        }
        altered |= OverThreshold(cursor);
        if (!altered) return;
        if (UpdateSpecialGesture(cursor, mods)) return;
        if (gesture == Gesture.Click && downHit != null && objects.Contains(downHit.Brush.Id))
            gesture = Gesture.Translate;
        if (gesture == Gesture.Rectangle && downHit != null)
        {
            if (PlanePoint(cursor, anchor, workNormal) is { } end)
            {
                if(GridSnap) end = end.SnapOn(anchor, workNormal, host.Document.Grid);
                int axis = (workNormal.Major + 1) % 3;
                var dir=B3.Axis(axis)-B3.Axis(workNormal.Major)*(workNormal.At(axis)/workNormal.At(workNormal.Major));
                var edge=anchor+dir*(end-anchor).At(axis);
                transient = [anchor, edge, end, anchor + (end - edge)]; UpdateConstruction();
            }
        }
        else if (gesture == Gesture.Extrude)
        {
            var delta = workNormal * Along(workNormal, cursor);
            transient = construction.Select(p => p + delta).ToList(); UpdateConstruction();
        }
        else if (gesture == Gesture.ClipPoint)
        {
            if (ClipPointAt(cursor) is {} q)
            {
                if(originalClipPoints.Length==0 && clips.Count==1) { clips.Add(q); clipIndex=1; }
                else clips[clipIndex]=q;
                UpdateClip();
            }
        }
        else if (gesture is Gesture.Shear or Gesture.Handle or Gesture.AddVertex or Gesture.Translate)
            UpdateDeformation(cursor, mods);
        overlay.InvalidateVisual();
    }
    private void UpdateDeformation(Point cursor, ModifierKeys mods)
    {
        proposals.Clear();
        translationDelta = default;
        var vertical = Has(mods, ModifierKeys.Alt) && (!planProjection || host.Canvas.PlanAxes.IsTop);
        B3 Delta(B3 normal)
        {
            if (vertical) return B3.Axis(2) * Along(B3.Axis(2), cursor);
            if (PlanePoint(cursor, anchor, normal) is { } end && PlanePoint(start, anchor, normal) is { } begin)
                return GridSnap ? (end - begin).Snap(host.Document.Grid) : end-begin;
            return default;
        }
        if (gesture == Gesture.Shear && grabbed != null)
        {
            var axis = grabbed.Normal; var fixedPlane = Objects.SelectMany(b => b.Corners).Min(p => axis.Dot(p));
            var move = vertical && grabbed.Axis != 2 ? B3.Axis(2) * Along(B3.Axis(2), cursor) :
                (planProjection ? Delta(EditingNormal) : PlanePoint(cursor, anchor, axis) is { } pt && PlanePoint(start, anchor, axis) is { } from ? (GridSnap ? (pt-from).Snap(host.Document.Grid) : pt-from) : default);
            move -= axis * axis.Dot(move);
            if (move.Length > 0) foreach (var b in Objects)
                    proposals[b.Id] = [BrushGeometry.Shear(b, axis, move, fixedPlane, axis.Dot(anchor) - fixedPlane, UvLock)];
        }
        else if (gesture == Gesture.Translate && host.Canvas.Transform != TransformKind.Translation)
        {
            var axes = planProjection ? host.Canvas.PlanAxes : default;
            var center = axes.Project(BoundsCenter);
            var pivot = Project(axes.Lift(center, axes.Normal.Dot(anchor))) ?? start;
            var initial = start - pivot; var current = cursor - pivot;
            double angle = initial.Length < 5 ? cursor.X - start.X : Vector.AngleBetween(current, initial);
            double scale = Math.Clamp(initial.Length < 5 ? Math.Exp((cursor.X - start.X) / 140) : current.Length / initial.Length, .01, 100);
            foreach (var b in Objects)
                proposals[b.Id] = [EditorCanvas.PlanTransform(b, p => host.Canvas.Transform == TransformKind.Rotation ?
                    SelectionTransform.Rotate(p, center, Math.Round(angle)) : SelectionTransform.Scale(p, center, scale, scale), TextureLock, axes)];
        }
        else
        {
            var delta = Delta(EditingNormal);
            if (gesture == Gesture.Translate && Has(mods,ModifierKeys.Shift))
            {
                if (!enteredAxisLock) lockedAxis=(lastDelta.Length>0?lastDelta:delta).Major;
                enteredAxisLock=true; delta=B3.Axis(lockedAxis)*delta.At(lockedAxis);
            }
            else { enteredAxisLock=false; lastDelta=delta; }
            if(GridSnap && gesture==Gesture.Handle && grabbed!=null && host.Canvas.Mode==SelectionMode.Vertex && Has(mods,ModifierKeys.Control))
                delta=(grabbed.Center+delta).Snap(host.Document.Grid)-grabbed.Center;
            if (gesture == Gesture.AddVertex && downHit != null && !vertical) delta = downHit.Side.Normal * Along(downHit.Side.Normal, cursor);
            if (delta.Length > 1e-8)
            {
                if (gesture == Gesture.Translate)
                {
                    translationStartCenter ??= BoundsCenter;
                    translationDelta = delta;
                }
                var centers = handles.Select(h=>h.Center).ToHashSet();
                var selected = Handles().Where(h => centers.Contains(h.Center)).ToLookup(h => h.Brush);
                foreach (var b in Objects)
                {
                    if (gesture == Gesture.AddVertex && downHit?.Brush.Id != b.Id) continue;
                    var moved = selected[b.Id].SelectMany(h => h.Points).ToHashSet();
                    if (gesture == Gesture.Handle && moved.Count == 0) continue;
                    if (gesture == Gesture.Translate)
                    {
                        var translated=BrushGeometry.Transform(b,p=>p+delta,TextureLock);
                        proposals[b.Id]=extendAtPress ? [b, translated with { Id=CopyId(b.Id) }] : [translated];
                        continue;
                    }
                    B3 Move(B3 p) => moved.Contains(p) ? p + delta : p;
                    var added = gesture == Gesture.AddVertex ? (anchor, anchor + delta) : ((B3, B3)?)null;
                    var candidate = BrushGeometry.Deform(b, Move, UvLock, added);
                    if (candidate == null) { proposals.Clear(); break; }
                    proposals[b.Id] = [candidate];
                }
            }
        }
        DrawGhost();
    }
    private void BrushUp(Point p, ModifierKeys mods)
    {
        if (gesture == Gesture.Idle) return;
        if ((p - current).Length > .1) BrushMove(p, mods);
        bool ctrl = extendAtPress;
        if(boxDragging) { FinishBox(p,mods); return; }
        if (altered && StartsConstruction) { EndGesture(); return; }
        if (FinishSpecialGesture()) { EndGesture(); return; }
        switch (gesture)
        {
            case Gesture.SurfaceClick:
            case Gesture.AddVertex when !altered:
                if (downHit != null) SelectSurface(downHit, extendAtPress); break;
            case Gesture.Click:
                if (downHit != null)
                {
                    if (!ctrl) objects.Clear();
                    if (ctrl && objects.Contains(downHit.Brush.Id))
                    {
                        if (downHit.Brush.ArchId is { } archId)
                            objects.ExceptWith(host.Document.ArchMembers(archId).Select(b => b.Id));
                        else objects.Remove(downHit.Brush.Id);
                    }
                    else objects.Add(downHit.Brush.Id);
                    ExpandBrushGroups(); surfaces.Clear(); handles.Clear(); PublishSelection();
                }
                else if (!ctrl && !altered)
                {
                    ClearBrushSelection();
                    PublishSelection();
                }
                break;
            case Gesture.Marquee:
                var rect = new Rect(start, p);
                if (altered && !ObjectMode)
                {
                    var candidates = objects.Count == 0 ? scene : Objects;
                    if (!ctrl) handles.Clear();
                    var found = Handles(candidates).Where(h => Project(h.Center) is { } pos && rect.Contains(pos));
                    foreach (var h in found) handles.Add((h.Brush, h.Center));
                    if (objects.Count == 0 && handles.Count > 0)
                    {
                        objects.UnionWith(handles.Select(h => h.Brush));
                        PublishSelection();
                    }
                }
                else
                {
                    if (!ctrl) { objects.Clear(); surfaces.Clear(); handles.Clear(); }
                    if (altered) foreach (var b in scene.Where(b => b.Corners.All(q => Project(q) is { } v && rect.Contains(v)))) objects.Add(b.Id);
                    ExpandBrushGroups();
                    PublishSelection();
                }
                break;
            case Gesture.Rectangle: AddPoints(altered ? transient : [anchor]); transient.Clear(); UpdateConstruction(); break;
            case Gesture.Extrude:
                if (!altered && downHit != null) SelectSurface(downHit, extendAtPress);
                else { AddPoints(transient); transient.Clear(); UpdateConstruction(); }
                break;
            case Gesture.Shear:
            case Gesture.Handle:
            case Gesture.Translate:
            case Gesture.AddVertex:
                if (altered && proposals.Count > 0) ApplyEdits(new(proposals));
                proposals.Clear(); DrawGhost(); break;
        }
        EndGesture();
    }
    private void AddPoints(IEnumerable<B3> points)
    { foreach (var p in points) if (!construction.Contains(p)) construction.Add(p); }
    private bool Coplanar(out B3 n)
    {
        var origin = construction[0]; var a = construction[1] - origin;
        n = construction.Skip(2).Select(p => a.Cross(p - origin)).MaxBy(v => v.Length).Unit;
        var normal = n;
        if (normal.Dot(workNormal) < 0) n = normal * (-1);
        return n.Length > .9 && construction.All(p => Math.Abs(normal.Dot(p - origin)) < 1e-6);
    }
    private void UpdateConstruction()
    {
        newBrush = BrushGeometry.Hull(construction.Concat(transient), host.Document.ActiveLevel, host.Canvas.PaintColor);
        DrawGhost(); overlay.InvalidateVisual();
    }
    private void UpdateClip()
    {
        proposals.Clear();
        if (clips.Count >= 2)
        {
            var direction = clips[1] - clips[0];
            var n = direction.Cross(clips.Count == 3 ? clips[2] - clips[0] : clipNormal).Unit;
            if (n.Length > .9) foreach (var b in Objects)
                {
                    var (back, front) = BrushGeometry.Clip(b, clips[0], n);
                    if (back == null && front == null) { proposals.Clear(); break; }
                    var keep = new List<SolidBrush>();
                    if (ClipMode != 1 && back != null) keep.Add(back);
                    if (ClipMode != 0 && front != null) keep.Add(keep.Count == 0 ? front with { Id = b.Id } : front);
                    proposals[b.Id] = keep;
                }
        }
        DrawGhost(); overlay.InvalidateVisual();
    }
    internal bool TryDeactivateTool()
    {
        if (ActiveTool == EditorTool.Select && ConstructionMode && host.Canvas.Transform == TransformKind.Translation) return false;
        CancelActiveInput();
        DiscardBrushPreview();
        host.DefaultBrushTool();
        return true;
    }

    internal bool BrushKey(Key key)
    {
        if(key==Key.Escape && ActiveTool==EditorTool.Patch3D && gesture==Gesture.Idle && patchPoints.Count>0){patchPoints.Clear();RedrawEdit();return true;}
        if(key==Key.Escape && ActiveTool==EditorTool.Sweep3D && (sweepDelta!=default || sweepAngles!=default || sweepScale!=1)) { ResetSweep(); return true; }
        if(key==Key.Enter && ActiveTool==EditorTool.Sweep3D) {CommitSweep();return true;}
        if (key == Key.Escape && boxDragging) { ClearBox(); EndGesture(); return true; }
        if(key==Key.Escape)
        {
            if(gesture!=Gesture.Idle) { AbortDrag(); return true; }
            if(ActiveTool==EditorTool.Clip3D && clips.Count>0) { clips.RemoveAt(clips.Count-1); UpdateClip(); return true; }
            if(construction.Count>0) { CancelBrushGesture(true); return true; }
            if(handles.Count>0) { handles.Clear(); RedrawEdit(); return true; }
            if(ActiveTool!=EditorTool.Select || !ConstructionMode || host.Canvas.Transform != TransformKind.Translation)
            { host.DefaultBrushTool(); return true; }
            if(objects.Count>0) { ClearBrushSelection(); PublishSelection(); return true; }
        }
        if (key == Key.Enter && ActiveTool is EditorTool.Brush3D or EditorTool.Clip3D) { ConfirmBrush(); return true; }
        if (key == Key.Delete && ActiveTool == EditorTool.Select && ObjectMode && objects.Count > 0 && surfaces.Count == 0)
        {
            ApplyEdits(Objects.ToDictionary(b => b.Id, b => new List<SolidBrush>())); return true;
        }
        if (key == Key.Delete && ActiveTool == EditorTool.Select && handles.Count > 0 && host.Canvas.Mode == SelectionMode.Vertex)
        {
            var edits = new Dictionary<string, List<SolidBrush>>();
            foreach (var b in Objects)
            {
                var points = b.Corners.Where(p => !handles.Contains((b.Id, p))).ToList();
                if (points.Count == b.Corners.Count()) continue;
                var next = BrushGeometry.Hull(points, b.Level, b.Color, b.Id, b.Sides);
                if (next == null) return true;
                edits[b.Id] = [next];
            }
            ApplyEdits(edits); return true;
        }
        return false;
    }
    internal void ConfirmBrush()
    {
        if (ActiveTool==EditorTool.Sweep3D) {CommitSweep();return;}
        if (ActiveTool == EditorTool.Brush3D && newBrush != null)
        {
            var created = newBrush; host.Mutate(() => host.Document.Brushes.Add(created), createsObjects: true);
            Refresh(); objects.Clear(); objects.Add(created.Id); surfaces.Clear(); PublishSelection();
        }
        else if (ActiveTool == EditorTool.Clip3D && proposals.Count > 0) ApplyEdits(new(proposals));
        else return;
        CancelBrushGesture(true);
    }
    internal void DiscardBrushPreview() => CancelBrushGesture(true);
    private void CancelBrushGesture(bool all)
    {
        archEditingId = null;
        gesture = Gesture.Idle; transient.Clear(); proposals.Clear(); newBrush = null; grabbed = null;
        ClearBox();
        if (all) { patchChanges.Clear();construction.Clear(); clips.Clear(); sweepDelta=sweepAngles=default;sweepScale=1;sweepPreview.Clear(); }
        if (IsMouseCaptured) ReleaseMouseCapture();
        if(planDrag && host.Canvas.IsMouseCaptured) host.Canvas.ReleaseMouseCapture();
        planDrag=false; DrawGhost(); overlay?.InvalidateVisual();
    }
    private Model3DGroup? baseModel;
    private readonly HashSet<string> hiddenBrushes=new();
    private void DrawGhost()
    {
        host.Canvas.InvalidateVisual();
        if (!ghostAttached) { viewport.Children.Add(ghost); ghostAttached = true; }
        if(Parent==null) return;
        if(!hiddenBrushes.SetEquals(proposals.Keys))
        {
            if (gpu != null)
                foreach (var id in hiddenBrushes.Concat(proposals.Keys).Distinct())
                    InvalidateGpuBrush(id);
            if(baseModel!=null) {solids.Content=baseModel;baseModel=null;}
            hiddenBrushes.Clear();hiddenBrushes.UnionWith(proposals.Keys);
            if(hiddenBrushes.Count>0 && gpu == null)
            {
                baseModel=solids.Content as Model3DGroup;
                var visible=new Model3DGroup();
                foreach(var (model,entry) in hitSurfaces) if(!hiddenBrushes.Contains(entry.Brush.Id))visible.Children.Add(model);
                visible.Freeze();solids.Content=visible;
            }
            UpdateVisibleFaceGrid();
            CacheSelectionEdges();
        }
        if (gpu != null)
        {
            gpuGhost = proposals.Values.SelectMany(parts => parts)
                .Concat(newBrush == null ? [] : [newBrush]).Concat(sweepPreview).ToList();
            UpdateGpuPreview();
            return;
        }
        if(proposals.Count==0 && newBrush==null && sweepPreview.Count==0) {ghost.Content=null;return;}
        ghost.Content = PreviewModel(proposals.Values.SelectMany(parts => parts)
            .Concat(newBrush == null ? [] : [newBrush]).Concat(sweepPreview).ToList());
    }
    private sealed class BrushOverlay(Project3DPane pane) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) => pane.DrawOverlay(dc);
    }
    private void DrawHoverOutline(DrawingContext dc, SolidBrush brush, Brush ink)
    {
        // Shared brush edges belong to a single stroke.
        var outline = new StreamGeometry();
        var seen = new HashSet<(B3, B3)>();
        using (var path = outline.Open())
        {
            foreach (var side in brush.Sides)
            for (int i = 0; i < side.Points.Count; i++)
            {
                var a = side.Points[i];
                var b = side.Points[(i + 1) % side.Points.Count];
                if (seen.Contains((b, a)) || !seen.Add((a, b))) continue;
                if (ClipDisplayLine(a, b - a, viewport.RenderSize, 0, 1) is not { } edge) continue;
                path.BeginFigure(edge.Start, false, false);
                path.LineTo(edge.End, true, false);
            }
        }
        outline.Freeze();
        dc.PushOpacity(.75);
        dc.DrawGeometry(null, new Pen(ink, 1), outline);
        dc.Pop();
    }

    private void DrawOverlay(DrawingContext dc)
    {
        var accent = host.ThemeBrush("SelectionAccent"); var orange = host.ThemeBrush("HoverAccent");
        var selected = new Pen(accent, 1.35); var hot = new Pen(orange, 2) { LineJoin = PenLineJoin.Bevel };
        void Path(IEnumerable<B3> vertices, Pen pen, bool close = true, Brush? fill = null, bool face = false)
        {
            if (face && !planProjection)
            {
                var clipped = ClipFaceForOverlay(vertices);
                if (clipped.Count < 3) return;
                vertices = clipped;
            }
            var pts = vertices.Select(Project).ToList(); if (pts.Count == 0 || pts.Any(p => p == null)) return;
            var g = new StreamGeometry(); using (var c = g.Open())
            { c.BeginFigure(pts[0]!.Value, fill != null, close); c.PolyLineTo(pts.Skip(1).Select(p => p!.Value).ToArray(), true, false); }
            g.Freeze();
            dc.DrawGeometry(fill, pen, g);
        }
        if (planProjection && surfaces.Count == 0 && objects.Count > 0)
        {
            // Edge-on faces collapse to lines. Closed joins would draw spikes beyond their ends.
            var outline = new StreamGeometry();
            var canvas = host.Canvas;
            using (var path = outline.Open())
            {
                foreach (var brush in Objects)
                foreach (var side in brush.Sides)
                {
                    if (Math.Abs(side.Normal.Dot(canvas.PlanAxes.Normal)) < 1e-8) continue;
                    var previous = canvas.Screen(canvas.PlanAxes.Project(side.Points[^1]));
                    foreach (var vertex in side.Points)
                    {
                        var next = canvas.Screen(canvas.PlanAxes.Project(vertex));
                        path.BeginFigure(previous, false, false);
                        path.LineTo(next, true, false);
                        previous = next;
                    }
                }
            }
            outline.Freeze();
            if (!outline.IsEmpty()) dc.DrawGeometry(null, selected, outline);
        }
        else if (!planProjection && hiddenSelectionOutline != null)
            dc.DrawGeometry(null, hiddenSelectionPen, hiddenSelectionOutline);
        foreach (var (key, side) in SurfaceSelection)
            if (planProjection || !hiddenBrushes.Contains(key.Brush))
                Path(side.Points, new Pen(accent, 2.5) { LineJoin = PenLineJoin.Bevel }, true, EditorCanvas.Brush("#7178DCC1"), face: true);
        if (hover != null && gesture == Gesture.Idle &&
            (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ||
                (!surfaces.Contains(new(hover.Brush.Id, hover.Side.Id)) &&
                 (planProjection || surfaces.Count > 0 || !objects.Contains(hover.Brush.Id)))))
        {
            bool brushHover = !planProjection && ActiveTool == EditorTool.Select && ObjectMode &&
                !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (brushHover)
            {
                if (!objects.Contains(hover.Brush.Id)) DrawHoverOutline(dc, hover.Brush, orange);
            }
            else
            {
                var wash = orange.Clone();
                wash.Opacity *= .09;
                Path(hover.Side.Points, hot, true, wash, face: true);
            }
        }
        if (ActiveTool == EditorTool.Shear3D && objects.Count > 0)
        {
            var pts = Objects.SelectMany(b => b.Corners).ToList();
            if (pts.Count > 0)
            {
                var lo = new B3(pts.Min(p => p.X), pts.Min(p => p.Y), pts.Min(p => p.Z));
                var hi = new B3(pts.Max(p => p.X), pts.Max(p => p.Y), pts.Max(p => p.Z));
                for (int axis = 0; axis < 3; axis++) foreach (int j in new[] { 0, 1 }) foreach (int k in new[] { 0, 1 })
                        {
                            int u = (axis + 1) % 3, v = (axis + 2) % 3;
                            var a = lo + B3.Axis(u) * ((hi - lo).At(u) * j) + B3.Axis(v) * ((hi - lo).At(v) * k);
                            Path([a, a + B3.Axis(axis) * (hi - lo).At(axis)], hot, false);
                        }
            }
        }
        foreach (var h in Handles())
            if (Project(h.Center) is { } pt)
            {
                bool marked = handles.Contains((h.Brush, h.Center)) || hotHandle?.Center == h.Center;
                dc.DrawEllipse(marked ? orange : accent, new Pen(Brushes.Black, 1), pt, marked ? 5 : 4, marked ? 5 : 4);
            }
        foreach (var list in new[] { construction, transient, clips })
        {
            if (list.Count > 1) Path(list, hot, list.Count > 2);
            foreach (var p in list) if (Project(p) is { } pt) dc.DrawEllipse(orange, new Pen(Brushes.Black, 1), pt, 4, 4);
        }
        if (hover != null && ActiveTool is EditorTool.Clip3D or EditorTool.Brush3D && Project(Snap(hover)) is { } snap)
            dc.DrawEllipse(null, hot, snap, 5, 5);
        if (ActiveTool == EditorTool.Clip3D)
        {
            foreach (var pieces in proposals.Values)
                for (int i = 0; i < pieces.Count; i++) foreach (var s in pieces[i].Sides) Path(s.Points, i == 0 ? hot : selected);
        }
        else if (!planProjection && (proposals.Count > 0 || boxPreviewBrush != null || archPreview.Count > 0 || newBrush != null))
        {
            var edge = new Pen(EditorCanvas.Brush("#9DB6B8"), 1.15);
            var eye = Eye;
            foreach (var brush in proposals.Values.SelectMany(parts => parts)
                .Concat(boxPreviewBrush == null ? [] : [boxPreviewBrush]).Concat(archPreview).Concat(newBrush == null ? [] : [newBrush]))
                foreach (var side in brush.Sides)
                    if (side.Normal.Dot(eye - side.Points[0]) > 0) Path(side.Points, edge);
        }
        if (!planProjection && !orbiting && host.Shortcuts.Views.OrientationAxes)
        {
            if (gesture == Gesture.Translate && proposals.Count > 0) DrawMovementGuides(dc);
            else if (gesture == Gesture.Idle && hover is { } hit && objects.Contains(hit.Brush.Id) &&
                !hiddenBrushes.Contains(hit.Brush.Id)) DrawCornerGuides(dc, hit.Brush);
        }
        PatchOverlay(dc); DrawManipulators(dc);
        if (gesture == Gesture.Marquee && altered)
            dc.DrawRectangle(EditorCanvas.Brush("#2278DCC1"), selected, new Rect(start, current));
    }
}
