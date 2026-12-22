// Coat — Epicteta Lupercal
using System.Text.Json.Serialization;

namespace Coat;

public enum ArchOrientation { XZ, YZ, XY }

public sealed record ArchDimensions(double Width = 128, double Thickness = 16, double Depth = 32,
    int Cuts = 7, ArchOrientation Orientation = ArchOrientation.XZ)
{
    internal const int MaximumCuts = 127;
    internal bool Valid => Width is >= .01 and <= 1e8 && Thickness is >= .01 and <= 1e8 &&
        Depth is >= .01 and <= 1e8 && Cuts is >= 1 and <= MaximumCuts && Enum.IsDefined(Orientation);
}

public sealed record ArchDefinition(ArchDimensions Dimensions, B3 Origin, B3 AxisX, B3 AxisY, B3 AxisZ)
{
    internal static string PartId(string id, int index) => index == 0 ? id : $"{id}/{index}";

    internal static ArchDefinition At(ArchDimensions dimensions, B3 origin) =>
        new(dimensions, origin, B3.Axis(0), B3.Axis(1), B3.Axis(2));

    internal bool Valid => Dimensions is { Valid: true } && Origin.Finite && AxisX.Finite && AxisY.Finite && AxisZ.Finite &&
        double.IsFinite(AxisX.Dot(AxisY.Cross(AxisZ))) && AxisX.Dot(AxisY.Cross(AxisZ)) != 0;

    private B3 Place(B3 point) => Origin + (Dimensions.Orientation switch
    {
        ArchOrientation.XY => AxisX * point.X + AxisY * point.Y + AxisZ * point.Z,
        ArchOrientation.YZ => AxisY * point.X + AxisZ * point.Y + AxisX * point.Z,
        _ => AxisX * point.X + AxisZ * point.Y - AxisY * point.Z
    });

    internal ArchDefinition Transform(Func<B3, B3> map)
    {
        var origin = map(Origin);
        return this with { Origin = origin, AxisX = map(Origin + AxisX) - origin,
            AxisY = map(Origin + AxisY) - origin, AxisZ = map(Origin + AxisZ) - origin };
    }

    internal List<SolidBrush> Generate(string id, int level, string color, IReadOnlyList<SolidBrush>? previous = null)
    {
        if (!Valid) return [];
        int count = Dimensions.Cuts + 1;
        double radius = Dimensions.Width / 2;
        var inner = new V2[count + 1];
        var outer = new V2[count + 1];
        for (int i = 0; i <= count; i++)
        {
            double angle = Math.PI * i / count;
            var direction = i == 0 ? new V2(1, 0) : i == count ? new V2(-1, 0) : new V2(Math.Cos(angle), Math.Sin(angle));
            inner[i] = direction * radius;
            outer[i] = direction * (radius + Dimensions.Thickness);
        }

        var parts = new List<SolidBrush>(count);
        for (int i = 0; i < count; i++)
        {
            var prism = new MapBrush(level, 0, Dimensions.Depth,
                [inner[i], outer[i], outer[i + 1], inner[i + 1]], Color: color);
            var part = BrushGeometry.Transform(BrushGeometry.Prism(prism, PartId(id, i)), Place, true);
            if (previous is { Count: > 0 })
            {
                var old = previous[Math.Min(previous.Count - 1, (int)((i + .5) * previous.Count / count))];
                part = part with { Sides = part.Sides.Select(side =>
                {
                    var prior = old.Sides.Single(s => s.Id == side.Id);
                    var uv = prior.UV;
                    var pivotOffset = uv.Pivot - prior.Center;
                    if (side.Normal.Dot(prior.Normal) < 1 - 1e-10)
                    {
                        var cross = prior.Normal.Cross(side.Normal);
                        var axis = cross.Length > 1e-8 ? cross.Unit : (prior.Points[1] - prior.Points[0]).Unit;
                        var angle = Math.Atan2(cross.Length, prior.Normal.Dot(side.Normal));
                        uv = uv with { U = BrushGeometry.Rotate(uv.U, axis, angle), V = BrushGeometry.Rotate(uv.V, axis, angle) };
                        pivotOffset = BrushGeometry.Rotate(pivotOffset, axis, angle);
                    }
                    var pivot = side.Center + pivotOffset;
                    uv = uv.Anchor(pivot, prior.UV.Map(prior.UV.Pivot)) with { Pivot = pivot };
                    return side with { UV = uv, ContentFlags = prior.ContentFlags, SurfaceFlags = prior.SurfaceFlags, SurfaceValue = prior.SurfaceValue };
                }).ToList() };
            }
            if (!BrushGeometry.Valid(part)) return [];
            parts.Add(part with { ArchId = id, ArchIndex = i, Arch = i == 0 ? this : null });
        }
        return parts;
    }
}

public partial class Plan
{
    internal SolidBrush[] ArchMembers(string id) => Brushes.Where(b => b.ArchId == id)
        .OrderBy(b => b.ArchIndex)
        .ToArray();

    internal void ExpandArchSelection(HashSet<string> selection)
    {
        var arches = Brushes.Where(b => b.ArchId != null && selection.Contains(b.Id)).Select(b => b.ArchId!).ToHashSet();
        if (arches.Count > 0) selection.UnionWith(Brushes.Where(b => b.ArchId != null && arches.Contains(b.ArchId)).Select(b => b.Id));
    }

    internal bool ValidArches() => Brushes.Where(b => b.ArchId != null || b.Arch != null).GroupBy(b => b.ArchId).All(group =>
        group.Key is { Length: > 0 } id && group.FirstOrDefault(b => b.Id == id)?.Arch is { Valid: true } definition &&
        group.Count() == definition.Dimensions.Cuts + 1 && group.Count(b => b.Arch != null) == 1 &&
        group.Any(b => b.Id == id && b.ArchIndex == 0) &&
        group.Select(b => b.ArchIndex).Order().SequenceEqual(Enumerable.Range(0, group.Count())) &&
        group.Select(b => b.Level).Distinct().Count() == 1);

    internal bool PreservesArches(IReadOnlyDictionary<string, List<SolidBrush>> edit)
    {
        var affected = Brushes.Where(b => b.ArchId != null && edit.ContainsKey(b.Id)).Select(b => b.ArchId!).Distinct();
        foreach (var id in affected)
        {
            var members = ArchMembers(id);
            if (members.All(b => edit.TryGetValue(b.Id, out var parts) && parts.Count == 0)) continue;
            bool FullTransform = members.All(b => edit.TryGetValue(b.Id, out var parts) &&
                parts is [{ } changed] && changed.Id == b.Id && changed.ArchId == id);
            if (FullTransform && edit[id][0].Arch is { Valid: true } definition && definition != members[0].Arch) continue;
            if (members.Any(b => edit.TryGetValue(b.Id, out var parts) && (parts.Count != 1 || parts[0].Id != b.Id ||
                parts[0].ArchId != id || !b.Sides.SelectMany(s => s.Points).SequenceEqual(parts[0].Sides.SelectMany(s => s.Points)))))
                return false;
        }
        return true;
    }
}
