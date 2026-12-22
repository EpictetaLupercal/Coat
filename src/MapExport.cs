// Coat — Epicteta Lupercal
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Coat;

public partial class Plan
{
    public Dictionary<string, double> VolumeHeights { get; set; } = new();
    public Dictionary<int, double> LevelHeights { get; set; } = new();
    public string WallColor { get; set; } = "#FFFFFF";
    public double LevelZ(int level) => LevelHeights.GetValueOrDefault(level, level * 192.0);
    public double WallTop(int level)
    {
        var next = Levels.Where(l => l > level).Order().Cast<int?>().FirstOrDefault();
        return next.HasValue ? LevelZ(next.Value) : LevelZ(level) + 192;
    }
    internal void ValidateMapSettings()
    {
        if (VolumeHeights == null || VolumeHeights.Values.Any(h => !double.IsFinite(h) || h <= 0 || h > 1e8))
            throw new InvalidDataException(L.T("Hauteur de volume invalide."));
        if (LevelHeights == null || LevelHeights.Any(p => !Levels.Contains(p.Key) || !double.IsFinite(p.Value) || Math.Abs(p.Value) > 1e8) ||
            WallColor == null || !ColorMath.TryHex(WallColor, out _))
            throw new InvalidDataException(L.T("Hauteurs Z ou couleur des murs invalides."));
    }
}

public enum MapSurface { Empty, Wall, Floor }
public record MapBrush(int Level, double Bottom, double Top, List<V2> Outline, MapSurface Surface = MapSurface.Wall, string Color = "#FFFFFF")
{
    internal HashSet<string> SourceFaces { get; init; } = new();
}
public sealed record MapExportResult(string Text, int BrushCount)
{
    internal string GeometryFingerprint { get; init; } = "";
}
public static partial class MapExporter
{
    public const double FloorThickness = 16;
    private readonly record struct Material(MapSurface Surface, string? Color, double? Height = null);
    private record Region(Face Face, List<V2> Points, Material Material);
    private record Crossing(double X, int Region, V2 A, V2 B)
    {
        public double At(double y) => A.X + (B.X - A.X) * ((y - A.Y) / (B.Y - A.Y));
    }
    public static List<MapBrush> Build(Plan plan) => Build(plan, null);

