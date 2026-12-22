// Coat — Epicteta Lupercal
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Coat;

internal sealed partial class Project3DPane
{
    private MouseButton navButton;
    private Point navOrigin;
    private bool navMoved,navOrbit;
    private B3? orbitPivot;
    // One octave of the slider doubles flight speed, including near the slow end.
    internal static readonly DependencyProperty FlightStopsProperty = DependencyProperty.Register(
        nameof(FlightStops), typeof(double), typeof(Project3DPane), new PropertyMetadata(0d,
            (d, _) => ((Project3DPane)d).FlightStopsChanged(),
            (_, v) => double.IsNaN((double)v) ? 0d : Math.Clamp((double)v, -2, 2)));
    private static readonly DependencyPropertyKey FlightMultiplierPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(FlightMultiplier), typeof(double), typeof(Project3DPane), new PropertyMetadata(1d));
    public static readonly DependencyProperty FlightMultiplierProperty = FlightMultiplierPropertyKey.DependencyProperty;
    public double FlightStops { get => (double)GetValue(FlightStopsProperty); set => SetCurrentValue(FlightStopsProperty, value); }
    public double FlightMultiplier => (double)GetValue(FlightMultiplierProperty);
    internal double FlightSpeed => ViewPreferences.StandardFlightSpeed * FlightMultiplier;
    internal void ChangeFlightSpeed(int wheelDelta) => FlightStops += Math.Log2(1.2) * wheelDelta / 120.0;
    private readonly Dictionary<Key, string> flightKeys = new();
    private long flightFrame;
    internal bool GridSnap {get;set;}=true;
    internal bool Flying => orbiting && navButton==MouseButton.Right && !navOrbit;
    private void StartNavigation(MouseButtonEventArgs e)
    {
        Focus(); navButton=e.ChangedButton; navOrigin=pointerLast=e.GetPosition(viewport); navMoved=false;
        navOrbit=navButton==MouseButton.Right && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
        orbitPivot=navOrbit?Pick(navOrigin)?.Point:null;
        orbiting=CaptureMouse();
    }
    private void UpdateNavigation(Point cursor)
    {
        if(!navMoved && Math.Abs(cursor.X-navOrigin.X)<SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(cursor.Y-navOrigin.Y)<SystemParameters.MinimumVerticalDragDistance) return;
        var oldEye=Eye;
        if(!navMoved && orbitPivot is B3 pivot)
        {
            var offset=Eye-pivot; target=pivot.Point; distance=Math.Max(4,offset.Length);
            azimuth=Math.Atan2(offset.Y,offset.X);elevation=Math.Asin(Math.Clamp(offset.Z/distance,-1,1));
        }
        navMoved=true; var delta=cursor-pointerLast;pointerLast=cursor;
        if(navButton==MouseButton.Middle)
        {
            Basis(out _,out var right,out var up);
            target=(B3.From(target)+(up*delta.Y-right*delta.X)*(UnitsPerPixel(B3.From(target))*host.Shortcuts.Views.PanSensitivity)).Point;
        }
        else
        {
            RotateCamera(delta);
            if(!navOrbit) target=oldEye.Point-CameraOffset();
        }
        UpdateCamera();
    }
    private void FinishNavigation(MouseButtonEventArgs e)
    {
        orbiting=false; ReleaseMouseCapture();
        if(navMoved || e.ChangedButton!=MouseButton.Right) return;
        var menu=new ContextMenu(); void Item(string name,Action action)
        {var item=new MenuItem {Header=L.T(name)};item.Click+=(_,_)=>action();menu.Items.Add(item);}
        if (ActiveTool != EditorTool.Select || !ConstructionMode || host.Canvas.Transform != TransformKind.Translation)
            Item("Quitter l’outil", () => TryDeactivateTool());
        Item("Cadrer la sélection 3D",()=>FrameSelection(false));
        if(objects.Count>0) Item("Dupliquer",()=>Nudge(default,true));
        if(surfaces.Count>0) Item("Face",host.OpenFaceInspector);
        menu.PlacementTarget=this;menu.IsOpen=true;
    }
    internal bool HandleFlightKey(Shortcut binding)
    {
        if (binding.Key == Key.None || boxDragging || gesture != Gesture.Idle || orbiting && !Flying || host.Shortcuts.Views.RequireRightButton && !Flying) return false;
        if (binding.Modifiers.HasFlag(ModifierKeys.Control) && binding.Key == Key.S)
        {
            if (flightKeys.Remove(Key.S) && flightKeys.Count == 0) StopFlight();
            return false;
        }
        var settings = host.Shortcuts;
        var layout = settings.ActiveLayout;
        var action = ShortcutSettings.FlightDefaults.Keys.FirstOrDefault(label => settings.Effective(label, layout) == binding);
        if (action == null && binding.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            var normal = binding with { Modifiers = binding.Modifiers & ~ModifierKeys.Shift };
            action = ShortcutSettings.FlightDefaults.Keys.FirstOrDefault(label => settings.Effective(label, layout) == normal);
        }
        if (action == null) return false;
        if (flightKeys.ContainsKey(binding.Key)) return true;
        if (flightKeys.Count == 0)
        {
            flightFrame = Stopwatch.GetTimestamp();
            CompositionTarget.Rendering += FlyFrame;
        }
        else AdvanceFlightToNow();
        flightKeys.Add(binding.Key, action);
        return true;
    }

    private void FlyFrame(object? sender, EventArgs e)
    {
        if (!IsKeyboardFocused || boxDragging || gesture != Gesture.Idle || orbiting && !Flying || host.Shortcuts.Views.RequireRightButton && !Flying)
        { StopFlight(); return; }

        AdvanceFlightToNow();
        foreach (var key in flightKeys.Keys.ToArray())
            if (!Keyboard.IsKeyDown(key)) flightKeys.Remove(key);
        if (flightKeys.Count == 0) StopFlight();
    }

    private void AdvanceFlightToNow()
    {
        var now = Stopwatch.GetTimestamp();
        AdvanceFlight(Math.Min(.05, Stopwatch.GetElapsedTime(flightFrame, now).TotalSeconds));
        flightFrame = now;
    }

    private void AdvanceFlight(double seconds) => AdvanceFlight(seconds, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));

    private void AdvanceFlight(double seconds, bool boost)
    {
        Basis(out var forward, out var right, out _);
        var delta = new B3();
        foreach (var action in flightKeys.Values)
            delta += action switch
            {
                "Vol avant" or "Vol avant (flèche)" => forward,
                "Vol arrière" or "Vol arrière (flèche)" => forward * -1,
                "Vol droite" or "Vol droite (flèche)" => right,
                "Vol gauche" or "Vol gauche (flèche)" => right * -1,
                "Vol haut" => B3.Axis(2),
                _ => B3.Axis(2) * -1
            };
        if (delta.Length < 1e-8) return;
        if (Flying) navMoved = true;
        double multiplier = ViewPreferences.LimitFlightMultiplier(FlightMultiplier * (boost ? 1.5 : 1));
        target = (B3.From(target) + delta.Unit * (ViewPreferences.StandardFlightSpeed * multiplier * seconds)).Point;
        UpdateCamera();
    }

    internal void StopFlight()
    {
        flightKeys.Clear();
        CompositionTarget.Rendering -= FlyFrame;
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        base.OnPreviewKeyUp(e);
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (flightKeys.ContainsKey(key))
        {
            AdvanceFlightToNow();
            flightKeys.Remove(key);
            if (flightKeys.Count == 0) StopFlight();
        }
    }
    private void CycleDepth(Point p,int direction)
    {
        var hits=scene.Select(b=>(b,dist:b.Sides.Select(s=>PlanePoint(p,s.Center,s.Normal) is {} q && OnFace(q,s)?CameraDepth(q):double.PositiveInfinity).Min()))
            .Where(x=>double.IsFinite(x.dist)).OrderBy(x=>x.dist).Select(x=>x.b).ToList();
        if(hits.Count==0)return;int index=hits.FindIndex(b=>objects.Contains(b.Id));
        index=index<0?0:(index+direction+hits.Count)%hits.Count;objects.Clear();objects.Add(hits[index].Id);surfaces.Clear();handles.Clear();PublishSelection();
    }
    internal bool HasPatchSelection => ActiveTool == EditorTool.Patch3D && selectedPatches.Count > 0;

    private IEnumerable<B3> SelectionPositions()
    {
        if (HasPatchSelection)
        {
            var controls = host.Document.Patches.Where(p => selectedPatches.Contains(p.Id))
                .SelectMany(p => p.Points.Select(point => point.Position));
            return patchPoints.Count == 0 ? controls : controls.Where(patchPoints.Contains);
        }
        if (surfaces.Count > 0) return SurfaceSelection.SelectMany(face => face.Side.Points);
        if (handles.Count > 0)
            return Handles().Where(handle => handles.Contains((handle.Brush, handle.Center))).SelectMany(handle => handle.Points);
        var canvas = host.Canvas;
        return scene.Where(brush => canvas.SelectedBrushes.Contains(brush.Id) || brush.Sources.Overlaps(canvas.SelectedFaces))
            .SelectMany(brush => brush.Corners).Concat(canvas.PlanSelectionPositions());
    }

    internal void FrameSelection(bool plan)
    {
        if (Parent != null && (document != host.Document || geometryRevision != host.Canvas.ProjectSceneRevision)) Refresh();
        ObserveBrushSelection();
        if (plan && !HasPatchSelection && surfaces.Count == 0 && handles.Count == 0)
        {
            host.Canvas.FrameSelection();
            return;
        }
        var points = SelectionPositions().ToArray();
        if (points.Length == 0) return;
        if (plan) { host.Canvas.FramePoints(points.Select(host.Canvas.PlanAxes.Project).ToArray()); return; }
        if (viewport.ActualWidth <= 0 || viewport.ActualHeight <= 0) return;

        var lo = new B3(points.Min(p => p.X), points.Min(p => p.Y), points.Min(p => p.Z));
        var hi = new B3(points.Max(p => p.X), points.Max(p => p.Y), points.Max(p => p.Z));
        var center = (lo + hi) * .5;
        Basis(out var forward, out var right, out var up);
        double tanX = PerspectiveSlope * .84;
        double tanY = tanX * viewport.ActualHeight / viewport.ActualWidth;
        double nearPadding = Math.Max(12, (hi - lo).Length * .005);
        double requiredDistance = points.Max(point =>
        {
            var offset = point - center;
            double fit = Math.Max(Math.Abs(right.Dot(offset)) / tanX, Math.Abs(up.Dot(offset)) / tanY);
            return (IsOrthographic ? nearPadding : Math.Max(nearPadding, fit)) - forward.Dot(offset);
        });
        StopFlight();
        target = center.Point;
        distance = Math.Max(4, requiredDistance);
        if (IsOrthographic)
        {
            double aspect = viewport.ActualWidth / viewport.ActualHeight;
            double extent = points.Max(point => Math.Max(Math.Abs(right.Dot(point - center)), Math.Abs(up.Dot(point - center)) * aspect));
            orthographicCamera.Width = Math.Max(OrthographicWidthAt(4), 2 * extent / .84);
        }
        UpdateCamera();
    }
    internal B3 StepDirection(string dir,bool plan)
    {
        Basis(out var f,out var r,out _);
        B3 MajorXY(B3 v)=>Math.Abs(v.X)>Math.Abs(v.Y)?new(Math.Sign(v.X),0,0):new(0,Math.Sign(v.Y),0);
        var right=plan?B3.Axis(0):MajorXY(r);var forward=plan?B3.Axis(1):MajorXY(f);
        return dir switch{"droite"=>right,"gauche"=>right*(-1),"avant"=>forward,"arrière"=>forward*(-1),"haut"=>B3.Axis(2),_=>B3.Axis(2)*(-1)};
    }
    internal void Nudge(B3 dir,bool copy)
    {
        var delta=dir*host.Document.Grid;
        if(ActiveTool==EditorTool.Sweep3D){sweepDelta+=delta;UpdateSweep();return;}
        if(surfaces.Count>0 && !copy && handles.Count==0)
        {
            if(dir.Z!=0) ApplySurfaces(s=>s.UV.Turn(s.UV.Rotation+dir.Z*AngleStep,s.Normal));
            else ApplySurfaces(s=>s.UV with {OffsetU=s.UV.OffsetU+dir.X,OffsetV=s.UV.OffsetV+dir.Y});
            return;
        }
        if(copy)
        {
            var identifiers=Objects.ToDictionary(b=>b.Id,b=>Guid.NewGuid().ToString("N"));
            if(identifiers.Count==0)return;
            var clones=Objects.Select(b=>BrushGeometry.Transform(b,p=>p+delta,TextureLock) with {Id=identifiers[b.Id]}).ToList();
            CommitClones(clones,identifiers);return;
        }
        var edits=new Dictionary<string,List<SolidBrush>>();
        var centers=handles.Select(h=>h.Center).ToHashSet();
        var selected=Handles().Where(h=>centers.Contains(h.Center)).ToLookup(h=>h.Brush);
        foreach(var b in Objects)
        {
            if(handles.Count==0){edits[b.Id]=[BrushGeometry.Transform(b,p=>p+delta,TextureLock)];continue;}
            var vertices=selected[b.Id].SelectMany(h=>h.Points).ToHashSet();if(vertices.Count==0)continue;
            var next = BrushGeometry.Deform(b, p => vertices.Contains(p) ? p + delta : p, UvLock);
            if (next == null) return;
            edits[b.Id] = [next];
        }
        var movedHandles=handles.Select(h=>(h.Brush,h.Center+delta)).ToList();ApplyEdits(edits);
        foreach(var h in movedHandles) handles.Add(h);RedrawEdit();
    }
}

