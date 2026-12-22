// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Coat;

internal sealed partial class Project3DPane
{
    private bool planProjection, planDrag;
    private (double Bottom,double Top)? lastSlice;
    private readonly Dictionary<string,string> copies=new();
    private string CopyId(string id) => copies.TryGetValue(id,out var result) ? result : copies[id]=Guid.NewGuid().ToString("N");
    private B3? ClipPointAt(Point p)
    {
        if(!planProjection) return Pick(p) is {} hit ? Snap(hit) : null;
        var xy=host.Canvas.World(p);if(GridSnap)xy=xy.Snap(host.Document.Grid);
        var axes = host.Canvas.PlanAxes;
        double depth = clipIndex >= 0 && clipIndex < clips.Count ? axes.Normal.Dot(clips[clipIndex])
            : axes.IsTop ? lastSlice?.Bottom ?? host.Document.LevelZ(host.Document.ActiveLevel) : 0;
        return axes.Lift(xy, depth);
    }

    private void RedrawEdit() { overlay.InvalidateVisual(); host.Canvas.InvalidateVisual(); gpu?.Invalidate(); }
    private void CaptureGesture()
    {
        if(gesture==Gesture.Idle || Mouse.LeftButton!=MouseButtonState.Pressed) return;
        if(planProjection) host.Canvas.CaptureMouse(); else CaptureMouse();
    }
    private void EndGesture()
    {
        gesture=Gesture.Idle; planDrag=false; copies.Clear();
        if(IsMouseCaptured) ReleaseMouseCapture();
        if(host.Canvas.IsMouseCaptured && planProjection) host.Canvas.ReleaseMouseCapture();
        RedrawEdit();
    }
    internal bool CancelActiveInput()
    {
        if(!boxDragging && gesture==Gesture.Idle)return false;
        AbortDrag();return true;
    }
    private void AbortDrag()
    {
        if(gesture is Gesture.PaintObjects or Gesture.PaintFaces)
        {
            objects.Clear(); objects.UnionWith(initialObjects);
            surfaces.Clear(); surfaces.AddRange(initialFaces); PublishSelection();
        }
        if(gesture==Gesture.Gizmo && ringAxis==3) pivot3=dragPivot;
        if(gesture==Gesture.SweepHandle){sweepDelta=sweepStartDelta;sweepAngles=sweepStartAngles;sweepScale=sweepStartScale;UpdateSweep();}
        if(gesture==Gesture.PatchHandle){patchChanges.Clear();DrawPatches();}
        if(gesture==Gesture.ClipPoint) { clips.Clear(); clips.AddRange(originalClipPoints); }
        var wasClip=ActiveTool==EditorTool.Clip3D;
        EndGesture(); transient.Clear(); proposals.Clear(); newBrush=null; ClearBox();
        if(wasClip) UpdateClip(); else UpdateConstruction();
    }

