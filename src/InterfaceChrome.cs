// Coat — Epicteta Lupercal
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Coat;

public partial class MainWindow
{
    internal bool IsBordeaux => Shortcuts.Theme == "bordeaux";
    internal Brush MenuBack => ThemeBrush("MenuBackground");
    internal Brush MenuInk => ThemeBrush("MenuText");

    private string ThemeMarkup(string xaml)
    {
        xaml = xaml.Replace("Value=\"12,7\"", "Value=\"9,4\"");
        xaml = Regex.Replace(xaml, "#[A-Fa-f0-9]{8}|#[A-Fa-f0-9]{6}", match => ChromeColor(match.Value));
        const string marker = "<Trigger Property=\"IsPressed\"";
        var focus = $"<Trigger Property=\"IsKeyboardFocused\" Value=\"True\"><Setter TargetName=\"b\" Property=\"BorderBrush\" Value=\"{ThemeColor("ButtonFocus")}\"/><Setter TargetName=\"b\" Property=\"BorderThickness\" Value=\"2\"/></Trigger>";
        var hover = "<Trigger Property=\"IsMouseOver\" Value=\"True\">";
        xaml = xaml.Replace(hover, $"{hover}<Setter TargetName=\"b\" Property=\"Background\" Value=\"{ThemeColor("ButtonHoverBackground")}\"/>");
        return xaml.Replace(marker, focus + marker);
    }

    private readonly Dictionary<string,bool> openSections = new();
    private void FoldSection(string key, string title, Action build, bool initiallyOpen = false)
    {
        var parent = inspector;
        var contents = new StackPanel { Margin=new Thickness(2,5,2,0) };
        inspector = contents;
        try { build(); } finally { inspector = parent; }
        var section = new Expander { Header=title, Content=contents, Foreground=Foreground,
            Margin=new Thickness(0,6,0,4), IsExpanded=openSections.GetValueOrDefault(key,initiallyOpen) };
        section.Expanded += (_,_) => openSections[key]=true;
        section.Collapsed += (_,_) => openSections[key]=false;
        parent.Children.Add(section);
    }

    private const string SaveGlyph = "M3,3 H16 L21,8 V21 H3 Z M7,3 V10 H16 V3 M7,21 V14 H17 V21";
    private const string FitGlyph = "M3,9 V3 H9 M15,3 H21 V9 M21,15 V21 H15 M9,21 H3 V15 M8,8 H16 V16 H8 Z";
    private const string DeleteGlyph = "M4,6 H20 M9,6 V3 H15 V6 M6,8 L7,21 H17 L18,8 M10,10 V18 M14,10 V18";
    private const string TreeGlyph = "M3,3 H10 V8 H3 Z M6,8 V18 H13 M6,12 H13 M13,10 H21 V14 H13 Z M13,16 H21 V20 H13 Z";

