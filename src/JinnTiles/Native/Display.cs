using System.Runtime.InteropServices;

namespace JinnTiles.Native;

/// <summary>A monitor, in physical pixels.</summary>
internal sealed record Display(nint Handle, string Name, PxRect Bounds, PxRect Work, double Scale, bool IsPrimary)
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo
    {
        public int Size;
        public PxRect Bounds, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    delegate bool MonitorProc(nint monitor, nint hdc, nint rect, nint data);

    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(nint hdc, nint clip, MonitorProc proc, nint data);
    [DllImport("user32.dll")] static extern nint MonitorFromPoint(PxPoint p, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);

    static Display From(nint handle)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfoW(handle, ref info);
        double scale = GetDpiForMonitor(handle, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        return new(handle, info.Device, info.Bounds, info.Work, scale, (info.Flags & 1) != 0);
    }

    /// <summary>The monitor containing the point, or the nearest one.</summary>
    public static Display At(PxPoint p) => From(MonitorFromPoint(p, 2));

    public static List<Display> All()
    {
        var list = new List<Display>();
        EnumDisplayMonitors(0, 0, (m, _, _, _) => { list.Add(From(m)); return true; }, 0);
        return list;
    }
}
