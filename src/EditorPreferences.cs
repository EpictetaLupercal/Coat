// Coat — Epicteta Lupercal
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Coat;

public partial class MainWindow
{
    internal Window PreferencesDialog(string? path, string category) =>
        new PreferencesEditor(this, path ?? PreferencesPath, category).Dialog;

    private sealed class PreferencesEditor
    {
        private const string General = "Apparence", Keys = "Raccourcis clavier", Graphics = "Options graphiques",
            Camera = "Caméra 3D", PlanView = "Plan 2D", Tools = "Édition des brushes", Audio = "Sons de l’éditeur";
        private static readonly string[] Categories = [General, Keys, Graphics, Camera, PlanView, Tools, Audio];
        private readonly MainWindow host;
        private readonly string path;
        private ShortcutSettings draft;
        internal Window Dialog { get; }
        private readonly TextBox search = new() { Padding = new Thickness(7) };
        private readonly ListBox navigation = new() { BorderThickness = new Thickness(0), MinWidth = 132 };
        private readonly StackPanel content = new();
        private readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        private readonly TextBlock error = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,4,0,4) };
        private readonly List<(string Section, string Name, TextBox Box, Func<bool> Validate)> numbers = new();
        private readonly List<(string Section, string Label, FrameworkElement Control, string? Action)> entries = new();
        private readonly Dictionary<string, StackPanel> sections = new();
        private readonly CommandHints hints;
        private readonly Border frame;
        private bool shortcutsBuilt;
        private string Selected => Categories[Math.Max(0, navigation.SelectedIndex)];

        internal PreferencesEditor(MainWindow host, string path, string category)
        {
            this.host = host;
            this.path = path;
            draft = host.Shortcuts.Copy();
            draft.Language = L.Language;
            Dialog = new Window { Owner = host, Title = L.T("Préférences de l’éditeur"), Width = 845, Height = 665,
                MinWidth = 560, MinHeight = 420, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var root = new DockPanel { Margin = new Thickness(16) };
            frame = new Border { Child = root, Margin = new Thickness(4), BorderThickness = new Thickness(1) };
            hints = CommandHints.Wrap(host, Dialog, frame, out var shell);
            Dialog.Content = shell;
            InputLanguageManager.Current.InputLanguageChanged += OnKeyboardChanged;
            Dialog.Closed += (_, _) => InputLanguageManager.Current.InputLanguageChanged -= OnKeyboardChanged;
            var footer = new StackPanel { Margin = new Thickness(0,8,0,0) };
            DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
            footer.Children.Add(error);
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            footer.Children.Add(actions);
            ButtonIn(actions, "Importer un profil…", Import);
            ButtonIn(actions, "Exporter le profil…", Export);
            ButtonIn(actions, "Annuler", Dialog.Close).IsCancel = true;
            ButtonIn(actions, "Enregistrer", Save).IsDefault = true;
            var label = new Label { Content = L.T("Rechercher un réglage ou une touche"), Target = search, Padding = new Thickness(0,0,0,4) };
            DockPanel.SetDock(label, Dock.Top); root.Children.Add(label);
            search.Margin = new Thickness(0,0,0,12);
            AutomationProperties.SetName(search, (string)label.Content);
            DockPanel.SetDock(search, Dock.Top); root.Children.Add(search);
            navigation.ItemsSource = Categories.Select(L.T).ToArray();
            navigation.SelectedIndex = Array.IndexOf(Categories, category);
            navigation.Margin = new Thickness(0,0,14,0);
            var categoryStyle = new Style(typeof(ListBoxItem));
            categoryStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10,7,10,7)));
            navigation.ItemContainerStyle = categoryStyle;
            AutomationProperties.SetName(navigation, L.T("Catégories"));
            DockPanel.SetDock(navigation, Dock.Left); root.Children.Add(navigation);
            scroll.Content = content; root.Children.Add(scroll);
            navigation.SelectionChanged += (_, _) => { search.Clear(); Filter(); };
            search.TextChanged += (_, _) => Filter();
            Build();
            Palette();
        }

        private void Palette()
        {
            Dialog.Resources = host.ActiveTheme.DarkDialogs ? host.Resources : new ResourceDictionary();
            Dialog.Background = frame.Background = host.MenuBack;
            navigation.Background = host.ThemeBrush("DialogNavigation");
            Dialog.Foreground = navigation.Foreground = host.MenuInk;
            frame.BorderBrush = host.ChromeBrush("#364455");
            error.Foreground = host.ThemeBrush("DialogError");
            hints.RefreshPalette();
        }

        private static Button ButtonIn(Panel row, string title, Action action)
        {
            var b = new Button { Content = L.T(title), Padding = new Thickness(8,5,8,5), Margin = new Thickness(2) };
            b.Click += (_, _) => action(); row.Children.Add(b); return b;
        }

        private void Add(string section, string label, FrameworkElement element, string? action = null)
        {
            entries.Add((section, label, element, action));
            sections[section].Children.Add(element);
        }

        private void Field(string section, string key, Control control)
        {
            string title = L.T(key);
            var row = new DockPanel { Margin = new Thickness(0,4,4,5) };
            control.Width = control is ComboBox ? 156 : 86;
            AutomationProperties.SetName(control, title);
            DockPanel.SetDock(control, Dock.Right); row.Children.Add(control);
            row.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            Add(section, title, row);
        }

        private void Number(string section, string key, double initial, double min, double max, double step, Action<double> set)
        {
            var box = new TextBox { Text = initial.ToString("0.########", L.Culture), VerticalContentAlignment = VerticalAlignment.Center };
            bool Read(out double v) => NumericExpression.TryEvaluate(box.Text, out v) && v >= min && v <= max;
            bool Commit()
            {
                if (!Read(out var v)) return false;
                set(v);
                if (error.Tag == box) { error.Text = ""; error.Tag = null; }
                return true;
            }
            void Step(int sign)
            {
                if (Read(out var value)) box.Text = Math.Clamp(Math.Round(value + step * sign, 8), min, max).ToString(L.Culture);
            }
            box.TextChanged += (_, _) => { if (Commit()) box.ClearValue(Control.BorderBrushProperty); };
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is Key.Up or Key.Down) { Step(e.Key == Key.Up ? 1 : -1); e.Handled = true; }
                if (e.Key == Key.Enter && Read(out var v)) { box.Text = v.ToString(L.Culture); e.Handled = true; }
            };
            box.LostKeyboardFocus += (_, _) => { if (Read(out var v)) box.Text = v.ToString(L.Culture); else box.BorderBrush = Brushes.IndianRed; };
            box.PreviewMouseWheel += (_, e) => { if (box.IsKeyboardFocused) { Step(Math.Sign(e.Delta)); e.Handled = true; } };
            box.ToolTip = $"{min.ToString(L.Culture)} – {max.ToString(L.Culture)}";
            numbers.Add((section, L.T(key), box, Commit));
            Field(section, key, box);
        }

        private void Toggle(string section, string key, bool initial, Action<bool> set)
        {
            var box = new CheckBox { Content = L.T(key), IsChecked = initial, Margin = new Thickness(0,6,0,6) };
            box.Checked += (_, _) => set(true); box.Unchecked += (_, _) => set(false);
            Add(section, L.T(key), box);
        }

        private ComboBox Choice(string section, string key, string[] items, int selected, Action<int> set)
        {
            var combo = new ComboBox { ItemsSource = items, SelectedIndex = selected };
            combo.SelectionChanged += (_, _) => { if (combo.SelectedIndex >= 0) set(combo.SelectedIndex); };
            Field(section, key, combo); return combo;
        }

        private void Build()
        {
            entries.Clear(); sections.Clear(); numbers.Clear(); content.Children.Clear(); shortcutsBuilt = false;
            foreach (var key in Categories)
            {
                var panel = new StackPanel { Margin = new Thickness(2,0,2,12) };
                panel.Children.Add(new TextBlock { Text = L.T(key), FontSize = 19, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,10) });
                sections.Add(key, panel); content.Children.Add(panel);
            }
            Choice(General, "Langue de l’interface", ["English", "Français"], draft.Language == "fr" ? 1 : 0, i => draft.Language = i == 1 ? "fr" : "en");
            var themes = host.editorThemes.Files.ToArray();
            int selectedTheme = Array.FindIndex(themes, theme => string.Equals(theme.Key, draft.Theme, StringComparison.OrdinalIgnoreCase));
            Choice(General, "Thème", themes.Select(theme => theme.Value.Name == "Classic" ? L.T("Classique") : theme.Key == "light" && theme.Value.Name == "Light" ? L.T("Clair") : theme.Value.Name).ToArray(),
                Math.Max(0, selectedTheme), i =>
            {
                string theme = themes[i].Key;
                var live = host.Shortcuts.Copy(); live.Theme = theme;
                try { live.Save(path); }
                catch (Exception ex) { error.Text = ex.Message; Build(); return; }
                draft.Theme = theme; host.Shortcuts = live; host.ChangeLanguage(L.Language); Palette();
            });
            Toggle(General, "Décorations animées des menus", draft.AnimatedMenus, v => draft.AnimatedMenus = v);
            Choice(General, "Disposition au démarrage", [L.T("Vue 3D"), L.T("Plan 2D"), L.T("Côte à côte"), L.T("Deux fenêtres")],
                (int)draft.InitialView, i => draft.InitialView = (StartupView)i);
            Choice(Graphics, "Mode plein écran", [L.T("Plein écran"), L.T("Plein écran fenêtré (sans bordure)")],
                draft.BorderlessFullscreen ? 1 : 0, i => draft.BorderlessFullscreen = i == 1);
            var v = draft.Views;
            Number(Graphics, "Luminosité de la scène 3D (%)", v.SceneBrightness,
                ViewPreferences.MinSceneBrightness, ViewPreferences.MaxSceneBrightness, 5, x => v.SceneBrightness = x);
            Number(Graphics, "Opacité de la grille 3D (%)", v.SurfaceGridOpacity, 0, 100, 5, x => v.SurfaceGridOpacity = x);
            Toggle(Graphics, "Grille sur les surfaces 3D", v.SurfaceGrid, x => v.SurfaceGrid = x);
            Toggle(Graphics, "Anticrénelage léger (FXAA)", v.Fxaa, x => v.Fxaa = x);
            Toggle(Graphics, "Afficher les textures des brushes", v.ShowTextures, x => v.ShowTextures = x);
            Toggle(Graphics, "Afficher le repère XYZ", v.OrientationAxes, x => v.OrientationAxes = x);
            Toggle(Graphics, "Effets de sélection", draft.SelectionFeedback, x => draft.SelectionFeedback = x);
            Toggle(Graphics, "Effets de construction", draft.ConstructionFeedback, x => draft.ConstructionFeedback = x);
            Number(Camera, "Vitesse de la caméra (×)", v.FlightMultiplier, ViewPreferences.MinFlightMultiplier, ViewPreferences.MaxFlightMultiplier, .25, x => v.FlightMultiplier = x);
            Number(Camera, "Rotation au clic droit (×)", v.LookSensitivity, .1, 5, .1, x => v.LookSensitivity = x);
            Number(Camera, "Orbite avec Alt + clic droit (×)", v.OrbitSensitivity, .1, 5, .1, x => v.OrbitSensitivity = x);
            Number(Camera, "Panoramique au clic milieu (×)", v.PanSensitivity, .1, 5, .1, x => v.PanSensitivity = x);
            Number(Camera, "Zoom à la molette (×)", v.ZoomSensitivity, .1, 5, .1, x => v.ZoomSensitivity = x);
            Number(Camera, "Champ de vision horizontal (°)", v.FieldOfView, 30, 110, 1, x => v.FieldOfView = x);
            Toggle(Camera, "Inverser la rotation verticale", v.InvertLookY, x => v.InvertLookY = x);
            Toggle(Camera, "Exiger le clic droit pour le vol au clavier", v.RequireRightButton, x => v.RequireRightButton = x);
            Number(PlanView, "Zoom à la molette (×)", v.PlanZoomSensitivity, .1, 5, .1, x => v.PlanZoomSensitivity = x);
            Toggle(PlanView, "Centrer le zoom sur le pointeur", v.PlanZoomToCursor, x => v.PlanZoomToCursor = x);
            Toggle(Tools, "Aimantation à la grille par défaut", draft.BrushTools.Snap, x => draft.BrushTools.Snap = x);
            Toggle(Tools, "Verrouiller les textures par défaut", draft.BrushTools.TextureLocked, x => draft.BrushTools.LockTexture = x);
            Toggle(Tools, "Verrouiller les UV par défaut", draft.BrushTools.LockUV, x =>
            {
                draft.BrushTools.LockTexture ??= draft.BrushTools.LockUV;
                draft.BrushTools.LockUV = x;
            });
            Add(Audio, string.Join(" ", EditorSoundLibrary.Cues.Select(c => L.T(c.Label)).Append(L.T("Volume des sons")).Append("WAV")), host.AudioControls(Dialog, draft.Audio));
            foreach (var section in new[]{ Camera, PlanView, Tools, Graphics, Audio })
            {
                var line = new WrapPanel { Margin = new Thickness(0,14,0,0) };
                ButtonIn(line, "Réinitialiser cette catégorie", () => Reset(section));
                Add(section, L.T("Réinitialiser cette catégorie"), line);
            }
            Filter();
        }

        private void Reset(string section)
        {
            var defaults = new ShortcutSettings(); var old = draft.Views; var v = defaults.Views;
            switch (section)
            {
                case Camera: draft.Views = v with { PlanZoomToCursor = old.PlanZoomToCursor, PlanZoomSensitivity = old.PlanZoomSensitivity,
                    SurfaceGrid = old.SurfaceGrid, OrientationAxes = old.OrientationAxes, ShowTextures = old.ShowTextures, Fxaa = old.Fxaa,
                    SceneBrightness = old.SceneBrightness, SurfaceGridOpacity = old.SurfaceGridOpacity }; break;
                case PlanView: old.PlanZoomToCursor = v.PlanZoomToCursor; old.PlanZoomSensitivity = v.PlanZoomSensitivity; break;
                case Graphics: old.SceneBrightness = v.SceneBrightness; old.SurfaceGridOpacity = v.SurfaceGridOpacity;
                    old.SurfaceGrid = v.SurfaceGrid; old.OrientationAxes = v.OrientationAxes; old.ShowTextures = v.ShowTextures; old.Fxaa = v.Fxaa; draft.BorderlessFullscreen = defaults.BorderlessFullscreen;
                    draft.SelectionFeedback = defaults.SelectionFeedback; draft.ConstructionFeedback = defaults.ConstructionFeedback; break;
                case Audio: draft.Audio = defaults.Audio; break;
                case Tools: draft.BrushTools = defaults.BrushTools; break;
            }
            error.Text = ""; Build();
        }

        private void OnKeyboardChanged(object sender, InputLanguageEventArgs e)
        {
            if (shortcutsBuilt && draft.Layout == KeyboardProfile.Automatic) Dialog.Dispatcher.InvokeAsync(Build);
        }

        private void KeyboardRows()
        {
            shortcutsBuilt = true;
            var detected = ShortcutSettings.DetectLayout();
            string auto = L.T("Automatique") + (detected == KeyboardProfile.Custom ? "" : " · " + detected.ToString().ToUpperInvariant());
            var layout = Choice(Keys, "Disposition du clavier", [auto, "AZERTY", "QWERTY", L.T("Personnalisée")],
                (int)draft.Layout, i => { draft.ChooseLayout((KeyboardProfile)i); Build(); });
            layout.Width = 215;
            Add(Keys, L.T("Navigation 3D"), new TextBlock { Text = L.T("Maintenez Maj en déplacement pour accélérer de 50 % (maximum 4×)."),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,4,0,8) });
            var presets = new WrapPanel();
            Add(Keys, L.T("Profils de raccourcis"), new TextBlock
            {
                Text = L.T("Les profils complètent les raccourcis libres. Enregistrez pour appliquer les changements."),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,4,0,4)
            });
            void Preset(string name, Func<Dictionary<string, Shortcut>> get) =>
                ButtonIn(presets, name, () =>
                {
                    var proposed = get();
                    var next = new Dictionary<string, Shortcut>(draft.Bindings);
                    foreach (var action in ShortcutSettings.Actions)
                    {
                        if (next[action.Label] != ShortcutSettings.Unassigned || action.IsFlight ||
                            action.Command.Key is >= Key.D0 and <= Key.D9 or >= Key.NumPad0 and <= Key.NumPad9) continue;
                        var candidate = proposed[action.Label];
                        if (candidate == ShortcutSettings.Unassigned || candidate.Key is >= Key.D0 and <= Key.D9 or >= Key.NumPad0 and <= Key.NumPad9) continue;
                        if (!next.Any(pair => pair.Value == candidate && ShortcutSettings.Conflicts(action.Label, pair.Key, candidate)))
                            next[action.Label] = candidate;
                    }
                    draft.Bindings = next;
                    error.Text = "";
                    Build();
                });
            Preset("Par défaut", ShortcutSettings.UnassignedBindings);
            Preset("Ergonomique", ShortcutSettings.ErgonomicBindings);
            Preset("Classique", ShortcutSettings.ClassicBindings);
            Preset("TrenchBroom AZERTY", ShortcutSettings.TrenchBroomBindings);
            Add(Keys, L.T("Par défaut") + " TrenchBroom AZERTY " + L.T("Ergonomique") + " " + L.T("Classique"), presets);
            foreach (var group in ShortcutSettings.Actions.GroupBy(a => a.Category))
            {
                Add(Keys, L.T(group.Key), new TextBlock { Text = L.T(group.Key), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,12,0,6) });
                foreach (var action in group)
                    Add(Keys, L.T(group.Key) + " " + L.ShortcutLabel(action.Label), host.ShortcutRow(draft, action, error, hints, () => { if (layout.SelectedIndex != (int)draft.Layout) layout.SelectedIndex = (int)draft.Layout; }), action.Label);
            }
        }

        private void Filter()
        {
            string query = search.Text.Trim();
            bool Matches(string s) => L.Culture.CompareInfo.IndexOf(s, query, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
            if (!shortcutsBuilt && (Selected == Keys || query.Length > 0)) KeyboardRows();
            var visible = new HashSet<string>();
            foreach (var e in entries)
            {
                bool show = query.Length == 0 ? Selected == e.Section : Matches(L.T(e.Section)) || Matches(e.Label) ||
                    e.Action != null && Matches(draft.Effective(e.Action).ToString());
                e.Control.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                if (show) visible.Add(e.Section);
            }
            foreach (var (section, panel) in sections) panel.Visibility = visible.Contains(section) ? Visibility.Visible : Visibility.Collapsed;
            if (noResults.Parent == null) content.Children.Add(noResults);
            noResults.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            scroll.ScrollToTop();
        }

        private readonly TextBlock noResults = new() { Text = L.T("Aucun réglage trouvé.") };

        private bool Valid()
        {
            foreach (var field in numbers)
            {
                if (field.Validate()) continue;
                search.Clear(); navigation.SelectedIndex = Array.IndexOf(Categories, field.Section);
                field.Box.Focus(); field.Box.SelectAll();
                error.Tag = field.Box; error.Text = field.Name + " · " + field.Box.ToolTip; return false;
            }
            return true;
        }

        private void Save()
        {
            if (!Valid()) return;
            try { draft.Save(path); }
            catch (Exception ex) { error.Text = L.T("Enregistrement impossible : ") + ex.Message; return; }
            var before = host.Shortcuts;
            host.Shortcuts = draft;
            if (before.Theme != draft.Theme || L.Language != draft.Language || before.AnimatedMenus != draft.AnimatedMenus)
                host.ChangeLanguage(draft.Language);
            else host.RefreshShortcutHints();
            host.Canvas.Feedback.Clear();
            host.projectPane?.ApplyViewPreferences();
            host.UpdateProjectContextBar();
            if (!host.TestMode) host.editorSounds.Configure(draft.Audio);
            Dialog.Close();
        }

        private void Import()
        {
            var picker = new OpenFileDialog { Filter = L.T("Profil Coat (*.json)|*.json"), CheckFileExists = true };
            if (picker.ShowDialog(Dialog) != true) return;
            try { draft = ShortcutSettings.LoadProfile(picker.FileName); error.Text = ""; Build(); }
            catch (Exception ex) { error.Text = ex.Message; }
        }

        private void Export()
        {
            if (!Valid()) return;
            var picker = new SaveFileDialog { FileName = "Coat-preferences.json", Filter = L.T("Profil Coat (*.json)|*.json"), DefaultExt = ".json" };
            if (picker.ShowDialog(Dialog) != true) return;
            try { draft.Save(picker.FileName); error.Text = ""; }
            catch (Exception ex) { error.Text = ex.Message; }
        }
    }
}
