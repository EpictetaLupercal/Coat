// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Media;

namespace Coat;

public partial class Plan
{
    internal List<SolidBrush> SceneBrushes()
    {
        if (Fills.Count == 0) return Brushes.ToList();
        var prisms = MapExporter.Build(this);
        var result = new List<SolidBrush>(prisms.Count + Brushes.Count);
        var parts = new Dictionary<string, int>();
        foreach (var prism in prisms)
        {
            var key = "plan/" + string.Join(".", prism.SourceFaces.Order(StringComparer.Ordinal));
            int part = parts.GetValueOrDefault(key);
            parts[key] = part + 1;
            result.Add(BrushGeometry.Prism(prism, key + "/" + part));
        }
        result.AddRange(Brushes);
        return result;
    }

    // A concave or multiply connected plan region may own several exported pieces.
    // Promote the connected set of owners atomically, retaining every untouched piece.
    internal void ReplaceBrushes(IReadOnlyList<SolidBrush> scene, IReadOnlyDictionary<string, List<SolidBrush>> replacements)
    {
        var sources = new HashSet<string>();
        foreach (var b in scene.Where(b => replacements.ContainsKey(b.Id))) sources.UnionWith(b.Sources);
        int previous;
        do
        {
            previous = sources.Count;
            foreach (var b in scene.Where(b => b.Sources.Overlaps(sources))) sources.UnionWith(b.Sources);
        } while (sources.Count != previous);
        if (sources.Count > 0)
        {
            var faces = Faces(); var positions = Vertices.ToDictionary(v => v.Id, v => v.P);
            var contours = new ContourRegions(faces, positions);
            var otherEdges = faces.Where(f => !sources.Contains(f.Key)).SelectMany(FaceEdges).ToHashSet();
            var grouped = Groups.SelectMany(g => g.EdgeIds).ToHashSet();
            grouped.UnionWith(Edges.Where(e => e.Dimension || e.ArrowStart || e.ArrowEnd ||
                e.Style != LineStyle.Solid || e.Color != "#CCD5DF").Select(e => e.Id));
            var removable = new HashSet<int>();
            foreach (var f in faces.Where(f => sources.Contains(f.Key)))
            {
                // Keep construction boundaries needed by an enclosing region or a nested opening.
                if (!contours.Holes.Values.Any(holes => holes.Contains(f.Key)) && contours.Holes[f.Key].Count == 0)
                    removable.UnionWith(FaceEdges(f).Where(id => !otherEdges.Contains(id) && !grouped.Contains(id)));
                Fills.Remove(f.Key); VolumeHeights.Remove(f.Key); FillPatterns.Remove(f.Key); Gradients.Remove(f.Key);
            }
            var candidates = Edges.Where(e => removable.Contains(e.Id)).SelectMany(e => new[] { e.A, e.B }).ToHashSet();
            Edges.RemoveAll(e => removable.Contains(e.Id));
            candidates.ExceptWith(Edges.SelectMany(e => new[] { e.A, e.B }));
            candidates.ExceptWith(Groups.SelectMany(g => g.VertexIds));
            Vertices.RemoveAll(v => candidates.Contains(v.Id) && !v.KeepPoint);
        }
        var members=Faces().ToDictionary(f=>f.Key,f=>f.Vertices.ToHashSet());
        foreach(var group in Groups)
        {
            var gp=GroupPoints(group);
            var ids=group.BrushIds.ToHashSet();
            foreach(var b in scene)
            {
                bool belongs=ids.Contains(b.Id) || b.Sources.Any(key=>members.TryGetValue(key,out var points) && points.IsSubsetOf(gp));
                if(!belongs)continue;
                if(replacements.TryGetValue(b.Id,out var changed)){ids.Remove(b.Id);ids.UnionWith(changed.Select(part=>part.Id));}
                else if(b.Sources.Overlaps(sources))ids.Add(b.Id);
            }
            group.BrushIds=ids.ToList();
        }
        Brushes.RemoveAll(b => replacements.ContainsKey(b.Id));
        foreach (var b in scene)
        {
            if (replacements.TryGetValue(b.Id, out var changed)) Brushes.AddRange(changed.Select(Detach));
            else if (b.Sources.Overlaps(sources)) Brushes.Add(Detach(b));
        }
        static SolidBrush Detach(SolidBrush b) => b with { Sources = new() };
    }
}