public partial class MainWindow
{
    private (GridLength Left,GridLength Right)? splitBeforeMax;
    private void MaximizePane(bool plan)
    {
        if(dualLayout!=DualLayout.Split || viewArea?.ColumnDefinitions.Count!=3)
        { var w=Window.GetWindow(plan?(FrameworkElement)Canvas:projectPane!); if(w!=null)w.WindowState=w.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;return;}
        var col=viewArea.ColumnDefinitions;
        if(splitBeforeMax is {} saved)
        {
            col[0].MinWidth=col[2].MinWidth=190;col[0].Width=saved.Left;col[2].Width=saved.Right;col[1].Width=new(6);
            if (rts != null) Grid.SetColumn(rts.ProgressOverlay, 0);
            splitBeforeMax=null;return;
        }
        int other=Grid.GetColumn(plan?planPane!:projectPane!)==0?2:0;
        splitBeforeMax=(col[0].Width,col[2].Width);col[other].MinWidth=0;col[other].Width=new(0);col[1].Width=new(0);
        if (rts != null) Grid.SetColumn(rts.ProgressOverlay, 2 - other);
    }
    private bool RouteBrushCommand(Project3DPane pane,string? action,bool plan,bool repeat)
    {
        if(action==null || plan && action=="Brush convexe")return false;
        if(action.StartsWith("Pas ",StringComparison.Ordinal)||action.StartsWith("Copie ",StringComparison.Ordinal))
        { if(!pane.HasBrushObjects) return false;var name=action.Split(' ');pane.Nudge(pane.StepDirection(name[1],plan),name[0]=="Copie");return true;}
        switch(action)
        {
            case "Grouper":
            case "Dissocier":
                if (!repeat)
                {
                    if (action == "Grouper") GroupSelection();
                    else UngroupSelection();
                    if (!plan) pane.Focus();
                }
                break;
            case "Différence":
                if (!repeat && CanUseBrushCutter) pane.SubtractSelectedBrush();
                break;
            case "Modificateurs": ShowInspectorPage(InspectorPage.Modifiers); break;
            case "Ouvrir les attributs de face": OpenFaceInspector();break;
            case "Exporter en OBJ…" when !plan:
                if (!repeat) ExportObj();
                break;
            case "Quitter l’outil": pane.TryDeactivateTool();break;
            case "Cadrer la sélection 3D": pane.FrameSelection(plan);break;
            case "Maximiser la vue": if(!repeat)MaximizePane(plan);break;
            case ShortcutSettings.CycleClipAction:
                if (pane.ActiveTool != EditorTool.Clip3D) return false;
                if (!repeat) pane.ClipMode = (pane.ClipMode + 1) % 3;
                break;
            case "Verrouiller les UV": if (!repeat) ToggleTextureLock(components: true); break;
            case "Verrouiller les textures": if (!repeat) ToggleTextureLock(components: false); break;
            case "Magnétisme de grille": pane.GridSnap=!pane.GridSnap;break;
            case "Désélectionner / annuler le geste":
                if (plan && Canvas.Tool != EditorTool.Select) return false;
                if (!pane.BrushKey(Key.Escape)) return false;
                if (plan) Canvas.Focus();
                return true;
            case "Confirmer": return (repeat && pane.ActiveTool == EditorTool.Clip3D) || pane.BrushKey(Key.Enter);
            case "Supprimer":case "Supprimer (alternatif)":return pane.BrushKey(Key.Delete);
            case "Annuler": Undo();break;
            case "Rétablir": Redo();break;
            case "Dupliquer": if(!pane.HasBrushObjects)return false;pane.Nudge(default,true);break;
            case "Copier": if(!pane.HasBrushObjects)return false;CopySelection();break;
            case "Coller": PasteSelection();break;
            case "Coller aux coordonnées d’origine": PasteSelection(true);break;
            case "Couper": if(!pane.HasBrushObjects)return false;CutSelection();break;
            case "Grille visible": Canvas.ShowGrid=!Canvas.ShowGrid; Canvas.InvalidateVisual();pane.Observe();break;
            case "Sélection de points": case "Sélection d’arêtes": case "Sélection de zones":
                SelectProjectMode(pane,action=="Sélection de points"?SelectionMode.Vertex:action=="Sélection d’arêtes"?SelectionMode.Edge:SelectionMode.Face);break;
            case "Translation":case "Rotation":case "Échelle":
                pane.SetObjectMode(true);SelectViewTransform(action=="Translation"?TransformKind.Translation:action=="Rotation"?TransformKind.Rotation:TransformKind.Scale,pane); break;
            case "Brush convexe":case "Coupe":case "Cisaillement":case "Balayage":case "Points de contrôle":
                var tool=action switch{"Brush convexe"=>EditorTool.Brush3D,"Coupe"=>EditorTool.Clip3D,"Cisaillement"=>EditorTool.Shear3D,"Points de contrôle"=>EditorTool.Patch3D,_=>EditorTool.Sweep3D};
                if(!repeat) {if(pane.ActiveTool==tool)DefaultBrushTool();else if (!toolButtons.TryGetValue(tool, out var button) || button.IsEnabled) SetProjectTool(pane,tool);}break;
            default:return false;
        }
        if(plan && action!="Brush convexe")Canvas.Focus();return true;
    }
}

