// Coat — Epicteta Lupercal
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Coat;

public partial class MainWindow
{
    private Border contextBar = null!;
    private StackPanel contextOptions = null!;
    private (TextBox X, TextBox Y)? contextOffset;

    private Border CreateContextBar()
    {
        contextBar = CreateContextFrame(out contextOptions);
        return contextBar;
    }

    private Border CreateContextFrame(out StackPanel options)
    {
        options = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 4, 12, 4) };
        var frame = new Border
        {
            Child = new ScrollViewer
            {
                Content = options,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
            },
            Background = ThemeBrush("ToolbarBackground"), BorderBrush = B("#2B3645"),
            BorderThickness = new Thickness(0, 0, 0, 1), Visibility = Visibility.Collapsed
        };
        AutomationProperties.SetName(frame, L.T("Options de l’outil"));
        return frame;
    }

    private void UpdateContextBar()
    {
        contextOffset = null;
        UpdateProjectContextBar();
        if(SharedBrushPane is {} shared && Canvas.Tool==EditorTool.Select && shared.ActiveTool is not (EditorTool.Shapes or EditorTool.Brush3D or EditorTool.None))
            PopulateContextBar(contextBar,contextOptions,shared.ActiveTool,shared);
        else PopulateContextBar(contextBar, contextOptions, Canvas.Tool);
    }

    private void UpdateProjectContextBar()
    {
        if (dualLayout != DualLayout.Off && projectPane != null && projectContextBar != null && projectContextOptions != null)
            PopulateContextBar(projectContextBar, projectContextOptions, projectPane.ActiveTool, projectPane);
    }

    private void PopulateContextBar(Border frame, Panel options, EditorTool activeTool, Project3DPane? project = null)
    {
        if (frame == contextBar) syncPlanArch = null;
        else if (frame == projectContextBar) syncPerspectiveArch = null;
        options.Children.Clear();
        frame.Visibility = frame == projectContextBar || activeTool is EditorTool.Select or EditorTool.Shapes or EditorTool.Brush3D or EditorTool.Clip3D or EditorTool.Shear3D or EditorTool.Sweep3D or EditorTool.Patch3D ? Visibility.Visible : Visibility.Collapsed;
        if (activeTool == EditorTool.Select)
        {
            var pane = project ?? EnsureBrushPane();
            bool inPlan = frame == contextBar;
            void FocusView()
            {
                if (inPlan) Canvas.Focus();
                else pane.Focus();
            }
            var construct = Button("", () => { DefaultBrushTool(); FocusView(); });
            IconButton(construct, L.T("Construire un brush"),
                "M2,8 L10,4 18,8 V17 L10,21 2,17 Z M2,8 L10,12 18,8 M10,12 V21 M20,1 V7 M17,4 H23",
                L.T("Glissez pour construire la forme choisie."));
            SetActive(construct, pane.ConstructionMode);
            construct.Foreground = B("#FFAC63");
            options.Children.Add(construct);
            AddSelectionModeButtons(options, pane);
            var whole = Button("", () =>
            {
                pane.SetObjectMode(true);
                SetProjectTool(pane, EditorTool.Select);
                FocusView();
            });
            IconButton(whole, L.T("Sélection d’objets"),
                "M3,8 L12,3 21,8 V17 L12,22 3,17 Z M3,8 L12,13 21,8 M12,13 V22",
                L.T("Sélectionnez des brushes entiers par clic ou par rectangle."));
            SetActive(whole, pane.ObjectMode && !pane.ConstructionMode);
            whole.Foreground = ToolColor(EditorTool.Select);
            options.Children.Add(whole);
            AddToolbarDivider(options);
            if (pane.ConstructionMode)
            {
                BrushCreationOptions(options, pane, frame == projectContextBar);
                if (Canvas.HasFramableSelection) AddToolbarDivider(options);
            }
            TransformOptions(options, project, frame == contextBar);
        }
        else if(project!=null && activeTool is EditorTool.Clip3D or EditorTool.Brush3D or EditorTool.Shear3D or EditorTool.Sweep3D or EditorTool.Patch3D) BrushToolOptions(options,project);
        else if (activeTool == EditorTool.Shapes)
        {
            if (project == null) ShapeOptions(options);
        }
    }

    private void ChooseShape(ShapeKind shape, StairKind? stair = null)
    {
        Canvas.Shape = shape;
        if (stair.HasValue) Canvas.Stair = stair.Value;
        SetTool(EditorTool.Shapes);
    }

    private void ShapeOptions(Panel row)
    {
        foreach (var (shape, name, glyph, help, shortcut) in new[]
        {
            (ShapeKind.Rectangle, "Rectangle", "M3,5 H21 V19 H3 Z", "Tracez un rectangle par deux coins opposés.", "Rectangle"),
            (ShapeKind.Circle, "Cercle", "M12,3 A9,9 0 1 1 11.99,3 Z", "Tracez un cercle à partir de son centre et de son rayon.", "Cercle"),
            (ShapeKind.Stairs, "Escaliers", "M3,20 H21 V4 H15 V9 H10 V14 H3 Z M10,14 H21 M15,9 H21", "Tracez un escalier et choisissez son type.", (string?)null)
        })
        {
            var button = Button("", () => ChooseShape(shape), shortcut);
            IconButton(button, L.T(name), glyph, L.T(help));
            SetActive(button, Canvas.Shape == shape);
            row.Children.Add(button);
        }

        if (Canvas.Shape == ShapeKind.Circle)
            AddLiveNumber(L.T("Points"), Canvas.CirclePoints, 3, 128, value => Canvas.CirclePoints = (int)value, integer: true);
        else if (Canvas.Shape == ShapeKind.Stairs)
        {
            var choice = new ComboBox
            {
                ItemsSource = new[] { L.T("Droits"), L.T("En L"), L.T("En U"), L.T("En colimaçon") },
                SelectedIndex = (int)Canvas.Stair, Width = 136, Height = 32, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 2, 0)
            };
            AutomationProperties.SetName(choice, L.T("Type d’escalier"));
            choice.SelectionChanged += (_, _) =>
            {
                if (choice.SelectedIndex >= 0) ChooseShape(ShapeKind.Stairs, (StairKind)choice.SelectedIndex);
            };
            row.Children.Add(choice);
            AddLiveNumber(L.T("Marches"), Canvas.StairSteps, 2, 128, value => Canvas.StairSteps = (int)value, integer: true);
            if (Canvas.Stair == StairKind.Spiral)
                AddLiveNumber("Angle (°)", Canvas.StairAngle, 15, 360, value => Canvas.StairAngle = value);
        }

        void AddLiveNumber(string title, double value, double minimum, double maximum, Action<double> change, bool integer = false)
        {
            var field = ContextNumber(row, title, title, F(value));
            ConfigureLiveNumber(field, title, value, minimum, maximum, change, integer);
        }
    }

    private TextBox ContextNumber(Panel row, string label, string title, string text)
    {
        var field = new Grid { Margin = new Thickness(9, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        field.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        field.ColumnDefinitions.Add(new ColumnDefinition());
        field.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), Foreground = B("#A7B6C9") });
        var input = new TextBox { Text = text, Width = 64, Height = 32, Padding = new Thickness(5, 3, 5, 3), VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(input, title);
        Grid.SetColumn(input, 1);
        field.Children.Add(input);
        row.Children.Add(field);
        NumericInput(input);
        return input;
    }

    private TextBox TransformNumber(Panel row, string label, string title, string text, double minimum = -1e8, double maximum = 1e8)
    {
        var input = ContextNumber(row, label, title, text);
        AddStepper(input, title, minimum, maximum, () => 0);
        return input;
    }

    private void ConfigureLiveNumber(TextBox field, string title, double current, double minimum, double maximum, Action<double> assign, bool integer = false)
    {
        double last = current;
        bool Valid(out double value) => double.TryParse(field.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
            double.IsFinite(value) && value >= minimum && value <= maximum && (!integer || value == Math.Truncate(value));
        field.TextChanged += (_, _) =>
        {
            if (!Valid(out var value)) return;
            last = value;
            assign(value);
            Canvas.InvalidateVisual();
        };
        field.LostKeyboardFocus += (_, _) => { if (!Valid(out _)) field.Text = F(last); };
        AddStepper(field, title, minimum, maximum, () => last, integer);
    }
}
