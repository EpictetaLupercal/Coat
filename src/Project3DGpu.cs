// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Coat;

internal sealed partial class Project3DPane
{
    private OpenGlProject? gpu;
    private bool disableGpu;
    private readonly ProjectRenderScene renderScene = new();
    private List<SolidBrush> gpuBox = [], gpuGhost = [], gpuPreview = [];
    private (B3 A, B3 B)[] gpuSelection = [];
    private readonly Dictionary<SurfaceRef, FaceUV> gpuUvPreview = new();
    internal OpenGlProject? Gpu => gpu;
    internal string? GpuFailure { get; private set; }

    internal sealed record GpuFrameData(Plan Document, ProjectRenderScene Scene, RenderCamera Camera,
        Color Background, Color GridColor, float Grid, float Brightness, bool ShowTextures,
        HashSet<string> Hidden, IReadOnlyDictionary<SurfaceRef, FaceUV> Uvs, List<SolidBrush> Preview,
        IEnumerable<GeometryModel3D> Details, bool Axes, Color[] AxisColors, Color SelectionColor, (B3 A, B3 B)[] Selection);

    internal bool UseFxaa => host.Shortcuts.Views.Fxaa;

    internal GpuFrameData GpuFrame(double aspect)
    {
        Basis(out var forward, out var right, out var up);
        double width = IsOrthographic ? orthographicCamera.Width / 2 : PerspectiveSlope;
        var view = new RenderCamera(Eye, forward, right, up, camera.NearPlaneDistance, camera.FarPlaneDistance,
            width, width / aspect, IsOrthographic);
        Color Ink(string name) => ((SolidColorBrush)host.ThemeBrush(name)).Color;
        var grid = Ink("SurfaceGrid");
        grid.A = (byte)Math.Round(255 * surfaceGridOpacity / 100);
        return new(host.Document, renderScene, view, Ink("PerspectiveBackground"), grid,
            ShowSurfaceGrid && gpu?.LegacyGridForTest != true ? host.Document.Grid : 0,
            (float)(host.Shortcuts.Views.SceneBrightness / 100), showTextures,
            hiddenBrushes, gpuUvPreview, gpuPreview, GpuDetails(), host.Shortcuts.Views.OrientationAxes,
            AxisColors.Select(Ink).ToArray(), Ink("BrushSelection"), gpuSelection);
    }

    private IEnumerable<GeometryModel3D> GpuDetails()
    {
        foreach (var visual in new[] { wires, patchModel, faceGrid })
            if (visual.Content is Model3DGroup group)
            {
                foreach (var element in group.Children)
                    if (element is GeometryModel3D model) yield return model;
            }
            else if (visual.Content is GeometryModel3D model) yield return model;
    }

    private void StartGpu()
    {
        if (gpu != null || disableGpu || host.TestMode && !host.TestGpuViewport) return;
        var renderer = new OpenGlProject(this, RecoverGpu);
        try
        {
            renderer.Start();
            gpu = renderer;
            SetRow(renderer.Surface, 2);
            Children.Insert(Children.IndexOf(viewport) + 1, renderer.Surface);
            viewport.Visibility = Visibility.Hidden;
            geometryRevision = -1;
            Refresh();
            renderer.Invalidate();
        }
        catch (Exception ex)
        {
            gpu = renderer;
            RecoverGpu(ex);
        }
    }

    private void RecoverGpu(Exception ex)
    {
        GpuFailure = ex.ToString();
        System.Diagnostics.Trace.WriteLine("Coat OpenGL project: " + ex);
        disableGpu = true;
        StopGpu();
        viewport.Visibility = Visibility.Visible;
        geometryRevision = -1;
        if (Parent != null)
        {
            Refresh();
            boxPreviewState = null;
            archDrawingState = null;
            DrawBoxPreview();
            DrawGhost();
            UpdateCamera();
        }
    }

    internal void StopGpu()
    {
        if (gpu is not { } renderer) return;
        gpu = null;
        viewport.Visibility = Visibility.Visible;
        renderer.Dispose();
        Children.Remove(renderer.Surface);
        geometryRevision = -1;
    }

