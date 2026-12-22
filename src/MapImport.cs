// Coat — Epicteta Lupercal
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json.Serialization;

namespace Coat;

// Preserve entity properties and ownership across a .coat save, edit, and .map export.
public sealed record MapEntity(Dictionary<string, string> Properties, List<string> Brushes, List<string> Patches);

public partial class Plan
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<MapEntity>? ImportedMapEntities { get; set; }
}

internal sealed record MapImportResult(Plan Plan, int InvalidBrushes, int FirstInvalidLine);

internal sealed class MapImporter(string source)
{
    private readonly Plan plan = new() { ImportedMapEntities = [] };
    private int index, line = 1, tokenLine = 1, invalidBrushes, firstInvalidLine;
    private Token? buffered;
    private readonly record struct Token(string Text, bool Quoted);
    private sealed record Plane(B3 Normal, double Distance, FaceUV UV, int Content, int Surface, int Value);

    internal static MapImportResult Read(string source) => new MapImporter(source).ReadMap();

    private MapImportResult ReadMap()
    {
        plan.Quake3Format = source.AsSpan(0, Math.Min(source.Length, 1024)).Contains("// Game: Quake 3", StringComparison.OrdinalIgnoreCase);
        while (Peek() != null) ReadEntity();
        if (plan.ImportedMapEntities!.Count == 0) throw Error(L.T("Aucune entité .map trouvée."));
        if (plan.Brushes.Count == 0 && plan.Patches.Count == 0 && invalidBrushes > 0)
            throw new InvalidDataException(L.F($"Aucun brush valide. Premier brush invalide à la ligne {firstInvalidLine}."));
        return new(Plan.Validate(plan), invalidBrushes, firstInvalidLine);
    }

    private void ReadEntity()
    {
        Expect("{");
        var entity = new MapEntity(new(StringComparer.OrdinalIgnoreCase), [], []);
        while (!Take("}"))
        {
            if (Take("{"))
            {
                if (Take("patchDef2"))
                {
                    var patch = ReadPatch();
                    plan.Patches.Add(patch);
                    entity.Patches.Add(patch.Id);
                }
                else if (Is("("))
                {
                    var id = ReadBrush();
                    if (id != null) entity.Brushes.Add(id);
                }
                else throw Error(L.T("Format de brush ou de patch non pris en charge."));
                Expect("}");
            }
            else
            {
                var key = Next();
                if (!key.Quoted) throw Error(L.T("Nom de propriété entre guillemets attendu."));
                var value = Next();
                if (!value.Quoted) throw Error(L.T("Valeur de propriété entre guillemets attendue."));
                entity.Properties[key.Text] = value.Text;
            }
        }
        plan.ImportedMapEntities!.Add(entity);
    }

    private string? ReadBrush()
    {
        int start = tokenLine;
        var planes = new List<Plane>();
        bool degenerate = false;
        while (Is("("))
        {
            var a = Point(); var b = Point(); var c = Point();
            // The .map points are clockwise when seen from outside.
            var normal = (c - a).Cross(b - a).Unit;
            var material = Material();
            FaceUV uv;
            if (Is("["))
            {
                var (u, du) = Axis();
                var (v, dv) = Axis();
                uv = new() { Material = material, U = u, V = v, OffsetU = du, OffsetV = dv,
                    Rotation = Number(), ScaleU = Number(), ScaleV = Number() };
            }
            else
            {
                var offsetU = Number(); var offsetV = Number(); var rotation = Number();
                var (u, v) = QuakeAxes(normal, rotation);
                uv = new() { Material = material, U = u, V = v, OffsetU = offsetU, OffsetV = offsetV,
                    Rotation = rotation, ScaleU = Number(), ScaleV = Number() };
            }

            // Quake II and Quake III can append contents, surface flags and value.
            int content = 0, surface = 0, value = 0;
            if (!Is("(") && !Is("}"))
            {
                content = Integer(); surface = Integer(); value = Integer();
                plan.Quake3Format = true;
            }
            if (normal.Length < .9 || !uv.Valid) degenerate = true;

            var distance = normal.Dot(a);
            if (!planes.Any(p => (p.Normal - normal).Length < 1e-10 && Math.Abs(p.Distance - distance) < BrushGeometry.Epsilon))
                planes.Add(new(normal, distance, uv, content, surface, value));
        }
        var brush = degenerate ? null : BuildBrush(planes);
        if (brush == null)
        {
            if (invalidBrushes++ == 0) firstInvalidLine = start;
            return null;
        }
        plan.Brushes.Add(brush);
        return brush.Id;
    }

