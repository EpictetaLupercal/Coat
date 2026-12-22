// Coat — Epicteta Lupercal
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Coat;

public partial class MainWindow
{
    internal static void VerifyEditorPreferences(string output)
    {
        Directory.CreateDirectory(output);
        var report = new List<string>();
        void Check(bool ok, string message)
        {
            report.Add((ok ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Path.Combine(output, "checks.txt"), report);
            if (!ok) throw new InvalidOperationException(message);
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var path = Path.GetFullPath(Path.Combine(output, "profile.json"));
        var host = new MainWindow { TestMode = true, PreferencesPathOverride = path };
        var keys = ShortcutSettings.UnassignedBindings();
        keys["Dessin"] = new Shortcut(Key.F6, ModifierKeys.None);
        keys.Remove(ShortcutSettings.FullscreenAction);
        File.WriteAllText(path, JsonSerializer.Serialize(keys));
        host.LoadPreferences(); host.ShowInitialView(); host.Show(); InterfaceLayoutTests.Layout(host);
        Check(host.projectPane?.FlightSpeed == 480 && host.Shortcuts.Bindings["Dessin"].Key == Key.F6 &&
            host.Shortcuts.Bindings[ShortcutSettings.FullscreenAction].Key == Key.F11, "Legacy keyboard profile gains navigation defaults and retains custom bindings");
        var dialog = host.CreatePreferencesWindow(path);
        dialog.Show(); InterfaceLayoutTests.Layout(dialog);
        IEnumerable<T> Visible<T>() where T : FrameworkElement => InterfaceLayoutTests.Children<T>(dialog).Where(c => c.IsVisible);
        void Page(string label) { Visible<ListBox>().Single().SelectedItem = L.T(label); InterfaceLayoutTests.Layout(dialog); }
        T Named<T>(string label) where T : FrameworkElement => Visible<T>().Single(c => AutomationProperties.GetName(c) == L.T(label));
        void Click(string label) => Visible<Button>().Single(c => Equals(c.Content,L.T(label))).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        void Toggle(string label, bool value) => Visible<CheckBox>().Single(c => Equals(c.Content,L.T(label))).IsChecked = value;
        var search = Named<TextBox>("Rechercher un réglage ou une touche");
        search.Text = "F6"; InterfaceLayoutTests.Layout(dialog);
        Check(Named<Button>("Dessin").IsVisible, "Global search finds the assigned key across categories");
        search.Clear(); Page("Raccourcis clavier");
        Named<ComboBox>("Disposition du clavier").SelectedIndex = (int)KeyboardProfile.Qwerty;
        Check(Equals(Named<Button>("Vol avant").Content, "W") && Equals(Named<Button>("Vol gauche").Content, "A"),
            "QWERTY preview shows W and A");
        Named<ComboBox>("Disposition du clavier").SelectedIndex = (int)KeyboardProfile.Azerty;
        Check(Equals(Named<Button>("Vol avant").Content, "Z") && Equals(Named<Button>("Vol gauche").Content, "Q"),
            "AZERTY preview shows Z and Q");
        var flight = Named<Button>("Vol avant");
        flight.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        flight.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(flight)!, 0, Key.F9)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Named<ComboBox>("Disposition du clavier").SelectedIndex = (int)KeyboardProfile.Qwerty;
        Named<ComboBox>("Disposition du clavier").SelectedIndex = (int)KeyboardProfile.Custom;
        Check(Equals(Named<Button>("Vol avant").Content, "F9"), "Custom flight survives profile switching");
        var capture = Named<Button>("Dessin");
        void Assign(Key key)
        {
            capture.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            capture.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(capture)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        }
        Assign(Key.F11);
        Check(Equals(capture.Content, "F6"), "A conflicting fullscreen binding is rejected");
        Assign(Key.F7);
        Page("Caméra 3D");
        Named<TextBox>("Vitesse de la caméra (×)").Text = "0.5*4";
        Named<TextBox>("Rotation au clic droit (×)").Text = "2";
        Named<TextBox>("Orbite avec Alt + clic droit (×)").Text = "0.5";
        Named<TextBox>("Champ de vision horizontal (°)").Text = "120";
        Click("Enregistrer");
        Check(dialog.IsVisible && host.projectPane!.FlightSpeed == 480, "Out-of-range values block saving without changing the camera");
        Named<TextBox>("Champ de vision horizontal (°)").Text = "75";
        Toggle("Inverser la rotation verticale", true);
        Toggle("Exiger le clic droit pour le vol au clavier", true);
        SaveVisual((FrameworkElement)dialog.Content, Path.Combine(output, "preferences-camera.png"));
        Page("Options graphiques");
        Named<TextBox>("Luminosité de la scène 3D (%)").Text = "110";
        Named<TextBox>("Opacité de la grille 3D (%)").Text = "40";
        Toggle("Grille sur les surfaces 3D", false); Toggle("Afficher le repère XYZ", false);
        Toggle("Afficher les textures des brushes", false);
        Page("Plan 2D"); Toggle("Centrer le zoom sur le pointeur", false); Named<TextBox>("Zoom à la molette (×)").Text = "2";
        Page("Sons de l’éditeur"); Named<Slider>("Volume des sons").Value = 29;
        Page("Édition des brushes"); Toggle("Aimantation à la grille par défaut", false);
        Page("Apparence"); Named<ComboBox>("Disposition au démarrage").SelectedIndex = (int)StartupView.Detached;
        Click("Enregistrer"); InterfaceLayoutTests.Layout(host);
        var saved = ShortcutSettings.LoadProfile(path);
        Check(saved.Layout == KeyboardProfile.Custom && saved.Effective("Vol avant").Key == Key.F9, "Custom flight persists after saving");
        Check(!dialog.IsVisible && saved.Views.FlightMultiplier == 2 && saved.Bindings["Dessin"].Key == Key.F7 &&
            saved.Audio.Volume == 29 && host.projectPane!.FlightSpeed == 960, "Saving applies and persists the camera speed, key and sound settings together");
        Check(saved.Views.SceneBrightness == 110 && saved.Views.SurfaceGridOpacity == 40,
            "The 3D brightness and grid opacity settings persist independently");
        host.projectPane!.CheckPreferenceCamera(Check);
        Check(!host.projectPane.GridSnap && !saved.BrushTools.Snap,
            "Brush snapping defaults reach the active construction tool");
        var center = host.Canvas.Center; var zoom = host.Canvas.Zoom;
        host.Canvas.ZoomAt(new Point(20,40), 120);
        Check(host.Canvas.Center == center && Math.Abs(host.Canvas.Zoom / zoom - 1.15*1.15) < 1e-8, "Plan zoom uses its own sensitivity and center");
        var transfer = Path.Combine(output, "transferred.json");
        saved.Save(transfer);
        var imported = ShortcutSettings.LoadProfile(transfer);
        Check(imported.Views == saved.Views && imported.Audio.Volume == 29 && imported.InitialView == StartupView.Detached &&
            imported.Bindings.SequenceEqual(saved.Bindings), "A transferred profile round-trips layout, navigation, sound and keys");
        var bad = Path.Combine(output,"not-a-profile.json"); File.WriteAllText(bad, "{}");
        try { ShortcutSettings.LoadProfile(bad); Check(false,"Invalid profile accepted"); }
        catch (InvalidDataException) { Check(true,"Unrelated JSON is rejected"); }
        dialog = host.PreferencesDialog(path, "Caméra 3D"); dialog.Show(); InterfaceLayoutTests.Layout(dialog);
        Click("Réinitialiser cette catégorie");
        Check(Named<TextBox>("Vitesse de la caméra (×)").Text == "1", "Reset restores the camera defaults in the draft");
        Click("Annuler");
        Check(host.Shortcuts.Views.FlightMultiplier == 2 && ShortcutSettings.Load(path).Views.LookSensitivity == 2, "Cancel discards the reset");
        host.projectPane.FlightStops = 2;
        host.Close();
        var restart = new MainWindow { TestMode = true, PreferencesPathOverride = path };
        restart.LoadPreferences(); restart.ShowInitialView(); restart.Show(); InterfaceLayoutTests.Layout(restart);
        Check(restart.projectPane?.FlightSpeed == 1920 && restart.secondScreen?.IsVisible == true, "A fresh editor restores toolbar speed and opens the two-window layout");
        restart.ChangeLanguage("fr");
        dialog = restart.CreatePreferencesWindow(path); dialog.Show(); InterfaceLayoutTests.Layout(dialog);
        Named<TextBox>("Rechercher un réglage ou une touche").Text = "camera"; InterfaceLayoutTests.Layout(dialog);
        Check(Named<TextBox>("Vitesse de la caméra (×)").IsVisible, "French search finds camera settings without typing accents");
        dialog.Close(); restart.SetDualLayout(DualLayout.Off); restart.Close(); app.Shutdown();
    }
}

internal sealed partial class Project3DPane
{
    internal void CheckPreferenceCamera(Action<bool,string> check)
    {
        check(camera.FieldOfView == 75 && axes.Visibility == Visibility.Collapsed && !ShowSurfaceGrid && !showTextures,
            "Perspective uses the saved field of view, axes, surface-grid and material switches");
        var oldYaw = azimuth; var oldPitch = elevation;
        navButton = MouseButton.Right; navMoved = true; pointerLast = new Point(10,10);
        UpdateNavigation(new Point(20,15));
        check(Math.Abs(azimuth-oldYaw+.18)<1e-8 && Math.Abs(elevation-oldPitch+.09)<1e-8, "Right-drag uses the chosen look rate and inverted Y axis");
        oldYaw = azimuth; navOrbit = true; UpdateNavigation(new Point(30,15));
        check(Math.Abs(azimuth-oldYaw+.045)<1e-8, "Alt + right-drag has an independent orbit rate");
        navOrbit = false; navMoved = false;
        check(!HandleFlightKey(new Shortcut(Key.Z, ModifierKeys.None)), "Keyboard flight waits for right-click when required");
    }
}
