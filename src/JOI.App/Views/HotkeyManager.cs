using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace JOI.App.Views;

/// <summary>
/// Global hotkeys: Ctrl+Alt+J show/hide, Ctrl+Alt+M microphone.
/// Registered against the main window handle; fails silently if taken.
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModNoRepeat = 0x4000;

    public const int HotkeyToggleWindow = 1;
    public const int HotkeyToggleMic = 2;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private HwndSource? _source;
    private IntPtr _hwnd;

    public event Action<int>? HotkeyPressed;

    public void Attach(Window window)
    {
        var helper = new WindowInteropHelper(window);
        _hwnd = helper.Handle;
        _source = HwndSource.FromHwnd(_hwnd);
        _source?.AddHook(WndProc);

        RegisterHotKey(_hwnd, HotkeyToggleWindow, ModControl | ModAlt | ModNoRepeat, (uint)Key.J);
        RegisterHotKey(_hwnd, HotkeyToggleMic, ModControl | ModAlt | ModNoRepeat, (uint)Key.M);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey)
        {
            var id = wParam.ToInt32();
            HotkeyPressed?.Invoke(id);
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(_hwnd, HotkeyToggleWindow);
            UnregisterHotKey(_hwnd, HotkeyToggleMic);
        }
        _source?.RemoveHook(WndProc);
        _source = null;
    }
}
