// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Coat;

internal sealed partial class Project3DPane
{
    internal bool HasBrushObjects=>objects.Count>0;
    private B3? pivot3;
    private B3 dragPivot,dragHandle,extentLow,extentHigh,grip;
    private int ringAxis=-1;
    private double liveAngle;
    internal int RotationAxis {get;set;}=2;
    internal double AngleStep {get;set;}=15;
    internal double NumericAngle {get;set;}=15;
    internal B3 NumericFactors {get;set;}=new(1,1,1);
    internal B3 Pivot { get=>pivot3 ?? BoundsCenter; set { pivot3=value; RedrawEdit(); } }
    internal void CenterPivot() {pivot3=null;RedrawEdit();}
    private (B3 Lo,B3 Hi) Bounds3()
    {
        var pts=Objects.SelectMany(b=>b.Corners).ToArray();
        return pts.Length==0 ? (default,default) : (new(pts.Min(p=>p.X),pts.Min(p=>p.Y),pts.Min(p=>p.Z)),
            new(pts.Max(p=>p.X),pts.Max(p=>p.Y),pts.Max(p=>p.Z)));
    }
    internal B3? CustomPivot => pivot3;
    internal bool HasMirrorPatches => ActiveTool == EditorTool.Patch3D && selectedPatches.Count > 0;
    internal void MirrorBrushSelection(int axis)
    {
        Refresh();
        ObserveBrushSelection();
        var normal = B3.Axis(axis);
        if (HasMirrorPatches)
        {
            var patches = host.Document.Patches.Where(p => selectedPatches.Contains(p.Id)).ToList();
            var points = patches.SelectMany(p => p.Points).Select(p => p.Position.At(axis)).ToArray();
            if (points.Length == 0) return;
            double center = pivot3?.At(axis) ?? (points.Min() + points.Max()) * .5;
            var changes = patches.ToDictionary(p => p.Id, p => p with {
                Points = Enumerable.Range(0, p.Rows).SelectMany(row => Enumerable.Range(0, p.Columns)
                    .Select(col => p.At(row, p.Columns - 1 - col))).Select(pt => pt with {
                        Position = pt.Position + normal * (2 * (center - pt.Position.At(axis)))
                    }).ToList() });
            CommitPatches(changes);
            patchPoints.Clear();
            return;
        }
        double pivot = Pivot.At(axis);
        var edits = Objects.ToDictionary(b => b.Id, b => new List<SolidBrush> {
            BrushGeometry.Transform(b, p => p + normal * (2 * (pivot - p.At(axis))), true)
        });
        ApplyEdits(edits);
    }

