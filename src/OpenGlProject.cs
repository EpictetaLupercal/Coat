// Coat — Epicteta Lupercal
using System.Collections.Immutable;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Wpf;

namespace Coat;

internal sealed partial class OpenGlProject : IDisposable
{
    internal GLWpfControl Surface { get; } = new() { Focusable = false, IsHitTestVisible = false };
    internal record struct FrameStats(int Zones, int Triangles, int DrawCalls, long GeometryBytes, long TextureBytes,
        int Occluded = 0);
    internal FrameStats LastFrame { get; private set; }
    internal int Frames { get; private set; }
    internal string? Device { get; private set; }
    internal bool DisableFrustumForTest { get; set; }
    internal bool LegacyGridForTest { get; set; }
    internal bool DisableOcclusionForTest { get; set; }
    internal bool DisableBackfaceCullingForTest { get; set; }
    internal bool DisableDepthOrderForTest { get; set; }
    private readonly Project3DPane pane;
    private readonly Action<Exception> recover;
    private int program, matrix, eye, forward, orthographic, brightness, textureEnabled, gridStep, gridInk, unlit, depthBias, gridShift, reverseDepthUniform;
    private bool disposed, failed, redraw = true;
    private int frameWidth, frameHeight;
    private readonly Dictionary<ProjectRenderScene.Cell, (ProjectRenderScene.Zone Source, Mesh Mesh)> zones = new();
    private readonly Dictionary<GeometryModel3D, Mesh> details = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<BitmapSource, GpuTexture> textures = new(ReferenceEqualityComparer.Instance);
    private readonly List<(Mesh Mesh, Batch Batch)> transparent = [];
    private readonly List<(Mesh Mesh, Batch Batch)> lines = [];
    private readonly List<(Mesh Mesh, RenderBounds Bounds, double Depth)> visibleZones = [];
    private readonly ProjectOcclusion occlusion = new();
    private readonly HashSet<ProjectRenderScene.Cell> invalidZones = [];
    private Dictionary<ProjectRenderScene.Cell, ProjectRenderScene.Zone>? synchronizedZones;
    private Mesh? previews, selection;
    private object? previewKey, selectionKey;
    private ImmutableDictionary<string, string>? embeddedImages;
    private bool resetDocument;
    private int drawCalls, triangles;
    private long geometryBytes, textureBytes;
    private bool cullEnabled;
    private Matrix4 cameraRotation, projection;

    internal OpenGlProject(Project3DPane pane, Action<Exception> recover)
    {
        this.pane = pane;
        this.recover = recover;
    }

    internal void Start()
    {
        Surface.Start(new GLWpfControlSettings { MajorVersion = 3, MinorVersion = 3, RenderContinuously = false });
        Surface.Render += Draw;
    }

    internal void Invalidate()
    {
        redraw = true;
        Surface.InvalidateVisual();
    }
    internal void RefreshPreview() { previewKey = null; Invalidate(); }

    internal void DocumentOpened() { resetDocument = true; Invalidate(); }

    private TaskCompletionSource<BitmapSource>? readback;
    internal Task<BitmapSource> CaptureForTest()
    {
        readback = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Invalidate();
        return readback.Task;
    }