    private static (string Path,string Help) ToolDesign(EditorTool tool) => tool switch
    {
        EditorTool.Brush3D => ("M3,9 L11,3 21,7 19,18 9,21 3,15 Z M3,9 L10,13 21,7 M10,13 L9,21","Placez des points sur les faces. Maj-glissez pour extruder, puis validez."),
        EditorTool.Clip3D => ("M3,6 H21 V19 H3 Z M17,2 L7,22","Placez deux ou trois points pour définir le plan de coupe."),
        EditorTool.Shear3D => ("M3,20 L8,6 H21 L16,20 Z M5,3 H18 L15,1","Glissez un côté de la boîte de sélection pour la cisailler."),
        EditorTool.Select => ("M4,2 L19,13 L12,14 L9,21 Z","Sélectionnez des points, des arêtes ou des zones pour les modifier."),
        EditorTool.Draw => ("M3,20 L4,15 L15,4 L20,9 L9,20 Z M12,7 L17,12 M4,15 L9,20","Placez des points successifs pour tracer un contour."),
        EditorTool.Dimension => ("M2,5 V19 M22,5 V19 M3,12 H21 M8,8 L3,12 L8,16 M16,8 L21,12 L16,16","Placez deux points pour afficher la distance qui les sépare."),
        EditorTool.Erase => ("M3,14 L14,3 L21,10 L10,21 H8 Z M7,10 L14,17 M10,21 H22","Effacez une arête ou le remplissage d’une zone."),
        EditorTool.Patch3D => ("M3,5 Q12,1 21,6 L19,20 Q11,14 2,19 Z M3,12 Q12,7 20,13 M11,3 L10,17","Modifiez les points de contrôle du patch."),
        EditorTool.Sweep3D => ("M2,18 L8,21 12,17 6,14 Z M6,14 Q16,12 15,4 L20,2 23,5 18,8 Z M12,17 Q20,14 18,8","Prolongez la section sélectionnée."),
        EditorTool.Paint => ("M3,12 L12,3 L20,11 L11,20 Z M4,13 H17 M8,2 L13,7 M20,15 Q25,21 20,21 Q16,21 20,15 Z","Appliquez une couleur, un motif ou un dégradé."),
        EditorTool.Shapes => ("M3,4 H15 V16 H3 Z M16,9 A6,6 0 1 1 10,17","Tracez un rectangle, un cercle ou un escalier."),
        EditorTool.Annotation => ("M3,7 V3 H21 V7 M12,3 V21 M7,21 H17","Placez ou modifiez une annotation sur le plan."),
        EditorTool.Token => ("M12,2 A10,10 0 1 1 11.99,2 Z M12,6 L14,10 L19,11 L15,14 L16,18 L12,16 L8,18 L9,14 L5,11 L10,10 Z","Choisissez un symbole et placez un jeton sur le plan."),
        EditorTool.Mirror => ("M3,18 V7 L9,18 Z M21,18 V7 L15,18 Z M12,3 V7 M12,10 V14 M12,17 V21","Retournez la sélection autour d’un axe horizontal ou vertical."),
        _ => throw new ArgumentOutOfRangeException(nameof(tool))
    };

    private void IconButton(Button button,string title,string geometry,string description)
    {
        SetButtonGlyph(button, title, geometry);
        SetHint(button, title, description);
    }

    private void SetButtonGlyph(Button button, string title, string geometry)
    {
        if (!glyphs.TryGetValue(geometry, out var shape))
        {
            // Only fill closed silhouettes. Open strokes (arrows, cube seams) must not
            // acquire the implicit closing triangle that WPF uses for normal fills.
            var outline = PathGeometry.CreateFromGeometry(Geometry.Parse(geometry));
            foreach (var figure in outline.Figures) figure.IsFilled = figure.IsClosed;
            shape = outline;
            shape.Freeze();
            glyphs.Add(geometry, shape);
        }
        var path = new Path
        {
            Data = shape, Style = GlyphStyle, Stretch = Stretch.Uniform, Width = 20, Height = 20,
            StrokeThickness = IconStrokeWidth, StrokeLineJoin = PenLineJoin.Miter, StrokeMiterLimit = IconMiterLimit,
            StrokeStartLineCap = PenLineCap.Flat, StrokeEndLineCap = PenLineCap.Flat
        };
        button.Content = path;
        CompactButton(button, title);
    }

