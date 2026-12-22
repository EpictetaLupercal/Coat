// Coat — Epicteta Lupercal
using System.IO;
using System.Text.Json.Serialization;
using System.Windows.Media.Media3D;

namespace Coat;

public readonly record struct B3(double X, double Y, double Z)
{
    public static B3 operator +(B3 a, B3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static B3 operator -(B3 a, B3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static B3 operator *(B3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    internal double Dot(B3 b) => X * b.X + Y * b.Y + Z * b.Z;
    internal double BoxRadius(B3 extent) => Math.Abs(X) * extent.X + Math.Abs(Y) * extent.Y + Math.Abs(Z) * extent.Z;
    internal B3 Cross(B3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
    internal double Length => Math.Sqrt(Dot(this));
    internal B3 Unit => Length > 1e-12 ? this * (1 / Length) : default;
    internal double At(int axis) => axis == 0 ? X : axis == 1 ? Y : Z;
    internal static B3 Axis(int axis) => axis == 0 ? new(1, 0, 0) : axis == 1 ? new(0, 1, 0) : new(0, 0, 1);
    internal int Major => Math.Abs(X) >= Math.Abs(Y) && Math.Abs(X) >= Math.Abs(Z) ? 0 : Math.Abs(Y) >= Math.Abs(Z) ? 1 : 2;
    internal V2 XY => new(X, Y);
    internal Point3D Point => new(X, Y, Z);
    internal static B3 From(Point3D p) => new(p.X, p.Y, p.Z);
    internal bool Finite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z);
    internal B3 Snap(double step) => new(Math.Round(X / step) * step, Math.Round(Y / step) * step, Math.Round(Z / step) * step);
    // Round in the two dominant grid coordinates, then solve for the coordinate on the plane.
    internal B3 SnapOn(B3 origin, B3 normal, double step)
    {
        var p = Snap(step); var axis = normal.Major;
        return p + Axis(axis) * (normal.Dot(origin - p) / normal.At(axis));
    }
}

public sealed record FaceUV
{
    public string Material { get; init; } = "__TB_empty";
    public B3 U { get; init; } = new(1, 0, 0);
    public B3 V { get; init; } = new(0, -1, 0);
    public double OffsetU { get; init; }
    public double OffsetV { get; init; }
    public double ScaleU { get; init; } = 1;
    public double ScaleV { get; init; } = 1;
    public double Rotation { get; init; }
    public B3 Pivot { get; init; }
    internal V2 Map(B3 point) => new(U.Dot(point) / ScaleU + OffsetU, V.Dot(point) / ScaleV + OffsetV);
    internal static FaceUV Default(B3 n, B3 pivot)
    {
        var u = n.Major == 2 ? (B3.Axis(0) - n * n.X).Unit : B3.Axis(2).Cross(n).Unit;
        return new() { U = u, V = u.Cross(n).Unit, Pivot = pivot };
    }
    internal FaceUV Anchor(B3 position, V2 uv)
        => this with { OffsetU = uv.X - U.Dot(position) / ScaleU, OffsetV = uv.Y - V.Dot(position) / ScaleV };
    internal FaceUV Turn(double degrees, B3 n)
    {
        double a = (degrees - Rotation) * Math.PI / 180;
        B3 Rotate(B3 v) => v * Math.Cos(a) + n.Cross(v) * Math.Sin(a) + n * (n.Dot(v) * (1 - Math.Cos(a)));
        return (this with { U = Rotate(U), V = Rotate(V), Rotation = degrees }).Anchor(Pivot, Map(Pivot));
    }
    internal static bool SafeName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 256 &&
        name.All(c => c == ' ' || (!char.IsWhiteSpace(c) && !char.IsControl(c) && !"{}[]()\u0022\\".Contains(c))) &&
        !name.StartsWith("//", StringComparison.Ordinal);
    internal bool Valid => SafeName(Material) && U.Finite && V.Finite && Pivot.Finite && U.Cross(V).Length > 1e-10 &&
        double.IsFinite(OffsetU) && double.IsFinite(OffsetV) && double.IsFinite(Rotation) &&
        double.IsFinite(ScaleU) && double.IsFinite(ScaleV) && Math.Abs(ScaleU) > 1e-9 && Math.Abs(ScaleV) > 1e-9;
}

public sealed record BrushSide(string Id, List<B3> Points, FaceUV UV)
{
    public int ContentFlags {get; init;}
    public int SurfaceFlags {get; init;}
    public int SurfaceValue {get; init;}
    internal B3 Normal => (Points[1] - Points[0]).Cross(Points[2] - Points[0]).Unit;
    internal B3 Center => BrushGeometry.Center(Points);
}
public sealed record SolidBrush(string Id, int Level, string Color, List<BrushSide> Sides)
{
    internal IEnumerable<B3> Corners => Sides.SelectMany(f => f.Points).Distinct();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ArchId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ArchDefinition? Arch { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int ArchIndex { get; init; }
    [JsonIgnore] internal HashSet<string> Sources { get; init; } = new();
}
public partial class Plan
{
    public List<SolidBrush> Brushes { get; set; } = new();
    public System.Collections.Immutable.ImmutableDictionary<string, string> MaterialImages { get; set; } =
        System.Collections.Immutable.ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.OrdinalIgnoreCase);
    internal void ValidateBrushes()
    {
        if (Brushes == null || MaterialImages == null || Brushes.Any(b => b == null || !Levels.Contains(b.Level) ||
            !ColorMath.TryHex(b.Color, out _) || !BrushGeometry.Valid(b)) ||
            Brushes.Select(b => b.Id).Distinct().Count() != Brushes.Count ||
            !ValidArches() || MaterialImages.Any(p => !FaceUV.SafeName(p.Key) || string.IsNullOrEmpty(p.Value)))
            throw new InvalidDataException(L.T("Brush 3D ou matériau invalide."));
    }
}

internal static class BrushGeometry
{
    internal const double Epsilon = 1e-6;
    internal static B3 Center(IEnumerable<B3> points)
    {
        B3 sum = default; int count = 0;
        foreach (var p in points) { sum += p; count++; }
        return count == 0 ? default : sum * (1.0 / count);
    }
    internal static BrushSide Side(List<B3> points, string? id = null, FaceUV? uv = null)
    {
        var n = (points[1] - points[0]).Cross(points[2] - points[0]).Unit;
        return new(id ?? Guid.NewGuid().ToString("N"), points, uv ?? FaceUV.Default(n, Center(points)));
    }
    internal static bool Valid(SolidBrush b)
    {
        if (string.IsNullOrEmpty(b.Id) || b.Sides is not { Count: >= 4 } ||
            b.Sides.Any(s => s == null || string.IsNullOrEmpty(s.Id) || s.Points is not { Count: >= 3 } ||
                s.UV?.Valid != true || s.Points.Any(p => !p.Finite || Math.Max(Math.Max(Math.Abs(p.X), Math.Abs(p.Y)), Math.Abs(p.Z)) > 1e8)) ||
            b.Sides.Select(s => s.Id).Distinct().Count() != b.Sides.Count) return false;
        var points = b.Corners.ToList(); var center = Center(points);
        var edges = new HashSet<(B3, B3)>();
        foreach (var s in b.Sides)
        {
            var n = s.Normal; var a = s.Points[0];
            if (n.Length < .9 || n.Dot(center - a) >= -Epsilon || points.Any(p => n.Dot(p - a) > Epsilon) ||
                s.Points.Any(p => Math.Abs(n.Dot(p - a)) > Epsilon)) return false;
            for (int i = 0; i < s.Points.Count; i++)
            {
                var p = s.Points[i]; var q = s.Points[(i + 1) % s.Points.Count]; var r = s.Points[(i + 2) % s.Points.Count];
                if ((q - p).Cross(r - q).Dot(n) <= 0 || !edges.Add((p, q))) return false;
            }
        }
        return edges.All(e => edges.Contains((e.Item2, e.Item1)));
    }
    // Monotone chain in the dominant projection. Removes coplanar interior points and collinear edges.
    internal static List<B3> Ring(IEnumerable<B3> input, B3 normal)
    {
        int a = (normal.Major + 1) % 3, b = (a + 1) % 3;
        var points = input.Distinct().OrderBy(p => p.At(a)).ThenBy(p => p.At(b)).ToList();
        List<B3> Chain(IEnumerable<B3> sequence)
        {
            var chain = new List<B3>();
            foreach (var p in sequence)
            {
                while (chain.Count >= 2 && (chain[^1] - chain[^2]).Cross(p - chain[^1]).At(normal.Major) <= Epsilon) chain.RemoveAt(chain.Count - 1);
                chain.Add(p);
            }
            return chain;
        }
        if (points.Count < 3) return [];
        var lower = Chain(points); var upper = Chain(points.AsEnumerable().Reverse());
        lower.RemoveAt(lower.Count - 1); upper.RemoveAt(upper.Count - 1); lower.AddRange(upper);
        if (normal.At(normal.Major) < 0) lower.Reverse();
        return lower;
    }
    // Incremental convex hull. Only visible triangles are replaced at each insertion.
    // The final polygons are reconstructed per supporting plane, so boxes remain six-sided.
    internal static SolidBrush? Hull(IEnumerable<B3> input, int level, string color, string? id = null,
        IEnumerable<BrushSide>? prior = null, IReadOnlyDictionary<B3, B3>? previousCorners = null)
    {
        var points = input.Distinct().ToList();
        if (points.Count < 4 || points.Any(p => !p.Finite)) return null;
        var a = points[0]; var b = points.MaxBy(p => (p - a).Length);
        var c = points.MaxBy(p => (p - a).Cross(b - a).Length); var n = (b - a).Cross(c - a).Unit;
        var d = points.MaxBy(p => Math.Abs(n.Dot(p - a)));
        if (Math.Abs(n.Dot(d - a)) < Epsilon) return null;
        var inside = (a + b + c + d) * .25;
        var triangles = new List<(B3 A, B3 B, B3 C, B3 N)>();
        void Add(B3 x, B3 y, B3 z)
        {
            var normal = (y - x).Cross(z - x).Unit;
            if (normal.Length < .9) return;
            if (normal.Dot(inside - x) > 0) triangles.Add((x, z, y, normal * (-1)));
            else triangles.Add((x, y, z, normal));
        }
        Add(a, b, c); Add(a, b, d); Add(b, c, d); Add(c, a, d);
        foreach (var p in points)
        {
            var horizon = new HashSet<(B3, B3)>();
            void Edge(B3 x, B3 y) { if (!horizon.Remove((y, x))) horizon.Add((x, y)); }
            for (int i = triangles.Count - 1; i >= 0; i--)
            {
                var t = triangles[i]; if (t.N.Dot(p - t.A) <= Epsilon) continue;
                Edge(t.A, t.B); Edge(t.B, t.C); Edge(t.C, t.A); triangles.RemoveAt(i);
            }
            foreach (var e in horizon) Add(e.Item1, e.Item2, p);
        }
        var sides = new List<BrushSide>(); var old = prior?.ToList() ?? [];
        while (triangles.Count > 0)
        {
            var t = triangles[^1];
            var group = triangles.Where(f => f.N.Dot(t.N) > 1 - 1e-10 && Math.Abs(t.N.Dot(f.A - t.A)) <= Epsilon).ToList();
            foreach (var f in group) triangles.Remove(f);
            var ring = Ring(group.SelectMany(f => new[] { f.A, f.B, f.C }), t.N);
            if (ring.Count < 3) return null;
            var match = old.Where(s => s.Points.Count >= 3).Select(s => (side: s, count: s.Points.Intersect(ring).Count()))
                .Where(x => x.count >= 2).OrderByDescending(x => x.count)
                .ThenByDescending(x => x.side.Normal.Dot(t.N)).FirstOrDefault().side;
            bool used = match != null && sides.Any(s => s.Id == match.Id);
            var side = Side(ring, used ? null : match?.Id, match?.UV) with
            { ContentFlags = match?.ContentFlags ?? 0, SurfaceFlags = match?.SurfaceFlags ?? 0, SurfaceValue = match?.SurfaceValue ?? 0 };
            if (match != null && previousCorners != null) side = side with { UV = FitCornerUvs(side, previousCorners) };
            sides.Add(side);
        }
        var result = new SolidBrush(id ?? Guid.NewGuid().ToString("N"), level, color, sides);
        return Valid(result) ? result : null;
    }
    internal static B3 Rotate(B3 p, B3 axis, double radians) =>
        p * Math.Cos(radians) + axis.Cross(p) * Math.Sin(radians) + axis * (axis.Dot(p) * (1 - Math.Cos(radians)));

    internal static SolidBrush Transform(SolidBrush brush, Func<B3,B3> map, bool lockUV)
    {
        B3 origin = map(default), x = map(B3.Axis(0)) - origin, y = map(B3.Axis(1)) - origin, z = map(B3.Axis(2)) - origin;
        double determinant = x.Dot(y.Cross(z));
        B3 Covector(B3 v) => (y.Cross(z)*v.X + z.Cross(x)*v.Y + x.Cross(y)*v.Z) * (1/determinant);
        return brush with { Arch = brush.Arch?.Transform(map), Sides = brush.Sides.Select(side => {
            var uv = side.UV; var pivot = map(uv.Pivot);
            if (lockUV) uv = (uv with { U=Covector(uv.U), V=Covector(uv.V) }).Anchor(pivot,uv.Map(uv.Pivot));
            var points=side.Points.Select(map).ToList();
            if(determinant<0) points.Reverse();
            var result = side with { Points = points, UV = uv with { Pivot = pivot } };
            return lockUV ? result : result with { UV = WorldProjection(result) };
        }).ToList() };
    }

    internal static SolidBrush? Deform(SolidBrush brush, Func<B3, B3> move, bool lockUv, (B3 Old, B3 New)? added = null)
    {
        var mapped = brush.Corners.ToDictionary(p => p, move);
        var prior = brush.Sides.Select(side => side with { Points = side.Points.Select(p => mapped[p]).ToList() });
        var points = mapped.Values.ToList();
        Dictionary<B3, B3>? previous = lockUv ? new() : null;
        if (previous != null)
            foreach (var (old, next) in mapped) previous.TryAdd(next, old);
        if (added is { } inserted)
        {
            points.Add(inserted.New);
            previous?.TryAdd(inserted.New, inserted.Old);
        }
        var result = Hull(points, brush.Level, brush.Color, brush.Id, prior, previous);
        return result == null || lockUv ? result : result with
        { Sides = result.Sides.Select(side => side with { UV = WorldProjection(side) }).ToList() };
    }

    private static FaceUV WorldProjection(BrushSide side)
    {
        var uv = side.UV;
        // A world-aligned projection can turn edge-on during an unlocked rotation.
        if (Math.Abs(uv.U.Cross(uv.V).Unit.Dot(side.Normal)) > 1e-8) return uv;
        var basis = FaceUV.Default(side.Normal, side.Center);
        return (uv with { U = basis.U, V = basis.V, Pivot = side.Center, Rotation = 0 }).Anchor(side.Center, uv.Map(side.Center));
    }

    private static FaceUV FitCornerUvs(BrushSide side, IReadOnlyDictionary<B3, B3> previous)
    {
        var uv = side.UV;
        var samples = side.Points.Where(previous.ContainsKey).Select(p => (Point: p, Pixel: uv.Map(previous[p]))).ToArray();
        if (samples.Length == 0) return WorldProjection(side);
        var normal = side.Normal;
        var pivot = uv.Pivot - normal * normal.Dot(uv.Pivot - side.Points[0]);
        if (samples.All(s => (uv.Map(s.Point) - s.Pixel).Length < 1e-8))
            return WorldProjection(side with { UV = uv with { Pivot = pivot } });

        var center = Center(samples.Select(s => s.Point));
        var mean = samples.Aggregate(default(V2), (sum, s) => sum + s.Pixel) * (1d / samples.Length);
        var tangent = (side.Points[1] - side.Points[0]).Unit;
        var bitangent = normal.Cross(tangent);
        double xx = 0, xy = 0, yy = 0;
        V2 tx = default, ty = default;
        foreach (var sample in samples)
        {
            var delta = sample.Point - center;
            double x = tangent.Dot(delta), y = bitangent.Dot(delta);
            var pixel = sample.Pixel - mean;
            xx += x * x; xy += x * y; yy += y * y;
            tx += pixel * x; ty += pixel * y;
        }
        double determinant = xx * yy - xy * xy;
        if (determinant > 1e-12 * xx * yy)
        {
            var dx = (tx * yy - ty * xy) * (1 / determinant);
            var dy = (ty * xx - tx * xy) * (1 / determinant);
            var fitted = (uv with
            {
                U = (tangent * dx.X + bitangent * dy.X) * uv.ScaleU,
                V = (tangent * dx.Y + bitangent * dy.Y) * uv.ScaleV,
                Pivot = pivot
            }).Anchor(center, mean);
            if (fitted.Valid) return fitted;
        }
        // With only one direction constrained, retain the previous projection perpendicular to it.
        var furthest = samples.MaxBy(s => (s.Point - center).Length);
        var axis = furthest.Point - center;
        double lengthSquared = axis.Dot(axis);
        if (lengthSquared > 1e-12)
        {
            var correction = (furthest.Pixel - mean) - (uv.Map(furthest.Point) - uv.Map(center));
            var adjusted = (uv with { U = uv.U + axis * (correction.X * uv.ScaleU / lengthSquared),
                V = uv.V + axis * (correction.Y * uv.ScaleV / lengthSquared), Pivot = pivot }).Anchor(center, mean);
            if (adjusted.Valid) return adjusted;
        }
        return WorldProjection(side with { UV = (uv with { Pivot = pivot }).Anchor(center, mean) });
    }

    // Move one supporting plane. Each corner follows the intersection of its two stationary neighbours.
    internal static SolidBrush? ResizeFace(SolidBrush brush, BrushSide face, double distance, bool lockUv = false)
    {
        var mapped = new Dictionary<B3,B3>();
        foreach (var p in face.Points)
        {
            var adjacent = brush.Sides.Where(s => s.Id!=face.Id && s.Points.Contains(p)).ToList();
            B3 direction=default; double best=0;
            for (int i=0;i<adjacent.Count;i++) foreach(var other in adjacent.Skip(i+1))
            {
                var line=adjacent[i].Normal.Cross(other.Normal);
                double projection=line.Dot(face.Normal);
                if (Math.Abs(projection)<=best) continue;
                best=Math.Abs(projection); direction=line*(1/projection);
            }
            if(best<1e-8) return null;
            mapped[p]=p+direction*distance;
        }
        B3 Move(B3 p) => mapped.GetValueOrDefault(p, p);
        var previous = new Dictionary<B3, B3>();
        if (lockUv)
            foreach (var corner in brush.Corners) previous.TryAdd(Move(corner), corner);
        var result = brush with { Sides = brush.Sides.Select(side =>
        {
            if (!side.Points.Any(mapped.ContainsKey)) return side;
            var changed = side with { Points = side.Points.Select(Move).ToList() };
            return changed with { UV = lockUv ? FitCornerUvs(changed, previous) : WorldProjection(changed) };
        }).ToList() };
        return Valid(result) ? result : null;
    }

    internal static SolidBrush Prism(MapBrush b, string id)
    {
        var bottom = b.Outline.Select(p => new B3(p.X, p.Y, b.Bottom)).ToList();
        var top = b.Outline.Select(p => new B3(p.X, p.Y, b.Top)).ToList();
        var uv = new FaceUV();
        var sides = new List<BrushSide> {Side(bottom.AsEnumerable().Reverse().ToList(),"bottom",uv with {Pivot=Center(bottom)}),
            Side(top,"top",uv with {Pivot=Center(top)})};
        for (int i = 0; i < top.Count; i++)
        {
            int j = (i + 1) % top.Count;
            sides.Add(Side([bottom[i], bottom[j], top[j], top[i]], "wall" + i));
        }
        return new(id, b.Level, b.Color, sides) { Sources = b.SourceFaces };
    }
    internal static (SolidBrush? Back, SolidBrush? Front) Clip(SolidBrush brush, B3 origin, B3 normal)
    {
        normal = normal.Unit;
        if (normal.Length < .9) return (null, null);
        double Dist(B3 p) => normal.Dot(p - origin);
        var corners = brush.Corners.ToList();
        if (corners.All(p => Dist(p) <= Epsilon)) return (brush, null);
        if (corners.All(p => Dist(p) >= -Epsilon)) return (null, brush);
        var intersections = new Dictionary<(B3, B3), B3>();
        var cap = new HashSet<B3>();
        var back = new List<BrushSide>(); var front = new List<BrushSide>();
        foreach (var side in brush.Sides)
        {
            var left = new List<B3>(); var right = new List<B3>();
            var points = side.Points;
            for (int i = 0; i < points.Count; i++)
            {
                var a = points[i]; var b = points[(i + 1) % points.Count]; double da = Dist(a), db = Dist(b);
                if (da <= Epsilon) left.Add(a);
                if (da >= -Epsilon) right.Add(a);
                if (Math.Abs(da) <= Epsilon) cap.Add(a);
                if (Math.Abs(da) <= Epsilon || Math.Abs(db) <= Epsilon || (da < 0) == (db < 0)) continue;
                if (!intersections.TryGetValue((b, a), out var p)) intersections[(a, b)] = p = a + (b - a) * (da / (da - db));
                left.Add(p); right.Add(p); cap.Add(p);
            }
            if (left.Count >= 3) back.Add(side with { Points = left });
            if (right.Count >= 3) front.Add(side with { Points = right });
        }
        var rim = Ring(cap, normal); if (rim.Count < 3) return (null, null);
        var cut = Side(rim); cut = cut with { UV = cut.UV with { Material = brush.Sides[0].UV.Material } };
        back.Add(cut); front.Add(Side(rim.AsEnumerable().Reverse().ToList(), uv: cut.UV));
        var l = brush with { Sides = back }; var r = brush with { Id = Guid.NewGuid().ToString("N"), Sides = front };
        return Valid(l) && Valid(r) ? (l, r) : (null, null);
    }
    internal static SolidBrush Shear(SolidBrush brush, B3 axis, B3 delta, double fixedPlane, double span, bool textureLock)
    {
        B3 Map(B3 p) => p + delta * ((axis.Dot(p) - fixedPlane) / span);
        return brush with
        {
            Arch = brush.Arch?.Transform(Map),
            Sides = brush.Sides.Select(s =>
        {
            var uv = s.UV with { Pivot = Map(s.UV.Pivot) };
            if (textureLock)
            {
                B3 Dual(B3 v) => v - axis * (v.Dot(delta) / span);
                uv = (uv with { U = Dual(uv.U), V = Dual(uv.V) }).Anchor(Map(s.Points[0]), s.UV.Map(s.Points[0]));
            }
            return s with { Points = s.Points.Select(Map).ToList(), UV = uv };
        }).ToList()
        };
    }
}