    internal static List<MapBrush> Build(Plan plan, IReadOnlySet<string>? facesToInclude, bool allowEmpty = false)
    {
        plan.ValidateMapSettings();
        var vertices = plan.Vertices.ToDictionary(v => v.Id, v => v.P);
        var faces = plan.Faces(); var brushes = new List<MapBrush>();
        var contours = new ContourRegions(faces, vertices);
        var wallColor = ColorMath.Hex(ParseColor(plan.WallColor));
        foreach (var level in plan.Levels.Order())
        {
            var regions = faces.Where(f => f.Level == level).Select(f =>
            {
                // Color is part of material identity, not just a wall/floor classifier.
                // Canonical RGB also keeps differently cased legacy hex values compatible.
                var color = (facesToInclude == null || facesToInclude.Contains(f.Key)) &&
                    plan.Fills.TryGetValue(f.Key, out var fill) ? ColorMath.Hex(ParseColor(fill)) : null;
                return new Region(f, f.Vertices.Select(id => vertices[id]).ToList(),
                    new(color == null ? MapSurface.Empty : color == wallColor || plan.VolumeHeights.ContainsKey(f.Key) ? MapSurface.Wall : MapSurface.Floor, color,
                        plan.VolumeHeights.TryGetValue(f.Key, out var height) ? height : null));
            }).ToList();
            if (!regions.Any(r => r.Material.Surface != MapSurface.Empty)) continue;
            double bottom = plan.LevelZ(level), top = plan.WallTop(level);
            if (regions.Any(r => r.Material.Surface == MapSurface.Wall && r.Material.Height == null) && (!double.IsFinite(top) || top <= bottom + 1e-6))
                throw new InvalidDataException(L.F($"Niveau {level} : le haut du mur ({top:0.###}) doit être supérieur à sa base ({bottom:0.###}). Corrigez les hauteurs Z des niveaux."));
            // Convex source contours with no enclosed face bypass the slab decomposition.
            // Their vertices already include all editor transforms, including ellipse scaling.
            var direct = new HashSet<string>();
            foreach (var region in regions.Where(r => r.Material.Surface != MapSurface.Empty && contours.Holes[r.Face.Key].Count == 0))
            {
                var outline = Clean(region.Points.ToList());
                if (!Convex(outline)) continue;
                direct.Add(region.Face.Key);
                var material = region.Material;
                brushes.Add(material.Surface == MapSurface.Wall ? new(level, bottom, material.Height is double height ? bottom + height : top, outline, material.Surface, material.Color!) : new(level, bottom - FloorThickness, bottom, outline, material.Surface, material.Color!));
                brushes[^1].SourceFaces.Add(region.Face.Key);
            }
            if (regions.All(r => r.Material.Surface == MapSurface.Empty || direct.Contains(r.Face.Key))) continue;
            // Horizontal slabs yield rectangles for orthogonal contours and convex trapezoids for diagonals.
            // Even/odd crossings also handle repeated bridge edges, concavity and enclosed openings.
            var ys = regions.SelectMany(r => r.Points.Select(p => p.Y)).Distinct().Order().ToArray();
            var previousRectangles = new Dictionary<(double, double, Material), MapBrush>();
            for (int row = 0; row + 1 < ys.Length; row++)
            {
                double y0 = ys[row], y1 = ys[row + 1], mid = (y0 + y1) / 2;
                if (y1 - y0 < 1e-8) continue;
                var crossings = new List<Crossing>();
                for (int r = 0; r < regions.Count; r++)
                {
                    var points = regions[r].Points;
                    for (int i = 0; i < points.Count; i++)
                    {
                        var a = points[i]; var b = points[(i + 1) % points.Count];
                        if ((a.Y > mid) == (b.Y > mid)) continue;
                        crossings.Add(new(a.X + (b.X - a.X) * ((mid - a.Y) / (b.Y - a.Y)), r, a, b));
                    }
                }
                crossings.Sort((a, b) => a.X.CompareTo(b.X));
                var owners = new HashSet<string>();
                var inside = new HashSet<int>(); Crossing? start = null; var current = default(Material);
                var nextRectangles = new Dictionary<(double, double, Material), MapBrush>();
                for (int i = 0; i < crossings.Count;)
                {
                    var boundary = crossings[i]; int j = i;
                    do { if (!inside.Add(crossings[j].Region)) inside.Remove(crossings[j].Region); j++; }
                    while (j < crossings.Count && Math.Abs(crossings[j].X - boundary.X) < 1e-8);
                    // The innermost face owns the cell, even when it shares the outer
                    // surface type. Empty faces cut holes; direct brushes already own
                    // their footprint. Thus no nested solid is exported twice.
                    int owner = inside.OrderBy(r => regions[r].Face.Area).ThenBy(r => r).DefaultIfEmpty(-1).First();
                    var next = owner >= 0 && j < crossings.Count && !direct.Contains(regions[owner].Face.Key) ? regions[owner].Material : default;
                    if (next != current && start != null)
                    {
                        var outline = Clean(new() { new(start.At(y0), y0), new(boundary.At(y0), y0), new(boundary.At(y1), y1), new(start.At(y1), y1) });
                        if (outline.Count >= 3 && Area(outline) > 1e-8)
                        {
                            var brush = current.Surface == MapSurface.Wall ? new MapBrush(level, bottom, current.Height is double height ? bottom + height : top, outline, current.Surface, current.Color!) :
                                new MapBrush(level, bottom - FloorThickness, bottom, outline, current.Surface, current.Color!);
                            bool rectangle = outline.Count == 4 && outline[0].X == outline[3].X && outline[1].X == outline[2].X;
                            if (rectangle)
                            {
                                var key = (outline[0].X, outline[1].X, current);
                                if (previousRectangles.TryGetValue(key, out var previous) && previous.Outline[2].Y == y0)
                                { previous.Outline[2] = outline[2]; previous.Outline[3] = outline[3]; brush = previous; }
                                else brushes.Add(brush);
                                nextRectangles[key] = brush;
                            }
                            else brushes.Add(brush);
                            brush.SourceFaces.UnionWith(owners);
                        }
                        owners.Clear();
                        start = null;
                    }
                    if (next.Surface != MapSurface.Empty && start == null) start = boundary;
                    if (next.Surface != MapSurface.Empty) owners.Add(regions[owner].Face.Key);
                    current = next;
                    i = j;
                }
                previousRectangles = nextRectangles;
            }
        }
        if (!allowEmpty && facesToInclude == null && brushes.Count == 0 && plan.Brushes.Count == 0 && plan.Patches.Count == 0) throw new InvalidDataException(L.T("Aucun volume à exporter. Remplissez une zone fermée : couleur des murs pour un mur, autre couleur pour un sol. Les zones sans remplissage ne créent aucun objet."));
        return MergeConvex(brushes);
    }
    private static System.Windows.Media.Color ParseColor(string value)
    { ColorMath.TryHex(value, out var color); return color; }
    public static MapExportResult Export(Plan plan) => Export(plan, allowEmpty: false);

