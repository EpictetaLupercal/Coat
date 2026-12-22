// Coat — Epicteta Lupercal
using Assimp;
using System.IO;

namespace Coat;

// One normalized coordinate system for the thumbnail, drop preview and exported brushes.
internal sealed record ModelMesh(B3[] Vertices, int[] Indices)
{
    internal const int TriangleLimit = 20_000;
    internal const double ReferenceSize = 128;
    internal const string Filter = "*.obj;*.fbx;*.glb;*.stl";
    internal static bool Supports(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".obj" or ".fbx" or ".glb" or ".stl";

    internal static ModelMesh Read(string file)
    {
        if (!Supports(file)) throw new InvalidDataException(L.T("Format de modèle non pris en charge."));
        using var input = File.OpenRead(file);
        if (input.Length == 0) throw new InvalidDataException(L.T("Modèle illisible ou endommagé."));
        using var importer = new AssimpContext();
        const PostProcessSteps flags = PostProcessSteps.Triangulate | PostProcessSteps.PreTransformVertices |
            PostProcessSteps.ValidateDataStructure;
        var scene = importer.ImportFileFromStream(input, flags, Path.GetExtension(file)[1..].ToLowerInvariant());
        if (scene == null || !scene.HasMeshes) throw new InvalidDataException(L.T("Aucun triangle utilisable."));
        // Assimp bakes the node transforms, including every instance of a shared mesh.
        var vertices = new List<B3>();
        var indices = new List<int>();
        var ids = new Dictionary<B3, int>();
        bool zUp = file.EndsWith(".stl", StringComparison.OrdinalIgnoreCase);
        int triangles = 0;
        foreach (var mesh in scene.Meshes)
        foreach (var face in mesh.Faces)
        {
            if (face.IndexCount < 3) continue;
            if (face.IndexCount != 3) throw new InvalidDataException(L.T("Triangulation impossible."));
            if (++triangles > TriangleLimit)
                throw new InvalidDataException(L.T("Limite dépassée après triangulation (20 000 triangles)."));
            foreach (int i in face.Indices)
            {
                var point = mesh.Vertices[i];
                var p = zUp ? new B3(point.X, point.Y, point.Z) : new B3(point.X, -point.Z, point.Y);
                if (!p.Finite) throw new InvalidDataException(L.T("Coordonnées de modèle invalides."));
                if (!ids.TryGetValue(p, out int index))
                {
                    index = vertices.Count;
                    ids.Add(p, index);
                    vertices.Add(p);
                }
                indices.Add(index);
            }
        }
        if (indices.Count == 0) throw new InvalidDataException(L.T("Aucun triangle utilisable."));
        var lo = new B3(vertices.Min(v => v.X), vertices.Min(v => v.Y), vertices.Min(v => v.Z));
        var hi = new B3(vertices.Max(v => v.X), vertices.Max(v => v.Y), vertices.Max(v => v.Z));
        var span = hi - lo;
        double size = span.At(span.Major);
        if (size <= 0) throw new InvalidDataException(L.T("Aucun triangle utilisable."));
        var anchor = new B3((hi.X + lo.X) / 2, (hi.Y + lo.Y) / 2, lo.Z);
        return new(vertices.Select(p => (p - anchor) * (ReferenceSize / size)).ToArray(), indices.ToArray());
    }
}

internal sealed record ModelAsset(string Name, ModelMesh Mesh, List<SolidBrush> Parts, bool Approximate)
{
    internal static ModelAsset Load(string path)
    {
        var mesh = ModelMesh.Read(path);
        var parts = ModelBrushes.Convert(mesh, out bool approximate);
        if (parts.Count == 0 || !parts.All(BrushGeometry.Valid))
            throw new InvalidDataException(L.T("Impossible de produire des brushes valides pour le .map."));
        return new(Path.GetFileName(path), mesh, parts, approximate);
    }

    internal List<SolidBrush> Place(B3 anchor, double size, int level)
    {
        double scale = size / ModelMesh.ReferenceSize;
        var placed = Parts.Select(b => BrushGeometry.Transform(b, p => anchor + p * scale, false) with
        {
            Id = Guid.NewGuid().ToString("N"), Level = level
        }).ToList();
        if (!placed.All(BrushGeometry.Valid))
            throw new InvalidDataException(L.T("Taille ou position incompatible avec les brushes du modèle."));
        return placed;
    }
}
