// Coat — Epicteta Lupercal
namespace Coat;

internal static class ModelBrushes
{
    private const int MaxBrushes = 256;
    private const string Color = "#B8BDC5";
    private const double Epsilon = BrushGeometry.Epsilon;
    private readonly record struct Triangle(B3 A, B3 B, B3 C)
    {
        internal B3 Cross => (B - A).Cross(C - A);
    }

    internal static List<SolidBrush> Convert(ModelMesh mesh, out bool approximate)
    {
        approximate = false;
        var triangles = new List<Triangle>(mesh.Indices.Length / 3);
        // The importer has already counted all faces against the triangle limit and
        // welded position indices. Ignore duplicate geometry, including opposite copies.
        var unique = new HashSet<(int, int, int)>();
        for (int i = 0; i + 2 < mesh.Indices.Length; i += 3)
        {
            int a = mesh.Indices[i], b = mesh.Indices[i + 1], c = mesh.Indices[i + 2];
            if (a > b) (a, b) = (b, a);
            if (b > c) (b, c) = (c, b);
            if (a > b) (a, b) = (b, a);
            if (!unique.Add((a, b, c))) continue;
            var face = new Triangle(mesh.Vertices[a], mesh.Vertices[b], mesh.Vertices[c]);
            if (!face.A.Finite || !face.B.Finite || !face.C.Finite) return [];
            if (face.Cross.Length > 1e-10) triangles.Add(face);
        }
        if (triangles.Count == 0) return [];
        if (ConvertClosed(triangles, out approximate) is { Count: > 0 } brushes) return brushes;
        approximate = true;
        if (ExtrudeSheet(triangles) is { } sheet && ConvertClosed(sheet, out _) is { Count: > 0 } parts)
            return parts;
        return Voxelize(triangles);
    }

    // Close an open planar mesh with one unit of thickness. Only boundary edges get
    // walls. The same partitioner can then preserve concave outlines and through-holes.
    private static List<Triangle>? ExtrudeSheet(List<Triangle> triangles)
    {
        if (triangles.Count > 512) return null;
        var plane = triangles.MaxBy(t => t.Cross.Length);
        var normal = plane.Cross.Unit;
        if (normal.Z < 0) normal *= -1;
        var offset = new B3(-normal.X / 2, -normal.Y / 2, 0);
        var edges = new Dictionary<(B3, B3), int>();
        void Edge(B3 a, B3 b)
        {
            var key = edges.ContainsKey((b, a)) ? (b, a) : (a, b);
            edges[key] = edges.GetValueOrDefault(key) + 1;
        }
        var shell = new List<Triangle>();
        foreach (var face in triangles)
        {
            var a = face.A + offset;
            var b = face.B + offset;
            var c = face.C + offset;
            if (Math.Abs(normal.Dot(face.A - plane.A)) > Epsilon ||
                Math.Abs(normal.Dot(face.B - plane.A)) > Epsilon ||
                Math.Abs(normal.Dot(face.C - plane.A)) > Epsilon) return null;
            shell.Add(new(a, b, c));
            shell.Add(new(c + normal, b + normal, a + normal));
            Edge(a, b); Edge(b, c); Edge(c, a);
        }
        foreach (var ((a, b), count) in edges)
        {
            if (count > 2) return null;
            if (count == 2) continue;
            shell.Add(new(a, b, b + normal));
            shell.Add(new(a, b + normal, a + normal));
        }
        return shell;
    }

