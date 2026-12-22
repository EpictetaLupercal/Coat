// Coat — Epicteta Lupercal
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;

namespace Coat;

public partial class MainWindow
{
    internal static void VerifyCameraProjections(string output)
    {
        Directory.CreateDirectory(output);
        string report = Path.Combine(output, "checks.txt");
        File.WriteAllText(report, "");
        void Check(bool success, string message)
        {
            File.AppendAllLines(report, [(success ? "PASS " : "FAIL ") + message]);
            if (!success) throw new InvalidOperationException(message);
        }

        string path = Path.Combine(output, "camera-profile.json");
        var defaults = new ShortcutSettings();
        Check(defaults.Views.FieldOfView == 95 && defaults.Bindings[ShortcutSettings.ProjectionToggleAction].Key == Key.NumPad5 &&
            defaults.Bindings[ShortcutSettings.CyclePlanAxisAction].Key == Key.Space &&
            ShortcutSettings.FlightDefaults.Where(item => item.Key.EndsWith("(flèche)")).Select(item => defaults.Bindings[item.Key].Key)
                .ToHashSet().SetEquals([Key.Up, Key.Down, Key.Left, Key.Right]), "New profiles have the 95° lens and all camera shortcut defaults");
        ShortcutSettings.Validate(ShortcutSettings.ClassicBindings());
        ShortcutSettings.Validate(ShortcutSettings.ErgonomicBindings());
        ShortcutSettings.Validate(ShortcutSettings.TrenchBroomBindings());
        var older = new ShortcutSettings { ShortcutVersion = 4 };
        older.Views.FieldOfView = 56;
        older.Bindings["Vue à gauche"] = ShortcutSettings.Unassigned;
        older.Bindings["Vue à droite"] = new(Key.F7, ModifierKeys.None);
        older.Bindings["Vue en haut"] = ShortcutSettings.Unassigned;
        older.Bindings["Pas avant"] = new(Key.Up, ModifierKeys.None);
        File.WriteAllText(path, JsonSerializer.Serialize(older, Plan.JsonOptions));
        var migrated = ShortcutSettings.Load(path);
        Check(migrated.Views.FieldOfView == 95, "The old 56° default migrates to 95°");
        Check(migrated.Bindings["Vue à gauche"].Key == Key.Left && migrated.Bindings["Vue à droite"].Key == Key.F7 &&
            migrated.Bindings["Vue en haut"] == ShortcutSettings.Unassigned && migrated.Bindings["Pas avant"].Key == Key.Up,
            "The upgrade assigns available plan arrows and preserves custom bindings and nudge commands");
        older.Views.FieldOfView = 75;
        File.WriteAllText(path, JsonSerializer.Serialize(older, Plan.JsonOptions));
        Check(ShortcutSettings.Load(path).Views.FieldOfView == 75, "The migration preserves a customized field of view");
        older.Views.FieldOfView = 56;
        older.Bindings[ShortcutSettings.ProjectionToggleAction] = new(Key.F8, ModifierKeys.None);
        older.Save(path);
        var current = ShortcutSettings.Load(path);
        Check(current.Views.FieldOfView == 56 && current.Bindings[ShortcutSettings.ProjectionToggleAction].Key == Key.F8,
            "The field of view and custom projection shortcut round-trip");

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new MainWindow { TestMode = true, Width = 1250, Height = 880, ShowInTaskbar = false };
        host.Shortcuts.AnimatedMenus = false;
        var plan = new Plan { Grid = 16 };
        plan.Brushes.Add(BrushGeometry.Prism(new(0, 0, 64, [new(-64,-64), new(64,-64), new(64,64), new(-64,64)]), "camera-box"));
        host.LoadDocument(plan, "");
        host.ShowPerspective();
        host.Show();
        InterfaceLayoutTests.Layout(host);
        var pane = host.EnsureBrushPane();
        pane.CheckCameraProjections(Check);

        void Press(FrameworkElement element, Key key, RoutedEvent inputEvent) =>
            element.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(element)!, 0, key) { RoutedEvent = inputEvent });
        void FocusView(FrameworkElement view)
        {
            Window.GetWindow(view)!.Activate();
            view.Focus();
            InterfaceLayoutTests.Layout(host);
        }
        host.SetDualLayout(DualLayout.Detached);
        InterfaceLayoutTests.Layout(host);
        FocusView(pane);
        Press(pane, Key.NumPad5, Keyboard.PreviewKeyDownEvent);
        Check(pane.UsesOrthographicCamera, "NumPad5 switches the detached 3D viewport");
        host.Shortcuts.Bindings[ShortcutSettings.ProjectionToggleAction] = new(Key.F8, ModifierKeys.None);
        Press(pane, Key.F8, Keyboard.PreviewKeyDownEvent);
        Check(!pane.UsesOrthographicCamera, "A rebound key switches the detached viewport back to perspective");
        FocusView(host.Canvas);
        var planCenter = host.Canvas.Center;
        Press(host.Canvas, Key.Left, Keyboard.PreviewKeyDownEvent);
        Check(host.Canvas.Center.X < planCenter.X && host.Canvas.Center.Y == planCenter.Y, "Left arrow pans the plan left on a new profile");
        Press(host.Canvas, Key.Right, Keyboard.PreviewKeyDownEvent);
        Check(Math.Abs(host.Canvas.Center.X - planCenter.X) < 1e-8, "Right arrow pans the plan right on a new profile");
        Press(host.Canvas, Key.Down, Keyboard.PreviewKeyDownEvent);
        Check(host.Canvas.Center.Y < planCenter.Y && Math.Abs(host.Canvas.Center.X - planCenter.X) < 1e-8, "Down arrow pans the plan down on a new profile");
        Press(host.Canvas, Key.Up, Keyboard.PreviewKeyDownEvent);
        Check((host.Canvas.Center - planCenter).Length < 1e-8, "Up arrow pans the plan up on a new profile");
        Press(host.Canvas, Key.Space, Keyboard.PreviewKeyDownEvent);
        Check(host.Canvas.PlanAxes.IsTop, "Pressing Space preserves the existing pan gesture");
        Press(host.Canvas, Key.Space, Keyboard.PreviewKeyUpEvent);
        Check(host.Canvas.PlanAxes.Index == 1 && !pane.UsesOrthographicCamera,
            "Releasing Space cycles the focused plan without changing the 3D projection");
        Check(host.Shortcuts.Bindings["Grouper"] == new Shortcut(Key.G, ModifierKeys.Control) &&
            host.Shortcuts.Bindings["Dissocier"] == new Shortcut(Key.G, ModifierKeys.Control | ModifierKeys.Shift),
            "Default group and ungroup bindings are Ctrl+G and Ctrl+Shift+G");
        // Exercise the real key routing without injecting modifier keys into the Windows desktop.
        host.Shortcuts.Bindings["Grouper"] = new(Key.F6, ModifierKeys.None);
        host.Shortcuts.Bindings["Dissocier"] = new(Key.F7, ModifierKeys.None);
        foreach (var view in new FrameworkElement[] { host.Canvas, pane })
        {
            FocusView(view);
            foreach (var (key, step) in host.steps.Select((step,i) => (i == 9 ? Key.D0 : Key.D1 + i, step)))
            {
                Press(view, key, Keyboard.PreviewKeyDownEvent);
                Check(host.Document.Grid == step, $"{view.GetType().Name} {key} grid {step}");
                FocusView(view);
            }
            host.Canvas.SelectSceneBrushes(host.Document.Brushes);
            Press(view, Key.F6, Keyboard.PreviewKeyDownEvent);
            Check(host.Document.Groups.Count == 1 && view.IsKeyboardFocused, "Group keeps the originating view focused");
            Press(view, Key.F7, Keyboard.PreviewKeyDownEvent);
            Check(host.Document.Groups.Count == 0 && host.Canvas.SelectedBrushes.Count > 0 && view.IsKeyboardFocused,
                "Ungroup retains editable selection and focus");
            host.Undo();
            Check(host.Document.Groups.Count == 1, "Undo ungroup");
            host.Undo();
            Check(host.Document.Groups.Count == 0, "Undo group");
        }
        FocusView(pane);
        pane.HandleFlightKey(new(Key.Up, ModifierKeys.None));
        FocusView(host.Canvas);
        Check(!pane.IsMovingForTest, "Flight stops when focus leaves the viewport");
        host.Close();
        app.Shutdown();
    }
}

