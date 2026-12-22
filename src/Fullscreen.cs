// Coat — Epicteta Lupercal
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;

namespace Coat;

public partial class MainWindow
{
    private sealed record WindowPlacement(Rect Bounds, WindowStyle Style, ResizeMode Resize, WindowState State, bool Topmost);
    private readonly Dictionary<Window, WindowPlacement> fullscreenWindows = new();

    private bool HandleFullscreenKey(Window window, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.None || Shortcuts.Bindings.GetValueOrDefault(ShortcutSettings.FullscreenAction) != new Shortcut(key, Keyboard.Modifiers)) return false;
        if (key != Key.F11 && Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase) return false;
        if (!e.IsRepeat) ToggleFullscreen(window);
        e.Handled = true;
        return true;
    }

    private void ToggleFullscreen(Window window)
    {
        if (fullscreenWindows.Remove(window, out var old))
        {
            window.WindowState = WindowState.Normal;
            window.WindowStyle = old.Style;
            window.ResizeMode = old.Resize;
            window.Topmost = old.Topmost;
            window.Left = old.Bounds.Left;
            window.Top = old.Bounds.Top;
            window.Width = old.Bounds.Width;
            window.Height = old.Bounds.Height;
            window.WindowState = old.State;
            return;
        }

        IntPtr handle = new WindowInteropHelper(window).Handle;
        var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(handle, 2), ref monitor)) return;
        var previous = window.WindowState;
        var bounds = previous == WindowState.Normal
            ? new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight) : window.RestoreBounds;
        fullscreenWindows.Add(window, new(bounds, window.WindowStyle, window.ResizeMode, previous, window.Topmost));
        window.WindowState = WindowState.Normal;
        window.WindowStyle = WindowStyle.None;
        window.ResizeMode = ResizeMode.NoResize;
        window.Topmost = !Shortcuts.BorderlessFullscreen;
        var screen = monitor.Monitor;
        SetWindowPos(handle, IntPtr.Zero, screen.Left, screen.Top, screen.Right - screen.Left, screen.Bottom - screen.Top, 0x14);
    }

    private void ShowGraphicsOptions() => PreferencesDialog(null, "Options graphiques").ShowDialog();

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { internal int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { internal int Size; internal NativeRect Monitor, Work; internal int Flags; }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, int flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr order, int x, int y, int w, int h, int flags);
}
