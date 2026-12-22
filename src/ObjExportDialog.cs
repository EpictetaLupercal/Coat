// Coat — Epicteta Lupercal
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Coat;

public partial class MainWindow
{
    private void ExportObj()
    {
        Canvas.CancelGesture();
        projectPane?.CancelActiveInput();
        CreateObjExportDialog().ShowDialog();
    }

    private ObjSelection CaptureObjSelection() => new(
        Canvas.SelectedBrushes.ToHashSet(StringComparer.Ordinal),
        Canvas.SelectedFaces.Where(Document.Fills.ContainsKey).ToHashSet(StringComparer.Ordinal),
        projectPane?.SelectedPatchIds.ToHashSet(StringComparer.Ordinal) ?? []);

    private Window CreateObjExportDialog()
    {
        var selection = CaptureObjSelection();
        var owner = projectPane?.IsKeyboardFocusWithin == true ? Window.GetWindow(projectPane) ?? this : this;
        string folder = (string.IsNullOrEmpty(file) ? null : Path.GetDirectoryName(Path.GetFullPath(file))) ??
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!Directory.Exists(folder)) folder = Environment.CurrentDirectory;
        string name = string.IsNullOrEmpty(file) ? L.T("Sans titre") : Path.GetFileNameWithoutExtension(file);
        var dialog = new Window
        {
            Title = L.T("Exporter en OBJ"), Owner = owner.IsVisible ? owner : null, Width = 480,
            SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            WindowStartupLocation = owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            Background = MenuBack, Foreground = MenuInk, FontSize = 13
        };
        if (ActiveTheme.DarkDialogs) dialog.Resources = Resources;
        var body = new StackPanel();
        dialog.Content = new Border { Background = MenuBack, Padding = new Thickness(18), Child = body };
        var path = new TextBox
        {
            Text = name + ".obj", MinWidth = 210, VerticalContentAlignment = VerticalAlignment.Center
        };
        var fileLabel = new Label { Content = L.T("Nom du fichier"), Target = path, Padding = new Thickness(0, 0, 0, 4) };
        AutomationProperties.SetLabeledBy(path, fileLabel);
        body.Children.Add(fileLabel);
        var pathRow = new DockPanel();
        body.Children.Add(pathRow);
        var browse = new Button { Content = L.T("Parcourir…"), Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(10, 4, 10, 4) };
        DockPanel.SetDock(browse, Dock.Right);
        pathRow.Children.Add(browse);
        pathRow.Children.Add(path);
        var destination = new TextBlock { FontSize = 11, Margin = new Thickness(0, 4, 0, 0),
            Opacity = .8, TextTrimming = TextTrimming.CharacterEllipsis };
        void ShowDestination()
        {
            string directory;
            try { directory = Path.GetDirectoryName(ObjPath(path.Text, folder)) ?? folder; }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { directory = folder; }
            destination.ToolTip = destination.Text = directory;
        }
        ShowDestination();
        path.TextChanged += (_, _) => ShowDestination();
        body.Children.Add(destination);
        browse.Click += (_, _) =>
        {
            string proposed;
            try { proposed = ObjPath(path.Text, folder); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            { proposed = Path.Combine(folder, name + ".obj"); }
            var picker = new SaveFileDialog
            {
                Title = dialog.Title, Filter = L.T("Objet Wavefront (*.obj)|*.obj"), DefaultExt = ".obj",
                InitialDirectory = Path.GetDirectoryName(proposed), FileName = Path.GetFileName(proposed),
                OverwritePrompt = false
            };
            if (picker.ShowDialog(dialog) == true)
            {
                folder = Path.GetDirectoryName(picker.FileName)!;
                path.Text = Path.GetFileName(picker.FileName);
                ShowDestination();
            }
        };
        var scope = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        body.Children.Add(scope);
        var selected = new RadioButton
        {
            Content = L.T("Sélection uniquement"), GroupName = "ObjScope", IsEnabled = !selection.IsEmpty,
            IsChecked = !selection.IsEmpty, Margin = new Thickness(0, 0, 0, 7)
        };
        var all = new RadioButton { Content = L.T("Toute la scène"), GroupName = "ObjScope", IsChecked = selection.IsEmpty };
        scope.Children.Add(selected);
        scope.Children.Add(all);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed,
            Foreground = ActiveTheme.DarkDialogs ? ThemeBrush("HoverAccent") : ThemeBrush("DialogError") };
        body.Children.Add(error);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0) };
        body.Children.Add(actions);
        var cancel = new Button { Content = L.T("Annuler"), IsCancel = true, MinWidth = 82, Padding = new Thickness(10, 4, 10, 4) };
        var commit = new Button { Content = L.T("Exporter"), IsDefault = true, MinWidth = 82,
            Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(10, 4, 10, 4) };
        actions.Children.Add(cancel);
        actions.Children.Add(commit);
        dialog.Loaded += (_, _) => { path.Focus(); path.SelectAll(); };
        commit.Click += (_, _) =>
        {
            try
            {
                string output = ObjPath(path.Text, folder);
                if (File.Exists(output) && AppDialog.Show(dialog, L.F($"Remplacer « {Path.GetFileName(output)} » ?"),
                    dialog.Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                WriteAtomic(output, ObjExporter.Export(Document, selected.IsChecked == true ? selection : null));
                Notify(L.T("Objet exporté en OBJ."));
                dialog.DialogResult = true;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                error.Text = ex.Message;
                error.Margin = new Thickness(0, 10, 0, 0);
                error.Visibility = Visibility.Visible;
            }
        };
        return dialog;
    }

    private static string ObjPath(string input, string folder)
    {
        string trimmed = input.Trim().Trim('"');
        if (trimmed.Length == 0 || Path.EndsInDirectorySeparator(trimmed) ||
            Path.GetFileName(trimmed) is "." or ".." or ".obj")
            throw new ArgumentException(L.T("Saisissez un nom de fichier OBJ."));
        string fileName = Path.GetFullPath(trimmed, folder);
        return fileName.EndsWith(".obj", StringComparison.OrdinalIgnoreCase) ? fileName : fileName + ".obj";
    }
}

internal sealed partial class Project3DPane
{
    internal IEnumerable<string> SelectedPatchIds => HasPatchSelection ? selectedPatches : [];
}
