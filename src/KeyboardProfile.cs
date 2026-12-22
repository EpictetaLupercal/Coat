// Coat — Epicteta Lupercal
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace Coat;

public enum KeyboardProfile { Automatic, Azerty, Qwerty, Custom }

public partial class ShortcutSettings
{
    public KeyboardProfile Layout { get; set; }
    public Dictionary<string, Shortcut> CustomFlight { get; set; } = new();

    [DllImport("user32.dll")]
    private static extern IntPtr GetKeyboardLayout(uint threadId);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyExW(uint code, uint type, IntPtr layout);

    internal static KeyboardProfile DetectLayout()
    {
        var layout = GetKeyboardLayout(0);
        Key At(uint scan) => KeyInterop.KeyFromVirtualKey((int)MapVirtualKeyExW(scan, 1, layout));
        return (At(0x11), At(0x1e)) switch
        {
            (Key.Z, Key.Q) => KeyboardProfile.Azerty,
            (Key.W, Key.A) => KeyboardProfile.Qwerty,
            _ => KeyboardProfile.Custom
        };
    }

    // Keep the user's own keys separate from the layout preview.
    internal KeyboardProfile ActiveLayout => Layout == KeyboardProfile.Automatic ? DetectLayout() : Layout;

    internal Shortcut Effective(string label) => Effective(label, ActiveLayout);

    internal Shortcut Effective(string label, KeyboardProfile layout)
    {
        if (!FlightDefaults.TryGetValue(label, out var key)) return Bindings.GetValueOrDefault(label, Unassigned);
        if (Layout == KeyboardProfile.Custom) return Bindings[label];
        if (layout == KeyboardProfile.Custom) return CustomFlight.GetValueOrDefault(label, Bindings[label]);
        if (layout == KeyboardProfile.Qwerty)
            key = key switch { Key.Z => Key.W, Key.Q => Key.A, Key.A => Key.Q, _ => key };
        return new(key, ModifierKeys.None);
    }

    internal Dictionary<string, Shortcut> EffectiveBindings()
    {
        var active = new Dictionary<string, Shortcut>(Bindings);
        var layout = ActiveLayout;
        foreach (var label in FlightDefaults.Keys) active[label] = Effective(label, layout);
        return active;
    }

    internal void ChooseLayout(KeyboardProfile next)
    {
        if (Layout == next) return;
        if (Layout == KeyboardProfile.Custom)
            CustomFlight = FlightDefaults.Keys.ToDictionary(label => label, label => Bindings[label]);
        if (next == KeyboardProfile.Custom)
            foreach (var label in FlightDefaults.Keys)
                Bindings[label] = CustomFlight.GetValueOrDefault(label, Effective(label));
        else
            foreach (var (label, key) in FlightDefaults) Bindings[label] = new(key, ModifierKeys.None);
        Layout = next;
    }
}
