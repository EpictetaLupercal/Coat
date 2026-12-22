// Coat — Epicteta Lupercal
using System.Windows.Media.Media3D;

namespace Coat;

internal readonly record struct RenderBounds(B3 Min, B3 Max)
{
    internal static RenderBounds Of(IEnumerable<B3> points)
    {
        var min = new B3(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
        var max = new B3(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
        foreach (var p in points) { min = MinOf(min, p); max = MaxOf(max, p); }
        return new(min, max);
    }
    private static B3 MinOf(B3 a, B3 b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
    private static B3 MaxOf(B3 a, B3 b) => new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));
    internal RenderBounds Union(RenderBounds b) => new(MinOf(Min, b.Min), MaxOf(Max, b.Max));
    internal B3 Center => (Min + Max) * .5;
    internal B3 Extent => (Max - Min) * .5;
    internal Rect3D Rect => new(Min.Point, new Size3D(Max.X - Min.X, Max.Y - Min.Y, Max.Z - Min.Z));

    internal bool IntersectsRay(B3 origin, B3 direction, double near, double far)
    {
        for (int i = 0; i < 3; i++)
        {
            double o = origin.At(i), d = direction.At(i), lo = Min.At(i), hi = Max.At(i);
            if (Math.Abs(d) < 1e-12)
            {
                if (o < lo - 1e-7 || o > hi + 1e-7) return false;
                continue;
            }
            double a = (lo - o) / d, b = (hi - o) / d;
            near = Math.Max(near, Math.Min(a, b));
            far = Math.Min(far, Math.Max(a, b));
            if (near > far + 1e-7) return false;
        }
        return true;
    }
}

internal readonly record struct RenderCamera(B3 Eye, B3 Forward, B3 Right, B3 Up,
    double Near, double Far, double HalfWidth, double HalfHeight, bool Orthographic)
{
    internal bool Sees(RenderBounds bounds)
    {
        var extent = bounds.Extent;
        var center = bounds.Center - Eye;
        bool Outside(B3 inward, double offset) => inward.Dot(center) + offset +
            inward.BoxRadius(extent) < -1e-6;
        if (Outside(Forward, -Near) || Outside(Forward * -1, Far)) return false;
        return Orthographic
            ? !(Outside(Right, HalfWidth) || Outside(Right * -1, HalfWidth) ||
                Outside(Up, HalfHeight) || Outside(Up * -1, HalfHeight))
            : !(Outside(Forward * HalfWidth + Right, 0) || Outside(Forward * HalfWidth - Right, 0) ||
                Outside(Forward * HalfHeight + Up, 0) || Outside(Forward * HalfHeight - Up, 0));
    }
}

internal sealed class ProjectRenderScene
{
    internal readonly record struct Cell(int X, int Y, int Z)
    {
        internal static Cell At(B3 p) => new((int)Math.Floor(p.X / 1024), (int)Math.Floor(p.Y / 1024), (int)Math.Floor(p.Z / 1024));
    }
    internal sealed record Entry(SolidBrush Brush, RenderBounds Bounds, B3[] Normals);
    internal sealed record Zone(RenderBounds Bounds, Entry[] Entries);

    private Dictionary<string, Entry> entries = new(StringComparer.Ordinal);
    internal Dictionary<Cell, Zone> Zones { get; private set; } = new();
    internal Entry? Find(string id) => entries.GetValueOrDefault(id);
    internal RenderBounds? Bounds { get; private set; }

    internal void Update(IEnumerable<SolidBrush> brushes)
    {
        var nextEntries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        var nextZones = new Dictionary<Cell, List<Entry>>();
        foreach (var brush in brushes)
        {
            if (!entries.TryGetValue(brush.Id, out var entry) || !SameBrush(brush, entry.Brush))
                entry = new(brush, RenderBounds.Of(brush.Sides.SelectMany(s => s.Points)), brush.Sides.Select(s => s.Normal).ToArray());
            nextEntries.Add(brush.Id, entry);
            var cell = Cell.At(entry.Bounds.Center);
            if (!nextZones.TryGetValue(cell, out var list)) nextZones.Add(cell, list = []);
            list.Add(entry);
        }
        entries = nextEntries;
        var zones = new Dictionary<Cell, Zone>();
        Bounds = null;
        foreach (var (cell, list) in nextZones)
        {
            if (!Zones.TryGetValue(cell, out var zone) ||
                list.Count != zone.Entries.Length || !list.Zip(zone.Entries).All(p => ReferenceEquals(p.First, p.Second)))
            {
                var bounds = list[0].Bounds;
                foreach (var entry in list) bounds = bounds.Union(entry.Bounds);
                zone = new(bounds, list.ToArray());
            }
            zones.Add(cell, zone);
            Bounds = Bounds is { } previous ? previous.Union(zone.Bounds) : zone.Bounds;
        }
        Zones = zones;
    }

    private static bool SameBrush(SolidBrush a, SolidBrush b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a.Level != b.Level || a.Color != b.Color || a.Sides.Count != b.Sides.Count) return false;
        for (int i = 0; i < a.Sides.Count; i++)
        {
            var x = a.Sides[i]; var y = b.Sides[i];
            if (x.Id != y.Id || x.UV != y.UV || !x.Points.SequenceEqual(y.Points)) return false;
        }
        return true;
    }
}
