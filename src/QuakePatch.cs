// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Coat;

public sealed record PatchPoint(B3 Position,V2 UV)
{
    internal static PatchPoint Mix(PatchPoint a,PatchPoint b,double t)=>new(a.Position+(b.Position-a.Position)*t,a.UV+(b.UV-a.UV)*t);
    internal static PatchPoint Curve(PatchPoint a,PatchPoint b,PatchPoint c,double t)=>Mix(Mix(a,b,t),Mix(b,c,t),t);
}
public sealed record QuakePatch(string Id,int Level,string Material,int Rows,int Columns,List<PatchPoint> Points)
{
    internal PatchPoint At(int r,int c)=>Points[r*Columns+c];
    internal bool Valid=>!string.IsNullOrEmpty(Id) && FaceUV.SafeName(Material) && Rows is >=3 and <= 31 && Columns is >=3 and <=31 &&
        Rows%2==1 && Columns%2==1 && Points?.Count==Rows*Columns && Points.All(p=>p!=null && p.Position.Finite &&
        Math.Max(Math.Abs(p.Position.X),Math.Max(Math.Abs(p.Position.Y),Math.Abs(p.Position.Z)))<=1e8 && double.IsFinite(p.UV.X) && double.IsFinite(p.UV.Y));
    internal QuakePatch Resize(bool rows,bool grow)
    {
        int count=rows?Rows:Columns;
        if(grow?count>=31:count<=3)return this;
        int size=count+(grow?2:-2), lines=rows?Columns:Rows;
        var result=new PatchPoint[lines*size];
        for(int line=0;line<lines;line++)
        {
            var points=Enumerable.Range(0,count).Select(i=>rows?At(i,line):At(line,i)).ToList();
            if(grow)
            {
                var a=points[^3];var b=points[^2];var c=points[^1];
                points.RemoveRange(count-3,3);
                points.AddRange([a,PatchPoint.Mix(a,b,.5),PatchPoint.Curve(a,b,c,.5),PatchPoint.Mix(b,c,.5),c]);
            }
            else
            {
                var a=points[^5];var m=points[^3];var c=points[^1];
                points.RemoveRange(count-5,5);
                points.AddRange([a,new(m.Position*2-(a.Position+c.Position)*.5,m.UV*2-(a.UV+c.UV)*.5),c]);
            }
            for(int i=0;i<size;i++)result[rows?i*lines+line:line*size+i]=points[i];
        }
        return this with {Rows=rows?size:Rows,Columns=rows?Columns:size,Points=result.ToList()};
    }
    internal MeshGeometry3D Mesh()
    {
        var mesh=new MeshGeometry3D();
        const int divisions=5;
        for(int r=0;r<Rows-1;r+=2)for(int c=0;c<Columns-1;c+=2)
        {
            int start=mesh.Positions.Count;
            for(int j=0;j<=divisions;j++)for(int i=0;i<=divisions;i++)
            {
                double u=(double)i/divisions,v=(double)j/divisions;
                PatchPoint Row(int row)=>PatchPoint.Curve(At(row,c),At(row,c+1),At(row,c+2),u);
                var pt=PatchPoint.Curve(Row(r),Row(r+1),Row(r+2),v);
                mesh.Positions.Add(pt.Position.Point);mesh.TextureCoordinates.Add(new(pt.UV.X,pt.UV.Y));
                if(i==0 || j==0)continue;
                int d=start+j*(divisions+1)+i,a=d-divisions-2,b=a+1,e=d-1;
                foreach(int index in new[]{a,b,d,a,d,e})mesh.TriangleIndices.Add(index);
            }
        }
        mesh.Freeze();return mesh;
    }
}

public partial class Plan
{
    public List<QuakePatch> Patches {get;set;}=[];
    public bool Quake3Format {get;set;}
}