    // OBJ/FBX can duplicate positions at UV seams. Join by geometric edges, not vertex indices.
    // Separate connected components keep a row of unrelated convex props cheap to process.
    private static List<SolidBrush>? ConvertClosed(List<Triangle> triangles, out bool approximate)
    {
        approximate = false;
        var parents = Enumerable.Range(0, triangles.Count).ToArray();
        int Root(int i)
        {
            while (parents[i] != i)
            {
                parents[i] = parents[parents[i]];
                i = parents[i];
            }
            return i;
        }
        var edges = new Dictionary<(B3, B3), int>();
        bool Join(B3 a, B3 b, int index)
        {
            if (!edges.TryGetValue((a, b), out int other) && !edges.TryGetValue((b, a), out other))
            {
                edges.Add((a, b), index);
                return true;
            }
            if (other < 0) return false;
            edges[(a, b)] = edges[(b, a)] = -1;
            parents[Root(index)] = Root(other);
            return true;
        }
        for (int i = 0; i < triangles.Count; i++)
        {
            var (a, b, c) = triangles[i];
            if (!Join(a, b, i) || !Join(b, c, i) || !Join(c, a, i)) return null;
        }
        if (edges.Values.Any(v => v >= 0)) return null;

        var result = new List<SolidBrush>();
        var occupied = new List<BrushCutter>();
        foreach (var component in Enumerable.Range(0, triangles.Count).GroupBy(Root))
        {
            var faces = component.Select(i => triangles[i]).ToList();
            var points = faces.SelectMany(t => new[] { t.A, t.B, t.C }).Distinct().ToList();
            List<SolidBrush>? pieces;
            if (points.Count > 256)
            {
                if (SimplifyConvex(faces, points) is not { } simplified) return null;
                pieces = [simplified];
                approximate = true;
            }
            else pieces = Partition(faces, points);
            if (pieces is not { Count: > 0 }) return null;
            // Overlapping imported parts are a union. Retain the common volume only once.
            foreach (var cutter in occupied)
            {
                for (int i = pieces.Count - 1; i >= 0; i--)
                {
                    List<SolidBrush>? fragments;
                    try { fragments = cutter.Subtract(pieces[i]); }
                    catch (System.IO.InvalidDataException) { return null; }
                    if (fragments == null) continue;
                    pieces.RemoveAt(i);
                    pieces.AddRange(fragments);
                    if (pieces.Count > MaxBrushes) return null;
                }
            }
            if (result.Count + pieces.Count > MaxBrushes) return null;
            result.AddRange(pieces);
            occupied.AddRange(pieces.Select(p => new BrushCutter(p)));
        }
        return result;
    }

    // On a closed connected shell, check the dihedral at every edge before reducing
    // detail. A concave joint must never disappear into the simplified convex hull.
    private static SolidBrush? SimplifyConvex(List<Triangle> faces, List<B3> points)
    {
        var center = BrushGeometry.Center(points);
        var opposite = new Dictionary<(B3, B3), B3>();
        bool CheckEdge(B3 a, B3 b, B3 c, B3 normal)
        {
            if (opposite.Remove((b, a), out var neighbor)) return normal.Dot(neighbor - a) <= Epsilon;
            return opposite.TryAdd((a, b), c);
        }
        foreach (var face in faces)
        {
            var (a, b, c) = face;
            var n = face.Cross.Unit;
            if (n.Dot(center - a) > 0) { (b, c) = (c, b); n *= -1; }
            if (!CheckEdge(a, b, c, n) || !CheckEdge(b, c, a, n) || !CheckEdge(c, a, b, n)) return null;
        }
        if (opposite.Count != 0) return null;

        // The 98 directions on a 5x5x5 cube boundary include all six axial extrema.
        // The sampled hull stays inside the original shell at every resolution.
        var support = new HashSet<B3>();
        for (int x = -2; x <= 2; x++)
        for (int y = -2; y <= 2; y++)
        for (int z = -2; z <= 2; z++)
        {
            if (Math.Abs(x) < 2 && Math.Abs(y) < 2 && Math.Abs(z) < 2) continue;
            var direction = new B3(x, y, z);
            support.Add(points.MaxBy(p => p.Dot(direction)));
        }
        return BrushGeometry.Hull(support, 0, Color);
    }

    // A convex hull is already the desired brush if all triangles lie on supporting planes.
    // Each remaining face plane cuts it into disjoint convex cells. A cell cannot straddle a
    // surface after all cuts, so a single inside test per cell suffices.
    private static List<SolidBrush>? Partition(List<Triangle> faces, List<B3> points)
    {
        if (BrushGeometry.Hull(points, 0, Color) is not { } hull) return null;
        var planes = new List<(B3 Origin, B3 Normal)>();
        foreach (var face in faces)
        {
            var n = face.Cross.Unit;
            if (!points.Any(p => n.Dot(p - face.A) > Epsilon) ||
                !points.Any(p => n.Dot(p - face.A) < -Epsilon)) continue;
            if (planes.Any(plane => Math.Abs(plane.Normal.Dot(face.A - plane.Origin)) <= Epsilon &&
                Math.Abs(plane.Normal.Dot(face.B - plane.Origin)) <= Epsilon &&
                Math.Abs(plane.Normal.Dot(face.C - plane.Origin)) <= Epsilon)) continue;
            planes.Add((face.A, n));
            if (planes.Count > 24) return null;
        }
        var cells = new List<SolidBrush> { hull };
        if (planes.Count == 0) return cells;
        var splits = new Stack<(SolidBrush Parent, SolidBrush Back, SolidBrush Front)>();
        foreach (var (origin, normal) in planes)
        {
            for (int i = cells.Count - 1; i >= 0; i--)
            {
                var (back, front) = BrushGeometry.Clip(cells[i], origin, normal);
                if (back == null && front == null) return null;
                if (back == null || front == null) continue;
                splits.Push((cells[i], back, front));
                cells[i] = back;
                cells.Add(front);
                if (cells.Count > 96) return null;
            }
        }
        for (int i = cells.Count - 1; i >= 0; i--)
        {
            bool? inside = Inside(BrushGeometry.Center(cells[i].Corners), faces);
            if (inside == null) return null;
            if (!inside.Value) cells.RemoveAt(i);
        }
        // Undo cuts whose two children were both retained. Their union is the original
        // convex parent, so this cannot bridge a notch or fill a through-hole.
        foreach (var (parent, back, front) in splits)
        {
            int index = cells.IndexOf(back);
            if (index < 0 || !cells.Contains(front)) continue;
            cells[index] = parent;
            cells.Remove(front);
        }
        return cells;
    }

