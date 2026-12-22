// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace Coat;

public partial class MainWindow
{
    private enum InspectorPage { Plan, Selection, Modifiers, Face, Objects }

    private InspectorPage inspectorPage;
    private InspectorPanel? mainInspector, detachedInspector, buildingInspector;
    private InspectorPanel? FocusedInspector => secondScreen?.IsActive == true ? detachedInspector : mainInspector;

    // Both windows host the same panel. Each owns its controls and scroll position.
    private sealed class InspectorPanel : Border
    {
        internal readonly StackPanel Body = new() { Margin = new Thickness(12, 4, 12, 12) };
        internal readonly StackPanel Levels = new() { Margin = new Thickness(0, 0, 0, 10) };
        internal readonly Dictionary<string, Action> Commands = new();
        internal readonly List<string> Hints = new();
        internal readonly Button Help;
        internal readonly ScrollViewer Scroll;
        internal readonly MenuDecoration? Decoration;
        internal UVEditor? UvEditor;
        internal UVScaleControls? ScaleControls;
        internal Action? RefreshMaterials;
        internal ModelBrowser? Browser;
        internal Action<ArchDimensions>? SyncArchSettings;
        private readonly Dictionary<InspectorPage, Button> tabs = new();

        internal InspectorPanel(MainWindow host)
        {
            Background = host.ThemeBrush("InspectorBackground");
            BorderBrush = host.B("#303B49");
            BorderThickness = new Thickness(1, 0, 0, 0);
            var layout = new DockPanel();
            var header = new DockPanel { Margin = new Thickness(5, 3, 5, 0) };
            DockPanel.SetDock(header, Dock.Top);
            layout.Children.Add(header);
            Help = new Button { Content = "?", Width = 19, Padding = new Thickness(0), Visibility = Visibility.Collapsed,
                VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            AutomationProperties.SetName(Help, L.T("Aide"));
            Help.Click += (_, _) => AppDialog.Show(Window.GetWindow(this) ?? host, string.Join("\n\n", Hints), L.T("Aide"),
                MessageBoxButton.OK, MessageBoxImage.Information);
            DockPanel.SetDock(Help, Dock.Right);
            header.Children.Add(Help);
            var titles = new Grid();
            header.Children.Add(titles);
            string glow = host.ActiveTheme.Colors!.TryGetValue("AccentGlow", out var glowColor)
                ? $"<Border.Effect><DropShadowEffect Color='{glowColor}' BlurRadius='4' ShadowDepth='0' Opacity='0.5'/></Border.Effect>" : "";
            var template = (ControlTemplate)XamlReader.Parse($$"""
                <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
                  <Grid Background="Transparent">
                    <Border x:Name="focus" BorderBrush="Transparent" BorderThickness="1" CornerRadius="2"/>
                    <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
                    <Border Height="2" Margin="4,0" VerticalAlignment="Bottom" Background="{TemplateBinding BorderBrush}">{{glow}}</Border>
                  </Grid>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True"><Setter Property="Foreground" Value="{{host.ThemeColor("HoverAccent")}}"/></Trigger>
                    <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="focus" Property="BorderBrush" Value="{{host.ThemeColor("ButtonFocus")}}"/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
                """);
            foreach (var (page, label) in new[] { (InspectorPage.Plan, "Plan"), (InspectorPage.Selection, "Sélection"),
                (InspectorPage.Modifiers, "Modificateurs"), (InspectorPage.Face, "Face"), (InspectorPage.Objects, "Objets") })
            {
                var title = L.T(label);
                var button = new Button { Content = title, Template = template, Background = Brushes.Transparent,
                    FontWeight = FontWeights.Bold, FontSize = 12.5, MinHeight = 32, Cursor = System.Windows.Input.Cursors.Hand };
                AutomationProperties.SetName(button, title);
                button.Click += (_, _) => host.ShowInspectorPage(page);
                host.hints.Bind(button, page == InspectorPage.Modifiers ? label : null);
                if (page == InspectorPage.Objects)
                {
                    host.IconButton(button, title, "M2,6 L12,1 22,6 22,18 12,23 2,18 Z M2,6 L12,11 22,6 M12,11 V23",
                        L.T("Importez un modèle et glissez-le dans la scène."));
                    button.MinHeight = 32;
                    button.Width = 30;
                    button.Margin = new Thickness(0);
                }
                Grid.SetColumn(button, tabs.Count);
                titles.ColumnDefinitions.Add(new ColumnDefinition { Width = page == InspectorPage.Objects
                    ? new GridLength(30) : new GridLength(title.Length + 3, GridUnitType.Star) });
                titles.Children.Add(button);
                tabs.Add(page, button);
            }
            Scroll = new ScrollViewer { Content = Body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            layout.Children.Add(Scroll);
            if (host.Shortcuts.AnimatedMenus)
            {
                Decoration = new MenuDecoration(MenuSurface.Inspector, host);
                Child = new Grid { Children = { Decoration, layout } };
            }
            else Child = layout;
        }

        internal void SelectPage(MainWindow host, InspectorPage page)
        {
            foreach (var (key, button) in tabs)
            {
                button.BorderBrush = key == page ? host.ThemeBrush("InspectorTabAccent") : Brushes.Transparent;
                AutomationProperties.SetItemStatus(button, key == page ? L.T("Activé") : "");
            }
        }
    }

    private void ShowInspectorPage(InspectorPage page)
    {
        if (inspectorPage == page) return;
        if (page == InspectorPage.Selection && Canvas.Tool == EditorTool.None) { SetTool(EditorTool.Select); return; }
        SetInspectorPage(page);
        UpdateInspector();
    }

    internal void ShowPlanInspector() => ShowInspectorPage(InspectorPage.Plan);

    private void SetInspectorPage(InspectorPage page)
    {
        if (inspectorPage == page) return;
        if (page == InspectorPage.Face) MaterialLibrary.Refresh();
        mainInspector?.Scroll.ScrollToTop();
        detachedInspector?.Scroll.ScrollToTop();
        inspectorPage = page;
    }

    private void ActivateTool(EditorTool tool, InspectorPage page)
    {
        SetInspectorPage(page);
        Canvas.SetTool(tool);
        UpdateToolButtons();
        UpdateStatus();
        Canvas.Focus();
    }

    private void AddSelectionModeButtons(Panel row, Project3DPane? project)
    {
        foreach (var (mode, label, glyph, detail) in new[]
        {
            (SelectionMode.Vertex, "Sélection de points", "M4,4 H20 V20 H4 Z M2,2 H6 V6 H2 Z M18,2 H22 V6 H18 Z M18,18 H22 V22 H18 Z M2,18 H6 V22 H2 Z", "Sélectionnez les sommets du plan."),
            (SelectionMode.Edge, "Sélection d’arêtes", "M4,20 L20,4 M3,18 H7 V22 H3 Z M17,2 H21 V6 H17 Z", "Sélectionnez les segments du plan."),
            (SelectionMode.Face, "Sélection de zones", "M3,8 L14,3 21,8 10,20 3,16 Z M7,10 L15,7 M8,15 L17,10", "Sélectionnez les zones fermées du plan.")
        })
        {
            var button = Button("", () =>
            {
                if (project == null)
                {
                    if (Canvas.Tool == EditorTool.Select && Canvas.Mode == mode) ShowInspectorPage(InspectorPage.Selection);
                    else SetSelectionMode(mode);
                    Canvas.Focus();
                }
                else { SelectProjectMode(project, mode); if(row==contextOptions) Canvas.Focus(); }
            }, label);
            IconButton(button, L.T(label), glyph, L.T(detail));
            bool active = Canvas.Mode == mode && project?.ObjectMode != true;
            SetActive(button, active);
            button.Background = ToolbarSurface(active ? "#304E48" : "#263241");
            button.Foreground = B(mode switch
            {
                SelectionMode.Vertex => "#F2CD71",
                SelectionMode.Edge => "#FF9A62",
                _ => "#FF8FAD"
            });
            row.Children.Add(button);
        }
    }

    private void SetSelectionMode(SelectionMode mode)
    {
        projectPane?.SetObjectMode(false);
        Canvas.CancelGesture();
        Canvas.ClearSelection();
        Canvas.Mode = mode;
        SetTool(EditorTool.Select);
    }

    private void SelectProjectMode(Project3DPane project, SelectionMode mode)
    {
        project.SetObjectMode(false);
        if (Canvas.Mode != mode)
        {
            Canvas.CancelGesture();
            Canvas.Mode = mode;
            Canvas.InvalidateVisual();
        }
        SetProjectTool(project, EditorTool.Select);
    }

    private void AddToolbarDivider(Panel toolbar) => toolbar.Children.Add(new Border
    {
        Background = B("#354151"), Width = 1, Margin = new Thickness(8, 5, 8, 5)
    });
}
