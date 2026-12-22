// Coat — Epicteta Lupercal
using System.IO;
using System.Windows.Media.Media3D;

namespace Coat;

internal sealed partial class Project3DPane
{
    internal bool SingleBrushSelected => objects.Count == 1;

    internal void SubtractSelectedBrush()
    {
        Refresh();
        ObserveBrushSelection();
        var cutters = Objects.ToList();
        if (cutters.Count == 0 || cutters.Count > 1 && (host.Canvas.SelectedBrushes.Count != 0 ||
            host.Canvas.SelectedFaces.Count != 1 || cutters.Any(b => !b.Sources.Overlaps(host.Canvas.SelectedFaces)))) return;

        var edits = new Dictionary<string, List<SolidBrush>>();
        var volumes = cutters.Select(c => new BrushCutter(c)).ToList();
        try
        {
            foreach (var target in scene.Where(b => !objects.Contains(b.Id)))
            {
                List<SolidBrush> remaining = [target];
                foreach (var cutter in volumes)
                {
                    if (remaining.Count == 0) break;
                    for (int i = remaining.Count - 1; i >= 0; i--)
                    {
                        if (cutter.Subtract(remaining[i]) is not { } fragments) continue;
                        remaining.RemoveAt(i);
                        remaining.AddRange(fragments);
                    }
                }
                if (remaining.Count != 1 || !ReferenceEquals(remaining[0], target))
                    edits.Add(target.Id, remaining);
            }
        }
        catch (InvalidDataException ex) { host.Notify(ex.Message); return; }

        if (edits.Count == 0) { host.Notify(L.T("La découpe ne recoupe aucun volume.")); return; }
        foreach (var cutter in cutters) edits.Add(cutter.Id, []);
        ApplyEdits(edits);
    }
}

internal sealed class BrushCutter
{
    private readonly Rect3D bounds;
    private readonly (B3 Origin, B3 Normal)[] planes;

    internal BrushCutter(SolidBrush cutter)
    {
        bounds = Bounds(cutter);
        planes = cutter.Sides.Select(side => (side.Points[0], side.Normal)).ToArray();
    }

    private static Rect3D Bounds(SolidBrush brush)
    {
        var box = Rect3D.Empty;
        foreach (var p in brush.Corners) box.Union(p.Point);
        return box;
    }

    // Only the inside fragment can still meet the remaining half-spaces. If it
    // disappears, the original brushes had no shared volume; discard trial splits.
    // null = untouched; an empty list = completely consumed.
    internal List<SolidBrush>? Subtract(SolidBrush target)
    {
        var overlap = Rect3D.Intersect(bounds, Bounds(target));
        if (overlap.IsEmpty || Math.Min(overlap.SizeX, Math.Min(overlap.SizeY, overlap.SizeZ)) <= BrushGeometry.Epsilon)
            return null;
        var inside = target;
        var outside = new List<SolidBrush>();
        foreach (var (origin, normal) in planes)
        {
            var (back, front) = BrushGeometry.Clip(inside, origin, normal);
            if (back == null && front == null) throw new InvalidDataException(L.T("La découpe produirait un brush invalide."));
            if (back == null) return null;
            if (front != null) outside.Add(front);
            inside = back;
        }
        if (outside.Count > 0) outside[0] = outside[0] with { Id = target.Id };
        return outside;
    }
}