    private const double IconStrokeWidth = 1.25, IconMiterLimit = 4.5;
    private static readonly Brush IconFill = EditorCanvas.Brush("#C5CAD0");
    private static readonly Style GlyphStyle = CreateGlyphStyle();
    private static Style CreateGlyphStyle()
    {
        var style = new Style(typeof(Path));
        style.Setters.Add(new Setter(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground")
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1)
        }));
        style.Setters.Add(new Setter(Shape.FillProperty, IconFill));
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(Shape.StrokeProperty, Brushes.Gray));
        disabled.Setters.Add(new Setter(Shape.FillProperty, Brushes.LightGray));
        style.Triggers.Add(disabled);
        return style;
    }
    private static readonly Dictionary<string, Geometry> glyphs = new();
    private static void CompactButton(Button button, string title)
    {
        button.Width = 32;
        button.Height = 32;
        button.Padding = new Thickness(4);
        button.Margin = new Thickness(0,0,3,0);
        button.HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetName(button, title);
    }
    private void SetActive(Button button, bool active)
    {
        button.Background = B(active ? "#304E48" : "#263241");
        button.BorderBrush = B(active ? "#78DCC1" : "#364455");
        button.Foreground = B(active ? "#9BEBD4" : "#D9E3EC");
    }

    private const string CheckGlyph = "M3,12 L9,18 L21,5";
    private const string FillGlyph = "M3,3 H21 V21 H3 Z M4,17 L17,4 M7,21 L21,7 M13,21 L21,13";
    private static readonly (string Label, string Glyph)[] commandGlyphs =
    {
        ("Appliquer les coordonnées",CheckGlyph), ("Appliquer la hauteur",CheckGlyph),
        ("Appliquer la rotation",CheckGlyph), ("Appliquer l’échelle",CheckGlyph),
        ("Appliquer le miroir",CheckGlyph),
        ("Appliquer la cote",CheckGlyph), ("Appliquer le texte",CheckGlyph),
        ("Appliquer le jeton",CheckGlyph), ("Appliquer le dégradé",CheckGlyph),
        ("Appliquer à l’image",CheckGlyph), ("Utiliser les réglages du jeton",CheckGlyph),
        ("Affecter","M4,4 H20 M4,20 H20 M12,5 V16 M7,11 L12,16 L17,11"),
        ("Supprimer ce niveau",DeleteGlyph), ("Supprimer le texte",DeleteGlyph), ("Supprimer le jeton",DeleteGlyph),
        ("Retirer l’image",DeleteGlyph), ("Organisation",TreeGlyph),
        ("Un niveau plus bas","M12,4 V20 M6,14 L12,20 L18,14"),
        ("Un niveau plus haut","M12,20 V4 M6,10 L12,4 L18,10"),
        ("Déplacer la sélection","M3,12 H21 M12,3 V21 M3,12 L7,8 M3,12 L7,16 M21,12 L17,8 M21,12 L17,16 M12,3 L8,7 M12,3 L16,7 M12,21 L8,17 M12,21 L16,17"),
        ("Extruder avec ce décalage","M3,9 H15 V21 H3 Z M3,9 L9,3 H21 V15 L15,21 M15,9 L21,3"),
        ("Ignorer les groupes","M8,3 H3 V8 M16,3 H21 V8 M21,16 V21 H16 M3,16 V21 H8 M9,9 H15 V15 H9 Z"),
        ("Grouper","M3,3 H21 V21 H3 Z M6,6 H11 V11 H6 Z M13,13 H18 V18 H13 Z"),
        ("Dissocier","M3,3 H10 V10 H3 Z M14,14 H21 V21 H14 Z M11,15 L15,11"),
        ("Renommer le groupe","M3,5 H21 V19 H3 Z M12,3 V21 M9,3 H15 M9,21 H15"),
        ("Colorer la sélection",FillGlyph), ("Remplir une zone",FillGlyph), ("Remplissage",FillGlyph),
        ("Dégradé","M2,4 H22 V20 H2 Z M6,5 V19 M9,5 V19 M13,5 V19 M18,5 V19"),
        ("Colorer les lignes","M3,19 L13,9 L17,13 L7,23 Z M13,9 L18,4 L22,8 L17,13"),
        ("Définir la couleur actuelle comme mur","M2,4 H22 V20 H2 Z M2,12 H22 M9,4 V12 M15,12 V20"),
        ("＋  Importer une image","M2,4 H22 V20 H2 Z M3,17 L9,10 L15,17 M15,8 H21 M18,5 V11"),
        ("•  Points","M12,4 A8,8 0 1 1 11.99,4 Z M12,10 A2,2 0 1 1 11.99,10 Z"),
        ("╱  Arêtes","M3,20 L21,4 M3,17 V22 H8 M16,3 H22 V8"),
        ("▱  Zones",FillGlyph), ("Rectangle","M2,5 H22 V19 H2 Z"),
        ("Cercle","M12,3 A9,9 0 1 1 11.99,3 Z"),
        ("Escaliers","M2,21 V16 H8 V10 H14 V4 H22"),
        ("Tourne à gauche","M21,20 V9 H4 M4,9 L10,3 M4,9 L10,15"),
        ("Tourne à droite","M3,20 V9 H20 M20,9 L14,3 M20,9 L14,15"),
        ("Continu","M2,12 H22"),
        ("Long","M2,12 H10 M14,12 H22"),
        ("Court","M2,12 H5 M8,12 H11 M14,12 H17 M20,12 H23")
    };
    private void ApplyCommandIcon(Button button, string title)
    {
        foreach (var (label,geometry) in commandGlyphs)
        {
            var display = L.Language == "en" && L.English.TryGetValue(label, out var english) ? english : label;
            if (title != display) continue;
            SetButtonGlyph(button, title, geometry);
            return;
        }
    }
    private static void SetHint(Button button,string name,string help)
    {
        AutomationProperties.SetName(button,name);
        AutomationProperties.SetHelpText(button,help);
    }
}
