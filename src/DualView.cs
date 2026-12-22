// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Coat;

public enum StartupView { Perspective, Plan, Split, Detached }

public partial class MainWindow
{
    private enum DualLayout { Off, Perspective, Split, Detached }
    private DualLayout dualLayout;
    internal void ShowPerspective() => SetDualLayout(DualLayout.Perspective);
    internal void ShowInitialView()
    {
        if (Shortcuts.InitialView == StartupView.Detached && !IsLoaded)
        {
            Loaded += OpenDetached;
            return;
        }
        SetDualLayout(Shortcuts.InitialView switch
        {
            StartupView.Plan => DualLayout.Off, StartupView.Split => DualLayout.Split,
            StartupView.Detached => DualLayout.Detached, _ => DualLayout.Perspective
        });
        void OpenDetached(object sender, RoutedEventArgs e)
        {
            Loaded -= OpenDetached;
            SetDualLayout(DualLayout.Detached);
        }
    }
    private bool swappedViews;
    private Grid? viewArea;
    private Grid? planPane, planViewport, chromeRoot;
    private Border? planToolbarFrame;
    private FrameworkElement? planOptions;
    private ContentControl? detachedSlot;
    private Grid? detachedBody;
    private CommandHints? detachedHints;
    private Project3DPane? projectPane;
    private Window? secondScreen;

    private void AddDualViewCommands(MenuItem options)
    {
        var menu = Menu(L.T("Double vue"));
        Add(menu, L.T("Côte à côte"), "", () => SetDualLayout(DualLayout.Split));
        Add(menu, L.T("Deux fenêtres"), "", () => SetDualLayout(DualLayout.Detached));
        Add(menu, L.T("Plan seul"), "", () => SetDualLayout(DualLayout.Off));
        Add(menu, L.T("Réinitialiser la caméra 3D"), "", () => projectPane?.Frame());
        options.Items.Add(menu);
    }

    private void SetDualLayout(DualLayout layout)
    {
        if (layout == dualLayout) { secondScreen?.Activate(); return; }
        if (layout == DualLayout.Off) { swappedViews = false; projectPane?.DiscardBrushPreview(); }
        dualLayout = layout;
        ArrangeViews();
        UpdateInspector();
    }

