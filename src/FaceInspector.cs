// Coat — Epicteta Lupercal
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Coat;

public partial class MainWindow
{
    private int uvDivisions = 4;
    internal void OpenFaceInspector()
    {
        SetInspectorPage(InspectorPage.Face); UpdateInspector();
    }
    private void BrushToolOptions(Panel row, Project3DPane pane)
    {
        if(pane.ActiveTool==EditorTool.Patch3D)
        {
            row.Children.Add(Button(L.T("Créer un patch Quake III"),pane.CreatePatch));
            foreach(var (name,rows,grow) in new[]{("Ligne +",true,true),("Ligne −",true,false),("Colonne +",false,true),("Colonne −",false,false)})
            {
                var button = Button(L.T(name), () => pane.ResizePatches(rows, grow));
                button.Tag = new PatchResize(rows, grow);
                button.IsEnabled = pane.HasPatchSelection;
                row.Children.Add(button);
            }
            return;
        }
        if (pane.ActiveTool == EditorTool.Sweep3D)
        {
            var path=new ComboBox {ItemsSource=new[]{L.T("Droit"),L.T("Arc"),L.T("Courbe en S")},SelectedIndex=pane.SweepPath,MinWidth=90};
            path.SelectionChanged+=(_,_)=>{pane.SweepPath=path.SelectedIndex;pane.UpdateSweep();}; row.Children.Add(path);
            foreach(var (label,value,max) in new[]{("Segments",pane.SweepSegments,64),("Itérations",pane.SweepIterations,16)})
            {
                var field=ContextNumber(row,L.T(label),L.T(label),value.ToString());
                ConfigureLiveNumber(field,L.T(label),value,1,max,n=>{if(label=="Segments")pane.SweepSegments=(int)n;else pane.SweepIterations=(int)n;pane.UpdateSweep();},true);
            }
        }
        if (pane.ActiveTool == EditorTool.Shear3D) return;
        if (pane.ActiveTool == EditorTool.Clip3D)
        {
            var mode = new ComboBox { ItemsSource = new[] { L.T("Garder l’arrière"), L.T("Garder l’avant"), L.T("Garder les deux") }, MinWidth = 140 };
            mode.SetBinding(ComboBox.SelectedIndexProperty, new System.Windows.Data.Binding(nameof(pane.ClipMode))
                { Source = pane, Mode = System.Windows.Data.BindingMode.TwoWay });
            var shortcut = Shortcuts.Bindings[ShortcutSettings.CycleClipAction];
            var label = L.T(ShortcutSettings.CycleClipAction);
            AutomationProperties.SetName(mode, label);
            mode.ToolTip = shortcut.Key == Key.None ? label : $"{label} ({shortcut})";
            row.Children.Add(mode);
        }
        var ok = Button(L.T("Valider"), () => { pane.ConfirmBrush(); pane.Focus(); }); row.Children.Add(ok);
    }
    private UVEditor? faceUvEditor => FocusedInspector?.UvEditor;
    private void FaceInspector()
    {
        var pane = projectPane;
        var selected = pane?.SurfaceSelection.Select(x => x.Side).ToList() ?? [];
        var side = selected.FirstOrDefault();
        bool editable = side != null;
        var preview = new Border { Background = ThemeBrush("UvBackground"), Height = 176, ClipToBounds = true,
            BorderBrush = B("#364455"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 5) };
        var swatchPreview = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(10) };
        TextBlock? emptyHint = null;
        UVEditor? uv = null;
        if (pane != null && side != null)
        {
            uv = new UVEditor(this, Document, side, uvDivisions, uvDivisionsV, pane.ApplySurfaces)
                { IsEnabled = selected.Count == 1 };
            buildingInspector!.UvEditor = uv;
            preview.Child = uv;
        }
        else
        {
            emptyHint = new TextBlock { Text = L.T("Maj + clic sur une face dans la vue 3D."),
                TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Foreground = B("#9BA9BA"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10) };
            var contents = new Grid(); contents.Children.Add(emptyHint); contents.Children.Add(swatchPreview);
            preview.Child = contents;
        }
        AutomationProperties.SetName(preview, L.T("Projection UV"));
        inspector.Children.Add(preview);
        var actions = new WrapPanel();
        void Command(string name, string glyph, Func<BrushSide, FaceUV> change)
        {
            var button = Button("", () => pane?.ApplySurfaces(change));
            FaceIcon(button, name, glyph);
            button.IsEnabled = editable;
            actions.Children.Add(button);
        }
        FaceUV Flip(BrushSide s, bool u) => (u ? s.UV with { ScaleU = -s.UV.ScaleU } : s.UV with { ScaleV = -s.UV.ScaleV }).Anchor(s.UV.Pivot, s.UV.Map(s.UV.Pivot));
        Command("Rotation de 90°", "M4,14 A8,8 0 1 1 12,20 M4,7 V14 H11",s=>s.UV.Turn(s.UV.Rotation+90,s.Normal));
        Command("Aligner sur le monde", "M3,12 H21 M12,3 V21 M5,5 L19,19",s=>FaceUV.Default(B3.Axis(s.Normal.Major)*Math.Sign(s.Normal.At(s.Normal.Major)),s.Center) with {Material=s.UV.Material});
        Command("Retourner U", "M11,2 V22 M2,17 L8,7 V17 Z M21,17 L15,7 V17 Z", s => Flip(s, true));
        Command("Retourner V", "M2,12 H22 M6,3 L16,9 H6 Z M6,21 L16,15 H6 Z", s => Flip(s, false));
        Command("Réinitialiser les UV", "M4,12 A8,8 0 1 1 6,18 M4,4 V12 H12", s => FaceUV.Default(s.Normal, s.Center) with { Material = s.UV.Material });
        Command("Aligner sur une arête", "M2,18 L21,7 M3,21 H21", s =>
        {
            var e = s.Points[1] - s.Points[0]; var tangent = (s.UV.U - s.Normal * s.Normal.Dot(s.UV.U)).Unit;
            double angle = Math.Atan2(s.Normal.Dot(tangent.Cross(e)), tangent.Dot(e)) * 180 / Math.PI;
            return s.UV.Turn(s.UV.Rotation + angle, s.Normal);
        });
        Command("Ajuster à la face", "M3,3 H21 V21 H3 Z M7,7 L17,17 M7,12 V7 H12 M12,17 H17 V12", s =>
        {
            var tex = MaterialLibrary.Size(Document, s.UV.Material);
            var coords = s.Points.Select(s.UV.Map).ToList();
            double dx = coords.Max(v => v.X) - coords.Min(v => v.X), dy = coords.Max(v => v.Y) - coords.Min(v => v.Y);
            if (dx < 1e-8 || dy < 1e-8) return s.UV;
            var fit = s.UV with { ScaleU = s.UV.ScaleU * dx / tex.X, ScaleV = s.UV.ScaleV * dy / tex.Y, OffsetU = 0, OffsetV = 0 };
            return fit with { OffsetU = -s.Points.Min(p => fit.Map(p).X), OffsetV = -s.Points.Min(p => fit.Map(p).Y) };
        });
        inspector.Children.Add(actions);
        var divisions = new WrapPanel { Margin = new Thickness(0, 4, 0, 5) };
        divisions.Children.Add(new TextBlock { Text = L.T("Grille UV"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        AddDivision("U", uvDivisions, count => { uvDivisions = count; if (uv != null) uv.DivisionsU = count; });
        AddDivision("V", uvDivisionsV, count => { uvDivisionsV = count; if (uv != null) uv.DivisionsV = count; });
        inspector.Children.Add(divisions);
        void AddDivision(string axis, int current, Action<int> set)
        {
            divisions.Children.Add(new TextBlock { Text = axis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 3, 0) });
            var combo = new ComboBox { ItemsSource = new[] { 1, 2, 4, 8, 16 }, SelectedItem = current, Width = 48, Height = 25 };
            AutomationProperties.SetName(combo, L.T("Grille UV") + " " + axis);
            combo.SelectionChanged += (_, _) => { if (combo.SelectedItem is int count) { set(count); uv?.InvalidateVisual(); } };
            divisions.Children.Add(combo);
        }
        // A blank mixed field is left alone when its neighbour is edited.
        var fields = new List<(TextBox Box, Func<BrushSide, double, FaceUV> Write)>();
        void Field(Panel row, string label, Func<BrushSide, double> get, Func<BrushSide, double, FaceUV> set)
        {
            bool mixed = side != null && selected.Any(s => Math.Abs(get(s) - get(side)) > 1e-8);
            var field = ContextNumber(row, label, label, side == null || mixed ? "" : get(side).ToString("G10", System.Globalization.CultureInfo.InvariantCulture));
            field.Width = 45; field.Height = 25; field.IsEnabled = editable;
            if (field.Parent is Grid cell) cell.Margin = new Thickness(2, 0, 4, 0);
            fields.Add((field, set));
        }
        WrapPanel Row()
        {
            var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
            inspector.Children.Add(row);
            return row;
        }
        var off = Row(); Field(off, L.T("Décalage U"), s => s.UV.OffsetU, (s, v) => s.UV with { OffsetU = v });
        Field(off, L.T("Décalage V"), s => s.UV.OffsetV, (s, v) => s.UV with { OffsetV = v });
        var scales = new UVScaleControls(this, side);
        buildingInspector!.ScaleControls = scales;
        inspector.Children.Add(scales);
        var rotation = Row(); Field(rotation, L.T("Angle (°)"), s => s.UV.Rotation, (s, v) => s.UV.Turn(v, s.Normal));
        // Scale and rotation keep the pivot anchored. Explicit offsets take precedence over that adjustment.
        var offsets=fields.Take(2).Select(f=>f.Box).ToHashSet();
        var initial = fields.ToDictionary(x => x.Box, x => x.Box.Text);
        var applyUv = ConfirmButton(L.T("Appliquer les UV"), () =>
        {
            var edits = new List<Func<BrushSide, FaceUV>>();
            foreach (var field in fields.Where(f => f.Box.Text != initial[f.Box] && f.Box.Text.Trim() != "").OrderBy(f=>offsets.Contains(f.Box)))
            {
                if (!Number(field.Box, out double v)) return;
                edits.Add(s => field.Write(s, v));
            }
            if (edits.Count > 0) pane?.ApplySurfaces(s => edits.Aggregate(s, (a, edit) => a with { UV = edit(a) }).UV);
        }, fields.Select(f => f.Box).ToArray());
        FaceIcon(applyUv, "Appliquer les UV", CheckGlyph);
        applyUv.IsEnabled = editable; rotation.Children.Add(applyUv);

        bool Assign(string name)
        {
            name = name.Trim();
            if (!FaceUV.SafeName(name)) { Notify(L.T("Nom de matériau invalide.")); return false; }
            try
            {
                var data = MaterialLibrary.ReadForProject(Document, name);
                return pane?.AssignMaterial(name, data == null ? null :
                    () => Document.MaterialImages = Document.MaterialImages.SetItem(name, data)) == true;
            }
            catch (Exception ex) { Error(L.T("Impossible de charger l’image"), ex); return false; }
        }
        var gallery = new WrapPanel { Background = ThemeBrush("MaterialBrowserBackground"), MinHeight = 110 };
        void Populate()
        {
            var materials = Document.MaterialImages.Keys.Concat(MaterialLibrary.Names)
                .Concat(Document.Brushes.SelectMany(b => b.Sides.Select(s => s.UV.Material)))
                .Concat(Document.Patches.Select(p => p.Material)).Append("__TB_empty")
                .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);
            gallery.Children.Clear();
            foreach (string name in materials)
            {
                var bitmap = MaterialLibrary.Image(Document, name, thumbnail: true);
                var item = Button("", () =>
                {
                    if (!Assign(name) && bitmap != null && emptyHint != null)
                    {
                        swatchPreview.Source = bitmap;
                        emptyHint.Visibility = Visibility.Collapsed;
                    }
                });
                var tile = new StackPanel { Width = 66 };
                var thumbnail = new Border { Height = 39, Background = ThemeBrush("UvFallbackTile") };
                if (bitmap != null) thumbnail.Child = new Image { Source = bitmap, Stretch = Stretch.Uniform };
                else thumbnail.Child = new TextBlock { Text = "▦", FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                tile.Children.Add(thumbnail);
                tile.Children.Add(new TextBlock { Text = name, FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 0, 0) });
                SetActive(item, side?.UV.Material == name);
                item.Background = Brushes.Transparent; item.Foreground = ThemeBrush("MaterialBrowserText");
                item.Content = tile; item.Width = 78; item.Padding = new Thickness(4); item.Margin = new Thickness(2);
                item.ToolTip = name; AutomationProperties.SetName(item, name);
                gallery.Children.Add(item);
            }
        }
        buildingInspector.RefreshMaterials = Populate;
        var import = Button("", () =>
        {
            var dlg = new OpenFileDialog { Filter = "PNG, JPEG, BMP, GIF, TIFF|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                string name = Path.GetFileNameWithoutExtension(dlg.FileName).Replace(' ', '_');
                if (!FaceUV.SafeName(name)) { Notify(L.T("Nom de matériau invalide.")); return; }
                string data = Convert.ToBase64String(File.ReadAllBytes(dlg.FileName));
                EditorCanvas.DecodeImage(data);
                Mutate(() => Document.MaterialImages = Document.MaterialImages.SetItem(name, data));
            }
            catch (Exception ex) { Error(L.T("Impossible de charger l’image"), ex); }
        });
        FaceIcon(import, "Importer une texture…", "M3,4 H21 V20 H3 Z M4,17 L9,11 15,17 M15,9 H21 M18,6 V12");
        var materialsHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(import, Dock.Right);
        materialsHeader.Children.Add(import);
        materialsHeader.Children.Add(new TextBlock { Text = L.T("Matériaux"), FontSize = 16,
            FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        inspector.Children.Add(materialsHeader);
        inspector.Children.Add(gallery);
        Populate();
    }

    private int uvDivisionsV = 4;
    private void FaceIcon(Button button, string name, string glyph)
    {
        IconButton(button, L.T(name), glyph, L.T(name));
        button.Width = 27; button.Height = 26; button.Padding = new Thickness(4);
    }
}

// The outline stays fixed while the UVs move underneath it.
internal sealed partial class UVEditor : FrameworkElement
{
    internal FaceUV? ScalePreview { get; set; }
    private readonly MainWindow host;
    private readonly Plan plan;
    private readonly BrushSide side;
    private readonly Action<Func<BrushSide, FaceUV>> commit;
    private readonly B3 x, y, center;
    private readonly double spanX, spanY;
    internal int DivisionsU { get; set; }
    internal int DivisionsV { get; set; }
    private const double RingRadius = 20;
    private Point? dragStart;
    private bool rotating;
    private FaceUV? dragPreview;
    internal UVEditor(MainWindow host, Plan plan, BrushSide side, int divisionsU, int divisionsV, Action<Func<BrushSide, FaceUV>> commit)
    {
        this.host = host; this.plan = plan; this.side = side; this.commit = commit; DivisionsU = divisionsU; DivisionsV = divisionsV; ClipToBounds = true; Focusable = true;
        x = (side.Points[1] - side.Points[0]).Unit; y = side.Normal.Cross(x);
        var c = side.Center;
        double minX = side.Points.Min(p => x.Dot(p - c)), maxX = side.Points.Max(p => x.Dot(p - c));
        double minY = side.Points.Min(p => y.Dot(p - c)), maxY = side.Points.Max(p => y.Dot(p - c));
        center = c + x * ((minX + maxX) * .5) + y * ((minY + maxY) * .5); spanX = maxX - minX; spanY = maxY - minY;
        ToolTip = L.T("Glissez pour déplacer la texture, utilisez le cercle pour la tourner et la molette pour changer son échelle.");
    }
    private double Zoom => Math.Max(.001, Math.Min((ActualWidth - 36) / Math.Max(.01, spanX), (ActualHeight - 36) / Math.Max(.01, spanY)));
    private Point Screen(B3 p) => new(ActualWidth / 2 + x.Dot(p - center) * Zoom, ActualHeight / 2 - y.Dot(p - center) * Zoom);
    private B3 World(Point p) => center + x * ((p.X - ActualWidth / 2) / Zoom) + y * ((ActualHeight / 2 - p.Y) / Zoom);
    private FaceUV DraggedUv(Point origin, Point cursor)
    {
        var uv = side.UV;
        if (rotating)
        {
            var pivot = Screen(uv.Pivot);
            if ((cursor - pivot).LengthSquared <= 1) return dragPreview ?? uv;
            return uv.Turn(uv.Rotation - Vector.AngleBetween(origin - pivot, cursor - pivot), side.Normal);
        }
        var delta = uv.Map(World(cursor)) - uv.Map(World(origin));
        return uv with { OffsetU = uv.OffsetU - delta.X, OffsetV = uv.OffsetV - delta.Y };
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        if (!CaptureMouse()) return;
        BeginDrag(e.GetPosition(this));
        e.Handled = true;
    }

    private void BeginDrag(Point point)
    {
        dragStart = point;
        rotating = Math.Abs((point - Screen(side.UV.Pivot)).Length - RingRadius) <= 5;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragStart is Point origin) PreviewDrag(origin, e.GetPosition(this));
    }

    private void PreviewDrag(Point origin, Point cursor)
    {
        dragPreview = DraggedUv(origin, cursor);
        host.PreviewUvGesture(dragPreview);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (dragStart is not Point origin) return;
        FinishDrag(origin, e.GetPosition(this));
        e.Handled = true;
    }

    private void FinishDrag(Point origin, Point cursor)
    {
        var uv = DraggedUv(origin, cursor);
        dragStart = null;
        dragPreview = null;
        ReleaseMouseCapture();
        host.PreviewUvGesture(null);
        if ((cursor - origin).Length >= 1 && uv != side.UV) commit(_ => uv);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (dragStart == null) return;
        dragStart = null;
        dragPreview = null;
        host.PreviewUvGesture(null);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (dragStart != null || e.Delta == 0) return;
        var uv = side.UV;
        double min = Math.Min(Math.Abs(uv.ScaleU), Math.Abs(uv.ScaleV));
        double max = Math.Max(Math.Abs(uv.ScaleU), Math.Abs(uv.ScaleV));
        double factor = Math.Clamp(Math.Pow(1.125, e.Delta / 120d), Math.Min(1, 1e-8 / min), Math.Max(1, 1e8 / max));
        if (factor == 1) return;
        var scaled = MainWindow.ScaleFace(uv, true, uv.ScaleU * factor, linked: true);
        if (scaled.Valid) commit(_ => scaled);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var bounds = new Rect(RenderSize); dc.DrawRectangle(host.ThemeBrush("UvBackground"), null, bounds);
        var uv = ScalePreview ?? side.UV;
        V2 Pixel(Point pt) => uv.Map(World(pt));
        var o = Pixel(new()); var ex = Pixel(new(1, 0)) - o; var ey = Pixel(new(0, 1)) - o;
        var m = new Matrix(ex.X, ex.Y, ey.X, ey.Y, o.X, o.Y);
        if (m.HasInverse)
        {
            m.Invert();
            var tile = MaterialLibrary.Size(plan, uv.Material);
            var drawing = new DrawingGroup();
            using (var g = drawing.Open())
            {
                var rect = new Rect(0, 0, tile.X, tile.Y);
                if (MaterialLibrary.Image(plan, uv.Material) is { } image) g.DrawImage(image, rect);
                else g.DrawRectangle(host.ThemeBrush("UvFallbackTile"), null, rect);
                var pen = new Pen(host.ThemeBrush("UvGrid"), Math.Min(tile.X, tile.Y) / 96);
                for (int i = 0; i < DivisionsU; i++)
                {
                    double u = i * tile.X / DivisionsU;
                    g.DrawLine(pen, new(u, 0), new(u, tile.Y));
                }
                for (int i = 0; i < DivisionsV; i++)
                {
                    double v = i * tile.Y / DivisionsV;
                    g.DrawLine(pen, new(0, v), new(tile.X, v));
                }
            }
            var tileRect = new Rect(0, 0, tile.X, tile.Y);
            var brush = new DrawingBrush(drawing)
            {
                Viewbox = tileRect,
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewport = tileRect,
                ViewportUnits = BrushMappingMode.Absolute,
                TileMode = TileMode.Tile,
                Transform = new MatrixTransform(m)
            };
            dc.DrawRectangle(brush, null, bounds);
        }
        var path = new StreamGeometry(); using (var p = path.Open())
        { p.BeginFigure(Screen(side.Points[0]), false, true); p.PolyLineTo(side.Points.Skip(1).Select(Screen).ToArray(), true, false); }
        dc.DrawGeometry(null, new Pen(host.ThemeBrush("UvOutline"), 2), path);
        var pivot = Screen(uv.Pivot); var gold = host.ThemeBrush("UvPivot");
        dc.DrawEllipse(null, new Pen(gold, 1), pivot, RingRadius, RingRadius); dc.DrawEllipse(gold, new Pen(Brushes.Black, 1), pivot, 4, 4);
    }
}
