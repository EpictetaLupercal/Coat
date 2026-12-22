// Coat — Epicteta Lupercal
using Coat;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

internal static class PlacementProbe
{
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    internal static void Run(string output, bool baseline,bool editingOnly=false)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new MainWindow { TestMode = true, Width = 1400, Height = 860, Left = 10, Top = 10,
            WindowStartupLocation = WindowStartupLocation.Manual };
        var plan = new Plan { Grid = 32 };
        plan.Polygon([new(-128,-128), new(128,-128), new(128,128), new(-128,128)]);
        var face = plan.Faces().Single();
        plan.Fills[face.Key] = "#80979D"; plan.VolumeHeights[face.Key] = 96;
        var results = new List<string>();
        GetCursorPos(out var original);
        try
        {
            host.Show(); host.LoadDocument(plan, ""); host.SetTool(EditorTool.Select);
            var layout = typeof(MainWindow).GetMethod("SetDualLayout", Hidden)!;
            void Layout(string value)
            {
                layout.Invoke(host, [Enum.Parse(layout.GetParameters()[0].ParameterType,value)]);
                host.UpdateLayout(); Pump();
            }
            Layout("Split");
            var pane=(FrameworkElement)typeof(MainWindow).GetField("projectPane",Hidden)!.GetValue(host)!;
            var type=pane.GetType();
            var viewport=(Viewport3D)type.GetField("viewport",Hidden)!.GetValue(pane)!;
            var faces=(IList)type.GetField("surfaces",Hidden)!.GetValue(pane)!;
            void Tool(EditorTool tool)
            {
                typeof(MainWindow).GetMethod("SetProjectTool",Hidden)!.Invoke(host,[pane,tool]);
                Pump();
            }
            void Check(bool ok,string label)
            {
                results.Add((ok?"PASS ":"FAIL ")+label); File.WriteAllLines(Path.Combine(output,"placement.txt"),results);
                if(!ok && !baseline) throw new InvalidOperationException(label);
            }
            bool planInput=false;
            Point Screen(B3 p) => planInput ? host!.Canvas.PointToScreen(host.Canvas.Screen(new V2(p.X,p.Y))) : viewport!.PointToScreen((Point)type!.GetMethod("Project",Hidden)!.Invoke(pane,[p])!);
            void PlaceCursor(B3 p)
            {
                var w=Window.GetWindow(pane)!; var handle=new WindowInteropHelper(w).Handle;
                var point=Screen(p);var xy=new Pixel { X=(int)Math.Round(point.X),Y=(int)Math.Round(point.Y) };
                if(GetForegroundWindow()!=handle || GetAncestor(WindowFromPoint(xy),2)!=handle)
                    throw new InvalidOperationException($"Window {handle} foreground {GetForegroundWindow()} pixel {xy.X},{xy.Y} owner {GetAncestor(WindowFromPoint(xy),2)}");
                SetCursorPos(xy.X,xy.Y);Pump();
            }
            void Mouse(B3 from,B3 to,bool shift=false,bool ctrl=false,bool escape=false,B3? lateShift=null)
            {
                var w=Window.GetWindow(pane)!;
                for(int retry=0;retry<5;retry++)
                {
                    var foregroundThread = GetWindowThreadProcessId(GetForegroundWindow(), out _);
                    var ownThread = GetCurrentThreadId();
                    bool joined = foregroundThread != ownThread && AttachThreadInput(ownThread, foregroundThread, true);
                    try { w.Topmost = true; w.Activate(); SetForegroundWindow(new WindowInteropHelper(w).Handle); }
                    finally { if (joined) AttachThreadInput(ownThread, foregroundThread, false); }
                    Pump();
                    if(GetForegroundWindow()==new WindowInteropHelper(w).Handle)break;
                }
                PlaceCursor(from);
                if(shift) keybd_event(0x10,0,0,0);
                if(ctrl) keybd_event(0x11,0,0,0);
                try
                {
                    Pump(); mouse_event(2,0,0,0,0);
                    try
                    {
                        Pump(); if(lateShift is B3 first){PlaceCursor(first);keybd_event(0x10,0,0,0);Pump();} if(to!=from) PlaceCursor(to);
                        if(escape){if(ctrl){keybd_event(0x11,0,2,0);Pump();}keybd_event(0x1B,0,0,0);keybd_event(0x1B,0,2,0);Pump();}
                    }
                    finally {mouse_event(4,0,0,0,0);Pump();}
                }
                finally
                {
                    if(ctrl) keybd_event(0x11,0,2,0);
                    if(shift || lateShift!=null) keybd_event(0x10,0,2,0);
                    Pump();
                }
            }
            var toolbar = (Border)type.GetField("toolbar",Hidden)!.GetValue(pane)!;
            var row = (DockPanel)((ScrollViewer)toolbar.Child).Content;
            if (!baseline)
            {
                var names = row.Children.OfType<Button>().Take(7).Select(AutomationProperties.GetName);
                Check(names.SequenceEqual(new[]{"Select","Clip Tool","Shear Tool","Sweep Tool","Control Point Tool","Box","Brush Tool"}),
                    "The 3D toolbar groups selection, construction and modification in the requested order");
            }
            (double Floor,double Ceiling) Range(SolidBrush b)
            {
                var zs=b.Sides.SelectMany(s=>s.Points).Select(p=>p.Z).ToArray();return(zs.Min(),zs.Max());
            }
            if(!editingOnly)
            {
            var top=new B3(-32,32,96);var wall=new B3(0,-128,48);
            foreach(string config in new[]{"Split","Detached"})
            {
                Layout(config);Tool(EditorTool.Select);
                if (!baseline) typeof(MainWindow).GetMethod("SelectProjectMode",Hidden)!.Invoke(host,[pane,Coat.SelectionMode.Face]);
                Mouse(top,top,true);Check(faces.Count==1 && faces[0]!.ToString()!.Contains("top"),config+" Shift-click selects the top surface");
                Mouse(wall,wall,true,true);Check(faces.Count==2,config+" Ctrl+Shift-click adds the front wall");
                System.Threading.Thread.Sleep((int)GetDoubleClickTime()+30);
                Mouse(wall,wall,true,true);Check(faces.Count==1,config+" Ctrl+Shift-click removes the front wall");
                Tool(EditorTool.Shapes); Mouse(wall,wall,true);
                Check(faces.Count==1 && !faces[0]!.ToString()!.Contains("top"),config+" Shift-click selects a different surface with the box tool active");
            }
            Layout("Split");Tool(EditorTool.Shapes);
            var start=new B3(-64,-64,96);var end=new B3(64,64,96);
            Mouse(start,end);
            Check(host.Document.Brushes.Count==1,"Releasing the mouse commits the first stacked brush");
            if(host.Document.Brushes.Count!=1)return;
            Check(Range(host.Document.Brushes[0])==(96,128),"The first block rests on the original top and is one 32-unit step high");
            typeof(MainWindow).GetMethod("SetGrid",Hidden)!.Invoke(host,[16]);Pump();
            // Start just inside the old footprint so snapping reaches the exact same two corners.
            Mouse(new(-59,-59,128),new(60,60,128));
            Check(host.Document.Brushes.Count==2 && Range(host.Document.Brushes[^1])==(128,144),"A second, identical footprint stacks directly above at the new 16-unit step");
            var xs=host.Document.Brushes.Select(b=>b.Sides.SelectMany(s=>s.Points).Select(p=>p.X).ToHashSet()).ToArray();
            Check(xs[0].SetEquals(xs[1]),"Both stacked boxes have matching snapped X coordinates");
            Mouse(new(0,0,144),new(0,0,144));
            Mouse(new(-32,-32,144),new(32,32,144),escape:true);
            Check(host.Document.Brushes.Count==2,"A click and a cancelled drag create no additional brush");
            host.Undo();Pump();Check(host.Document.Brushes.Count==1,"A single Undo removes only the last completed placement");
            host.Redo();Pump();Check(host.Document.Brushes.Count==2,"Redo restores the second box");
            var path=Path.Combine(output,"stacked.coat"); File.WriteAllText(path,host.Document.Serialize());
            Check(MapExporter.Export(Plan.Parse(File.ReadAllText(path))).BrushCount==3,"The reopened project exports the support and both boxes as three brushes");
            Tool(EditorTool.Select);
            Mouse(new(0,0,144),new(0,0,144),true);
            Check(faces.Count==1 && faces[0]!.ToString()!.Contains(host.Document.Brushes[^1].Id) &&
                typeof(MainWindow).GetField("inspectorPage",Hidden)!.GetValue(host)!.ToString()=="Face",
                "Shift-click on the topmost native box selects its own face and opens the Face inspector");
            Tool(EditorTool.Shapes);
            var context=(Border)typeof(MainWindow).GetField("projectContextBar",Hidden)!.GetValue(host)!;
            var field=Find<TextBox>(context).Single();
            field.Text="16+8";
            Mouse(new(-16,-16,144),new(16,16,144));
            Check(host.Document.Brushes.Count==3 && Range(host.Document.Brushes[^1])==(144,168),
                "The height field accepts a custom expression and the block commits on release");
            var match=Find<Button>(context).Single(b=>AutomationProperties.GetName(b)=="Match grid height");
            match.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump();
            Check(Find<TextBox>(context).Single().Text=="16","The grid-height button relinks the height field");
            host.LoadDocument(new Plan { Grid=32 },""); Pump(); Tool(EditorTool.Shapes);
            Mouse(new(64,-64,0),new(-64,64,0));
            Check(host.Document.Brushes.Count==1 && Range(host.Document.Brushes.Single())==(0,32) &&
                MapExporter.Export(host.Document).BrushCount==1,"A reverse drag on an empty grid creates a valid 32-unit box");
            Tool(EditorTool.Brush3D);
            Mouse(new(-32,-32,32),new(32,32,32));
            Check(host.Document.Brushes.Count==1,"Drawing a freeform base keeps it as a construction preview");
            Mouse(new(0,0,32),new(0,0,64),shift:true);
            Check(host.Document.Brushes.Count==1,"The extruded hull remains a preview before Enter");
            keybd_event(0x0D,0,0,0);keybd_event(0x0D,0,2,0);Pump();
            Check(host.Document.Brushes.Count==2 && Range(host.Document.Brushes[^1])==(32,64),
                "Enter after a Shift-drag extrusion creates one new solid above the base");
            var cap=new B3(0,0,64);
            Mouse(cap,cap,shift:true);
            Check(faces.Count==1 && faces[0]!.ToString()!.Contains(host.Document.Brushes[^1].Id),
                "A simple Shift-click still selects a surface with the freeform tool active");

            }
            host.Shortcuts.Bindings=ShortcutSettings.TrenchBroomBindings();
            void KeyPress(byte key,bool ctrl=false,bool shift=false)
            {
                if(ctrl)keybd_event(0x11,0,0,0);if(shift)keybd_event(0x10,0,0,0);
                try{keybd_event(key,0,0,0);keybd_event(key,0,2,0);Pump();}
                finally{if(shift)keybd_event(0x10,0,2,0);if(ctrl)keybd_event(0x11,0,2,0);Pump();}
            }
            host.LoadDocument(new Plan{Grid=32},"");Pump();Tool(EditorTool.Select);KeyPress(0x1B,shift:true);
            Mouse(new(-128,-128,0),new(128,128,0));
            Check(host.Document.Brushes.Count==1 && Range(host.Document.Brushes[0])==(0,32),"Default tool creates a floor by dragging in an empty project");
            Mouse(new(-32,-32,32),new(32,32,32));
            Check(host.Document.Brushes.Count==2 && Range(host.Document.Brushes[^1])==(32,64),"Default tool builds a pillar on the floor without changing tools");
            var pillarId=host.Document.Brushes[^1].Id;
            double MinX(string id)=>host.Document.Brushes.Single(b=>b.Id==id).Sides.SelectMany(s=>s.Points).Min(v=>v.X);
            var center=new B3(0,0,64);Mouse(center,center);
            Mouse(center,new(64,0,64));
            Check(MinX(pillarId)==32,"Drag from an already selected pillar moves that same solid");
            Mouse(new(64,0,64),new(64,64,64),ctrl:true);
            Check(host.Document.Brushes.Count==3 && MinX(pillarId)==32,"Ctrl-drag duplicates and selects the translated copy");
            var copyId=host.Document.Brushes[^1].Id; var copyTop=new B3(64,64,64);
            var pieces=host.Document.Brushes.Select(b=>b.Id).ToArray();
            Mouse(copyTop,new(96,64,64),ctrl:true,escape:true);
            Check(host.Document.Brushes.Select(b=>b.Id).SequenceEqual(pieces),"Escape during duplication leaves every original and no copy");
            Mouse(copyTop,copyTop,shift:true);
            Check(faces.Count==1,"Shift-click targets a surface without moving it");
            Mouse(copyTop,new(64,64,96),shift:true);
            Check(Range(host.Document.Brushes.Single(b=>b.Id==copyId))==(32,96),"Shift-drag pushes the cap along its normal");
            Mouse(new(64,64,96),new(128,96,96),lateShift:new(96,64,96));
            Check(MinX(copyId)==96 && host.Document.Brushes.Single(b=>b.Id==copyId).Sides.SelectMany(s=>s.Points).Min(v=>v.Y)==32,
                "Shift pressed during translation locks X and preserves Y ("+MinX(copyId)+", "+host.Document.Brushes.Single(b=>b.Id==copyId).Sides.SelectMany(s=>s.Points).Min(v=>v.Y)+")");
            planInput=true;host.Canvas.Center=new V2(0,0);host.Canvas.Zoom=.50;host.Canvas.InvalidateVisual();Pump();
            Mouse(new(64,0,0),new(64,0,0));
            var selected=(HashSet<string>)typeof(EditorCanvas).GetProperty("SelectedBrushes",Hidden)!.GetValue(host.Canvas)!;
            Check(selected.SetEquals(new[]{pillarId}),"The XY projection selects the smaller pillar over the larger floor");
            Mouse(new(128,64,0),new(128,64,0),ctrl:true);
            Check(selected.Count==2,"Plan and perspective share the two selected native brushes");
            KeyPress(0x43); // Clip
            // Both pillars span X=128 only after moving the first into line. Use the floor and the first pillar instead.
            KeyPress(0x1B,shift:true);
            Mouse(new(-64,-64,0),new(-64,-64,0));
            Mouse(new(64,0,0),new(64,0,0),ctrl:true);
            KeyPress(0x43);
            var clipList=(IList)type.GetField("clips",Hidden)!.GetValue(pane)!;
            Mouse(new(64,-96,0),new(64,96,0));
            Check(clipList.Count==2,"One XY drag sets both points of a shared cutting plane (tool="+type.GetProperty("ActiveTool",Hidden)!.GetValue(pane)+", count="+clipList.Count+", focus="+Keyboard.FocusedElement?.GetType().Name+")");
            KeyPress(0x0D,ctrl:true);KeyPress(0x0D,ctrl:true);KeyPress(0x0D,ctrl:true);
            planInput=false;var cp=(B3)clipList[1]!;
            Mouse(cp,new(64,64,32));
            Check(clipList.Count==2 && (B3)clipList[1]! != cp,"The 3D view repositions the point created in XY");
            // Set the final vertical plane in XY so it crosses both selected brushes.
            planInput=true;KeyPress(0x1B);KeyPress(0x1B);
            Mouse(new(64,-96,0),new(64,96,0));KeyPress(0x0D);
            Check(host.Document.Brushes.Count==5,"A shared plane splits both selected solids, keeping both sides");
            KeyPress(0x5A,ctrl:true);Check(host.Document.Brushes.Count==3,"One Undo restores both uncut solids");
            planInput=false;Tool(EditorTool.Select);KeyPress(0x1B,shift:true);KeyPress(0x42);
            Mouse(new(-96,-96,32),new(-96,-96,32));Mouse(new(-32,-96,32),new(-32,-96,32));Mouse(new(-96,-32,32),new(-96,-32,32));
            Mouse(new(-64,-64,32),new(-64,-64,96),shift:true);KeyPress(0x0D);
            Check(host.Document.Brushes.Count==4 && host.Document.Brushes[^1].Sides.Count==5,"B and Enter create one five-plane triangular prism");
            File.WriteAllText(Path.Combine(output,"editing.map"),MapExporter.Export(host.Document).Text);

            static IEnumerable<T> Find<T>(DependencyObject parent) where T:DependencyObject
            {
                for (int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
                {
                    var child=VisualTreeHelper.GetChild(parent,i);
                    if (child is T item) yield return item;
                    foreach(var nested in Find<T>(child)) yield return nested;
                }
            }

        }
        finally {SetCursorPos(original.X,original.Y);host.Close();app.Shutdown();}
    }
    private static void Pump()
    {
        var frame=new DispatcherFrame();var timer=new DispatcherTimer(DispatcherPriority.ApplicationIdle){Interval=TimeSpan.FromMilliseconds(65)};
        timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;}; timer.Start(); Dispatcher.PushFrame(frame);
    }
    [StructLayout(LayoutKind.Sequential)] private struct Pixel {public int X,Y;}
    [DllImport("user32.dll")] private static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Pixel pt);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint hwnd,uint flag);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint from, uint to, bool join);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Pixel pt);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key,byte scan,uint flags,nuint extra);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags,uint x,uint y,uint data,nuint extra);
}