    private void OnViewportMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.XButton2)
        {
            var active = IsActive ? this : secondScreen?.IsActive == true ? secondScreen : (Window)sender;
            bool perspective = dualLayout == DualLayout.Perspective ||
                dualLayout == DualLayout.Detached && ReferenceEquals(Window.GetWindow(projectPane!), active) ||
                dualLayout == DualLayout.Split && projectPane?.IsKeyboardFocusWithin == true;
            FrameViewportSelection(perspective);
            e.Handled = true;
        }
        else if (e.ChangedButton == MouseButton.XButton1 && dualLayout is DualLayout.Split or DualLayout.Detached)
        {
            e.Handled = true;
            swappedViews = !swappedViews;
            ArrangeViews();
        }
    }

    private void FrameViewportSelection(bool perspective)
    {
        if (projectPane != null) projectPane.FrameSelection(plan: !perspective);
        else if (!perspective) Canvas.FrameSelection();
    }

    private static void DetachView(FrameworkElement? view)
    {
        if (view == null) return;
        if (view.Parent is Panel panel) panel.Children.Remove(view);
        else if (view.Parent is ContentControl host) host.Content = null;
    }

    private void ArrangeViews()
    {
        if (viewArea == null || planPane == null) return;
        PlacePlanToolbar();
        DetachView(planPane);
        DetachView(projectPane);
        var split = viewArea.ColumnDefinitions.Count == 3
            ? (viewArea.ColumnDefinitions[0].Width, viewArea.ColumnDefinitions[2].Width)
            : (new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star));
        viewArea.Children.Clear();
        viewArea.ColumnDefinitions.Clear();
        if (rts != null)
        {
            Grid.SetColumn(rts.ProgressOverlay, 0);
            viewArea.Children.Add(rts.ProgressOverlay);
        }

        if (dualLayout != DualLayout.Detached && secondScreen is { } previous)
        {
            secondScreen = null;
            detachedSlot = null;
            detachedBody = null;
            detachedInspector = null;
            detachedHints = null;
            previous.Close();
        }
        Grid.SetColumn(planPane, 0);
        if (dualLayout == DualLayout.Off)
        {
            viewArea.Children.Add(planPane);
            return;
        }

        EnsureBrushPane();
        if(projectContextBar == null) RefreshProjectToolbar();
        projectPane!.Observe();
        if (dualLayout == DualLayout.Perspective)
        {
            Grid.SetColumn(projectPane, 0);
            viewArea.Children.Add(projectPane);
            if (IsActive) projectPane.Focus();
            return;
        }
        FrameworkElement first = swappedViews ? projectPane : planPane;
        FrameworkElement second = swappedViews ? planPane : projectPane;
        Grid.SetColumn(first, 0);
        viewArea.Children.Add(first);

        if (dualLayout == DualLayout.Split)
        {
            viewArea.ColumnDefinitions.Add(new ColumnDefinition { Width = split.Item1, MinWidth = 190 });
            viewArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            viewArea.ColumnDefinitions.Add(new ColumnDefinition { Width = split.Item2, MinWidth = 190 });
            var splitter = new GridSplitter { HorizontalAlignment = HorizontalAlignment.Stretch, Background = ChromeBrush("#364455"),
                ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
            Grid.SetColumn(splitter, 1);
            Grid.SetColumn(second, 2);
            viewArea.Children.Add(splitter);
            viewArea.Children.Add(second);
        }
        else
        {
            if (secondScreen == null)
            {
                var window = new Window
                {
                    Owner = this, Width = 1100, Height = 650, MinWidth = 650, MinHeight = 240,
                    WindowStartupLocation = WindowStartupLocation.Manual, Left = Left + 60, Top = Top + 60,
                    Background = ThemeBrush("PerspectiveBackground")
                };
                window.PreviewMouseUp += OnViewportMouseUp;
                window.PreviewKeyDown += OnKeyFromPane;
                window.Closed += (_, _) =>
                {
                    fullscreenWindows.Remove(window);
                    if (secondScreen != window) return;
                    if (detachedSlot != null) detachedSlot.Content = null;
                    detachedSlot = null;
                    detachedBody = null;
                    detachedInspector = null;
                    detachedHints = null;
                    secondScreen = null;
                    SetDualLayout(DualLayout.Off);
                };
                secondScreen = window;
                detachedSlot = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
                detachedBody = new Grid();
                detachedBody.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 300 });
                detachedBody.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                detachedBody.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(inspectorWidth), MinWidth = 264, MaxWidth = 540 });
                detachedBody.Children.Add(detachedSlot);
                var divider = new GridSplitter { HorizontalAlignment = HorizontalAlignment.Stretch,
                    ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
                Grid.SetColumn(divider, 1);
                detachedBody.Children.Add(divider);
                InstallDetachedInspector();
                detachedHints = CommandHints.Wrap(this, window, detachedBody, out var shell);
                window.Content = shell;
                RefreshDetachedTheme();
            }
            secondScreen.Title = "Coat — " + L.T(swappedViews ? "Plan 2D" : "Vue 3D");
            detachedSlot!.Content = second;
            if (!secondScreen.IsVisible) secondScreen.Show();
        }
        if (first.IsKeyboardFocusWithin || second.IsKeyboardFocusWithin) return;
        if (secondScreen?.IsActive == true) (swappedViews ? Canvas : second).Focus();
        else if (IsActive) (first == planPane ? Canvas : first).Focus();
    }

    private void InstallDetachedInspector()
    {
        if (detachedInspector != null) detachedBody!.Children.Remove(detachedInspector);
        detachedInspector = new InspectorPanel(this);
        Grid.SetColumn(detachedInspector, 2);
        detachedBody!.Children.Add(detachedInspector);
    }

    private bool planAxisOnSpaceUp;

    private void OnPlanAxisKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || !planAxisOnSpaceUp) return;
        planAxisOnSpaceUp = false;
        if (!Canvas.IsKeyboardFocused) return;
        Canvas.CyclePlanAxis();
        e.Handled = true;
    }

    private void OnKeyFromPane(object sender, KeyEventArgs e)
    {
        if (sender is Window active && HandleFullscreenKey(active, e)) return;
        if(e.OriginalSource is TextBox or Slider || Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase) return;
        var physical=e.Key==Key.System?e.SystemKey:e.Key;
        if (physical is Key.Space or Key.Enter && Keyboard.Modifiers == ModifierKeys.None &&
            e.OriginalSource is Button button && (mainInspector?.IsAncestorOf(button) == true || detachedInspector?.IsAncestorOf(button) == true))
            return;
        var binding = new Shortcut(physical, Keyboard.Modifiers);
        if (projectPane is { IsKeyboardFocused: true } focused3D)
        {
            if (binding == Shortcuts.Bindings.GetValueOrDefault(ShortcutSettings.ProjectionToggleAction))
            {
                if (!e.IsRepeat) focused3D.ToggleProjection();
                e.Handled = true;
                return;
            }
            if (physical == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
            {
                if (!e.IsRepeat && !focused3D.TryDeactivateTool()) focused3D.BrushKey(Key.Escape);
                e.Handled = true;
                return;
            }
            if (e.IsRepeat) { e.Handled = true; return; }
            if (focused3D.HandleFlightKey(binding)) { e.Handled = true; return; }
        }
        if (physical == Key.Escape && projectPane?.CancelActiveInput() == true) { e.Handled = true; return; }
        var assigned=ShortcutSettings.Actions.FirstOrDefault(a=>a.IsGeneral && Shortcuts.Bindings.GetValueOrDefault(a.Label)==binding);
        if (e.IsRepeat && assigned != null && !assigned.IsPlanArrow)
        {
            e.Handled = true;
            return;
        }
        bool inPlan=Canvas.IsKeyboardFocusWithin;
        if (Canvas.IsKeyboardFocused && assigned?.Label == ShortcutSettings.CyclePlanAxisAction)
        {
            if (!e.IsRepeat)
            {
                if (binding == new Shortcut(Key.Space, ModifierKeys.None)) planAxisOnSpaceUp = true;
                else Canvas.CyclePlanAxis();
            }
            e.Handled = true;
            return;
        }
        if(inPlan && (assigned?.Label is "Coupe" or "Cisaillement" or "Balayage" or "Points de contrôle" || Document.Brushes.Count>0 || Document.Patches.Count>0))
            EnsureBrushPane().SyncPlanScene();
        if(Keyboard.FocusedElement is UVEditor && assigned?.Label is string uvAction && uvAction.StartsWith("Pas ",StringComparison.Ordinal) && projectPane is {} uvPane)
        {
            uvPane.Nudge(uvPane.StepDirection(uvAction[4..],true),false);
            faceUvEditor?.Focus();e.Handled=true;return;
        }
        bool inPlanClipOptions = contextBar.IsKeyboardFocusWithin && Canvas.Tool == EditorTool.Select &&
            SharedBrushPane?.ActiveTool == EditorTool.Clip3D && assigned?.Label is ShortcutSettings.CycleClipAction or "Confirmer";
        if(SharedBrushPane is {} pane && (inPlan || inPlanClipOptions || pane.IsKeyboardFocusWithin) &&
            RouteBrushCommand(pane,assigned?.Label,inPlan || inPlanClipOptions,e.IsRepeat)) {e.Handled=true;return;}
        if (projectPane != null && (projectPane.IsKeyboardFocusWithin || e.OriginalSource is System.Windows.Media.Visual source && (source == projectPane || projectPane.IsAncestorOf(source))))
        {
            if (e.OriginalSource is TextBox) return;
            if (binding == Shortcuts.Bindings.GetValueOrDefault(ShortcutSettings.View3DFrameAction)) return;
            var action = assigned;
            if (action?.Label == "Sélection")
            {
                if (!e.IsRepeat) DefaultBrushTool();
                e.Handled = true;
                return;
            }
            if ((action?.Label.StartsWith("Grille ", StringComparison.Ordinal) == true &&
                action.Command.Key is >= Key.D0 and <= Key.D9 or >= Key.NumPad0 and <= Key.NumPad9) ||
                action?.Label is "Annuler" or "Rétablir" or "Rétablir (alternatif)" or "Nouveau" or "Ouvrir" or
                    "Augmenter le pas de grille" or "Réduire le pas de grille" or "Enregistrer" or "Enregistrer sous" or
                    "Préférences" or "Aide")
                OnKey(sender, e);
            return;
        }
        OnKey(sender, e);
    }

    private void PlacePlanToolbar()
    {
        if (planToolbarFrame == null || planOptions == null || chromeRoot == null || planPane == null) return;
        bool docked = dualLayout != DualLayout.Off;
        var parent = docked ? planPane : chromeRoot;
        if (planToolbarFrame.Parent == parent) return;
        DetachView(planToolbarFrame);
        DetachView(planOptions);
        Grid.SetRow(planToolbarFrame, docked ? 0 : 1);
        Grid.SetRow(planOptions, docked ? 1 : 2);
        chromeRoot.RowDefinitions[1].Height = docked ? new GridLength(0) : new GridLength(48);
        parent.Children.Add(planToolbarFrame);
        parent.Children.Add(planOptions);
    }

    internal CommandHints? DetachedHints => detachedHints;

    internal CommandHints ResolveHints(Button target, CommandHints fallback) =>
        detachedHints != null && ReferenceEquals(Window.GetWindow(target), secondScreen) ? detachedHints : fallback;

    private void RefreshDetachedTheme()
    {
        if (secondScreen != null)
        {
            secondScreen.Resources = Resources;
            secondScreen.Background = Background;
            secondScreen.Foreground = Foreground;
            secondScreen.FontFamily = FontFamily;
            secondScreen.FontSize = FontSize;
            secondScreen.Language = Language;
            detachedHints?.RefreshPalette();
        }
    }

    internal void ChangeGridStep(int direction)
    {
        int index = Array.IndexOf(steps, Document.Grid);
        SetGrid(steps[Math.Clamp(index + direction, 0, steps.Length - 1)]);
        ObserveProject3D();
    }

    internal void ObserveProject3D()
    {
        if (dualLayout != DualLayout.Off) projectPane?.Observe();
    }

    internal void ObserveStandalonePerspective()
    {
        if (dualLayout == DualLayout.Perspective) projectPane?.Observe();
    }
}

