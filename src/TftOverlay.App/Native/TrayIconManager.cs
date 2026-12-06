using System.Runtime.InteropServices;

namespace TftOverlay.App.Native;

public sealed class TrayIconManager : IDisposable
{
    public const int WmTrayCallback = 0x8001;

    private const int WmLButtonDblClk = 0x0203;
    private const int WmRButtonUp = 0x0205;
    private const int WmNull = 0x0000;

    private const uint NimAdd = 0x00000000;
    private const uint NimModify = 0x00000001;
    private const uint NimDelete = 0x00000002;

    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;
    private const uint NifInfo = 0x00000010;
    private const uint NiifInfo = 0x00000001;

    private const uint MfString = 0x00000000;
    private const uint MfSeparator = 0x00000800;
    private const uint TpmRightButton = 0x0002;
    private const uint TpmReturnCmd = 0x0100;

    private const uint CmdToggle = 1001;
    private const uint CmdSync = 1002;
    private const uint CmdExit = 1003;

    private static readonly IntPtr IdiApplication = new(32512);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointNative
    {
        public int X;
        public int Y;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NotifyIconData lpData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadIconW(IntPtr hInstance, IntPtr lpIconName);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, uint uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenu(IntPtr hMenu, uint uFlags, int x, int y, int nReserved, IntPtr hWnd, IntPtr prcRect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out PointNative lpPoint);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private readonly IntPtr _hwnd;
    private string _hotkeyLabel;
    private bool _added;
    private bool _disposed;

    public event Action? ToggleOverlayRequested;
    public event Action? SyncPatchRequested;
    public event Action? ExitRequested;

    public TrayIconManager(IntPtr hwnd, string hotkeyLabel)
    {
        _hwnd = hwnd;
        _hotkeyLabel = hotkeyLabel;

        var data = CreateBaseData();
        data.uFlags = NifMessage | NifIcon | NifTip;
        data.uCallbackMessage = WmTrayCallback;
        data.hIcon = LoadIconW(IntPtr.Zero, IdiApplication);
        data.szTip = "TFT Meta Overlay";

        _added = Shell_NotifyIconW(NimAdd, ref data);
    }

    public void UpdateHotkeyLabel(string hotkeyLabel)
    {
        _hotkeyLabel = hotkeyLabel;
    }

    public void ShowBalloon(string title, string message)
    {
        if (!_added || _disposed) return;

        var data = CreateBaseData();
        data.uFlags = NifInfo;
        data.szInfoTitle = Truncate(title, 63);
        data.szInfo = Truncate(message, 255);
        data.dwInfoFlags = NiifInfo;
        data.uTimeoutOrVersion = 2000;
        Shell_NotifyIconW(NimModify, ref data);
    }

    public bool HandleWindowMessage(int msg, IntPtr lParam)
    {
        if (msg != WmTrayCallback || _disposed) return false;

        var mouseMsg = lParam.ToInt32() & 0xFFFF;
        if (mouseMsg == WmLButtonDblClk)
        {
            ToggleOverlayRequested?.Invoke();
            return true;
        }

        if (mouseMsg == WmRButtonUp)
        {
            ShowContextMenu();
            return true;
        }

        return false;
    }

    private void ShowContextMenu()
    {
        var menu = CreatePopupMenu();
        if (menu == IntPtr.Zero) return;

        try
        {
            AppendMenuW(menu, MfString, CmdToggle, $"Hiện/Ẩn Overlay ({_hotkeyLabel})");
            AppendMenuW(menu, MfString, CmdSync, "Đồng bộ dữ liệu Patch");
            AppendMenuW(menu, MfSeparator, 0, null);
            AppendMenuW(menu, MfString, CmdExit, "Thoát");

            GetCursorPos(out var pt);
            SetForegroundWindow(_hwnd);
            var selected = TrackPopupMenu(menu, TpmRightButton | TpmReturnCmd, pt.X, pt.Y, 0, _hwnd, IntPtr.Zero);
            PostMessageW(_hwnd, WmNull, IntPtr.Zero, IntPtr.Zero);

            switch (selected)
            {
                case CmdToggle:
                    ToggleOverlayRequested?.Invoke();
                    break;
                case CmdSync:
                    SyncPatchRequested?.Invoke();
                    break;
                case CmdExit:
                    ExitRequested?.Invoke();
                    break;
            }
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    private NotifyIconData CreateBaseData() => new()
    {
        cbSize = Marshal.SizeOf<NotifyIconData>(),
        hWnd = _hwnd,
        uID = 1,
        szTip = string.Empty,
        szInfo = string.Empty,
        szInfoTitle = string.Empty
    };

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..max];

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_added)
        {
            var data = CreateBaseData();
            Shell_NotifyIconW(NimDelete, ref data);
            _added = false;
        }
    }
}
