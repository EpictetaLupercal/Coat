// Coat — Epicteta Lupercal
using Coat;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

internal static class DualViewProbe
{
    internal static void Run(Plan plan)
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var editor = new MainWindow { TestMode = true };
        editor.Show();
        plan.Progression = new ProjectProgress();
        editor.LoadDocument(plan, "");
        var configure = typeof(MainWindow).GetMethod("SetDualLayout", Hidden)!;
        var layout = configure.GetParameters()[0].ParameterType;
        void Set(string mode) { configure.Invoke(editor, new[] { Enum.Parse(layout, mode) }); Pump(); }
        object? Read(string name) => typeof(MainWindow).GetField(name, Hidden)!.GetValue(editor);
        void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
            Console.WriteLine(description);
        }

        editor.Shortcuts.Bindings["Augmenter le pas de grille"] = new Shortcut(Key.F7, ModifierKeys.None);
        editor.Shortcuts.Bindings["Réduire le pas de grille"] = new Shortcut(Key.F8, ModifierKeys.None);
        Set("Split");
        var side = (FrameworkElement)Read("projectPane")!;
        var planPane = (FrameworkElement)Read("planPane")!;
        var camera = (PerspectiveCamera)side.GetType().GetField("camera", Hidden)!.GetValue(side)!;
        side.GetType().GetMethod("Orbit", Hidden)!.Invoke(side, new object[] { new Vector(39, -23) });
        var center = new V2(128, -97);
        editor.Canvas.Center = center;
        editor.Canvas.Zoom = .54;
        editor.SetTool(EditorTool.Select);
        editor.Canvas.SelectAll();
        editor.Canvas.InvalidateVisual();
        Pump();
        void KeyPress(FrameworkElement target, Key key)
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target), Environment.TickCount, key)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            target.RaiseEvent(args);
            Pump();
            Check(args.Handled, $"{key} was handled by the focused view.");
        }

        var tools = (FrameworkElement)Read("planToolbar")!;
        var create = side.GetType().GetMethod("CreateBox", Hidden)!;
        void EditFromBothViews(double offset)
        {
            var beforeXp = editor.Document.Progression?.CreationXp ?? 0;
            editor.Activate();
            side.Focus();
            KeyPress(side, Key.F7);
            int step = editor.Document.Grid;
            Check((int)side.GetType().GetField("gridStep", Hidden)!.GetValue(side)! == step, "Both views use the new grid step.");
            KeyPress(side, Key.F8);
            Check(editor.Document.Grid <= step, "The smaller grid shortcut is routed from 3D.");
            double x = offset;
            int grid = editor.Document.Grid;
            var a = new V2(x + 1, 1).Snap(grid);
            var b = new V2(x + 220, 220).Snap(grid);
            Check((bool)create.Invoke(side, [a, b, editor.Document.LevelZ(editor.Document.ActiveLevel), 144d])!, "The 3D box was committed.");
            Pump();
            var id = editor.Document.Brushes.Last().Id;
            var points = () => editor.Document.Brushes.Single(s => s.Id == id).Sides.SelectMany(s => s.Points);
            Check(points().All(v => v.X % grid == 0 && v.Y % grid == 0) &&
                (editor.Document.Progression?.CreationXp ?? 0) == Math.Min(20, beforeXp + 1), "Snapped box and single XP credit are preserved.");
            editor.SetTool(EditorTool.Select);
            editor.Canvas.Mode = Coat.SelectionMode.Face;
            editor.Canvas.ClearSelection();
            typeof(EditorCanvas).GetMethod("SelectSceneBrushes", Hidden)!.Invoke(editor.Canvas, [editor.Document.Brushes.Where(s => s.Id == id).ToArray()]);
            editor.MoveSelection(grid, 0);
            Check(points().Min(p => p.X) == a.X + grid && points().Max(p => p.Z) - points().Min(p => p.Z) == 144,
                "Moving the footprint in 2D updates the box and preserves its height.");
            editor.Undo();
            Pump();
            Check(points().Min(p => p.X) == a.X, "Undo restores the same box from the shared history.");
        }
        EditFromBothViews(81920);
        editor.Canvas.Mode = Coat.SelectionMode.Edge;
        editor.Canvas.SelectAll();
        var position = camera.Position;
        var selection = editor.Canvas.SelectedEdges.ToHashSet();
        Check(planPane.IsAncestorOf(tools), "The 2D toolbar belongs to the 2D pane.");
        Check(selection.Count > 0, "The test contains a selection.");
        void Click(FrameworkElement pane, MouseButton button)
        {
            var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button)
            { RoutedEvent = Mouse.PreviewMouseUpEvent };
            pane.RaiseEvent(args);
            Pump();
            Check(args.Handled && editor.Canvas.Center == center && editor.Canvas.Zoom == .54 &&
                camera.Position == position && editor.Canvas.SelectedEdges.SetEquals(selection),
                $"{button} preserved both camera states and the selection.");
        }

        Check(Grid.GetColumn(planPane) == 0 && Grid.GetColumn(side) == 2, "The split starts with the 2D plan on the left.");
        Click(planPane, MouseButton.XButton1);
        Check(Grid.GetColumn(planPane) == 2 && Grid.GetColumn(side) == 0, "Back swapped the split panes.");
        Click(side, MouseButton.XButton2);
        Check(Grid.GetColumn(planPane) == 0, "Forward swapped the split panes back.");

        Set("Detached");
        var detached = (Window)Read("secondScreen")!;
        double left = detached.Left, top = detached.Top;
        Check(ReferenceEquals(((ContentControl)Read("detachedSlot")!).Content, side), "The second window starts with the 3D pane.");
        Click(side, MouseButton.XButton1);
        Check(ReferenceEquals(((ContentControl)Read("detachedSlot")!).Content, planPane) && detached.Left == left && detached.Top == top,
            "Back moved the 2D pane to the same second window.");
        Click(planPane, MouseButton.XButton2);
        Check(ReferenceEquals(((ContentControl)Read("detachedSlot")!).Content, side) && app.Windows.Count == 2, "Forward restored the 3D pane without duplicating a window.");

        EditFromBothViews(98304);
        foreach (bool borderless in new[] { true, false })
        foreach (var window in new[] { editor, detached })
        {
            editor.Shortcuts.BorderlessFullscreen = borderless;
            var style = window.WindowStyle;
            var restore = new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight);
            KeyPress(window, Key.F11);
            Check(window.WindowStyle == WindowStyle.None && window.Topmost == !borderless,
                $"Fullscreen setting {borderless} applies to the receiving window.");
            KeyPress(window, Key.F11);
            Check(window.WindowStyle == style && Math.Abs(window.Left - restore.Left) <= 2 &&
                Math.Abs(window.Top - restore.Top) <= 2 && Math.Abs(window.ActualWidth - restore.Width) <= 2 &&
                Math.Abs(window.ActualHeight - restore.Height) <= 2, "F11 restored the previous window bounds.");
        }

        editor.Document.Grid = 16;
        editor.Canvas.InvalidateVisual();
        Pump();
        Check((int)side.GetType().GetField("gridStep", Hidden)!.GetValue(side)! == 16, "The 3D grid tracks the project grid step.");
        detached.Close();
        Pump();
        Check(app.Windows.Count == 1 && planPane.Parent is Grid, "Closing the second window restores the 2D plan.");
        editor.Close();
        app.Shutdown();
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}

