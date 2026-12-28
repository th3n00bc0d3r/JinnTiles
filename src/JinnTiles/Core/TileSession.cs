using JinnTiles.Native;

namespace JinnTiles.Core;

/// <summary>Remembers which windows fill the tiles of the layout in use on one monitor.</summary>
internal sealed class TileSession(Layout layout, nint monitor)
{
    readonly Dictionary<int, nint> _windows = [];

    public Layout Layout { get; } = layout;
    public nint Monitor { get; } = monitor;
    public IReadOnlyDictionary<int, nint> Windows => _windows;

    public void Assign(int zone, nint hwnd)
    {
        foreach (var old in _windows.Where(p => p.Value == hwnd).Select(p => p.Key).ToList()) _windows.Remove(old);
        _windows[zone] = hwnd;
    }

    public int FirstEmpty() => Enumerable.Range(0, Layout.Zones.Count).FirstOrDefault(i => !_windows.ContainsKey(i), -1);

    /// <summary>Forgets windows that were closed, minimized or moved out of their tile.</summary>
    public void Prune(PxRect work, int gap)
    {
        const int tolerance = 24;
        foreach (var (zone, hwnd) in _windows.ToList())
        {
            // Only the corner is compared: some apps refuse to shrink to the size of their tile.
            var want = Layout.Zones[zone].Resolve(work, gap);
            var have = Win32.VisibleFrame(hwnd);
            if (!Win32.IsWindowVisible(hwnd) || Win32.IsIconic(hwnd)
                || Math.Abs(want.Left - have.Left) > tolerance || Math.Abs(want.Top - have.Top) > tolerance)
                _windows.Remove(zone);
        }
    }
}