    // Parity is independent of the source winding. Retry rays that hit a shared edge.
    private static bool? Inside(B3 point, List<Triangle> faces)
    {
        for (int attempt = 1; attempt <= 4; attempt++)
        {
            var direction = new B3(1, .317 * attempt, .127 * attempt * attempt);
            int crossings = 0;
            bool ambiguous = false;
            foreach (var (a, b, c) in faces)
            {
                var edge = b - a;
                var normal = direction.Cross(c - a);
                double det = edge.Dot(normal);
                if (Math.Abs(det) < 1e-12) continue;
                var offset = point - a;
                var q = offset.Cross(edge);
                double u = offset.Dot(normal) / det, v = direction.Dot(q) / det;
                if ((c - a).Dot(q) / det <= 0) continue;
                double barycentric = Math.Min(Math.Min(u, v), 1 - u - v);
                if (barycentric < -1e-9) continue;
                if (barycentric < 1e-9) { ambiguous = true; break; }
                crossings++;
            }
            if (!ambiguous) return crossings % 2 != 0;
        }
        return null;
    }

    // Thin or open meshes and high-poly models need a bounded solid approximation.
    // Rasterize the shell conservatively, then fill sealed regions and merge adjacent cells.
    private static List<SolidBrush> Voxelize(List<Triangle> triangles)
    {
        var points = triangles.SelectMany(f => new[] { f.A, f.B, f.C }).ToArray();
        B3 low = new(points.Min(p => p.X), points.Min(p => p.Y), points.Min(p => p.Z));
        B3 high = new(points.Max(p => p.X), points.Max(p => p.Y), points.Max(p => p.Z));
        var size = high - low;
        // Give a planar sheet one map unit of thickness. Preserve the floor anchor at Z=0.
        var span = new B3(Math.Max(1, size.X), Math.Max(1, size.Y), Math.Max(1, size.Z));
        low -= new B3((span.X - size.X) / 2, (span.Y - size.Y) / 2, 0);
        foreach (int resolution in new[] { 24, 16, 12, 8, 6 })
        {
            double step = Math.Max(span.X, Math.Max(span.Y, span.Z)) / resolution;
            int Cells(double extent) => Math.Clamp((int)Math.Ceiling(extent / step), 1, resolution);
            int nx = Cells(span.X), ny = Cells(span.Y), nz = Cells(span.Z);
            var cells = new bool[nx, ny, nz];
            B3 Local(B3 p) => new((p.X - low.X) * nx / span.X, (p.Y - low.Y) * ny / span.Y, (p.Z - low.Z) * nz / span.Z);
            foreach (var face in triangles)
                Rasterize(cells, Local(face.A), Local(face.B), Local(face.C));
            FillInterior(cells);
            var boxes = MergeCells(cells);
            if (boxes.Count > MaxBrushes) continue;
            B3 World(B3 p) => low + new B3(p.X * span.X / nx, p.Y * span.Y / ny, p.Z * span.Z / nz);
            var result = new List<SolidBrush>(boxes.Count);
            foreach (var (start, end) in boxes)
            {
                var a = World(start);
                var b = World(end);
                var prism = new MapBrush(0, a.Z, b.Z, [a.XY, new(b.X, a.Y), b.XY, new(a.X, b.Y)], Color: Color);
                result.Add(BrushGeometry.Prism(prism, Guid.NewGuid().ToString("N")));
            }
            return result;
        }
        return [];
    }

