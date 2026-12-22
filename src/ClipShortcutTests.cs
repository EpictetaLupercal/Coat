// Coat — Epicteta Lupercal
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Coat;

public partial class MainWindow
{
    [DllImport("user32.dll")] private static extern bool GetKeyboardState([Out] byte[] state);
    [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] state);

    // WPF reads modifiers from this thread. Do not inject keystrokes into other windows.
    private static bool Enter(UIElement target, bool control)
    {
        byte[] previous = new byte[256];
        if (!GetKeyboardState(previous)) throw new InvalidOperationException("Unable to read thread keyboard state");
        var state = new byte[256];
        if (control) state[0x11] = state[0xA2] = 0x80;
        try
        {
            if (!SetKeyboardState(state)) throw new InvalidOperationException("Unable to set test modifiers");
            var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, Key.Enter)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            target.RaiseEvent(e);
            return e.Handled;
        }
        finally { SetKeyboardState(previous); }
    }

    internal static void VerifyClipShortcut(string output)
    {
        Directory.CreateDirectory(output);
        var checks = new List<string>();
        void Check(bool ok, string message)
        {
            checks.Add((ok ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Path.Combine(output, "checks.txt"), checks);
            if (!ok) throw new InvalidOperationException(message);
        }
        const string cycle = ShortcutSettings.CycleClipAction;
        var chord = new Shortcut(Key.Enter, ModifierKeys.Control);
        foreach (var preset in new[] { ShortcutSettings.UnassignedBindings(), ShortcutSettings.ClassicBindings(),
            ShortcutSettings.ErgonomicBindings(), ShortcutSettings.TrenchBroomBindings() })
            Check(preset[cycle] == chord && preset["Confirmer"] == new Shortcut(Key.Enter, ModifierKeys.None), "Preset separates cycling from confirmation");
        string path = Path.Combine(output,"keys.json");
        var keys = ShortcutSettings.UnassignedBindings(); keys[cycle] = ShortcutSettings.Unassigned;
        ShortcutSettings Migrate()
        {
            File.WriteAllText(path, JsonSerializer.Serialize(new { Bindings = keys, ShortcutVersion = 3 }));
            return ShortcutSettings.Load(path);
        }
        Check(Migrate().Bindings[cycle] == chord, "Previous default profile gains the clip shortcut");
        keys["Dessin"] = chord;
        Check(Migrate().Bindings[cycle] == ShortcutSettings.Unassigned, "Migration preserves a conflicting custom binding");
        keys[cycle] = new(Key.F9, ModifierKeys.None);
        Check(Migrate().Bindings[cycle] == keys[cycle], "A customized clip shortcut survives migration");
        var settings = Migrate(); settings.Bindings[cycle] = ShortcutSettings.Unassigned; settings.Save(path);
        Check(ShortcutSettings.Load(path).Bindings[cycle] == ShortcutSettings.Unassigned, "Clearing the new default survives a restart");

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new MainWindow { TestMode = true, ShowInTaskbar = false };
        host.Shortcuts.AnimatedMenus = false;
        var plan = new Plan { Grid = 16 };
        var box = BrushGeometry.Prism(new(0,0,96,[new(0,0),new(128,0),new(128,128),new(0,128)]), "box");
        plan.Brushes.Add(box); host.LoadDocument(plan, ""); host.ShowPerspective(); host.Show();
        InterfaceLayoutTests.Layout(host);
        var pane = host.EnsureBrushPane();
        host.SetTool(EditorTool.Select);
        foreach (int targetMode in new[]{0,1,2})
        {
            host.Canvas.SelectedBrushes.Add(box.Id);
            pane.ActiveTool = EditorTool.Clip3D; host.UpdateInspector();
            InterfaceLayoutTests.Layout(host);
            pane.ClipMode = 2;
            pane.SetTestClipPlane(box);
            host.Activate(); pane.Focus();
            string before = host.Document.Serialize();
            var previous = host.History.Latest;
            var menu = InterfaceLayoutTests.Children<ComboBox>(pane).Single(b => AutomationProperties.GetName(b) == L.T(cycle));
            for (int expected = 0; expected <= targetMode; expected++)
            {
                Check(Enter(pane, true) && pane.ClipMode == expected && menu.SelectedIndex == expected &&
                    pane.ClipPreviewCount == (expected == 2 ? 2 : 1) && host.Document.Serialize() == before && host.History.Latest == previous,
                    "Ctrl+Enter advances only the preview, preserving the clip plane, document and undo history (mode " + expected + ")");
            }
            Check(Enter(pane, false) && pane.ClipPreviewCount == 0 && host.Document.Brushes.Count == (targetMode == 2 ? 2 : 1)
                && host.Document.Brushes.All(b => b.Corners.Max(p => p.X)-b.Corners.Min(p => p.X) == 64) &&
                (targetMode == 2 || host.Document.Brushes.Single().Corners.Min(p => p.X) == targetMode * 64),
                "Enter commits exactly the geometry shown for mode " + targetMode);
            host.Undo(); InterfaceLayoutTests.Layout(host);
            Check(host.Document.Brushes.Count == 1 && host.Document.Brushes[0].Corners.Max(p=>p.X) == 128 &&
                host.History.Latest == previous, "One undo restores the original brush");
        }
        host.SetDualLayout(DualLayout.Split);
        host.SetProjectTool(pane, EditorTool.Clip3D);
        InterfaceLayoutTests.Layout(host);
        pane.SetTestClipPlane(box);
        var planSelector = InterfaceLayoutTests.Children<ComboBox>(host.contextBar).Single(b => AutomationProperties.GetName(b) == L.T(cycle));
        var apply = InterfaceLayoutTests.Children<Button>(host.contextBar).Single(b => Equals(b.Content,L.T("Valider")));
        var original = host.Document.Serialize();
        apply.Focus();
        Check(Enter(apply, true) && pane.ClipMode == 0 && host.Document.Serialize() == original,
            "Ctrl+Enter over the plan toolbar's Apply button cycles instead of accepting the cut");
        host.Canvas.Focus();
        Check(Enter(host.Canvas, true) && planSelector.SelectedIndex == 1 && pane.ClipMode == 1,
            "The plan viewport cycles the same mode as the perspective");
        Check(host.RouteBrushCommand(pane, cycle, true, true) && host.RouteBrushCommand(pane, "Confirmer", true, true) &&
            pane.ClipMode == 1 && host.Document.Serialize() == original,
            "Holding Enter or releasing Ctrl mid-hold cannot cycle again or commit");
        Check(Enter(host.Canvas, false) && pane.ClipPreviewCount == 0 && host.Document.Brushes.Single().Corners.Min(p => p.X) == 64,
            "A fresh Enter in the plan applies the chosen side");
        host.Close(); app.Shutdown();
    }
}

internal sealed partial class Project3DPane
{
    internal int ClipPreviewCount => proposals.Values.Sum(parts => parts.Count);
    internal void SetTestClipPlane(SolidBrush b)
    {
        objects.Clear(); objects.Add(b.Id);
        clips.Clear(); clips.Add(new(64,32,96)); clips.Add(new(64,96,96));
        clipNormal = B3.Axis(2);
        UpdateClip();
    }
}