    private B3 BoundsCenter { get {var (a,b)=Bounds3();return (a+b)*.5;} }
    private static B3 Multiply(B3 a,B3 b)=>new(a.X*b.X,a.Y*b.Y,a.Z*b.Z);
    private double UnitsPerPixel(B3 at) => planProjection ? 1/host.Canvas.Zoom : Math.Max(.01, UnitsPerScreenPixel(CameraDepth(at)));
    private IEnumerable<B3> Ring(B3 center,int axis)
    {
        double r=UnitsPerPixel(center)*49;
        for(int i=0;i<=64;i++)
        {
            double t=i*Math.PI/32;
            yield return center+(B3.Axis((axis+1)%3)*Math.Cos(t)+B3.Axis((axis+2)%3)*Math.Sin(t))*r;
        }
    }
    private int HitRing(Point cursor,B3 center)
    {
        int result=-1;double best=7;
        foreach(int axis in planProjection ? new[]{EditingNormal.Major}:new[]{0,1,2})
        {
            Point? last=null;
            foreach(var world in Ring(center,axis))
            {
                var pt=Project(world);
                if(pt is Point b && last is Point a)
                {
                    var v=b-a; double t=v.LengthSquared>.0001 ? Math.Clamp(Vector.Multiply(cursor-a,v)/v.LengthSquared,0,1):0;
                    double d=(cursor-(a+v*t)).Length; if(d<best) {result=axis;best=d;}
                }
                last=pt;
            }
        }
        return result;
    }
    private IEnumerable<(B3 P,B3 Sign)> ScaleGrips(B3 lo,B3 hi)
    {
        var mid=(lo+hi)*.5;var half=(hi-lo)*.5;
        for(int x=-1;x<=1;x++) for(int y=-1;y<=1;y++) for(int z=-1;z<=1;z++)
        {
            var sign=new B3(x,y,z);if(sign==default || planProjection && sign.Dot(EditingNormal)!=0) continue;
            yield return(mid+Multiply(half,sign),sign);
        }
    }
    private bool BeginManipulator(Point p)
    {
        if(objects.Count==0 || host.Canvas.Transform==TransformKind.Translation) return false;
        (extentLow,extentHigh)=Bounds3(); dragPivot=Pivot; ringAxis=-1;
        if(host.Canvas.Transform==TransformKind.Rotation)
        {
            if(Project(dragPivot) is Point center && (p-center).Length<=7) ringAxis=3;
            else ringAxis=HitRing(p,dragPivot);
            if(ringAxis<0) return false;
        }
        else
        {
            var hit=ScaleGrips(extentLow,extentHigh).Where(g=>Project(g.P) is Point pos && (p-pos).Length<=9)
                .OrderBy(g=>(p-Project(g.P)!.Value).Length).ThenBy(g=>(g.P-Eye).Length).FirstOrDefault();
            if(hit.Sign==default) return false;
            grip=hit.Sign; dragHandle=hit.P;
        }
        anchor=dragPivot; liveAngle=0; gesture=Gesture.Gizmo; return true;
    }
    private B3 MouseDelta(Point p,B3 origin,ModifierKeys mods)
    {
        if(!planProjection && Has(mods,ModifierKeys.Alt)) return B3.Axis(2)*Along(B3.Axis(2),p);
        if(PlanePoint(start,origin,EditingNormal) is not B3 a || PlanePoint(p,origin,EditingNormal) is not B3 b) return default;
        return GridSnap ? (b-a).Snap(host.Document.Grid) : b-a;
    }
    private double RingAngle(Point p,B3 center,int axis)
    {
        var n=B3.Axis(axis);
        if(PlanePoint(start,center,n) is {} a && PlanePoint(p,center,n) is {} b)
        {
            a-=center;b-=center;
            if(a.Length>.001 && b.Length>.001) return Math.Atan2(n.Dot(a.Cross(b)),a.Dot(b))*180/Math.PI;
        }
        return p.X-start.X;
    }
    private void PreviewTransform(Func<B3,B3> map)
    {
        proposals.Clear();
        foreach(var b in Objects) {var next=BrushGeometry.Transform(b,map,TextureLock);if(!BrushGeometry.Valid(next)){proposals.Clear();break;} proposals[b.Id]=[next];}
        DrawGhost(); RedrawEdit();
    }
    internal void NumericTransform(bool rotate)
    {
        if(objects.Count==0) return;
        var pivot=rotate?Pivot:BoundsCenter;
        PreviewTransform(p=>pivot+(rotate ? BrushGeometry.Rotate(p-pivot,B3.Axis(RotationAxis),NumericAngle*Math.PI/180):Multiply(p-pivot,NumericFactors)));
        if(proposals.Count>0) ApplyEdits(new(proposals));
    }
    private void DragManipulator(Point p,ModifierKeys mods)
    {
        if(host.Canvas.Transform==TransformKind.Rotation)
        {
            if(ringAxis==3) { Pivot=dragPivot+MouseDelta(p,dragPivot,mods);return; }
            liveAngle=Math.Round(RingAngle(p,dragPivot,ringAxis)/AngleStep)*AngleStep;
            PreviewTransform(v=>dragPivot+BrushGeometry.Rotate(v-dragPivot,B3.Axis(ringAxis),liveAngle*Math.PI/180));return;
        }
        var mid=(extentLow+extentHigh)*.5;
        var fixedPoint=Has(mods,ModifierKeys.Alt)? mid : mid+(mid-dragHandle);
        var radius=dragHandle-fixedPoint;
        double ProjectRatio(B3 vector)
        {
            if(Project(dragHandle) is not Point a || Project(dragHandle+vector) is not Point b || (b-a).LengthSquared<.01) return 1;
            return Math.Clamp(1+Vector.Multiply(p-start,b-a)/(b-a).LengthSquared,.01,1000);
        }
        double ratio=ProjectRatio(radius);
        var scale=new B3(grip.X!=0?ratio:1,grip.Y!=0?ratio:1,grip.Z!=0?ratio:1);
        if(planProjection && !Has(mods,ModifierKeys.Shift))
            scale=new(grip.X==0?1:ProjectRatio(new(radius.X,0,0)),grip.Y==0?1:ProjectRatio(new(0,radius.Y,0)),grip.Z==0?1:ProjectRatio(new(0,0,radius.Z)));
        if(Has(mods,ModifierKeys.Shift)) scale=new B3(ratio,ratio,ratio) + (planProjection ? B3.Axis(EditingNormal.Major)*(1-ratio) : default);
        PreviewTransform(v=>fixedPoint+Multiply(v-fixedPoint,scale));
    }
    private void DrawManipulators(DrawingContext dc)
    {
        bool sweep=ActiveTool==EditorTool.Sweep3D && surfaces.Count>0;
        if(!sweep && (ActiveTool!=EditorTool.Select || !ObjectMode || objects.Count==0 || host.Canvas.Transform==TransformKind.Translation)) return;
        if(sweep || host.Canvas.Transform==TransformKind.Rotation)
        {
            var center=sweep?SweepCenter+sweepDelta:Pivot;
            string[] colors=["#E36D64","#78CC79","#699FE9"];
            foreach(int axis in planProjection?new[]{EditingNormal.Major}:new[]{0,1,2})
            {
                var pen=new Pen(EditorCanvas.Brush(colors[axis]),2); Point? last=null;
                foreach(var v in Ring(center,axis)){var pt=Project(v);if(last is Point a && pt is Point b) dc.DrawLine(pen,a,b);last=pt;}
            }
            if(Project(center) is Point c)
            {
                dc.DrawEllipse(Brushes.White,new Pen(Brushes.Black,1),c,5,5);
                if(sweep) dc.DrawRectangle(Brushes.LimeGreen,new Pen(Brushes.Black,1),new Rect(c.X+56,c.Y-4,8,8));
                if(gesture==Gesture.Gizmo && ringAxis<3)
                    dc.DrawText(new FormattedText($"{liveAngle:0.#}°",L.Culture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),13,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip),c+new Vector(8,8));
            }
        }
        else
        {
            var (lo,hi)=Bounds3(); var pen=new Pen(EditorCanvas.Brush("#A9C6D4"),1);
            foreach(var (pt,sign) in ScaleGrips(lo,hi))
                if(Project(pt) is Point c)
                {
                    dc.DrawRectangle(EditorCanvas.Brush("#D6E7ED"),pen,new Rect(c.X-3,c.Y-3,6,6));
                    for(int axis=0;axis<3;axis++) if(sign.At(axis)==-1 && Project(pt+B3.Axis(axis)*(hi-lo).At(axis)) is Point other) dc.DrawLine(pen,c,other);
                }
        }
    }

    internal int SweepPath {get;set;}
    internal int SweepSegments {get;set;}=4;
    internal int SweepIterations {get;set;}=1;
    private B3 sweepDelta,sweepAngles,sweepStartDelta,sweepStartAngles;
    private double sweepScale=1,sweepStartScale;
    private List<SolidBrush> sweepPreview=[];
    private B3 SweepCenter=>BrushGeometry.Center(SurfaceSelection.SelectMany(f=>f.Side.Points));
    private bool BeginSweep(Point p)
    {
        if(surfaces.Count==0) return false;
        anchor=SweepCenter+sweepDelta;
        if(Project(anchor) is not Point c) return false;
        ringAxis=(p-(c+new Vector(60,0))).Length<9?4:(p-c).Length<=9?3:HitRing(p,anchor);
        if(ringAxis<0) return false;
        sweepStartDelta=sweepDelta;sweepStartAngles=sweepAngles;sweepStartScale=sweepScale;gesture=Gesture.SweepHandle;return true;
    }
    private void DragSweep(Point p,ModifierKeys mods)
    {
        if(ringAxis==3) sweepDelta=sweepStartDelta+MouseDelta(p,anchor,mods);
        else if(ringAxis==4) sweepScale=Math.Clamp(sweepStartScale+(p.X-start.X)/60,.05,8);
        else sweepAngles=sweepStartAngles+B3.Axis(ringAxis)*(Math.Round(RingAngle(p,anchor,ringAxis)/AngleStep)*AngleStep);
        UpdateSweep();
    }
    internal void ResetSweep() { sweepDelta=sweepAngles=default;sweepScale=1;sweepPreview.Clear();DrawGhost();RedrawEdit(); }
    internal void UpdateSweep()
    {
        sweepPreview.Clear();
        if(sweepDelta.Length<.01 || surfaces.Count==0) {DrawGhost();RedrawEdit();return;}
        var center=SweepCenter;
        foreach(var (key,side) in SurfaceSelection)
        {
            var owner=scene.First(b=>b.Id==key.Brush);
            B3 Section(B3 v,double t)
            {
                var n=side.Normal;var axial=sweepDelta.Dot(n);var lateral=sweepDelta-n*axial;
                var travel=sweepDelta*t;
                if(SweepPath==1 && lateral.Length>.001)
                {
                    double radius=sweepDelta.Dot(sweepDelta)/(2*lateral.Length);
                    double angle=2*Math.Atan2(lateral.Length,axial);
                    travel=n*(radius*Math.Sin(angle*t))+lateral.Unit*(radius*(1-Math.Cos(angle*t)));
                }
                else if(SweepPath==2) travel=n*(axial*t)+lateral*(t*t*(3-2*t));
                var offset=(v-center)*Math.Pow(sweepScale,t);
                for(int i=0;i<3;i++) offset=BrushGeometry.Rotate(offset,B3.Axis(i),sweepAngles.At(i)*t*Math.PI/180);
                return center+travel+offset;
            }
            var startRing=side.Points;
            for(int it=0;it<SweepIterations;it++)
            {
                var prev=startRing;
                for(int seg=1;seg<=SweepSegments;seg++)
                {
                    var next=startRing.Select(v=>Section(v,(double)seg/SweepSegments)).ToList();
                    var solid=BrushGeometry.Hull(prev.Concat(next),owner.Level,owner.Color,prior:[side]);
                    if(solid==null){sweepPreview.Clear();DrawGhost();RedrawEdit();return;}
                    sweepPreview.Add(solid);prev=next;
                }
                startRing=prev;
            }
        }
        DrawGhost(); RedrawEdit();
    }
    private void CommitSweep()
    {
        if(sweepPreview.Count==0)return;
        var solids=sweepPreview.ToArray();host.Mutate(()=>host.Document.Brushes.AddRange(solids),createsObjects:true);
        ResetSweep(); Refresh(); objects.Clear();objects.UnionWith(solids.Select(b=>b.Id));surfaces.Clear();PublishSelection();
        if (CanShowBrushEditWave) ShowBrushEditWave(solids.SelectMany(brush => brush.Sides).ToArray());
    }
}



