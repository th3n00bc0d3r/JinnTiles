using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JinnTiles.Native;

namespace JinnTiles.Core;

/// <summary>Finds and describes the application windows that can be tiled.</summary>
internal static class WindowCatalog
{
    static readonly HashSet<string> ShellClasses = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "XamlExplorerHostIslandWindow"];

    public static bool IsTileable(nint h)
    {
        if (h == 0 || !Win32.IsWindowVisible(h) || Win32.GetAncestor(h, 2) != h) return false;
        if (((long)Win32.GetWindowLongPtr(h, Win32.GWL_STYLE) & Win32.WS_THICKFRAME) == 0) return false;
        if (((long)Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE) & Win32.WS_EX_TOOLWINDOW) != 0) return false;
        // Cloaked windows are on another virtual desktop or are suspended store apps.
        if (Win32.DwmGetWindowAttribute(h, Win32.DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0) return false;
        Win32.GetWindowThreadProcessId(h, out uint pid);
        return pid != Environment.ProcessId && !ShellClasses.Contains(Win32.ClassName(h));
    }

    /// <summary>Tileable windows, front to back.</summary>
    public static List<nint> List()
    {
        var list = new List<nint>();
        Win32.EnumWindows((h, _) =>
        {
            const uint GW_OWNER = 4;
            if (Win32.GetWindow(h, GW_OWNER) == 0 && IsTileable(h) && Win32.Text(h).Length > 0) list.Add(h);
            return true;
        }, 0);
        return list;
    }

    /// <summary>True for games, videos and presentations that cover the whole monitor.</summary>
    public static bool IsFullscreen(nint h, Display display)
    {
        if (h == 0 || ShellClasses.Contains(Win32.ClassName(h))) return false;
        if (((long)Win32.GetWindowLongPtr(h, Win32.GWL_STYLE) & Win32.WS_CAPTION) == Win32.WS_CAPTION) return false;
        Win32.GetWindowThreadProcessId(h, out uint pid);
        if (pid == Environment.ProcessId) return false;
        Win32.GetWindowRect(h, out var r);
        var b = display.Bounds;
        return r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom;
    }

    public static ImageSource? Icon(nint h)
    {
        const int GCLP_HICON = -14;
        nint icon = 0;
        foreach (int size in (int[])[1, 2, 0]) // big, small2, small
        {
            Win32.SendMessageTimeout(h, Win32.WM_GETICON, size, 0, 2, 50, out icon);
            if (icon != 0) break;
        }
        if (icon == 0) icon = Win32.GetClassLongPtr(h, GCLP_HICON);
        if (icon == 0) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception) { return null; } // The owning app can destroy its icon at any time.
    }
}