    internal static MapExportResult Export(Plan plan, bool allowEmpty)
    {
        var brushes = Build(plan, null, allowEmpty);
        bool quake3=plan.Quake3Format || plan.Patches.Count>0;
        var text = new StringBuilder((quake3?"// Game: Quake 3\n// Format: Quake3 (Valve)":"// Game: Quake\n// Format: Valve") + "\n// Coat — Epicteta Lupercal\n");
        var entities = plan.ImportedMapEntities ?? [];
        var world = entities.FirstOrDefault(e => e.Properties.Any(p =>
            p.Key.Equals("classname", StringComparison.OrdinalIgnoreCase) && p.Value == "worldspawn"));
        string Quote(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        string MaterialName(string name) => name.Contains(' ') ? Quote(name) : name;
        void WriteProperties(MapEntity? entity, bool isWorld)
        {
            text.AppendLine("{");
            if (isWorld) text.AppendLine("\"classname\" \"worldspawn\"").AppendLine("\"mapversion\" \"220\"");
            if (entity == null) return;
            foreach (var (key, value) in entity.Properties)
                if (!isWorld || (!key.Equals("classname", StringComparison.OrdinalIgnoreCase) &&
                    !key.Equals("mapversion", StringComparison.OrdinalIgnoreCase)))
                    text.Append(Quote(key)).Append(' ').AppendLine(Quote(value));
        }
        WriteProperties(world, true);
        string F(double n) => (Math.Abs(n) < 5e-10 ? 0 : n).ToString("0.#########", CultureInfo.InvariantCulture);
        string P(V2 p, double z) => $"( {F(p.X)} {F(p.Y)} {F(z)} )";
        void Plane(string a, string b, string c, string u, string v) => text.AppendLine($"{a} {b} {c} __TB_empty [ {u} 0 ] [ {v} 0 ] 0 1 1"+(quake3?" 0 0 0":""));
        foreach (var brush in brushes)
        {
            var p = brush.Outline; double z = brush.Bottom, top = brush.Top;
            text.AppendLine($"// Coat {brush.Surface.ToString().ToLowerInvariant()} - level {brush.Level}: Z {F(z)} to {F(top)} - color {brush.Color}").AppendLine("{");
            // .map point order faces inward (the format uses the opposite cross-product convention).
            Plane(P(p[0], z), P(p[1], z), P(p[2], z), "1 0 0", "0 -1 0");
            Plane(P(p[2], top), P(p[1], top), P(p[0], top), "1 0 0", "0 -1 0");
            for (int i = 0; i < p.Count; i++)
            {
                var a = p[i]; var b = p[(i + 1) % p.Count]; var d = b - a;
                Plane(P(a, z), P(a, top), P(b, z), $"{F(d.X / d.Length)} {F(d.Y / d.Length)} 0", "0 0 -1");
            }
            text.AppendLine("}");
        }
        string Point3(B3 p) => $"( {F(p.X)} {F(p.Y)} {F(p.Z)} )";
        string Axis(B3 p, double offset) => $"[ {F(p.X)} {F(p.Y)} {F(p.Z)} {F(offset)} ]";
        void WriteBrush(SolidBrush solid)
        {
            text.AppendLine("{");
            foreach (var side in solid.Sides)
            {
                var p = side.Points; var uv = side.UV;
                text.AppendLine($"{Point3(p[2])} {Point3(p[1])} {Point3(p[0])} {MaterialName(uv.Material)} {Axis(uv.U,uv.OffsetU)} {Axis(uv.V,uv.OffsetV)} {F(uv.Rotation)} {F(uv.ScaleU)} {F(uv.ScaleV)}"+(quake3?$" {side.ContentFlags} {side.SurfaceFlags} {side.SurfaceValue}":""));
            }
            text.AppendLine("}");
        }
        void WritePatch(QuakePatch patch)
        {
            text.AppendLine("{").AppendLine("patchDef2").AppendLine("{").AppendLine(MaterialName(patch.Material))
                .AppendLine($"( {patch.Rows} {patch.Columns} 0 0 0 )").AppendLine("(");
            for(int r=0;r<patch.Rows;r++)
            {
                text.Append("( ");
                for(int c=0;c<patch.Columns;c++)
                {
                    var pt=patch.At(r,c); var p=pt.Position;
                    text.Append($"( {F(p.X)} {F(p.Y)} {F(p.Z)} {F(pt.UV.X)} {F(pt.UV.Y)} ) ");
                }
                text.AppendLine(")");
            }
            text.AppendLine(")").AppendLine("}").AppendLine("}");
        }
        var otherEntities = entities.Where(e => !ReferenceEquals(e, world)).ToList();
        var ownedBrushes = otherEntities.SelectMany(e => e.Brushes).ToHashSet();
        var ownedPatches = otherEntities.SelectMany(e => e.Patches).ToHashSet();
        foreach (var brush in plan.Brushes.Where(b => !ownedBrushes.Contains(b.Id))) WriteBrush(brush);
        foreach (var patch in plan.Patches.Where(p => !ownedPatches.Contains(p.Id))) WritePatch(patch);
        text.AppendLine("}");
        if (otherEntities.Count > 0)
        {
            var solids = plan.Brushes.ToDictionary(b => b.Id);
            var patches = plan.Patches.ToDictionary(p => p.Id);
            foreach (var entity in otherEntities)
            {
                var entitySolids = entity.Brushes.Where(solids.ContainsKey).Select(id => solids[id]).ToList();
                var entityPatches = entity.Patches.Where(patches.ContainsKey).Select(id => patches[id]).ToList();
                // Skip an entity whose last brush or patch was removed in Coat.
                if (entity.Brushes.Count + entity.Patches.Count > 0 && entitySolids.Count + entityPatches.Count == 0) continue;
                WriteProperties(entity, false);
                foreach (var brush in entitySolids) WriteBrush(brush);
                foreach (var patch in entityPatches) WritePatch(patch);
                text.AppendLine("}");
            }
        }
        // Sort brushes and their footprint points so order, material comments and file names do not affect the comparison.
        var footprints = brushes.Select(b => string.Join("|", F(b.Bottom), F(b.Top),
            string.Join(";", b.Outline.Select(p => F(p.X) + "," + F(p.Y)).Order(StringComparer.Ordinal)))).Concat(plan.Brushes.Select(b => string.Join(";", b.Corners.Select(Point3).Order(StringComparer.Ordinal)))).Concat(plan.Patches.Select(q=>q.Rows+"x"+q.Columns+":"+string.Join(";",q.Points.Select(pt=>Point3(pt.Position))))).Order(StringComparer.Ordinal);
        return new(text.ToString(), brushes.Count + plan.Brushes.Count)
        {
            GeometryFingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", footprints))))
        };
    }
}

public partial class MainWindow
{
    private void LevelHeightControls()
    {
        var row = new DockPanel { Margin = new Thickness(0, 7, 0, 0) };
        var label = new TextBlock { Text = L.T("Hauteur"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), FontSize = 11 };
        DockPanel.SetDock(label, Dock.Left); row.Children.Add(label);
        var input = new TextBox { Text = Document.LevelZ(Document.ActiveLevel).ToString("0.#########", CultureInfo.InvariantCulture), MinWidth = 55 };
        AutomationProperties.SetName(input, L.T("Hauteur du niveau"));
        NumericInput(input);
        var apply = ConfirmButton(L.T("Appliquer la hauteur"), () =>
        {
            if (NumericExpression.TryEvaluate(input.Text, out var z)) SetLevelHeight(z);
            else { Notify(L.T("Saisissez une coordonnée numérique valide.")); input.Focus(); input.SelectAll(); }
        }, input);
        apply.FontSize = 11; apply.Padding = new Thickness(5); apply.Margin = new Thickness(5, 0, 0, 0); DockPanel.SetDock(apply, Dock.Right); row.Children.Add(apply); row.Children.Add(input); levelsPanel.Children.Add(row);
        levelsPanel.Children.Add(new TextBlock { Text = L.F($"Haut des murs : {Document.WallTop(Document.ActiveLevel):0.###} u"), FontSize = 10, Foreground = B("#96A7BC"), Margin = new Thickness(0, 5, 0, 0) });
    }
    public void SetLevelHeight(double z)
    {
        if (!double.IsFinite(z) || Math.Abs(z) > 1e8) { Notify(L.T("La hauteur Z doit être un nombre compris entre -100000000 et 100000000.")); return; }
        Canvas.CancelGesture(); Mutate(() => Document.LevelHeights[Document.ActiveLevel] = z); Canvas.Focus();
    }
    public void SetWallColor(string color)
    {
        if (!ColorMath.TryHex(color, out var rgb)) { Notify(L.T("Couleur invalide : utilisez le format #RRGGBB.")); return; }
        Canvas.CancelGesture(); Mutate(() => Document.WallColor = ColorMath.Hex(rgb));
    }
    private void WallColorControls()
    {
        
        var color = ColorButton(() => Document.WallColor, value => Document.WallColor = value, "Couleur des murs…");
        inspector.Children.Add(color);
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 7, 0, 7) };
        line.Children.Add(new Border { Width = 18, Height = 18, Background = EditorCanvas.Brush(Document.WallColor), BorderBrush = B("#96A7BC"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0) });
        line.Children.Add(new TextBlock { Text = Document.WallColor }); inspector.Children.Add(line);
        inspector.Children.Add(Button(L.T("Définir la couleur actuelle comme mur"), () => SetWallColor(Canvas.PaintColor), "Définir la couleur des murs"));
        ToolHint(L.T("Seules les zones remplies avec cette couleur deviennent des murs à l’export .map. Base : Z du niveau. Haut : Z du niveau suivant, ou +192 unités au dernier niveau."));
        ToolHint(L.T("Autres couleurs : sols de 16 unités d’épaisseur, surface au Z du niveau. Sans remplissage : aucun objet exporté."));
    }
    private void ExportMap()
    {
        Canvas.CancelGesture();
        try
        {
            var result = MapExporter.Export(Document);
            var dialog = new SaveFileDialog { Filter = L.T("Carte .map (*.map)|*.map"), DefaultExt = ".map", FileName = string.IsNullOrEmpty(file) ? "Plan.map" : Path.GetFileNameWithoutExtension(file) + ".map" };
            if (dialog.ShowDialog(this) != true) return;
            WriteProjectMap(dialog.FileName, result);
        }
        catch (Exception ex) { Error(L.T("Impossible d’exporter la carte .map"), ex); }
    }
}