public partial class EditorCanvas
{
    internal HashSet<string> SelectedBrushes { get; } = new();
    private HashSet<string> sceneBrushSelection = new();
    internal IEnumerable<SolidBrush> SelectedSolids => Plan.Brushes.Where(b => SelectedBrushes.Contains(b.Id));
    private Dictionary<string, SolidBrush> originalBrushes = new();
    internal static SolidBrush PlanTransform(SolidBrush b, Func<V2, V2> map, bool lockTexture = true, PlanBasis axes = default)
    {
        B3 P(B3 p) => axes.Lift(map(axes.Project(p)), axes.Normal.Dot(p));
        return BrushGeometry.Transform(b, P, lockTexture);
    }
    private void DragBrushes(Func<V2, V2> map)
    {
        for (int i = 0; i < Plan.Brushes.Count; i++)
            if (originalBrushes.TryGetValue(Plan.Brushes[i].Id, out var b)) Plan.Brushes[i] = PlanTransform(b, map, Host.TextureLockEnabled);
    }
    internal void SelectSceneBrushes(IEnumerable<SolidBrush> selected)
    {
        ClearSelection();
        foreach (var b in selected)
            if (b.Sources.Count > 0) SelectedFaces.UnionWith(b.Sources); else SelectedBrushes.Add(b.Id);
        Plan.ExpandArchSelection(SelectedBrushes);
        InvalidateVisual();
        Host.UpdateInspector();
    }
    private bool SelectBrushProjection(V2 point, bool extend)
    {
        if (IsSelectionFocused) return false;
        var hit = Plan.Brushes.Where(b => CanSelectLevel(b.Level))
            .Select(b => (brush: b, outline: MapExporter.Hull(b.Corners.Select(p => p.XY))))
            .Where(x => Plan.Inside(point, x.outline) || Enumerable.Range(0, x.outline.Count).Any(i => Plan.Distance(point, x.outline[i], x.outline[(i + 1) % x.outline.Count]) <= 5 / Zoom))
            .OrderBy(x => Math.Abs(x.brush.Level - Plan.ActiveLevel)).ThenByDescending(x => x.brush.Corners.Max(p => p.Z)).FirstOrDefault().brush;
        if (hit == null) return false;
        bool already = SelectedBrushes.Contains(hit.Id);
        if (!extend && !already) ClearSelection();
        if (extend && already)
        {
            if (hit.ArchId is { } archId) SelectedBrushes.ExceptWith(Plan.ArchMembers(archId).Select(b => b.Id));
            else SelectedBrushes.Remove(hit.Id);
        }
        else
        {
            SelectedBrushes.Add(hit.Id);
            Plan.ExpandArchSelection(SelectedBrushes);
        }
        return true;
    }
    private void DrawBrushProjections(DrawingContext dc, int level, bool upper = false)
    {
        if (IsSelectionFocused) return;
        var solids = PlanAxes.IsTop ? Plan.Brushes : Host.EnsureBrushPane().ElevationBrushes;
        foreach (var b in solids.Where(b => b.Level == level))
        {
            if (!Exporting && Host.SharedBrushPane?.IsPreviewingArch(b.ArchId) == true) continue;
            bool selected = !Exporting && (SelectedBrushes.Contains(b.Id) || b.Sources.Overlaps(SelectedFaces));
            var outline = MapExporter.Hull(b.Corners.Select(PlanAxes.Project));
            if (outline.Count < 3) continue;
            var poly = new StreamGeometry();
            using (var path = poly.Open())
            {
                path.BeginFigure(Screen(outline[0]), true, true);
                path.PolyLineTo(outline.Skip(1).Select(Screen).ToArray(), true, false);
            }
            poly.Freeze();
            dc.PushOpacity(upper ? 1 : Plan.FillOpacity(level));
            dc.DrawGeometry(upper ? null : Brush(b.Color), CachedPen(selected ? Accent.ToString() : upper ? "#FF2020" : "#CCD5DF", selected ? 3 : 1), poly);
            dc.Pop();
            foreach (var s in b.Sides.Where(s => s.Normal.Dot(PlanAxes.Normal) > 1e-6))
                for (int i = 0; i < s.Points.Count; i++)
                    dc.DrawLine(CachedPen(selected ? Accent.ToString() : upper ? "#FF2020" : "#CCD5DF", 1), Screen(PlanAxes.Project(s.Points[i])), Screen(PlanAxes.Project(s.Points[(i + 1) % s.Points.Count])));
        }
    }
}
