// Coat — Epicteta Lupercal
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace Coat;

internal sealed partial class OpenGlProject
{
    private readonly record struct Style(int Texture, bool Transparent, bool Unlit = false, bool Line = false,
        bool Bias = false, bool CullBack = false);
    private readonly record struct Batch(Style Style, int Offset, int Count, B3 Center);
    private readonly record struct GpuTexture(int Name, bool Transparent);

    private GpuTexture Texture(BitmapSource source)
    {
        if (textures.TryGetValue(source, out var cached)) return cached;
        var bitmap = source.Format == PixelFormats.Bgra32 ? source :
            new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int stride = bitmap.PixelWidth * 4;
        byte[] bytes = new byte[checked(stride * bitmap.PixelHeight)];
        bitmap.CopyPixels(bytes, stride, 0);
        bool hasAlpha = false;
        for (int i = 3; i < bytes.Length; i += 4)
            if (bytes[i] < 255) { hasAlpha = true; break; }
        boundStyle = null;
        int name = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, name);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, bitmap.PixelWidth,
            bitmap.PixelHeight, 0, OpenTK.Graphics.OpenGL4.PixelFormat.Bgra, PixelType.UnsignedByte, bytes);
        textureBytes += bytes.LongLength;
        GL.GenerateMipmap(GenerateMipmapTarget.Texture2D);
        var texture = new GpuTexture(name, hasAlpha);
        textures.Add(source, texture);
        return texture;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Vertex(Vector3 Position, Vector3 Normal, Vector2 Uv, Vector4 Color, float Grid)
    {
        internal const int Stride = 13 * sizeof(float);
    }

    private sealed class Mesh(int vao, int vertexBuffer, int indexBuffer, Batch[] batches, B3 origin, RenderBounds? bounds, long bytes) : IDisposable
    {
        internal int Vao { get; } = vao;
        internal BufferPage? Page { get; init; }
        internal int Start { get; init; }
        internal int Length { get; init; }
        internal BrushRange[] Ranges { get; init; } = [];
        internal Batch[] Batches { get; } = batches;
        internal B3 Origin { get; } = origin;
        internal RenderBounds? Bounds { get; } = bounds;
        internal long Bytes { get; } = bytes;
        internal ProjectOcclusion.Face[] Occluders { get; init; } = [];

        public void Dispose()
        {
            if (Vao == 0) return;
            if (Page != null) { Page.Release(Start, Length); return; }
            GL.DeleteBuffer(indexBuffer);
            GL.DeleteBuffer(vertexBuffer);
            GL.DeleteVertexArray(Vao);
        }
    }

    private sealed class MeshBuilder(OpenGlProject renderer, B3 origin, bool staticBrushes = false)
    {
        private readonly List<Vertex> vertices = [];
        private readonly Dictionary<Style, List<uint>> opaque = [];
        private readonly List<(Style Style, List<uint> Indices, B3 Center)> unbatched = [];
        private readonly List<BrushRange> ranges = [];
        private readonly List<ProjectOcclusion.Face> occluders = [];
        private RenderBounds? bounds;

        private int Add(B3 point, B3 normal, V2 uv, Vector4 color, bool grid)
        {
            var next = new RenderBounds(point, point);
            bounds = bounds is { } previous ? previous.Union(next) : next;
            int index = vertices.Count;
            vertices.Add(new(ToVector(point - origin), ToVector(normal), new((float)uv.X, (float)uv.Y), color, grid ? 1 : 0));
            return index;
        }

        private List<uint> Indices(Style style, B3 center)
        {
            if (style.Transparent)
            {
                int start = 0;
            var page = staticBrushes ? renderer.Reserve(origin, vertices.Count, out start) : null;
            var indices = new List<uint>();
                unbatched.Add((style, indices, center));
                return indices;
            }
            if (!opaque.TryGetValue(style, out var batch)) opaque.Add(style, batch = []);
            return batch;
        }

        internal void Brush(Plan document, SolidBrush brush, bool showTextures,
            IReadOnlyDictionary<Project3DPane.SurfaceRef, FaceUV>? overrides, RenderBounds? brushBounds = null)
        {
            int first = unbatched.Count;
            ColorMath.TryHex(brush.Color, out var brushColor);
            foreach (var side in brush.Sides)
            {
                var uv = overrides?.GetValueOrDefault(new(brush.Id, side.Id)) ?? side.UV;
                var image = showTextures ? MaterialLibrary.Image(document, uv.Material) : null;
                var texture = image == null ? default : renderer.Texture(image);
                var color = image == null ? brushColor : Colors.White;
                bool translucent = texture.Transparent || color.A < 255;
                var center = side.Center;
                var batch = Indices(new(texture.Name, translucent, CullBack: true), center);
                int start = vertices.Count;
                var n = side.Normal;
                if (staticBrushes && !translucent)
                    occluders.Add(ProjectOcclusion.Face.From(side, n, center));
                foreach (var p in side.Points)
                {
                    var texel = image == null ? default : uv.Map(p);
                    var mapped = image == null ? default : new V2(texel.X / image.PixelWidth, texel.Y / image.PixelHeight);
                    Add(p, n, mapped, ToVector(color), true);
                }
                for (int i = 1; i < side.Points.Count - 1; i++)
                { batch.Add((uint)start); batch.Add((uint)(start + i)); batch.Add((uint)(start + i + 1)); }
            }
            if (brushBounds is { } box)
            {
                foreach (var (style, list) in opaque) unbatched.Add((style, list, box.Center));
                opaque.Clear();
                ranges.Add(new(box, first, unbatched.Count - first));
            }
        }

        internal void Detail(GeometryModel3D model, MeshGeometry3D mesh)
        {
            var brush = model.Material switch
            {
                DiffuseMaterial diffuse => diffuse.Brush,
                EmissiveMaterial emission => emission.Brush,
                _ => null
            };
            var image = (brush as ImageBrush)?.ImageSource as BitmapSource;
            var texture = image == null ? default : renderer.Texture(image);
            var color = (brush as SolidColorBrush)?.Color ?? Colors.White;
            bool unlit = model.Material is EmissiveMaterial;
            var style = new Style(texture.Name, texture.Transparent || color.A < 255, unlit);
            var batch = Indices(style, B3.From(new Point3D(
                mesh.Bounds.X + mesh.Bounds.SizeX * .5, mesh.Bounds.Y + mesh.Bounds.SizeY * .5, mesh.Bounds.Z + mesh.Bounds.SizeZ * .5)));
            var positions = mesh.Positions;
            // Keep each patch triangle's normal. Emissive auxiliary meshes ignore the normal.
            for (int i = 0; i + 2 < mesh.TriangleIndices.Count; i += 3)
            {
                int a = mesh.TriangleIndices[i], b = mesh.TriangleIndices[i + 1], c = mesh.TriangleIndices[i + 2];
                var pa = B3.From(positions[a]); var pb = B3.From(positions[b]); var pc = B3.From(positions[c]);
                B3 n = (pb - pa).Cross(pc - pa).Unit;
                batch.Add((uint)Add(pa, n, Uv(a), ToVector(color), false));
                batch.Add((uint)Add(pb, n, Uv(b), ToVector(color), false));
                batch.Add((uint)Add(pc, n, Uv(c), ToVector(color), false));
            }
            V2 Uv(int index) => index < mesh.TextureCoordinates.Count
                ? new(mesh.TextureCoordinates[index].X, mesh.TextureCoordinates[index].Y) : default;
        }

        internal void Line(B3 a, B3 b, Color color, bool bias)
        {
            var batch = Indices(new(0, false, Unlit: true, Line: true, Bias: bias), default);
            batch.Add((uint)Add(a, new(0, 0, 1), default, ToVector(color), false));
            batch.Add((uint)Add(b, new(0, 0, 1), default, ToVector(color), false));
        }

        internal Mesh Upload()
        {
            if (vertices.Count == 0) return new(0, 0, 0, [], origin, null, 0);
            int start = 0;
            var page = staticBrushes ? renderer.Reserve(origin, vertices.Count, out start) : null;
            var indices = new List<uint>();
            var batches = new List<Batch>();
            foreach (var (style, list, center) in opaque.Select(p => (p.Key, p.Value, default(B3))).Concat(unbatched))
            {
                batches.Add(new(style, 3 * start + indices.Count, list.Count, center));
                foreach (uint index in list) indices.Add(index + (uint)start);
            }
            int vertexBytes = vertices.Count * Vertex.Stride, indexBytes = indices.Count * sizeof(uint);
            var (vao, vbo, ibo) = page?.Buffers ?? CreateBuffers();
            GL.BindVertexArray(vao);
            GL.BindBuffer(BufferTarget.ArrayBuffer, vbo);
            if (page == null)
            {
                GL.BufferData(BufferTarget.ArrayBuffer, vertexBytes, vertices.ToArray(), BufferUsageHint.StaticDraw);
                GL.BufferData(BufferTarget.ElementArrayBuffer, indexBytes, indices.ToArray(), BufferUsageHint.StaticDraw);
            }
            else
            {
                GL.BufferSubData(BufferTarget.ArrayBuffer, (IntPtr)(start * Vertex.Stride), vertexBytes, vertices.ToArray());
                GL.BufferSubData(BufferTarget.ElementArrayBuffer, (IntPtr)(start * 3 * sizeof(uint)), indexBytes, indices.ToArray());
            }
            return new(vao, vbo, ibo, batches.ToArray(), origin, bounds, vertexBytes + (long)indexBytes)
            {
                Page = page, Start = start, Length = vertices.Count, Ranges = ranges.ToArray(),
                Occluders = occluders.OrderByDescending(face => face.Area).Take(20).ToArray()
            };
        }
    }
}