internal sealed partial class Project3DPane
{
    private readonly ModelVisual3D patchModel=new();
    private readonly Dictionary<GeometryModel3D,string> patchModels=new();
    private readonly HashSet<string> selectedPatches=new();
    private readonly HashSet<B3> patchPoints=new();
    private Dictionary<string,QuakePatch> patchChanges=new();
    private Dictionary<string, (QuakePatch Patch, BitmapSource? Image, GeometryModel3D Surface)> cachedPatchSurfaces = new();
    private void DrawPatches()
    {
        if(Parent==null){RedrawEdit();return;}
        if(!viewport.Children.Contains(patchModel))viewport.Children.Add(patchModel);
        var group=new Model3DGroup();patchModels.Clear();
        var next = new Dictionary<string, (QuakePatch Patch, BitmapSource? Image, GeometryModel3D Surface)>();
        foreach(var original in host.Document.Patches)
        {
            var patch=patchChanges.GetValueOrDefault(original.Id,original);
            var image=MaterialLibrary.Image(host.Document,patch.Material);
            if (!cachedPatchSurfaces.TryGetValue(patch.Id, out var cached) ||
                !(cached.Patch == patch || cached.Patch.Material == patch.Material && cached.Patch.Rows == patch.Rows &&
                    cached.Patch.Columns == patch.Columns && cached.Patch.Points.SequenceEqual(patch.Points)) ||
                !ReferenceEquals(cached.Image, image))
            {
                Brush brush = image == null ? EditorCanvas.Brush("#8499AC") :
                    new ImageBrush(image) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0,0,1,1) };
                cached = (patch, image, Model(patch.Mesh(), brush));
            }
            next[patch.Id] = cached;
            patchModels[cached.Surface] = patch.Id;
            group.Children.Add(cached.Surface);
        }
        cachedPatchSurfaces = next;
        group.Freeze();patchModel.Content=group;RedrawEdit();
    }
    internal void CreatePatch()
    {
        var face=SurfaceSelection.Select(p=>p.Side).FirstOrDefault(s=>s.Points.Count==4);
        var corners=face?.Points;
        if(corners==null)
        {
            var o=host.Canvas.Center.Snap(host.Document.Grid);double z=host.Document.LevelZ(host.Document.ActiveLevel),w=host.Document.Grid*2;
            corners=[new(o.X-w,o.Y-w,z),new(o.X+w,o.Y-w,z),new(o.X+w,o.Y+w,z),new(o.X-w,o.Y+w,z)];
        }
        var points=new List<PatchPoint>();
        for(int y=0;y<3;y++)for(int x=0;x<3;x++)
        {
            double u=x*.5,v=y*.5;
            var a=corners[0]+(corners[1]-corners[0])*u;var b=corners[3]+(corners[2]-corners[3])*u;
            points.Add(new(a+(b-a)*v,new(u,v)));
        }
        var patch=new QuakePatch(Guid.NewGuid().ToString("N"),host.Document.ActiveLevel,face?.UV.Material??"common/caulk",3,3,points);
        host.Mutate(()=>{host.Document.Patches.Add(patch);host.Document.Quake3Format=true;}, createsObjects:true);
        selectedPatches.Clear();selectedPatches.Add(patch.Id);patchPoints.Clear();DrawPatches();host.UpdateCameraButtons();
    }
    internal void ResizePatches(bool rows,bool grow)
    {
        var selected=host.Document.Patches.Where(p=>selectedPatches.Contains(p.Id)).ToList();
        if(selected.Count==0 || selected.Any(p=>p.Rows!=selected[0].Rows || p.Columns!=selected[0].Columns))return;
        var changes=selected.Select(p=>p.Resize(rows,grow)).ToDictionary(p=>p.Id);
        CommitPatches(changes);patchPoints.Clear();
    }
    private void CommitPatches(Dictionary<string,QuakePatch> changes, Action? beforeEdit = null)
    {
        if(changes.Count==0 || changes.Values.Any(p=>!p.Valid))return;
        host.Mutate(() =>
        {
            beforeEdit?.Invoke();
            var patches = host.Document.Patches;
            for (int i = 0; i < patches.Count; i++)
                if (changes.TryGetValue(patches[i].Id, out var next)) patches[i] = next;
        });
        patchChanges.Clear(); DrawPatches();
    }
    private bool BeginPatch(Point p,ModifierKeys mods)
    {
        var selected=host.Document.Patches.Where(q=>selectedPatches.Contains(q.Id));
        var nearest=selected.SelectMany(q=>q.Points).Where(q=>Project(q.Position) is Point px && (px-p).Length<=8)
            .OrderBy(q=>(Project(q.Position)!.Value-p).Length).ThenBy(q=>(q.Position-Eye).Length).FirstOrDefault();
        if(nearest!=null)
        {
            anchor=nearest.Position;
            if(!Has(mods,ModifierKeys.Control) && !patchPoints.Contains(anchor))patchPoints.Clear();
            if(Has(mods,ModifierKeys.Control) && patchPoints.Contains(anchor))patchPoints.Remove(anchor);else patchPoints.Add(anchor);
            gesture=Gesture.PatchHandle;RedrawEdit();return true;
        }
        string? id=null;
        if(planProjection)
        {
            var xy=host.Canvas.World(p);
            id=host.Document.Patches.LastOrDefault(q=>Plan.Inside(xy,MapExporter.Hull(q.Points.Select(pt=>host.Canvas.PlanAxes.Project(pt.Position)))))?.Id;
        }
        else if (gpu != null) id = PickGpuPatch(p);
        else
        {
            double distance=double.PositiveInfinity;
            VisualTreeHelper.HitTest(viewport,null,result=>{
                if(result is RayMeshGeometry3DHitTestResult ray && ray.DistanceToRayOrigin<distance && ray.ModelHit is GeometryModel3D m && patchModels.TryGetValue(m,out var hit))
                {id=hit;distance=ray.DistanceToRayOrigin;}
                return HitTestResultBehavior.Continue;
            },new PointHitTestParameters(p));
        }
        if(!Has(mods,ModifierKeys.Control)){patchPoints.Clear();selectedPatches.Clear();}
        if(id!=null && !selectedPatches.Add(id))selectedPatches.Remove(id);
        host.RefreshModifierSelection();
        host.UpdateCameraButtons();
        RedrawEdit();return true;
    }
    private void DragPatch(Point p,ModifierKeys mods)
    {
        var d=MouseDelta(p,anchor,mods);
        patchChanges=host.Document.Patches.Where(q=>selectedPatches.Contains(q.Id) && q.Points.Any(pt=>patchPoints.Contains(pt.Position)))
            .ToDictionary(q=>q.Id,q=>q with {Points=q.Points.Select(pt=>patchPoints.Contains(pt.Position)?pt with {Position=pt.Position+d}:pt).ToList()});
        DrawPatches();
    }
    private void PatchOverlay(DrawingContext dc)
    {
        foreach(var original in host.Document.Patches)
        {
            bool edit=ActiveTool==EditorTool.Patch3D && selectedPatches.Contains(original.Id);if(!edit&&!planProjection)continue;
            var q=patchChanges.GetValueOrDefault(original.Id,original);
            var pen=new Pen(EditorCanvas.Brush(edit?"#84DAC9":"#879AAC"),1);
            for(int r=0;r<q.Rows;r++)for(int c=0;c<q.Columns;c++)
            {
                if(Project(q.At(r,c).Position) is not Point a)continue;
                if(r+1<q.Rows && Project(q.At(r+1,c).Position) is Point b)dc.DrawLine(pen,a,b);
                if(c+1<q.Columns && Project(q.At(r,c+1).Position) is Point e)dc.DrawLine(pen,a,e);
                if(edit)dc.DrawEllipse(patchPoints.Contains(original.At(r,c).Position)?Brushes.Orange:Brushes.Ivory,null,a,3.5,3.5);
            }
        }
    }
}