public partial class MainWindow
{
    private void BrushTransformFields(System.Windows.Controls.Panel row,Project3DPane pane,bool rotate)
    {
        var fields=new List<System.Windows.Controls.TextBox>();
        var coords=rotate?pane.Pivot:pane.NumericFactors;
        for(int i=0;i<3;i++) fields.Add(ContextNumber(row,(rotate?"P":"")+"XYZ"[i],rotate?L.T("Pivot"):"XYZ"[i].ToString(),F(coords.At(i))));
        var apply=fields.ToList();
        if(rotate)
        {
            var axis=new System.Windows.Controls.ComboBox{ItemsSource=new[]{"X","Y","Z"},SelectedIndex=pane.RotationAxis,MinWidth=44};
            axis.SelectionChanged+=(_,_)=>pane.RotationAxis=axis.SelectedIndex;row.Children.Add(axis);
            apply.Add(ContextNumber(row,"°",L.T("Angle"),F(pane.NumericAngle)));
            var step=ContextNumber(row,"Δ°",L.T("Pas angulaire"),F(pane.AngleStep));
            ConfigureLiveNumber(step,L.T("Pas angulaire"),pane.AngleStep,.1,180,v=>pane.AngleStep=v);
            row.Children.Add(Button(L.T("Recentrer"),()=>{pane.CenterPivot();UpdateInspector();}));
        }
        row.Children.Add(ConfirmButton(L.T(rotate?"Appliquer la rotation":"Appliquer l’échelle"),()=>{
            double[] v=new double[apply.Count];
            for(int i=0;i<v.Length;i++) if(!Number(apply[i],out v[i]))return;
            var values=new B3(v[0],v[1],v[2]);
            if(rotate){pane.Pivot=values;pane.NumericAngle=v[3];}
            else {if(v.Any(n=>n<=0))return;pane.NumericFactors=values;}
            pane.NumericTransform(rotate);
        },apply.ToArray()));
    }
}
