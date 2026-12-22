// Coat — Epicteta Lupercal
namespace Coat;

internal sealed class ProjectOcclusion
{
    // Bound the work on an open map as well as in a closed corridor.
    private const int MaxOccluders = 24;
    private const double Margin = .025;
    private readonly List<Occluder> occluders = new(MaxOccluders);
    private RenderCamera camera;

    internal sealed record Face(IReadOnlyList<B3> Points, B3 Normal, B3 Center, RenderBounds Bounds, double Area)
    {
        internal static Face From(BrushSide side, B3 normal, B3 center)
        {
            double area = 0;
            B3 origin = side.Points[0];
            for (int i = 1; i + 1 < side.Points.Count; i++)
                area += (side.Points[i] - origin).Cross(side.Points[i + 1] - origin).Dot(normal) * .5;
            return new(side.Points, normal, center, RenderBounds.Of(side.Points), area);
        }
    }

    private readonly record struct Plane(B3 Normal, double Offset)
    {
        internal static Plane Through(B3 normal, B3 point) => new(normal, -normal.Dot(point));
        internal double At(B3 point) => Normal.Dot(point) + Offset;
        internal double Radius(B3 extent) => Normal.BoxRadius(extent);
    }

    private sealed record Occluder(Plane Back, Plane[] Edges, double Score);

    internal void Begin(RenderCamera view)
    {
        camera = view;
        occluders.Clear();
    }

    internal bool Covers(RenderBounds bounds)
    {
        var center = bounds.Center - camera.Eye;
        var extent = bounds.Extent;
        // Keep a gap both at the silhouette and along depth. Touching or coplanar faces must still draw.
        double margin = Margin + Math.Max(0, camera.Forward.Dot(center) + camera.Forward.BoxRadius(extent)) * .00005;
        foreach (var wall in occluders)
        {
            if (wall.Back.At(center) - wall.Back.Radius(extent) <= margin) continue;
            bool inside = true;
            foreach (var edge in wall.Edges)
            {
                if (edge.At(center) - edge.Radius(extent) > margin) continue;
                inside = false;
                break;
            }
            if (inside) return true;
        }
        return false;
    }

    internal void Add(Face[] faces)
    {
        foreach (var face in faces)
        {
            var center = face.Center - camera.Eye;
            var toEye = camera.Orthographic ? camera.Forward * -1 : center * -1;
            double facing = face.Normal.Dot(toEye);
            if (facing <= Margin) continue;
            double depth = camera.Forward.Dot(center);
            var extent = face.Bounds.Extent;
            double depthRadius = camera.Forward.BoxRadius(extent);
            // Only use fully unclipped faces as occluders.
            if (depth - depthRadius <= camera.Near + Margin || depth + depthRadius >= camera.Far - Margin) continue;
            double score = camera.Orthographic ? face.Area * facing / (camera.HalfWidth * camera.HalfHeight)
                : face.Area * facing / (depth * depth * depth * camera.HalfWidth * camera.HalfHeight);
            if (score < .025) continue;
            int index = occluders.Count;
            while (index > 0 && occluders[index - 1].Score < score) index--;
            if (index == MaxOccluders || !camera.Sees(face.Bounds)) continue;

            var edges = new Plane[face.Points.Count];
            bool valid = true;
            for (int i = 0; i < edges.Length; i++)
            {
                var a = face.Points[i] - camera.Eye;
                var b = face.Points[(i + 1) % edges.Length] - camera.Eye;
                var n = (camera.Orthographic ? (b - a).Cross(camera.Forward) : a.Cross(b)).Unit;
                double middle = n.Dot(center - a);
                if (Math.Abs(middle) <= Margin) { valid = false; break; }
                edges[i] = Plane.Through(middle > 0 ? n : n * -1, a);
            }
            if (!valid) continue;
            if (occluders.Count == MaxOccluders) occluders.RemoveAt(MaxOccluders - 1);
            occluders.Insert(index, new(Plane.Through(face.Normal * -1, center), edges, score));
        }
    }
}