    private void SetGpuBox(IEnumerable<SolidBrush> brushes)
    {
        if (gpu == null) return;
        gpuBox = brushes.ToList();
        UpdateGpuPreview();
    }

    private void UpdateGpuPreview()
    {
        gpuPreview = [..gpuBox, ..gpuGhost];
        gpu?.Invalidate();
    }

    private void InvalidateGpuBrush(string id)
    {
        if (renderScene.Find(id) is { } entry) gpu?.Forget(ProjectRenderScene.Cell.At(entry.Bounds.Center));
    }

    private bool GpuRay(Point point, out B3 origin, out B3 direction)
    {
        Basis(out var f, out var r, out var u);
        origin = Eye;
        direction = f;
        if (Focal <= 0) return false;
        var offset = r * (point.X - viewport.ActualWidth * .5) + u * (viewport.ActualHeight * .5 - point.Y);
        if (IsOrthographic) origin += offset * UnitsPerScreenPixel(1);
        else direction += offset * (1 / Focal);
        return true;
    }

    private Hit? PickGpu(Point cursor)
    {
        if (!GpuRay(cursor, out var origin, out var direction)) return null;
        double near = camera.NearPlaneDistance, best = camera.FarPlaneDistance;
        Hit? hit = null;
        bool editHidden = ActiveTool == EditorTool.Clip3D || gesture == Gesture.Resize;
        foreach (var zone in renderScene.Zones.Values)
        {
            if (!zone.Bounds.IntersectsRay(origin, direction, near, best)) continue;
            foreach (var entry in zone.Entries)
            {
                if (hiddenBrushes.Contains(entry.Brush.Id) && (!editHidden || !objects.Contains(entry.Brush.Id))) continue;
                if (!entry.Bounds.IntersectsRay(origin, direction, near, best)) continue;
                for (int i = 0; i < entry.Brush.Sides.Count; i++)
                {
                    var n = entry.Normals[i];
                    var side = entry.Brush.Sides[i];
                    double denominator = n.Dot(direction);
                    if (Math.Abs(denominator) < 1e-10) continue;
                    double t = n.Dot(side.Points[0] - origin) / denominator;
                    if (t < near || t >= best) continue;
                    var point = origin + direction * t;
                    if (!OnFace(point, side)) continue;
                    if (denominator > 0 && !editHidden && gpu?.DisableBackfaceCullingForTest == false) continue;
                    hit = new(entry.Brush, side, point);
                    best = t;
                }
            }
        }
        return hit;
    }

    private string? PickGpuPatch(Point cursor)
    {
        if (!GpuRay(cursor, out var origin, out var direction)) return null;
        string? found = null;
        double nearest = camera.FarPlaneDistance, near = camera.NearPlaneDistance;
        foreach (var (model, id) in patchModels)
        {
            if (model.Geometry is not MeshGeometry3D mesh || mesh.Bounds.IsEmpty) continue;
            var bounds = mesh.Bounds;
            var aabb = new RenderBounds(new(bounds.X, bounds.Y, bounds.Z),
                new(bounds.X + bounds.SizeX, bounds.Y + bounds.SizeY, bounds.Z + bounds.SizeZ));
            if (!aabb.IntersectsRay(origin, direction, near, nearest)) continue;
            var positions = mesh.Positions;
            for (int i = 0; i + 2 < mesh.TriangleIndices.Count; i += 3)
            {
                var a = B3.From(positions[mesh.TriangleIndices[i]]);
                var edge1 = B3.From(positions[mesh.TriangleIndices[i + 1]]) - a;
                var edge2 = B3.From(positions[mesh.TriangleIndices[i + 2]]) - a;
                var p = direction.Cross(edge2);
                double denominator = edge1.Dot(p);
                if (Math.Abs(denominator) < 1e-10) continue;
                var from = origin - a;
                double u = from.Dot(p) / denominator;
                if (u < 0 || u > 1) continue;
                var q = from.Cross(edge1);
                double v = direction.Dot(q) / denominator;
                if (v < 0 || u + v > 1) continue;
                double t = edge2.Dot(q) / denominator;
                if (t < near || t >= nearest) continue;
                found = id;
                nearest = t;
            }
        }
        return found;
    }
}

public partial class MainWindow
{
    internal bool TestGpuViewport { get; set; }
}
