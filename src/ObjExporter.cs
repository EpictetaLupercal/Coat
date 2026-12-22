// Coat — Epicteta Lupercal
using System.Globalization;
using System.IO;
using System.Text;

namespace Coat;

internal sealed record ObjSelection(IReadOnlySet<string> Brushes, IReadOnlySet<string> PlanFaces, IReadOnlySet<string> Patches)
{
    internal bool IsEmpty => Brushes.Count + PlanFaces.Count + Patches.Count == 0;
}

internal static class ObjExporter
{
    internal static string Export(Plan plan, ObjSelection? selection = null)
    {
        IEnumerable<SolidBrush> brushes = selection == null ? plan.SceneBrushes() :
            plan.Brushes.Where(brush => selection.Brushes.Contains(brush.Id));
        if (selection is { PlanFaces.Count: > 0 })
            brushes = brushes.Concat(MapExporter.Build(plan, selection.PlanFaces)
                .Select((brush, index) => BrushGeometry.Prism(brush, $"obj-plan/{index}")));
        var patches = selection == null ? plan.Patches : plan.Patches.Where(p => selection.Patches.Contains(p.Id));
        var result = new StringBuilder("# Coat OBJ • X right, Y up\n");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var groups = new Dictionary<string, GeometryGroup>(StringComparer.Ordinal);
        foreach (var group in plan.Groups)
            foreach (var brushId in group.BrushIds)
                groups.TryAdd(brushId, group);

        string BrushKey(SolidBrush brush)
        {
            if (groups.TryGetValue(brush.Id, out var group)) return "group/" + group.Id;
            if (brush.ArchId != null) return "arch/" + brush.ArchId;
            if (brush.Sources.Count > 0) return "plan/" + string.Join("/", brush.Sources.Order(StringComparer.Ordinal));
            return "brush/" + brush.Id;
        }

        string BrushName(SolidBrush brush, int number)
        {
            if (groups.TryGetValue(brush.Id, out var group)) return group.Name;
            if (brush.ArchId != null) return $"arch_{number}";
            if (brush.Sources.Count > 0) return $"plan_{number}";
            return $"brush_{number}";
        }

        int vertexCount = 0, number = 0;
        foreach (var group in brushes.GroupBy(BrushKey))
            WriteObject(BrushName(group.First(), ++number), group.SelectMany(BrushTriangles));
        foreach (var patch in patches)
            WriteObject($"patch_{++number}", PatchTriangles(patch));

        if (vertexCount == 0) throw new InvalidDataException(L.T("Aucune géométrie 3D à exporter."));
        return result.ToString();

        void WriteObject(string label, IEnumerable<(B3 A, B3 B, B3 C)> triangles)
        {
            var indices = new Dictionary<B3, int>();
            var faces = new List<(int A, int B, int C)>();
            var vertices = new List<B3>();
            int Add(B3 point)
            {
                if (indices.TryGetValue(point, out int index)) return index;
                index = vertexCount + vertices.Count + 1;
                vertices.Add(point);
                indices.Add(point, index);
                return index;
            }
            foreach (var (a, b, c) in triangles)
            {
                if ((b - a).Cross(c - a).Length <= 1e-12) continue;
                faces.Add((Add(a), Add(b), Add(c)));
            }
            if (faces.Count == 0) return;
            vertexCount += vertices.Count;
            string stem = new(label.Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '_').ToArray());
            stem = stem.Trim('_');
            if (stem.Length == 0) stem = "object";
            string name = stem;
            for (int suffix = 2; !names.Add(name); suffix++) name = $"{stem}_{suffix}";
            result.Append("o ").AppendLine(name);
            foreach (var p in vertices)
                result.Append("v ").Append(Number(p.X)).Append(' ').Append(Number(p.Z)).Append(' ').AppendLine(Number(-p.Y));
            result.AppendLine("s off");
            foreach (var (a, b, c) in faces)
                result.Append("f ").Append(a).Append(' ').Append(b).Append(' ').AppendLine(c.ToString(CultureInfo.InvariantCulture));
        }

        static string Number(double value) => (value == 0 ? 0 : value).ToString("G17", CultureInfo.InvariantCulture);
    }

    private static IEnumerable<(B3 A, B3 B, B3 C)> BrushTriangles(SolidBrush brush)
    {
        // Brush faces are convex, so a triangle fan preserves their outline and winding.
        foreach (var side in brush.Sides)
            for (int i = 2; i < side.Points.Count; i++)
                yield return (side.Points[0], side.Points[i - 1], side.Points[i]);
    }

    private static IEnumerable<(B3 A, B3 B, B3 C)> PatchTriangles(QuakePatch patch)
    {
        var mesh = patch.Mesh();
        for (int i = 0; i < mesh.TriangleIndices.Count; i += 3)
            yield return (B3.From(mesh.Positions[mesh.TriangleIndices[i]]),
                B3.From(mesh.Positions[mesh.TriangleIndices[i + 1]]), B3.From(mesh.Positions[mesh.TriangleIndices[i + 2]]));
    }
}
