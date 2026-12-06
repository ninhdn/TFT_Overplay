using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace TftOverlay.App.Native;

public static class Win32Interop
{
    public const int WmHotKey = 0x0312;
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExLayered = 0x00080000;
    private const uint LwaAlpha = 0x00000002;

    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModNoRepeat = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

    public static void HideFromAltTab(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;

        var style = GetWindowLongPtr64(handle, GwlExStyle).ToInt64();
        SetWindowLongPtr64(handle, GwlExStyle, new IntPtr(style | WsExToolWindow));
    }

    public static void SetWindowOpacity(Window window, double opacity)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;

        var clamped = Math.Clamp(opacity, 0.35, 1.0);
        var style = GetWindowLongPtr64(handle, GwlExStyle).ToInt64();

        if (clamped >= 0.995)
        {
            if ((style & WsExLayered) != 0)
            {
                SetWindowLongPtr64(handle, GwlExStyle, new IntPtr(style & ~WsExLayered));
            }
            return;
        }

        if ((style & WsExLayered) == 0)
        {
            SetWindowLongPtr64(handle, GwlExStyle, new IntPtr(style | WsExLayered));
        }

        var alpha = (byte)Math.Clamp((int)Math.Round(clamped * 255.0), 80, 255);
        SetLayeredWindowAttributes(handle, 0, alpha, LwaAlpha);
    }

    public static bool TryRegisterGlobalHotkey(Window window, int hotkeyId, string hotkeySpec)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return false;

        UnregisterHotKey(handle, hotkeyId);

        var (mods, vk) = ParseHotkey(hotkeySpec);
        if (vk == 0) return false;

        return RegisterHotKey(handle, hotkeyId, mods | ModNoRepeat, vk);
    }

    public static void UnregisterGlobalHotkey(Window window, int hotkeyId)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero)
        {
            UnregisterHotKey(handle, hotkeyId);
        }
    }

    public static (uint Modifiers, uint VirtualKey) ParseHotkey(string spec)
    {
        if (string.IsNullOrWhiteSpace(spec))
        {
            return (ModAlt, (uint)KeyInterop.VirtualKeyFromKey(Key.T));
        }

        uint mods = 0;
        Key key = Key.T;

        foreach (var rawPart in spec.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (rawPart.ToUpperInvariant())
            {
                case "ALT":
                    mods |= ModAlt;
                    break;
                case "CTRL":
                case "CONTROL":
                    mods |= ModControl;
                    break;
                case "SHIFT":
                    mods |= ModShift;
                    break;
                default:
                    if (Enum.TryParse<Key>(rawPart, ignoreCase: true, out var parsed))
                    {
                        key = parsed;
                    }
                    break;
            }
        }

        return (mods, (uint)KeyInterop.VirtualKeyFromKey(key));
    }

    public static void ClampWindowToWorkArea(Window window)
    {
        var area = SystemParameters.WorkArea;
        if (double.IsNaN(window.Left) || double.IsNaN(window.Top))
        {
            window.Left = Math.Max(area.Left + 12, area.Right - window.Width - 14);
            window.Top = Math.Max(area.Top + 12, area.Top + 36);
            return;
        }

        if (window.Width > area.Width) window.Width = Math.Max(360, area.Width - 20);
        if (window.Height > area.Height) window.Height = Math.Max(520, area.Height - 20);

        if (window.Left < area.Left - window.Width + 80) window.Left = area.Left + 12;
        if (window.Left > area.Right - 80) window.Left = area.Right - window.Width - 12;
        if (window.Top < area.Top) window.Top = area.Top + 8;
        if (window.Top > area.Bottom - 60) window.Top = area.Bottom - window.Height - 12;
    }
}