    // Clip a triangle to successive X and Y slabs. Its intersection with one XY column
    // is convex, hence all voxels between its lowest and highest Z touch the triangle.
    private static void Rasterize(bool[,,] cells, B3 a, B3 b, B3 c)
    {
        Span<B3> triangle = stackalloc B3[] { a, b, c };
        Span<B3> scratch = stackalloc B3[8];
        Span<B3> slab = stackalloc B3[8];
        Span<B3> column = stackalloc B3[8];
        var (x0, x1) = Range(triangle, 0, cells.GetLength(0));
        for (int x = x0; x <= x1; x++)
        {
            int n = Clip(triangle, scratch, 0, x, 1);
            int m = Clip(scratch[..n], slab, 0, x + 1, -1);
            if (m == 0) continue;
            var (y0, y1) = Range(slab[..m], 1, cells.GetLength(1));
            for (int y = y0; y <= y1; y++)
            {
                n = Clip(slab[..m], scratch, 1, y, 1);
                int count = Clip(scratch[..n], column, 1, y + 1, -1);
                if (count == 0) continue;
                var (z0, z1) = Range(column[..count], 2, cells.GetLength(2));
                for (int z = z0; z <= z1; z++) cells[x, y, z] = true;
            }
        }
    }

    private static (int First, int Last) Range(ReadOnlySpan<B3> points, int axis, int count)
    {
        double low = points[0].At(axis), high = low;
        foreach (var p in points)
        {
            low = Math.Min(low, p.At(axis));
            high = Math.Max(high, p.At(axis));
        }
        int first = Math.Clamp((int)Math.Floor(low), 0, count - 1);
        return (first, Math.Clamp((int)Math.Ceiling(high) - 1, first, count - 1));
    }

    private static int Clip(ReadOnlySpan<B3> input, Span<B3> output, int axis, int plane, int sign)
    {
        if (input.IsEmpty) return 0;
        var a = input[^1];
        int count = 0;
        foreach (var b in input)
        {
            double da = sign * (a.At(axis) - plane), db = sign * (b.At(axis) - plane);
            if (da * db < 0) output[count++] = a + (b - a) * (da / (da - db));
            if (db >= 0) output[count++] = b;
            a = b;
        }
        return count;
    }

    private static void FillInterior(bool[,,] cells)
    {
        int nx = cells.GetLength(0), ny = cells.GetLength(1), nz = cells.GetLength(2);
        var outside = new bool[nx, ny, nz];
        var queue = new Queue<(int X, int Y, int Z)>();
        void Visit(int x, int y, int z)
        {
            if (x < 0 || y < 0 || z < 0 || x >= nx || y >= ny || z >= nz || cells[x,y,z] || outside[x,y,z]) return;
            outside[x,y,z] = true;
            queue.Enqueue((x, y, z));
        }
        for (int x = 0; x < nx; x++)
        for (int y = 0; y < ny; y++)
        for (int z = 0; z < nz; z++)
            if (x == 0 || y == 0 || z == 0 || x == nx - 1 || y == ny - 1 || z == nz - 1) Visit(x, y, z);
        while (queue.TryDequeue(out var p))
        {
            Visit(p.X - 1, p.Y, p.Z); Visit(p.X + 1, p.Y, p.Z);
            Visit(p.X, p.Y - 1, p.Z); Visit(p.X, p.Y + 1, p.Z);
            Visit(p.X, p.Y, p.Z - 1); Visit(p.X, p.Y, p.Z + 1);
        }
        for (int x = 0; x < nx; x++)
        for (int y = 0; y < ny; y++)
        for (int z = 0; z < nz; z++)
            cells[x,y,z] = !outside[x,y,z];
    }

    private static List<(B3 Start, B3 End)> MergeCells(bool[,,] cells)
    {
        var boxes = new List<(B3 Start, B3 End)>();
        int nx = cells.GetLength(0), ny = cells.GetLength(1), nz = cells.GetLength(2);
        for (int z = 0; z < nz; z++)
        for (int y = 0; y < ny; y++)
        for (int x = 0; x < nx; x++)
        {
            if (!cells[x,y,z]) continue;
            int endX = x + 1, endY = y + 1, endZ = z + 1;
            bool Filled(int fromY, int toY, int layer)
            {
                for (int j = fromY; j < toY; j++)
                for (int i = x; i < endX; i++)
                    if (!cells[i,j,layer]) return false;
                return true;
            }
            while (endX < nx && cells[endX,y,z]) endX++;
            while (endY < ny && Filled(endY, endY + 1, z)) endY++;
            while (endZ < nz && Filled(y, endY, endZ)) endZ++;
            boxes.Add((new(x, y, z), new(endX, endY, endZ)));
            if (boxes.Count > MaxBrushes) return boxes;
            for (int k = z; k < endZ; k++)
            for (int j = y; j < endY; j++)
            for (int i = x; i < endX; i++)
                cells[i,j,k] = false;
        }
        return boxes;
    }
}
