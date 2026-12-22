// Coat — Epicteta Lupercal
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Coat;

public record Shortcut(Key Key, ModifierKeys Modifiers)
{
    public override string ToString() => Key == Key.None ? L.T("Non attribué") : (Modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (Modifiers.HasFlag(ModifierKeys.Shift) ? L.T("Maj+") : "") + (Modifiers.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + L.KeyName(Key);
}
public record ShortcutAction(string Label, Shortcut Command, Shortcut Default)
{
    internal bool IsView3D => Label == ShortcutSettings.View3DFrameAction;
    internal bool IsFlight => ShortcutSettings.FlightDefaults.ContainsKey(Label);
    internal bool IsGeneral => !IsView3D && !IsFlight && Label != ShortcutSettings.ProjectionToggleAction;
    internal bool IsPlanArrow => Label is "Vue à gauche" or "Vue à droite" or "Vue en haut" or "Vue en bas";
    internal bool HasExplicitDefault => IsView3D || IsFlight || IsPlanArrow || Label is "Grouper" or "Dissocier" or "Enregistrer" or "Enregistrer sous" or ShortcutSettings.ProjectionToggleAction or ShortcutSettings.CyclePlanAxisAction or "Confirmer" or ShortcutSettings.FocusAction or ShortcutSettings.FullscreenAction or ShortcutSettings.CycleClipAction;

    public string Category => Label.StartsWith("Grille ") ? "Grille" : Label switch
    {
        "Nouveau" or "Ouvrir" or "Enregistrer" or "Enregistrer sous" or "Importer une image" or "Exporter en PNG…" or "Exporter en SVG…" or "Exporter en .map…" or "Exporter en OBJ…" or "Quitter" or "Charger le plan d’exemple" or "Ouvert récemment" or "Effacer la liste" => "Fichiers",
        "Sélection" or "Dessin" or "Gomme" or "Coloriage" or "Shapes" or "Annotations" or "Rectangle" or "Cercle" or "Escaliers droits" or "Escaliers en L" or "Escaliers en U" or "Escaliers en colimaçon" or "Aucun outil" => "Outils",
        "Sélection de points" or "Sélection d’arêtes" or "Sélection de zones" or "Translation" or "Rotation" or "Échelle" or "Sélection sur plusieurs niveaux" or "Ignorer les groupes" or "Organisation" or "Renommer le groupe" or "Sélectionner le groupe suivant" => "Sélection et transformations",
        "Aide" or "Préférences" or ShortcutSettings.FullscreenAction => "Interface",
        _ when IsView3D || IsFlight || Label == ShortcutSettings.ProjectionToggleAction => "Vue 3D",
        _ when Label.StartsWith("Vue ") || Label.StartsWith("Niveau") || Label is "Cadrer" or "Grille visible" or "Longueurs visibles" or ShortcutSettings.FocusAction or ShortcutSettings.CyclePlanAxisAction => "Navigation et affichage",
        _ => "Édition"
    };
}
public partial class ShortcutSettings
{
    internal const string View3DFrameAction = "Cadrer le cube (Vue 3D)";
    internal const string FocusAction = "Mode Focus";
    internal const string FullscreenAction = "Basculer en plein écran";
    internal const string CycleClipAction = "Parcourir les côtés de coupe";
    internal const string ProjectionToggleAction = "Basculer la projection 3D";
    internal const string CyclePlanAxisAction = "Parcourir les axes du plan";
    private const int CurrentShortcutVersion = 6;
    internal static readonly IReadOnlyDictionary<string, Key> FlightDefaults = new Dictionary<string, Key>
    {
        ["Vol avant"] = Key.Z, ["Vol gauche"] = Key.Q, ["Vol arrière"] = Key.S,
        ["Vol droite"] = Key.D, ["Vol haut"] = Key.A, ["Vol bas"] = Key.X,
        ["Vol avant (flèche)"] = Key.Up, ["Vol arrière (flèche)"] = Key.Down,
        ["Vol gauche (flèche)"] = Key.Left, ["Vol droite (flèche)"] = Key.Right
    };
    internal static readonly Shortcut FocusDefault = new(Key.Oem2, ModifierKeys.None);
    internal static readonly string[] FeatureLabels = {
        "Synchronisation Unreal", "Renvoyer la scène à Unreal",
        "Brush convexe", "Coupe", "Cisaillement", "Balayage", "Points de contrôle", "Ouvrir les attributs de face", "Quitter l’outil", "Cadrer la sélection 3D",
        "Maximiser la vue", CycleClipAction, "Verrouiller les UV", "Verrouiller les textures", "Coller aux coordonnées d’origine", "Magnétisme de grille",
        "Pas gauche","Pas droite","Pas avant","Pas arrière","Pas haut","Pas bas",
        "Copie gauche","Copie droite","Copie avant","Copie arrière","Copie haut","Copie bas",
        FocusAction, "Ping : repère", "Ping : à revoir", "Ping : à tester",
        "Miroir", "Modificateurs", "Appliquer le miroir", "Différence",
        "Ignorer les groupes", "Dissoudre les sommets", "Dissoudre les arêtes", "Cote", "Appliquer la cote", "Utiliser les réglages du jeton", "Ronde", "Jeton", "Dégradé", "Remplissage", "Double flèche", "Appliquer les flèches", "Appliquer le dégradé",
        "Accrochage : sommets, milieux et grille", "Flèche au début", "Flèche à la fin", "Triangle", "Ouverte", "Diamant", "Couleur de fin…", "Appliquer le jeton", "Supprimer le jeton",
        "Exporter en PNG…", "Exporter en SVG…", "Exporter en .map…", "Exporter en OBJ…", "Charger le plan d’exemple", "Quitter", "Revenir à l’origine", "À propos de Coat",
        "Supprimer ce niveau", "Appliquer la hauteur", "Affecter", "Sélection sur plusieurs niveaux", "Organisation", "Renommer le groupe", "Sélectionner le groupe suivant",
        "Rectangle", "Cercle", "Escaliers droits", "Escaliers en L", "Escaliers en U", "Escaliers en colimaçon", "Tourne à gauche", "Tourne à droite",
        "Remplir une zone", "Colorer les lignes", "Lignes continues", "Tirets longs", "Tirets courts", "Remplissage uni", "Remplissage à bandes", "Remplissage à points",
        "◉  Roue de couleurs…", "Utiliser cette couleur", "Colorer la sélection", "Définir la couleur des murs", "Couleur des murs…", "Appliquer les coordonnées", "Déplacer la sélection", "Extruder avec ce décalage", "Appliquer la rotation", "Appliquer l’échelle", "Échelle uniforme",
        "Appliquer le texte", "Supprimer le texte", "Appliquer à l’image", "Retirer l’image", "Afficher sous la grille", "Ouvert récemment", "Effacer la liste", "Zoom avant", "Zoom arrière", "Aucun outil",
        "Augmenter le pas de grille", "Réduire le pas de grille",
        "Modifier la hauteur", "Modifier le nombre de points", "Modifier le nombre de marches", "Modifier l’angle", "Modifier la largeur"
    };
    public static readonly List<ShortcutAction> Actions = CreateActions();
    public Dictionary<string, Shortcut> Bindings { get; set; } = NewBindings();
    private static Dictionary<string, Shortcut> NewBindings()
    {
        var bindings = UnassignedBindings();
        foreach (var action in Actions.Where(a => a.Command.Key is >= Key.D0 and <= Key.D9))
            bindings[action.Label] = action.Command;
        return bindings;
    }
    public ViewPreferences Views { get; set; } = new();
    public BrushDefaults BrushTools { get; set; } = new();
    public StartupView InitialView { get; set; } = StartupView.Perspective;
    internal ShortcutSettings Copy()
    {
        var copy = (ShortcutSettings)MemberwiseClone();
        copy.Bindings = new(Bindings);
        copy.CustomFlight = new(CustomFlight);
        copy.Audio = Audio.Copy();
        copy.Views = Views with { };
        copy.BrushTools = BrushTools with { };
        return copy;
    }
    public bool BorderlessFullscreen { get; set; } = true;
    public string Theme { get; set; } = "classic";
    public bool AnimatedMenus { get; set; } = true;
    public bool SelectionFeedback { get; set; } = true;
    public bool ConstructionFeedback { get; set; } = true;
    public EditorAudioSettings Audio { get; set; } = new();
    public string Language { get; set; } = "en";
    public int ShortcutVersion { get; set; }
    public static readonly Shortcut Unassigned = new(Key.None, ModifierKeys.None);
    public static Dictionary<string, Shortcut> UnassignedBindings() => Actions.ToDictionary(a => a.Label, a => a.HasExplicitDefault ? a.Default : Unassigned);
    public static Dictionary<string, Shortcut> ErgonomicBindings() => Actions.ToDictionary(a => a.Label, a => a.Default);
    public static Dictionary<string, Shortcut> ClassicBindings() => Actions.ToDictionary(a => a.Label, a => a.HasExplicitDefault ? a.Default : a.Command);
    public static Dictionary<string,Shortcut> TrenchBroomBindings()
    {
        var result=Actions.ToDictionary(a=>a.Label,_=>Unassigned);
        var ctrl=ModifierKeys.Control; var shift=ModifierKeys.Shift; var alt=ModifierKeys.Alt;
        void Bind(string name,Key key,ModifierKeys mods=ModifierKeys.None)=>result[name]=new(key,mods);
        foreach(var (name,key) in new[]{("Brush convexe",Key.B),("Coupe",Key.C),("Sélection de points",Key.V),
            ("Sélection d’arêtes",Key.E),("Sélection de zones",Key.F),("Rotation",Key.R),("Échelle",Key.T),("Cisaillement",Key.G),
            ("Balayage",Key.Y),("Points de contrôle",Key.P),("Confirmer",Key.Enter),("Désélectionner / annuler le geste",Key.Escape),
            ("Augmenter le pas de grille",Key.Home),("Réduire le pas de grille",Key.End),("Grille visible",Key.D0),("Verrouiller les UV",Key.U),
            ("Vol avant",Key.Z),("Vol arrière",Key.S),("Vol gauche",Key.Q),("Vol droite",Key.D),("Vol haut",Key.A),("Vol bas",Key.X),("Supprimer",Key.Delete)})
            Bind(name,key);
        foreach(var (name,key) in new[]{("Cadrer la sélection 3D",Key.U),("Maximiser la vue",Key.Space),("Annuler",Key.Z),
            ("Rétablir",Key.Y),("Dupliquer",Key.D),("Copier",Key.C),("Coller",Key.V),("Couper",Key.X),
            ("Enregistrer",Key.S),("Ouvrir",Key.O),("Nouveau",Key.N),(CycleClipAction,Key.Enter),("Ouvrir les attributs de face",Key.D3)})
            Bind(name,key,ctrl);
        Bind("Quitter l’outil",Key.Escape,shift); Bind("Coller aux coordonnées d’origine",Key.V,ctrl|alt);Bind("Magnétisme de grille",Key.D0,alt);
        for(int i=0;i<9;i++) Bind($"Grille {1<<i} u",Key.D1+i);
        foreach(var (dir,key) in new[]{("gauche",Key.Left),("droite",Key.Right),("avant",Key.Up),("arrière",Key.Down),("haut",Key.PageUp),("bas",Key.PageDown)})
        {Bind("Pas "+dir,key);Bind("Copie "+dir,key,ctrl);}
        foreach (var (action, key) in FlightDefaults) Bind(action, key);
        Bind(ProjectionToggleAction, Key.NumPad5);
        Bind(CyclePlanAxisAction, Key.Space);
        Bind(FullscreenAction, Key.F11);
        Validate(result);return result;
    }
    private static List<ShortcutAction> CreateActions()
    {
        var list = new List<ShortcutAction>();
        void Add(string label, Key key, ModifierKeys mods = ModifierKeys.None) => list.Add(new(label, new(key, mods), new(key, mods)));
        Add("Nouveau", Key.N, ModifierKeys.Control); Add("Ouvrir", Key.O, ModifierKeys.Control); Add("Enregistrer", Key.S, ModifierKeys.Control); Add("Enregistrer sous", Key.S, ModifierKeys.Control | ModifierKeys.Shift);
        Add("Annuler", Key.Z, ModifierKeys.Control); Add("Rétablir", Key.Y, ModifierKeys.Control); Add("Rétablir (alternatif)", Key.Z, ModifierKeys.Control | ModifierKeys.Shift);
        Add("Importer une image", Key.I, ModifierKeys.Control); Add("Tout sélectionner", Key.A, ModifierKeys.Control); Add("Dupliquer", Key.D, ModifierKeys.Control); Add("Grouper", Key.G, ModifierKeys.Control); Add("Dissocier", Key.G, ModifierKeys.Control | ModifierKeys.Shift);
        Add("Copier", Key.C, ModifierKeys.Control); Add("Couper", Key.X, ModifierKeys.Control); Add("Coller", Key.V, ModifierKeys.Control); Add("Niveaux supérieurs visibles", Key.H);
        Add("Sélection", Key.V); Add("Dessin", Key.D); Add("Gomme", Key.E); Add("Coloriage", Key.C); Add("Shapes", Key.R); Add("Annotations", Key.T);
        Add("Sélection de points", Key.P); Add("Sélection d’arêtes", Key.L); Add("Sélection de zones", Key.F);
        Add("Désélectionner / annuler le geste", Key.Escape); Add("Niveau supérieur", Key.PageUp); Add("Niveau inférieur", Key.PageDown); Add("Supprimer", Key.Delete); Add("Supprimer (alternatif)", Key.Back);
        Add("Cadrer", Key.Home); Add("Grille visible", Key.G); Add("Longueurs visibles", Key.M); Add("Aide", Key.F1);
        Add("Niveaux inférieurs visibles", Key.H, ModifierKeys.Shift);
        Add("Translation", Key.W); Add("Rotation", Key.R, ModifierKeys.Shift); Add("Échelle", Key.S, ModifierKeys.Shift);
        Add("Préférences", Key.OemComma, ModifierKeys.Control);
        foreach (var (label, key) in new[] { ("Vue à gauche", Key.Left), ("Vue à droite", Key.Right), ("Vue en haut", Key.Up), ("Vue en bas", Key.Down) }) { Add(label, key); Add(label + " (rapide)", key, ModifierKeys.Shift); }
        int[] steps = { 1, 2, 4, 8, 16, 32, 64, 128, 256, 512 };
        for (int i = 0; i < 10; i++) { Add("Grille " + steps[i] + " u", i == 9 ? Key.D0 : Key.D1 + i); Add("Grille " + steps[i] + " u (pavé)", i == 9 ? Key.NumPad0 : Key.NumPad1 + i); }
        foreach (var label in FeatureLabels.Concat(FlightDefaults.Keys)) list.Add(new(label, new(Key.None, ModifierKeys.None), new(Key.None, ModifierKeys.None)));
        list.Add(new("Confirmer", new(Key.Enter, ModifierKeys.None), new(Key.Enter, ModifierKeys.None)));
        Add(View3DFrameAction, Key.F);
        Add(ProjectionToggleAction, Key.NumPad5);
        Add(CyclePlanAxisAction, Key.Space);
        Add(FullscreenAction, Key.F11);
        return list.Select(a => a with { Default = a.Label switch
        {
            "Sélection de points" => new(Key.Z, ModifierKeys.None),
            "Sélection d’arêtes" => new(Key.X, ModifierKeys.None),
            "Cadrer" => new(Key.A, ModifierKeys.None),
            FocusAction => FocusDefault,
            CycleClipAction => new(Key.Enter, ModifierKeys.Control),
            _ => FlightDefaults.TryGetValue(a.Label, out var key) ? new(key, ModifierKeys.None) : a.Command
        } }).ToList();
    }
    public bool Translate(ref Key key, ref ModifierKeys modifiers)
    {
        var gesture = new Shortcut(key, modifiers); var action = Actions.FirstOrDefault(a => a.IsGeneral && gesture.Key != Key.None && Bindings.GetValueOrDefault(a.Label) == gesture);
        if (action == null) return false;
        key = action.Command.Key; modifiers = action.Command.Modifiers; return true;
    }
    public static void Validate(Dictionary<string, Shortcut> bindings) => Validate(bindings, false);

    private static void Validate(Dictionary<string, Shortcut> bindings, bool legacy)
    {
        if (bindings.Count != Actions.Count || Actions.Any(a => !bindings.ContainsKey(a.Label))) throw new InvalidDataException(L.T("Raccourcis invalides, réservés ou en double."));
        var assigned = bindings.Where(p => p.Value != Unassigned).ToList();
        if (assigned.Any(p => p.Value == null || !Enum.IsDefined(p.Value.Key) || p.Value.Key is Key.None or Key.System or Key.ImeProcessed or Key.DeadCharProcessed or Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin || (p.Value.Modifiers & ~(ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift)) != 0 || p.Value.Key == Key.Space && p.Value.Modifiers == ModifierKeys.None && p.Key != CyclePlanAxisAction || p.Value.Key == Key.F4 && p.Value.Modifiers == ModifierKeys.Alt)) throw new InvalidDataException(L.T("Raccourcis invalides, réservés ou en double."));
        var conflicts = assigned.GroupBy(p => p.Value).Where(group => group.Count() > 1);
        foreach (var group in conflicts)
            foreach (var pair in group)
                if (group.Any(other => (!legacy || FlightDefaults.ContainsKey(pair.Key) == FlightDefaults.ContainsKey(other.Key)) &&
                    Conflicts(pair.Key, other.Key, group.Key)))
                    throw new InvalidDataException(L.T("Conflit de raccourci : ") + string.Join(" / ", group.Select(p => L.ShortcutLabel(p.Key))));
    }

    internal static bool Conflicts(string first, string second, Shortcut key)
    {
        if (first == second) return false;
        if (first == FullscreenAction || second == FullscreenAction) return true;
        if (first == View3DFrameAction || second == View3DFrameAction)
            return FlightDefaults.ContainsKey(first) || FlightDefaults.ContainsKey(second);
        if (first == ProjectionToggleAction || second == ProjectionToggleAction)
            return key != new Shortcut(Key.NumPad5, ModifierKeys.None) ||
                first != "Grille 16 u (pavé)" && second != "Grille 16 u (pavé)";
        bool flight = FlightDefaults.ContainsKey(first);
        if (flight == FlightDefaults.ContainsKey(second)) return true;
        string other = flight ? second : first;
        return other is "Grouper" or "Dissocier" or "Enregistrer" or "Enregistrer sous" or "Ouvrir" or "Nouveau"
            or "Annuler" or "Rétablir" or "Supprimer" or "Coupe" or "Brush convexe" or "Confirmer"
            or "Augmenter le pas de grille" or "Réduire le pas de grille" || other.StartsWith("Grille ", StringComparison.Ordinal);
    }

    public void Save(string path) { Validate(EffectiveBindings()); Validate(Bindings); Views.Validate(); BrushTools.Validate(); Language = L.Normalize(Language); ShortcutVersion = CurrentShortcutVersion; Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!); MainWindow.WriteAtomic(path, JsonSerializer.Serialize(this, Plan.JsonOptions)); }
    public static ShortcutSettings Load(string path) => Read(path, false);
    internal static ShortcutSettings LoadProfile(string path) => Read(path, true);
    private static ShortcutSettings Read(string path, bool importing)
    {
        if (!importing && !File.Exists(path)) return new();
        string json = File.ReadAllText(path); using var document = JsonDocument.Parse(json);
        if (importing && (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("Bindings", out var keys) || keys.ValueKind != JsonValueKind.Object ||
            !keys.EnumerateObject().Any(p => Actions.Any(a => a.Label == p.Name))))
            throw new InvalidDataException(L.T("Ce fichier ne contient pas de profil Coat."));
        var settings = document.RootElement.TryGetProperty("Bindings", out _) ? JsonSerializer.Deserialize<ShortcutSettings>(json) : new ShortcutSettings { Bindings = JsonSerializer.Deserialize<Dictionary<string, Shortcut>>(json)! };
        var bindings = settings?.Bindings ?? throw new InvalidDataException(L.T("Préférences vides."));
        if (bindings.Remove("Appliquer le booléen", out var previousBoolean)) bindings.TryAdd("Différence", previousBoolean);
        // Preserve existing bindings, including a deliberate unassignment or an occupied default key.
        foreach (var action in Actions.Where(a => !bindings.ContainsKey(a.Label)))
            bindings[action.Label] = action.HasExplicitDefault && !DefaultInUse(action) ? action.Default : Unassigned;
        if (settings!.ShortcutVersion < 3)
            foreach (var action in Actions.Where(a => a.IsFlight && bindings[a.Label] == Unassigned))
                if (!DefaultInUse(action)) bindings[action.Label] = action.Default;
        if (settings.ShortcutVersion < 4 && bindings[CycleClipAction] == Unassigned)
        {
            var cycle = Actions.First(a => a.Label == CycleClipAction);
            if (!bindings.ContainsValue(cycle.Default)) bindings[CycleClipAction] = cycle.Default;
        }
        settings.Audio ??= new();
        settings.Views ??= new();
        if (settings.ShortcutVersion < 5)
        {
            if (settings.Views.FieldOfView == 56) settings.Views.FieldOfView = ViewPreferences.DefaultFieldOfView;
            foreach (var action in Actions.Where(a => a.IsPlanArrow && bindings[a.Label] == Unassigned))
                if (!DefaultInUse(action)) bindings[action.Label] = action.Default;
        }
        bool legacy = settings.ShortcutVersion < 6;
        if (legacy)
        {
            if (FlightDefaults.Any(item => bindings[item.Key] != new Shortcut(item.Value, ModifierKeys.None)))
                settings.Layout = KeyboardProfile.Custom;
            foreach (var action in Actions.Where(a => a.Label is "Grouper" or "Dissocier" or "Enregistrer" or "Enregistrer sous"))
                if (bindings[action.Label] == Unassigned && !DefaultInUse(action)) bindings[action.Label] = action.Default;
        }
        settings.CustomFlight ??= new();
        if (!Enum.IsDefined(settings.Layout)) settings.Layout = KeyboardProfile.Custom;
        settings.ShortcutVersion = CurrentShortcutVersion;
        if (document.RootElement.TryGetProperty("Views", out var view) && view.ValueKind == JsonValueKind.Object &&
            !view.TryGetProperty(nameof(ViewPreferences.FlightMultiplier), out _) &&
            view.TryGetProperty("FlightSpeed", out var legacySpeed) && legacySpeed.TryGetDouble(out double unitsPerSecond))
            settings.Views.FlightMultiplier = unitsPerSecond / ViewPreferences.StandardFlightSpeed;
        settings.Views.Validate();
        settings.BrushTools ??= new();
        settings.BrushTools.Validate();
        if (!Enum.IsDefined(settings.InitialView)) settings.InitialView = StartupView.Perspective;
        Validate(bindings, legacy); settings!.Language = L.Normalize(settings.Language); return settings;

        bool DefaultInUse(ShortcutAction action) => bindings.Any(p =>
            p.Value == action.Default && Conflicts(action.Label, p.Key, action.Default));
    }
}
public partial class MainWindow
{
    public ShortcutSettings Shortcuts { get; set; } = new();
    internal string? PreferencesPathOverride { get; set; }
    private string PreferencesPath => PreferencesPathOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Coat", "preferences.json");
    private readonly List<(MenuItem Item, Shortcut Default)> shortcutMenus = new();
    private static readonly Dictionary<string, (Key Key, TransformKind Transform)> selectionShortcuts = new()
    {
        ["Translation"] = (Key.T, TransformKind.Translation),
        ["Rotation"] = (Key.R, TransformKind.Rotation),
        ["Échelle"] = (Key.S, TransformKind.Scale)
    };
    private bool HasTransformSelection => Canvas.SelectedBrushes.Count > 0 || Canvas.SelectionPoints().Count > 0 || Canvas.SelectedAnnotations.Count > 0;

