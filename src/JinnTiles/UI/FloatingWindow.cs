using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using JinnTiles.Native;

namespace JinnTiles.UI;

/// <summary>
/// A borderless, always-on-top window that never takes focus, so the window being tiled stays active.
/// Positions are physical pixels: WPF's own units are ambiguous when monitors have different scales.
/// </summary>
internal abstract class FloatingWindow : Window
{
    readonly long _exStyle;
    public nint Handle { get; }
    public PxRect Area { get; private set; }
    public double Scale { get; private set; } = 1;

    protected FloatingWindow(bool transparent = true, long extraExStyle = 0)
    {
        _exStyle = Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE | extraExStyle;
        Title = "Jinn Tiles";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        AllowsTransparency = transparent;
        Background = transparent ? Brushes.Transparent : Theme.PanelOpaque;
        UseLayoutRounding = true;
        Handle = new WindowInteropHelper(this).EnsureHandle();
        nint style = Win32.GetWindowLongPtr(Handle, Win32.GWL_EXSTYLE);
        Win32.SetWindowLongPtr(Handle, Win32.GWL_EXSTYLE, (nint)((long)style | _exStyle));
    }

    public void Place(PxRect area, double scale)
    {
        Area = area;
        Scale = scale;
        // Twice: arriving on a monitor with another scale makes WPF resize the window.
        for (int i = 0; i < 2; i++)
            Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, area.Left, area.Top, area.Width, area.Height, Win32.SWP_NOACTIVATE);
    }

    /// <summary>Converts a screen point to this window's device-independent units.</summary>
    public Point ToLocal(PxPoint p) => new((p.X - Area.Left) / Scale, (p.Y - Area.Top) / Scale);
}