    private bool BeginSpecialGesture(Point p,ModifierKeys mods)
    {
        copies.Clear(); materialStroke.Clear(); sourceSide=null;
        if(ActiveTool==EditorTool.Patch3D) return BeginPatch(p,mods);
        if (ActiveTool==EditorTool.Sweep3D) return BeginSweep(p);
        if (ActiveTool!=EditorTool.Select) return false;
        if(Has(mods,ModifierKeys.Alt) && surfaces.Count>0 && downHit!=null && !planProjection)
        {
            sourceSide=FindSide(surfaces[0]); gesture=Gesture.Transfer; return true;
        }
        if(!Has(mods,ModifierKeys.Shift) && ObjectMode && BeginManipulator(p)) return true;
        return false;
    }
    private bool UpdateSpecialGesture(Point p,ModifierKeys mods)
    {
        if(gesture==Gesture.PatchHandle) {DragPatch(p,mods);return true;}
        if(gesture==Gesture.Gizmo) { DragManipulator(p,mods); return true; }
        if(gesture==Gesture.SweepHandle) { DragSweep(p,mods); return true; }
        if(gesture==Gesture.Transfer) { if(materialStroke.Count==0 && downHit!=null) PaintMaterial(downHit,false); if(Pick(p) is {} h) PaintMaterial(h,false); return true; }
        if (StartsConstruction)
        {
            BeginBox();
            if (boxDragging) UpdateBox(p, mods);
            return true;
        }
        if(gesture==Gesture.SurfaceClick && downHit!=null)
        {
            if(extendAtPress && initialFaces.Length>0) gesture=Gesture.PaintFaces;
            else if(ActiveTool==EditorTool.Select && ObjectMode && initialObjects.Contains(downHit.Brush.Id))
                gesture=Gesture.Resize;
        }
        if(gesture==Gesture.Resize && downHit is {} hit)
        {
            proposals.Clear();
            double amount=Along(hit.Side.Normal,p);
            if(planProjection && Has(pressedModifiers,ModifierKeys.Alt))
            {
                var xy=host.Canvas.World(p)-host.Canvas.World(start);
                if(GridSnap) xy=xy.Snap(host.Document.Grid);
                var points=hit.Side.Points.ToHashSet();
                var moved = BrushGeometry.Deform(hit.Brush, v => points.Contains(v) ? v + host.Canvas.PlanAxes.Lift(xy) : v, UvLock);
                if(moved!=null && xy.Length>0) proposals[hit.Brush.Id]=[moved];
            }
            else if(amount!=0 && BrushGeometry.ResizeFace(hit.Brush,hit.Side,amount,UvLock) is {} resized)
            {
                if(!extendAtPress) proposals[hit.Brush.Id]=[resized];
                else
                {
                    var (back,front)=amount<0 ? BrushGeometry.Clip(hit.Brush, hit.Side.Center+hit.Side.Normal*amount,hit.Side.Normal)
                        : BrushGeometry.Clip(resized,hit.Side.Center,hit.Side.Normal);
                    if(back!=null && front!=null) proposals[hit.Brush.Id]=[back,front with { Id=CopyId(hit.Brush.Id) }];
                }
            }
            DrawGhost(); RedrawEdit(); return true;
        }
        if(gesture==Gesture.Click && ActiveTool==EditorTool.Select && ObjectMode)
        {
            if(extendAtPress && downHit!=null && initialObjects.Contains(downHit.Brush.Id)) gesture=Gesture.Translate;
            else if (extendAtPress) gesture=Gesture.PaintObjects;
        }
        if(gesture==Gesture.Click && ActiveTool==EditorTool.Select && !ObjectMode) gesture=Gesture.Marquee;
        if(gesture==Gesture.PaintObjects)
        {
            bool changed = downHit != null && objects.Add(downHit.Brush.Id);
            if (Pick(p) is { } paintHit) changed |= objects.Add(paintHit.Brush.Id);
            if (changed) CacheSelectionEdges();
            RedrawEdit(); return true;
        }
        if(gesture==Gesture.PaintFaces)
        {
            foreach(var h in new[]{downHit,Pick(p)}) if(h!=null)
            {
                var key=new SurfaceRef(h.Brush.Id,h.Side.Id);
                if(!surfaces.Contains(key)) surfaces.Add(key);
                objects.Add(h.Brush.Id);
            }
            CacheSelectionEdges();
            RedrawEdit(); return true;
        }
        return false;
    }
    private bool FinishSpecialGesture()
    {
        switch(gesture)
        {
            case Gesture.Transfer:
                if(downHit==null) return true;
                if(!altered && pressClicks>=2 && Has(pressedModifiers,ModifierKeys.Shift) &&
                   sourceSide!=null && Math.Abs(sourceSide.Normal.Dot(downHit.Side.Normal)-1)<1e-6 &&
                   Math.Abs(sourceSide.Normal.Dot(sourceSide.Center-downHit.Side.Center))<1e-5)
                    SelectContiguous(downHit);
                else
                {
                    if(!altered) PaintMaterial(downHit,pressClicks>=2);
                    if(materialStroke.Count>0)
                    {
                        var previous=host.History.Latest;
                        var target=new SurfaceRef(downHit.Brush.Id,downHit.Side.Id);
                        ApplyEdits(materialStroke.ToDictionary(k=>k.Key,k=>new List<SolidBrush>{k.Value}));
                        if(!altered && pressClicks==1 && host.History.Latest is {} before && before!=previous)
                            singleTransfer=(host.Document,host.Canvas.ProjectSceneRevision,target,pressedModifiers,before);
                    }
                }
                return true;
            case Gesture.SurfaceClick when pressClicks>=2 && downHit!=null:
                if(Has(pressedModifiers,ModifierKeys.Alt)) {SelectContiguous(downHit);return true;}
                if(!extendAtPress) surfaces.Clear();
                foreach(var s in downHit.Brush.Sides)
                {
                    var key=new SurfaceRef(downHit.Brush.Id,s.Id); if(!surfaces.Contains(key)) surfaces.Add(key);
                }
                objects.Clear(); objects.UnionWith(surfaces.Select(s=>s.Brush)); PublishSelection(true); return true;
            case Gesture.PaintFaces: PublishSelection(true); return true;
            case Gesture.PaintObjects: surfaces.Clear(); PublishSelection(); return true;
            case Gesture.Resize:
            case Gesture.Gizmo:
                if(proposals.Count>0) ApplyEdits(new(proposals)); return true;
            case Gesture.PatchHandle:
                if(altered && patchChanges.Count>0)
                {
                    var positions=host.Document.Patches.Where(q=>patchChanges.ContainsKey(q.Id)).SelectMany(q=>q.Points.Select((pt,i)=>(pt,i)).Where(x=>patchPoints.Contains(x.pt.Position)).Select(x=>patchChanges[q.Id].Points[x.i].Position)).ToArray();
                    CommitPatches(new(patchChanges));patchPoints.Clear();patchPoints.UnionWith(positions);
                }
                return true;
            case Gesture.SweepHandle: return true;
            case Gesture.Translate when extendAtPress:
                if(proposals.Count==0) return true;
                var clones=proposals.Values.Select(parts=>parts.Last()).ToArray();
                CommitClones(clones,new(copies));return true;
        }
        return false;
    }