    private static SolidBrush? BuildBrush(List<Plane> planes)
    {
        // Limit the cubic intersection search on pathological input.
        if (planes.Count is < 4 or > 192) return null;
        const double tolerance = BrushGeometry.Epsilon * .5;
        var vertices = new List<B3>();
        var polygons = planes.Select(_ => new List<B3>()).ToArray();
        for (int i = 0; i < planes.Count - 2; i++)
        for (int j = i + 1; j < planes.Count - 1; j++)
        for (int k = j + 1; k < planes.Count; k++)
        {
            var a = planes[i]; var b = planes[j]; var c = planes[k];
            var cross = b.Normal.Cross(c.Normal);
            var denominator = a.Normal.Dot(cross);
            if (Math.Abs(denominator) < 1e-11) continue;
            var point = (cross * a.Distance + c.Normal.Cross(a.Normal) * b.Distance +
                a.Normal.Cross(b.Normal) * c.Distance) * (1 / denominator);
            if (!point.Finite || Math.Abs(point.At(point.Major)) > 1e8 ||
                planes.Any(p => p.Normal.Dot(point) - p.Distance > tolerance)) continue;
            int duplicate = vertices.FindIndex(p => (p - point).Length <= tolerance);
            if (duplicate >= 0) continue;
            vertices.Add(point);
            for (int n = 0; n < planes.Count; n++)
                if (Math.Abs(planes[n].Normal.Dot(point) - planes[n].Distance) <= tolerance) polygons[n].Add(point);
        }
        var sides = new List<BrushSide>();
        for (int i = 0; i < planes.Count; i++)
        {
            if (polygons[i].Count < 3) continue;
            var plane = planes[i];
            var points = BrushGeometry.Ring(polygons[i], plane.Normal);
            if (points.Count < 3) continue;
            sides.Add(BrushGeometry.Side(points, uv: plane.UV with { Pivot = BrushGeometry.Center(points) }) with
            { ContentFlags = plane.Content, SurfaceFlags = plane.Surface, SurfaceValue = plane.Value });
        }
        var brush = new SolidBrush(Guid.NewGuid().ToString("N"), 0, "#FFFFFF", sides);
        return BrushGeometry.Valid(brush) ? brush : null;
    }

    private QuakePatch ReadPatch()
    {
        Expect("{");
        string material = Material();
        Expect("(");
        int rows = Integer(), columns = Integer();
        Integer(); Integer(); Integer();
        Expect(")");
        if (rows is < 3 or > 31 || columns is < 3 or > 31 || rows % 2 == 0 || columns % 2 == 0)
            throw Error(L.T("Dimensions de patch invalides."));
        var points = new List<PatchPoint>(rows * columns);
        Expect("(");
        for (int row = 0; row < rows; row++)
        {
            Expect("(");
            for (int column = 0; column < columns; column++)
            {
                Expect("(");
                var position = Vector();
                points.Add(new(position, new(Number(), Number())));
                Expect(")");
            }
            Expect(")");
        }
        Expect(")"); Expect("}");
        plan.Quake3Format = true;
        return new(Guid.NewGuid().ToString("N"), 0, material, rows, columns, points);
    }

    private static (B3 U, B3 V) QuakeAxes(B3 normal, double angle)
    {
        int axis = normal.Major;
        // Traditional Quake projection uses the same base axes on opposite sides.
        int u = axis == 0 ? 1 : 0;
        int v = axis == 2 ? 1 : 2;
        double radians = Math.IEEERemainder(angle, 360) * Math.PI / 180;
        double cos = Math.Cos(radians), sin = Math.Sin(radians);
        return (B3.Axis(u) * cos + B3.Axis(v) * sin, B3.Axis(u) * sin - B3.Axis(v) * cos);
    }

    private string Material()
    {
        string name = Next().Text;
        if (!FaceUV.SafeName(name)) throw Error(L.T("Nom de matériau invalide."));
        return name;
    }

    private B3 Point() { Expect("("); var p = Vector(); Expect(")"); return p; }
    private B3 Vector() => new(Number(), Number(), Number());
    private (B3 Direction, double Offset) Axis()
    {
        Expect("["); var v = Vector(); var offset = Number(); Expect("]");
        return (v, offset);
    }
    private int Integer()
    {
        if (int.TryParse(Next().Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) return n;
        throw Error(L.T("Entier attendu."));
    }
    private double Number()
    {
        if (double.TryParse(Next().Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && double.IsFinite(n)) return n;
        throw Error(L.T("Nombre fini attendu."));
    }

    private InvalidDataException Error(string message) => new(L.F($"Ligne {tokenLine} — {message}"));
    private void Expect(string text)
    {
        if (!Take(text)) throw Error(L.F($"Symbole attendu : {text}"));
    }
    private bool Is(string text) => Peek() is { Quoted: false } token && token.Text == text;
    private bool Take(string text)
    {
        if (!Is(text)) return false;
        buffered = null;
        return true;
    }
    private Token Next()
    {
        var token = Peek() ?? throw Error(L.T("Fin de fichier .map inattendue."));
        buffered = null;
        return token;
    }
    private Token? Peek()
    {
        if (buffered.HasValue) return buffered;
        while (index < source.Length)
        {
            char current = source[index];
            if (char.IsWhiteSpace(current))
            {
                if (current == '\n') line++;
                index++;
            }
            else if (current == '/' && index + 1 < source.Length && source[index + 1] == '/')
            {
                while (index < source.Length && source[index] != '\n') index++;
            }
            else break;
        }
        tokenLine = line;
        if (index >= source.Length) return null;
        char start = source[index++];
        if ("{}()[]".Contains(start)) return buffered = new(start.ToString(), false);
        if (start == '"')
        {
            var value = new StringBuilder();
            while (index < source.Length)
            {
                char next = source[index++];
                if (next == '"') return buffered = new(value.ToString(), true);
                if (next == '\\' && index < source.Length && source[index] is '\\' or '"') next = source[index++];
                if (next == '\n') line++;
                value.Append(next);
            }
            throw Error(L.T("Guillemet fermant manquant."));
        }
        int first = index - 1;
        while (index < source.Length && !char.IsWhiteSpace(source[index]) && !"{}()[]".Contains(source[index])) index++;
        return buffered = new(source[first..index], false);
    }
}