    private void CaptureFrame(int width, int height)
    {
        if (readback == null) return;
        var result = readback;
        readback = null;
        var pixels = new byte[width * height * 4];
        GL.ReadPixels(0, 0, width, height, OpenTK.Graphics.OpenGL4.PixelFormat.Bgra, PixelType.UnsignedByte, pixels);
        var topDown = new byte[pixels.Length];
        int stride = width * 4;
        for (int row = 0; row < height; row++)
            System.Buffer.BlockCopy(pixels, row * stride, topDown, (height - 1 - row) * stride, stride);
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, topDown, stride);
        bitmap.Freeze();
        result.TrySetResult(bitmap);
    }

    internal void Forget(ProjectRenderScene.Cell cell)
    {
        invalidZones.Add(cell);
        Invalidate();
    }

    private void Draw(TimeSpan _)
    {
        if (failed || disposed) return;
        int width = Surface.FrameBufferWidth, height = Surface.FrameBufferHeight;
        if (width <= 0 || height <= 0 || (!redraw && frameWidth == width && frameHeight == height)) return;
        frameWidth = width;
        frameHeight = height;
        redraw = false;
        try { RenderFrame(); }
        catch (Exception ex)
        {
            failed = true;
            pane.Dispatcher.BeginInvoke(new Action(() => { if (!disposed) recover(ex); }));
        }
    }

    private void RenderFrame()
    {
        int width = frameWidth, height = frameHeight;
        if (program == 0) Initialize();
        var frame = pane.GpuFrame(width / (double)height);
        GL.GetInteger(GetPName.FramebufferBinding, out int hostFramebuffer);
        bool reverse = !frame.Camera.Orthographic && clipControlSupported && !DisableReversedDepthForTest;
        bool filter = pane.UseFxaa;
        if (!filter && depthFiltered) ReleasePreciseDepth();
        bool redirected = (reverse || filter) && BindSceneTarget(hostFramebuffer, filter);
        reversedDepth = reverse && redirected;
        if (reversedDepth) GL.ClipControl(ClipOrigin.LowerLeft, ClipDepthMode.ZeroToOne);
        try { RenderScene(frame, width, height); }
        finally
        {
            if (redirected) GL.BindFramebuffer(FramebufferTarget.Framebuffer, hostFramebuffer);
            if (reversedDepth)
            {
                GL.ClipControl(ClipOrigin.LowerLeft, ClipDepthMode.NegativeOneToOne);
                GL.ClearDepth(1);
                GL.DepthFunc(DepthFunction.Lequal);
            }
        }
        if (redirected && filter)
        {
            FilterEdges();
            LastFrame = LastFrame with { DrawCalls = drawCalls + 1 };
        }
        CaptureFrame(width, height);
    }

    private void RenderScene(Project3DPane.GpuFrameData frame, int width, int height)
    {
        drawCalls = triangles = 0;
        geometryBytes = textureBytes = 0;
        RefreshMaterials(frame);
        GL.Viewport(0, 0, width, height);
        GL.Disable(EnableCap.ScissorTest);
        GL.Disable(EnableCap.CullFace);
        cullEnabled = false;
        GL.Disable(EnableCap.Blend);
        GL.Enable(EnableCap.DepthTest);
        GL.DepthFunc(reversedDepth ? DepthFunction.Gequal : DepthFunction.Lequal);
        GL.ClearDepth(reversedDepth ? 0 : 1);
        GL.DepthMask(true);
        var background = ToVector(frame.Background);
        GL.ClearColor(background.X, background.Y, background.Z, background.W);
        GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        GL.UseProgram(program);
        GL.Uniform1(reverseDepthUniform, reversedDepth ? 1 : 0);
        GL.Uniform1(brightness, frame.Brightness);
        GL.Uniform1(orthographic, frame.Camera.Orthographic ? 1 : 0);
        GL.Uniform3(forward, ToVector(frame.Camera.Forward));
        GL.Uniform1(gridStep, frame.Grid);
        GL.Uniform4(gridInk, ToVector(frame.GridColor));
        GL.ActiveTexture(TextureUnit.Texture0);
        var camera = frame.Camera;
        cameraRotation = Matrix4.LookAt(Vector3.Zero, ToVector(camera.Forward), ToVector(camera.Up));
        projection = camera.Orthographic
            ? Matrix4.CreateOrthographic((float)(camera.HalfWidth * 2), (float)(camera.HalfHeight * 2), (float)camera.Near, (float)camera.Far)
            : Matrix4.CreatePerspectiveFieldOfView((float)(2 * Math.Atan(camera.HalfHeight)), (float)(camera.HalfWidth / camera.HalfHeight),
                (float)camera.Near, (float)camera.Far);
        if (reversedDepth)
        {
            double ratio = camera.Near / (camera.Far - camera.Near);
            projection.M33 = (float)ratio;
            projection.M43 = (float)(camera.Far * ratio);
        }
        transparent.Clear();
        lines.Clear();
        boundMesh = null;
        SynchronizeZones(frame);

        boundStyle = null;
        opaqueDraws.Clear();
        visibleZones.Clear();
        foreach (var (_, mesh) in zones.Values)
        {
            if (mesh.Bounds is not { } bounds || !DisableFrustumForTest && !camera.Sees(bounds)) continue;
            double depth = camera.Forward.Dot(bounds.Center - camera.Eye) - camera.Forward.BoxRadius(bounds.Extent);
            visibleZones.Add((mesh, bounds, depth));
        }
        if (!DisableDepthOrderForTest)
            visibleZones.Sort(static (a, b) => a.Depth.CompareTo(b.Depth));

        occlusion.Begin(camera);
        bool useOcclusion = !DisableOcclusionForTest && !DisableBackfaceCullingForTest;
        int visible = 0, occluded = 0;
        foreach (var (mesh, bounds, _) in visibleZones)
        {
            if (useOcclusion && occlusion.Covers(bounds)) { occluded++; continue; }
            visible++;
            if (useOcclusion) occlusion.Add(mesh.Occluders);
            QueueZone(mesh, camera, useOcclusion);
        }
        DrawOpaque(frame);

        // Transient geometry is uploaded when the gesture changes.
        if (!ReferenceEquals(previewKey, frame.Preview))
        {
            previews?.Dispose();
            var builder = new MeshBuilder(this, frame.Preview.Count > 0
                ? RenderBounds.Of(frame.Preview[0].Corners).Center : default);
            foreach (var brush in frame.Preview) builder.Brush(frame.Document, brush, frame.ShowTextures, null);
            previews = Upload(builder);
            previewKey = frame.Preview;
        }
        if (previews != null) Queue(previews, frame);

        var current = new HashSet<GeometryModel3D>(ReferenceEqualityComparer.Instance);
        foreach (var model in frame.Details)
        {
            if (model.Geometry is not MeshGeometry3D geometry || geometry.Positions.Count == 0) continue;
            current.Add(model);
            if (!details.TryGetValue(model, out var mesh))
            {
                var builder = new MeshBuilder(this, B3.From(geometry.Positions[0]));
                builder.Detail(model, geometry);
                details.Add(model, mesh = Upload(builder));
            }
            if (mesh.Bounds is { } bounds && (!frame.Camera.Sees(bounds) || useOcclusion && occlusion.Covers(bounds))) continue;
            Queue(mesh, frame);
        }
        foreach (var key in details.Keys.Where(key => !current.Contains(key)).ToArray())
        {
            details[key].Dispose();
            details.Remove(key);
        }

        if (!ReferenceEquals(selectionKey, frame.Selection))
        {
            selection?.Dispose();
            var origin = frame.Selection.Length > 0 ? frame.Selection[0].A : default;
            var builder = new MeshBuilder(this, origin);
            foreach (var (a, b) in frame.Selection) builder.Line(a, b, frame.SelectionColor, true);
            selection = Upload(builder);
            selectionKey = frame.Selection;
        }
        if (selection != null) Queue(selection, frame);

        if (transparent.Count != 0)
        {
            transparent.Sort((a, b) => frame.Camera.Forward.Dot(b.Batch.Center - a.Batch.Center).CompareTo(0));
            GL.Enable(EnableCap.Blend);
            GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
            GL.DepthMask(false);
            foreach (var (mesh, batch) in transparent) DrawBatch(mesh, batch, frame);
            GL.DepthMask(true);
            GL.Disable(EnableCap.Blend);
        }
        SetBackfaceCulling(false);
        DrawWorldAxes(frame, width, height);
        foreach (var (mesh, batch) in lines) DrawBatch(mesh, batch, frame);
        GL.BindVertexArray(0);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        GL.UseProgram(0);
        GL.Disable(EnableCap.DepthTest);
        LastFrame = new(visible, triangles, drawCalls, geometryBytes, textureBytes, occluded);
        Frames++;
    }

    private void RefreshMaterials(Project3DPane.GpuFrameData frame)
    {
        var next = frame.Document.MaterialImages;
        if (resetDocument)
        {
            resetDocument = false;
            foreach (var zone in zones.Values) zone.Mesh.Dispose();
            zones.Clear();
            synchronizedZones = null;
            foreach (var mesh in details.Values) mesh.Dispose();
            details.Clear();
            previews?.Dispose(); previews = null; previewKey = null;
            foreach (var texture in textures.Values) GL.DeleteTexture(texture.Name);
            textures.Clear();
            embeddedImages = null;
        }
        if (embeddedImages != null && !ReferenceEquals(embeddedImages, next))
        {
            var old = embeddedImages;
            var changed = old.Keys.Concat(next.Keys).Where(key =>
                !string.Equals(old.GetValueOrDefault(key), next.GetValueOrDefault(key), StringComparison.Ordinal))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (changed.Count > 0)
            {
                foreach (var (cell, zone) in frame.Scene.Zones)
                    if (zone.Entries.Any(entry => entry.Brush.Sides.Any(side => changed.Contains(side.UV.Material))))
                        invalidZones.Add(cell);
                previewKey = null;
            }
        }
        embeddedImages = next;
    }

    private void SynchronizeZones(Project3DPane.GpuFrameData frame)
    {
        var source = frame.Scene.Zones;
        if (ReferenceEquals(synchronizedZones, source) && invalidZones.Count == 0) return;
        foreach (var cell in zones.Keys.Where(cell => !source.ContainsKey(cell)).ToArray())
        {
            zones[cell].Mesh.Dispose();
            zones.Remove(cell);
        }
        foreach (var (cell, zone) in source)
        {
            if (zones.TryGetValue(cell, out var cached) && ReferenceEquals(zone, cached.Source) && !invalidZones.Contains(cell)) continue;
            cached.Mesh?.Dispose();
            var builder = new MeshBuilder(this, PageOrigin(zone.Bounds.Center), staticBrushes: true);
            foreach (var entry in zone.Entries)
                if (!frame.Hidden.Contains(entry.Brush.Id))
                    builder.Brush(frame.Document, entry.Brush, frame.ShowTextures, frame.Uvs, entry.Bounds);
            zones[cell] = (zone, Upload(builder));
        }
        TrimPages();
        invalidZones.Clear();
        synchronizedZones = source;
    }

    internal void Restyle()
    {
        selectionKey = null;
        Invalidate();
    }

    private void Queue(Mesh mesh, Project3DPane.GpuFrameData frame)
    {
        foreach (var batch in mesh.Batches)
        {
            if (batch.Style.Line) lines.Add((mesh, batch));
            else if (batch.Style.Transparent) transparent.Add((mesh, batch));
            else DrawBatch(mesh, batch, frame);
        }
    }

    private Style? boundStyle;

    private void BindBatch(Mesh mesh, Style style, Project3DPane.GpuFrameData frame)
    {
        if (boundMesh?.Vao != mesh.Vao)
        {
            var c = frame.Camera;
            var localEye = ToVector(c.Eye - mesh.Origin);
            var viewProjection = Matrix4.CreateTranslation(-localEye) * cameraRotation * projection;
            GL.UniformMatrix4(matrix, false, ref viewProjection);
            GL.Uniform3(eye, localEye);
            double step = frame.Grid;
            var origin = mesh.Origin;
            GL.Uniform3(gridShift, ToVector(step > 0 ? new B3(origin.X % step, origin.Y % step, origin.Z % step) : default));
            GL.BindVertexArray(mesh.Vao);
            boundMesh = mesh;
        }
        SetBackfaceCulling(style.CullBack && !DisableBackfaceCullingForTest);
        if (boundStyle?.Unlit != style.Unlit) GL.Uniform1(unlit, style.Unlit ? 1 : 0);
        if (boundStyle?.Bias != style.Bias) GL.Uniform1(depthBias, style.Bias ? .000012f : 0);
        if (boundStyle?.Texture != style.Texture)
        {
            if (boundStyle == null || (boundStyle.Value.Texture == 0) != (style.Texture == 0))
                GL.Uniform1(textureEnabled, style.Texture != 0 ? 1 : 0);
            GL.BindTexture(TextureTarget.Texture2D, style.Texture);
        }
        boundStyle = style;
    }

    private void DrawBatch(Mesh mesh, Batch batch, Project3DPane.GpuFrameData frame)
    {
        BindBatch(mesh, batch.Style, frame);
        GL.DrawElements(batch.Style.Line ? PrimitiveType.Lines : PrimitiveType.Triangles,
            batch.Count, DrawElementsType.UnsignedInt, batch.Offset * sizeof(uint));
        drawCalls++;
        if (!batch.Style.Line) triangles += batch.Count / 3;
    }

    private void SetBackfaceCulling(bool enabled)
    {
        if (enabled == cullEnabled) return;
        cullEnabled = enabled;
        if (enabled) GL.Enable(EnableCap.CullFace);
        else GL.Disable(EnableCap.CullFace);
    }

    private Mesh? boundMesh;

    private Mesh Upload(MeshBuilder builder)
    {
        var mesh = builder.Upload();
        geometryBytes += mesh.Bytes;
        boundMesh = null; // Upload can change the active vertex array.
        return mesh;
    }

    private static Vector3 ToVector(B3 p) => new((float)p.X, (float)p.Y, (float)p.Z);
    private static Vector4 ToVector(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f);

    private void Initialize()
    {
        Device = GL.GetString(StringName.Renderer);
        clipControlSupported = SupportsClipControl();
        GL.FrontFace(FrontFaceDirection.Ccw);
        GL.CullFace(TriangleFace.Back);
        program = CreateProgram(VertexShader, FragmentShader);
        int Uniform(string name) => GL.GetUniformLocation(program, name);
        matrix = Uniform("viewProjection"); eye = Uniform("eye"); forward = Uniform("forward");
        orthographic = Uniform("orthographic"); brightness = Uniform("brightness"); textureEnabled = Uniform("textured");
        gridStep = Uniform("gridStep"); gridInk = Uniform("gridInk"); unlit = Uniform("unlit"); depthBias = Uniform("depthBias");
        gridShift = Uniform("gridShift");
        reverseDepthUniform = Uniform("reverseDepth");
        GL.UseProgram(program);
        GL.Uniform1(Uniform("surface"), 0);
    }

    private static int CreateProgram(string vertex, string fragment)
    {
        int handle = GL.CreateProgram();
        try
        {
            Attach(handle, ShaderType.VertexShader, vertex);
            Attach(handle, ShaderType.FragmentShader, fragment);
            GL.LinkProgram(handle);
            GL.GetProgram(handle, GetProgramParameterName.LinkStatus, out int linked);
            if (linked == 0) throw new InvalidOperationException(GL.GetProgramInfoLog(handle));
            return handle;
        }
        catch
        {
            GL.DeleteProgram(handle);
            throw;
        }
    }

    private static void Attach(int handle, ShaderType type, string code)
    {
        int shader = GL.CreateShader(type);
        try
        {
            GL.ShaderSource(shader, code); GL.CompileShader(shader);
            GL.GetShader(shader, ShaderParameter.CompileStatus, out int compiled);
            if (compiled == 0) throw new InvalidOperationException(GL.GetShaderInfoLog(shader));
            GL.AttachShader(handle, shader);
        }
        finally { GL.DeleteShader(shader); }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        readback?.TrySetCanceled();
        Surface.Render -= Draw;
        if (program != 0)
        {
            Surface.Context?.MakeCurrent();
            ReleasePreciseDepth();
            if (filterProgram != 0) { GL.DeleteProgram(filterProgram); GL.DeleteVertexArray(filterVao); }
            foreach (var zone in zones.Values) zone.Mesh.Dispose();
            foreach (var page in pages) page.Delete();
            foreach (var detail in details.Values) detail.Dispose();
            foreach (var texture in textures.Values) GL.DeleteTexture(texture.Name);
            previews?.Dispose(); selection?.Dispose();
            if (axesProgram != 0)
            {
                GL.DeleteVertexArray(axesVao);
                GL.DeleteProgram(axesProgram);
            }
            GL.DeleteProgram(program);
        }
        Surface.Dispose();
    }

    private const string VertexShader = """
        #version 330 core
        layout(location=0) in vec3 position;
        layout(location=1) in vec3 normal;
        layout(location=2) in vec2 uv;
        layout(location=3) in vec4 tint;
        layout(location=4) in float surfaceGrid;
        uniform mat4 viewProjection;
        uniform float depthBias;
        uniform bool reverseDepth;
        out vec3 localPosition;
        flat out vec3 faceNormal;
        out vec2 texcoord;
        out vec4 color;
        flat out float hasGrid;
        void main() {
            localPosition = position;
            faceNormal = normal;
            texcoord = uv;
            color = tint;
            hasGrid = surfaceGrid;
            gl_Position = viewProjection * vec4(position, 1.0);
            if (reverseDepth) gl_Position.z *= 1.0 + depthBias;
            else gl_Position.z -= depthBias * gl_Position.w;
        }
        """;

    private const string FragmentShader = """
        #version 330 core
        in vec3 localPosition;
        flat in vec3 faceNormal;
        in vec2 texcoord;
        in vec4 color;
        flat in float hasGrid;
        uniform vec3 eye;
        uniform vec3 forward;
        uniform bool orthographic;
        uniform bool textured;
        uniform bool unlit;
        uniform sampler2D surface;
        uniform float brightness;
        uniform float gridStep;
        uniform vec3 gridShift;
        uniform vec4 gridInk;
        out vec4 fragment;
        void main() {
            vec4 base = textured ? texture(surface, texcoord) * color : color;
            vec3 normal = normalize(faceNormal);
            if (!unlit) {
                vec3 light = normalize(eye - localPosition);
                float incidence = abs(dot(normal, light));
                base.rgb *= brightness * (.75 + .25 * incidence);
            }
            if (hasGrid > .5 && gridStep > 0.0 && gridInk.a > 0.0) {
                vec3 a = abs(normal);
                vec3 p = (localPosition + gridShift) / gridStep;
                vec2 q = a.x >= a.y && a.x >= a.z ? p.yz : a.y >= a.z ? p.xz : p.xy;
                vec2 pixel = max(fwidth(q), vec2(1e-6));
                vec2 d = abs(fract(q + .5) - .5) / pixel;
                vec2 stroke = (1.0 - smoothstep(vec2(.20), vec2(1.05), d)) *
                              (1.0 - smoothstep(vec2(.16), vec2(.55), pixel));
                base.rgb = mix(base.rgb, gridInk.rgb, max(stroke.x, stroke.y) * gridInk.a);
            }
            fragment = base;
        }
        """;
}