    private void CommitClones(IEnumerable<SolidBrush> clones,Dictionary<string,string> identifiers)
    {
        var items = clones.ToArray();
        host.Mutate(()=>{
            var doc=host.Document;
            doc.Brushes.AddRange(items.Select(b => b with { Sources = [],
                ArchId = b.ArchId is { } id ? identifiers[id] : null }));
            var groups=doc.Groups.Where(g=>g.BrushIds.Count>0 && g.BrushIds.All(identifiers.ContainsKey) && g.VertexIds.Count+g.EdgeIds.Count==0).ToArray();
            foreach(var group in groups) doc.Groups.Add(new GeometryGroup {Id=doc.NextId++,Name=group.Name,BrushIds=group.BrushIds.Select(id=>identifiers[id]).ToList()});
        },createsObjects:true);
        Refresh();objects.Clear();objects.UnionWith(identifiers.Values);handles.Clear();surfaces.Clear();PublishSelection();
        if (CanShowBrushEditWave) ShowBrushEditWave(items.SelectMany(brush => brush.Sides).ToArray());
    }

    private readonly Dictionary<string,SolidBrush> materialStroke=new();
    private BrushSide? sourceSide;
    // Windows delivers the first click before reporting a double click. Only that exact
    // transfer may be replaced by a subsequent whole-brush or coplanar operation.
    private (Plan Project,int Revision,SurfaceRef Target,ModifierKeys Keys,PlanSnapshot Before)? singleTransfer;
    private void ResolveFirstTransfer(int clicks,ModifierKeys modifiers)
    {
        var first=singleTransfer;
        singleTransfer=null;
        if(clicks!=2 || first is not {} prior || prior.Keys!=modifiers || downHit==null ||
            prior.Project!=host.Document || prior.Revision!=host.Canvas.ProjectSceneRevision ||
            prior.Target!=new SurfaceRef(downHit.Brush.Id,downHit.Side.Id) || host.History.Latest!=prior.Before) return;
        var point=downHit.Point;
        host.History.Withdraw(prior.Before);
        var restored=prior.Before.Restore(); restored.Progression=host.Document.Progression;
        host.Document=restored;host.Canvas.RefreshGeometry();Refresh();
        if(scene.FirstOrDefault(b=>b.Id==prior.Target.Brush) is {} owner && owner.Sides.FirstOrDefault(s=>s.Id==prior.Target.Side) is {} side)
            downHit=new(owner,side,point);
        host.UpdateStatus();
    }
    private void PaintMaterial(Hit hit,bool whole)
    {
        if(sourceSide==null) return;
        var brush=materialStroke.GetValueOrDefault(hit.Brush.Id,hit.Brush);
        var source=sourceSide;
        FaceUV Apply(BrushSide dst)
        {
            if(Has(pressedModifiers,ModifierKeys.Control)) return dst.UV with { Material=source.UV.Material };
            var uv=source.UV with { Pivot=dst.Center };
            if(!Has(pressedModifiers,ModifierKeys.Shift)) return uv;
            var a=source.Normal; var b=dst.Normal; var axis=a.Cross(b); double cos=Math.Clamp(a.Dot(b),-1,1);
            var seam=source.Center;
            if(axis.Length>1e-8) seam+=axis.Cross(a)*(b.Dot(dst.Center-source.Center)/axis.Dot(axis));
            axis=axis.Length>1e-8 ? axis.Unit : (source.Points[1]-source.Points[0]).Unit;
            return (uv with { U=BrushGeometry.Rotate(uv.U,axis,Math.Acos(cos)),V=BrushGeometry.Rotate(uv.V,axis,Math.Acos(cos)) }).Anchor(seam,source.UV.Map(seam));
        }
        var updated=brush with { Sides=brush.Sides.Select(s=>whole || s.Id==hit.Side.Id ? s with { UV=Apply(s) } : s).ToList() };
        materialStroke[brush.Id]=updated; sourceSide=updated.Sides.First(s=>s.Id==hit.Side.Id);
    }
    private void SelectContiguous(Hit seed)
    {
        var candidates=scene.SelectMany(b=>b.Sides.Select(s=>(key:new SurfaceRef(b.Id,s.Id),side:s)))
            .Where(x=>x.side.Normal.Dot(seed.Side.Normal)>1-1e-8 && Math.Abs(seed.Side.Normal.Dot(x.side.Center-seed.Side.Center))<1e-5).ToList();
        var visited=new HashSet<SurfaceRef>{new(seed.Brush.Id,seed.Side.Id)}; var queue=new Queue<BrushSide>(); queue.Enqueue(seed.Side);
        while(queue.TryDequeue(out var a)) foreach(var (key,side) in candidates)
            if(!visited.Contains(key) && ShareEdge(a,side)) { visited.Add(key); queue.Enqueue(side); }
        surfaces.Clear(); surfaces.AddRange(visited); objects.Clear(); objects.UnionWith(visited.Select(x=>x.Brush)); PublishSelection(true);
    }
    private static bool ShareEdge(BrushSide a,BrushSide b)
    {
        for(int i=0;i<a.Points.Count;i++) for(int j=0;j<b.Points.Count;j++)
        {
            var p=a.Points[i]; var dir=a.Points[(i+1)%a.Points.Count]-p;
            var q=b.Points[j]-p; var r=b.Points[(j+1)%b.Points.Count]-p; var axis=dir.Unit;
            if(q.Cross(axis).Length>1e-5 || r.Cross(axis).Length>1e-5) continue;
            var x=q.Dot(axis);var y=r.Dot(axis);
            if(Math.Min(dir.Length,Math.Max(x,y))-Math.Max(0,Math.Min(x,y))>1e-5) return true;
        }
        return false;
    }
    private Hit? PlanHit(Point p)
    {
        var axes = host.Canvas.PlanAxes;
        var xy=host.Canvas.World(p); Hit? best=null; double area=double.PositiveInfinity, height=double.NegativeInfinity;
        foreach(var b in scene.Where(b=>host.Canvas.EditableBrushLevel(b.Level))) foreach(var side in b.Sides)
        {
            var n=side.Normal;
            if(n.Dot(axes.Normal)<1e-7 || axes.Intersect(xy, side.Center, n) is not B3 point) continue;
            if(!OnFace(point,side)) continue;
            double size=0; for(int i=1;i+1<side.Points.Count;i++) size+=(side.Points[i]-side.Points[0]).Cross(side.Points[i+1]-side.Points[0]).Length;
            if(size>area+1e-7 || Math.Abs(size-area)<1e-7 && point.Dot(axes.Normal)<=height) continue;
            best=new(b,side,point); area=size; height=point.Dot(axes.Normal);
        }
        if(best!=null && objects.Contains(best.Brush.Id) && Has(Keyboard.Modifiers,ModifierKeys.Shift))
        {
            var side=best.Brush.Sides.Where(s=>Math.Abs(s.Normal.Dot(axes.Normal))<.999)
                .OrderBy(s=>Plan.Distance(xy,axes.Project(s.Points[0]),axes.Project(s.Points.MaxBy(v=>axes.Project(v-s.Points[0]).Length)))).FirstOrDefault();
            if(side!=null && Math.Abs(side.Normal.Dot(best.Point-side.Center))*host.Canvas.Zoom<7) best=new(best.Brush,side,best.Point);
        }
        return best;
    }
    private Plan? planarDocument;
    private int planarRevision = -1;
    internal void SyncPlanScene()
    {
        // A split view may still have a 3D refresh queued when the plan needs its projection.
        if (Parent != null)
        {
            if (document != host.Document || geometryRevision != host.Canvas.ProjectSceneRevision) Refresh();
            return;
        }
        if (planarDocument == host.Document && planarRevision == host.Canvas.ProjectSceneRevision) return;
        planarDocument=host.Document;
        planarRevision=host.Canvas.ProjectSceneRevision;
        try { scene=host.Document.SceneBrushes(); }
        catch(System.IO.InvalidDataException) { scene=[]; }
        ReconcileBrushSelection();
    }
    internal bool PlanDown(Point p,int clicks,ModifierKeys mods,bool planItem)
    {
        if(ActiveTool is EditorTool.Brush3D or EditorTool.Shapes or EditorTool.None) return false;
        planProjection=true;
        try
        {
            SyncPlanScene();
            ObserveBrushSelection();
            if (ActiveTool == EditorTool.Select && host.Canvas.PlanAxes.IsTop && PlanHit(p) == null &&
                (!ConstructionMode && (ObjectMode || objects.Count == 0) ||
                 objects.Count == 0 && (planItem || host.Canvas.SelectedAnnotations.Count > 0 ||
                     host.Canvas.SelectedVertices.Count > 0 || host.Canvas.SelectedEdges.Count > 0))) return false;
            BrushDown(p,clicks,mods); planDrag=gesture!=Gesture.Idle; return planDrag || ActiveTool==EditorTool.Patch3D;
        } finally {planProjection=false;}
    }
    internal void PlanCaptureLost() { if(planDrag) {planProjection=true;try { AbortDrag(); } finally {planProjection=false;}} }
    internal bool PlanMove(Point p,ModifierKeys mods)
    {
        if(!planDrag)
        {
            if(host.Canvas.Tool!=EditorTool.Select || gesture!=Gesture.Idle || Mouse.LeftButton==MouseButtonState.Pressed ||
               Mouse.MiddleButton==MouseButtonState.Pressed || Mouse.RightButton==MouseButtonState.Pressed || objects.Count==0) return false;
            planProjection=true;
            try { var face=PlanHit(p); var handle=PickHandle(p); if(hover?.Side!=face?.Side || hotHandle?.Center!=handle?.Center) {hover=face;hotHandle=handle;RedrawEdit();} }
            finally {planProjection=false;}
            return false;
        }
        planProjection=true;
        try { if(boxDragging) UpdateBox(p,mods); else BrushMove(p,mods); RedrawEdit(); }
        finally {planProjection=false;} return true;
    }
    internal bool PlanUp(Point p,ModifierKeys mods)
    {
        if(!planDrag) return false;
        planProjection=true; try {BrushUp(p,mods); EndGesture();} finally {planProjection=false;} return true;
    }
    internal void PlanOverlay(DrawingContext dc)
    {
        planProjection=true;
        try
        {
            DrawOverlay(dc);
            var pen=new Pen(EditorCanvas.Brush("#91ECC9"),2);
            var otherPreviews = (archEditingId == null ? proposals.Values.SelectMany(v => v) : [])
                .Concat(newBrush == null ? [] : [newBrush]).Concat(sweepPreview);
            foreach(var b in otherPreviews)
                foreach(var s in b.Sides) for(int i=0;i<s.Points.Count;i++) dc.DrawLine(pen,Project(s.Points[i])!.Value,Project(s.Points[(i+1)%s.Points.Count])!.Value);
            if (boxPreviewBrush is { } preview)
            {
                var bounds = Rect.Empty;
                foreach (var corner in preview.Corners) bounds.Union(host.Canvas.Screen(host.Canvas.PlanAxes.Project(corner)));
                dc.DrawRectangle(null, pen, bounds);
            }
        } finally {planProjection=false;}
    }


    internal void PlanArchPreview(DrawingContext dc)
    {
        if (archPreview.Count == 0 && archEditingId == null) return;
        var parts = archEditingId == null ? archPreview : proposals.Values.SelectMany(parts => parts);
        var pen = new Pen(EditorCanvas.Brush("#91ECC9"), 1.5);
        foreach (var brush in parts)
        {
            var outline = MapExporter.Hull(brush.Corners.Select(host.Canvas.PlanAxes.Project));
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                path.BeginFigure(host.Canvas.Screen(outline[0]), true, true);
                path.PolyLineTo(outline.Skip(1).Select(host.Canvas.Screen).ToArray(), true, false);
            }
            geometry.Freeze();
            dc.DrawGeometry(EditorCanvas.Brush("#4091ECC9"), pen, geometry);
        }
    }
}

