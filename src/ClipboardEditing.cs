// Coat — Epicteta Lupercal
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Coat;

internal interface IPlanClipboard
{
    void Write(string data);
    string? Read();
}
internal sealed class WindowsPlanClipboard : IPlanClipboard
{
    private const string Format = "Coat.Selection.v1";
    public void Write(string data)
    {
        var contents = new DataObject(); contents.SetData(Format, data); Clipboard.SetDataObject(contents, true);
    }
    public string? Read() => Clipboard.GetData(Format) as string;
}

public partial class MainWindow
{
    internal IPlanClipboard PlanClipboard { get; set; } = new WindowsPlanClipboard();
    private string? lastPastedData;
    private V2 lastPasteCenter;
    private Plan? lastPasteDocument;
    private int pasteCount, lastPasteLevel;
    public bool CopySelection()
    {
        Canvas.CancelGesture();
        var fragment = CaptureSelection();
        if (fragment.Vertices.Count + fragment.Annotations.Count + fragment.Brushes.Count == 0) { Notify(L.T("Sélectionnez les éléments à copier.")); return false; }
        try
        {
            PlanClipboard.Write(fragment.Serialize()); lastPastedData = null;
            Notify(L.T("Sélection copiée. Ctrl+V colle au centre de la vue, sur le niveau actif.")); return true;
        }
        catch (Exception ex) when (ex is ExternalException or System.Threading.ThreadStateException)
        { Notify(L.T("Presse-papiers indisponible. Réessayez dans un instant.")); return false; }
    }
    public void CutSelection()
    {
        if (!CopySelection()) return;
        Canvas.DeleteSelection(); Notify(L.T("Sélection coupée. Ctrl+Z permet de la restaurer."));
    }
    internal Plan CaptureSelection()
    {
        var fragment = new Plan { Grid = Document.Grid };
        foreach(var brush in Canvas.SelectedSolids) {fragment.EnsureLevel(brush.Level);fragment.Brushes.Add(brush);}
        fragment.MaterialImages=Document.MaterialImages.Where(pair=>fragment.Brushes.Any(b=>b.Sides.Any(s=>s.UV.Material==pair.Key)))
            .Aggregate(fragment.MaterialImages,(images,pair)=>images.SetItem(pair.Key,pair.Value));
        var selectedNotes = Document.Annotations.Where(a => Canvas.SelectedAnnotations.Contains(a.Id)).ToList();
        int baseLevel = Canvas.SelectionPoints().Select(id => Document.Get(id).Level).Concat(selectedNotes.Select(a => a.Level)).DefaultIfEmpty(Document.ActiveLevel).Min();
        foreach(var note in selectedNotes){fragment.EnsureLevel(note.Level);fragment.Annotations.Add(CloneNote(note,fragment.NextId++,new V2(),note.Level));}
        fragment.ActiveLevel = baseLevel; fragment.EnsureLevel(baseLevel);
        var points = Canvas.SelectionPoints();
        // In point mode, include edges joining selected points. In edge/face mode, copy only selected edges.
        var edges = Canvas.SelectionEdges();
        if (Canvas.Mode == SelectionMode.Vertex)
            edges.UnionWith(Document.Edges.Where(e => points.Contains(e.A) && points.Contains(e.B)).Select(e => e.Id));
        var vertexMap = points.ToDictionary(id => id, id => fragment.Point(Document.Get(id).P, Document.Get(id).Level));
        var edgeMap = new Dictionary<int, int>();
        foreach (var edge in Document.Edges.Where(e => edges.Contains(e.Id)))
        {
            int id = fragment.AddEdge(vertexMap[edge.A], vertexMap[edge.B], edge.Color);
            fragment.Edges.First(e => e.Id == id).Style = edge.Style; fragment.Edges.First(e => e.Id == id).CopyArrows(edge); edgeMap[edge.Id] = id;
        }
        foreach (var v in fragment.Vertices) v.KeepPoint = !fragment.Edges.Any(e => e.A == v.Id || e.B == v.Id);
        CopyFaceStyles(Document, fragment, vertexMap, edges);
        CopyFragmentGroups(Document, fragment, vertexMap, edgeMap, fragment.Brushes.ToDictionary(b=>b.Id,b=>b.Id));
        return fragment;
    }
    private static Annotation CloneNote(Annotation note, int id, V2 offset, int level) => new()
    { Id = id, X = note.X + offset.X, Y = note.Y + offset.Y, Text = note.Text, Size = note.Size, Rotation = note.Rotation, Color = note.Color, Level = level, IsToken = note.IsToken, TokenShape = note.TokenShape, Ping = note.Ping };
    private static void CopyFaceStyles(Plan source, Plan target, IReadOnlyDictionary<int, int> map, HashSet<int> edges)
    {
        foreach (var face in source.Faces().Where(f => source.FaceEdges(f).IsSubsetOf(edges) && f.Vertices.All(map.ContainsKey)))
        {
            var key = string.Join("-", face.Vertices.Select(id => map[id]).Order());
            if (source.Fills.TryGetValue(face.Key, out var color)) target.Fills[key] = color;
            if (source.FillPatterns.TryGetValue(face.Key, out var pattern)) target.FillPatterns[key] = pattern;
            if (source.Gradients.TryGetValue(face.Key, out var gradient)) target.Gradients[key] = gradient;
        }
    }
    private static void CopyFragmentGroups(Plan source, Plan target, IReadOnlyDictionary<int, int> vertices, IReadOnlyDictionary<int, int> edges, IReadOnlyDictionary<string,string> solids)
    {
        foreach (var group in source.Groups.Where(g => g.VertexIds.All(vertices.ContainsKey) && g.EdgeIds.All(edges.ContainsKey) && g.BrushIds.All(solids.ContainsKey)))
            target.Groups.Add(new GeometryGroup { Id = target.NextId++, Name = group.Name, VertexIds = group.VertexIds.Select(id => vertices[id]).ToList(), EdgeIds = group.EdgeIds.Select(id => edges[id]).ToList(), BrushIds = group.BrushIds.Select(id=>solids[id]).ToList() });
    }
    public void PasteSelection()=>PasteSelection(false);
    internal void PasteSelection(bool original)
    {
        string? data;
        try { data = PlanClipboard.Read(); }
        catch (Exception ex) when (ex is ExternalException or System.Threading.ThreadStateException) { Notify(L.T("Presse-papiers indisponible. Réessayez dans un instant.")); return; }
        if (string.IsNullOrWhiteSpace(data)) { Notify(L.T("Le presse-papiers ne contient pas de sélection Coat.")); return; }
        Plan fragment;
        try
        {
            if (data.Length > 16 * 1024 * 1024) throw new InvalidDataException();
            fragment = Plan.Parse(data);
            if (fragment.Background != null) throw new InvalidDataException();
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or ArgumentException or NullReferenceException)
        { Notify(L.T("La sélection du presse-papiers est invalide.")); return; }
        if (fragment.Vertices.Count + fragment.Annotations.Count + fragment.Brushes.Count == 0) return;
        Canvas.CancelGesture();
        var center = Canvas.Center.Snap(Document.Grid);
        int repeat = data == lastPastedData && Document == lastPasteDocument && center == lastPasteCenter && Document.ActiveLevel == lastPasteLevel ? pasteCount + 1 : 0;
        var positions = fragment.Vertices.Select(v => v.P).Concat(fragment.Annotations.Select(a => new V2(a.X, a.Y))).Concat(fragment.Brushes.SelectMany(b=>b.Corners.Select(p=>p.XY))).ToList();
        var origin = new V2((positions.Min(p => p.X) + positions.Max(p => p.X)) / 2, (positions.Min(p => p.Y) + positions.Max(p => p.Y)) / 2);
        var offset = original ? new V2() : (center - origin).Snap(Document.Grid) + new V2(repeat * Document.Grid, -repeat * Document.Grid);
        if (positions.Any(p => Math.Abs(p.X + offset.X) > 1e8 || Math.Abs(p.Y + offset.Y) > 1e8) || Document.Vertices.Count + fragment.Vertices.Count > 20000 || Document.Edges.Count + fragment.Edges.Count > 30000 || Document.Annotations.Count + fragment.Annotations.Count > 5000)
        { Notify(L.T("Le collage dépasse les limites du plan.")); return; }
        if (fragment.Vertices.Select(v => v.Level).Concat(fragment.Annotations.Select(a => a.Level)).Any(level => level - fragment.ActiveLevel + Document.ActiveLevel < -999 || level - fragment.ActiveLevel + Document.ActiveLevel > 999)) { Notify(L.T("Le collage dépasse les limites du plan.")); return; }
        SetTool(EditorTool.Select);
        if (fragment.Vertices.Select(v => v.Level).Concat(fragment.Annotations.Select(a => a.Level)).Distinct().Count() > 1) { Canvas.SelectAcrossLevels = true; Canvas.ShowUpperLevels = Canvas.ShowLowerLevels = true; upperLevelsMenu.IsChecked = lowerLevelsMenu.IsChecked = true; }
        var previousMode = Canvas.Mode;
        if (fragment.Vertices.Count > 0 && fragment.Edges.Count == 0) Canvas.Mode = previousMode = SelectionMode.Vertex;
        else if (previousMode == SelectionMode.Face && fragment.Faces().Count == 0) Canvas.Mode = previousMode = SelectionMode.Edge;
        Mutate(() =>
        {
            var map = fragment.Vertices.ToDictionary(v => v.Id, v => Document.Point(v.P + offset, original?v.Level:Document.ActiveLevel + v.Level - fragment.ActiveLevel));
            foreach (var v in fragment.Vertices.Where(v => v.KeepPoint)) Document.Get(map[v.Id]).KeepPoint = true;
            var edgeMap = new Dictionary<int, int>();
            foreach (var edge in fragment.Edges)
            {
                int id = Document.AddEdge(map[edge.A], map[edge.B], edge.Color);
                var added = Document.Edges.First(e => e.Id == id); added.Color = edge.Color; added.Style = edge.Style; added.CopyArrows(edge); edgeMap[edge.Id] = id;
            }
            CopyFaceStyles(fragment, Document, map, fragment.Edges.Select(e => e.Id).ToHashSet());
            var solidIds=fragment.Brushes.ToDictionary(b=>b.Id,b=>Guid.NewGuid().ToString("N"));
            foreach(var brush in fragment.Brushes)
            {
                int level=original?brush.Level:Document.ActiveLevel+brush.Level-fragment.ActiveLevel;
                Document.EnsureLevel(level);
                var copy = BrushGeometry.Transform(brush, p => p + new B3(offset.X, offset.Y, 0), true) with
                {
                    Id = solidIds[brush.Id], Level = level,
                    ArchId = brush.ArchId is { } id ? solidIds[id] : null
                };
                Document.Brushes.Add(copy);
            }
            CopyFragmentGroups(fragment,Document,map,edgeMap,solidIds);
            // Temporary group tracks the newly pasted topology through splitting/merging at intersections.
            var tracking = new GeometryGroup { Id = Document.NextId++, VertexIds = map.Values.ToList(), EdgeIds = edgeMap.Values.ToList() };
            Document.Groups.Add(tracking); Document.Normalize(); Document.Groups.Remove(tracking);
            Canvas.ClearSelection();
            if (previousMode == SelectionMode.Vertex || edgeMap.Count == 0) Canvas.SelectedVertices.UnionWith(tracking.VertexIds.Concat(Document.Edges.Where(e => tracking.EdgeIds.Contains(e.Id)).SelectMany(e => new[] { e.A, e.B })));
            else Canvas.SelectedEdges.UnionWith(tracking.EdgeIds);
            Canvas.SelectedBrushes.UnionWith(solidIds.Values);
            foreach(var material in fragment.MaterialImages) if(!Document.MaterialImages.ContainsKey(material.Key))
                Document.MaterialImages=Document.MaterialImages.Add(material.Key,material.Value);
            foreach (var note in fragment.Annotations)
            {
                var pasted = CloneNote(note, Document.NextId++, offset, original?note.Level:Document.ActiveLevel + note.Level - fragment.ActiveLevel); Document.EnsureLevel(pasted.Level); Document.Annotations.Add(pasted); Canvas.SelectedAnnotations.Add(pasted.Id);
            }
            Canvas.RefreshGeometry(); Canvas.ExpandGroups();
        }, createsObjects: true);
        lastPastedData = data; lastPasteDocument = Document; lastPasteCenter = center; lastPasteLevel = Document.ActiveLevel; pasteCount = repeat;
        Canvas.Focus(); Notify(L.T("Sélection collée sur le niveau ") + Document.ActiveLevel + L.T(". Glissez pour la placer."));
    }
    public void ToggleUpperLevels()
    {
        Canvas.ShowUpperLevels = !Canvas.ShowUpperLevels; upperLevelsMenu.IsChecked = Canvas.ShowUpperLevels; Canvas.InvalidateVisual();
        Notify(Canvas.ShowUpperLevels ? L.T("Niveaux supérieurs visibles en traits rouges.") : L.T("Niveaux supérieurs masqués."));
    }
    private MenuItem upperLevelsMenu = null!;
    private MenuItem lowerLevelsMenu = null!;
    public void ToggleLowerLevels()
    {
        Canvas.ShowLowerLevels = !Canvas.ShowLowerLevels; lowerLevelsMenu.IsChecked = Canvas.ShowLowerLevels; Canvas.InvalidateVisual();
        Notify(Canvas.ShowLowerLevels ? L.T("Niveaux inférieurs visibles.") : L.T("Niveaux inférieurs masqués."));
    }
}