internal sealed partial class Project3DPane
{
    internal bool IsMovingForTest => flightKeys.Count != 0;
    internal bool UsesOrthographicCamera => IsOrthographic;

    internal void CheckCameraProjections(Action<bool, string> check)
    {
        Refresh();
        Frame();
        check(!IsOrthographic && camera.FieldOfView == 95, "The main 3D viewport opens in perspective with a 95° lens");
        Basis(out var forward, out var right, out _);
        var homeTarget = target;
        foreach (var layout in new[] { KeyboardProfile.Azerty, KeyboardProfile.Qwerty })
        {
            host.Shortcuts.ChooseLayout(layout);
            var front = layout == KeyboardProfile.Azerty ? Key.Z : Key.W;
            var leftKey = layout == KeyboardProfile.Azerty ? Key.Q : Key.A;
            check(!HandleFlightKey(new(Key.S, ModifierKeys.Control)), "Ctrl+S never starts flight");
            check(HandleFlightKey(new(front, ModifierKeys.Shift)), $"{layout} accepts Shift before movement");
            void Step(bool boost, double speed)
            {
                var before = target;
                AdvanceFlight(.125, boost);
                check(Math.Abs((target - before).Length - speed * .125) < .001, $"{layout} speed {speed} with boost {boost}");
            }
            Step(true, 720);
            Step(false, 480);
            check(HandleFlightKey(new(leftKey, ModifierKeys.None)), $"{layout} left key joins the diagonal");
            Step(true, 720);
            FlightStops = 2;
            Step(true, 1920);
            FlightStops = 0;
            StopFlight();
            target = homeTarget;
            UpdateCamera();
        }
        host.Shortcuts.ChooseLayout(KeyboardProfile.Automatic);
        foreach (var (key, direction) in new[] { (Key.Up, forward), (Key.Down, forward * -1), (Key.Left, right * -1), (Key.Right, right) })
        {
            bool bound = HandleFlightKey(new(key, ModifierKeys.None));
            AdvanceFlight(.125);
            StopFlight();
            check(bound && (B3.From(target) - B3.From(homeTarget) - direction * (FlightSpeed * .125)).Length < 1e-7,
                $"{key} arrow moves the 3D camera in the expected direction");
            target = homeTarget;
            UpdateCamera();
        }

        var center = B3.From(target);
        var left = center - right * 30;
        var rightPoint = center + right * 30;
        var nearOffset = forward * -40;
        double Width(B3 offset) => (Project(rightPoint + offset)!.Value - Project(left + offset)!.Value).Length;
        double perspectiveCenterWidth = Width(default);
        check(Width(nearOffset) > perspectiveCenterWidth, "Perspective scales equal spans according to depth");

        ToggleProjection();
        check(Math.Abs(Width(default) - perspectiveCenterWidth) < 1e-8 && Math.Abs(Width(nearOffset) - Width(default)) < 1e-8,
            "Orthographic projection matches framing at the target and keeps equal spans at different depths");
        var hitPosition = new B3(24, -12, 64);
        var hitScreen = Project(hitPosition)!.Value;
        var worldHit = PlanePoint(hitScreen, hitPosition, B3.Axis(2));
        check(worldHit is { } hit && (hit - hitPosition).Length < 1e-7 &&
            Pick(hitScreen) is { } picked && (picked.Point - hitPosition).Length < 1e-5,
            "The orthographic editing ray and WPF surface picking land on the same point");
        var clipped = ClipDisplayLine(left, rightPoint - left, viewport.RenderSize, 0, 1);
        check(clipped is { } span && (span.Start - Project(left)!.Value).Length < 1e-8 &&
            (span.End - Project(rightPoint)!.Value).Length < 1e-8, "The displayed axes and selection overlays share the scene projection");

        var initialEye = Eye;
        ZoomCamera(120);
        check(Eye == initialEye && Width(default) > perspectiveCenterWidth, "Orthographic zoom changes scale without moving the camera");
        var brush = scene.Single(b => b.Id == "camera-box");
        host.Canvas.SelectSceneBrushes([brush]);
        FrameSelection(false);
        check(brush.Corners.All(point => Project(point) is { } pixel && InViewport(pixel)),
            "Frame selection contains every corner in orthographic mode");
        double framedWidth = Width(default);
        ToggleProjection();
        check(!IsOrthographic && Math.Abs(Width(default) - framedWidth) < 1e-8, "Switching back preserves the target plane's zoom");
    }
}
