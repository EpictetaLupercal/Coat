// Coat — Epicteta Lupercal
using OpenTK.Graphics.OpenGL4;

namespace Coat;

internal sealed partial class OpenGlProject
{
    private readonly record struct BrushRange(RenderBounds Bounds, int First, int Count);
    private readonly List<BufferPage> pages = [];

    // Keep coordinates local even on maps far from (0,0,0). Only meshes sharing an origin
    // can use the same camera uniforms in a single multi-draw.
    private static B3 PageOrigin(B3 p)
    {
        static double Snap(double value) => Math.Round(value / 16384) * 16384;
        return new(Snap(p.X), Snap(p.Y), Snap(p.Z));
    }

    private static (int Vao, int Vbo, int Ibo) CreateBuffers()
    {
        int vao = GL.GenVertexArray(), vbo = GL.GenBuffer(), ibo = GL.GenBuffer();
        GL.BindVertexArray(vao);
        GL.BindBuffer(BufferTarget.ArrayBuffer, vbo);
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, ibo);
        int offset = 0;
        int[] dimensions = [3, 3, 2, 4, 1];
        for (int i = 0; i < dimensions.Length; i++)
        {
            GL.EnableVertexAttribArray(i);
            GL.VertexAttribPointer(i, dimensions[i], VertexAttribPointerType.Float, false, Vertex.Stride, offset);
            offset += dimensions[i] * sizeof(float);
        }
        return (vao, vbo, ibo);
    }

    // One vertex slot reserves three index slots, enough for a triangulated convex face.
    // Replacing a zone returns its slice without disturbing its neighbours.
    private sealed class BufferPage
    {
        internal readonly (int Vao, int Vbo, int Ibo) Buffers = CreateBuffers();
        internal readonly B3 Origin;
        private readonly List<(int Start, int Length)> free = [];
        private int users;
        internal bool Empty => users == 0;

        internal BufferPage(B3 origin, int size)
        {
            Origin = origin;
            free.Add((0, size));
            GL.BufferData(BufferTarget.ArrayBuffer, size * Vertex.Stride, IntPtr.Zero, BufferUsageHint.DynamicDraw);
            GL.BufferData(BufferTarget.ElementArrayBuffer, size * 3 * sizeof(uint), IntPtr.Zero, BufferUsageHint.DynamicDraw);
        }

        internal bool TryReserve(int size, out int start)
        {
            for (int i = 0; i < free.Count; i++)
            {
                var slot = free[i];
                if (slot.Length < size) continue;
                start = slot.Start;
                if (slot.Length == size) free.RemoveAt(i);
                else free[i] = (start + size, slot.Length - size);
                users++;
                return true;
            }
            start = 0;
            return false;
        }

        internal void Release(int start, int length)
        {
            int i = 0;
            while (i < free.Count && free[i].Start < start) i++;
            if (i < free.Count && start + length == free[i].Start)
            {
                length += free[i].Length;
                free.RemoveAt(i);
            }
            if (i > 0 && free[i-1].Start + free[i-1].Length == start)
                free[i-1] = (free[i-1].Start, free[i-1].Length + length);
            else free.Insert(i, (start, length));
            users--;
        }

        internal void Delete()
        {
            GL.DeleteBuffer(Buffers.Ibo);
            GL.DeleteBuffer(Buffers.Vbo);
            GL.DeleteVertexArray(Buffers.Vao);
        }
    }

    private BufferPage Reserve(B3 origin, int size, out int start)
    {
        foreach (var page in pages)
            if (page.Origin == origin && page.TryReserve(size, out start)) return page;
        var added = new BufferPage(origin, Math.Max(32768, size));
        pages.Add(added);
        added.TryReserve(size, out start);
        return added;
    }

    private void TrimPages()
    {
        for (int i = pages.Count - 1; i >= 0; i--)
            if (pages[i].Empty) { pages[i].Delete(); pages.RemoveAt(i); }
    }

    private readonly record struct DrawRange(Mesh Mesh, int Index, int Band, double Depth)
    {
        internal Batch Batch => Mesh.Batches[Index];
    }
    private readonly List<DrawRange> opaqueDraws = [];
    private int[] counts = [];
    private IntPtr[] offsets = [];

    private void QueueZone(Mesh mesh, RenderCamera camera, bool useOcclusion)
    {
        foreach (var range in mesh.Ranges)
        {
            var box = range.Bounds;
            if (mesh.Ranges.Length > 1 && ((!DisableFrustumForTest && !camera.Sees(box)) ||
                (useOcclusion && occlusion.Covers(box)))) continue;

            double depth = DisableDepthOrderForTest ? 0 :
                camera.Forward.Dot(box.Center - camera.Eye) - camera.Forward.BoxRadius(box.Extent);
            // Give nearby occluders priority, while distant zones can batch across the map.
            int band = depth < 1024 ? 0 : depth < 4096 ? 1 : 2;
            for (int i = range.First; i < range.First + range.Count; i++)
            {
                var batch = mesh.Batches[i];
                if (batch.Style.Transparent) transparent.Add((mesh, batch));
                else opaqueDraws.Add(new(mesh, i, band, depth));
            }
        }
    }

    private void DrawOpaque(Project3DPane.GpuFrameData frame)
    {
        // Static opaque brush faces differ only by texture. Preview, overlays and
        // translucent geometry retain their own draw order and depth state.
        opaqueDraws.Sort(static (a, b) =>
        {
            int order = a.Band.CompareTo(b.Band);
            if (order == 0) order = a.Mesh.Vao.CompareTo(b.Mesh.Vao);
            if (order == 0) order = a.Batch.Style.Texture.CompareTo(b.Batch.Style.Texture);
            if (order == 0) order = a.Depth.CompareTo(b.Depth);
            return order != 0 ? order : a.Batch.Offset.CompareTo(b.Batch.Offset);
        });
        if (counts.Length < opaqueDraws.Count)
        {
            counts = new int[Math.Max(opaqueDraws.Count, Math.Max(32, counts.Length * 2))];
            offsets = GC.AllocateArray<IntPtr>(counts.Length, pinned: true);
        }
        for (int i = 0; i < opaqueDraws.Count;)
        {
            var first = opaqueDraws[i];
            BindBatch(first.Mesh, first.Batch.Style, frame);
            int n = 0, end = -1;
            while (i < opaqueDraws.Count)
            {
                var draw = opaqueDraws[i];
                var batch = draw.Batch;
                if (draw.Band != first.Band || draw.Mesh.Vao != first.Mesh.Vao || batch.Style != first.Batch.Style) break;
                if (end == batch.Offset) counts[n-1] += batch.Count;
                else
                {
                    offsets[n] = (IntPtr)(batch.Offset * sizeof(uint));
                    counts[n++] = batch.Count;
                }
                end = batch.Offset + batch.Count;
                triangles += batch.Count / 3;
                i++;
            }
            if (n == 1) GL.DrawElements(PrimitiveType.Triangles, counts[0], DrawElementsType.UnsignedInt, offsets[0]);
            else GL.MultiDrawElements(PrimitiveType.Triangles, counts, DrawElementsType.UnsignedInt, offsets, n);
            drawCalls++;
        }
    }
}