    internal string ButtonShortcut(string action)
    {
        var binding = ShortcutSettings.FlightDefaults.ContainsKey(action) ? Shortcuts.Effective(action) : Shortcuts.Bindings.GetValueOrDefault(action);
        if (HasTransformSelection && projectPane?.IsKeyboardFocused != true)
        {
            if (selectionShortcuts.TryGetValue(action, out var contextual)) return L.KeyName(contextual.Key);
            if (binding is { Modifiers: ModifierKeys.None } && selectionShortcuts.Values.Any(value => value.Key == binding.Key))
                return "";
        }
        return binding is { Key: not Key.None } ? binding.ToString() : "";
    }
    public void LoadPreferences()
    {
        try { Shortcuts = ShortcutSettings.Load(PreferencesPath); ChangeLanguage(Shortcuts.Language); projectPane?.ApplyViewPreferences(); LoadRecent(); }
        catch (Exception ex) { Notify(L.T("Préférences non chargées : ") + ex.Message); }
        if (!TestMode) editorSounds.Configure(Shortcuts.Audio);
    }
    private static Shortcut? ParseHint(string text)
    {
        if (text == "") return null;
        if (Enum.TryParse<Key>(text, out var plainKey)) return new(plainKey, ModifierKeys.None);
        try { var g = (KeyGesture)new KeyGestureConverter().ConvertFromInvariantString(text.Replace("Maj", "Shift").Replace("Suppr", "Delete").Replace("Origine", "Home"))!; return new(g.Key, g.Modifiers); } catch { return null; }
    }
    private string CurrentHint(Shortcut original)
    {
        var action = ShortcutSettings.Actions.FirstOrDefault(a => a.IsGeneral && a.Command == original);
        return action == null ? original.ToString() : Shortcuts.Bindings[action.Label].Key == Key.None ? "" : Shortcuts.Bindings[action.Label].ToString();
    }
    private void RefreshShortcutHints()
    {
        foreach (var (item, original) in shortcutMenus) item.InputGestureText = CurrentHint(original);
        foreach (var pair in featureMenus) { var key = Shortcuts.Bindings[pair.Value]; pair.Key.InputGestureText = key.Key == Key.None ? "" : key.ToString(); }
        UpdateStatus();
    }
    public Window CreatePreferencesWindow(string? settingsPath = null) => PreferencesDialog(settingsPath, "Apparence");
    private void ShowPreferences() { Canvas.CancelGesture(); CreatePreferencesWindow().ShowDialog(); }
}
