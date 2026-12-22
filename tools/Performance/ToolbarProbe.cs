// Coat — Epicteta Lupercal
using Coat;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

internal static class ToolbarProbe
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run(Plan plan, string output)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new MainWindow { TestMode = true, Width = 1120, Height = 720, WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 30 };
        host.Shortcuts.AnimatedMenus = false;
        host.Show();
        host.LoadDocument(plan, "");
        host.SetTool(EditorTool.Select);
        var layout = typeof(MainWindow).GetMethod("SetDualLayout", Hidden)!;
        layout.Invoke(host, [Enum.Parse(layout.GetParameters()[0].ParameterType, "Detached")]);
        Pump();
        var detached = Get<Window>("secondScreen");
        detached.Left = Math.Min(660, Math.Max(0, SystemParameters.WorkArea.Width - 500));
        detached.Top = 90;
        Pump();
        GetCursorPos(out var original);
        try
        {
            Compare("classic before swapping");
            CompareHover("Edge Selection");
            MouseSwap(Get<FrameworkElement>("projectPane"), MouseButton.XButton1);
            VerifyOwners(swapped: true);
            Compare("classic after Back");
            CompareHover("Edge Selection");
            MouseSwap(Get<FrameworkElement>("planPane"), MouseButton.XButton2);
            VerifyOwners(swapped: false);
            Compare("classic after Forward");

            foreach (string theme in new[] { "bordeaux", "classic" })
            {
                host.Shortcuts.Theme = theme;
                typeof(MainWindow).GetMethod("ChangeLanguage", Hidden)!.Invoke(host, ["en"]);
                Pump();
                VerifyOwners(swapped: false);
                Compare(theme);
                if (theme == "bordeaux") CompareHover("Face Selection");
                Click(Find(ProjectRow(), "Box"));
                Pump();
                var options = Get<Border>("projectContextBar");
                var height = Children<TextBox>(options).Single();
                height.Text = "224";
                Check(height.IsVisible && Find(options, "Match grid height").IsVisible,
                    "Box and height controls appear in the 3D Shapes context row.");
                Click(Find(Get<Border>("contextBar"), "Face Selection"));
                Pump();
                MouseSwap(Get<FrameworkElement>("projectPane"), MouseButton.XButton1);
                Check(Find(Get<Border>("projectContextBar"), "Match grid height").IsVisible &&
                    ReferenceEquals(options, Get<Border>("projectContextBar")) && Children<TextBox>(options).Single().Text == "224",
                    "The active 3D Shapes tool and its height follow the pane.");
                Click(Find(ProjectRow(), "Select"));
                Pump();
                Click(Find(Get<Border>("projectContextBar"), "Vertex Selection"));
                Pump();
                Check(host.Canvas.Mode == Coat.SelectionMode.Vertex && SameActive("Vertex Selection"), "3D vertex selection updates both active buttons.");
                Click(Find(Get<Border>("projectContextBar"), "Rotate"));
                Pump();
                Check(host.Canvas.Transform == TransformKind.Rotation && SameActive("Rotate"), "3D rotation uses and updates the common action.");
                MouseSwap(Get<FrameworkElement>("planPane"), MouseButton.XButton2);
                Compare(theme + " restored");
                MainWindow.SaveVisual(Get<Border>("planToolbarFrame"), Path.Combine(output, theme + "-plan-toolbar.png"));
                MainWindow.SaveVisual(ProjectFrame(), Path.Combine(output, theme + "-3d-toolbar.png"));
            }

            layout.Invoke(host, [Enum.Parse(layout.GetParameters()[0].ParameterType, "Split")]);
            Pump();
            Compare("split before swapping");
            MouseSwap(Get<FrameworkElement>("planPane"), MouseButton.XButton1);
            Check(Grid.GetColumn(Get<FrameworkElement>("planPane")) == 2, "Back moved the 2D toolbar and its pane to the right.");
            Compare("split after Back");
            MouseSwap(Get<FrameworkElement>("projectPane"), MouseButton.XButton2);
            Check(Grid.GetColumn(Get<FrameworkElement>("planPane")) == 0, "Forward moved the 2D toolbar and its pane back to the left.");
            Compare("split after Forward");
        }
        finally
        {
            SetCursorPos(original.X, original.Y);
            host.Close();
            app.Shutdown();
        }

        T Get<T>(string name) where T : class => (T)typeof(MainWindow).GetField(name, Hidden)!.GetValue(host)!;
        Border ProjectFrame() => (Border)Get<FrameworkElement>("projectPane").GetType().GetField("toolbar", Hidden)!.GetValue(Get<FrameworkElement>("projectPane"))!;
        DockPanel ProjectRow() => (DockPanel)((ScrollViewer)ProjectFrame().Child).Content;
        void Compare(string context)
        {
            var planRow = Get<DockPanel>("planToolbar");
            var projectRow = ProjectRow();
            foreach (var label in new[] { "Select" })
                CompareButton(Find(planRow, label), Find(projectRow, label), planRow, projectRow);
            var firstContext = Get<Border>("contextBar");
            var secondContext = Get<Border>("projectContextBar");
            foreach (var label in new[] { "Vertex Selection", "Edge Selection", "Face Selection", "Move", "Rotate", "Scale" })
                CompareButton(Find(firstContext, label), Find(secondContext, label), firstContext, secondContext);
            Check(Get<Border>("planToolbarFrame").ActualHeight == ProjectFrame().ActualHeight &&
                VisualTreeHelper.GetDpi(planRow).DpiScaleX == VisualTreeHelper.GetDpi(projectRow).DpiScaleX &&
                Equals(Get<Border>("planToolbarFrame").Background, ProjectFrame().Background) &&
                (detached.IsLoaded ? ReferenceEquals(host.Resources, detached.Resources) && detached.FontSize == host.FontSize :
                    Window.GetWindow(ProjectFrame()) == host),
                $"Matching toolbar palette and dimensions in {context}.");
        }
        bool SameActive(string label) => (Find(Get<Border>("contextBar"), label).BorderBrush as SolidColorBrush)?.Color ==
            (Find(Get<Border>("projectContextBar"), label).BorderBrush as SolidColorBrush)?.Color;

        void VerifyOwners(bool swapped)
        {
            Check(Window.GetWindow(Get<DockPanel>("planToolbar")) == (swapped ? detached : host) &&
                Window.GetWindow(ProjectFrame()) == (swapped ? host : detached), "Each toolbar moved with its pane.");
        }

        void CompareHover(string label)
        {
            var planButton = Find(Get<Border>("contextBar"), label);
            var projectButton = Find(Get<Border>("projectContextBar"), label);
            var planColor = Hover(Window.GetWindow(planButton), planButton);
            var projectColor = Hover(Window.GetWindow(projectButton), projectButton);
            Check(planColor == projectColor, "Hover uses the same template color in both windows.");
        }

        Color Hover(Window window, Button button)
        {
            window.Activate();
            var center = button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2));
            SetCursorPos((int)center.X, (int)center.Y);
            Pump(550);
            var border = (Border)button.Template.FindName("b", button);
            var manager = window == host ? Get<object>("hints") : Get<object>("detachedHints");
            var hint = (Border)manager.GetType().GetField("hintBox", Hidden)!.GetValue(manager)!;
            Check(button.IsMouseOver && hint.IsVisible, "The hovered button shows its hint in the correct window.");
            return ((SolidColorBrush)border.BorderBrush).Color;
        }

        static void CompareButton(Button a, Button b, FrameworkElement ar, FrameworkElement br)
        {
            var ao = a.TranslatePoint(new Point(), ar);
            var bo = b.TranslatePoint(new Point(), br);
            string Glyph(Button button) => button.Content switch
            {
                System.Windows.Shapes.Path path => path.Data.ToString(),
                Image image => image.Source.ToString(),
                _ => ""
            };
            Check(a.Width == b.Width && a.Height == b.Height && a.Margin == b.Margin && a.Padding == b.Padding &&
                (AutomationProperties.GetName(a) is "Move" or "Rotate" or "Scale" || Math.Abs(ao.X - bo.X) < .1) && Math.Abs(ao.Y - bo.Y) < .1 &&
                ReferenceEquals(a.Template, b.Template) && Glyph(a) == Glyph(b) &&
                AutomationProperties.GetName(a) == AutomationProperties.GetName(b),
                $"{AutomationProperties.GetName(a)} uses the same icon, placement and template.");
        }
    }

    private static Button Find(DependencyObject parent, string name) =>
        Children<Button>(parent).Single(button => AutomationProperties.GetName(button) == name);

    private static IEnumerable<T> Children<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T result) yield return result;
            foreach (var resultChild in Children<T>(child)) yield return resultChild;
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine(message);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void MouseSwap(FrameworkElement view, MouseButton button)
    {
        view.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button)
        { RoutedEvent = Mouse.PreviewMouseUpEvent });
        Pump();
    }

    private static void Pump(int milliseconds = 150)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Position { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Position point);
}

