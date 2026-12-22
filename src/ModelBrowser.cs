// Coat — Epicteta Lupercal
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Coat;

public partial class MainWindow
{
    private sealed record ModelTile(ModelAsset Asset, MeshGeometry3D Geometry, BitmapSource Thumbnail)
    {
        private BitmapSource? original;
        internal BitmapSource Original => original ??= ModelPreview.Render(ModelPreview.Geometry(Asset, true));
    }

    private const int ModelsPerPage = 12;
    private readonly List<ModelTile> modelTiles = [];
    private ModelTile? selectedModel;
    private string modelFolder = Path.Combine(AppContext.BaseDirectory, "Assets", "Models");
    private bool modelsLoaded, loadingModels;
    private int modelPage, modelPageCount;
    private string modelMessage = "";
    private double modelSize = ModelMesh.ReferenceSize;

    private void UpdateModelPanels()
    {
        mainInspector?.Browser?.Refresh();
        detachedInspector?.Browser?.Refresh();
    }

    private async Task RefreshModels(string? import = null, int page = 0)
    {
        if (loadingModels) return;
        loadingModels = modelsLoaded = true;
        modelMessage = "";
        var errors = new List<string>();
        var preferred = selectedModel?.Asset.Name;
        try
        {
            UpdateModelPanels();
            var folder = Directory.CreateDirectory(modelFolder);
            ModelAsset? added = null;
            if (import != null)
            {
                // Parse before copying so rejected files never enter the library.
                added = await Task.Run(() => ModelAsset.Load(import));
                var destination = Path.Combine(modelFolder, added.Name);
                if (!string.Equals(Path.GetFullPath(import), destination, StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(destination))
                        throw new IOException(L.T("Ce nom existe déjà dans Assets/Models. Renommez le fichier à importer."));
                    File.Copy(import, destination);
                }
                preferred = added.Name;
            }
            var files = folder.EnumerateFiles().Where(f => ModelMesh.Supports(f.Name))
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            if (added != null)
                page = Array.FindIndex(files, f => string.Equals(f.Name, preferred, StringComparison.OrdinalIgnoreCase)) / ModelsPerPage;
            modelPageCount = (files.Length + ModelsPerPage - 1) / ModelsPerPage;
            modelPage = Math.Clamp(page, 0, Math.Max(0, modelPageCount - 1));
            selectedModel = null;
            modelTiles.Clear();
            UpdateModelPanels();
            foreach (var file in files.Skip(modelPage * ModelsPerPage).Take(ModelsPerPage))
            {
                try
                {
                    var model = added?.Name == file.Name ? added : await Task.Run(() => ModelAsset.Load(file.FullName));
                    var geometry = ModelPreview.Geometry(model, false);
                    var tile = new ModelTile(model, geometry, ModelPreview.Render(geometry));
                    modelTiles.Add(tile);
                    if (selectedModel == null || file.Name == preferred) selectedModel = tile;
                }
                catch (Exception ex) when (IsImportError(ex)) { errors.Add(file.Name + " · " + ImportError(ex)); }
            }
        }
        catch (Exception ex) when (IsImportError(ex)) { errors.Add(ImportError(ex)); }
        finally
        {
            loadingModels = false;
            modelMessage = string.Join(Environment.NewLine, errors);
            UpdateModelPanels();
        }

        static bool IsImportError(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException
            or Assimp.AssimpException or FormatException or ArgumentException or OverflowException or NotSupportedException
            or DllNotFoundException or BadImageFormatException;
        static string ImportError(Exception ex) => ex is Assimp.AssimpException or ArgumentException or FormatException or OverflowException
            ? L.T("Modèle illisible ou endommagé.") : ex.Message;
    }

    private sealed class ModelBrowser : StackPanel
    {
        private readonly MainWindow host;
        private readonly Button import, refresh;
        private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        private readonly StackPanel details = new();
        private readonly UniformGrid tiles = new() { Columns = 2 };
        private readonly StackPanel pages = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        private readonly Dictionary<ModelTile, Border> borders = new();
        private TextBox? sizeInput;

        internal ModelBrowser(MainWindow host)
        {
            this.host = host;
            var actions = new DockPanel { Margin = new Thickness(0, 5, 0, 7) };
            import = new Button { Content = L.T("Importer un modèle…"), Height = 32 };
            import.Click += async (_, _) =>
            {
                var dlg = new OpenFileDialog
                {
                    Title = L.T("Importer un modèle…"),
                    Filter = "OBJ, FBX, GLB, STL|" + ModelMesh.Filter
                };
                if (dlg.ShowDialog(Window.GetWindow(this)) == true) await host.RefreshModels(dlg.FileName);
            };
            refresh = new Button();
            host.IconButton(refresh, L.T("Actualiser"), "M19,9 A8,8 0 1 0 19,16 M13,9 H20 V2",
                L.T("Relire les fichiers du dossier Assets/Models."));
            refresh.Click += async (_, _) => await host.RefreshModels(page: host.modelPage);
            DockPanel.SetDock(refresh, Dock.Right);
            actions.Children.Add(refresh);
            actions.Children.Add(import);
            Children.Add(actions);
            Children.Add(status);
            Children.Add(details);
            Children.Add(tiles);
            Children.Add(pages);
            Refresh();
        }

        internal void Refresh()
        {
            import.IsEnabled = refresh.IsEnabled = !host.loadingModels;
            status.Text = host.loadingModels ? L.T("Lecture des modèles…") : host.modelMessage;
            if (status.Text == "" && host.modelTiles.Count == 0)
                status.Text = L.T("Importez un OBJ, FBX, GLB ou STL de 20 000 triangles maximum, ou ajoutez-le dans Assets/Models.");
            status.Foreground = host.ThemeBrush(host.modelMessage.Length == 0 ? "WindowText" : "HoverAccent");
            status.Visibility = status.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            borders.Clear();
            tiles.Children.Clear();
            pages.Children.Clear();
            foreach (var tile in host.modelTiles)
            {
                var body = new StackPanel();
                body.Children.Add(new Image { Source = tile.Thumbnail, Height = 86 });
                body.Children.Add(new TextBlock { Text = tile.Asset.Name, FontSize = 11, Margin = new Thickness(5, 0, 5, 5),
                    TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center });
                var border = new Border { Child = body, Background = host.ThemeBrush("ToolbarBackground"),
                    Margin = new Thickness(2), BorderThickness = new Thickness(1), ToolTip = tile.Asset.Name, Focusable = true };
                AutomationProperties.SetName(border, tile.Asset.Name);
                borders.Add(tile, border);
                BindDrag(border, tile);
                border.KeyDown += (_, e) => { if (e.Key == Key.Enter) Choose(tile); };
                tiles.Children.Add(border);
            }
            if (host.modelPageCount > 1)
            {
                Button Pager(int direction)
                {
                    int target = host.modelPage + direction;
                    var button = new Button { Content = direction < 0 ? "‹" : "›", Width = 32,
                        IsEnabled = !host.loadingModels && target >= 0 && target < host.modelPageCount };
                    AutomationProperties.SetName(button, L.T(direction < 0 ? "Page précédente" : "Page suivante"));
                    button.Click += async (_, _) => await host.RefreshModels(page: target);
                    return button;
                }
                pages.Children.Add(Pager(-1));
                pages.Children.Add(new TextBlock { Text = $"{host.modelPage + 1} / {host.modelPageCount}",
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) });
                pages.Children.Add(Pager(1));
            }
            UpdatePreview();
        }

        private void Choose(ModelTile tile)
        {
            if (host.selectedModel == tile) return;
            host.selectedModel = tile;
            host.mainInspector?.Browser?.UpdatePreview();
            host.detachedInspector?.Browser?.UpdatePreview();
        }

        private void UpdatePreview()
        {
            details.Children.Clear();
            sizeInput = null;
            foreach (var (item, border) in borders)
                border.BorderBrush = item == host.selectedModel ? host.ThemeBrush("InspectorTabAccent") : Brushes.Transparent;
            if (host.selectedModel is not { } tile) return;
            var model = tile.Asset;
            var picture = new Image { Source = tile.Thumbnail, Height = 180, Stretch = Stretch.Uniform };
            var preview = new Border { Child = picture, Background = new LinearGradientBrush(
                Color.FromRgb(45, 54, 65), Color.FromRgb(19, 23, 29), 90), Margin = new Thickness(0, 6, 0, 7) };
            BindDrag(preview, tile);
            details.Children.Add(preview);
            details.Children.Add(new TextBlock { Text = model.Name, FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = model.Name });
            details.Children.Add(new TextBlock { Text = model.Parts.Count == 1
                ? L.F($"{model.Mesh.Indices.Length / 3:N0} triangles · 1 brush")
                : L.F($"{model.Mesh.Indices.Length / 3:N0} triangles · {model.Parts.Count} brushes"),
                Margin = new Thickness(0, 2, 0, 5), FontSize = 12 });
            if (model.Approximate)
            {
                var toggle = new Button { Content = L.T("Comparer à la source"), Height = 27 };
                toggle.Click += (_, _) =>
                {
                    bool showSource = picture.Source == tile.Thumbnail;
                    picture.Source = showSource ? tile.Original : tile.Thumbnail;
                    toggle.Content = L.T(showSource ? "Voir les brushes .map" : "Comparer à la source");
                };
                details.Children.Add(new TextBlock { Text = L.T("Conversion approximative en brushes"), FontSize = 12,
                    TextWrapping = TextWrapping.Wrap, Foreground = host.ThemeBrush("HoverAccent"), Margin = new Thickness(0, 0, 0, 5) });
                details.Children.Add(toggle);
            }
            var sizeRow = new DockPanel { Margin = new Thickness(0, 8, 0, 4) };
            var title = L.T("Taille maximale (u)");
            var input = new TextBox { Text = host.modelSize.ToString("0.###", L.Culture), MinWidth = 56 };
            sizeInput = input;
            AutomationProperties.SetName(input, title);
            void CommitSize()
            {
                if (NumericExpression.TryEvaluate(input.Text, out double value) && value >= 1 && value <= 65536)
                    host.modelSize = value;
                else host.Notify(L.T("Saisissez une taille de 1 à 65 536 unités."));
                input.Text = host.modelSize.ToString("0.###", L.Culture);
                var other = host.mainInspector?.Browser == this ? host.detachedInspector : host.mainInspector;
                if (other?.Browser?.sizeInput is { } linked) linked.Text = input.Text;
            }
            input.LostKeyboardFocus += (_, _) => CommitSize();
            input.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) CommitSize(); };
            host.NumericInput(input);
            sizeRow.Children.Add(new TextBlock { Text = title, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
            sizeRow.Children.Add(input);
            details.Children.Add(sizeRow);
            details.Children.Add(new TextBlock { Text = L.T("Glissez un aperçu dans la vue 3D ou le plan."), FontSize = 12,
                Margin = new Thickness(0, 3, 0, 8), TextWrapping = TextWrapping.Wrap });
        }

        private void BindDrag(Border border, ModelTile tile)
        {
            border.Cursor = Cursors.Hand;
            border.Focusable = true;
            Point? start = null;
            border.MouseLeftButtonDown += (_, e) =>
            {
                border.Focus();
                Choose(tile);
                start = e.GetPosition(border);
                border.CaptureMouse();
                e.Handled = true;
            };
            border.LostMouseCapture += (_, _) => start = null;
            border.MouseLeftButtonUp += (_, _) => border.ReleaseMouseCapture();
            border.MouseMove += (_, e) =>
            {
                if (start is not { } origin || e.LeftButton != MouseButtonState.Pressed) return;
                var delta = e.GetPosition(border) - origin;
                if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                border.ReleaseMouseCapture();
                host.DragModel(border, tile);
            };
        }
    }
}
