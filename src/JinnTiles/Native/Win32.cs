using System.Runtime.InteropServices;
using System.Text;

namespace JinnTiles.Native;

internal static class Win32
{
    public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    public const long WS_THICKFRAME = 0x00040000, WS_CAPTION = 0x00C00000;
    public const long WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
    public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10,
        SWP_NOOWNERZORDER = 0x200, SWP_ASYNCWINDOWPOS = 0x4000;
    public const int SW_RESTORE = 9;
    public const uint EVENT_SYSTEM_FOREGROUND = 3, EVENT_SYSTEM_MOVESIZESTART = 0xA, EVENT_SYSTEM_MOVESIZEEND = 0xB;
    public const uint WINEVENT_SKIPOWNPROCESS = 2;
    public const int VK_LBUTTON = 1, VK_RBUTTON = 2, VK_ESCAPE = 0x1B;
    public const int WM_HOTKEY = 0x312, WM_GETICON = 0x7F;
    public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAKED = 14, DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    public static readonly nint HWND_TOPMOST = -1;

    public delegate void WinEventProc(nint hook, uint evt, nint hwnd, int idObject, int idChild, uint thread, uint time);
    public delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [DllImport("user32.dll")] public static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc proc, nint lParam);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out PxPoint p);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] public static extern bool IsWindow(nint h);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] public static extern bool IsZoomed(nint h);
    [DllImport("user32.dll")] public static extern bool IsHungAppWindow(nint h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(nint h, int cmd);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")] public static extern nint GetAncestor(nint h, uint flags);
    [DllImport("user32.dll")] public static extern nint GetWindow(nint h, uint cmd);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint h, out PxRect r);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int hgt, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern nint GetWindowLongPtr(nint h, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern nint SetWindowLongPtr(nint h, int index, nint value);
    [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] public static extern nint GetClassLongPtr(nint h, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint h, StringBuilder s, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint h, StringBuilder s, int max);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] public static extern nint SendMessageTimeout(nint h, int msg, nint w, nint l, uint flags, uint ms, out nint result);
    [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(nint h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint h, int id);

    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(nint h, int attr, out PxRect value, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(nint h, int attr, out int value, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(nint h, int attr, ref int value, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmRegisterThumbnail(nint dest, nint src, out nint id);
    [DllImport("dwmapi.dll")] public static extern int DwmUnregisterThumbnail(nint id);
    [DllImport("dwmapi.dll")] public static extern int DwmQueryThumbnailSourceSize(nint id, out PxPoint size);
    [DllImport("dwmapi.dll")] public static extern int DwmUpdateThumbnailProperties(nint id, ref ThumbnailProps props);

    [StructLayout(LayoutKind.Sequential)]
    public struct ThumbnailProps
    {
        public uint Flags;
        public PxRect Destination, Source;
        public byte Opacity;
        [MarshalAs(UnmanagedType.Bool)] public bool Visible;
        [MarshalAs(UnmanagedType.Bool)] public bool ClientAreaOnly;
    }

    public static string Text(nint h) { var s = new StringBuilder(256); GetWindowTextW(h, s, s.Capacity); return s.ToString(); }
    public static string ClassName(nint h) { var s = new StringBuilder(128); GetClassNameW(h, s, s.Capacity); return s.ToString(); }
    public static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;
    /// <summary>Lets tests point without moving the real mouse.</summary>
    public static Func<PxPoint>? CursorOverride;
    public static PxPoint Cursor() { if (CursorOverride != null) return CursorOverride(); GetCursorPos(out var p); return p; }

    /// <summary>The visible frame, without the invisible resize borders GetWindowRect includes.</summary>
    public static PxRect VisibleFrame(nint h)
    {
        if (DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out PxRect r, 16) == 0 && r.Width > 0) return r;
        GetWindowRect(h, out r);
        return r;
    }
}
