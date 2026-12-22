// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Coat;
public partial class MainWindow
{
    private DockPanel ShortcutRow(ShortcutSettings profile, ShortcutAction action, TextBlock error, CommandHints hints, Action changed)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
        var clear = new Button { Content = "×", Width = 28, Margin = new Thickness(4, 0, 0, 0), ToolTip = L.T("Effacer ce raccourci") };
        System.Windows.Automation.AutomationProperties.SetName(clear,L.T("Effacer ce raccourci")); clear.ToolTip=L.ShortcutLabel(action.Label); hints.Bind(clear);
        DockPanel.SetDock(clear, Dock.Right); row.Children.Add(clear);
        var capture = new Button { Content = profile.Effective(action.Label).ToString(), Width = 180, Padding = new Thickness(8), ToolTip = L.T("Cliquez puis pressez une combinaison") };
        hints.Bind(capture);
        void Assign(Shortcut candidate)
        {
            var next = profile.EffectiveBindings();
            next[action.Label] = candidate;
            try
            {
                ShortcutSettings.Validate(next);
                if (action.IsFlight)
                {
                    profile.Layout = KeyboardProfile.Custom;
                    profile.Bindings = next;
                }
                else profile.Bindings[action.Label] = candidate;
                error.Text = "";
                changed();
            }
            catch (Exception ex) { error.Text = ex.Message; }
            capture.Content = profile.Effective(action.Label).ToString();
        }
        clear.Click += (_, _) => Assign(ShortcutSettings.Unassigned);
        bool capturing = false;
        capture.Click += (_, _) => { capturing = true; capture.Content = L.T("Pressez les touches…"); capture.Focus(); };
        capture.PreviewKeyDown += (_, e) =>
        {
            if (!capturing) return;
            e.Handled = true; var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt) return;
            Assign(new Shortcut(key, Keyboard.Modifiers));
            capturing = false;
        };
        capture.LostKeyboardFocus += (_, _) => { capturing = false; capture.Content = profile.Effective(action.Label).ToString(); };
        System.Windows.Automation.AutomationProperties.SetName(capture, L.ShortcutLabel(action.Label));
        DockPanel.SetDock(capture, Dock.Right); row.Children.Add(capture); row.Children.Add(new TextBlock { Text = L.ShortcutLabel(action.Label) + " · " + L.T(action.IsFlight ? "Maintenir" : "Appuyer"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 10, 0) }); return row;
    }
}
